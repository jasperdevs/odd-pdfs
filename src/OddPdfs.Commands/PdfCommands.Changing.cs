using System.Text.Json;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>Commands that change a whole file: its size, its forms, its password, and what is blacked out.</summary>
public static partial class PdfCommands
{
    private static readonly Option Words = new("--text TEXT...", "every place where this stands"), Areas = new("--area AREA...", "a place on a page, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm");

    private static Command[] Changing(Host host) =>
    [
        new("smaller FILE...", "Makes files smaller.", run => MakeSmaller(run, host))
        {
            Options = [new("--how light|medium|strong|tidy", "light for printing, medium for mail, strong as small as it gets, and tidy keeps the look"), .. Work.Makes],
            Examples = ["smaller scan.pdf -o small.pdf", "smaller *.pdf --how strong -o small/", "smaller scan.pdf --how light -o small.pdf --dry-run --json"],
            Also = ["compress"],
        },
        new("black-out FILE...", "Takes text and pictures out for good and leaves black places.", run => MakeBlack(run, host))
        {
            Options = [Words, WholeWords, Exact, Areas, Work.Pages, .. Work.Makes],
            Examples = ["black-out letter.pdf --text \"Jane Doe\" -o public.pdf", "black-out letter.pdf --area 1:20mm,250mm,60mm,20mm -o public.pdf", "black-out *.pdf --text 555-0100 --text jane@example.com -o public/"],
            Also = ["redact"],
        },
        new("fill FILE [NAME=VALUE...]", "Fills in a form.", InApp(host, "This writing", (run, _) => Fill(run, host), run => run.Words.Skip(1).Any(word => !IsSimple(word)) || run.Has("--values") && !IsSimple(string.Concat(ValuesOf(run, host).Select(pair => pair.Value)))))
        {
            Options = [new("--values FILE", "take names and values from this file with JSON, such as {\"name\": \"Jane\"}"), new("--flatten", "make the form a part of the pages, so that nobody changes it"), .. Work.MakesOne],
            Examples = ["fill form.pdf \"name=Jane Doe\" agree=on -o filled.pdf", "fill form.pdf --values answers.json --flatten -o filled.pdf"],
        },
        new("flatten FILE...", "Makes notes and forms a fixed part of the pages.", run => new Work(run, host).ChangeAsync(Rights.Change, (file, document) => { FlattenAll(run, file, document); return null; }))
        {
            Options = Work.Makes,
            Examples = ["flatten filled.pdf -o fixed.pdf", "flatten *.pdf -o fixed/"],
        },
        new("searchable FILE...", "Reads the text in scanned pages, so that it can be found and copied.", InApp(host, "Reading text in pictures", (run, parts) => MakeSearchable(run, host, parts)))
        {
            Options = [new("--language LANGUAGE", "the language of the text, such as en or de. The one of the system if you don't say"), new("--all", "also pages that have text already"), Work.Pages, .. Work.Makes],
            Examples = ["searchable scan.pdf -o scan-text.pdf", "searchable *.pdf --language de -o searchable/"],
            Also = ["ocr"],
        },
        new("straighten FILE...", "Turns scanned pages that lie a little crooked.", run => StraightenScans(run, host))
        {
            Options = [Work.Pages, .. Work.Makes],
            Examples = ["straighten scan.pdf -o scan-straight.pdf", "straighten *.pdf --pages 1-3 -o straight/"],
            Also = ["deskew"],
        },
        new("languages", "Lists the languages that text in scanned pages can be read in.", InApp(host, "Reading text in pictures", (run, parts) =>
        {
            var languages = parts.Languages();
            foreach (var (tag, name) in languages.OrderBy(language => language.Tag, StringComparer.Ordinal))
                run.Result(new LanguageResult(tag, name), ResultJson.Default.LanguageResult, language => $"{language.Language,-10}{language.Name}");
            if (languages.Count == 0)
                run.Fail("languages", parts.NoLanguages);
            return Task.CompletedTask;
        }))
        {
            Options = [Option.Json, Option.Quiet],
            Examples = ["languages", "languages --json"],
        },
        new("lock FILE...", "Puts a password on files, or changes it.", run => PutLock(run, host))
        {
            Options = [Passwords.New, .. Work.Makes],
            Examples = ["lock contract.pdf -o locked.pdf", "lock *.pdf --new-password-file password.txt -o locked/"],
        },
        new("unlock FILE...", "Takes the password away.", run => new Work(run, host).ChangeAsync(Rights.All, (file, document) =>
        {
            if (document.Lock is null)
                run.Note($"{file} has no password.");
            document.SetLock("Take the password away", null);
            return null;
        }))
        {
            Options = Work.Makes,
            Examples = ["unlock locked.pdf -o open.pdf", "unlock *.pdf --password-file password.txt -o open/"],
        },
    ];

    private static Task MakeSmaller(Run run, Host host) => new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
    {
        var options = run.Value("--how") switch { "light" => SmallerOptions.Light, "strong" => SmallerOptions.Strong, "tidy" => SmallerOptions.Lossless, _ => SmallerOptions.Medium };
        long before = document.Measure();
        document.Change("Make smaller", edit => Smaller.Apply(edit, options, ProgressOf(run, file), run.Stop));
        if (document.Measure() >= before)
        {
            document.Undo();
            run.Note($"{file} is as small as it gets this way.");
        }

        return null;
    });

    /// <summary>The engine tells how far it is on other threads, and right away.</summary>
    private sealed class Teller(Action<double> tell) : IProgress<double>
    {
        public void Report(double value) => tell(value);
    }

    private static IProgress<double> ProgressOf(Run run, string file) => new Teller(done => run.Progress((long)(done * 1000), 1000, file));

    /// <summary>The places that --text and --area mean, by page.</summary>
    private static Dictionary<int, IReadOnlyList<RectD>> Marked(Run run, PdfView view)
    {
        if (!run.Has(Words) && !run.Has(Areas))
            throw new Mistake("Which places? Add --text and what stands there, or --area and a place.");
        var all = new Dictionary<int, List<RectD>>();
        void Mark(int page, IEnumerable<RectD> areas)
        {
            if (!all.TryGetValue(page, out var list))
                all[page] = list = [];
            list.AddRange(areas.Where(area => !area.IsEmpty && !list.Contains(area)));
        }

        var wanted = run.Values(Words.Name);
        if (wanted.Count > 0)
            foreach (int page in Places.Pages(run, view.PageCount).Distinct())
            {
                run.Stop.ThrowIfCancellationRequested();
                var text = view.GetAllText(page);
                foreach (string one in wanted)
                    foreach (var (start, length) in text.Find(one, run.Has(WholeWords), run.Has(Exact)))
                        Mark(page, text.LinesOf(start, length));
            }

        foreach (string area in run.Values(Areas.Name))
        {
            var (page, place) = Places.Area(Areas.Name, area, view);
            Mark(page, [place]);
        }

        // Then nothing is written: a file that looks done and isn't would be the worst of all.
        if (all.Values.Sum(list => list.Count) == 0)
            throw new IOException("Nothing found, so nothing was changed.");
        return all.Where(page => page.Value.Count > 0).ToDictionary(page => page.Key, page => (IReadOnlyList<RectD>)page.Value);
    }

    private static Task MakeBlack(Run run, Host host) => new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
    {
        var places = Marked(run, document.View);
        // The one place where the command does it. What it gives back is said by whoever calls this.
        IReadOnlyList<int> left = document.BlackOut("Black out", places, ProgressOf(run, file));
        run.Note($"{file}: {Work.Count(places.Values.Sum(list => list.Count), "place")} blacked out.");
        return left;
    });

    /// <summary>Whether the fonts of every PDF have these letters. The rest needs the fonts of the system.</summary>
    private static bool IsSimple(string text) => StandardFont.CanWrite(text.Replace("\r", ""));

    private static IReadOnlyList<KeyValuePair<string, string>> ValuesOf(Run run, Host host)
    {
        string file = run.Value("--values")!;
        if (file == "-")
            throw new Mistake("--values needs a file.");
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(file));
            return [.. json.RootElement.EnumerateObject().Select(one => new KeyValuePair<string, string>(one.Name, one.Value.ValueKind switch
            {
                JsonValueKind.True => "on",
                JsonValueKind.False => "off",
                JsonValueKind.Null => "",
                JsonValueKind.Array => string.Join('\n', one.Value.EnumerateArray().Select(item => item.ToString())),
                _ => one.Value.ToString(),
            }))];
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            throw new Mistake($"{file} has to be JSON with names and values, such as {{\"name\": \"Jane\"}}.");
        }
    }

    private static Task Fill(Run run, Host host)
    {
        var values = run.Words.Skip(1).Select(word => word.IndexOf('=') is > 0 and var cut ? new KeyValuePair<string, string>(word[..cut], word[(cut + 1)..])
            : throw new Mistake($"\"{word}\" needs a name and a value, such as name=Jane.")).ToList();
        if (run.Has("--values"))
            values.InsertRange(0, ValuesOf(run, host));
        if (values.Count == 0)
            throw new Mistake($"Fill in what? Add name=value. {Name} fields lists the names.");
        var work = new Work(run, host);
        string output = work.OutputOption(), file = run.Words[0];
        bool fixes = run.Has("--flatten");
        using var document = work.Open(file);
        work.Ask(file, document, fixes ? Rights.Change : Rights.FillForms, onlyNotes: !fixes);
        foreach (var (name, value) in values)
        {
            // A name can end with what belongs to one place, so the whole one counts first.
            var places = document.GetFields().Where(field => field.Name == name).ToList();
            if (places.Count == 0)
                places = [.. document.GetFields().Where(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))];
            if (places.Count == 0)
                throw new Mistake($"There is no field \"{name}\". {Name} fields lists the names.");
            if (places[0].IsReadOnly)
                throw new IOException($"The field \"{name}\" can't be changed.");
            var (place, wanted) = Choose(places, value);
            document.Change("Fill in", edit => Fields.Fill(edit, place, wanted), onlyNotes: true);
        }

        if (fixes)
            FlattenAll(run, file, document);
        work.Save(document, work.Target(output, file, many: false));
        return Task.CompletedTask;
    }

    /// <summary>The place of a field that gets it, and how the file writes this value.</summary>
    private static (FieldPlace Place, string Value) Choose(IReadOnlyList<FieldPlace> places, string value)
    {
        var first = places[0];
        bool isOff = value.Length == 0 || value.ToLowerInvariant() is "off" or "no" or "false";
        switch (first.Kind)
        {
            case FieldKind.CheckBox:
                if (isOff)
                    return (first, "Off");
                return places.FirstOrDefault(place => place.On.Equals(value, StringComparison.OrdinalIgnoreCase)) is { } named ? (named, named.On)
                    : value.ToLowerInvariant() is "on" or "yes" or "true" ? (first, first.On) : throw new Mistake($"The field \"{first.Name}\" can be on or off, not \"{value}\".");
            case FieldKind.Radio:
                if (isOff && !places.Any(place => place.On.Equals(value, StringComparison.OrdinalIgnoreCase)))
                    return (first, "Off");
                var chosen = places.FirstOrDefault(place => place.On.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? throw new Mistake($"The field \"{first.Name}\" can be {string.Join(", ", places.Select(place => place.On).Distinct())}, not \"{value}\".");
                return (chosen, chosen.On);
            case FieldKind.List or FieldKind.Combo:
                var picked = value.Split('\n').Select(one => first.Options.FirstOrDefault(option => option.Shown == one || option.Value == one) is { Shown: not null } option ? option.Value
                    : first.IsEditable || one.Length == 0 ? one : throw new Mistake($"The field \"{first.Name}\" can be {string.Join(", ", first.Options.Select(option => option.Shown))}, not \"{one}\".")).ToList();
                return (first, string.Join('\n', picked));
            case FieldKind.Text:
                if (first.MaxLength > 0 && value.Length > first.MaxLength)
                    throw new Mistake($"The field \"{first.Name}\" has room for {first.MaxLength} letters, and this has {value.Length}.");
                return (first, value);
            default:
                throw new Mistake($"The field \"{first.Name}\" is for a {KindOf(first.Kind)}, not for text.");
        }
    }

    private static void FlattenAll(Run run, string file, PdfDocument document)
    {
        var pages = document.PageList;
        document.Change("Fix notes and forms", edit =>
        {
            foreach (var page in pages)
                Notes.Flatten(edit, page);
        });
        if (document.HasNotes)
            run.Note($"{file}: Notes with text to open and attached files stay as they are.");
    }

    private static async Task MakeSearchable(Run run, Host host, IAppParts parts)
    {
        var languages = parts.Languages();
        if (languages.Count == 0)
            throw new IOException(parts.NoLanguages);
        string tag = run.Value("--language") is { } wanted
            ? Best(languages, wanted) ?? throw new Mistake($"There is no language {wanted} here. {Name} languages lists them.")
            : Best(languages, System.Globalization.CultureInfo.CurrentUICulture.Name) ?? languages[0].Tag;
        await new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
        {
            var view = document.View;
            var pages = Places.Pages(run, view.PageCount).Distinct().Where(page => run.Has("--all") || Scans.IsScan(view, page)).ToList();
            if (pages.Count == 0)
            {
                run.Note($"{file}: All pages have text already.");
                return null;
            }

            var read = PageReading.ReadAsync(view, pages, tag, parts, new Teller(done => run.Progress((long)done, pages.Count, file)), run.Stop).GetAwaiter().GetResult();
            if (read.Values.Sum(words => words.Count) == 0)
            {
                run.Note($"{file}: No text was found on these pages.");
                return null;
            }

            PageReading.Write(document, "Make searchable", read);
            return null;
        }).ConfigureAwait(false);
    }

    /// <summary>The language itself, or else one for another country.</summary>
    internal static string? Best(IReadOnlyList<(string Tag, string Name)> languages, string wanted) =>
        languages.FirstOrDefault(language => language.Tag.Equals(wanted, StringComparison.OrdinalIgnoreCase)).Tag
        ?? languages.FirstOrDefault(language => language.Name.Equals(wanted, StringComparison.CurrentCultureIgnoreCase)).Tag
        ?? languages.FirstOrDefault(language => language.Tag.Split('-')[0].Equals(wanted.Split('-')[0], StringComparison.OrdinalIgnoreCase)).Tag;

    private static Task PutLock(Run run, Host host)
    {
        string? password = Passwords.Given(run, host, Passwords.New, Passwords.NewVariable);
        if (password is null && host.AskPassword is { } ask)
        {
            password = ask("New password:");
            run.Stop.ThrowIfCancellationRequested();
            if (password?.Length > 0 && ask("The same again:") != password)
                throw new Mistake("The two are not the same.");
        }

        if (string.IsNullOrEmpty(password))
            throw new Mistake($"Which password? Give it with {Passwords.New.Name}, or in the variable {Passwords.NewVariable}.");
        return new Work(run, host).ChangeAsync(Rights.All, (_, document) =>
        {
            document.SetLock("Password", new PasswordLock(password, null));
            return null;
        });
    }
}

/// <summary>Reads the text in the pictures of pages, and puts it behind them.</summary>
internal static class PageReading
{
    public static async Task<Dictionary<int, List<(string Text, RectD Area)>>> ReadAsync(PdfView view, IReadOnlyList<int> pages, string language, IAppParts parts, IProgress<double>? progress, CancellationToken stop)
    {
        var found = new Dictionary<int, List<(string, RectD)>>();
        int number = 0;
        foreach (int page in pages)
        {
            stop.ThrowIfCancellationRequested();
            progress?.Report(++number);
            var (width, height) = view.GetSize(page);
            // 300 dpi is what text is read best at. A poster gets less, for the memory.
            double scale = Math.Min(300 / 72d, parts.LargestPicture / Math.Max(width, height));
            scale = Math.Min(scale, Math.Sqrt(40e6 / Math.Max(1, width * height)));
            var picture = view.DrawPage(page, scale, annotations: false);
            var words = await parts.ReadTextAsync(picture, language, stop).ConfigureAwait(false);
            found[page] = [.. words.Select(word => (word.Text, new RectD(word.Area.Left / scale, word.Area.Top / scale, word.Area.Right / scale, word.Area.Bottom / scale)))];
        }

        return found;
    }

    public static void Write(PdfDocument document, string name, Dictionary<int, List<(string Text, RectD Area)>> found)
    {
        var pages = document.PageList;
        var shapes = found.Keys.ToDictionary(page => page, document.View.GetShape);
        document.Change(name, edit =>
        {
            foreach (var (page, words) in found)
                Scans.AddWords(edit, pages[page], shapes[page], words);
        });
    }
}
