//! The heavy work with pictures. The PDF itself is read and written in C#.
#![forbid(unsafe_code)]

mod jpeg;
mod pack;
mod pixels;

use odd_border::{Answer, Ask, Call, Kind, Result, Trouble, engine};
use pixels::Pixels;

engine! { pack, page, png, jpeg, resize, photo }

/// The pixels of a picture that comes from C#: width, height, colors of each pixel, and all of them in rows.
fn picture<'a>(ask: &mut Ask<'a>) -> Result<Pixels<'a>> {
    let (width, height, parts) = (ask.number()?, ask.number()?, ask.number()?);
    Pixels::new(width, height, parts, ask.bytes()?).ok_or_else(|| Trouble::new(Kind::Damaged, "size of a picture"))
}

/// Packs pixels without losing anything, as PDF and PNG have them: each row says how it differs from the one above.
fn pack(ask: &mut Ask, call: &Call) -> Result<Answer> {
    Ok(Answer::new().bytes(&pack::pack(&picture(ask)?, call)?))
}

/// A page as a picture, in blue, green, red, and nothing: exact, or as a photo where that is much smaller.
/// Gives the number of colors, whether it is a photo, and the packed picture.
fn page(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let page = picture(ask)?;
    if page.parts != 4 {
        return Err(Trouble::new(Kind::Damaged, "colors of a page"));
    }
    let is_gray = page.is_gray();
    let mut flat = page.without_fourth(is_gray);
    let exact = pack::pack(&flat, call)?;
    // A photo of a page with so little on it is not much smaller, and takes most of the time.
    let is_full = exact.len() >= 400_000 && exact.len() >= page.width * page.height / 16;
    if is_full {
        if is_gray {
            flat = page.without_fourth(false);
        }
        if let Ok(photo) = jpeg::write(&flat, 88)
            && photo.len() * 10 <= exact.len() * 7
        {
            return Ok(Answer::new().number(3).yes(true).bytes(&photo));
        }
    }
    Ok(Answer::new().number(if is_gray { 1 } else { 3 }).yes(false).bytes(&exact))
}

/// A PNG. Its pixels are packed the same way.
fn png(ask: &mut Ask, call: &Call) -> Result<Answer> {
    Ok(Answer::new().bytes(&pack::png(&picture(ask)?, call)?))
}

fn jpeg(ask: &mut Ask, _: &Call) -> Result<Answer> {
    let quality = ask.number()?;
    Ok(Answer::new().bytes(&jpeg::write(&picture(ask)?, quality.clamp(1, 100) as u8)?))
}

fn resize(ask: &mut Ask, _: &Call) -> Result<Answer> {
    let (width, height) = (ask.number()?, ask.number()?);
    let made = picture(ask)?.resize(width, height).ok_or_else(|| Trouble::new(Kind::Damaged, "size of a picture"))?;
    Ok(Answer::new().bytes(&made.bytes))
}

/// A JPEG that is opened, made smaller, and written again. Gives nothing when it can't be opened, or is not what was
/// said about it.
fn photo(ask: &mut Ask, call: &Call) -> Result<Answer> {
    let (width, height, parts) = (ask.number()?, ask.number()?, ask.number()?);
    let (new_width, new_height, quality) = (ask.number()?, ask.number()?, ask.number()?);
    let Some(opened) = jpeg::read(ask.bytes()?, width, height, parts) else { return Ok(Answer::new().yes(false)) };
    call.check()?;
    let small =
        if (new_width, new_height) == (width, height) { Some(opened) } else { opened.resize(new_width, new_height) };
    let small = small.ok_or_else(|| Trouble::new(Kind::Damaged, "size of a picture"))?;
    Ok(Answer::new().yes(true).bytes(&jpeg::write(&small, quality.clamp(1, 100) as u8)?))
}
