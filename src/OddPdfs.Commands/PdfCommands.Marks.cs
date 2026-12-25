using System.Globalization;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Commands for what goes on every page, for several pages on a sheet, and for comparing two files.</summary>
public static partial class PdfCommands
{
    private static readonly Option First = new("--first NUMBER", "the number of the first of these pages. The one it has in the file if you don't say"), NotFirst = new("--not-first", "leave out the first of these pages, such as a cover"),
        LetterSize = new("--size POINTS", "how large the letters are, from 4 to 72"), Distance = new("--distance LENGTH", "from the edge of the page, such as 36 or 12mm. Half an inch if you don't say, and less on small pages"), Remove = new("--remove", "take away the ones that this command added");

    private static readonly (string Name, string About)[] Edges = [("--header", "in the middle at the top"), ("--header-left", "on the left at the top"), ("--header-right", "on the right at the top"), ("--footer", "in the middle at the bottom"), ("--footer-left", "on the left at the bottom"), ("--footer-right", "on the right at the bottom")];

    private static Command[] Marks(Host host) =>
    [
        new("page-numbers FILE...", "Writes page numbers on the pages.", InApp(host, "This writing", (run, _) => NumberPages(run, host), run => !IsSimple(MarkWords(run, host, run.Value("--text")))))
        {
            Options = [new("--place bottom|bottom-left|bottom-right|top|top-left|top-right", "where on the page. The bottom if you don't say"), new("--text TEXT", "what to write, such as \"Page {page} of {pages}\""), First, NotFirst, LetterSize, Color, Distance, Remove, Work.Pages, .. Work.Makes],
            Examples = ["page-numbers report.pdf -o numbered.pdf", "page-numbers report.pdf --text \"Page {page} of {pages}\" --place bottom-right --not-first -o numbered.pdf", "page-numbers numbered.pdf --remove -o plain.pdf"],
        },
        new("header-footer FILE...", "Writes the same text at the top or the bottom of the pages. {page}, {pages}, {date}, and {file} are filled in.", InApp(host, "This writing", (run, _) => PutHeader(run, host), run => !IsSimple(MarkWords(run, host, [.. Edges.Select(edge => run.Value(edge.Name))]))))
        {
            Options = [.. Edges.Select(edge => new Option(edge.Name + " TEXT", edge.About)), First, NotFirst, LetterSize, Color, Distance, Remove, Work.Pages, .. Work.Makes],
            Examples = ["header-footer report.pdf --header-left \"{file}\" --header-right \"{date}\" -o report-new.pdf", "header-footer *.pdf --footer \"Confidential\" -o marked/", "header-footer report-new.pdf --remove -o report.pdf"],
        },
        new("watermark FILE...", "Puts large, pale text or a picture on every page.", InApp(host, "This writing", (run, _) => PutWatermark(run, host), run => !IsSimple(MarkWords(run, host, run.Value("--text"))) || run.Value("--picture") is { } picture && NeedsSystem(picture)))
        {
            Options = [new("--text TEXT", "what to write. \\n begins a new line"), new("--picture FILE", "a picture instead of text"), new("--turn DEGREES", "how far it is turned. 45 for text, and 0 for a picture if you don't say"), new("--strength PERCENT", "how strong it is. 20 if you don't say"),
                new("--fill PERCENT", "how much of the page it takes. 80 for text, and 50 for a picture if you don't say"), new("--behind", "under what is on the page. A scan hides it then"), Color, Remove, Work.Pages, .. Work.Makes],
            Examples = ["watermark draft.pdf --text DRAFT -o marked.pdf", "watermark offer.pdf --picture logo.png --strength 10 --behind -o offer-logo.pdf", "watermark marked.pdf --remove -o draft.pdf"],
        },
        new("sheets FILE", "Puts several pages on each sheet, or makes a booklet to fold.", run => MakeSheets(run, host))
        {
            Options = [new("--per 2|4|6|9|16", "how many pages on each sheet. 2 if you don't say"), new("--booklet", "in the order of a booklet. Print it on both sides, turned at the short edge"), new("--paper a4|letter", "how large the sheets are. Like the file if you don't say"), new("--frames", "a thin line around each page"), Work.Pages, .. Work.MakesOne],
            Examples = ["sheets slides.pdf --per 4 -o handout.pdf", "sheets story.pdf --booklet --paper a4 -o booklet.pdf"],
        },
        new("compare OLD NEW", "Finds what changed from one file to another. Ends with 0 for no changes, 1 for changes, and 2 when it can't compare.", run => CompareFiles(run, host))
        {
            Options = [new("-o, --output PATH", "make a PDF with both side by side and every change marked. - writes to a pipe"), new("--only-changed", "leave out pages without changes in that PDF"), Passwords.Option, Option.Yes, Option.DryRun, Option.Json, Option.Quiet],
            Examples = ["compare contract-1.pdf contract-2.pdf", "compare contract-1.pdf contract-2.pdf -o changes.pdf", "compare old.pdf new.pdf --json"],
        },
    ];

    // Marks

    private static string FileWord(string file) => file == "-" ? "" : Path.GetFileNameWithoutExtension(file);

    /// <summary>All letters that have to be written, with those of the names of files when they are a part of it.</summary>
    private static string MarkWords(Run run, Host host, params string?[] texts)
    {
        string all = string.Concat(texts);
        return all + (all.Contains("{file}") ? string.Concat(host.Files(run).Select(FileWord)) : "");
    }

    private static string LineBreaks(string text) => text.Replace("\\n", "\n");

    /// <summary>What page numbers, headers, and footers have in common.</summary>
    private static Task PutMarks(Run run, Host host, MarkKind kind, Func<PageShape, MarkOptions> optionsFor)
    {
        var work = new Work(run, host);
        return work.ChangeAsync(Rights.Change, (file, document) =>
        {
            var pages = document.PageList;
            var on = Places.Pages(run, pages.Count);
            if (run.Has(Remove))
            {
                int count = 0;
                document.Change("Remove", edit => count = PageMarks.Remove(edit, [.. on.Distinct().Select(page => pages[page])], kind));
                if (count == 0)
                    run.Note($"{file} has none that {Name} added.");
                return null;
            }

            var view = document.View;
            var options = optionsFor(view.GetShape(on.Min())) with { File = FileWord(file), Date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
            document.Change("Marks", edit => PageMarks.Add(edit, pages, view.GetShape, on, options));
            return null;
        });
    }

    private static MarkOptions Common(Run run, MarkKind kind, PageShape page) => new(kind)
    {
        FirstNumber = run.Number(First.Name, 0, 1_000_000),
        SkipFirst = run.Has(NotFirst),
        Size = run.Number(LetterSize.Name, 4, 72),
        Color = Colors.Of(run, "black"),
        Distance = run.Value(Distance.Name) is { } typed ? Places.Length(Distance.Name, typed, page.Height) : null,
    };

    private static Task NumberPages(Run run, Host host) => PutMarks(run, host, MarkKind.PageNumbers, page =>
    {
        string text = LineBreaks(run.Value("--text") ?? "{page}"), place = run.Value("--place") ?? "bottom";
        if (!text.Contains("{page}"))
            throw new Mistake("--text needs {page} in it, where the number goes.");
        var mark = place.EndsWith("-left", StringComparison.Ordinal) ? new MarkText(Left: text) : place.EndsWith("-right", StringComparison.Ordinal) ? new MarkText(Right: text) : new MarkText(Middle: text);
        var options = Common(run, MarkKind.PageNumbers, page);
        return place.StartsWith("top", StringComparison.Ordinal) ? options with { Header = mark } : options with { Footer = mark };
    });

    private static Task PutHeader(Run run, Host host)
    {
        string Of(string name) => LineBreaks(run.Value(name) ?? "");
        MarkText header = new(Of("--header-left"), Of("--header"), Of("--header-right")), footer = new(Of("--footer-left"), Of("--footer"), Of("--footer-right"));
        if (header.IsEmpty && footer.IsEmpty && !run.Has(Remove))
            throw new Mistake("Which text? Add --header, --footer, or one of the others, such as --footer \"Page {page}\".");
        return PutMarks(run, host, MarkKind.HeaderFooter, page => Common(run, MarkKind.HeaderFooter, page) with { Header = header, Footer = footer });
    }

    private static Task PutWatermark(Run run, Host host)
    {
        string text = LineBreaks(run.Value("--text") ?? "").Trim();
        bool hasPicture = run.Has("--picture");
        if (!run.Has(Remove) && hasPicture == text.Length > 0)
            throw new Mistake("Which watermark? Add --text or --picture, one of them.");
        byte[]? picture = run.Value("--picture") is { } name ? File.ReadAllBytes(name) : null;
        if (picture is not null && Pictures.Read(picture) is null)
            throw new IOException("This picture can't be used. Its kind is not known here.");
        return PutMarks(run, host, MarkKind.Watermark, _ => new MarkOptions(MarkKind.Watermark)
        {
            Text = text,
            Picture = picture,
            Angle = run.Number("--turn", -360, 360) ?? (hasPicture ? 0 : 45),
            Strength = (run.Number("--strength", 1, 100) ?? 20) / 100d,
            Fill = (run.Number("--fill", 1, 100) ?? (hasPicture ? 50 : 80)) / 100d,
            Behind = run.Has("--behind"),
            Color = Colors.Of(run, "black"),
        });
    }

    // Sheets

    private static Task MakeSheets(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption(), file = run.Words[0];
        if (run.Has("--per") && run.Has("--booklet"))
            throw new Mistake("Take one of --per and --booklet. A booklet has two pages on each side.");
        using var document = work.Open(file);
        Work.Need(document, Rights.Arrange);
        var options = new SheetOptions(int.Parse(run.Value("--per") ?? "2", CultureInfo.InvariantCulture), run.Has("--booklet"), run.Value("--paper") switch { "a4" => SheetPaper.A4, "letter" => SheetPaper.Letter, _ => SheetPaper.LikeTheFile },
            run.Has("--frames"), Places.Pages(run, document.View.PageCount));
        using var made = Sheets.Make(document, options, ProgressOf(run, file), run.Stop);
        work.Save(made, work.Target(output, file, many: false, name: (file == "-" ? "pipe" : FileWord(file)) + (options.Booklet ? " booklet.pdf" : " sheets.pdf")));
        return Task.CompletedTask;
    }

    // Comparing

    private static Task CompareFiles(Run run, Host host)
    {
        var work = new Work(run, host);
        string before = run.Words[0], after = run.Words[1];
        if (before == "-" && after == "-")
            throw new Mistake("Only one of the files can come through the pipe.");
        if (run.Has("--only-changed") && !run.Has(Option.Output))
            throw new Mistake("--only-changed is for the PDF. Add -o and a name.");
        try
        {
            using var old = Open(before);
            using var now = Open(after);
            var found = Compare.Find(old, now, ProgressOf(run, after), run.Stop);
            if (run.Has(Option.Output))
            {
                using var made = Compare.Show(old, now, found, before == "-" ? "" : Path.GetFileName(before), after == "-" ? "" : Path.GetFileName(after), run.Has("--only-changed"), progress: ProgressOf(run, after), stop: run.Stop);
                work.Save(made, work.Target(run.Value("--output")!, after, many: false, name: "Changes.pdf"));
                run.Note(found.Differences.Count == 0 ? "No changes." : Work.Count(found.Differences.Count, "change") + ".");
            }
            else
            {
                foreach (var one in found.Differences)
                    run.Result(new ChangeResult(KindOf(one.Kind), one.Before, one.After, PlacesOf(one.BeforePlaces), PlacesOf(one.AfterPlaces)), ResultJson.Default.ChangeResult, _ => LineOf(one));
                if (found.Differences.Count == 0)
                    run.Note("No changes.");
            }

            host.Code = found.Differences.Count == 0 ? 0 : 1;
        }
        catch (Exception ex) when (Problems.IsOfFile(ex))
        {
            run.Fail("compare", Problems.Explain(ex) ?? ex.Message);
            host.Code = 2;
        }

        return Task.CompletedTask;

        PdfDocument Open(string file)
        {
            try
            {
                var document = work.Open(file);
                if (document.Rights.HasFlag(Rights.Copy))
                    return document;
                document.Dispose();
                throw new IOException("Whoever made this file does not allow that. With the password for changing it you can.");
            }
            catch (Exception ex) when (Problems.IsOfFile(ex))
            {
                throw new IOException($"{file}: {Problems.Explain(ex) ?? ex.Message}");
            }
        }
    }

    private static string KindOf(DifferenceKind kind) => kind switch { DifferenceKind.PageGone => "page gone", DifferenceKind.PageNew => "page new", _ => kind.ToString().ToLowerInvariant() };
    private static IReadOnlyList<PlaceResult> PlacesOf(IReadOnlyList<DifferencePlace> places) => [.. places.Select(place => new PlaceResult(place.Page + 1, [.. place.Areas.Select(Rounded)]))];

    /// <summary>One change in one line. The page is that of the new file, unless only the old one has it.</summary>
    private static string LineOf(Difference one)
    {
        static string Short(string text)
        {
            const int most = 200;
            text = text.ReplaceLineEndings(" ");
            return text.Length > most ? text[..(most - 1)].TrimEnd() + "…" : text;
        }

        int page = (one.AfterPlaces.Count > 0 ? one.AfterPlaces : one.BeforePlaces)[0].Page + 1;
        return one.Kind switch
        {
            DifferenceKind.PageGone => $"old page {page} is gone",
            DifferenceKind.PageNew => $"page {page} is new",
            DifferenceKind.Looks => $"{(one.AfterPlaces.Count > 0 ? "" : "old ")}page {page} looks different",
            DifferenceKind.Gone => $"old page {page}: gone: {Short(one.Before)}",
            DifferenceKind.New => $"page {page}: new: {Short(one.After)}",
            _ => $"page {page}: {Short(one.Before)} -> {Short(one.After)}",
        };
    }
}
