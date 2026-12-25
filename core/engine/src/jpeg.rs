//! Photos.
use crate::pixels::Pixels;
use jpeg_encoder::{ColorType, Encoder, SamplingFactor};
use odd_border::{Kind, Result, Trouble};
use std::borrow::Cow;
use zune_jpeg::JpegDecoder;
use zune_jpeg::zune_core::{bytestream::ZCursor, colorspace::ColorSpace, options::DecoderOptions};

/// Nothing when it is broken, or not as large as the PDF says.
pub fn read(bytes: &[u8], width: i64, height: i64, parts: i64) -> Option<Pixels<'static>> {
    let color = if parts == 1 { ColorSpace::Luma } else { ColorSpace::RGB };
    let options = DecoderOptions::default().jpeg_set_out_colorspace(color).set_max_width(65_535).set_max_height(65_535);
    let mut decoder = JpegDecoder::new_with_options(ZCursor::new(bytes), options);
    decoder.decode_headers().ok()?;
    let (found_width, found_height) = decoder.dimensions()?;
    if (found_width as i64, found_height as i64) != (width, height) {
        return None;
    }
    let pixels = decoder.decode().ok()?;
    let made = Pixels::new(width, height, parts, &pixels)?;
    Some(Pixels { width: made.width, height: made.height, parts: made.parts, bytes: Cow::Owned(pixels) })
}

pub fn write(picture: &Pixels, quality: u8) -> Result<Vec<u8>> {
    let trouble = |detail: String| Trouble::new(Kind::Damaged, detail);
    let (Ok(width), Ok(height)) = (u16::try_from(picture.width), u16::try_from(picture.height)) else {
        return Err(trouble("a photo of this size".into()));
    };
    let mut to = Vec::with_capacity(picture.bytes.len() / 8);
    let mut encoder = Encoder::new(&mut to, quality);
    encoder.set_sampling_factor(if quality <= 90 { SamplingFactor::F_2_2 } else { SamplingFactor::F_1_1 });
    encoder.set_optimized_huffman_tables(true);
    let color = match picture.parts {
        1 => ColorType::Luma,
        3 => ColorType::Rgb,
        _ => ColorType::Rgba,
    };
    encoder.encode(&picture.bytes, width, height, color).map_err(|error| trouble(error.to_string()))?;
    Ok(to)
}

#[cfg(test)]
mod tests {
    use super::*;

    fn slope(parts: usize) -> Vec<u8> {
        (0..200 * 120 * parts).map(|n| (n / parts % 200 / 2 + n / parts / 200 / 2 + n % parts * 20) as u8).collect()
    }

    #[test]
    fn a_photo_looks_the_same_after_writing_and_reading() {
        for parts in [1, 3] {
            let bytes = slope(parts);
            let written = write(&Pixels::new(200, 120, parts as i64, &bytes).unwrap(), 90).unwrap();
            let read = read(&written, 200, 120, parts as i64).unwrap();
            assert!(read.bytes.iter().zip(&bytes).all(|(a, b)| a.abs_diff(*b) < 12));
        }
    }

    #[test]
    fn broken_photos_and_wrong_sizes_give_nothing_or_what_is_there() {
        let written = write(&Pixels::new(200, 120, 3, &slope(3)).unwrap(), 90).unwrap();
        assert!(read(&written, 201, 120, 3).is_none());
        assert!(read(b"no photo", 200, 120, 3).is_none());
        for end in (0..written.len()).step_by(7) {
            _ = read(&written[..end], 200, 120, 3);
        }
        for at in 0..written.len() {
            let mut broken = written.clone();
            broken[at] ^= 0x55;
            _ = read(&broken, 200, 120, 3);
        }
    }
}
