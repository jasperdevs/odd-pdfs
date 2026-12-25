using System.Globalization;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>Commands that change what the pages are made of: their text, pictures, edges, chapters, links, and fields.</summary>
public static partial class PdfCommands
{
    private static readonly Option Area = new("--area AREA", "where, as PAGE:X,Y,WIDTH,HEIGHT, such as 1:20mm,30mm,50mm,8mm");

    private static Command[] Making(Host host) =>
    [
        new("change-text FILE...", "Changes the text of the pages, in the font it is written in.", InApp(host, "This writing", (run, _) => ChangeText(run, host), run => host.AskApp is not null || run.Value("--with") is { } text && !IsSimple(text)))
        {
            Options = [new("--find TEXT", "the text to change"), new("--with TEXT", "what to write instead"), new("--remove", "take the text away instead"), WholeWords, Exact, Work.Pages, .. Work.Makes],
            Examples = ["change-text letter.pdf --find 2025 --with 2026 -o letter-2026.pdf", "change-text *.pdf --find \"Old Street 5\" --with \"New Street 7\" -o moved/"],
            Also = ["replace"],
        },
        new("change-look FILE...", "Changes the color, the size, the font, or the place of text on the pages.", InApp(host, "This writing", (run, _) => ChangeLook(run, host), run => host.AskApp is not null || run.Has("--font") && run.Value("--find") is { } text && !IsSimple(text)))
        {
            Options = [new("--find TEXT", "the text to change"), new("--line", "the whole line it stands in, and not only these words"), new("--paragraph", "the whole paragraph, which is wrapped again when it has to be"), Color, new("--size POINTS", "how large the letters are, from 1 to 300"), Letters[0], Letters[1], new("--not-bold", "thin letters again"), new("--move X,Y", "how far its line goes right and down, such as 0,5mm or -20,0"), WholeWords, Exact, Work.Pages, .. Work.Makes],
            Examples = ["change-look letter.pdf --find \"Final notice\" --color red --bold -o letter-red.pdf", "change-look flyer.pdf --find \"Summer party\" --line --size 32 -o flyer-new.pdf", "change-look letter.pdf --find \"Dear neighbors\" --paragraph --move 0,10mm -o letter-new.pdf"],
        },
        new("page-pictures FILE...", "Lists the pictures that are a part of the pages.", run => ListPictures(run, host))
        {
            Options = [Work.Pages, .. Work.Reads],
            Examples = ["page-pictures report.pdf", "page-pictures report.pdf --pages 2 --json"],
        },
        new("save-pictures FILE...", "Saves the pictures that are on the pages.", run => SavePictures(run, host))
        {
            Options = [Work.Pages, .. Work.Makes],
            Examples = ["save-pictures report.pdf -o pictures", "save-pictures *.pdf --pages 1 -o covers"],
            Also = ["extract-pictures"],
        },
        new("change-picture FILE NUMBER", "Replaces, moves, or removes a picture that is a part of a page.", InApp(host, "This kind of picture", (run, _) => ChangePicture(run, host), run => run.Value("--with") is { } picture && NeedsSystem(picture)))
        {
            Options = [new("--with PICTURE", "another picture in its place"), At, Width, new("--remove", "take it off the page"), .. Work.MakesOne],
            Examples = ["change-picture report.pdf 2 --with logo.png -o report-new.pdf", "change-picture report.pdf 2 --at 20mm,20mm --width 40mm -o report-new.pdf", "change-picture report.pdf 2 --remove -o report-new.pdf"],
        },
        new("crop FILE...", "Hides the edges of pages. They stay in the file.", run => CropPages(run, host))
        {
            Options = [new("--area X,Y,WIDTH,HEIGHT", "what stays, such as 20mm,20mm,170mm,257mm"), new("--white", "cut off white edges"), new("--whole", "show whole pages again"), Work.Pages, .. Work.Makes],
            Examples = ["crop scan.pdf --white -o scan-cropped.pdf", "crop slides.pdf --area 10%,10%,80%,80% --pages 2- -o slides-cropped.pdf", "crop slides-cropped.pdf --whole -o slides.pdf"],
        },
        new("stamp FILE...", "Puts a word in a frame on a page, such as Paid.", InApp(host, "This writing", (run, _) => Stamp(run, host), run => !IsSimple(TextOf(run) + run.Value("--below"))))
        {
            Options = [new("--text TEXT", "the word, such as Paid"), new("--below TEXT", "a smaller line under it"), new("--date", "the date of today under it"), Work.Page, new("--at X,Y", "the middle of the stamp, from the top left: 72,100, 20mm,30mm, or 50%,90%"), Color, Author, .. Work.Makes],
            Examples = ["stamp invoice.pdf --text Paid --date --color green -o paid.pdf", "stamp *.pdf --text Draft --at 80%,8% -o drafts/"],
        },
        new("add-chapter FILE TITLE", "Adds a chapter that leads to a page.", run => AddChapter(run, host))
        {
            Options = [Work.Page, new("--in NUMBER", "a part of this chapter. oddpdfs contents lists the numbers"), .. Work.MakesOne],
            Examples = ["add-chapter book.pdf \"The end\" --page 40 -o book-new.pdf", "add-chapter book.pdf Notes --page 12 --in 2 -o book-new.pdf"],
        },
        new("find-chapters FILE...", "Makes a chapter of every heading that is found by its look.", run => new Work(run, host).ChangeAsync(Rights.Change, (file, document) => FindChapters(run, file, document)))
        {
            Options = Work.Makes,
            Examples = ["find-chapters thesis.pdf -o thesis-chapters.pdf", "find-chapters *.pdf -o chapters/"],
        },
        new("change-chapter FILE NUMBER", "Renames a chapter, moves it, or lets it lead to another page.", run => ChangeChapter(run, host))
        {
            Options = [new("--title TITLE", "its new name"), new("--page PAGE", "the page that it leads to, such as 3 or last"), new("--to up|down|in|out", "up or down in the list, into the one above, or out of the one it is in"), .. Work.MakesOne],
            Examples = ["change-chapter book.pdf 2.1 --title Water -o book-new.pdf", "change-chapter book.pdf 3 --to up -o book-new.pdf"],
        },
        new("delete-chapters FILE NUMBER...", "Deletes chapters from the list. The pages stay.", run => DeleteChapters(run, host))
        {
            Options = Work.MakesOne,
            Examples = ["delete-chapters book.pdf 2.1 4 -o book-new.pdf"],
        },
        new("add-link FILE", "Puts a link on a page.", run => AddLink(run, host))
        {
            Options = [Area, new("--address ADDRESS", "a web or email address"), new("--to PAGE", "a page of this file, such as 3 or last"), .. Work.MakesOne],
            Examples = ["add-link flyer.pdf --area 1:20mm,250mm,60mm,10mm --address example.com -o flyer-link.pdf", "add-link book.pdf --area 2:72,100,200,20 --to 5 -o book-link.pdf"],
        },
        new("delete-links FILE [NUMBER...]", "Removes links. What is written there stays.", run => DeleteLinks(run, host))
        {
            Options = [new("--all", "all of them"), .. Work.MakesOne],
            Examples = ["delete-links report.pdf 1 3 -o report-new.pdf", "delete-links report.pdf --all -o report-new.pdf"],
        },
        new("add-field FILE NAME", "Makes a field that can be filled in.", InApp(host, "This writing", (run, _) => AddField(run, host), run => run.Value("--choices") is { } choices && !IsSimple(choices)))
        {
            Options = [new("--kind text|long|checkbox|dropdown", "long has several lines. A text field if you don't say"), Area, new("--choices LIST", "what a dropdown offers, with commas between"), .. Work.MakesOne],
            Examples = ["add-field form.pdf Town --area 1:20mm,60mm,70mm,8mm -o form-new.pdf", "add-field form.pdf Size --kind dropdown --choices Small,Large --area 1:20mm,75mm,40mm,8mm -o form-new.pdf"],
        },
        new("change-field FILE NAME", "Renames a field, moves it, or changes what a dropdown offers.", InApp(host, "This writing", (run, _) => ChangeField(run, host), run => run.Value("--choices") is { } choices && !IsSimple(choices)))
        {
            Options = [new("--name NAME", "its new name"), Area, new("--choices LIST", "what a dropdown offers, with commas between"), .. Work.MakesOne],
            Examples = ["change-field form.pdf Town --name City -o form-new.pdf"],
        },
        new("delete-fields FILE NAME...", "Deletes fields of a form.", run => DeleteFields(run, host))
        {
            Options = Work.MakesOne,
            Examples = ["delete-fields form.pdf Town Size -o form-new.pdf"],
        },
        new("about FILE...", "Changes the title, the author, and what else a file says about itself.", run => ChangeAbout(run, host))
        {
            Options = [new("--title TEXT", "the title"), new("--author NAME", "who made it"), new("--subject TEXT", "what it is about"), new("--keywords TEXT", "words to find it with"), new("--remove title|author|subject|keywords...", "take this away"), .. Work.Makes],
            Examples = ["about report.pdf --title \"Report 2026\" --author \"Jane Doe\" -o report-new.pdf", "about *.pdf --remove author -o without-author/"],
        },
    ];

    private static int PageNumber(string option, string text, int count) => text.Equals("last", StringComparison.OrdinalIgnoreCase) ? count - 1
        : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page >= 1 && page <= count ? page - 1
        : throw new Mistake($"{option} needs a number from 1 to {count}, or last, not \"{text}\".");

    // Text

    private static Task ChangeText(Run run, Host host)
    {
        string find = run.Value("--find") is { Length: > 0 } typed ? typed : throw new Mistake("Which text? Add --find and what stands there."), with = run.Has("--remove") ? "" : run.Value("--with") ?? throw new Mistake("What instead? Add --with and the new text, or --remove.");
        return new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
        {
            var done = document.ReplaceText("Change text", find, with, Places.Pages(run, document.View.PageCount), run.Has(WholeWords), run.Has(Exact), ProgressOf(run, file), run.Stop);
            foreach (var why in done.Left.GroupBy(left => left.Problem))
                run.Note($"{file}, page {string.Join(", ", why.Select(left => left.Page + 1).Distinct().Order())}: {Explain(why.Key)}");
            if (done.TooLong.Count > 0)
                run.Note($"{file}, page {string.Join(", ", done.TooLong.Select(page => page + 1))}: The new text is longer than the room it has.");
            // Then nothing is written: a file that looks done and isn't would be worse.
            if (done.Count == 0)
                throw new IOException(done.Left.Count > 0 ? "None of these places can be changed, so nothing was changed." : "Nothing found, so nothing was changed.");
            run.Note($"{file}: {Work.Count(done.Count, "place")} changed.");
            return null;
        });
    }

    private static Task ChangeLook(Run run, Host host)
    {
        string find = run.Value("--find") is { Length: > 0 } typed ? typed : throw new Mistake("Which text? Add --find and what stands there.");
        if (run.Has("--bold") && run.Has("--not-bold"))
            throw new Mistake("Either --bold or --not-bold.");
        if (!run.Has("--color") && !run.Has("--size") && !run.Has("--font") && !run.Has("--bold") && !run.Has("--not-bold") && !run.Has("--move"))
            throw new Mistake("Change what? Add --color, --size, --font, --bold, --not-bold, or --move.");
        double? size = run.Number("--size", 1, 300);
        var kind = KindOf(run);
        bool isParagraph = run.Has("--paragraph"), isLine = isParagraph || run.Has("--line") || run.Has("--move");
        return new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
        {
            int count = 0;
            var left = new List<(int Page, TextProblem Problem)>();
            var tooLong = new SortedSet<int>();
            foreach (int page in Places.Pages(run, document.View.PageCount))
            {
                run.Stop.ThrowIfCancellationRequested();
                if (document.View.GetText(page).Find(find, run.Has(WholeWords), run.Has(Exact)).Count == 0)
                    continue;
                var move = run.Value("--move") is { } way ? Places.Point("--move", way, document.View.GetShape(page)) : default;
                var style = new TextStyle { Color = run.Has("--color") ? Colors.Of(run, "black") : null, Size = size, Kind = kind, IsBold = run.Has("--bold") ? true : run.Has("--not-bold") ? false : null, Right = move.X, Down = move.Y };
                var done = new List<TextLine>();
                // From the bottom to the top, because what is below may move down.
                foreach (var line in document.GetTextLines(page).OrderByDescending(line => line.Area.Top).ToList())
                {
                    var places = new PageText(line.Text, new RectD[line.Text.Length]).Find(find, run.Has(WholeWords), run.Has(Exact));
                    if (places.Count == 0 || isParagraph && done.Exists(other => other.Text == line.Text && other.Area == line.Area))
                        continue;
                    try
                    {
                        if (isParagraph)
                            done.AddRange(document.GetParagraph(page, line));
                        var now = line;
                        foreach (var (start, length) in isLine ? places.Take(1) : places)
                        {
                            var change = document.StyleText("Change text", page, now, style, isParagraph: isParagraph, range: isLine ? null : (start, length));
                            if (change.IsTooLong || change.IsCut)
                                tooLong.Add(page);
                            if (!isLine)
                                now = document.GetTextLines(page).Where(other => other.Text == line.Text).MinBy(other => Math.Abs(other.Area.Left - change.Area.Left) + Math.Abs(other.Area.Bottom - change.Area.Bottom)) ?? now;
                        }

                        count += isLine ? 1 : places.Count;
                    }
                    catch (TextProblemException ex)
                    {
                        left.Add((page, ex.Problem));
                    }
                }
            }

            foreach (var why in left.GroupBy(one => one.Problem))
                run.Note($"{file}, page {string.Join(", ", why.Select(one => one.Page + 1).Distinct().Order())}: {Explain(why.Key)}");
            if (tooLong.Count > 0)
                run.Note($"{file}, page {string.Join(", ", tooLong.Select(page => page + 1))}: The text runs into something else now, or over the edge.");
            if (count == 0)
                throw new IOException(left.Count > 0 ? "None of these places can be changed, so nothing was changed." : "Nothing found, so nothing was changed. A text has to stand in one line.");
            run.Note($"{file}: {Work.Count(count, "place")} changed.");
            return null;
        });
    }

    private static string Explain(TextProblem problem) => problem switch
    {
        TextProblem.Hidden => "The page is a picture, for example a scan. Its text can't be changed.",
        TextProblem.UnknownLetters => "The file does not say which letters these are, so the line stays as it is.",
        TextProblem.Script => "Lines in this script can't be changed yet.",
        TextProblem.Shared => "This text is on several pages at once, so it stays as it is.",
        TextProblem.Special => "This line is drawn in a special way, so it stays as it is.",
        TextProblem.NoRoom => "The page has no room for the longer text, so the line stays as it is.",
        TextProblem.OnTop => "This stands in a field or in text that was added. The commands fill and change-note change it.",
        TextProblem.Apart => "This place goes over two lines, so it stays as it is.",
        TextProblem.MissingLetter => "No font here has all letters of the new text.",
        _ => "Something else on the page would look different then, so the line stays as it is."
    };

    // Pictures of the pages

    private static List<(int Number, int Page, PagePicture Picture)> PicturesOf(PdfDocument document)
    {
        var found = new List<(int, int, PagePicture)>();
        var pages = document.PageList;
        for (int page = 0; page < pages.Count; page++)
            foreach (var picture in PagePictures.List(document.File, pages[page], document.View.GetShape(page)))
                found.Add((found.Count + 1, page, picture));
        return found;
    }

    private static Task ListPictures(Run run, Host host)
    {
        var work = new Work(run, host);
        work.Each(file =>
        {
            using var document = work.Open(file);
            var pages = Places.Pages(run, document.View.PageCount).ToHashSet();
            foreach (var (number, page, picture) in PicturesOf(document).Where(one => pages.Contains(one.Page)))
                run.Result(new PagePictureResult(Work.NameOf(file), number, page + 1, picture.Width, picture.Height, Rounded(picture.Area)), ResultJson.Default.PagePictureResult, one => $"{one.Number,3}  page {one.Page}  {one.Width} x {one.Height}");
        });
        return Task.CompletedTask;
    }

    /// <summary>Every picture on these pages, once, as it is in the file. What is only a few dots is a line or a corner.</summary>
    /// <param name="name">How the files begin.</param>
    /// <param name="known">Those that were saved already.</param>
    public static IEnumerable<(string Name, byte[] Data)> PicturesOn(PdfDocument document, IEnumerable<int> pages, string name, HashSet<object>? known = null)
    {
        const int least = 8;
        known ??= [];
        var list = document.PageList;
        string digits = new('0', list.Count.ToString(CultureInfo.InvariantCulture).Length);
        foreach (int page in pages)
        {
            var shape = document.View.GetShape(page);
            int number = 0;
            foreach (var picture in PagePictures.All(document.File, list[page], shape).Concat(Notes.List(document.File, list, page, shape).Select(note => PagePictures.Of(document.File, note)).OfType<PagePicture>()))
            {
                if (picture.Width < least || picture.Height < least || !known.Add(picture.Key))
                    continue;
                var (data, isPhoto) = PagePictures.Save(document.File, document.View, page, picture);
                yield return ($"{name} {(page + 1).ToString(digits, CultureInfo.InvariantCulture)}-{++number}{(isPhoto ? ".jpg" : ".png")}", data);
            }
        }
    }

    private static Task SavePictures(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption();
        work.Each(file =>
        {
            using var document = work.Open(file);
            Work.Need(document, Rights.Copy);
            int count = 0;
            foreach (var (name, data) in PicturesOn(document, Places.Pages(run, document.View.PageCount), file == "-" ? "pipe" : Path.GetFileNameWithoutExtension(file)))
            {
                run.Stop.ThrowIfCancellationRequested();
                work.Save(data, work.Target(output, file, many: true, name));
                count++;
            }

            if (count == 0)
                throw new IOException("There are no pictures on these pages.");
        });
        return Task.CompletedTask;
    }

    private static Task ChangePicture(Run run, Host host)
    {
        if (!run.Has("--with") && !run.Has("--at") && !run.Has("--width") && !run.Has("--remove"))
            throw new Mistake("Change what? Add --with, --at, --width, or --remove.");
        var work = new Work(run, host);
        return work.OneAsync(run.Words[0], "Picture", Rights.Change, (document, edit, pages) =>
        {
            var all = PicturesOf(document);
            if (!int.TryParse(run.Words[1], NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > all.Count)
                throw new Mistake($"There is no picture {run.Words[1]}. {Name} page-pictures lists them.");
            var (_, page, picture) = all[number - 1];
            var shape = document.View.GetShape(page);
            if (run.Has("--remove"))
            {
                PagePictures.TakeOut(edit, pages[page], shape, picture);
                return;
            }

            if (run.Value("--with") is { } with)
            {
                byte[] data = work.ReadAll(with);
                var read = Pictures.Read(data) ?? throw new IOException("This picture can't be used. Its kind is not known here.");
                int turn = Pictures.TurnOf(data);
                if (turn != 0)
                    data = Pictures.ToPng(Pictures.Turn(read, turn));
                PagePictures.Replace(edit, pages[page], shape, picture, Pictures.Add(edit, data)!.Value.Reference);
                if (!run.Has("--at") && !run.Has("--width"))
                    return;
                throw new Mistake("--with keeps the place. Move the picture with a second command.");
            }

            var area = picture.Area;
            var at = run.Value("--at") is { } place ? Places.Point("--at", place, shape) : new PointD(area.Left, area.Top);
            double width = run.Value("--width") is { } typed ? Places.Length("--width", typed, shape.Width) : area.Width;
            PagePictures.Place(edit, pages[page], shape, picture, new RectD(at.X, at.Y, at.X + width, at.Y + width * area.Height / area.Width));
        }, onlyNotes: false);
    }

    // The edges

    private static Task CropPages(Run run, Host host)
    {
        if ((run.Has("--area") ? 1 : 0) + (run.Has("--white") ? 1 : 0) + (run.Has("--whole") ? 1 : 0) != 1)
            throw new Mistake("Crop how? Add one of --area, --white, or --whole.");
        return new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
        {
            var view = document.View;
            var (wanted, pages) = (Places.Pages(run, view.PageCount).Distinct().ToList(), document.PageList);
            var areas = new Dictionary<int, RectD>();
            for (int i = 0; i < wanted.Count && !run.Has("--whole"); i++)
            {
                run.Stop.ThrowIfCancellationRequested();
                run.Progress(i, wanted.Count, file);
                // An empty page has no edges to cut off.
                if ((run.Value("--area") is { } typed ? Places.Area("--area", $"{wanted[i] + 1}:{typed}", view).Area : Crop.Find(view, wanted[i])) is { } area)
                    areas[wanted[i]] = area;
            }

            var shapes = areas.Keys.ToDictionary(page => page, view.GetShape);
            document.Change("Crop", edit =>
            {
                foreach (var (page, area) in areas)
                    Crop.Set(edit, pages[page], shapes[page], area);
                if (run.Has("--whole"))
                    foreach (int page in wanted.Where(page => Crop.IsSet(edit.File, pages[page])))
                        Crop.Clear(edit, pages[page]);
            });
            return null;
        });
    }

    private static Task StraightenScans(Run run, Host host) => new Work(run, host).ChangeAsync(Rights.Change, (file, document) =>
    {
        var view = document.View;
        var (wanted, pages, found) = (Places.Pages(run, view.PageCount).Distinct().ToList(), document.PageList, new List<(int Page, double Tilt)>());
        for (int i = 0; i < wanted.Count; i++)
        {
            run.Stop.ThrowIfCancellationRequested();
            run.Progress(i, wanted.Count, file);
            if (Scans.TiltOf(view, wanted[i]) is { } tilt)
                found.Add((wanted[i], tilt));
        }

        var shapes = found.ToDictionary(one => one.Page, one => view.GetShape(one.Page));
        document.Change("Straighten scans", edit =>
        {
            foreach (var (page, tilt) in found)
                Scans.Straighten(edit, pages[page], shapes[page], tilt);
        });
        run.Note(found.Count == 0 ? $"{file} has no scanned page that lies crooked." : $"{Work.Count(found.Count, "page")} of {file} {(found.Count == 1 ? "was" : "were")} straightened.");
        return null;
    });

    private static Task Stamp(Run run, Host host)
    {
        var work = new Work(run, host);
        string text = TextOf(run).ReplaceLineEndings(" ").Trim(), date = run.Has("--date") ? DateTime.Now.ToString("d", CultureInfo.CurrentCulture) : "";
        if (text.Length == 0)
            throw new Mistake("--text needs a word, such as Paid.");
        string below = string.Join(", ", new[] { run.Value("--below")?.Trim() ?? "", date }.Where(part => part.Length > 0));
        var ink = Colors.Of(run, "red");
        return work.EditAsync("Stamp", Rights.Annotate, (document, edit, pages) =>
        {
            var (page, shape) = PageOf(run, document);
            var (width, height) = Notes.StampSize(text, below, 26);
            var middle = run.Value("--at") is { } at ? Places.Point("--at", at, shape) : new PointD(shape.Width - width / 2 - 36, height / 2 + 36);
            Notes.StampWords(edit, pages[page], shape, middle, text, below, ink, author: AuthorOf(run, work));
        }, onlyNotes: true);
    }

    // Chapters

    /// <summary>"2.1" is the first one in the second one.</summary>
    private static int[] ChapterNumber(PdfDocument document, string text)
    {
        var items = document.View.GetOutline();
        var path = new List<int>();
        foreach (string part in text.Split('.'))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int number) || number < 1 || number > items.Count)
                throw new Mistake($"There is no chapter {text}. {Name} contents lists them with their numbers.");
            path.Add(number - 1);
            items = items[number - 1].Children;
        }

        return [.. path];
    }

    private static string TitleOf(string typed) => typed.ReplaceLineEndings(" ").Trim() is { Length: > 0 } title ? title : throw new Mistake("A chapter needs a name.");

    private static Task AddChapter(Run run, Host host) => new Work(run, host).OneAsync(run.Words[0], "Add a chapter", Rights.Change, (document, edit, pages) =>
    {
        var (page, shape) = PageOf(run, document);
        string title = TitleOf(run.Words[1]);
        if (run.Value("--in") is { } into)
            Chapters.Add(edit, title, pages[page], shape, 0, ChapterNumber(document, into), isInside: true);
        else
            Chapters.AddInOrder(edit, document.View.GetOutline(), title, pages[page], page, shape, 0);
    }, onlyNotes: false);

    private static IReadOnlyList<int>? FindChapters(Run run, string file, PdfDocument document)
    {
        if (document.View.GetOutline().Count > 0)
            throw new IOException($"This file has chapters already. {Name} contents lists them, and delete-chapters removes them.");
        var found = Headings.Find(document.View, ProgressOf(run, file), run.Stop);
        if (found.Count == 0)
            throw new IOException("No headings were found.");
        document.Change("Find chapters", edit => Chapters.AddAll(edit, found, document.PageList, document.View.GetShape));
        return null;
    }

    private static Task ChangeChapter(Run run, Host host)
    {
        if (!run.Has("--title") && !run.Has("--page") && !run.Has("--to"))
            throw new Mistake("Change what? Add --title, --page, or --to.");
        return new Work(run, host).OneAsync(run.Words[0], "Change chapter", Rights.Change, (document, edit, pages) =>
        {
            var path = ChapterNumber(document, run.Words[1]);
            if (run.Value("--title") is { } title)
                Chapters.Rename(edit, path, TitleOf(title));
            if (run.Has("--page"))
            {
                var (page, shape) = PageOf(run, document);
                Chapters.Aim(edit, path, pages[page], shape, 0);
            }

            if (run.Value("--to") is { } to && Chapters.Move(edit, path, to switch { "up" => ChapterMove.Up, "down" => ChapterMove.Down, "in" => ChapterMove.In, _ => ChapterMove.Out }) is null)
                throw new IOException($"Chapter {run.Words[1]} can't go there.");
        }, onlyNotes: false);
    }

    private static Task DeleteChapters(Run run, Host host) => new Work(run, host).OneAsync(run.Words[0], "Delete chapter", Rights.Change, (document, edit, _) =>
    {
        // From the end, so that the numbers of the others stay right.
        var gone = run.Words.Skip(1).Select(number => ChapterNumber(document, number)).DistinctBy(path => string.Join('.', path)).ToList();
        foreach (var path in gone.Where(path => !gone.Any(other => other.Length < path.Length && path.AsSpan().StartsWith(other))).OrderByDescending(path => path, Comparer<int[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b))))
            Chapters.Delete(edit, path);
    }, onlyNotes: false);

    // Links

    private static Task AddLink(Run run, Host host)
    {
        if (run.Has("--address") == run.Has("--to"))
            throw new Mistake("Where does it lead? Add --address or --to.");
        string where = run.Value("--area") ?? throw new Mistake("Where on the page? Add --area, such as 1:20mm,30mm,50mm,8mm.");
        return new Work(run, host).OneAsync(run.Words[0], "Link", Rights.Change, (document, edit, pages) =>
        {
            var view = document.View;
            var (page, area) = Places.Area("--area", where, view);
            if (run.Value("--address") is { } typed)
                OddPdfs.Engine.Editing.Links.Add(edit, pages[page], view.GetShape(page), area, OddPdfs.Engine.Editing.Links.Address(typed) ?? throw new Mistake($"\"{typed}\" is no web or email address."));
            else
            {
                int target = PageNumber("--to", run.Value("--to")!, view.PageCount);
                OddPdfs.Engine.Editing.Links.Add(edit, pages[page], view.GetShape(page), area, pages[target], view.GetShape(target));
            }
        }, onlyNotes: false);
    }

    private static List<(int Number, int Page, PageLink Link)> LinksOf(PdfDocument document)
    {
        var found = new List<(int, int, PageLink)>();
        for (int page = 0; page < document.View.PageCount; page++)
            foreach (var link in document.View.GetLinks(page))
                found.Add((found.Count + 1, page, link));
        return found;
    }

    private static Task DeleteLinks(Run run, Host host)
    {
        if (run.Words.Count == 1 && !run.Has("--all"))
            throw new Mistake($"Which links? Add their numbers, or --all. {Name} links lists them.");
        return new Work(run, host).OneAsync(run.Words[0], "Remove link", Rights.Change, (document, edit, pages) =>
        {
            var all = LinksOf(document);
            var gone = run.Has("--all") ? all : [.. run.Words.Skip(1).Distinct().Select(typed => int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= all.Count ? all[number - 1] : throw new Mistake($"There is no link {typed}. {Name} links lists them."))];
            foreach (var (number, page, link) in gone)
                if (!OddPdfs.Engine.Editing.Links.Remove(edit, pages[page], document.View.GetShape(page), link.Area))
                    run.Note($"Link {number} is an address in the text. It works as a link because of how it is written.");
        }, onlyNotes: false);
    }

    // Fields of forms

    private static List<string>? ChoicesOf(Run run) => run.Value("--choices")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();

    private static Task AddField(Run run, Host host)
    {
        string where = run.Value("--area") ?? throw new Mistake("Where on the page? Add --area, such as 1:20mm,60mm,70mm,8mm."), kind = run.Value("--kind") ?? "text";
        var choices = ChoicesOf(run);
        if (kind == "dropdown" != choices is { Count: > 0 })
            throw new Mistake(kind == "dropdown" ? "What does it offer? Add --choices, such as --choices Small,Large." : "Only --kind dropdown has --choices.");
        return new Work(run, host).OneAsync(run.Words[0], "Form field", Rights.Change, (document, edit, pages) =>
        {
            var (page, area) = Places.Area("--area", where, document.View);
            var (_, name) = Fields.Create(edit, pages[page], document.View.GetShape(page), kind switch { "checkbox" => FieldKind.CheckBox, "dropdown" => FieldKind.Combo, _ => FieldKind.Text }, area, run.Words[1], kind == "long", choices);
            if (name != run.Words[1])
                run.Note($"The field is called \"{name}\".");
        }, onlyNotes: false);
    }

    private static List<FieldPlace> FieldsCalled(PdfDocument document, string name) => document.GetFields().Where(field => field.Name == name).ToList() is { Count: > 0 } found ? found
        : throw new Mistake($"There is no field \"{name}\". {Name} fields lists the names.");

    private static Task ChangeField(Run run, Host host)
    {
        if (!run.Has("--name") && !run.Has("--area") && !run.Has("--choices"))
            throw new Mistake("Change what? Add --name, --area, or --choices.");
        return new Work(run, host).OneAsync(run.Words[0], "Form field", Rights.Change, (document, edit, _) =>
        {
            var places = FieldsCalled(document, run.Words[1]);
            var field = places[0];
            var choices = ChoicesOf(run);
            if (choices is not null && (field.Kind is not (FieldKind.Combo or FieldKind.List) || choices.Count == 0))
                throw new Mistake("--choices needs a dropdown, and at least one choice.");
            if (run.Value("--area") is { } where)
            {
                var (page, area) = Places.Area("--area", where, document.View);
                if (places.Count > 1 || page != field.Page)
                    throw new Mistake("A field moves only on its own page, and only when it is in one place.");
                Fields.Place(edit, field, document.View.GetShape(page), area);
            }

            if (run.Has("--name") || choices is not null)
                Fields.Describe(edit, field, run.Value("--name") ?? field.Name, choices);
        }, onlyNotes: false);
    }

    private static Task DeleteFields(Run run, Host host) => new Work(run, host).OneAsync(run.Words[0], "Delete field", Rights.Change, (document, edit, pages) =>
    {
        foreach (var field in run.Words.Skip(1).Distinct().SelectMany(name => FieldsCalled(document, name)))
            Fields.Delete(edit, pages[field.Page], field);
    }, onlyNotes: false);

    // About the file

    private static Task ChangeAbout(Run run, Host host)
    {
        var values = new[] { "Title", "Author", "Subject", "Keywords" }.Where(tag => run.Has("--" + tag.ToLowerInvariant())).ToDictionary(tag => tag, tag => run.Value("--" + tag.ToLowerInvariant())!.Trim());
        foreach (string tag in run.Values("--remove"))
            values[char.ToUpperInvariant(tag[0]) + tag[1..]] = "";
        if (values.Count == 0)
            throw new Mistake($"Change what? Add --title, --author, --subject, --keywords, or --remove. {Name} info shows them.");
        return new Work(run, host).EditAsync("About this file", Rights.Change, (_, edit, _) => AboutFile.Set(edit, values));
    }
}
