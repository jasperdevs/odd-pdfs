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

"$odd" merge merged.pdf a.pdf form.pdf a.pdf; check merged.pdf; has merged.pdf Привет
"$odd" pages pages.pdf a.pdf --pages 2,1,1; check pages.pdf
"$odd" rotate turned.pdf a.pdf 90; check turned.pdf
"$odd" fill filled.pdf form.pdf "name=Jörg Müller" yes=Yes; check filled.pdf; has filled.pdf "Jörg Müller"
"$odd" flatten flat.pdf filled.pdf; check flat.pdf; has flat.pdf "Jörg Müller"
"$odd" smaller small.pdf a.pdf strong; check small.pdf; has small.pdf Ελληνικά
"$odd" black-out black.pdf a.pdf 12345678; check black.pdf; has black.pdf Jane; hasnot black.pdf 12345678
ODDPDFS_NEW_PASSWORD='pä$$ 1' "$odd" lock locked.pdf a.pdf; check locked.pdf 'pä$$ 1'; has locked.pdf Привет 'pä$$ 1'
qpdf --is-encrypted locked.pdf
for bits in 40 128 256; do
  qpdf $([ $bits = 256 ] || echo --allow-weak-crypto) --encrypt user owner $bits -- a.pdf old.pdf
  ODDPDFS_PASSWORD=user "$odd" rotate old-$bits.pdf old.pdf 90; check old-$bits.pdf user; has old-$bits.pdf Jane user
done
qpdf --linearize a.pdf fast.pdf; "$odd" rotate fast-turned.pdf fast.pdf 90; check fast-turned.pdf
[ $failed = 0 ] && echo "Everything is in order."
exit $failed
