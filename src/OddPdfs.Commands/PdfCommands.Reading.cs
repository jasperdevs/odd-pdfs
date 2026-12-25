using System.Globalization;
using System.Text;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Commands that only read.</summary>
public static partial class PdfCommands
{
    private static readonly Option WholeWords = new("--whole-words", "only as a word of its own"), Exact = new("--exact", "capital letters and accents have to be the same");

    private static Command[] Reading(Host host) =>
    [
        new("info FILE...", "Shows what a file says about itself.", run => Info(run, host))
        {
            Options = Work.Reads,
            Examples = ["info report.pdf", "info *.pdf --json", "cat report.pdf | oddpdfs info -"],
        },
        new("text FILE...", "Writes the text of the pages.", run => Text(run, host))
        {
            Options = [Work.Pages, .. Work.Reads],
            Examples = ["text report.pdf", "text report.pdf --pages 2-4 > part.txt", "text *.pdf --json"],
        },
        new("find TEXT FILE...", "Finds text in files.", run => Find(run, host))
        {
            Options = [WholeWords, Exact, Work.Pages, .. Work.Reads],
            Examples = ["find invoice *.pdf", "find \"Jane Doe\" contract.pdf --exact", "find total report.pdf --json"],
            Also = ["search"],
            TakesDashes = true,
        },
        new("contents FILE...", "Lists the chapters.", run => Contents(run, host))
        {
            Options = Work.Reads,
            Examples = ["contents book.pdf", "contents book.pdf --json"],
        },
        new("links FILE...", "Lists the links and where they go.", run => Links(run, host))
        {
            Options = [Work.Pages, .. Work.Reads],
            Examples = ["links report.pdf", "links report.pdf --json"],
        },
        new("fields FILE...", "Lists the fields of a form and what is in them.", run => ListFields(run, host))
        {
            Options = Work.Reads,
            Examples = ["fields form.pdf", "fields form.pdf --json"],
        },
        new("notes FILE...", "Lists the notes and everything else that was put on the pages.", run => ListNotes(run, host))
        {
            Options = [Work.Pages, .. Work.Reads],
            Examples = ["notes contract.pdf", "notes *.pdf --json"],
        },
    ];

    private static Task Info(Run run, Host host)
    {
        var work = new Work(run, host);
        bool isNext = false;
        work.Each(file =>
        {
            using var document = work.Open(file);
            var view = document.View;
            var (width, height) = view.GetSize(0);
            string? About(string tag) => view.GetAbout(tag) is { Length: > 0 } text ? text : null;
            int fields = 0, notes = 0;
            try
            {
                fields = document.GetFields().Select(field => field.Field).Distinct().Count();
                notes = Enumerable.Range(0, view.PageCount).Sum(page => document.GetNotes(page).Count);
            }
            catch (PdfFormatException)
            {
                run.Note($"{file} is damaged. It can be read, but not changed.");
                view = document.View;
            }

            string[] notAllowed = [.. new[] { (Rights.Print, "print"), (Rights.Copy, "copy"), (Rights.Change, "change"), (Rights.Annotate, "add notes"), (Rights.FillForms, "fill in forms"), (Rights.Arrange, "arrange pages") }.Where(right => !document.Rights.HasFlag(right.Item1)).Select(right => right.Item2)];
            var scans = Enumerable.Range(0, view.PageCount).Where(page => Scans.IsScan(view, page)).Select(page => page + 1).ToList();
            var result = new FileInfoResult(Work.NameOf(file), file == "-" ? host.Piped!.Length : new FileInfo(file).Length, view.PageCount, PaperOf(width, height), Math.Round(width, 2), Math.Round(height, 2),
                About("Title"), About("Author"), About("Subject"), About("Creator"), DateOf(About("CreationDate")), DateOf(About("ModDate")), document.Lock is not null, notAllowed, document.SignatureCount, fields, notes, scans);
            run.Result(result, ResultJson.Default.FileInfoResult, info =>
            {
                var lines = new StringBuilder();
                void Add(string name, string? value) { if (!string.IsNullOrWhiteSpace(value)) lines.Append('\n').Append(name.PadRight(18)).Append(value.ReplaceLineEndings(" ")); }
                Add("Name", info.File is { } path ? Path.GetFileName(path) : null);
                Add("Folder", info.File is { } place ? Path.GetDirectoryName(place) : null);
                Add("Size", Work.SizeOf(info.Bytes));
                Add("Pages", info.Pages.ToString(CultureInfo.InvariantCulture));
                Add("Page size", FormattableString.Invariant($"{(info.Paper is { } name ? name + ", " : "")}{width / 72 * 25.4:0} × {height / 72 * 25.4:0} mm"));
                Add("Title", info.Title);
                Add("Author", info.Author);
                Add("Subject", info.Subject);
                Add("Made with", info.MadeWith);
                Add("Created", info.Created?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                Add("Changed", info.Changed?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                Add("Password", info.HasPassword ? "Yes" : "No");
                Add("Not allowed", string.Join(", ", info.NotAllowed));
                Add("Digital signature", info.Signatures > 0 ? "Yes. OddPDFs can't check who it is from." : null);
                Add("Fields", info.Fields > 0 ? info.Fields.ToString(CultureInfo.InvariantCulture) : null);
                Add("Notes", info.Notes > 0 ? info.Notes.ToString(CultureInfo.InvariantCulture) : null);
                Add("Scanned pages", PageRanges.Write(info.ScannedPages.Select(page => page - 1)));
                string text = lines.ToString()[1..];
                (text, isNext) = (isNext ? "\n" + text : text, true);
                return text;
            });
        });
        return Task.CompletedTask;
    }

    private static string? PaperOf(double width, double height)
    {
        var (small, large) = (Math.Min(width, height) / 72 * 25.4, Math.Max(width, height) / 72 * 25.4);
        foreach (var (name, a, b) in ((string, double, double)[])[("A3", 297, 420), ("A4", 210, 297), ("A5", 148, 210), ("Letter", 215.9, 279.4), ("Legal", 215.9, 355.6)])
            if (Math.Abs(small - a) < 2 && Math.Abs(large - b) < 2)
                return name;
        return null;
    }

    /// <summary>D:20240131120000+01'00'</summary>
    internal static DateTimeOffset? DateOf(string? text)
    {
        if (text is null)
            return null;
        string digits = new([.. text.SkipWhile(letter => !char.IsAsciiDigit(letter)).TakeWhile(char.IsAsciiDigit)]);
        if (digits.Length < 8 || !DateTime.TryParseExact(digits.Length >= 14 ? digits[..14] : digits[..8] + digits[8..].PadRight(6, '0'), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return null;
        string zone = text[(text.IndexOf(digits, StringComparison.Ordinal) + digits.Length)..].Replace("'", "");
        var ahead = zone.Length >= 3 && zone[0] is '+' or '-' && int.TryParse(zone.AsSpan(1, 2), out int hours) && hours < 14 ? new TimeSpan(hours, zone.Length >= 5 && int.TryParse(zone.AsSpan(3, 2), out int minutes) && minutes < 60 ? minutes : 0, 0) : TimeSpan.Zero;
        try
        {
            return new DateTimeOffset(date, zone.StartsWith('-') ? -ahead : ahead);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static Task Text(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            Work.Need(document, Rights.Copy);
            var view = document.View;
            bool isEmpty = true;
            var pages = Places.Pages(run, view.PageCount);
            foreach (int page in pages)
            {
                run.Stop.ThrowIfCancellationRequested();
                string text = view.GetAllText(page).Text.ReplaceLineEndings("\n").TrimEnd();
                isEmpty &= text.Length == 0;
                run.Result(new PageTextResult(Work.NameOf(file), page + 1, text), ResultJson.Default.PageTextResult, result => result.Text.ReplaceLineEndings() + (page == pages[^1] ? "" : Environment.NewLine));
            }

            if (isEmpty)
                run.Note($"{file} has no text. These pages may be pictures: {Name} searchable makes text of them.");
        });
        return Task.CompletedTask;
    }

    private static Task Find(Run run, Host host)
    {
        var work = new Work(run, host);
        string wanted = run.Words[0];
        int count = 0;
        bool isOneFile = run.Words.Count == 2;
        foreach (string file in host.Files(run, 1))
        {
            run.Stop.ThrowIfCancellationRequested();
            work.Try(file, () =>
            {
                using var document = work.Open(file);
                var view = document.View;
                foreach (int page in Places.Pages(run, view.PageCount))
                {
                    run.Stop.ThrowIfCancellationRequested();
                    var text = view.GetAllText(page);
                    foreach (var (start, length) in text.Find(wanted, run.Has(WholeWords), run.Has(Exact)))
                    {
                        count++;
                        run.Result(new FoundResult(Work.NameOf(file), page + 1, text.Text.Substring(start, length), LineOf(text.Text, start, length), [.. text.LinesOf(start, length).Select(Rounded)]),
                            ResultJson.Default.FoundResult, found => (isOneFile || file == "-" ? "" : file + ": ") + $"page {found.Page}: {found.Line}");
                    }
                }
            });
        }

        if (count == 0)
            run.Fail(wanted, "Nothing found.");
        return Task.CompletedTask;
    }

    private static AreaResult Rounded(RectD area) => new(Math.Round(area.Left, 2), Math.Round(area.Top, 2), Math.Round(area.Width, 2), Math.Round(area.Height, 2));

    /// <summary>The line it stands in, cut when that is a long one.</summary>
    private static string LineOf(string text, int start, int length)
    {
        int from = text.LastIndexOfAny(['\r', '\n'], Math.Max(0, start - 1)) + 1, to = text.IndexOfAny(['\r', '\n'], Math.Min(text.Length, start + length));
        if (from > start)
            from = start;
        if (to < 0)
            to = text.Length;
        const int around = 80;
        (int first, int last) = (Math.Max(from, start - around), Math.Min(to, start + length + around));
        return (first > from ? "…" : "") + text[first..last].ReplaceLineEndings(" ").Trim() + (last < to ? "…" : "");
    }

    private static Task Contents(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            var chapters = document.View.GetOutline();
            void Show(IReadOnlyList<OutlineItem> items, int level, string before)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    string number = before + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    run.Result(new ChapterResult(Work.NameOf(file), level, item.Title, item.Page >= 0 ? item.Page + 1 : null, item.Address, number), ResultJson.Default.ChapterResult,
                        chapter => new string(' ', (chapter.Level - 1) * 2) + chapter.Number + "  " + chapter.Title + (chapter.Page is { } page ? $"  {page}" : chapter.Address is { } address ? $"  {address}" : ""));
                    Show(item.Children, level + 1, number + ".");
                }
            }

            Show(chapters, 1, "");
            if (chapters.Count == 0)
                run.Note($"{file} has no chapters.");
        });
        return Task.CompletedTask;
    }

    private static Task Links(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            var pages = Places.Pages(run, document.View.PageCount).ToHashSet();
            foreach (var (number, page, link) in LinksOf(document).Where(one => pages.Contains(one.Page)))
                run.Result(new LinkResult(Work.NameOf(file), page + 1, link.Address is null ? link.Page + 1 : null, link.Address, Rounded(link.Area), number), ResultJson.Default.LinkResult,
                    found => $"{found.Number,3}  page {found.Page}: {found.Address ?? $"page {found.ToPage}"}");
        });
        return Task.CompletedTask;
    }

    private static string KindOf(FieldKind kind) => kind switch { FieldKind.CheckBox => "check box", FieldKind.Radio => "choice", FieldKind.Combo or FieldKind.List => "list", _ => kind.ToString().ToLowerInvariant() };

    private static Task ListFields(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            var fields = document.GetFields();
            foreach (var places in fields.GroupBy(field => field.Field))
            {
                var field = places.First();
                IReadOnlyList<string>? choices = field.Kind switch
                {
                    FieldKind.CheckBox => ["on", "off"],
                    FieldKind.Radio => [.. places.Select(place => place.On).Distinct()],
                    FieldKind.List or FieldKind.Combo => [.. field.Options.Select(option => option.Shown)],
                    _ => null,
                };
                string value = field.Kind switch
                {
                    FieldKind.CheckBox => places.Any(place => place.IsOn) ? "on" : "off",
                    FieldKind.Radio => places.FirstOrDefault(place => place.IsOn)?.On ?? "",
                    _ when field.IsPassword => "",
                    _ => field.Options.FirstOrDefault(option => option.Value == field.Value).Shown ?? field.Value,
                };
                run.Result(new FieldResult(Work.NameOf(file), field.Name, KindOf(field.Kind), value, choices, field.Page + 1, field.IsReadOnly, Rounded(field.Area)), ResultJson.Default.FieldResult,
                    one => $"{one.Name}={one.Value.ReplaceLineEndings(" ")}" + (one.Choices is { Count: > 0 } list ? $"  ({string.Join(", ", list)})" : one.Kind == "text" ? "" : $"  ({one.Kind})"));
            }

            if (fields.Count == 0)
                run.Note($"{file} has no fields to fill in.");
        });
        return Task.CompletedTask;
    }

    private static string KindOf(NoteKind kind) => kind switch { NoteKind.StrikeOut => "strike-out", NoteKind.Ink => "drawing", NoteKind.Picture => "signature or picture", _ => kind.ToString().ToLowerInvariant() };

    /// <summary>All notes, numbered from 1 through the whole file. The commands that change one take this number.</summary>
    private static IEnumerable<(int Number, Note Note)> NotesOf(PdfDocument document) =>
        Enumerable.Range(0, document.View.PageCount).SelectMany(document.GetNotes).Select((note, index) => (index + 1, note));

    private static Task ListNotes(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            var pages = Places.Pages(run, document.View.PageCount).ToHashSet();
            foreach (var (number, note) in NotesOf(document).Where(note => pages.Contains(note.Note.Page)))
            {
                run.Stop.ThrowIfCancellationRequested();
                run.Result(new NoteResult(Work.NameOf(file), number, note.Page + 1, KindOf(note.Kind), note.Text, note.Author, Colors.Write(note.Color), note.Changed, Rounded(note.Area)), ResultJson.Default.NoteResult,
                    one => $"{one.Number,3}  page {one.Page}  {one.Kind}" + (one.Author.Length > 0 ? $"  {one.Author}" : "") + (one.Text.Length > 0 ? $": {one.Text.ReplaceLineEndings(" ")}" : ""));
            }
        });
        return Task.CompletedTask;
    }
}
