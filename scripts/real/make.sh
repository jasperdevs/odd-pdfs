#!/bin/bash
# Writes the same made-up pages with other programs, on Linux: LibreOffice, LaTeX, Chrome, Cairo, WeasyPrint, Ghostscript, Typst.
set -e
to=$(realpath -m "$1"); mkdir -p "$to"; work=$(mktemp -d); trap 'rm -rf "$work"' EXIT; cd "$work"

cat > page.html <<'H'
<!doctype html><html lang="en"><meta charset="utf-8"><title>The town library</title>
<style>body{font:12pt/1.5 "DejaVu Serif",serif}h1,h2{font-family:"DejaVu Sans",sans-serif}table{border-collapse:collapse}td,th{border:1px solid #888;padding:4px 10px}.two{columns:2}</style>
<h1>The town library</h1>
<p>The library opened its doors again in <b>September</b>, after eleven months of careful repairs. Visitors find brighter rooms, quieter corners, and a small garden behind the reading hall.</p>
<p>Membership costs nothing for children, <i>students</i>, and everybody older than sixty. Everyone else pays twelve dollars each year, which mostly covers postage.</p>
<h2>Opening hours</h2>
<table><tr><th>Day</th><th>Morning</th><th>Afternoon</th></tr><tr><td>Monday</td><td>closed</td><td>14:00 to 18:30</td></tr><tr><td>Wednesday</td><td>9:15 to 12:00</td><td>13:00 to 19:45</td></tr><tr><td>Saturday</td><td>10:00 to 13:30</td><td>shut</td></tr></table>
<h2>Borrowing</h2><ul><li>Novels stay with you for four weeks.</li><li>Films have to come back within seven days.</li><li>Maps never leave the building, sorry.</li></ul>
<div class="two"><p>Our oldest volume describes a voyage along the northern coast. The captain complained about fog, biscuits, and his brother, roughly in that order. Scholars travel from abroad to study its margins, where somebody drew remarkably good whales.</p><p>Volunteers meet on Thursday evenings. Bring patience, warm socks, and an opinion about commas. Coffee is provided, although nobody claims that it deserves the name. Größe, Žižkov, Łódź, and naïve façades are welcome.</p></div></html>
H
soffice --headless --convert-to odt:writerweb8_writer page.html > /dev/null 2>&1 && soffice --headless --convert-to pdf page.odt > /dev/null 2>&1 && mv page.pdf "$to/LibreOffice.pdf" || echo "no LibreOffice file"
soffice --headless --convert-to docx page.odt > /dev/null 2>&1 && soffice --headless --convert-to 'pdf:writer_pdf_Export:{"SelectPdfVersion":{"type":"long","value":"1"}}' page.docx > /dev/null 2>&1 && mv page.pdf "$to/LibreOffice PDF-A.pdf" || echo "no PDF/A"
google-chrome --headless --no-sandbox --disable-gpu --print-to-pdf="$to/Chrome.pdf" "file://$work/page.html" > /dev/null 2>&1 || echo "no Chrome file"
weasyprint page.html "$to/WeasyPrint.pdf" > /dev/null 2>&1 || echo "no WeasyPrint file"
python3 - "$to/Cairo.pdf" <<'P' || echo "no Cairo file"
import re, sys, gi
gi.require_version("Pango", "1.0"); gi.require_version("PangoCairo", "1.0")
from gi.repository import Pango, PangoCairo
import cairo
text = re.sub(r"\s*\n\s*", "\n", re.sub(r"<[^>]+>", "\n", re.sub(r"(?s)<style>.*?</style>|<title>.*?</title>", "", re.sub(r"</?[bi]>", "", open("page.html", encoding="utf8").read())))).strip()
surface = cairo.PDFSurface(sys.argv[1], 595, 842); c = cairo.Context(surface); y = 50
for part in text.split("\n"):
    layout = PangoCairo.create_layout(c); layout.set_width(480 * Pango.SCALE); layout.set_font_description(Pango.FontDescription("DejaVu Sans 11")); layout.set_text(part, -1)
    height = layout.get_pixel_size()[1]
    if y + height > 790: c.show_page(); y = 50
    c.move_to(55, y); PangoCairo.show_layout(c, layout); y += height + 8
c.show_page(); surface.finish()
P
for engine in pdflatex xelatex; do
  [ $engine = pdflatex ] && fonts='\usepackage[T1]{fontenc}\usepackage[utf8]{inputenc}' || fonts='\usepackage{fontspec}'
  cat > page.tex <<T
\\documentclass[11pt,twocolumn]{article}$fonts
\\begin{document}\\title{On quiet machines}\\author{A. Writer}\\maketitle
\\section{Introduction}Efficient devices rarely announce themselves. We measured \$x^2 + y^2 = z^2\$ under difficult conditions, and found affordable solutions. The first office officially refused, while a second confirmed our findings after fifteen weeks.
\\section{Method}Samples were weighed, washed, dried, and photographed. Temperature stayed below forty degrees. \\textbf{Nothing exploded}, which surprised the insurers. Readers with stronger nerves may consult the appendix.
\\begin{tabular}{lrr}Machine & Noise & Price\\\\ \\hline Harbour & 31 & 1200\\\\ Meadow & 28 & 950\\\\ Lantern & 45 & 310\\end{tabular}
\\section{Results}The quietest candidate whispered at twenty decibels. It also stopped working, and we recommend neither conclusion. Future studies should include cheaper batteries, longer cables, and somebody who understands them.
\\end{document}
T
  $engine -interaction=batchmode page.tex > /dev/null 2>&1 || true; [ -f page.pdf ] && mv page.pdf "$to/$engine.pdf" || echo "no $engine file"
done
gs -q -dNOPAUSE -dBATCH -sDEVICE=pdfwrite -sOutputFile="$to/Ghostscript.pdf" "$to/LibreOffice.pdf" || echo "no Ghostscript file"
qpdf --object-streams=generate --linearize "$to/Chrome.pdf" "$to/Chrome, repacked.pdf" || true
ls -la "$to"
