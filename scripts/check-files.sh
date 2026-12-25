#!/bin/bash
# Makes files with the command line and has other programs check them. Runs on Linux, with qpdf, mutool and pdftotext.
set -e
cd "$(dirname "$0")/.."
odd="$PWD/src/OddPdfs.Cli/bin/Debug/net9.0/oddpdfs"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"

python3 - <<'PY'
from reportlab.pdfgen import canvas
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
pdfmetrics.registerFont(TTFont('DejaVu', '/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf'))
c = canvas.Canvas('a.pdf')
c.setFont('DejaVu', 18); c.drawString(72, 700, 'Привет Größe Ελληνικά'); c.bookmarkPage('a'); c.addOutlineEntry('Start', 'a'); c.showPage()
c.setFont('Helvetica', 12); c.drawString(72, 700, 'Account 12345678 belongs to Jane'); c.linkAbsolute('x', 'a', (72, 600, 100, 620)); c.showPage()
c.save()
c = canvas.Canvas('form.pdf')
c.acroForm.textfield(name='name', x=120, y=710, width=200, height=24); c.acroForm.checkbox(name='yes', x=120, y=660); c.showPage(); c.save()
PY

failed=0
check() { # file password
  qpdf --check ${2:+--password="$2"} "$1" > log 2>&1 || { echo "qpdf does not like $1:"; cat log; failed=1; }
  mutool draw ${2:+-p "$2"} -o /dev/null "$1" > log 2>&1 && ! grep -v "ICC support" log | grep -iE "error|warning" || { echo "MuPDF does not like $1:"; cat log; failed=1; }
}
has() { pdftotext ${3:+-upw "$3"} "$1" - | grep -q "$2" || { echo "$1 does not show: $2"; failed=1; }; }
hasnot() { ! qpdf --qdf --object-streams=disable "$1" - | grep -aq "$2" || { echo "$1 still has: $2"; failed=1; }; ! pdftotext "$1" - | grep -q "$2" || { echo "$1 still shows: $2"; failed=1; }; }

"$odd" merge a.pdf form.pdf a.pdf -o merged.pdf; check merged.pdf; has merged.pdf Привет
"$odd" extract a.pdf --pages 2,1,1 -o pages.pdf; check pages.pdf
"$odd" turn a.pdf -o turned.pdf; check turned.pdf
"$odd" fill form.pdf "name=Jörg Müller" yes=on -o filled.pdf; check filled.pdf; has filled.pdf "Jörg Müller"
"$odd" flatten filled.pdf -o flat.pdf; check flat.pdf; has flat.pdf "Jörg Müller"
"$odd" smaller a.pdf --how strong -o small.pdf; check small.pdf; has small.pdf Ελληνικά
"$odd" black-out a.pdf --text 12345678 -o black.pdf; check black.pdf; has black.pdf Jane; hasnot black.pdf 12345678
"$odd" highlight a.pdf --text Account -o - | "$odd" note - --page 2 --text "Größe" -o noted.pdf; check noted.pdf
"$odd" draw oval a.pdf --from 10%,10% --to 50%,30% -o drawn.pdf; check drawn.pdf
"$odd" blank a.pdf -o blank.pdf; "$odd" add blank.pdf form.pdf --after 1 -o added.pdf; check added.pdf
"$odd" pictures a.pdf --pages 1 -o page.png; "$odd" merge page.png a.pdf -o with-picture.pdf; check with-picture.pdf
"$odd" sign a.pdf --picture page.png --at 100,100 -o signed.pdf; check signed.pdf
ODDPDFS_NEW_PASSWORD='pä$$ 1' "$odd" lock a.pdf -o locked.pdf; check locked.pdf 'pä$$ 1'; has locked.pdf Привет 'pä$$ 1'
qpdf --is-encrypted locked.pdf
echo 'pä$$ 1' | "$odd" unlock locked.pdf --password-file - -o unlocked.pdf; check unlocked.pdf; if qpdf --is-encrypted unlocked.pdf; then echo "unlocked.pdf still has a password"; failed=1; fi
for bits in 40 128 256; do
  qpdf $([ $bits = 256 ] || echo --allow-weak-crypto) --encrypt user owner $bits -- a.pdf old.pdf
  ODDPDFS_PASSWORD=user "$odd" turn old.pdf -o old-$bits.pdf; check old-$bits.pdf user; has old-$bits.pdf Jane user
done
qpdf --linearize a.pdf fast.pdf; "$odd" turn fast.pdf -o fast-turned.pdf; check fast-turned.pdf
[ $failed = 0 ] && echo "Everything is in order."
exit $failed
