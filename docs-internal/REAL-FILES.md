# Files of other programs

What OddPDFs does with files that it did not make. The run "Real files" makes them on GitHub with nine programs or ways, and
`scripts/real/check.py` looks at the results. Start it again after every change to changing text or exporting.

## Changing text (run 51767002936, 4a67b51)
In each file up to 12 words are replaced, one after the other. A change is right when Poppler reads the new word where the old
one was, all other words are the same, and nothing else on the page looks different.

| File | Right | Refused | Wrong |
|---|---|---|---|
| Cairo | 11 | 1 | 0 |
| Chrome | 10 | 2 | 0 |
| Chrome, repacked by qpdf | 11 | 1 | 0 |
| Ghostscript | 11 | 1 | 0 |
| LibreOffice | 12 | 0 | 0 |
| LibreOffice, PDF/A | 11 | 0 | 0 |
| WeasyPrint | 10 | 2 | 0 |
| XeLaTeX | 11 | 1 | 0 |
| pdfLaTeX | 0 | 12 | 0 |

- Refused means that nothing was changed, and the app says why. Mostly the font in the file has no picture of a new letter.
- The pdfLaTeX file has letters that are small pictures without names. They can be found and copied, not changed.

## Exporting
Every word is in the text, Markdown, and Word files, except in the two LaTeX files, where the check says 93 and 87 percent.
No word is missing there. Poppler reads a word that is cut at the end of a line as two halves, and OddPDFs writes the whole
word. Poppler also reads "cient" where the pdfLaTeX file shows "Efficient", and OddPDFs reads the whole word.

What does not come out right:
- A table without lines whose rows stand far apart, as LibreOffice makes it from a web page, becomes lines of text.
- A table in the middle of a sentence, as in the LaTeX file, is cut into two.
