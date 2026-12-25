# Files of other programs

What OddPDFs does with files that it did not make. The run "Real files" makes them on GitHub with nine programs or ways, and
`scripts/real/check.py` looks at the results. Start it again after every change to changing text or exporting.

## Changing text (run 51778181997, 0e5d3f1)
In each file up to 12 words are replaced, one after the other. A change is right when Poppler reads the new word where the old
one was, all other words are the same, and nothing else on the page looks different. Every third time the new text is five
words longer, so the words behind it have to go on in the next lines, and nothing may lie over something else.

| File | Right | Refused | Wrong | Long ones | of them without room |
|---|---|---|---|---|---|
| Cairo | 12 | 0 | 0 | 4 | 3 |
| Chrome | 12 | 0 | 0 | 4 | 0 |
| Chrome, repacked by qpdf | 12 | 0 | 0 | 4 | 0 |
| Ghostscript | 11 | 1 | 0 | 4 | 1 |
| LibreOffice | 12 | 0 | 0 | 4 | 0 |
| LibreOffice, PDF/A | 11 | 0 | 0 | 4 | 1 |
| WeasyPrint | 12 | 0 | 0 | 4 | 0 |
| XeLaTeX | 11 | 1 | 0 | 4 | 0 |
| pdfLaTeX | 0 | 12 | 0 | 0 | 0 |

- Without room means that the paragraph is full and the next one follows closely. Then the last line gets too long, also over
  the edge of the paper, and OddPDFs says so.
- Refused means that nothing was changed, and the app says why. Mostly the font in the file has no picture of a new letter.
- The pdfLaTeX file has letters that are small pictures without names. They can be found and copied, not changed.

## Exporting
Every word is in the text, Markdown, and Word files, except in the two LaTeX files, where the check says 93 and 87 percent.
No word is missing there. Poppler reads a word that is cut at the end of a line as two halves, and OddPDFs writes the whole
word. Poppler also reads "cient" where the pdfLaTeX file shows "Efficient", and OddPDFs reads the whole word.

What does not come out right:
- A table without lines whose rows stand far apart, as LibreOffice makes it from a web page, becomes lines of text.
- A table in the middle of a sentence, as in the LaTeX file, is cut into two.
