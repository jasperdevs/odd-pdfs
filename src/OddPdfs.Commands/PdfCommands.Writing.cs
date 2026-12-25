using System.Globalization;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>Commands that put something on a page: signatures, notes, text, shapes, and pictures.</summary>
public static partial class PdfCommands
{
    private static readonly Option At = new("--at X,Y", "where, from the top left: 72,100 in points, 20mm,30mm, 1in,2in, or 50%,90%"), Width = new("--width LENGTH", "how wide, such as 150, 50mm, or 30%"),
        Color = new("--color COLOR", "a color of the window such as red, or a number such as #1F3FA8"), Author = new("--author NAME", "who it is from. The name in the settings if you don't say");

    private static readonly Option[] Letters = [new("--font FONT", "plain, book, or typewriter"), new("--bold", "bold letters"), new("--side SIDE", "where the lines stand: left, middle, or right")];

    private static LetterKind? KindOf(Run run) => run.Value("--font")?.ToLowerInvariant() switch { null => null, "plain" => LetterKind.Plain, "book" => LetterKind.Serif, "typewriter" => LetterKind.Typewriter, var other => throw new Mistake($"--font can be plain, book, or typewriter, not \"{other}\".") };

    private static TextLook LookOf(Run run, TextLook now)
    {
        var kind = KindOf(run) ?? now.Kind;
        var side = run.Value("--side")?.ToLowerInvariant() switch { null => now.Side, "left" => TextSide.Left, "middle" => TextSide.Middle, "right" => TextSide.Right, var other => throw new Mistake($"--side can be left, middle, or right, not \"{other}\".") };
        return new TextLook(kind, run.Has("--bold") || now.IsBold && !run.Has("--not-bold"), side);
    }

    private static Command[] Writing(Host host) =>
    [
        new("sign FILE...", "Puts a signature on a page. A digital signature with a certificate is something else.", InApp(host, "Typed letters", (run, parts) => Sign(run, host, parts), run => run.Has("--text") || run.Value("--picture") is { } picture && NeedsSystem(picture)))
        {
            Options = [new("--picture FILE", "a photo or picture of the signature. The paper is taken away"), new("--text NAME", "a name, written like by hand"), new("--style NUMBER", "the handwriting for --text, 1 or 2"), Color,
                new("--kept NUMBER", "one that the window keeps. oddpdfs signatures lists them"), Work.Page, At, Width, .. Work.Makes],
            Examples = ["sign contract.pdf --picture signature.jpg --page last --at 100,640 -o signed.pdf", "sign contract.pdf --text \"Jane Doe\" --color blue --at 60%,85% -o signed.pdf", "sign *.pdf --kept 1 -o signed/"],
        },
        new("signatures", "Lists the signatures that are kept on this computer, keeps a new one, or removes one.", InApp(host, "Typed letters", (run, parts) => KeepSignatures(run, host, parts), run => run.Has("--text") || run.Value("--picture") is { } picture && NeedsSystem(picture)))
        {
            Options = [new("--picture FILE", "keep the signature of this photo or picture"), new("--text NAME", "keep this name, written like by hand"), new("--style NUMBER", "the handwriting for --text, 1 or 2"), Color, new("--remove NUMBER", "forget this one"), Option.Yes, Option.Json, Option.Quiet],
            Examples = ["signatures", "signatures --picture signature.jpg", "signatures --remove 2 --yes"],
        },
        Mark(host, "highlight", "Highlights text.", NoteKind.Highlight, "highlight report.pdf --text total --color green -o marked.pdf"),
        Mark(host, "underline", "Underlines text.", NoteKind.Underline, "underline report.pdf --text \"by Friday\" -o marked.pdf"),
        Mark(host, "strike-out", "Strikes text out.", NoteKind.StrikeOut, "strike-out draft.pdf --text \"old price\" -o marked.pdf"),
        new("note FILE", "Puts a note on a page that opens with a click.", run => new Work(run, host) is var work ? work.EditAsync("Note", Rights.Annotate, (document, edit, pages) =>
        {
            var (page, shape) = PageOf(run, document);
            Notes.Comment(edit, pages[page], shape, Places.Point("--at", run.Value("--at") ?? "36,36", shape), TextOf(run), Colors.Of(run, work.Settings.MarkColor, marks: true), AuthorOf(run, work));
        }, onlyNotes: true) : Task.CompletedTask)
        {
            Options = [new("--text TEXT", "what it says"), Work.Page, At, Color, Author, .. Work.MakesOne],
            Examples = ["note draft.pdf --page 2 --text \"Is this still true?\" -o reviewed.pdf"],
        },
        new("write FILE", "Writes text on a page.", InApp(host, "This writing", (run, _) => Write(run, host), run => host.AskApp is not null || !IsSimple(TextOf(run))))
        {
            Options = [new("--text TEXT", "what to write. \\n begins a new line"), Work.Page, At, Width, new("--size POINTS", "how large the letters are, from 4 to 144"), .. Letters, Color, Author, .. Work.MakesOne],
            Examples = ["write form.pdf --text \"Jane Doe\" --at 120,310 -o filled.pdf", "write letter.pdf --text Copy --at 80%,20mm --size 24 --color red -o copy.pdf", "write letter.pdf --text \"Best wishes\" --at 72,600 --font book --bold -o done.pdf"],
        },
        new("draw SHAPE FILE", "Draws a rectangle, an oval, a line, or an arrow, or draws with the pen.", run => Draw(run, host))
        {
            Options = [new("--from X,Y", "where it begins, from the top left: 72,100, 20mm,30mm, or 50%,90%"), new("--to X,Y", "where it ends"), new("--points POINTS...", "for the pen: the places it goes through, with spaces between them"), Work.Page, Color, new("--thickness POINTS", "how thick the line is, from 1 to 24"), new("--fill", "fill a rectangle or an oval with its color, so that what is below still shows"), Author, .. Work.MakesOne],
            Examples = ["draw rectangle plan.pdf --from 50,50 --to 200,120 --color red -o marked.pdf", "draw arrow plan.pdf --page 2 --from 20%,20% --to 40%,35% -o marked.pdf", "draw pen plan.pdf --points \"50,50 80,90 120,60\" -o marked.pdf"],
        },
        new("add-picture FILE PICTURE", "Puts a picture on a page.", InApp(host, "This kind of picture", (run, _) => AddPicture(run, host), run => NeedsSystem(run.Words[1])))
        {
            Options = [Work.Page, At, Width, Author, .. Work.MakesOne],
            Examples = ["add-picture letter.pdf logo.png --at 20mm,15mm --width 40mm -o letter-logo.pdf"],
        },
        new("change-note FILE NUMBER", "Changes the text, the look, or the place of a note.", InApp(host, "This writing", (run, _) => ChangeNote(run, host), run => run.Has("--text") && (host.AskApp is not null || !IsSimple(TextOf(run)))))
        {
            Options = [new("--text TEXT", "the new text"), Color, new("--size POINTS", "how large the letters are, from 4 to 144"), .. Letters, new("--not-bold", "thin letters again"), new("--fill", "fill a rectangle or an oval with its color"), new("--no-fill", "only its line"), new("--from X,Y", "where a line or an arrow begins"), new("--to X,Y", "where it ends"), new("--thickness POINTS", "how thick the lines are, from 1 to 24"), At, Width, .. Work.MakesOne],
            Examples = ["change-note draft.pdf 3 --text \"Done\" -o reviewed.pdf", "change-note draft.pdf 2 --color green -o reviewed.pdf", "change-note draft.pdf 1 --at 72,72 -o reviewed.pdf", "change-note plan.pdf 4 --to 300,120 -o reviewed.pdf"],
        },
        new("delete-notes FILE [NUMBER...]", "Deletes notes, signatures, and everything else that was put on the pages.", run => DeleteNotes(run, host))
        {
            Options = [new("--all", "all of them"), .. Work.MakesOne],
            Examples = ["delete-notes draft.pdf 2 5 -o clean.pdf", "delete-notes draft.pdf --all -o clean.pdf"],
        },
    ];

    private static (int Page, PageShape Shape) PageOf(Run run, PdfDocument document)
    {
        int page = Places.Page(run, document.View.PageCount);
        return (page, document.View.GetShape(page));
    }

    private static string TextOf(Run run) => (run.Value("--text") ?? throw new Mistake("Which text? Add --text and what it says.")).Replace("\\n", "\n");
    private static string AuthorOf(Run run, Work work) => run.Value(Author.Name) ?? work.Settings.Author;

    private static Command Mark(Host host, string name, string about, NoteKind kind, string example) => new($"{name} FILE...", about, run =>
    {
        var work = new Work(run, host);
        return work.ChangeAsync(Rights.Annotate, (file, document) =>
        {
            var view = document.View;
            var places = Marked(run, view);
            var ink = kind == NoteKind.Highlight ? Colors.Of(run, work.Settings.MarkColor, marks: true) : Colors.Of(run, work.Settings.PenColor);
            var pages = document.PageList;
            document.Change(name, edit =>
            {
                foreach (var (page, areas) in places)
                    Notes.Mark(edit, pages[page], view.GetShape(page), kind, areas, ink, "", AuthorOf(run, work));
            }, onlyNotes: true);
            return null;
        }, onlyNotes: true);
    })
    {
        Options = [Words, WholeWords, Exact, Areas, Work.Pages, Color, Author, .. Work.Makes],
        Examples = [example],
    };

    // Signatures

    /// <summary>The one that --picture or --text make, or null when there is neither.</summary>
    private static Signature? SignatureOf(Run run, IAppParts? parts)
    {
        if (run.Value("--picture") is { } picture)
            return Signature.OfPhoto(File.ReadAllBytes(picture)) ?? throw new IOException("No signature was found in this picture.");
        if (run.Value("--text") is not { } text)
            return null;
        return parts!.Type(text.Trim(), run.Number("--style", 1, 2) ?? 1, Colors.Write(Colors.Of(run, "black"))) ?? throw new Mistake("--text needs a name with letters.");
    }

    private static Signature Kept(Host host, string option, int number)
    {
        var all = host.Signatures.List();
        return number <= all.Count ? all[number - 1] : throw new Mistake(all.Count == 0 ? "No signature is kept on this computer." : $"{option} needs a number from 1 to {all.Count}, not \"{number}\".");
    }

    private static Task Sign(Run run, Host host, IAppParts? parts)
    {
        var ways = new[] { "--picture", "--text", "--kept" };
        if (ways.Count(run.Has) > 1)
            throw new Mistake("Take one of --picture, --text, and --kept.");
        var signature = SignatureOf(run, parts) ?? (run.Number("--kept", 1, 1000) is { } number ? Kept(host, "--kept", number) : throw new Mistake("Which signature? Add --picture, --text, or --kept."));
        var work = new Work(run, host);
        return work.EditAsync("Signature", Rights.Annotate, (document, edit, pages) =>
        {
            RectD area;
            var (page, shape) = PageOf(run, document);
            if (run.Value("--at") is { } at)
            {
                var place = Places.Point("--at", at, shape);
                double width = run.Value("--width") is { } typed ? Places.Length("--width", typed, shape.Width) : signature.UsualWidth;
                area = new RectD(place.X, place.Y, place.X + width, place.Y + width * signature.Ratio);
            }
            else if (document.GetFields().FirstOrDefault(field => field.Kind == FieldKind.Signature && !field.Area.IsEmpty && (!run.Has("--page") || field.Page == page)) is { } field)
            {
                // Where the form has a place for it.
                (page, shape) = (field.Page, document.View.GetShape(field.Page));
                double width = Math.Min(field.Area.Width, field.Area.Height / signature.Ratio), height = width * signature.Ratio;
                area = new RectD(field.Area.Left, field.Area.Bottom - height, field.Area.Left + width, field.Area.Bottom);
            }
            else
                throw new Mistake("Where to? Add --at and a place, such as --at 60%,85%.");

            signature.Put(edit, pages[page], shape, area, "Signature", work.Settings.Author);
        }, onlyNotes: true);
    }

    private static Task KeepSignatures(Run run, Host host, IAppParts? parts)
    {
        if (run.Number("--remove", 1, 1000) is { } number)
        {
            var gone = Kept(host, "--remove", number);
            run.Confirm($"Remove signature {number}?");
            File.Delete(gone.File);
        }

        if (SignatureOf(run, parts) is { } made)
            host.Signatures.Add(made);
        var all = host.Signatures.List();
        for (int i = 0; i < all.Count; i++)
            run.Result(new SignatureResult(i + 1, all[i].Strokes is not null ? "drawn" : all[i].Path is not null ? "typed" : "photo", all[i].Color), ResultJson.Default.SignatureResult, one => $"{one.Number,3}  {one.Kind}");
        if (all.Count == 0)
            run.Note("No signature is kept on this computer.");
        return Task.CompletedTask;
    }

    // Notes

    private static Task Write(Run run, Host host)
    {
        var work = new Work(run, host);
        string text = TextOf(run);
        return work.EditAsync("Text", Rights.Annotate, (document, edit, pages) =>
        {
            var (page, shape) = PageOf(run, document);
            var at = Places.Point("--at", run.Value("--at") ?? throw new Mistake("Where to? Add --at and a place, such as --at 72,100."), shape);
            double size = run.Number("--size", 4, 144) ?? work.Settings.TextSize;
            var look = LookOf(run, default);
            double width = RoomFor(text, look, size, run.Value("--width") is { } typed ? Places.Length("--width", typed, shape.Width) : null, shape.Width - at.X);
            Notes.Write(edit, pages[page], shape, new RectD(at.X, at.Y, at.X + width, at.Y), text, Colors.Of(run, work.Settings.TextColor), size, AuthorOf(run, work), look);
        }, onlyNotes: true);
    }

    /// <summary>As wide as the text, but not beyond the edge of the page.</summary>
    private static double RoomFor(string text, TextLook look, double size, double? wanted, double most) =>
        wanted ?? Math.Max(size, Math.Min(most, 5 + text.Split('\n').Max(line => Fields.Shaper?.Measure(line, size, look) ?? StandardFont.Width(line, look) * size)));

    private static Task Draw(Run run, Host host)
    {
        string what = run.Words[0].ToLowerInvariant();
        var kind = what switch { "rectangle" => NoteKind.Rectangle, "oval" => NoteKind.Oval, "line" => NoteKind.Line, "arrow" => NoteKind.Arrow, "pen" => NoteKind.Ink, _ => throw new Mistake($"It can draw a rectangle, oval, line, arrow, or with the pen, not \"{run.Words[0]}\".") };
        var work = new Work(run, host);
        return work.OneAsync(run.Words[1], "Draw", Rights.Annotate, (document, edit, pages) =>
        {
            var (page, shape) = PageOf(run, document);
            var ink = Colors.Of(run, work.Settings.PenColor);
            double thickness = run.Number("--thickness", 1, 24) ?? work.Settings.PenWidth;
            if (kind == NoteKind.Ink)
            {
                var strokes = run.Values("--points").Select(stroke => (IReadOnlyList<PointD>)[.. stroke.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(point => Places.Point("--points", point, shape))]).Where(stroke => stroke.Count > 1).ToList();
                if (strokes.Count == 0)
                    throw new Mistake("The pen needs --points, such as --points \"50,50 80,90 120,60\".");
                Notes.Draw(edit, pages[page], shape, strokes, ink, thickness, author: AuthorOf(run, work));
                return;
            }

            if (run.Has("--fill") && kind is not (NoteKind.Rectangle or NoteKind.Oval))
                throw new Mistake("Only a rectangle or an oval has an inside to --fill.");
            if (run.Value("--from") is not { } from || run.Value("--to") is not { } to)
                throw new Mistake("From where to where? Add --from and --to, such as --from 50,50 --to 200,120.");
            Notes.Shape(edit, pages[page], shape, kind, Places.Point("--from", from, shape), Places.Point("--to", to, shape), ink, thickness, AuthorOf(run, work), run.Has("--fill"));
        });
    }

    private static Task AddPicture(Run run, Host host)
    {
        var work = new Work(run, host);
        byte[] data = work.ReadAll(run.Words[1]);
        var read = Pictures.Read(data) ?? throw new IOException("This picture can't be used. Its kind is not known here.");
        // A camera notes how it was held. The picture itself lies on its side then.
        int turn = Pictures.TurnOf(data);
        if (turn != 0)
            data = Pictures.ToPng(read = Pictures.Turn(read, turn));
        double ratio = (double)read.Height / read.Width;
        return work.OneAsync(run.Words[0], "Picture", Rights.Annotate, (document, edit, pages) =>
        {
            var (page, shape) = PageOf(run, document);
            var at = Places.Point("--at", run.Value("--at") ?? throw new Mistake("Where to? Add --at and a place, such as --at 20mm,15mm."), shape);
            double width = run.Value("--width") is { } typed ? Places.Length("--width", typed, shape.Width) : ratio > 1 ? 200 / ratio : 200;
            Notes.Stamp(edit, pages[page], shape, new RectD(at.X, at.Y, at.X + width, at.Y + width * ratio), Pictures.Add(edit, data)!.Value.Reference, "Picture", AuthorOf(run, work));
        });
    }

    private static Note NoteNumber(PdfDocument document, string typed) =>
        int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && NotesOf(document).FirstOrDefault(one => one.Number == number).Note is { } note ? note
            : throw new Mistake($"There is no note {typed}. {Name} notes lists them.");

    private static Task ChangeNote(Run run, Host host)
    {
        if (!new[] { "--text", "--at", "--width", "--color", "--size", "--thickness", "--font", "--bold", "--not-bold", "--side", "--fill", "--no-fill", "--from", "--to" }.Any(run.Has))
            throw new Mistake("What should change? Add --text, --color, --size, --font, --thickness, --at, or --width.");
        return new Work(run, host).OneAsync(run.Words[0], "Change note", Rights.Annotate, (document, edit, pages) =>
        {
            var note = NoteNumber(document, run.Words[1]);
            var shape = document.View.GetShape(note.Page);
            var at = run.Value("--at") is { } place ? Places.Point("--at", place, shape) : new PointD(note.Area.Left, note.Area.Top);
            double scale = run.Value("--width") is { } width ? Places.Length("--width", width, shape.Width) / note.Area.Width : 1;
            var ink = run.Has("--color") ? Colors.Of(run, "", marks: note.Kind is NoteKind.Highlight or NoteKind.Note) : note.Color;
            double? size = run.Number("--size", 4, 144), thickness = run.Number("--thickness", 1, 24);
            if (size is not null && note.Kind != NoteKind.Text)
                throw new Mistake("Only text on the page has a --size.");
            if (thickness is not null && !Notes.HasThickness(note))
                throw new Mistake("Only shapes and lines that OddPDFs made have a --thickness.");
            if (run.Has("--width") && size is not null)
                throw new Mistake("Text gets larger with --size or with --width, not with both.");
            if (size is not null && !IsSimple(note.Text) && Fields.Shaper is null)
                throw new Mistake("The letters of this text need the app. Change their size there.");
            var look = LookOf(run, note.Look);
            bool isWritten = look != note.Look;
            if (isWritten && note.Kind != NoteKind.Text)
                throw new Mistake("Only text on the page has a font.");
            if (isWritten && !IsSimple(note.Text) && Fields.Shaper is null)
                throw new Mistake("The letters of this text need the app. Change their font there.");
            if (run.Has("--fill") && run.Has("--no-fill"))
                throw new Mistake("Take one of --fill and --no-fill.");
            if (run.Has("--fill") || run.Has("--no-fill"))
            {
                if (note.Kind is not (NoteKind.Rectangle or NoteKind.Oval) || !Notes.HasThickness(note))
                    throw new Mistake("Only a rectangle or an oval that OddPDFs made has an inside to --fill.");
                note = note with { IsFilled = run.Has("--fill") };
                Notes.Reshape(edit, pages[note.Page], shape, note, note.Area, note.Size);
            }

            if (run.Has("--from") || run.Has("--to"))
            {
                if (note.Ends is not { } ends || !Notes.HasThickness(note))
                    throw new Mistake("Only a line or an arrow that OddPDFs made has --from and --to.");
                if (run.Has("--at") || run.Has("--width"))
                    throw new Mistake("A line gets another place with --at, or other ends with --from and --to, not with both.");
                ends = (run.Value("--from") is { } from ? Places.Point("--from", from, shape) : ends.From, run.Value("--to") is { } to ? Places.Point("--to", to, shape) : ends.To);
                Notes.Aim(edit, pages[note.Page], shape, note with { Color = ink, Size = thickness ?? note.Size }, ends.From, ends.To);
                if (run.Has("--color"))
                    Notes.Recolor(edit, pages[note.Page], shape, note with { Color = ink }, ink);
                return;
            }

            if (isWritten && !run.Has("--text"))
            {
                Notes.SetLook(edit, pages[note.Page], shape, note with { Color = ink, Size = size ?? note.Size, Area = note.Area with { Left = at.X, Right = at.X + note.Area.Width, Top = at.Y, Bottom = at.Y + note.Area.Height } }, look);
                return;
            }

            if (run.Has("--text") && note.Kind == NoteKind.Text)
            {
                double wanted = size ?? note.Size;
                // Text on the page is drawn, so it is written anew.
                Notes.Rewrite(edit, pages[note.Page], shape, note.Reference, new RectD(at.X, at.Y, at.X + RoomFor(TextOf(run), look, wanted, run.Has("--width") ? note.Area.Width * scale : null, shape.Width - at.X), at.Y), TextOf(run), ink, wanted, look);
                return;
            }

            if (run.Has("--color") && note is { Kind: NoteKind.Text, IsOurs: false } && !IsSimple(note.Text) && Fields.Shaper is null)
                throw new Mistake("The letters of this text need the app. Give it another color there.");
            if (run.Has("--color") && !Notes.Recolor(edit, pages[note.Page], shape, note, ink))
                throw new Mistake("Pictures, signatures, and some notes of other apps keep their color.");

            if (size is { } letters)
            {
                Notes.SetSize(edit, pages[note.Page], shape, note with { Color = ink }, at, letters);
                return;
            }

            if (run.Has("--text"))
                Notes.SetText(edit, note.Reference, TextOf(run));
            if (run.Has("--at") || run.Has("--width"))
            {
                var area = new RectD(at.X, at.Y, at.X + note.Area.Width * scale, at.Y + note.Area.Height * scale);
                if (note is { Kind: NoteKind.Text, IsOurs: true } && scale != 1 && (IsSimple(note.Text) || Fields.Shaper is not null))
                    Notes.SetSize(edit, pages[note.Page], shape, note with { Color = ink }, at, Math.Clamp(note.Size * scale, 4, 144));
                else if (note.Kind is not (NoteKind.Rectangle or NoteKind.Oval) || !Notes.Reshape(edit, pages[note.Page], shape, note with { Color = ink }, area, thickness ?? note.Size))
                    Notes.Place(edit, note.Reference, shape, area);
                else
                    return;
                note = note with { Area = area };
            }

            if (thickness is { } lines)
                Notes.Reshape(edit, pages[note.Page], shape, note with { Color = ink }, note.Area, lines);
        });
    }

    private static Task DeleteNotes(Run run, Host host)
    {
        if (run.Words.Count == 1 && !run.Has("--all"))
            throw new Mistake($"Which notes? Add their numbers, or --all. {Name} notes lists them.");
        return new Work(run, host).OneAsync(run.Words[0], "Delete notes", Rights.Annotate, (document, edit, pages) =>
        {
            var gone = run.Has("--all") ? NotesOf(document).Select(one => one.Note).ToList() : [.. run.Words.Skip(1).Select(number => NoteNumber(document, number))];
            foreach (var note in gone.DistinctBy(note => note.Reference))
                Notes.Delete(edit, pages[note.Page], note.Reference);
        });
    }
}
