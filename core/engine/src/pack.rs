//! Packing without losing anything, on several threads.
use crate::pixels::Pixels;
use flate2::{Compress, Compression, FlushCompress, Status};
use odd_border::{Call, Kind, Result, Trouble, join};
use std::sync::atomic::{AtomicUsize, Ordering};

/// How much one thread packs at a time. Pieces know nothing of each other, and this is large enough to not matter.
const PIECE: usize = 1 << 19;

struct Piece {
    number: usize,
    packed: Vec<u8>,
    /// What was in it: its checksum and its length.
    sum: u32,
    length: usize,
}

/// zlib, with a byte in front of each row that says how the row is written, as in PNG and in PDF.
pub fn pack(picture: &Pixels, call: &Call) -> Result<Vec<u8>> {
    let row = picture.width * picture.parts + 1;
    let rows = (PIECE / row).max(1);
    let count = picture.height.div_ceil(rows);
    let next = AtomicUsize::new(0);
    let threads = std::thread::available_parallelism().map_or(1, |n| n.get()).min(8).min(count);
    let work = || -> Result<Vec<Piece>> {
        let (mut done, mut plain) = (Vec::new(), Vec::new());
        loop {
            call.check()?;
            let number = next.fetch_add(1, Ordering::Relaxed);
            if number >= count {
                return Ok(done);
            }
            plain.clear();
            for y in number * rows..((number + 1) * rows).min(picture.height) {
                add_row(picture, y, &mut plain);
            }
            let sum = simd_adler32::adler32(&plain.as_slice());
            let packed = deflate(&plain, number + 1 == count)?;
            done.push(Piece { number, packed, sum, length: plain.len() });
        }
    };
    let mut pieces = std::thread::scope(|scope| -> Result<Vec<_>> {
        let others: Vec<_> = (1..threads).map(|_| scope.spawn(work)).collect();
        let mut all = work()?;
        for other in others {
            all.append(&mut join(other)?);
        }
        Ok(all)
    })?;
    pieces.sort_unstable_by_key(|piece| piece.number);
    let mut packed = Vec::with_capacity(pieces.iter().map(|piece| piece.packed.len()).sum::<usize>() + 6);
    packed.extend([0x78, 0x9C]);
    let mut sum = 1;
    for piece in &pieces {
        packed.extend(&piece.packed);
        sum = both(sum, piece.sum, piece.length);
    }
    packed.extend(sum.to_be_bytes());
    Ok(packed)
}

/// Whichever of the four ways gives the smallest numbers.
fn add_row(picture: &Pixels, y: usize, to: &mut Vec<u8>) {
    let (row, parts) = (picture.row(y), picture.parts);
    let nothing;
    let above = if y > 0 {
        picture.row(y - 1)
    } else {
        nothing = vec![0; row.len()];
        &nothing
    };
    let start = to.len();
    let (mut least, mut kept) = (u64::MAX, start);
    for kind in [0u8, 1, 2, 4] {
        let at = to.len();
        to.push(kind);
        match kind {
            0 => to.extend(row),
            1 => {
                to.extend(&row[..parts]);
                to.extend(row[parts..].iter().zip(row).map(|(now, left)| now.wrapping_sub(*left)));
            }
            2 => to.extend(row.iter().zip(above).map(|(now, up)| now.wrapping_sub(*up))),
            _ => {
                to.extend(row[..parts].iter().zip(above).map(|(now, up)| now.wrapping_sub(*up)));
                let around = row.iter().zip(&above[parts..]).zip(above);
                to.extend(
                    row[parts..]
                        .iter()
                        .zip(around)
                        .map(|(now, ((left, up), corner))| now.wrapping_sub(closest(*left, *up, *corner))),
                );
            }
        }
        let sum = to[at + 1..].iter().map(|&byte| (byte as i8).unsigned_abs() as u64).sum();
        if sum < least {
            // The best one so far takes the place at the start.
            to.copy_within(at.., start);
            (least, kept) = (sum, start + row.len() + 1);
        }
        to.truncate(kept);
    }
}

fn closest(left: u8, up: u8, corner: u8) -> u8 {
    let (a, b, c) = (left as i16, up as i16, corner as i16);
    let (to_left, to_up, to_corner) = ((b - c).abs(), (a - c).abs(), (a + b - 2 * c).abs());
    if to_left <= to_up && to_left <= to_corner {
        left
    } else if to_up <= to_corner {
        up
    } else {
        corner
    }
}

/// One piece. All but the last end so that the next one can follow.
fn deflate(plain: &[u8], is_last: bool) -> Result<Vec<u8>> {
    let mut packer = Compress::new(Compression::new(6), false);
    let mut packed = Vec::with_capacity(plain.len() / 4 + 1024);
    loop {
        let from = packer.total_in() as usize;
        let flush = if is_last { FlushCompress::Finish } else { FlushCompress::Sync };
        let status = packer
            .compress_vec(&plain[from..], &mut packed, flush)
            .map_err(|error| Trouble::new(Kind::Damaged, error.to_string()))?;
        let is_done = if is_last {
            status == Status::StreamEnd
        } else {
            packer.total_in() as usize == plain.len() && packed.len() < packed.capacity()
        };
        if is_done {
            return Ok(packed);
        }
        packed.reserve(packed.capacity().max(1024));
    }
}

/// The checksum of two pieces that follow each other.
fn both(first: u32, second: u32, second_length: usize) -> u32 {
    const MOST: u64 = 65_521;
    let (a, b) = (first as u64 & 0xFFFF, first as u64 >> 16);
    let (c, d) = (second as u64 & 0xFFFF, second as u64 >> 16);
    let length = second_length as u64 % MOST;
    let low = (a + c + MOST - 1) % MOST;
    let high = (b + d + length * ((a + MOST - 1) % MOST)) % MOST;
    (high << 16 | low) as u32
}

pub fn png(picture: &Pixels, call: &Call) -> Result<Vec<u8>> {
    let packed = pack(picture, call)?;
    let (Ok(width), Ok(height), Ok(_)) =
        (u32::try_from(picture.width), u32::try_from(picture.height), i32::try_from(packed.len()))
    else {
        return Err(Trouble::new(Kind::Damaged, "a PNG of this size"));
    };
    let mut to = Vec::with_capacity(packed.len() + 64);
    to.extend(b"\x89PNG\r\n\x1A\n");
    let mut head = Vec::with_capacity(13);
    head.extend(width.to_be_bytes());
    head.extend(height.to_be_bytes());
    head.extend([8, [0, 0, 0, 2, 6][picture.parts], 0, 0, 0]);
    for (name, data) in [(b"IHDR", head.as_slice()), (b"IDAT", &packed), (b"IEND", &[])] {
        to.extend((data.len() as u32).to_be_bytes());
        to.extend(name);
        to.extend(data);
        let mut sum = flate2::Crc::new();
        sum.update(name);
        sum.update(data);
        to.extend(sum.sum().to_be_bytes());
    }
    Ok(to)
}

#[cfg(test)]
mod tests {
    use super::*;
    use odd_border::Signal;
    use std::io::Read;

    fn open(packed: &[u8], picture: &Pixels) -> Vec<u8> {
        let mut plain = Vec::new();
        flate2::read::ZlibDecoder::new(packed).read_to_end(&mut plain).unwrap(); // Also looks at the checksum.
        let (length, parts) = (picture.width * picture.parts, picture.parts);
        let mut made = vec![0u8; length * picture.height];
        for (y, line) in plain.chunks_exact(length + 1).enumerate() {
            for x in 0..length {
                let left = if x >= parts { made[y * length + x - parts] } else { 0 };
                let up = if y > 0 { made[(y - 1) * length + x] } else { 0 };
                let corner = if y > 0 && x >= parts { made[(y - 1) * length + x - parts] } else { 0 };
                let guess = match line[0] {
                    0 => 0,
                    1 => left,
                    2 => up,
                    4 => closest(left, up, corner),
                    other => panic!("{other}"),
                };
                made[y * length + x] = line[x + 1].wrapping_add(guess);
            }
        }
        made
    }

    #[test]
    fn what_is_packed_comes_out_the_same() {
        let signal = Signal::default();
        let call = Call::new(&signal, |_| true);
        for (width, height, parts) in
            [(1, 1, 1), (1, 5, 3), (300, 200, 4), (1500, 1100, 3), (3000, 2, 1), (900_000, 3, 1)]
        {
            let mut seed = 1u32;
            let bytes: Vec<u8> = (0..width * height * parts)
                .map(|n| {
                    seed = seed.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
                    // Smooth in some places, wild in others.
                    if n / 5000 % 3 == 0 { (seed >> 24) as u8 } else { (n / 300) as u8 }
                })
                .collect();
            let picture = Pixels::new(width as i64, height as i64, parts as i64, &bytes).unwrap();
            assert!(open(&pack(&picture, &call).unwrap(), &picture) == bytes, "{width} x {height} x {parts}");
        }
    }

    #[test]
    fn it_stops_when_it_was_canceled() {
        let signal = Signal::default();
        signal.cancel();
        let bytes = vec![0; 100];
        assert!(pack(&Pixels::new(10, 10, 1, &bytes).unwrap(), &Call::new(&signal, |_| true)).is_err());
    }
}
