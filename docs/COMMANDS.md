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
| [`languages`](#languages) | Lists the languages that text in scanned pages can be read in. |
| [`lock`](#lock) | Puts a password on files, or changes it. |
| [`unlock`](#unlock) | Takes the password away. |
| [`sign`](#sign) | Puts a signature on a page. A digital signature with a certificate is something else. |
| [`signatures`](#signatures) | Lists the signatures that are kept on this computer, keeps a new one, or removes one. |
| [`highlight`](#highlight) | Highlights text. |
| [`underline`](#underline) | Underlines text. |
| [`strike-out`](#strike-out) | Strikes text out. |
| [`note`](#note) | Puts a note on a page that opens with a click. |
| [`write`](#write) | Writes text on a page. |
| [`draw`](#draw) | Draws a rectangle, an oval, a line, or an arrow, or draws with the pen. |
| [`add-picture`](#add-picture) | Puts a picture on a page. |
| [`change-note`](#change-note) | Changes the text or the place of a note. |
| [`delete-notes`](#delete-notes) | Deletes notes, signatures, and everything else that was put on the pages. |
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

Changes the text or the place of a note.

```
oddpdfs change-note FILE NUMBER
```

| Option | |
|---|---|
| `--text TEXT` | the new text |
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
oddpdfs change-note draft.pdf 1 --at 72,72 -o reviewed.pdf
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
| `--json` | write the result as JSON, one object on each line |
| `--quiet` | no progress and no notes, only results and errors |
| `-h, --help` | show how it works |

```
oddpdfs settings
oddpdfs settings dark-pages with-app
oddpdfs settings name "Jane Doe"
oddpdfs settings --json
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
| contents | `file`, `level`, `title`, `page`, `address` |
| links | `file`, `page`, `toPage`, `address`, `area` |
| fields | `file`, `name`, `kind`, `value`, `choices`, `page`, `readOnly`, `area` |
| notes | `file`, `number`, `page`, `kind`, `text`, `author`, `color`, `changed`, `area` |
| signatures | `number`, `kind`, `color` |
| languages | `language`, `name` |
| print | `file`, `printer`, `pages`, `copies`, `sent` |
| printers | `name`, `usual` |
| recent | `file`, `opened`, `page` |
| settings | `name`, `value`, `about`, `choices` |
| update | `version`, `newer`, `canUpdate` |
| an area | `left`, `top`, `width`, `height` |

Pages and numbers count from 1. Places are in points from the top left of the page, and 72 points are an inch. Sizes of files are in bytes.

Windows PowerShell 5.1 changes a file on its way through a pipe. PowerShell 7.4 and newer, the Command Prompt, and every other shell leave it as it is.
