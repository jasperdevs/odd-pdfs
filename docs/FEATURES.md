# What the window does, in the terminal

Everything in the window of OddPDFs has a command. Where that makes no sense, this page says why. A test reads the
names of the menus, buttons, tools, and settings. It fails when one of them is not here.

[All commands with their options](COMMANDS.md)

| In the window | In the terminal |
| --- | --- |
| Open | `oddpdfs open`. Every other command takes files without opening them in the window. |
| All open files | A command takes the files it is given, so it has no list of open ones. |
| Remove from list, Clear list | `oddpdfs recent --remove` and `oddpdfs recent --clear`. `oddpdfs recent` shows the list. |
| Save, Save as | `-o` in every command that makes a file. |
| Print, This page | `oddpdfs print`, and `oddpdfs printers` for the names. |
| About this file, Name, Folder, Size, Pages, Page size, Made with, Created, Changed, Password, Not allowed, Digital signature | `oddpdfs info`. The title, author, subject, and keywords are changed with `oddpdfs about`. |
| Copy, Select all | `oddpdfs text` |
| Search, Find in the file, Match case, Whole words, Next, Previous | `oddpdfs find`, with `--exact` and `--whole-words` |
| Change text and pictures, Replace, Replace this one, Replace all | `oddpdfs change-text`, and `--pages` for only some of the pages |
| Color, Text size, Font, Bold, Whole paragraph | `oddpdfs change-look`, with `--line` or `--paragraph`, and `--move` for another place |
| Replace picture, Remove picture | `oddpdfs change-picture`, which also moves one. `oddpdfs page-pictures` lists them. |
| Save picture | `oddpdfs save-pictures`, which saves all of them |
| Copy a part as a picture | `oddpdfs pictures --area` |
| Crop pages, Crop all pages, Cut off white edges, Show whole pages again | `oddpdfs crop`, with `--area`, `--white`, or `--whole` |
| Chapter, Add a chapter, Add a chapter in it | `oddpdfs add-chapter`, with `--in` for a part of another one |
| Rename, Let it lead to where I am, Move up, Move down, Move into the one above, Move out | `oddpdfs change-chapter` |
| Make chapters from the headings | `oddpdfs find-chapters` |
| Delete chapter | `oddpdfs delete-chapters` |
| Link, Change link, Make a link | `oddpdfs add-link`, after `oddpdfs delete-links` when there is one already |
| Copy address | `oddpdfs links` prints the addresses |
| Remove link | `oddpdfs delete-links` |
| Form fields, Choices | `oddpdfs add-field` and `oddpdfs change-field` |
| Copy field, Paste field here | `oddpdfs add-field`, once for each |
| Delete field | `oddpdfs delete-fields` |
| Show what is in this chapter | `oddpdfs contents`, and `oddpdfs links` for the links on the pages |
| Merge files, Merge with other files, Pictures to PDF | `oddpdfs merge` |
| Up, Down, Remove, Add files, Add pages | The order of the files in `oddpdfs merge` and `oddpdfs add` |
| Split | `oddpdfs split` |
| Extract, Extract to a new file | `oddpdfs extract` |
| Delete, Delete all notes | `oddpdfs delete` for pages, and `oddpdfs delete-notes` for notes. All of them go with `--all`. |
| Duplicate | `oddpdfs duplicate` |
| Copy pages, Paste pages | `oddpdfs extract` for the pages, and `oddpdfs add` puts them into another file |
| Turn this page, Turn left, Turn right | `oddpdfs turn` |
| Arrange pages | `oddpdfs move` |
| Add a blank page | `oddpdfs blank` |
| Save pages as pictures, Copy as picture, Copy page as picture | `oddpdfs pictures` |
| Make smaller | `oddpdfs smaller` |
| Black out, Mark for black-out, Mark all for black-out | `oddpdfs black-out` |
| Remove all marks | A command has no marks, because it blacks out right away. |
| Make notes and forms fixed | `oddpdfs flatten`. A form is filled in with `oddpdfs fill`, and `oddpdfs fields` shows what is in it. |
| Make scanned pages searchable | `oddpdfs searchable`, and `oddpdfs languages` for the languages |
| Straighten scanned pages | `oddpdfs straighten` |
| Take it away | `oddpdfs unlock`. A password is set with `oddpdfs lock`. |
| Sign, New signature, Type, Photo, Style {0} | `oddpdfs sign`, and `oddpdfs signatures` for the ones that are kept |
| Highlight | `oddpdfs highlight` |
| Underline | `oddpdfs underline` |
| Strike out | `oddpdfs strike-out` |
| Note, Add a note here, Previous note, Next note | `oddpdfs note`, and `oddpdfs notes` for a list |
| Write text | `oddpdfs write` |
| Change text, Color, Text size, Font, Bold, Thickness, Fill with the color | `oddpdfs change-note`, which also moves a note, and the ends of a line or an arrow |
| Draw, Shapes, Rectangle, Oval, Line, Arrow | `oddpdfs draw`. A signature that is drawn needs a hand, so a command takes its picture. |
| Picture | `oddpdfs add-picture` |
| Stamp | `oddpdfs stamp` |
| Settings, Language, Size of the app, Your name, Use in the terminal, Open the files from last time, Remember files, Dark pages, Size of pages in new files, Two pages side by side, The first page alone, Look for updates by itself, Show what's new after an update, Reset all settings | `oddpdfs settings`, with `--reset` for all of them |
| Update | `oddpdfs update` |
| Open PDFs with OddPDFs | Windows and macOS let only their own settings change this. |
| Undo, Redo, Start over | A command never changes the file that it reads, so there is nothing to undo. |
| Full screen, Turn the view left, Turn the view right, Move the pages with the mouse | These only change how you look at the pages. Nothing in the file changes. |
| Read aloud, Read aloud from here, Pause, Sentence before, Next sentence, Stop reading aloud | `oddpdfs text` writes the text, and every system has a command that speaks. |
| Page numbers | `oddpdfs page-numbers`, with `{page}`, `{pages}`, `{date}`, and `{file}` in the text |
| Header and footer | `oddpdfs header-footer` |
| Watermark, A picture, Draft | `oddpdfs watermark` |
| Take it off again | `--remove`, such as in `oddpdfs watermark --remove`. The other two have it as well. |
| Several pages on a sheet | `oddpdfs sheets`, with `--booklet` for one to fold |
| Word document, Tables for a spreadsheet, Text, Markdown | `oddpdfs export`, which knows the kind from the name you give with `-o` |
| Copy as a table | `oddpdfs export` with a name that ends with `.csv` |
| Compare with another file, Another file | `oddpdfs compare` |
| Move to a new window | This only arranges the windows. |
| Select, Tools, Add, More, Back, Side panel, Close, Close others, Keyboard shortcuts, More settings of the printer | These only arrange the window, or open another one. |
| Zoom in, Zoom out, Fit width, Whole page, Larger pictures, Smaller pictures, Previous page, Next page | These only change what you see in the window. |
| Show in folder, Copy path | Every command writes the whole path of what it made. |
| Log of problems | The window writes this file. A command says right away what is wrong. |
| GitHub, Website, Discord, Support it | These are pages on the internet, and need a browser. |
