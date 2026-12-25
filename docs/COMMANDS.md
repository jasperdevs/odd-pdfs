# The commands of OddPDFs

Made from the commands themselves. Don't edit it by hand.

`oddpdfs` reads, changes, signs, and blacks out PDFs.

| Command | |
|---|---|
| [`merge`](#merge) | Makes one PDF of PDFs and pictures, in this order. |
| [`split`](#split) | Makes several files of one. Each page becomes a file if you don't say more. |
| [`extract`](#extract) | Puts copies of some pages into a new file. |
| [`delete`](#delete) | Deletes pages. |
| [`move`](#move) | Moves pages to another place. |
| [`duplicate`](#duplicate) | Puts copies of pages behind them. |
| [`turn`](#turn) | Turns pages. |
| [`add`](#add) | Adds the pages of other PDFs, and pictures as pages. |
| [`blank`](#blank) | Adds an empty page. |
| [`pictures`](#pictures) | Saves pages as pictures. |
| [`smaller`](#smaller) | Makes files smaller. |
| [`black-out`](#black-out) | Takes text and pictures out for good and leaves black places. |
| [`fill`](#fill) | Fills in a form. |
| [`flatten`](#flatten) | Makes notes and forms a fixed part of the pages. |
| [`searchable`](#searchable) | Reads the text in scanned pages, so that it can be found and copied. |
| [`straighten`](#straighten) | Turns scanned pages that lie a little crooked. |
| [`languages`](#languages) | Lists the languages that text in scanned pages can be read in. |
| [`lock`](#lock) | Puts a password on files, or changes it. |
| [`unlock`](#unlock) | Takes the password away. |
| [`change-text`](#change-text) | Changes the text of the pages, in the font it is written in. |
| [`change-look`](#change-look) | Changes the color, the size, the font, or the place of text on the pages. |
| [`page-pictures`](#page-pictures) | Lists the pictures that are a part of the pages. |
| [`save-pictures`](#save-pictures) | Saves the pictures that are on the pages. |
| [`change-picture`](#change-picture) | Replaces, moves, or removes a picture that is a part of a page. |
| [`crop`](#crop) | Hides the edges of pages. They stay in the file. |
| [`stamp`](#stamp) | Puts a word in a frame on a page, such as Paid. |
| [`add-chapter`](#add-chapter) | Adds a chapter that leads to a page. |
| [`find-chapters`](#find-chapters) | Makes a chapter of every heading that is found by its look. |
| [`change-chapter`](#change-chapter) | Renames a chapter, moves it, or lets it lead to another page. |
| [`delete-chapters`](#delete-chapters) | Deletes chapters from the list. The pages stay. |
| [`add-link`](#add-link) | Puts a link on a page. |
| [`delete-links`](#delete-links) | Removes links. What is written there stays. |
| [`add-field`](#add-field) | Makes a field that can be filled in. |
| [`change-field`](#change-field) | Renames a field, moves it, or changes what a dropdown offers. |
| [`delete-fields`](#delete-fields) | Deletes fields of a form. |
| [`about`](#about) | Changes the title, the author, and what else a file says about itself. |
| [`page-numbers`](#page-numbers) | Writes page numbers on the pages. |
| [`header-footer`](#header-footer) | Writes the same text at the top or the bottom of the pages. {page}, {pages}, {date}, and {file} are filled in. |
| [`watermark`](#watermark) | Puts large, pale text or a picture on every page. |
| [`sheets`](#sheets) | Puts several pages on each sheet, or makes a booklet to fold. |
| [`compare`](#compare) | Finds what changed from one file to another. Ends with 0 for no changes, 1 for changes, and 2 when it can't compare. |
| [`sign`](#sign) | Puts a signature on a page. A digital signature with a certificate is something else. |
| [`signatures`](#signatures) | Lists the signatures that are kept on this computer, keeps a new one, or removes one. |
| [`highlight`](#highlight) | Highlights text. |
| [`underline`](#underline) | Underlines text. |
| [`strike-out`](#strike-out) | Strikes text out. |
| [`note`](#note) | Puts a note on a page that opens with a click. |
| [`write`](#write) | Writes text on a page. |
| [`draw`](#draw) | Draws a rectangle, an oval, a line, or an arrow, or draws with the pen. |
| [`add-picture`](#add-picture) | Puts a picture on a page. |
| [`change-note`](#change-note) | Changes the text, the look, or the place of a note. |
| [`delete-notes`](#delete-notes) | Deletes notes, signatures, and everything else that was put on the pages. |
| [`export`](#export) | Makes a Word file, Markdown, text, or tables of a PDF. |
| [`info`](#info) | Shows what a file says about itself. |
| [`text`](#text) | Writes the text of the pages. |
| [`find`](#find) | Finds text in files. |
| [`contents`](#contents) | Lists the chapters. |
| [`links`](#links) | Lists the links and where they go. |
| [`fields`](#fields) | Lists the fields of a form and what is in them. |
| [`notes`](#notes) | Lists the notes and everything else that was put on the pages. |
| [`print`](#print) | Prints files. |
| [`printers`](#printers) | Lists the printers. |
| [`open`](#open) | Opens files in the window. |
| [`recent`](#recent) | Lists the files that were open lately. |
| [`settings`](#settings) | Shows the settings, or changes one. |
| [`update`](#update) | Looks for a newer version and puts it in place. |
| [`completions`](#completions) | Writes completions for powershell, bash, zsh, or fish. |

Ends with 0 when it is done, 1 when something did not work, 2 when the command is wrong, 3 when nobody said yes, and 130 when it was stopped.

## merge

Makes one PDF of PDFs and pictures, in this order.

```
oddpdfs merge FILE...
```

| Option | |
|---|---|
| `--no-chapters` | no chapter for each file. The chapters inside of them stay |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs merge a.pdf b.pdf -o all.pdf
oddpdfs merge scan*.jpg -o scans.pdf
oddpdfs merge --files-from list.txt -o all.pdf
```

## split

Makes several files of one. Each page becomes a file if you don't say more.

```
oddpdfs split FILE
```

| Option | |
|---|---|
| `--every NUMBER` | this many pages in each file |
| `--pages PAGES` | each part becomes a file, such as 1-3,4-10,11 |
| `--chapters` | a file for every chapter |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs split book.pdf -o pages
oddpdfs split book.pdf --every 10 -o parts
oddpdfs split book.pdf --chapters -o chapters
```

## extract

Puts copies of some pages into a new file.

```
oddpdfs extract FILE
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs extract report.pdf --pages 2-4 -o part.pdf
oddpdfs extract report.pdf --pages 5,1 -o - > part.pdf
```

## delete

Deletes pages.

```
oddpdfs delete FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs delete report.pdf --pages 3,7-9 -o shorter.pdf
```

## move

Moves pages to another place.

```
oddpdfs move FILE
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--to PAGE` | the page they become, such as 1, or last |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs move report.pdf --pages 5-6 --to 1 -o report-new.pdf
```

## duplicate

Puts copies of pages behind them.

```
oddpdfs duplicate FILE
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs duplicate form.pdf --pages 1 -o forms.pdf
```

## turn

Turns pages.

```
oddpdfs turn FILE...
```

| Option | |
|---|---|
| `--to right\|left\|around` | which way. Right if you don't say |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs turn scan.pdf -o upright.pdf
oddpdfs turn *.pdf --to left --pages 1 -o turned/
```

## add

Adds the pages of other PDFs, and pictures as pages.

```
oddpdfs add FILE MORE...
```

| Option | |
|---|---|
| `--after PAGE` | behind this page. 0 is the front, and the end if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs add report.pdf cover.png --after 0 -o complete.pdf
oddpdfs add report.pdf annex.pdf -o complete.pdf
```

## blank

Adds an empty page.

```
oddpdfs blank FILE
```

| Option | |
|---|---|
| `--after PAGE` | behind this page. 0 is the front, and the end if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs blank report.pdf --after 1 -o report-new.pdf
```

## pictures

Saves pages as pictures.

```
oddpdfs pictures FILE...
```

| Option | |
|---|---|
| `--kind png\|jpeg` | png keeps every detail, jpeg makes smaller files |
| `--dpi NUMBER` | how sharp, from 36 to 1200. 150 if you don't say |
| `--area X,Y,WIDTH,HEIGHT` | only this part of each page, such as 20mm,20mm,80mm,50mm |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs pictures slides.pdf -o pictures
oddpdfs pictures slides.pdf --pages 1 -o cover.png
oddpdfs pictures *.pdf --kind jpeg --dpi 96 -o previews
```

## smaller

Makes files smaller.

```
oddpdfs smaller FILE...
```

| Option | |
|---|---|
| `--how light\|medium\|strong\|tidy` | light for printing, medium for mail, strong as small as it gets, and tidy keeps the look |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs smaller scan.pdf -o small.pdf
oddpdfs smaller *.pdf --how strong -o small/
oddpdfs smaller scan.pdf --how light -o small.pdf --dry-run --json
```

## black-out

Takes text and pictures out for good and leaves black places.

```
oddpdfs black-out FILE...
```

| Option | |
|---|---|
| `--text TEXT...` | every place where this stands |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--area AREA...` | a place on a page, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs black-out letter.pdf --text "Jane Doe" -o public.pdf
oddpdfs black-out letter.pdf --area 1:20mm,250mm,60mm,20mm -o public.pdf
oddpdfs black-out *.pdf --text 555-0100 --text jane@example.com -o public/
```

## fill

Fills in a form.

```
oddpdfs fill FILE [NAME=VALUE...]
```

| Option | |
|---|---|
| `--values FILE` | take names and values from this file with JSON, such as {"name": "Jane"} |
| `--flatten` | make the form a part of the pages, so that nobody changes it |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs fill form.pdf "name=Jane Doe" agree=on -o filled.pdf
oddpdfs fill form.pdf --values answers.json --flatten -o filled.pdf
```

## flatten

Makes notes and forms a fixed part of the pages.

```
oddpdfs flatten FILE...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs flatten filled.pdf -o fixed.pdf
oddpdfs flatten *.pdf -o fixed/
```

## searchable

Reads the text in scanned pages, so that it can be found and copied.

```
oddpdfs searchable FILE...
```

| Option | |
|---|---|
| `--language LANGUAGE` | the language of the text, such as en or de. The one of the system if you don't say |
| `--all` | also pages that have text already |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs searchable scan.pdf -o scan-text.pdf
oddpdfs searchable *.pdf --language de -o searchable/
```

## straighten

Turns scanned pages that lie a little crooked.

```
oddpdfs straighten FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs straighten scan.pdf -o scan-straight.pdf
oddpdfs straighten *.pdf --pages 1-3 -o straight/
```

## languages

Lists the languages that text in scanned pages can be read in.

```
oddpdfs languages
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs languages
oddpdfs languages --json
```

## lock

Puts a password on files, or changes it.

```
oddpdfs lock FILE...
```

| Option | |
|---|---|
| `--new-password-file FILE` | the new password is in this file. - reads the pipe |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs lock contract.pdf -o locked.pdf
oddpdfs lock *.pdf --new-password-file password.txt -o locked/
```

## unlock

Takes the password away.

```
oddpdfs unlock FILE...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs unlock locked.pdf -o open.pdf
oddpdfs unlock *.pdf --password-file password.txt -o open/
```

## change-text

Changes the text of the pages, in the font it is written in.

```
oddpdfs change-text FILE...
```

| Option | |
|---|---|
| `--find TEXT` | the text to change |
| `--with TEXT` | what to write instead |
| `--remove` | take the text away instead |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-text letter.pdf --find 2025 --with 2026 -o letter-2026.pdf
oddpdfs change-text *.pdf --find "Old Street 5" --with "New Street 7" -o moved/
```

## change-look

Changes the color, the size, the font, or the place of text on the pages.

```
oddpdfs change-look FILE...
```

| Option | |
|---|---|
| `--find TEXT` | the text to change |
| `--line` | the whole line it stands in, and not only these words |
| `--paragraph` | the whole paragraph, which is wrapped again when it has to be |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--size POINTS` | how large the letters are, from 1 to 300 |
| `--font FONT` | plain, book, or typewriter |
| `--bold` | bold letters |
| `--not-bold` | thin letters again |
| `--move X,Y` | how far its line goes right and down, such as 0,5mm or -20,0 |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-look letter.pdf --find "Final notice" --color red --bold -o letter-red.pdf
oddpdfs change-look flyer.pdf --find "Summer party" --line --size 32 -o flyer-new.pdf
oddpdfs change-look letter.pdf --find "Dear neighbors" --paragraph --move 0,10mm -o letter-new.pdf
```

## page-pictures

Lists the pictures that are a part of the pages.

```
oddpdfs page-pictures FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs page-pictures report.pdf
oddpdfs page-pictures report.pdf --pages 2 --json
```

## save-pictures

Saves the pictures that are on the pages.

```
oddpdfs save-pictures FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs save-pictures report.pdf -o pictures
oddpdfs save-pictures *.pdf --pages 1 -o covers
```

## change-picture

Replaces, moves, or removes a picture that is a part of a page.

```
oddpdfs change-picture FILE NUMBER
```

| Option | |
|---|---|
| `--with PICTURE` | another picture in its place |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--width LENGTH` | how wide, such as 150, 50mm, or 30% |
| `--remove` | take it off the page |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-picture report.pdf 2 --with logo.png -o report-new.pdf
oddpdfs change-picture report.pdf 2 --at 20mm,20mm --width 40mm -o report-new.pdf
oddpdfs change-picture report.pdf 2 --remove -o report-new.pdf
```

## crop

Hides the edges of pages. They stay in the file.

```
oddpdfs crop FILE...
```

| Option | |
|---|---|
| `--area X,Y,WIDTH,HEIGHT` | what stays, such as 20mm,20mm,170mm,257mm |
| `--white` | cut off white edges |
| `--whole` | show whole pages again |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs crop scan.pdf --white -o scan-cropped.pdf
oddpdfs crop slides.pdf --area 10%,10%,80%,80% --pages 2- -o slides-cropped.pdf
oddpdfs crop slides-cropped.pdf --whole -o slides.pdf
```

## stamp

Puts a word in a frame on a page, such as Paid.

```
oddpdfs stamp FILE...
```

| Option | |
|---|---|
| `--text TEXT` | the word, such as Paid |
| `--below TEXT` | a smaller line under it |
| `--date` | the date of today under it |
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--at X,Y` | the middle of the stamp, from the top left: 72,100, 20mm,30mm, or 50%,90% |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs stamp invoice.pdf --text Paid --date --color green -o paid.pdf
oddpdfs stamp *.pdf --text Draft --at 80%,8% -o drafts/
```

## add-chapter

Adds a chapter that leads to a page.

```
oddpdfs add-chapter FILE TITLE
```

| Option | |
|---|---|
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--in NUMBER` | a part of this chapter. oddpdfs contents lists the numbers |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs add-chapter book.pdf "The end" --page 40 -o book-new.pdf
oddpdfs add-chapter book.pdf Notes --page 12 --in 2 -o book-new.pdf
```

## find-chapters

Makes a chapter of every heading that is found by its look.

```
oddpdfs find-chapters FILE...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs find-chapters thesis.pdf -o thesis-chapters.pdf
oddpdfs find-chapters *.pdf -o chapters/
```

## change-chapter

Renames a chapter, moves it, or lets it lead to another page.

```
oddpdfs change-chapter FILE NUMBER
```

| Option | |
|---|---|
| `--title TITLE` | its new name |
| `--page PAGE` | the page that it leads to, such as 3 or last |
| `--to up\|down\|in\|out` | up or down in the list, into the one above, or out of the one it is in |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-chapter book.pdf 2.1 --title Water -o book-new.pdf
oddpdfs change-chapter book.pdf 3 --to up -o book-new.pdf
```

## delete-chapters

Deletes chapters from the list. The pages stay.

```
oddpdfs delete-chapters FILE NUMBER...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs delete-chapters book.pdf 2.1 4 -o book-new.pdf
```

## add-link

Puts a link on a page.

```
oddpdfs add-link FILE
```

| Option | |
|---|---|
| `--area AREA` | where, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--address ADDRESS` | a web or email address |
| `--to PAGE` | a page of this file, such as 3 or last |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs add-link flyer.pdf --area 1:20mm,250mm,60mm,10mm --address example.com -o flyer-link.pdf
oddpdfs add-link book.pdf --area 2:72,100,200,20 --to 5 -o book-link.pdf
```

## delete-links

Removes links. What is written there stays.

```
oddpdfs delete-links FILE [NUMBER...]
```

| Option | |
|---|---|
| `--all` | all of them |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs delete-links report.pdf 1 3 -o report-new.pdf
oddpdfs delete-links report.pdf --all -o report-new.pdf
```

## add-field

Makes a field that can be filled in.

```
oddpdfs add-field FILE NAME
```

| Option | |
|---|---|
| `--kind text\|long\|checkbox\|dropdown` | long has several lines. A text field if you don't say |
| `--area AREA` | where, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--choices LIST` | what a dropdown offers, with commas between |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs add-field form.pdf Town --area 1:20mm,60mm,70mm,8mm -o form-new.pdf
oddpdfs add-field form.pdf Size --kind dropdown --choices Small,Large --area 1:20mm,75mm,40mm,8mm -o form-new.pdf
```

## change-field

Renames a field, moves it, or changes what a dropdown offers.

```
oddpdfs change-field FILE NAME
```

| Option | |
|---|---|
| `--name NAME` | its new name |
| `--area AREA` | where, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--choices LIST` | what a dropdown offers, with commas between |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-field form.pdf Town --name City -o form-new.pdf
```

## delete-fields

Deletes fields of a form.

```
oddpdfs delete-fields FILE NAME...
```

| Option | |
|---|---|
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs delete-fields form.pdf Town Size -o form-new.pdf
```

## about

Changes the title, the author, and what else a file says about itself.

```
oddpdfs about FILE...
```

| Option | |
|---|---|
| `--title TEXT` | the title |
| `--author NAME` | who made it |
| `--subject TEXT` | what it is about |
| `--keywords TEXT` | words to find it with |
| `--remove title\|author\|subject\|keywords...` | take this away |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs about report.pdf --title "Report 2026" --author "Jane Doe" -o report-new.pdf
oddpdfs about *.pdf --remove author -o without-author/
```

## page-numbers

Writes page numbers on the pages.

```
oddpdfs page-numbers FILE...
```

| Option | |
|---|---|
| `--place bottom\|bottom-left\|bottom-right\|top\|top-left\|top-right` | where on the page. The bottom if you don't say |
| `--text TEXT` | what to write, such as "Page {page} of {pages}" |
| `--first NUMBER` | the number of the first of these pages. The one it has in the file if you don't say |
| `--not-first` | leave out the first of these pages, such as a cover |
| `--size POINTS` | how large the letters are, from 4 to 72 |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--distance LENGTH` | from the edge of the page, such as 36 or 12mm. Half an inch if you don't say, and less on small pages |
| `--remove` | take away the ones that this command added |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs page-numbers report.pdf -o numbered.pdf
oddpdfs page-numbers report.pdf --text "Page {page} of {pages}" --place bottom-right --not-first -o numbered.pdf
oddpdfs page-numbers numbered.pdf --remove -o plain.pdf
```

## header-footer

Writes the same text at the top or the bottom of the pages. {page}, {pages}, {date}, and {file} are filled in.

```
oddpdfs header-footer FILE...
```

| Option | |
|---|---|
| `--header TEXT` | in the middle at the top |
| `--header-left TEXT` | on the left at the top |
| `--header-right TEXT` | on the right at the top |
| `--footer TEXT` | in the middle at the bottom |
| `--footer-left TEXT` | on the left at the bottom |
| `--footer-right TEXT` | on the right at the bottom |
| `--first NUMBER` | the number of the first of these pages. The one it has in the file if you don't say |
| `--not-first` | leave out the first of these pages, such as a cover |
| `--size POINTS` | how large the letters are, from 4 to 72 |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--distance LENGTH` | from the edge of the page, such as 36 or 12mm. Half an inch if you don't say, and less on small pages |
| `--remove` | take away the ones that this command added |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs header-footer report.pdf --header-left "{file}" --header-right "{date}" -o report-new.pdf
oddpdfs header-footer *.pdf --footer "Confidential" -o marked/
oddpdfs header-footer report-new.pdf --remove -o report.pdf
```

## watermark

Puts large, pale text or a picture on every page.

```
oddpdfs watermark FILE...
```

| Option | |
|---|---|
| `--text TEXT` | what to write. \n begins a new line |
| `--picture FILE` | a picture instead of text |
| `--turn DEGREES` | how far it is turned. 45 for text, and 0 for a picture if you don't say |
| `--strength PERCENT` | how strong it is. 20 if you don't say |
| `--fill PERCENT` | how much of the page it takes. 80 for text, and 50 for a picture if you don't say |
| `--behind` | under what is on the page. A scan hides it then |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--remove` | take away the ones that this command added |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs watermark draft.pdf --text DRAFT -o marked.pdf
oddpdfs watermark offer.pdf --picture logo.png --strength 10 --behind -o offer-logo.pdf
oddpdfs watermark marked.pdf --remove -o draft.pdf
```

## sheets

Puts several pages on each sheet, or makes a booklet to fold.

```
oddpdfs sheets FILE
```

| Option | |
|---|---|
| `--per 2\|4\|6\|9\|16` | how many pages on each sheet. 2 if you don't say |
| `--booklet` | in the order of a booklet. Print it on both sides, turned at the short edge |
| `--paper a4\|letter` | how large the sheets are. Like the file if you don't say |
| `--frames` | a thin line around each page |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs sheets slides.pdf --per 4 -o handout.pdf
oddpdfs sheets story.pdf --booklet --paper a4 -o booklet.pdf
```

## compare

Finds what changed from one file to another. Ends with 0 for no changes, 1 for changes, and 2 when it can't compare.

```
oddpdfs compare OLD NEW
```

| Option | |
|---|---|
| `-o, --output PATH` | make a PDF with both side by side and every change marked. - writes to a pipe |
| `--only-changed` | leave out pages without changes in that PDF |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs compare contract-1.pdf contract-2.pdf
oddpdfs compare contract-1.pdf contract-2.pdf -o changes.pdf
oddpdfs compare old.pdf new.pdf --json
```

## sign

Puts a signature on a page. A digital signature with a certificate is something else.

```
oddpdfs sign FILE...
```

| Option | |
|---|---|
| `--picture FILE` | a photo or picture of the signature. The paper is taken away |
| `--text NAME` | a name, written like by hand |
| `--style NUMBER` | the handwriting for --text, 1 or 2 |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--kept NUMBER` | one that the window keeps. oddpdfs signatures lists them |
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--width LENGTH` | how wide, such as 150, 50mm, or 30% |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs sign contract.pdf --picture signature.jpg --page last --at 100,640 -o signed.pdf
oddpdfs sign contract.pdf --text "Jane Doe" --color blue --at 60%,85% -o signed.pdf
oddpdfs sign *.pdf --kept 1 -o signed/
```

## signatures

Lists the signatures that are kept on this computer, keeps a new one, or removes one.

```
oddpdfs signatures
```

| Option | |
|---|---|
| `--picture FILE` | keep the signature of this photo or picture |
| `--text NAME` | keep this name, written like by hand |
| `--style NUMBER` | the handwriting for --text, 1 or 2 |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--remove NUMBER` | forget this one |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs signatures
oddpdfs signatures --picture signature.jpg
oddpdfs signatures --remove 2 --yes
```

## highlight

Highlights text.

```
oddpdfs highlight FILE...
```

| Option | |
|---|---|
| `--text TEXT...` | every place where this stands |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--area AREA...` | a place on a page, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs highlight report.pdf --text total --color green -o marked.pdf
```

## underline

Underlines text.

```
oddpdfs underline FILE...
```

| Option | |
|---|---|
| `--text TEXT...` | every place where this stands |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--area AREA...` | a place on a page, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs underline report.pdf --text "by Friday" -o marked.pdf
```

## strike-out

Strikes text out.

```
oddpdfs strike-out FILE...
```

| Option | |
|---|---|
| `--text TEXT...` | every place where this stands |
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--area AREA...` | a place on a page, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs strike-out draft.pdf --text "old price" -o marked.pdf
```

## note

Puts a note on a page that opens with a click.

```
oddpdfs note FILE
```

| Option | |
|---|---|
| `--text TEXT` | what it says |
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs note draft.pdf --page 2 --text "Is this still true?" -o reviewed.pdf
```

## write

Writes text on a page.

```
oddpdfs write FILE
```

| Option | |
|---|---|
| `--text TEXT` | what to write. \n begins a new line |
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--width LENGTH` | how wide, such as 150, 50mm, or 30% |
| `--size POINTS` | how large the letters are, from 4 to 144 |
| `--font FONT` | plain, book, or typewriter |
| `--bold` | bold letters |
| `--side SIDE` | where the lines stand: left, middle, or right |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs write form.pdf --text "Jane Doe" --at 120,310 -o filled.pdf
oddpdfs write letter.pdf --text Copy --at 80%,20mm --size 24 --color red -o copy.pdf
oddpdfs write letter.pdf --text "Best wishes" --at 72,600 --font book --bold -o done.pdf
```

## draw

Draws a rectangle, an oval, a line, or an arrow, or draws with the pen.

```
oddpdfs draw SHAPE FILE
```

| Option | |
|---|---|
| `--from X,Y` | where it begins, from the top left: 72,100, 20mm,30mm, or 50%,90% |
| `--to X,Y` | where it ends |
| `--points POINTS...` | for the pen: the places it goes through, with spaces between them |
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--thickness POINTS` | how thick the line is, from 1 to 24 |
| `--fill` | fill a rectangle or an oval with its color, so that what is below still shows |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs draw rectangle plan.pdf --from 50,50 --to 200,120 --color red -o marked.pdf
oddpdfs draw arrow plan.pdf --page 2 --from 20%,20% --to 40%,35% -o marked.pdf
oddpdfs draw pen plan.pdf --points "50,50 80,90 120,60" -o marked.pdf
```

## add-picture

Puts a picture on a page.

```
oddpdfs add-picture FILE PICTURE
```

| Option | |
|---|---|
| `--page PAGE` | the page, such as 3 or last. The first one if you don't say |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--width LENGTH` | how wide, such as 150, 50mm, or 30% |
| `--author NAME` | who it is from. The name in the settings if you don't say |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs add-picture letter.pdf logo.png --at 20mm,15mm --width 40mm -o letter-logo.pdf
```

## change-note

Changes the text, the look, or the place of a note.

```
oddpdfs change-note FILE NUMBER
```

| Option | |
|---|---|
| `--text TEXT` | the new text |
| `--color COLOR` | a color of the window such as red, or a number such as #1F3FA8 |
| `--size POINTS` | how large the letters are, from 4 to 144 |
| `--font FONT` | plain, book, or typewriter |
| `--bold` | bold letters |
| `--side SIDE` | where the lines stand: left, middle, or right |
| `--not-bold` | thin letters again |
| `--fill` | fill a rectangle or an oval with its color |
| `--no-fill` | only its line |
| `--from X,Y` | where a line or an arrow begins |
| `--to X,Y` | where it ends |
| `--thickness POINTS` | how thick the lines are, from 1 to 24 |
| `--at X,Y` | where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90% |
| `--width LENGTH` | how wide, such as 150, 50mm, or 30% |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs change-note draft.pdf 3 --text "Done" -o reviewed.pdf
oddpdfs change-note draft.pdf 2 --color green -o reviewed.pdf
oddpdfs change-note draft.pdf 1 --at 72,72 -o reviewed.pdf
oddpdfs change-note plan.pdf 4 --to 300,120 -o reviewed.pdf
```

## delete-notes

Deletes notes, signatures, and everything else that was put on the pages.

```
oddpdfs delete-notes FILE [NUMBER...]
```

| Option | |
|---|---|
| `--all` | all of them |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs delete-notes draft.pdf 2 5 -o clean.pdf
oddpdfs delete-notes draft.pdf --all -o clean.pdf
```

## export

Makes a Word file, Markdown, text, or tables of a PDF.

```
oddpdfs export FILE...
```

| Option | |
|---|---|
| `--as word\|markdown\|text\|tables` | what to make. The ending of -o says it as well |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--no-pictures` | leave out photos and drawings |
| `--keep-headers` | keep what repeats at the top and bottom of pages |
| `-o, --output PATH` | where the result goes. - writes to a pipe |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs export report.pdf -o report.docx
oddpdfs export prices.pdf --pages 2-4 -o prices.csv
oddpdfs export *.pdf --as markdown -o texts
```

## info

Shows what a file says about itself.

```
oddpdfs info FILE...
```

| Option | |
|---|---|
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs info report.pdf
oddpdfs info *.pdf --json
cat report.pdf | oddpdfs info -
```

## text

Writes the text of the pages.

```
oddpdfs text FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs text report.pdf
oddpdfs text report.pdf --pages 2-4 > part.txt
oddpdfs text *.pdf --json
```

## find

Finds text in files.

```
oddpdfs find TEXT FILE...
```

| Option | |
|---|---|
| `--whole-words` | only as a word of its own |
| `--exact` | capital letters and accents have to be the same |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs find invoice *.pdf
oddpdfs find "Jane Doe" contract.pdf --exact
oddpdfs find total report.pdf --json
```

## contents

Lists the chapters.

```
oddpdfs contents FILE...
```

| Option | |
|---|---|
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs contents book.pdf
oddpdfs contents book.pdf --json
```

## links

Lists the links and where they go.

```
oddpdfs links FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs links report.pdf
oddpdfs links report.pdf --json
```

## fields

Lists the fields of a form and what is in them.

```
oddpdfs fields FILE...
```

| Option | |
|---|---|
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs fields form.pdf
oddpdfs fields form.pdf --json
```

## notes

Lists the notes and everything else that was put on the pages.

```
oddpdfs notes FILE...
```

| Option | |
|---|---|
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs notes contract.pdf
oddpdfs notes *.pdf --json
```

## print

Prints files.

```
oddpdfs print FILE...
```

| Option | |
|---|---|
| `--printer NAME` | which printer. The usual one if you don't say |
| `--pages PAGES` | only these pages, such as 1-3,7 or 5- |
| `--copies NUMBER` | how many, from 1 to 999 |
| `--sides one\|both\|short` | one side, both sides, or both sides turned at the short edge |
| `--size real\|paper` | always the real size, or as large as the paper |
| `-o, --output PATH` | the file, for a printer that writes one |
| `--password-file FILE` | the password of the PDF is in this file. - reads the pipe |
| `--files-from FILE` | take the names from this file, one on each line. - reads a pipe |
| `--yes` | don't ask, the answer is yes |
| `--dry-run` | show what would happen, and change nothing |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs print report.pdf
oddpdfs print *.pdf --printer Office --sides both
oddpdfs print report.pdf --pages 1-3 --copies 2
```

## printers

Lists the printers.

```
oddpdfs printers
```

| Option | |
|---|---|
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs printers
oddpdfs printers --json
```

## open

Opens files in the window.

```
oddpdfs open [FILE...]
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
oddpdfs open report.pdf
oddpdfs open
```

## recent

Lists the files that were open lately.

```
oddpdfs recent
```

| Option | |
|---|---|
| `--remove FILE...` | take this one off the list |
| `--clear` | forget all of them |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs recent
oddpdfs recent --remove report.pdf
oddpdfs recent --clear --yes
```

## settings

Shows the settings, or changes one.

```
oddpdfs settings [NAME] [VALUE]
```

| Option | |
|---|---|
| `--reset` | all of them as on the first day |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs settings
oddpdfs settings dark-pages with-app
oddpdfs settings name "Jane Doe"
oddpdfs settings --json
oddpdfs settings --reset --yes
```

## update

Looks for a newer version and puts it in place.

```
oddpdfs update
```

| Option | |
|---|---|
| `--check` | only say whether there is one |
| `--yes` | don't ask, the answer is yes |
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs update --check
oddpdfs update
```

## completions

Writes completions for powershell, bash, zsh, or fish.

```
oddpdfs completions SHELL
```

| Option | |
|---|---|
| `-h, --help` | show how it works |

```
oddpdfs completions powershell >> $PROFILE
oddpdfs completions bash > ~/.local/share/bash-completion/completions/oddpdfs
oddpdfs completions zsh > ~/.zfunc/_oddpdfs
oddpdfs completions fish > ~/.config/fish/completions/oddpdfs.fish
```

## Passwords

A password is never a part of the command, because others on the same computer could read it there. It comes from a file with `--password-file`, from the pipe with `--password-file -`, or from the variable `ODDPDFS_PASSWORD`. For a new password it is `--new-password-file` and `ODDPDFS_NEW_PASSWORD`. In a terminal, `oddpdfs` asks for it.

## What --json writes

One object on each line. These names stay as they are. New ones may come.

| Command | Names |
| --- | --- |
| every command that makes a file | `file`, `pages`, `bytes`, `written`, `bytesBefore`, `stillReadableOn` |
| info | `file`, `bytes`, `pages`, `paper`, `width`, `height`, `title`, `author`, `subject`, `madeWith`, `created`, `changed`, `hasPassword`, `notAllowed`, `signatures`, `fields`, `notes`, `scannedPages` |
| text | `file`, `page`, `text` |
| find | `file`, `page`, `text`, `line`, `areas` |
| contents | `file`, `level`, `title`, `page`, `address`, `number` |
| links | `file`, `page`, `toPage`, `address`, `area`, `number` |
| fields | `file`, `name`, `kind`, `value`, `choices`, `page`, `readOnly`, `area` |
| page-pictures | `file`, `number`, `page`, `width`, `height`, `area` |
| notes | `file`, `number`, `page`, `kind`, `text`, `author`, `color`, `changed`, `area` |
| signatures | `number`, `kind`, `color` |
| languages | `language`, `name` |
| print | `file`, `printer`, `pages`, `copies`, `sent` |
| printers | `name`, `usual` |
| recent | `file`, `opened`, `page` |
| settings | `name`, `value`, `about`, `choices` |
| update | `version`, `newer`, `canUpdate` |
| compare | `kind`, `before`, `after`, `oldPlaces`, `newPlaces` |
| a place | `page`, `areas` |
| an area | `left`, `top`, `width`, `height` |

Pages and numbers count from 1. Places are in points from the top left of the page, and 72 points are an inch. Sizes of files are in bytes.

Windows PowerShell 5.1 changes a file on its way through a pipe. PowerShell 7.4 and newer, the Command Prompt, and every other shell leave it as it is.
