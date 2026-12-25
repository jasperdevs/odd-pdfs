# Pictures

Every picture of the app on the website is drawn in `src/components/Pictures.tsx`, so the site is complete without a single file. When there is a real picture, it takes the drawing's place by itself:

1. Name it after the place it is for, like `sign.webp`. `.webp`, `.png`, `.jpg` and `.gif` work.
2. Put it in `public/pictures/`.
3. Build the site.

They are 1200 by 800 (3 to 2), or larger in the same shape. `all-three` is 2400 by 1240. A picture that moves can have a second one that stands still, for people who asked for less motion: `sign-still.webp`.

Take them with made-up files, and nobody's real name, address or signature.

| Name | What it shows | Where |
| --- | --- | --- |
| `black-out` | Names and numbers blacked out, and a search that finds nothing | Home, features, blog |
| `sign` | A signature on the line, and the window it was drawn in | Home, features, blog |
| `reorder` | All pages, one being dragged | Home, features |
| `smaller` | The choices with the new size, before and after | Home, features |
| `scans` | A scanned letter with a word found in it | Home, features |
| `tabs` | Three files open | Features |
| `search` | The side panel with what was found | Features, blog |
| `contents` | The outline of a long file | Features |
| `dark-pages` | The same page white and dark | Features |
| `remembers` | A file that opens where it was closed | Features |
| `two-pages` | Two pages side by side | Features |
| `merge` | Several files that become one | Features |
| `split` | One file that becomes several | Features |
| `turn` | A page being turned, another deleted | Features |
| `insert` | A photo dropped between pages | Features |
| `extract` | Chosen pages in a new file | Features |
| `highlight` | Highlighted, underlined and struck out words | Features, blog |
| `draw` | A circle and an arrow on a plan | Features |
| `text` | Words typed onto a form that has no fields | Features, blog |
| `notes` | An open note | Features |
| `forms` | A form being filled in | Features |
| `password` | The question for a password | Features |
| `signed` | The warning before a digital signature breaks | Features, blog |
| `scripts` | A form whose program does not run | Features |
| `pictures-to-pdf` | Photos that become pages | Features |
| `pdf-to-pictures` | Pages that become pictures | Features |
| `print` | Printing | Features |
| `all-three` | The app on Windows, Linux and a Mac | Downloads, blog |

The window at the top of the home page is always drawn, because people can use it.

`public/assets/site/social.png` (1280 by 640) is what other websites show next to a link to this one.
