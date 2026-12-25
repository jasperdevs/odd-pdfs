//! Pixels in rows, 8 bits for each color.
use std::borrow::Cow;

pub struct Pixels<'a> {
    pub width: usize,
    pub height: usize,
    /// 1 for gray, 3 for colors, 4 with what can be seen through.
    pub parts: usize,
    pub bytes: Cow<'a, [u8]>,
}

impl<'a> Pixels<'a> {
    /// Nothing when there are fewer pixels than the size says.
    pub fn new(width: i64, height: i64, parts: i64, bytes: &'a [u8]) -> Option<Self> {
        let (width, height) = (usize::try_from(width).ok()?, usize::try_from(height).ok()?);
        let parts = usize::try_from(parts).ok().filter(|parts| matches!(parts, 1 | 3 | 4))?;
        let length = width.checked_mul(height)?.checked_mul(parts)?;
        (length > 0 && length <= bytes.len()).then(|| Self {
            width,
            height,
            parts,
            bytes: Cow::Borrowed(&bytes[..length]),
        })
    }

    pub fn row(&self, y: usize) -> &[u8] {
        let length = self.width * self.parts;
        &self.bytes[y * length..][..length]
    }

    /// Blue, green, red, and nothing become red, green, and blue, or one number for each pixel when there are no colors.
    pub fn without_fourth(&self, is_gray: bool) -> Pixels<'static> {
        let parts = if is_gray { 1 } else { 3 };
        let mut bytes = vec![0; self.width * self.height * parts];
        let from = self.bytes.as_chunks::<4>().0;
        if is_gray {
            bytes.iter_mut().zip(from).for_each(|(to, pixel)| *to = pixel[0]);
        } else {
            let to = bytes.as_chunks_mut::<3>().0.iter_mut();
            to.zip(from).for_each(|(to, &[blue, green, red, _])| *to = [red, green, blue]);
        }
        Pixels { width: self.width, height: self.height, parts, bytes: Cow::Owned(bytes) }
    }

    pub fn is_gray(&self) -> bool {
        // A row at a time, without looking for the end inside: that is many times faster.
        self.bytes
            .chunks(4 * 4096)
            .all(|row| row.as_chunks::<4>().0.iter().fold(0, |all, p| all | (p[0] ^ p[1]) | (p[0] ^ p[2])) == 0)
    }

    /// Every new pixel is the average of all that it covers.
    pub fn resize(&self, width: i64, height: i64) -> Option<Pixels<'static>> {
        let (width, height) = (usize::try_from(width).ok()?, usize::try_from(height).ok()?);
        if width == 0 || height == 0 || width > self.width || height > self.height {
            return None;
        }
        let bytes = match self.parts {
            1 => self.shrink::<1>(width, height),
            3 => self.shrink::<3>(width, height),
            _ => self.shrink::<4>(width, height),
        };
        Some(Pixels { width, height, parts: self.parts, bytes: Cow::Owned(bytes) })
    }

    /// First each row gets narrower, then the rows that belong together are added up.
    fn shrink<const PARTS: usize>(&self, width: usize, height: usize) -> Vec<u8> {
        let columns = Covered::of(self.width, width);
        let mut made = Vec::with_capacity(width * height * PARTS);
        let mut narrow = vec![0f32; width * PARTS];
        let mut sum = vec![0f32; width * PARTS];
        let mut narrow_is = usize::MAX;
        for lines in Covered::of(self.height, height) {
            sum.fill(0.0);
            for y in lines.first..=lines.last {
                if narrow_is != y {
                    narrow_row::<PARTS>(self.row(y), &columns, &mut narrow);
                    narrow_is = y;
                }
                let weight = lines.weight(y);
                sum.iter_mut().zip(&narrow).for_each(|(sum, &value)| *sum += value * weight);
            }
            made.extend(sum.iter().map(|&value| (value + 0.5) as u8));
        }
        made
    }
}

fn narrow_row<const PARTS: usize>(row: &[u8], columns: &[Covered], to: &mut [f32]) {
    let row = row.as_chunks::<PARTS>().0;
    for (columns, to) in columns.iter().zip(to.as_chunks_mut::<PARTS>().0) {
        let mut inside = [0u32; PARTS];
        for pixel in &row[columns.first..=columns.last] {
            for part in 0..PARTS {
                inside[part] += pixel[part] as u32;
            }
        }
        let (first, last) = (row[columns.first], row[columns.last]);
        for part in 0..PARTS {
            // The ones at both ends may be covered only in part.
            to[part] = inside[part] as f32 * columns.whole
                - first[part] as f32 * columns.less_first
                - last[part] as f32 * columns.less_last;
        }
    }
}

/// What a new pixel covers of the old ones, in one direction. All weights together are 1.
struct Covered {
    first: usize,
    last: usize,
    whole: f32,
    less_first: f32,
    less_last: f32,
}

impl Covered {
    fn of(from: usize, to: usize) -> Vec<Self> {
        let step = from as f64 / to as f64;
        (0..to)
            .map(|at| {
                let start = at as f64 * step;
                let end = (start + step).min(from as f64);
                let first = (start as usize).min(from - 1);
                let last = (end.ceil() as usize).clamp(first + 1, from) - 1;
                let size = end - start;
                Self {
                    first,
                    last,
                    whole: (1.0 / size) as f32,
                    less_first: ((start - first as f64) / size) as f32,
                    less_last: ((last as f64 + 1.0 - end) / size) as f32,
                }
            })
            .collect()
    }

    fn weight(&self, at: usize) -> f32 {
        let mut weight = self.whole;
        if at == self.first {
            weight -= self.less_first;
        }
        if at == self.last {
            weight -= self.less_last;
        }
        weight
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn slowly(from: &Pixels, width: usize, height: usize) -> Vec<u8> {
        let (step_x, step_y) = (from.width as f64 / width as f64, from.height as f64 / height as f64);
        let mut made = Vec::new();
        for y in 0..height {
            for x in 0..width {
                let (left, top) = (x as f64 * step_x, y as f64 * step_y);
                let (right, bottom) = ((left + step_x).min(from.width as f64), (top + step_y).min(from.height as f64));
                for part in 0..from.parts {
                    let (mut sum, mut weight) = (0.0, 0.0);
                    for sy in top as usize..bottom.ceil() as usize {
                        for sx in left as usize..right.ceil() as usize {
                            let share = ((sy + 1) as f64).min(bottom) - (sy as f64).max(top);
                            let share = share * (((sx + 1) as f64).min(right) - (sx as f64).max(left));
                            sum += share * from.row(sy)[sx * from.parts + part] as f64;
                            weight += share;
                        }
                    }
                    made.push((sum / weight + 0.5) as u8);
                }
            }
        }
        made
    }

    #[test]
    fn a_smaller_picture_is_the_average_of_what_it_covers() {
        for parts in [1, 3, 4] {
            let bytes: Vec<u8> = (0..97 * 61 * parts).map(|n: usize| (n * n / 7 + n * 31) as u8).collect();
            let from = Pixels::new(97, 61, parts as i64, &bytes).unwrap();
            for (width, height) in [(97, 61), (96, 60), (50, 31), (13, 7), (1, 1), (97, 3)] {
                let (made, right) =
                    (from.resize(width, height).unwrap(), slowly(&from, width as usize, height as usize));
                assert_eq!(made.bytes.len(), right.len());
                assert!(
                    made.bytes.iter().zip(&right).all(|(a, b)| a.abs_diff(*b) <= 1),
                    "{width} x {height} x {parts}"
                );
            }
        }
    }

    #[test]
    fn a_picture_with_too_few_pixels_is_none() {
        assert!(Pixels::new(10, 10, 3, &[0; 299]).is_none());
        assert!(Pixels::new(i64::MAX, i64::MAX, 3, &[0; 299]).is_none());
        assert!(Pixels::new(-1, 10, 3, &[0; 299]).is_none());
        assert!(Pixels::new(10, 10, 2, &[0; 299]).is_none());
        assert!(Pixels::new(10, 10, 3, &[0; 300]).unwrap().resize(11, 5).is_none());
    }
}
