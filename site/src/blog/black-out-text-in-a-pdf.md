---
title: How to black out text in a PDF so it is really gone
description: A black box over a name often leaves the name in the file. Here is how to remove it on Windows, Mac, and Linux, and how to check that it worked.
date: 2026-12-24
order: 1
group: Guides
picture: black-out
---
Use a tool that is made for it, usually called "Redact". A black rectangle from the drawing tools is not enough: the words are still under it, and anyone can copy them out.

![Names and numbers blacked out on a page, and a search that finds nothing](black-out)

## Why a black box is not enough

A PDF is not a picture of a page. It is a list of things to put on the page: this text here, that line there. If you draw a black box on top, the list just gets longer. The text is still in it.

So someone can select the line, copy it, and paste it somewhere else. They don't need special software for that.

This keeps going wrong for people who should know better. In January 2019, lawyers of Paul Manafort filed a document with black bars in a court in the US. Reporters copied the text from under them. In December 2025 the same thing happened with files from the US Justice Department.

## What works

- **Adobe Acrobat Pro** has a Redact tool. It is in the paid plan, not in the free Acrobat Reader.
- **PDFgear** is free, for Windows and Mac. Use "Redact", not the highlighter in black.
- **Stirling PDF** is free for this, for Windows, Mac, and Linux.
- **Preview** is on every Mac. Open the Markup tools and pick "Redaction Selection". It is final once you close the file, so make a copy first. Apple says that entries in the table of contents are not removed.

[OddPDFs](/) will do it too, on Windows, Mac, and Linux. It is our own app, and it is not out yet.

## Without any of these

Turn the page into a picture, and cover the text in that.

1. Take a screenshot of the page.
2. Draw a solid black box over the text. Don't use blur.
3. Save it as a picture, and turn that into a PDF.

It works because a picture has no text in it. The price is that nothing on the page can be searched or copied any more.

Printing the page, using a black pen, and scanning it again works too, as long as the pen really covers the ink. Hold the paper against a light to see.

## Check it before you send it

Always do this with the finished file, whatever you used:

1. Close it, and open it again.
2. Search for the name that you removed. Nothing should be found.
3. Press [[Ctrl+A]] to select everything, copy it, and paste it into an empty document. Read what is there.
4. Look at the properties of the file. The title and the author can give a name away too.
5. Look for the name in other places: the file name, bookmarks, notes, headers, and the last page.

## Questions

### Can someone undo a real black-out?

No. If the text was taken out of the file, there is nothing left to bring back. But an older copy of the file still has it, so be careful which one you send.

### Can someone guess the word from the size of the box?

Sometimes. A short box between two known words fits only a few names. Make the box longer than the word, or black out the whole line.

### Is white text or a white box fine?

No. It is the same mistake in another color.

## Sources

- [Vice: Paul Manafort's lawyers forgot how to redact](https://www.vice.com/en/article/paul-manafort-russia-case-redaction-fail), January 2019
- [Daring Fireball on the files of the Justice Department](https://daringfireball.net/linked/2025/12/23/trump-doj-pdf-redactions), December 2025
- [Apple: annotate and redact a PDF in Preview](https://support.apple.com/guide/preview/annotate-a-pdf-prvw11580/mac)
- [Adobe: what is in which plan](https://www.adobe.com/acrobat/pricing/compare-versions.html)
- [PDFgear: how to redact a PDF](https://www.pdfgear.com/pdf-editor-reader/how-to-redact-a-pdf.htm)
- [Stirling PDF: its tools](https://docs.stirlingpdf.com/)

All of them were read on December 24, 2026.
