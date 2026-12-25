using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

public enum FieldKind { Text, CheckBox, Radio, List, Combo, Button, Signature }

/// <summary>One place on a page where a form is filled in. A field can have several of them.</summary>
/// <param name="Area">On the page as it is shown.</param>
/// <param name="On">For check boxes and radio buttons: what the value is when this one is chosen.</param>
public sealed record FieldPlace(PdfRef Reference, PdfRef Field, FieldKind Kind, string Name, string? Hint, int Page, RectD Area, string Value, string On, bool IsReadOnly, bool IsMultiline, bool IsPassword, bool IsEditable, bool IsMultiSelect, bool IsComb, int MaxLength, double TextSize, IReadOnlyList<(string Value, string Shown)> Options)
{
    public bool IsOn => Kind is FieldKind.CheckBox or FieldKind.Radio && Value == On;
}

/// <summary>Forms: what can be filled in, and filling it in so that every reader shows it.</summary>
public static class Fields
{
    /// <summary>Draws text that the standard fonts of PDF have no letters for. Set by the app, which has the fonts of the system.</summary>
    public static ITextShaper? Shaper { get; set; }

    /// <summary>A value that a field takes from the ones above it.</summary>
    private static object? Inherit(Func<object?, object?> get, PdfDict field, string key)
    {
        for (int i = 0; i < 32; i++)
        {
            if (get(field.Get(key)) is { } value)
                return value;
            if (get(field.Get("Parent")) is not PdfDict parent)
                return null;
            field = parent;
        }

        return null;
    }

    public static IReadOnlyList<FieldPlace> List(PdfFile file, IReadOnlyList<PdfRef> pages, Func<int, PageShape> shapeOf)
    {
        var places = new List<FieldPlace>();
        if (file.Catalog.ContainsKey("AcroForm"))
            for (int page = 0; page < pages.Count; page++)
                places.AddRange(ListOn(file, pages, page, shapeOf(page)));
        return places;
    }

    /// <summary>The fields of one page.</summary>
    internal static IReadOnlyList<FieldPlace> ListOn(PdfFile file, IReadOnlyList<PdfRef> pages, int page, PageShape shape)
    {
        if (file.Dict(file.Catalog.Get("AcroForm")) is not { } form)
            return [];
        var places = new List<FieldPlace>();
        foreach (var item in file.Array(file.Dict(pages[page])?.Get("Annots")) ?? [])
        {
            if (item is not PdfRef reference || file.Dict(item) is not { } widget || !widget.IsName("Subtype", "Widget") || ((long)file.Number(widget.Get("F")) & 2) != 0) // hidden
                continue;
            if (Describe(file.Resolve, file.Text, reference, widget, form, page, shape.ToView(Rect(file.Array(widget.Get("Rect"))))) is { } place)
                places.Add(place);
        }

        return places;
    }

    private static FieldPlace? Describe(Func<object?, object?> get, Func<object?, string?> text, PdfRef reference, PdfDict widget, PdfDict form, int page, RectD area)
    {
        if (Inherit(get, widget, "FT") is not PdfName { Value: var type })
            return null;
        long flags = (long)PdfValues.Number(Inherit(get, widget, "Ff"));
        bool Has(int bit) => (flags >> bit - 1 & 1) != 0;
        var kind = type switch
        {
            "Tx" => FieldKind.Text,
            "Ch" => Has(18) ? FieldKind.Combo : FieldKind.List,
            "Sig" => FieldKind.Signature,
            _ => Has(17) ? FieldKind.Button : Has(16) ? FieldKind.Radio : FieldKind.CheckBox
        };
        var value = Inherit(get, widget, "V");
        string on = kind is FieldKind.CheckBox or FieldKind.Radio ? OnState(get, widget) : "";
        string shown = kind is FieldKind.CheckBox or FieldKind.Radio
            ? (get(widget.Get("AS")) as PdfName)?.Value ?? (value as PdfName)?.Value ?? "Off"
            : value switch { PdfArray many => string.Join('\n', many.Select(text)), _ => text(value) ?? "" };
        var options = (Inherit(get, widget, "Opt") as PdfArray ?? []).Select(option => get(option) switch
        {
            PdfArray { Count: >= 2 } pair => (text(pair[0]) ?? "", text(pair[1]) ?? ""),
            var one => (text(one) ?? "", text(one) ?? "")
        }).ToList();
        return new FieldPlace(reference, FieldOf(get, reference), kind, FullName(get, widget), text(Inherit(get, widget, "TU")), page, area, shown.Replace("\r\n", "\n").Replace('\r', '\n'), on,
            Has(1), Has(13), Has(14), Has(19), Has(22), Has(25), (int)PdfValues.Number(Inherit(get, widget, "MaxLen")), FontOf(get, widget, form).Size, options);
    }

    /// <summary>Whether the form says that the pictures of its fields may be old, and that whoever shows it has to make them.</summary>
    internal static bool NeedsPictures(PdfFile.Edit edit) => edit.Dict(edit.Catalog.Get("AcroForm")) is { } form && edit.Get(form.Get("NeedAppearances")) is true;

    /// <summary>Whether something is written or chosen here.</summary>
    internal static bool HasValue(PdfFile.Edit edit, PdfDict widget) => Inherit(edit.Get, widget, "V") switch
    {
        PdfString text => text.Bytes.Length > 0,
        PdfName name => name.Value != "Off",
        PdfArray many => many.Count > 0,
        PdfStream => true,
        _ => false
    };

    /// <summary>Gives a place the picture of what is written in it, when the program that filled it in did not.</summary>
    /// <returns>Whether it was made.</returns>
    internal static bool Draw(PdfFile.Edit edit, PdfRef reference)
    {
        if (edit.Dict(edit.Catalog.Get("AcroForm")) is null || edit.Dict(reference) is not { } widget)
            return false;
        var form = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
        if (Describe(edit.Get, edit.Text, reference, widget, form, 0, default) is not { } place)
            return false;
        bool hasPicture = edit.Dict(widget.Get("AP"))?.Get("N") is { } normal && edit.Get(normal) is not null;
        switch (place.Kind)
        {
            case FieldKind.Text or FieldKind.List or FieldKind.Combo:
                DrawText(edit, edit.ChangeDict(reference), form, place, Shown(place, place.Value));
                return true;
            // Their pictures do not depend on what is written.
            case var _ when hasPicture:
                return false;
            case FieldKind.CheckBox or FieldKind.Radio:
                DrawCheck(edit, edit.ChangeDict(reference), place.Value == "Off" ? place.On : place.Value, place.Kind == FieldKind.Radio);
                edit.ChangeDict(reference)["AS"] = new PdfName(place.Value);
                return true;
            case FieldKind.Button:
                DrawText(edit, edit.ChangeDict(reference), form, place, edit.Text(edit.Dict(widget.Get("MK"))?.Get("CA")) ?? "");
                return true;
            default:
                return false;
        }
    }

    private static string Shown(FieldPlace place, string value) =>
        string.Join('\n', value.Split('\n').Select(one => place.Options.FirstOrDefault(option => option.Value == one) is { Shown: { Length: > 0 } text } ? text : one));

    internal static RectD Rect(PdfArray? rect)
    {
        if (rect is not { Count: >= 4 })
            return default;
        double At(int i) => PdfValues.Number(rect[i]);
        return RectD.Around(new PointD(At(0), At(1)), new PointD(At(2), At(3)));
    }

    /// <summary>The field that this place shows. Often it is both in one.</summary>
    private static PdfRef FieldOf(Func<object?, object?> get, PdfRef widget)
    {
        var dict = (PdfDict)get(widget)!;
        return !dict.ContainsKey("T") && dict.Get("Parent") is PdfRef parent ? parent : widget;
    }

    private static string FullName(Func<object?, object?> get, PdfDict field)
    {
        var parts = new List<string>();
        for (int i = 0; i < 32; i++)
        {
            if (get(field.Get("T")) is PdfString name)
                parts.Insert(0, name.ToString());
            if (get(field.Get("Parent")) is not PdfDict parent)
                break;
            field = parent;
        }

        return string.Join('.', parts);
    }

    private static string OnState(Func<object?, object?> get, PdfDict widget) =>
        ((get((get(widget.Get("AP")) as PdfDict)?.Get("N")) as PdfDict)?.Keys.FirstOrDefault(key => key != "Off")) ?? "Yes";

    /// <summary>Fills in a field. For check boxes and radio buttons the value is that of the one that is chosen, or "Off".</summary>
    public static void Fill(PdfFile.Edit edit, FieldPlace place, string value)
    {
        var form = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
        // A form that is filled in by a newer kind of description has that beside this one, and it would win.
        form.Remove("XFA");
        var field = edit.ChangeDict(place.Field);
        var widgets = edit.Array(field.Get("Kids")) is { } kids && kids.Any(kid => edit.Dict(kid)?.IsName("Subtype", "Widget") == true) ? kids.OfType<PdfRef>().ToList() : [place.Field];

        if (place.Kind is FieldKind.CheckBox or FieldKind.Radio)
        {
            field["V"] = new PdfName(value);
            foreach (var reference in widgets)
            {
                var widget = edit.ChangeDict(reference);
                string on = OnState(edit.Get, widget);
                if (edit.Dict(edit.Dict(widget.Get("AP"))?.Get("N"))?.ContainsKey(on) != true)
                    DrawCheck(edit, widget, on, place.Kind == FieldKind.Radio);
                widget["AS"] = new PdfName(on == value ? on : "Off");
            }

            return;
        }

        if (place.MaxLength > 0 && value.Length > place.MaxLength)
            value = value[..place.MaxLength];
        if (place.Kind is FieldKind.List && place.IsMultiSelect && value.Contains('\n'))
            field["V"] = new PdfArray(value.Split('\n').Select(one => (object?)PdfString.Text(one)));
        else
            field["V"] = PdfString.Text(value);
        field.Remove("RV");
        field.Remove("I");
        foreach (var reference in widgets)
            DrawText(edit, edit.ChangeDict(reference), form, place, Shown(place, value));
    }

    /// <summary>The font, size and color that the form wants for its text.</summary>
    private static (string Name, double Size, string Color) FontOf(Func<object?, object?> get, PdfDict widget, PdfDict form)
    {
        return LookOf((Inherit(get, widget, "DA") ?? get(form.Get("DA"))) is PdfString text ? Encoding.Latin1.GetString(text.Bytes) : "");
    }

    internal static (string Name, double Size, string Color) LookOf(string look)
    {
        var lexer = new Lexer(Encoding.Latin1.GetBytes(look));
        var values = new List<object?>();
        var (name, size, color) = ("Helv", 0d, "0 g");
        while (lexer.Read(false) is var item && !ReferenceEquals(item, Lexer.EndOfFile))
        {
            if (item is not Lexer.Keyword word)
            {
                values.Add(item);
                continue;
            }

            if (word.Text == "Tf" && values is [.., PdfName font, var points])
                (name, size) = (font.Value, PdfValues.Number(points));
            else if (word.Text is "g" or "rg" or "k")
                color = string.Join(' ', values.Select(value => PdfWriter.Format(PdfValues.Number(value)))) + " " + word.Text;
            values.Clear();
        }

        return (name, size, color);
    }

    private static void DrawText(PdfFile.Edit edit, PdfDict widget, PdfDict form, FieldPlace place, string text)
    {
        var rect = Rect(edit.Array(widget.Get("Rect")));
        var about = edit.Dict(widget.Get("MK"));
        int turned = ((int)PdfValues.Number(edit.Get(about?.Get("R"))) % 360 + 360) % 360;
        var (width, height) = turned % 180 == 0 ? (rect.Width, rect.Height) : (rect.Height, rect.Width);
        var (fontName, size, color) = FontOf(edit.Get, widget, form);
        var (frame, border) = Frame(edit, widget, width, height);
        double margin = Math.Max(2, border * 2);
        int align = place.Kind == FieldKind.Button ? 1 : (int)PdfValues.Number(Inherit(edit.Get, widget, "Q"));
        if (place.IsPassword)
            text = new string('*', text.Length);

        var content = new StringBuilder(frame);
        content.Append(CultureInfo.InvariantCulture, $"/Tx BMC\nq {N(border)} {N(border)} {N(Math.Max(0, width - border * 2))} {N(Math.Max(0, height - border * 2))} re W n\n");

        double room = Math.Max(1, width - margin * 2);
        bool isList = place.IsMultiline || place.Kind == FieldKind.List;
        bool simple = StandardFont.CanWrite(text);
        double Measure(string piece, double at) => simple ? StandardFont.Width(piece) * at : Shaper?.Measure(piece, at) ?? piece.Length * at * 0.6;
        var lines = isList ? Wrap(text, room, size > 0 ? size : 12, Measure) : [text.Replace('\n', ' ')];
        if (size <= 0)
        {
            // As large as fits, like every other reader does it.
            if (isList)
                for (size = 12; size > 4 && Wrap(text, room, size, Measure).Count * size * 1.15 > height - margin; size -= 0.5) { }
            else
                size = Math.Clamp(Math.Min((height - margin) * 0.75, Measure(lines[0], 1) is > 0 and var one ? room / one : 1000), 4, place.IsComb ? height : 24);
            if (isList)
                lines = Wrap(text, room, size, Measure);
        }

        var resources = new PdfDict();
        double y = isList ? height - margin - size * 0.9 : (height - size * 0.72) / 2;
        string font = fontName;
        if (simple)
        {
            var made = FontFor(edit, form, ref font);
            resources["Font"] = new PdfDict { [font] = made };
        }

        if (place is { IsComb: true, MaxLength: > 0 } && simple)
        {
            double cell = width / place.MaxLength;
            for (int i = 0; i < lines[0].Length; i++)
            {
                string letter = lines[0][i].ToString();
                content.Append(CultureInfo.InvariantCulture, $"BT {color} /{font} {N(size)} Tf {N(cell * i + (cell - Measure(letter, size)) / 2)} {N(y)} Td {Literal(StandardFont.Encode(letter))} Tj ET\n");
            }
        }
        else
        {
            foreach (var piece in lines)
            {
                double wide = Measure(piece, size), x = align switch { 1 => (width - wide) / 2, 2 => width - margin - wide, _ => margin };
                if (piece.Length > 0)
                {
                    if (simple)
                        content.Append(CultureInfo.InvariantCulture, $"BT {color} /{font} {N(size)} Tf {N(x)} {N(y)} Td {Literal(StandardFont.Encode(piece))} Tj ET\n");
                    else if (Shaper?.Outline(piece, size) is { } path)
                        content.Append(CultureInfo.InvariantCulture, $"q {color} 1 0 0 1 {N(x)} {N(y)} cm {path} f Q\n");
                }

                y -= size * 1.15;
            }
        }

        content.Append("Q\nEMC");
        var dict = new PdfDict { ["Type"] = new PdfName("XObject"), ["Subtype"] = new PdfName("Form"), ["BBox"] = PdfArray.Numbers(0, 0, width, height), ["Resources"] = resources };
        if (turned != 0)
            dict["Matrix"] = Turned(turned, width, height);
        widget["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(content.ToString()), dict)) };
        if (!simple && Shaper is null)
            form["NeedAppearances"] = true;
    }

    /// <summary>What a field looks like when it is empty.</summary>
    private static (string Content, double Border) Frame(PdfFile.Edit edit, PdfDict widget, double width, double height)
    {
        var about = edit.Dict(widget.Get("MK"));
        double border = PdfValues.Number(edit.Get(edit.Dict(widget.Get("BS"))?.Get("W")), about?.ContainsKey("BC") == true ? 1 : 0);
        var content = new StringBuilder();
        if (ColorOf(edit.Array(about?.Get("BG")), false) is { } fill)
            content.Append(CultureInfo.InvariantCulture, $"{fill} 0 0 {N(width)} {N(height)} re f\n");
        if (ColorOf(edit.Array(about?.Get("BC")), true) is { } line && border > 0)
            content.Append(CultureInfo.InvariantCulture, $"{line} {N(border)} w {N(border / 2)} {N(border / 2)} {N(width - border)} {N(height - border)} re S\n");
        return (content.ToString(), border);
    }

    internal static PdfArray Turned(int degrees, double width, double height) => degrees switch
    {
        90 => PdfArray.Numbers(0, 1, -1, 0, height, 0),
        180 => PdfArray.Numbers(-1, 0, 0, -1, width, height),
        270 => PdfArray.Numbers(0, -1, 1, 0, 0, width),
        _ => PdfArray.Numbers(1, 0, 0, 1, 0, 0)
    };

    /// <summary>How large the letters of a text field will be, and whether all of the text can be seen in it.</summary>
    public static (double Size, bool IsWhole) LookOf(FieldPlace place, string text)
    {
        const double margin = 2;
        double room = Math.Max(1, place.Area.Width - margin * 2), height = place.Area.Height;
        bool simple = StandardFont.CanWrite(text);
        double Measure(string piece, double at) => simple ? StandardFont.Width(piece) * at : Shaper?.Measure(piece, at) ?? piece.Length * at * 0.6;
        double size = place.TextSize;
        if (place.IsMultiline)
        {
            if (size <= 0)
                for (size = 12; size > 4 && Wrap(text, room, size, Measure).Count * size * 1.15 > height - margin; size -= 0.5) { }
            return (size, Wrap(text, room, size, Measure).Count * size * 1.15 <= height + size * 0.3);
        }

        double wide = Measure(text, 1);
        if (size <= 0)
            size = Math.Clamp(Math.Min((height - margin) * 0.75, wide > 0 ? room / wide : 1000), 4, place.IsComb ? height : 24);
        return (size, place.IsComb || wide * size <= room + 0.5);
    }

    /// <summary>The font of the form when it is one of the standard ones, or Helvetica.</summary>
    private static object? FontFor(PdfFile.Edit edit, PdfDict form, ref string name)
    {
        var fonts = edit.Dict(edit.Dict(form.Get("DR"))?.Get("Font"));
        if (fonts?.Get(name) is { } own && edit.Dict(own) is { } dict && StandardFont.IsUsable(edit.Get, dict))
            return own;
        name = "OddHelv";
        if (fonts?.Get(name) is { } there)
            return there;
        var made = edit.Add(StandardFont.Helvetica());
        edit.ChangeIn<PdfDict>(edit.ChangeIn<PdfDict>(form, "DR"), "Font")[name] = made;
        return made;
    }

    public static List<string> Wrap(string text, double room, double size, Func<string, double, double> measure)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (var word in paragraph.Split(' '))
            {
                string longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && measure(longer, size) > room)
                {
                    lines.Add(line);
                    longer = word;
                }

                // A word that is longer than the line.
                while (longer.Length > 1 && measure(longer, size) > room)
                {
                    int fits = longer.Length - 1;
                    while (fits > 1 && measure(longer[..fits], size) > room)
                        fits--;
                    lines.Add(longer[..fits]);
                    longer = longer[fits..];
                }

                line = longer;
            }

            lines.Add(line);
        }

        return lines;
    }

    private static void DrawCheck(PdfFile.Edit edit, PdfDict widget, string on, bool round)
    {
        var rect = Rect(edit.Array(widget.Get("Rect")));
        double w = rect.Width, h = rect.Height, s = Math.Min(w, h);
        var (frame, _) = Frame(edit, widget, w, h);
        string mark = round
            ? Shapes.Oval(w / 2 - s / 4, h / 2 - s / 4, s / 2, s / 2) + " f"
            : string.Create(CultureInfo.InvariantCulture, $"{N(s / 9)} w 1 J 1 j {N(w / 2 - s * 0.28)} {N(h / 2)} m {N(w / 2 - s * 0.08)} {N(h / 2 - s * 0.22)} l {N(w / 2 + s * 0.3)} {N(h / 2 + s * 0.25)} l S");
        PdfRef Form(string content) => edit.Add(PdfStream.Packed(Encoding.ASCII.GetBytes(content), new PdfDict { ["Type"] = new PdfName("XObject"), ["Subtype"] = new PdfName("Form"), ["BBox"] = PdfArray.Numbers(0, 0, w, h), ["Resources"] = new PdfDict() }));
        widget["AP"] = new PdfDict { ["N"] = new PdfDict { [on] = Form($"q {frame} Q q 0 g 0 G {mark} Q"), ["Off"] = Form($"q {frame} Q") } };
    }

    // Making new ones

    /// <summary>Makes a place on a page where something can be written or chosen.</summary>
    /// <param name="area">On the page as it is shown.</param>
    /// <param name="options">What can be chosen from a list.</param>
    /// <returns>The field, and the name it got, which no other field has.</returns>
    public static (PdfRef Field, string Name) Create(PdfFile.Edit edit, PdfRef page, PageShape shape, FieldKind kind, RectD area, string name, bool isMultiline = false, IReadOnlyList<string>? options = null)
    {
        var form = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
        var fields = edit.ChangeIn<PdfArray>(form, "Fields");
        form.TryAdd("DA", PdfString.Text("/Helv 0 Tf 0 g"));
        edit.ChangeIn<PdfDict>(edit.ChangeIn<PdfDict>(form, "DR"), "Font").TryAdd("Helv", edit.Add(StandardFont.Helvetica()));
        name = FreeName(edit, fields, name, null);
        var box = shape.ToFile(area);
        var about = new PdfDict { ["BC"] = PdfArray.Numbers(0.45, 0.45, 0.5), ["BG"] = PdfArray.Numbers(1, 1, 1) };
        if (shape.Rotation != 0)
            about["R"] = (long)shape.Rotation;
        var dict = new PdfDict
        {
            ["Type"] = new PdfName("Annot"), ["Subtype"] = new PdfName("Widget"), ["FT"] = new PdfName(kind switch { FieldKind.CheckBox => "Btn", FieldKind.Combo or FieldKind.List => "Ch", FieldKind.Signature => "Sig", _ => "Tx" }),
            ["T"] = PdfString.Text(name), ["TU"] = PdfString.Text(name), ["Rect"] = PdfArray.Numbers(box.Left, box.Top, box.Right, box.Bottom), ["F"] = 4L, ["P"] = page,
            ["MK"] = about, ["BS"] = new PdfDict { ["W"] = 1L }, ["DA"] = PdfString.Text(kind == FieldKind.Text && isMultiline ? "/Helv 11 Tf 0 g" : "/Helv 0 Tf 0 g")
        };
        if (kind == FieldKind.Text && isMultiline)
            dict["Ff"] = 1L << 12;
        if (kind == FieldKind.Combo)
            dict["Ff"] = 1L << 17;
        if (kind is FieldKind.Combo or FieldKind.List)
            dict["Opt"] = new PdfArray((options ?? []).Select(option => (object?)PdfString.Text(option)));
        if (kind == FieldKind.CheckBox)
            (dict["V"], dict["AS"]) = (new PdfName("Off"), new PdfName("Off"));
        var made = edit.Add(dict);
        fields.Add(made);
        Notes.AddTo(edit, page, made);
        Draw(edit, made);
        return (made, name);
    }

    /// <summary>Two fields with one name would always have the same value.</summary>
    private static string FreeName(PdfFile.Edit edit, PdfArray fields, string name, PdfRef? own)
    {
        // A dot stands between the names of fields that are in each other.
        name = name.Replace('.', ' ').Trim() is { Length: > 0 } typed ? typed : "Field";
        var names = fields.Where(field => field is not PdfRef reference || reference != own).Select(field => edit.Get(edit.Dict(field)?.Get("T"))?.ToString()).ToHashSet();
        string free = name;
        for (int i = 2; names.Contains(free); i++)
            free = $"{name} {i}";
        return free;
    }

    /// <summary>Gives a field another name, or other things to choose from.</summary>
    public static void Describe(PdfFile.Edit edit, FieldPlace place, string name, IReadOnlyList<string>? options = null)
    {
        var form = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
        var field = edit.ChangeDict(place.Field);
        name = FreeName(edit, edit.Array(form.Get("Fields")) ?? [], name, place.Field);
        field["T"] = PdfString.Text(name);
        field["TU"] = PdfString.Text(name);
        if (options is null)
            return;
        field["Opt"] = new PdfArray(options.Select(option => (object?)PdfString.Text(option)));
        if (!options.Contains(place.Value))
            field.Remove("V");
        Draw(edit, place.Reference);
    }

    /// <summary>Moves a field, and makes it as large as this area.</summary>
    public static void Place(PdfFile.Edit edit, FieldPlace place, PageShape shape, RectD area)
    {
        var box = shape.ToFile(area);
        var dict = edit.ChangeDict(place.Reference);
        dict["Rect"] = PdfArray.Numbers(box.Left, box.Top, box.Right, box.Bottom);
        if (place.Kind is FieldKind.CheckBox or FieldKind.Radio)
            dict.Remove("AP");
        Draw(edit, place.Reference);
    }

    public static void Delete(PdfFile.Edit edit, PdfRef page, FieldPlace place)
    {
        var owner = edit.ChangeDict(page);
        owner["Annots"] = new PdfArray((edit.Array(owner.Get("Annots")) ?? []).Where(item => item is not PdfRef reference || reference != place.Reference));
        ForgetPlaces(edit, node => node == place.Reference);
    }

    internal static string? ColorOf(PdfArray? color, bool line)
    {
        if (color is null || color.Count is not (1 or 3 or 4))
            return null;
        string word = color.Count switch { 1 => "g", 3 => "rg", _ => "k" };
        return string.Join(' ', color.Select(value => N(PdfValues.Number(value)))) + " " + (line ? word.ToUpperInvariant() : word);
    }

    private static string N(double value) => PdfWriter.Format(value);

    internal static string Literal(byte[] text)
    {
        using var output = new MemoryStream();
        PdfWriter.Write(output, new PdfString(text));
        return Encoding.Latin1.GetString(output.ToArray());
    }

    /// <summary>Takes the places on these pages out of the form, and fields that have none left, with what was written in them.</summary>
    /// <param name="keep">Places that stay all the same.</param>
    internal static void Forget(PdfFile.Edit edit, IReadOnlySet<int> pages, IReadOnlySet<int>? keep = null)
    {
        var gone = new HashSet<int>();
        foreach (int page in pages)
            foreach (var note in edit.Array(edit.Dict(new PdfRef(page))?.Get("Annots")) ?? [])
                if (note is PdfRef reference && edit.Dict(note)?.IsName("Subtype", "Widget") == true && keep?.Contains(reference.Number) != true)
                    gone.Add(reference.Number);
        if (gone.Count > 0)
            ForgetPlaces(edit, node => gone.Contains(node.Number));
    }

    /// <summary>Takes places and fields out of the form, and what is above them when nothing is left there.</summary>
    internal static void ForgetPlaces(PdfFile.Edit edit, Func<PdfRef, bool> isGone)
    {
        if (edit.Dict(edit.Catalog.Get("AcroForm")) is not { } form)
            return;

        bool Prune(object? node, int depth)
        {
            if (node is not PdfRef reference || edit.Dict(node) is not { } dict || depth > 32)
                return true;
            if (isGone(reference))
                return true;
            if (edit.Array(dict.Get("Kids")) is not { } kids)
                return false;
            var left = new PdfArray(kids.Where(kid => !Prune(kid, depth + 1)));
            if (left.Count == kids.Count)
                return false;
            if (left.Count > 0)
                edit.ChangeDict(reference)["Kids"] = left;
            return left.Count == 0;
        }

        var fields = edit.Array(form.Get("Fields")) ?? [];
        var kept = new PdfArray(fields.Where(field => !Prune(field, 0)));
        if (kept.Count == 0)
            edit.Catalog.Remove("AcroForm");
        else
        {
            var changed = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
            changed["Fields"] = kept;
            changed.Remove("CO");
            changed.Remove("XFA");
        }
    }

    /// <summary>Makes the fields on pages that came from another file part of the form of this one.</summary>
    internal static void Adopt(PdfFile.Edit edit, PdfFile from, IReadOnlyList<PdfRef> pages, Func<object?, object?> copy, Action finish)
    {
        if (from.Dict(from.Catalog.Get("AcroForm")) is not { } theirs)
            return;
        var top = new List<PdfRef>();
        foreach (var page in pages)
        {
            foreach (var note in edit.Array(edit.Dict(page)?.Get("Annots")) ?? [])
            {
                if (note is not PdfRef reference || edit.Dict(note)?.IsName("Subtype", "Widget") != true)
                    continue;
                for (int i = 0; i < 32 && edit.Dict(reference)?.Get("Parent") is PdfRef parent && edit.Dict(parent) is not null; i++)
                    reference = parent;
                if (!top.Contains(reference))
                    top.Add(reference);
            }
        }

        if (top.Count == 0)
            return;
        // Places on pages that stayed behind.
        var here = pages.SelectMany(page => edit.Array(edit.Dict(page)?.Get("Annots")) ?? []).OfType<PdfRef>().Select(note => note.Number).ToHashSet();
        bool Prune(PdfRef node, int depth)
        {
            if (edit.Dict(node) is not { } dict || depth > 32)
                return true;
            if (edit.Array(dict.Get("Kids")) is not { } kids)
                return !here.Contains(node.Number);
            var left = new PdfArray(kids.Where(kid => kid is PdfRef reference && !Prune(reference, depth + 1)));
            edit.ChangeDict(node)["Kids"] = left;
            return left.Count == 0;
        }

        top.RemoveAll(field => Prune(field, 0));
        var form = edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm");
        var fields = edit.ChangeIn<PdfArray>(form, "Fields");
        var names = fields.Select(field => edit.Get(edit.Dict(field)?.Get("T"))?.ToString()).ToHashSet();
        foreach (var field in top)
        {
            var dict = edit.ChangeDict(field);
            string name = edit.Get(dict.Get("T"))?.ToString() ?? "field", free = name;
            // Two fields with one name would always have the same value.
            for (int i = 2; !names.Add(free); i++)
                free = $"{name} {i}";
            if (free != name)
                dict["T"] = PdfString.Text(free);
            fields.Add(field);
        }

        form.TryAdd("DA", copy(from.Resolve(theirs.Get("DA"))));
        if (from.Dict(from.Dict(theirs.Get("DR"))?.Get("Font")) is { } fonts)
        {
            var own = edit.ChangeIn<PdfDict>(edit.ChangeIn<PdfDict>(form, "DR"), "Font");
            foreach (var (name, font) in fonts)
                own.TryAdd(name, copy(font));
        }

        finish();
    }
}

/// <summary>Text in any script as it has to be drawn, with the fonts of the system.</summary>
public interface ITextShaper
{
    double Measure(string line, double size, TextLook look = default);

    /// <summary>For letters of size 1: from the top of a line to where the letters stand, and from one line to the next.</summary>
    (double Above, double Line) LineOf(TextLook look) => (1.0, 1.3);
    /// <summary>The path of the letters in the words of PDF, standing on the line from 0, 0, where up is larger. Not yet filled.</summary>
    string? Outline(string line, double size, TextLook look = default);

    /// <summary>One letter of a font that is installed here under this name, for a size of 1000. Null when there is no such font or letter, or when the font may not go into files.</summary>
    (string Path, double Width)? Letter(string family, bool isBold, bool isItalic, string letter) => null;
}
