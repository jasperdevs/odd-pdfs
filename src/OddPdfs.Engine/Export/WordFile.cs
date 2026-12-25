using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>
/// Writes a document for Word. What it looks like is said once, in its styles, so that somebody can change all headings at
/// once. Word repairs or refuses a file where one element comes before another, so the order in here is the one of its schema.
/// </summary>
public static class WordFile
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Wp = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing",
        A = "http://schemas.openxmlformats.org/drawingml/2006/main", Pic = "http://schemas.openxmlformats.org/drawingml/2006/picture", Package = "http://schemas.openxmlformats.org/package/2006/";

    /// <summary>Writes these pages of a PDF.</summary>
    /// <param name="pages">Counted from 0.</param>
    /// <exception cref="Format.PdfFormatException" />
    public static void Write(Stream output, PdfView view, IReadOnlyList<int> pages, ExportOptions options, CancellationToken stop = default) =>
        Write(output, view, DocumentLayout.Read(view, pages, options, joins: true, stop: stop), options.Pictures, null, stop);

    internal static void Write(Stream output, PdfView view, DocumentLayout layout, bool withPictures, Action<double>? progress, CancellationToken stop)
    {
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        new Writer(zip, view, layout, withPictures, progress, stop).Write();
    }

    /// <summary>Paper of one size, with the pages on it.</summary>
    private sealed record Section(double Width, double Height, List<PageLayout> Pages)
    {
        public double Left, Top, Right, Bottom;
        public double Room => Width - Left - Right;
        public double Tall => Height - Top - Bottom;
    }

    /// <summary>How the text of one kind looks. Only what is different is said again in the text.</summary>
    private sealed record Look(double Size, string Font, bool IsBold, bool IsItalic, int Color);

    private sealed record ListState(int Id, ListMark Last);

    private sealed class Writer(ZipArchive zip, PdfView view, DocumentLayout layout, bool withPictures, Action<double>? progress, CancellationToken stop)
    {
        private readonly List<(string Id, string Kind, string Target, bool IsOutside)> _links = [];
        private readonly Dictionary<string, string> _addresses = [];
        private readonly Dictionary<Picture, (string Id, int Number)> _pictures = new(ReferenceEqualityComparer.Instance);
        private readonly List<(ListKind Kind, string Around)> _kinds = [];
        private readonly List<(int Kind, int Level, int Start)> _lists = [];
        private readonly ListState?[] _open = new ListState?[9];
        private Look _body = new(11, "Arial", false, false, 0), _cell = new(11, "Arial", false, false, 0);
        private readonly Look[] _headings = new Look[4];
        private XmlWriter _xml = null!;

        public void Write()
        {
            ReadLooks();
            // The kinds of all files come first, as Word writes them itself.
            Part("[Content_Types].xml", xml =>
            {
                xml.WriteStartElement("Types", Package + "content-types");
                void Add(string element, string name, string value, string kind)
                {
                    xml.WriteStartElement(element, Package + "content-types");
                    xml.WriteAttributeString(name, value);
                    xml.WriteAttributeString("ContentType", kind);
                    xml.WriteEndElement();
                }

                Add("Default", "Extension", "rels", "application/vnd.openxmlformats-package.relationships+xml");
                Add("Default", "Extension", "xml", "application/xml");
                Add("Default", "Extension", "png", "image/png");
                Add("Default", "Extension", "jpg", "image/jpeg");
                const string word = "application/vnd.openxmlformats-officedocument.wordprocessingml.";
                Add("Override", "PartName", "/word/document.xml", word + "document.main+xml");
                Add("Override", "PartName", "/word/styles.xml", word + "styles+xml");
                Add("Override", "PartName", "/word/numbering.xml", word + "numbering+xml");
                Add("Override", "PartName", "/word/settings.xml", word + "settings+xml");
                Add("Override", "PartName", "/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml");
                xml.WriteEndElement();
            });
            Relations("_rels/.rels", [("rId1", R + "/officeDocument", "word/document.xml", false), ("rId2", Package + "relationships/metadata/core-properties", "docProps/core.xml", false)]);
            WriteAbout();
            _links.AddRange([("rId1", R + "/styles", "styles.xml", false), ("rId2", R + "/numbering", "numbering.xml", false), ("rId3", R + "/settings", "settings.xml", false)]);
            WritePictures();
            Part("word/document.xml", WriteDocument);
            Part("word/styles.xml", WriteStyles);
            Part("word/numbering.xml", WriteNumbering);
            Part("word/settings.xml", xml =>
            {
                xml.WriteStartElement("w", "settings", W);
                Empty(xml, "defaultTabStop", ("val", "720"));
                xml.WriteStartElement("compat", W);
                // Without it, Word takes the file for one of 2007 and says so in its title.
                Empty(xml, "compatSetting", ("name", "compatibilityMode"), ("uri", "http://schemas.microsoft.com/office/word"), ("val", "15"));
                xml.WriteEndElement();
                xml.WriteEndElement();
            });
            Relations("word/_rels/document.xml.rels", _links);
        }

        // Files in the package

        private void Part(string name, Action<XmlWriter> write)
        {
            stop.ThrowIfCancellationRequested();
            using var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
            using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            xml.WriteStartDocument(true);
            write(xml);
        }

        private void Relations(string name, IEnumerable<(string Id, string Kind, string Target, bool IsOutside)> links) => Part(name, xml =>
        {
            xml.WriteStartElement("Relationships", Package + "relationships");
            foreach (var (id, kind, target, isOutside) in links)
            {
                xml.WriteStartElement("Relationship", Package + "relationships");
                xml.WriteAttributeString("Id", id);
                xml.WriteAttributeString("Type", kind);
                xml.WriteAttributeString("Target", target);
                if (isOutside)
                    xml.WriteAttributeString("TargetMode", "External");
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        });

        private void WriteAbout() => Part("docProps/core.xml", xml =>
        {
            const string dc = "http://purl.org/dc/elements/1.1/", properties = Package + "metadata/core-properties";
            xml.WriteStartElement("cp", "coreProperties", properties);
            xml.WriteElementString("dc", "title", dc, Valid(view.GetAbout("Title")));
            xml.WriteElementString("dc", "creator", dc, Valid(view.GetAbout("Author")));
            xml.WriteEndElement();
        });

        private void WritePictures()
        {
            if (!withPictures)
                return;
            var all = layout.Pages.SelectMany(page => page.Blocks).OfType<Picture>().ToList();
            foreach (var picture in all)
            {
                stop.ThrowIfCancellationRequested();
                var (data, isPhoto) = ExportJob.PictureOf(view, picture);
                int number = _pictures.Count + 1;
                string name = $"media/image{number}{(isPhoto ? ".jpg" : ".png")}", id = $"rId{_links.Count + 1}";
                using (var stream = zip.CreateEntry("word/" + name, CompressionLevel.NoCompression).Open())
                    stream.Write(data);
                _links.Add((id, R + "/image", name, false));
                _pictures[picture] = (id, number);
                progress?.Invoke(number / (double)all.Count);
            }
        }

        // Small helpers

        /// <summary>XML has no place for some letters, not even in a hidden form.</summary>
        private static string Valid(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (XmlConvert.IsXmlChar(text[i]))
                    continue;
                if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
                {
                    i++;
                    continue;
                }

                var kept = new StringBuilder(text[..i]);
                for (; i < text.Length; i++)
                    if (XmlConvert.IsXmlChar(text[i]))
                        kept.Append(text[i]);
                    else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i]))
                        kept.Append(text[i]).Append(text[++i]);
                return kept.ToString();
            }

            return text;
        }

        private static string N(double number) => ((long)Math.Round(number)).ToString(CultureInfo.InvariantCulture);

        /// <summary>Word measures in twentieths of a point.</summary>
        private static string Twips(double points) => N(points * 20);
        private static string Hex(int color) => color.ToString("X6", CultureInfo.InvariantCulture);

        private static void Empty(XmlWriter xml, string name, params ReadOnlySpan<(string Name, string Value)> values)
        {
            xml.WriteStartElement(name, W);
            foreach (var (key, value) in values)
                xml.WriteAttributeString("w", key, W, value);
            xml.WriteEndElement();
        }

        // How it looks

        private void ReadLooks()
        {
            var plain = layout.Paragraphs.Where(paragraph => paragraph.Level == 0).ToList();
            string font = layout.BodyFont.Length > 0 ? layout.BodyFont : "Arial";
            _body = Common(plain, new Look(layout.BodySize, font, false, false, 0)) with { IsBold = false, IsItalic = false };
            var cells = layout.Tables.SelectMany(table => table.Rows).Where(row => !row.IsHeader).SelectMany(row => row.Cells).SelectMany(cell => cell.Paragraphs);
            _cell = Common(cells, _body) with { IsBold = false, IsItalic = false };
            for (int level = 1; level <= 3; level++)
                _headings[level] = Common(layout.Paragraphs.Where(paragraph => paragraph.Level == level), new Look(Math.Max(_body.Size, 18 - level * 2), _body.Font, true, false, 0));
        }

        private Look Common(IEnumerable<Paragraph> paragraphs, Look otherwise)
        {
            var counts = new Dictionary<Look, int>();
            foreach (var run in paragraphs.SelectMany(paragraph => paragraph.Runs).Where(run => run.Address is null))
            {
                var look = new Look(run.Size, run.Font, run.IsBold, run.IsItalic, ColorOf(run.Color, null));
                counts[look] = counts.GetValueOrDefault(look) + run.Text.Length;
            }

            if (counts.Count == 0)
                return otherwise;
            var most = counts.MaxBy(count => count.Value).Key;
            return most with { Font = most.Font.Length > 0 ? most.Font : otherwise.Font };
        }

        /// <summary>Black that is a little gray is black. White letters are only kept where something dark is behind them.</summary>
        private static int ColorOf(int color, int? fill)
        {
            int red = color >> 16 & 255, green = color >> 8 & 255, blue = color & 255, light = (red * 299 + green * 587 + blue * 114) / 1000;
            if (Math.Max(red, Math.Max(green, blue)) < 60)
                return 0;
            return light > 200 && fill is null ? 0 : color;
        }

        private void WriteStyles(XmlWriter xml)
        {
            xml.WriteStartElement("w", "styles", W);
            xml.WriteStartElement("docDefaults", W);
            xml.WriteStartElement("rPrDefault", W);
            WriteLook(xml, _body, null);
            xml.WriteEndElement();
            xml.WriteStartElement("pPrDefault", W);
            xml.WriteEndElement();
            xml.WriteEndElement();

            // How much paper is between lines and between paragraphs.
            var plain = layout.Paragraphs.Where(paragraph => paragraph.Level == 0 && paragraph.Mark is null).ToList();
            var pitches = plain.Where(paragraph => paragraph.Pitch > 0 && paragraph.Size == _body.Size).Select(paragraph => paragraph.Pitch / paragraph.Size).Order().ToList();
            double pitch = pitches.Count == 0 ? 1.2 : pitches[pitches.Count / 2];
            // A font is about this much higher than its size says.
            double line = Math.Clamp(pitch / 1.17, 0.95, 2);
            line = line < 1.08 ? 1 : Math.Round(line, 2);
            var gaps = layout.Pages.SelectMany(page => page.Blocks.Zip(page.Blocks.Skip(1))).Where(pair => pair is { First: Paragraph { Level: 0 }, Second: Paragraph { Level: 0, Mark: null } }).Select(pair => ((Paragraph)pair.Second).Gap).Order().ToList();
            double gap = gaps.Count == 0 ? 6 : Math.Clamp(Math.Round(gaps[gaps.Count / 2]), 0, 14);

            void Style(string id, string name, string? basedOn, string? next, Action? paragraph, Look? look, string kind = "paragraph", bool isUsual = false, int order = 0)
            {
                xml.WriteStartElement("style", W);
                xml.WriteAttributeString("w", "type", W, kind);
                if (isUsual)
                    xml.WriteAttributeString("w", "default", W, "1");
                xml.WriteAttributeString("w", "styleId", W, id);
                Empty(xml, "name", ("val", name));
                if (basedOn is not null)
                    Empty(xml, "basedOn", ("val", basedOn));
                if (next is not null)
                    Empty(xml, "next", ("val", next));
                Empty(xml, "uiPriority", ("val", N(order)));
                if (kind != "table")
                    xml.WriteElementString("qFormat", W, null);
                if (paragraph is not null)
                {
                    xml.WriteStartElement(kind == "table" ? "tblPr" : "pPr", W);
                    paragraph();
                    xml.WriteEndElement();
                }

                if (look is not null)
                    WriteLook(xml, look, null);
                xml.WriteEndElement();
            }

            Style("Normal", "Normal", null, null, () => Empty(xml, "spacing", ("after", Twips(gap)), ("line", N(line * 240)), ("lineRule", "auto")), null, isUsual: true);
            for (int level = 1; level <= 3; level++)
            {
                int now = level;
                Style($"Heading{level}", $"heading {level}", "Normal", "Normal", () =>
                {
                    Empty(xml, "keepNext");
                    Empty(xml, "keepLines");
                    Empty(xml, "spacing", ("before", Twips(level switch { 1 => 16, 2 => 12, _ => 10 })), ("after", Twips(level == 1 ? 6 : 4)), ("line", "240"), ("lineRule", "auto"));
                    Empty(xml, "outlineLvl", ("val", N(now - 1)));
                }, _headings[level], order: 9);
            }

            Style("ListParagraph", "List Paragraph", "Normal", null, () =>
            {
                Empty(xml, "ind", ("left", "720"));
                Empty(xml, "contextualSpacing");
            }, null, order: 34);
            Style("TableText", "Table Text", "Normal", null, () => Empty(xml, "spacing", ("before", "20"), ("after", "20"), ("line", "240"), ("lineRule", "auto")), _cell, order: 40);
            xml.WriteStartElement("style", W);
            xml.WriteAttributeString("w", "type", W, "character");
            xml.WriteAttributeString("w", "styleId", W, "Hyperlink");
            Empty(xml, "name", ("val", "Hyperlink"));
            Empty(xml, "uiPriority", ("val", "99"));
            xml.WriteStartElement("rPr", W);
            Empty(xml, "color", ("val", "0563C1"));
            Empty(xml, "u", ("val", "single"));
            xml.WriteEndElement();
            xml.WriteEndElement();
            Style("TableNormal", "Normal Table", null, null, () =>
            {
                Empty(xml, "tblInd", ("w", "0"), ("type", "dxa"));
                xml.WriteStartElement("tblCellMar", W);
                foreach (var (side, width) in ((string, string)[])[("top", "0"), ("left", "108"), ("bottom", "0"), ("right", "108")])
                    Empty(xml, side, ("w", width), ("type", "dxa"));
                xml.WriteEndElement();
            }, null, "table", isUsual: true, order: 99);
            Style("TableGrid", "Table Grid", "TableNormal", null, () =>
            {
                xml.WriteStartElement("tblBorders", W);
                foreach (string side in (string[])["top", "left", "bottom", "right", "insideH", "insideV"])
                    Empty(xml, side, ("val", "single"), ("sz", "4"), ("space", "0"), ("color", "A6A6A6"));
                xml.WriteEndElement();
            }, null, "table", order: 39);
            xml.WriteEndElement();
        }

        /// <param name="than">What is said already.</param>
        private static void WriteLook(XmlWriter xml, Look look, Look? than, TextRun? run = null, bool isFromTheRight = false)
        {
            bool isLink = run?.Address is not null;
            xml.WriteStartElement("rPr", W);
            if (isLink)
                Empty(xml, "rStyle", ("val", "Hyperlink"));
            if (look.Font.Length > 0 && look.Font != than?.Font)
                Empty(xml, "rFonts", ("ascii", Valid(look.Font)), ("hAnsi", Valid(look.Font)), ("cs", Valid(look.Font)));
            void Switch(string name, bool now, bool before)
            {
                if (now == before)
                    return;
                foreach (string one in (string[])[name, name + "Cs"])
                    if (now)
                        Empty(xml, one);
                    else
                        Empty(xml, one, ("val", "0"));
            }

            Switch("b", look.IsBold, than?.IsBold ?? false);
            Switch("i", look.IsItalic, than?.IsItalic ?? false);
            if (look.Color != (than?.Color ?? 0) && !isLink)
                Empty(xml, "color", ("val", look.Color == 0 ? "auto" : Hex(look.Color)));
            if (look.Size != than?.Size)
            {
                string size = N(Math.Clamp(look.Size, 1, 800) * 2);
                Empty(xml, "sz", ("val", size));
                Empty(xml, "szCs", ("val", size));
            }

            if (run is { Raised: not 0 })
                Empty(xml, "vertAlign", ("val", run.Raised > 0 ? "superscript" : "subscript"));
            if (isFromTheRight)
                Empty(xml, "rtl");
            xml.WriteEndElement();
        }

        private void WriteNumbering(XmlWriter xml)
        {
            xml.WriteStartElement("w", "numbering", W);
            for (int kind = 0; kind < _kinds.Count; kind++)
            {
                var (list, around) = _kinds[kind];
                xml.WriteStartElement("abstractNum", W);
                xml.WriteAttributeString("w", "abstractNumId", W, N(kind));
                Empty(xml, "multiLevelType", ("val", "hybridMultilevel"));
                for (int level = 0; level < 9; level++)
                {
                    xml.WriteStartElement("lvl", W);
                    xml.WriteAttributeString("w", "ilvl", W, N(level));
                    Empty(xml, "start", ("val", "1"));
                    Empty(xml, "numFmt", ("val", list switch { ListKind.Bullet => "bullet", ListKind.SmallLetter => "lowerLetter", ListKind.LargeLetter => "upperLetter", ListKind.SmallRoman => "lowerRoman", _ => "decimal" }));
                    Empty(xml, "lvlText", ("val", list == ListKind.Bullet ? ((string[])["\u2022", "\u25E6", "\u25AA"])[level % 3] : around.Replace("%", $"%{level + 1}")));
                    Empty(xml, "lvlJc", ("val", "left"));
                    xml.WriteStartElement("pPr", W);
                    Empty(xml, "ind", ("left", N(360 * (level + 1) + 72)), ("hanging", "360"));
                    xml.WriteEndElement();
                    if (list == ListKind.Bullet)
                    {
                        // The dot has to be in the font, whatever the text is written in.
                        xml.WriteStartElement("rPr", W);
                        Empty(xml, "rFonts", ("ascii", "Arial"), ("hAnsi", "Arial"), ("cs", "Arial"), ("hint", "default"));
                        xml.WriteEndElement();
                    }

                    xml.WriteEndElement();
                }

                xml.WriteEndElement();
            }

            for (int i = 0; i < _lists.Count; i++)
            {
                var (kind, level, start) = _lists[i];
                xml.WriteStartElement("num", W);
                xml.WriteAttributeString("w", "numId", W, N(i + 1));
                Empty(xml, "abstractNumId", ("val", N(kind)));
                xml.WriteStartElement("lvlOverride", W);
                xml.WriteAttributeString("w", "ilvl", W, N(level));
                Empty(xml, "startOverride", ("val", N(start)));
                xml.WriteEndElement();
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        // The text

        private List<Section> Sections()
        {
            var sections = new List<Section>();
            foreach (var page in layout.Pages)
            {
                if (!page.Blocks.Any(IsShown))
                    continue;
                // Word knows paper up to 22 inches.
                double fit = Math.Min(1, 1584 / Math.Max(page.Width, page.Height)), width = Math.Max(72, page.Width * fit), height = Math.Max(72, page.Height * fit);
                if (sections.Count == 0 || Math.Abs(sections[^1].Width - width) > 3 || Math.Abs(sections[^1].Height - height) > 3)
                    sections.Add(new Section(width, height, []));
                sections[^1].Pages.Add(page);
            }

            foreach (var section in sections)
            {
                var areas = section.Pages.Select(page => page.Blocks.Where(block => block is not Picture && IsShown(block)).Select(block => block.Area).ToList()).Where(page => page.Count > 0).ToList();
                double most = Math.Min(section.Width, section.Height) * 0.2;
                double Side(Func<List<RectD>, double> of, double otherwise, double limit)
                {
                    // Nearly the smallest one, so that one page that is different doesn't decide for all.
                    var all = areas.Select(of).Order().ToList();
                    return Math.Clamp(all.Count == 0 ? otherwise : all[all.Count / 10], Math.Min(28, most), limit);
                }

                section.Left = Side(page => page.Min(area => area.Left), 28, Math.Max(most, 28));
                section.Right = Side(page => section.Width - page.Max(area => area.Right), 28, Math.Max(section.Left, 28));
                section.Top = Side(page => page.Min(area => area.Top), 28, Math.Min(90, most));
                // A page that is not full says nothing about the paper below it.
                section.Bottom = Side(page => section.Height - page.Max(area => area.Bottom), 28, Math.Min(72, most));
            }

            return sections;
        }

        private bool IsShown(Block block) => block is not Picture picture || _pictures.ContainsKey(picture);

        private void WriteDocument(XmlWriter xml)
        {
            _xml = xml;
            xml.WriteStartElement("w", "document", W);
            xml.WriteAttributeString("xmlns", "r", null, R);
            xml.WriteAttributeString("xmlns", "wp", null, Wp);
            xml.WriteAttributeString("xmlns", "a", null, A);
            xml.WriteAttributeString("xmlns", "pic", null, Pic);
            xml.WriteStartElement("body", W);
            var sections = Sections();
            for (int i = 0; i < sections.Count; i++)
                WriteSection(sections[i], i == sections.Count - 1);
            if (sections.Count == 0)
            {
                xml.WriteElementString("p", W, null);
                WritePaper(new Section(612, 792, []) { Left = 72, Top = 72, Right = 72, Bottom = 72 });
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        private void WriteSection(Section section, bool isLast)
        {
            PageLayout? before = null;
            Block? last = null;
            foreach (var page in section.Pages)
            {
                stop.ThrowIfCancellationRequested();
                var blocks = page.Blocks.Where(IsShown).ToList();
                for (int i = 0; i < blocks.Count; i++)
                {
                    var block = blocks[i];
                    bool isNewPage = i == 0 && before is not null && NeedsNewPage(before, page);
                    var end = !isLast && ReferenceEquals(page, section.Pages[^1]) && i == blocks.Count - 1 ? section : null;
                    if (block is Table table)
                    {
                        if (last is Table || isNewPage)
                            WriteGap(isNewPage, null);
                        WriteTable(table, section);
                        // Word needs a paragraph at the end of the file, and to say where one paper ends.
                        if (end is not null || isLast && ReferenceEquals(page, section.Pages[^1]) && i == blocks.Count - 1)
                            WriteGap(false, end);
                    }
                    else if (block is Picture picture)
                        WritePicture(picture, section, isNewPage, end);
                    else if (block is Paragraph paragraph)
                        WriteParagraph(paragraph, section, isNewPage, end, isAfterTable: last is Table);
                    if (block is not Paragraph { Mark: not null } and not Paragraph { Indent: > 0, Level: 0 })
                        Array.Clear(_open);
                    last = block;
                }

                before = page;
            }

            if (isLast)
                WritePaper(section);
        }

        /// <summary>Text flows from page to page, and only what somebody put on a page of its own gets one.</summary>
        private bool NeedsNewPage(PageLayout before, PageLayout page)
        {
            if (page.GoesOn)
                return false;
            var (last, first) = (before.Blocks.Where(IsShown).ToList(), page.Blocks.First(IsShown));
            if (first is Picture { IsWholePage: true } || last[^1] is Picture { IsWholePage: true } || first is Paragraph { Level: 1 })
                return true;
            // A table or paragraph that began further up was joined with what came after it.
            double bottom = last.Max(block => block.Page == before.Page ? block.Area.Bottom : before.Height);
            return bottom < before.Height * (first is Paragraph { Level: 2 } ? 0.8 : 0.68);
        }

        private void WritePaper(Section section)
        {
            _xml.WriteStartElement("sectPr", W);
            if (section.Width > section.Height)
                Empty(_xml, "pgSz", ("w", Twips(section.Width)), ("h", Twips(section.Height)), ("orient", "landscape"));
            else
                Empty(_xml, "pgSz", ("w", Twips(section.Width)), ("h", Twips(section.Height)));
            Empty(_xml, "pgMar", ("top", Twips(section.Top)), ("right", Twips(section.Right)), ("bottom", Twips(section.Bottom)), ("left", Twips(section.Left)), ("header", Twips(Math.Min(36, section.Top / 2))), ("footer", Twips(Math.Min(36, section.Bottom / 2))), ("gutter", "0"));
            _xml.WriteEndElement();
        }

        /// <summary>An empty line that is hardly there.</summary>
        private void WriteGap(bool isNewPage, Section? end)
        {
            _xml.WriteStartElement("p", W);
            _xml.WriteStartElement("pPr", W);
            if (isNewPage)
                Empty(_xml, "pageBreakBefore");
            Empty(_xml, "spacing", ("before", "0"), ("after", "0"), ("line", "120"), ("lineRule", "exact"));
            if (end is not null)
                WritePaper(end);
            _xml.WriteEndElement();
            _xml.WriteEndElement();
        }

        private void WriteParagraph(Paragraph paragraph, Section section, bool isNewPage, Section? end, bool isAfterTable = false, bool isInCell = false, int? fill = null)
        {
            _xml.WriteStartElement("p", W);
            _xml.WriteStartElement("pPr", W);
            var look = isInCell ? _cell : paragraph.Level > 0 ? _headings[paragraph.Level] : _body;
            if (isInCell || paragraph.Level > 0 || paragraph.Mark is not null)
                Empty(_xml, "pStyle", ("val", isInCell ? "TableText" : paragraph.Level > 0 ? $"Heading{paragraph.Level}" : "ListParagraph"));
            if (isNewPage)
                Empty(_xml, "pageBreakBefore");
            if (paragraph.Mark is { } mark)
            {
                _xml.WriteStartElement("numPr", W);
                Empty(_xml, "ilvl", ("val", N(mark.Level)));
                Empty(_xml, "numId", ("val", N(ListOf(mark))));
                _xml.WriteEndElement();
            }

            if (paragraph.Runs.Any(run => run.Text.Contains('\t')))
            {
                _xml.WriteStartElement("tabs", W);
                if (paragraph.HasDots)
                    Empty(_xml, "tab", ("val", "right"), ("leader", "dot"), ("pos", Twips(section.Room)));
                else
                    Empty(_xml, "tab", ("val", "right"), ("pos", Twips(section.Room)));
                _xml.WriteEndElement();
            }

            if (paragraph.IsRightToLeft)
                Empty(_xml, "bidi");
            bool isPlain = paragraph is { Level: 0, Mark: null } && !isInCell;
            if (isAfterTable && isPlain)
                Empty(_xml, "spacing", ("before", "200"));
            else if (isPlain && paragraph.HasDots)
                Empty(_xml, "spacing", ("after", "40"));
            double indent = Math.Min(paragraph.Indent, section.Room * 0.6);
            if (isPlain && (indent > 0 || paragraph.FirstLine != 0))
            {
                if (paragraph.FirstLine < 0)
                    Empty(_xml, "ind", ("left", Twips(indent)), ("hanging", Twips(-paragraph.FirstLine)));
                else
                    Empty(_xml, "ind", ("left", Twips(indent)), ("firstLine", Twips(paragraph.FirstLine)));
            }

            // Left and right change places in a paragraph from right to left, so the start needs no word in either.
            if (paragraph.Side != TextSide.Start)
                Empty(_xml, "jc", ("val", paragraph.Side switch { TextSide.Center => "center", TextSide.Both => "both", _ => paragraph.IsRightToLeft ? "left" : "right" }));
            if (end is not null)
                WritePaper(end);
            _xml.WriteEndElement();

            for (int i = 0; i < paragraph.Runs.Count;)
            {
                string? address = paragraph.Runs[i].Address;
                string? id = address is null ? null : IdOf(address);
                if (id is not null)
                {
                    _xml.WriteStartElement("hyperlink", W);
                    _xml.WriteAttributeString("r", "id", R, id);
                }

                for (; i < paragraph.Runs.Count && paragraph.Runs[i].Address == address; i++)
                    WriteRun(id is null ? paragraph.Runs[i] with { Address = null } : paragraph.Runs[i], look, fill);
                if (id is not null)
                    _xml.WriteEndElement();
            }

            _xml.WriteEndElement();
        }

        private void WriteRun(TextRun run, Look style, int? fill)
        {
            var look = new Look(run.Size, run.Font.Length > 0 ? run.Font : style.Font, run.IsBold, run.IsItalic, ColorOf(run.Color, fill));
            foreach (var (text, isFromTheRight) in Directions(Valid(run.Text)))
            {
                _xml.WriteStartElement("r", W);
                if (look != style || run.Address is not null || run.Raised != 0 || isFromTheRight)
                    WriteLook(_xml, look, style, run, isFromTheRight);
                var parts = text.Split('\t');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0)
                        _xml.WriteElementString("tab", W, null);
                    if (parts[i].Length == 0)
                        continue;
                    _xml.WriteStartElement("t", W);
                    if (parts[i][0] == ' ' || parts[i][^1] == ' ')
                        _xml.WriteAttributeString("xml", "space", null, "preserve");
                    _xml.WriteString(parts[i]);
                    _xml.WriteEndElement();
                }

                _xml.WriteEndElement();
            }
        }

        /// <summary>Word wants to be told which letters run from right to left. Spaces and signs belong to what is before them.</summary>
        private static IEnumerable<(string Text, bool IsFromTheRight)> Directions(string text)
        {
            if (!text.Any(TextRepair.IsFromTheRight))
            {
                yield return (text, false);
                yield break;
            }

            int start = 0;
            bool? now = null;
            for (int i = 0; i < text.Length; i++)
            {
                bool isRight = TextRepair.IsFromTheRight(text[i]);
                if (!isRight && !char.IsLetter(text[i]))
                    continue;
                if (now is { } before && before != isRight)
                {
                    yield return (text[start..i], before);
                    start = i;
                }

                now = isRight;
            }

            yield return (text[start..], now ?? false);
        }

        /// <returns>Null for an address that Word would not open.</returns>
        private string? IdOf(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var to) || to.Scheme is not ("http" or "https" or "mailto" or "ftp" or "tel"))
                return null;
            string target;
            try
            {
                target = to.AbsoluteUri;
            }
            catch (UriFormatException)
            {
                return null;
            }

            if (!Uri.IsWellFormedUriString(target, UriKind.Absolute))
                return null;
            if (_addresses.TryGetValue(target, out var id))
                return id;
            id = $"rId{_links.Count + 1}";
            _links.Add((id, R + "/hyperlink", Valid(target), true));
            return _addresses[target] = id;
        }

        /// <summary>The list that goes on with this number, or a new one.</summary>
        private int ListOf(ListMark mark)
        {
            for (int deeper = mark.Level + 1; deeper < _open.Length; deeper++)
                _open[deeper] = null;
            if (_open[mark.Level] is { } open && open.Last.Kind == mark.Kind && open.Last.Around == mark.Around && (mark.Kind == ListKind.Bullet || mark.Number == open.Last.Number + 1))
            {
                _open[mark.Level] = open with { Last = mark };
                return open.Id;
            }

            int kind = _kinds.IndexOf((mark.Kind, mark.Around));
            if (kind < 0)
            {
                kind = _kinds.Count;
                _kinds.Add((mark.Kind, mark.Around));
            }

            // All lists with dots are the same one.
            int same = mark.Kind == ListKind.Bullet ? _lists.FindIndex(list => list.Kind == kind && list.Level == mark.Level) : -1;
            if (same < 0)
            {
                same = _lists.Count;
                _lists.Add((kind, mark.Level, Math.Max(0, mark.Number)));
            }

            _open[mark.Level] = new ListState(same + 1, mark);
            return same + 1;
        }

        private void WriteTable(Table table, Section section)
        {
            double all = table.Widths.Sum(), fit = Math.Min(1, section.Room / Math.Max(1, all));
            // A cell needs a little paper at its sides, which text without lines around it does not have in the PDF.
            if (!table.HasLines)
                fit = Math.Min(section.Room / Math.Max(1, all), 1.05);
            var widths = table.Widths.Select(width => Math.Max(40, Math.Round(width * fit * 20))).ToList();
            _xml.WriteStartElement("tbl", W);
            _xml.WriteStartElement("tblPr", W);
            Empty(_xml, "tblStyle", ("val", table.HasLines ? "TableGrid" : "TableNormal"));
            if (table.Rows.SelectMany(row => row.Cells).SelectMany(cell => cell.Paragraphs).ToList() is { Count: > 0 } texts && texts.Count(text => text.IsRightToLeft) * 2 > texts.Count)
                Empty(_xml, "bidiVisual");
            Empty(_xml, "tblW", ("w", N(widths.Sum())), ("type", "dxa"));
            Empty(_xml, "tblLayout", ("type", "fixed"));
            Empty(_xml, "tblLook", ("val", "0020"));
            _xml.WriteEndElement();
            _xml.WriteStartElement("tblGrid", W);
            foreach (double width in widths)
                Empty(_xml, "gridCol", ("w", N(width)));
            _xml.WriteEndElement();
            for (int at = 0; at < table.Rows.Count; at++)
            {
                var row = table.Rows[at];
                _xml.WriteStartElement("tr", W);
                _xml.WriteStartElement("trPr", W);
                Empty(_xml, "cantSplit");
                if (at == 0 && row.IsHeader)
                    Empty(_xml, "tblHeader");
                _xml.WriteEndElement();
                int column = 0;
                foreach (var cell in row.Cells)
                {
                    _xml.WriteStartElement("tc", W);
                    _xml.WriteStartElement("tcPr", W);
                    Empty(_xml, "tcW", ("w", N(widths.Skip(column).Take(cell.Columns).Sum())), ("type", "dxa"));
                    if (cell.Columns > 1)
                        Empty(_xml, "gridSpan", ("val", N(cell.Columns)));
                    if (cell.IsBelow)
                        Empty(_xml, "vMerge");
                    else if (GoesOn(table, at + 1, column))
                        Empty(_xml, "vMerge", ("val", "restart"));
                    if (cell.Fill is { } fill)
                        Empty(_xml, "shd", ("val", "clear"), ("color", "auto"), ("fill", Hex(fill)));
                    _xml.WriteEndElement();
                    foreach (var paragraph in cell.Paragraphs)
                        WriteParagraph(paragraph, section, false, null, isInCell: true, fill: cell.Fill);
                    if (cell.Paragraphs.Count == 0)
                    {
                        // Every cell needs one, also an empty one.
                        _xml.WriteStartElement("p", W);
                        _xml.WriteStartElement("pPr", W);
                        Empty(_xml, "pStyle", ("val", "TableText"));
                        _xml.WriteEndElement();
                        _xml.WriteEndElement();
                    }

                    _xml.WriteEndElement();
                    column += cell.Columns;
                }

                _xml.WriteEndElement();
            }

            _xml.WriteEndElement();
        }

        private static bool GoesOn(Table table, int row, int column)
        {
            if (row >= table.Rows.Count)
                return false;
            int at = 0;
            foreach (var cell in table.Rows[row].Cells)
            {
                if (at == column)
                    return cell.IsBelow;
                at += cell.Columns;
            }

            return false;
        }

        private void WritePicture(Picture picture, Section section, bool isNewPage, Section? end)
        {
            var (id, number) = _pictures[picture];
            // Word puts a picture that is as high as the page onto the next one, so there is a little room left.
            double fit = Math.Min(1, Math.Min(section.Room / picture.Area.Width, (section.Tall - 24) / picture.Area.Height));
            string width = N(Math.Max(1, picture.Area.Width * fit) * 12700), height = N(Math.Max(1, picture.Area.Height * fit) * 12700), name = $"Picture {number}";
            double left = picture.Area.Left - section.Left, right = section.Width - section.Right - picture.Area.Right;
            _xml.WriteStartElement("p", W);
            _xml.WriteStartElement("pPr", W);
            if (isNewPage)
                Empty(_xml, "pageBreakBefore");
            Empty(_xml, "spacing", ("line", "240"), ("lineRule", "auto"));
            if (Math.Abs(left - right) < 12 || left > 24 && right > 24 && Math.Abs(left - right) < 40)
                Empty(_xml, "jc", ("val", "center"));
            else if (right < 12 && left > 40)
                Empty(_xml, "jc", ("val", "right"));
            if (end is not null)
                WritePaper(end);
            _xml.WriteEndElement();
            _xml.WriteStartElement("r", W);
            _xml.WriteStartElement("drawing", W);
            _xml.WriteStartElement("inline", Wp);
            foreach (string side in (string[])["distT", "distB", "distL", "distR"])
                _xml.WriteAttributeString(side, "0");
            void Size(string element, string space)
            {
                _xml.WriteStartElement(element, space);
                _xml.WriteAttributeString("cx", width);
                _xml.WriteAttributeString("cy", height);
                _xml.WriteEndElement();
            }

            void Name(string element, string space)
            {
                _xml.WriteStartElement(element, space);
                _xml.WriteAttributeString("id", N(number));
                _xml.WriteAttributeString("name", name);
                _xml.WriteEndElement();
            }

            Size("extent", Wp);
            Name("docPr", Wp);
            _xml.WriteStartElement("graphic", A);
            _xml.WriteStartElement("graphicData", A);
            _xml.WriteAttributeString("uri", Pic);
            _xml.WriteStartElement("pic", Pic);
            _xml.WriteStartElement("nvPicPr", Pic);
            Name("cNvPr", Pic);
            _xml.WriteElementString("cNvPicPr", Pic, null);
            _xml.WriteEndElement();
            _xml.WriteStartElement("blipFill", Pic);
            _xml.WriteStartElement("blip", A);
            _xml.WriteAttributeString("r", "embed", R, id);
            _xml.WriteEndElement();
            _xml.WriteStartElement("stretch", A);
            _xml.WriteElementString("fillRect", A, null);
            _xml.WriteEndElement();
            _xml.WriteEndElement();
            _xml.WriteStartElement("spPr", Pic);
            _xml.WriteStartElement("xfrm", A);
            _xml.WriteStartElement("off", A);
            _xml.WriteAttributeString("x", "0");
            _xml.WriteAttributeString("y", "0");
            _xml.WriteEndElement();
            Size("ext", A);
            _xml.WriteEndElement();
            _xml.WriteStartElement("prstGeom", A);
            _xml.WriteAttributeString("prst", "rect");
            _xml.WriteElementString("avLst", A, null);
            _xml.WriteEndElement();
            for (int open = 0; open < 8; open++)
                _xml.WriteEndElement();
            // spPr, pic, graphicData, graphic, inline, drawing, run, paragraph
        }
    }
}
