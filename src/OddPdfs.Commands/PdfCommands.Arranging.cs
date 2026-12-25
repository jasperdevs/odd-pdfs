using System.Globalization;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Commands for whole pages, and for making files of files.</summary>
public static partial class PdfCommands
{
    private static readonly string[] PictureEndings = [".png", ".jpg", ".jpeg", ".jfif", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif"];

    private static bool IsPicture(string path) => PictureEndings.Contains(Path.GetExtension(path).ToLowerInvariant());

    private static Command[] Arranging(Host host) =>
    [
        new("merge FILE...", "Makes one PDF of PDFs and pictures, in this order.", InApp(host, "This kind of picture", (run, _) => Merge(run, host), run => host.Files(run).Any(NeedsSystem)))
        {
            Options = [new("--no-chapters", "no chapter for each file. The chapters inside of them stay"), .. Work.Makes],
            Examples = ["merge a.pdf b.pdf -o all.pdf", "merge scan*.jpg -o scans.pdf", "merge --files-from list.txt -o all.pdf"],
        },
        new("split FILE", "Makes several files of one. Each page becomes a file if you don't say more.", run => Split(run, host))
        {
            Options = [new("--every NUMBER", "this many pages in each file"), new("--pages PAGES", "each part becomes a file, such as 1-3,4-10,11"), new("--chapters", "a file for every chapter"), .. Work.MakesOne],
            Examples = ["split book.pdf -o pages", "split book.pdf --every 10 -o parts", "split book.pdf --chapters -o chapters"],
        },
        new("extract FILE", "Puts copies of some pages into a new file.", run => Extract(run, host))
        {
            Options = [Work.Pages, .. Work.MakesOne],
            Examples = ["extract report.pdf --pages 2-4 -o part.pdf", "extract report.pdf --pages 5,1 -o - > part.pdf"],
            Also = ["pages"],
        },
        new("delete FILE...", "Deletes pages.", run => Delete(run, host))
        {
            Options = [Work.Pages, .. Work.Makes],
            Examples = ["delete report.pdf --pages 3,7-9 -o shorter.pdf"],
        },
        new("move FILE", "Moves pages to another place.", run => Move(run, host))
        {
            Options = [Work.Pages, new("--to PAGE", "the page they become, such as 1, or last"), .. Work.MakesOne],
            Examples = ["move report.pdf --pages 5-6 --to 1 -o report-new.pdf"],
        },
        new("duplicate FILE", "Puts copies of pages behind them.", run => Duplicate(run, host))
        {
            Options = [Work.Pages, .. Work.MakesOne],
            Examples = ["duplicate form.pdf --pages 1 -o forms.pdf"],
        },
        new("turn FILE...", "Turns pages.", run => Turn(run, host))
        {
            Options = [new("--to right|left|around", "which way. Right if you don't say"), Work.Pages, .. Work.Makes],
            Examples = ["turn scan.pdf -o upright.pdf", "turn *.pdf --to left --pages 1 -o turned/"],
            Also = ["rotate"],
        },
        new("add FILE MORE...", "Adds the pages of other PDFs, and pictures as pages.", InApp(host, "This kind of picture", (run, _) => Add(run, host), run => host.Files(run, 1).Any(NeedsSystem)))
        {
            Options = [After, .. Work.Makes],
            Examples = ["add report.pdf cover.png --after 0 -o complete.pdf", "add report.pdf annex.pdf -o complete.pdf"],
        },
        new("blank FILE", "Adds an empty page.", run => Blank(run, host))
        {
            Options = [After, .. Work.MakesOne],
            Examples = ["blank report.pdf --after 1 -o report-new.pdf"],
        },
        new("pictures FILE...", "Saves pages as pictures.", run => MakePictures(run, host))
        {
            Options = [new("--kind png|jpeg", "png keeps every detail, jpeg makes smaller files"), new("--dpi NUMBER", "how sharp, from 36 to 1200. 150 if you don't say"), new("--area X,Y,WIDTH,HEIGHT", "only this part of each page, such as 20mm,20mm,80mm,50mm"), Work.Pages, .. Work.Makes],
            Examples = ["pictures slides.pdf -o pictures", "pictures slides.pdf --pages 1 -o cover.png", "pictures *.pdf --kind jpeg --dpi 96 -o previews"],
        },
    ];

    private static readonly Option After = new("--after PAGE", "behind this page. 0 is the front, and the end if you don't say");

    /// <summary>Whether only the system can read this picture. The command can't, the app can.</summary>
    private static bool NeedsSystem(string file)
    {
        if (file == "-" || !IsPicture(file))
            return false;
        try
        {
            return Pictures.Read(File.ReadAllBytes(file)) is null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // Said later, by the command itself.
        }
    }

    /// <summary>Brings the pages of all these files into another one.</summary>
    private sealed class Sources : IDisposable
    {
        private readonly List<(string File, PdfDocument? Document, byte[]? Picture)> _files = [];
        public bool HasLocked => _files.Any(file => file.Document?.Lock is not null);

        public static Sources Open(Work work, IReadOnlyList<string> files)
        {
            var all = new Sources();
            int missing = 0;
            for (int i = 0; i < files.Count; i++)
            {
                string file = files[i];
                work.Run.Stop.ThrowIfCancellationRequested();
                work.Run.Progress(i, files.Count, file);
                int before = all._files.Count;
                work.Try(file, () =>
                {
                    if (IsPicture(file) || file == "-" && work.ReadAll(file) is var piped && !HasPdf(piped))
                    {
                        byte[] picture = work.ReadAll(file);
                        if (Pictures.Read(picture) is null)
                            throw new IOException("This picture can't be read.");
                        all._files.Add((file, null, picture));
                        return;
                    }

                    var document = work.Open(file);
                    try
                    {
                        Work.Need(document, Rights.Arrange);
                        _ = document.File;
                        all._files.Add((file, document, null));
                    }
                    catch
                    {
                        document.Dispose();
                        throw;
                    }
                });
                missing += before == all._files.Count ? 1 : 0;
            }

            if (all._files.Count == 0)
                throw new IOException("Nothing was made, because none of these files can be used.");
            // Half a file that looks like a whole one would be worse than none.
            if (missing > 0)
                work.Run.Confirm(missing == 1 ? "Go on without this file?" : $"Go on without these {missing} files?");
            return all;
        }

        private static bool HasPdf(byte[] data) => data.AsSpan(0, Math.Min(1024, data.Length)).IndexOf("%PDF"u8) >= 0;

        /// <param name="staysOpen">These files are open for as long as the new one is needed, so nothing is copied into memory.</param>
        /// <param name="named">Each file becomes a chapter. Those that they have come along in any case.</param>
        public List<PdfRef> AddTo(PdfFile.Edit edit, bool staysOpen = false, bool named = false)
        {
            var pages = new List<PdfRef>();
            foreach (var (file, document, picture) in _files)
            {
                int before = pages.Count, chapters = named ? Chapters.Count(edit) : 0;
                AddPages(document, picture);
                if (named && pages.Count > before)
                    Chapters.Surround(edit, chapters, Path.GetFileNameWithoutExtension(file), pages[before]);
            }

            return pages;

            void AddPages(PdfDocument? document, byte[]? picture)
            {
                if (document is not null)
                    pages.AddRange(Pages.Import(edit, staysOpen ? document.File : document.Copy(), Enumerable.Range(0, document.View.PageCount), staysOpen));
                else if (Pictures.AddPage(edit, picture!) is { } page)
                    pages.Add(page);
            }
        }

        /// <summary>After writing: these files were read until then, and another program may have written into one meanwhile.</summary>
        public void NeedUnchanged()
        {
            foreach (var file in _files)
                if (file.Document?.IsOvertaken() == true)
                    throw new IOException($"Another program changed {file.File} meanwhile, so nothing was saved.");
        }

        public void Dispose()
        {
            foreach (var file in _files)
                file.Document?.Dispose();
        }
    }

    private static Task Merge(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption();
        var files = host.Files(run);
        using var sources = Sources.Open(work, files);
        var (made, count) = PdfDocument.Compose((edit, pages) => pages.AddRange(sources.AddTo(edit, staysOpen: true, named: !run.Has("--no-chapters"))));
        work.Save(stream =>
        {
            PdfWriter.WriteAll(made, stream);
            sources.NeedUnchanged();
        }, count, work.Target(output, files[0], many: false, name: "Merged.pdf"));
        if (sources.HasLocked)
            run.Note($"The new file has no password. {Name} lock gives it one.");
        return Task.CompletedTask;
    }

    private static Task Split(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption(), file = run.Words[0];
        if (output == "-")
            throw new Mistake("Several files can't go into the pipe. Add -o and a folder.");
        if (new[] { "--every", "--pages", "--chapters" }.Count(run.Has) > 1)
            throw new Mistake("Take one of --every, --pages, and --chapters.");
        using var document = work.Open(file);
        Work.Need(document, Rights.Arrange);
        int count = document.View.PageCount;
        var parts = run.Has("--chapters") ? SplitParts.Chapters(SplitParts.ChaptersOf(document.View), count) ?? throw new IOException("This file has no chapters to split at.")
            : run.Value("--pages") is { } ranges ? SplitParts.Ranges(ranges, count) ?? throw new Mistake($"--pages needs numbers from 1 to {count} such as 1-3,4-10,11, not \"{ranges}\".")
            : SplitParts.Every(run.Number("--every", 1, 1_000_000) ?? 1, count);
        string name = file == "-" ? "pipe" : Path.GetFileNameWithoutExtension(file);
        var from = document.Copy();
        for (int i = 0; i < parts.Count; i++)
        {
            run.Progress(i, parts.Count, parts[i].Name);
            using var made = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, parts[i].Pages, staysOpen: true)), lockedLike: document);
            work.Save(made, work.Target(output, file, many: true, name: $"{name} {parts[i].Name}.pdf"));
        }

        return Task.CompletedTask;
    }

    private static Task Extract(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption(), file = run.Words[0];
        using var document = work.Open(file);
        Work.Need(document, Rights.Arrange);
        var chosen = Places.Pages(run, document.View.PageCount, needed: true);
        using var made = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, document.Copy(), chosen, staysOpen: true)), lockedLike: document);
        work.Save(made, work.Target(output, file, many: false, name: (file == "-" ? "pipe" : Path.GetFileNameWithoutExtension(file)) + " " + PageRanges.Write(chosen) + ".pdf"));
        return Task.CompletedTask;
    }

    private static Task Delete(Run run, Host host) => new Work(run, host).EditAsync("Delete pages", Rights.Arrange, (_, edit, pages) =>
    {
        var chosen = Places.Pages(run, pages.Count, needed: true).ToHashSet();
        if (chosen.Count >= pages.Count)
            throw new IOException("These are all pages of the file. At least one has to stay.");
        Pages.Set(edit, [.. pages.Where((_, index) => !chosen.Contains(index))]);
    });

    private static Task Move(Run run, Host host) => new Work(run, host).EditAsync("Move pages", Rights.Arrange, (_, edit, pages) =>
    {
        var chosen = Places.Pages(run, pages.Count, needed: true).Distinct().ToList();
        string to = run.Value("--to") ?? throw new Mistake("Where to? Add --to and a page, such as --to 1.");
        var rest = pages.Where((_, index) => !chosen.Contains(index)).ToList();
        int place = to.Equals("last", StringComparison.OrdinalIgnoreCase) ? rest.Count
            : int.TryParse(to, NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page >= 1 && page <= pages.Count ? Math.Min(page - 1, rest.Count)
            : throw new Mistake($"--to needs a number from 1 to {pages.Count}, or last, not \"{to}\".");
        rest.InsertRange(place, chosen.Select(index => pages[index]));
        Pages.Set(edit, rest);
    });

    private static Task Duplicate(Run run, Host host) => new Work(run, host).EditAsync("Duplicate", Rights.Arrange, (_, edit, pages) =>
    {
        var chosen = Places.Pages(run, pages.Count, needed: true);
        var all = pages.ToList();
        all.InsertRange(chosen.Max() + 1, chosen.Select(page => Pages.Duplicate(edit, pages[page])).ToList());
        Pages.Set(edit, all);
    });

    private static Task Turn(Run run, Host host) => new Work(run, host).EditAsync("Turn", Rights.Arrange, (_, edit, pages) =>
    {
        foreach (int page in Places.Pages(run, pages.Count).Distinct())
            Pages.Rotate(edit, pages[page], run.Value("--to") switch { "left" => -90, "around" => 180, _ => 90 });
    });

    private static Task Add(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption(), file = run.Words[0];
        using var document = work.Open(file);
        work.Ask(file, document, Rights.Arrange, onlyNotes: false);
        using var sources = Sources.Open(work, host.Files(run, 1));
        int place = run.Number("--after", 0, document.View.PageCount) ?? document.View.PageCount;
        var pages = document.PageList;
        document.Change("Add pages", edit =>
        {
            var all = pages.ToList();
            all.InsertRange(place, sources.AddTo(edit));
            Pages.Set(edit, all);
        });
        work.Save(document, work.Target(output, file, many: false));
        if (sources.HasLocked && document.Lock is null)
            run.Note("The password of the added file does not come along.");
        return Task.CompletedTask;
    }

    private static Task Blank(Run run, Host host) => new Work(run, host).EditAsync("Blank page", Rights.Arrange, (document, edit, pages) =>
    {
        int place = run.Number("--after", 0, pages.Count) ?? pages.Count;
        // As large as the page it comes after.
        var (width, height) = document.View.GetSize(Math.Max(0, place - 1));
        var all = pages.ToList();
        all.Insert(place, Pages.AddBlank(edit, width, height));
        Pages.Set(edit, all);
    });

    private static Task MakePictures(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption();
        double dpi = run.Number("--dpi", 36, 1200) ?? 150;
        // A name that ends with .jpg says it as well.
        bool jpeg = run.Value("--kind") is { } kind ? kind == "jpeg" : Path.GetExtension(output).ToLowerInvariant() is ".jpg" or ".jpeg";
        var files = host.Files(run);
        foreach (string file in files)
        {
            run.Stop.ThrowIfCancellationRequested();
            work.Try(file, () =>
            {
                using var document = work.Open(file);
                Work.Need(document, Rights.Copy);
                var view = document.View;
                var pages = Places.Pages(run, view.PageCount);
                string name = file == "-" ? "pipe" : Path.GetFileNameWithoutExtension(file), digits = new('0', view.PageCount.ToString(CultureInfo.InvariantCulture).Length);
                bool isOne = files.Count == 1 && (output == "-" || Path.GetExtension(output).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg");
                if (isOne && pages.Count > 1)
                    throw new Mistake($"{Work.Count(pages.Count, "page")} need a folder. Add -o and a folder, or choose one with --pages.");
                for (int i = 0; i < pages.Count; i++)
                {
                    run.Stop.ThrowIfCancellationRequested();
                    run.Progress(i, pages.Count, file);
                    byte[] data = PageAsPicture(view, pages[i], dpi, jpeg, run.Value("--area") is { } area ? Places.Area("--area", $"{pages[i] + 1}:{area}", view).Area : null);
                    work.Save(data, work.Target(output, file, many: !isOne, name: $"{name} {(pages[i] + 1).ToString(digits, CultureInfo.InvariantCulture)}{(jpeg ? ".jpg" : ".png")}"));
                }
            });
        }

        return Task.CompletedTask;
    }

    /// <summary>What the window saves as well.</summary>
    internal static byte[] PageAsPicture(PdfView view, int page, double dpi, bool jpeg, RectD? area = null)
    {
        var (width, height) = view.GetSize(page);
        // What no program could open any more.
        double scale = Math.Min(dpi / 72, Math.Sqrt(120e6 / Math.Max(1, width * height)));
        var picture = area is { } part ? view.DrawPart(page, part, scale) : view.DrawPage(page, scale);
        return jpeg ? Pictures.ToJpeg(picture) : Pictures.ToPng(picture);
    }
}

/// <summary>Which pages go into which file when one is split, and what the name of each ends with.</summary>
internal static class SplitParts
{
    private static string Digits(int count) => new('0', count.ToString(CultureInfo.InvariantCulture).Length);

    /// <summary>The chapters of the first level, one for each page they begin on.</summary>
    public static List<OutlineItem> ChaptersOf(PdfView view) => [.. view.GetOutline().Where(item => item.Page >= 0).DistinctBy(item => item.Page).OrderBy(item => item.Page)];

    public static List<(string Name, IReadOnlyList<int> Pages)> Every(int each, int count) => [.. Enumerable.Range(0, (count + each - 1) / each).Select(part =>
    {
        int first = part * each, last = Math.Min(count, first + each) - 1;
        return ((first + 1).ToString(Digits(count), CultureInfo.InvariantCulture) + (last > first ? "-" + (last + 1).ToString(Digits(count), CultureInfo.InvariantCulture) : ""), (IReadOnlyList<int>)[.. Enumerable.Range(first, last - first + 1)]);
    })];

    /// <returns>Null when what was typed makes no sense.</returns>
    public static List<(string Name, IReadOnlyList<int> Pages)>? Ranges(string ranges, int count)
    {
        var parts = new List<(string, IReadOnlyList<int>)>();
        foreach (string part in ranges.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (PageRanges.Read(part, count) is not { Count: > 0 } pages)
                return null;
            parts.Add((PageRanges.Write(pages), pages));
        }

        return parts.Count == 0 ? null : parts;
    }

    /// <returns>Null when there are none.</returns>
    public static List<(string Name, IReadOnlyList<int> Pages)>? Chapters(IReadOnlyList<OutlineItem> chapters, int count)
    {
        if (chapters.Count == 0)
            return null;
        string digits = Digits(count);
        var starts = chapters.Select(chapter => chapter.Page).ToList();
        var all = new List<(string, IReadOnlyList<int>)>();
        if (starts[0] > 0)
            all.Add((0.ToString(digits, CultureInfo.InvariantCulture), [.. Enumerable.Range(0, starts[0])]));
        for (int i = 0; i < starts.Count; i++)
        {
            int end = i + 1 < starts.Count ? starts[i + 1] : count;
            all.Add(((i + 1).ToString(digits, CultureInfo.InvariantCulture) + " " + SafeName(chapters[i].Title), [.. Enumerable.Range(starts[i], end - starts[i])]));
        }

        return all;
    }

    public static string SafeName(string title)
    {
        // What no system lets into a file name, whichever this one is: files travel.
        var kept = string.Concat(title.Select(letter => letter < ' ' || "<>:\"/\\|?*".Contains(letter) ? ' ' : letter)).Trim(' ', '.');
        return kept.Length > 60 ? kept[..60].TrimEnd(' ', '.') : kept;
    }
}
