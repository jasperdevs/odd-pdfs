using System.Globalization;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

const string help = """
    oddpdfs: work with PDF files from the command line. The original is never changed, and nothing is overwritten.

      oddpdfs info FILE                          pages, size, rights, signatures, fields
      oddpdfs text FILE [--pages 1-3]            the text
      oddpdfs find FILE TEXT                     where a text is
      oddpdfs merge OUT FILE...                  PDFs and pictures, one after the other
      oddpdfs pages OUT FILE --pages 3,1,5-7     only these pages, in this order
      oddpdfs split FOLDER FILE [--every 1]      a file for every so many pages
      oddpdfs rotate OUT FILE DEGREES [--pages]  turned to the right
      oddpdfs smaller OUT FILE [light|medium|strong|lossless]
      oddpdfs black-out OUT FILE TEXT...         takes every place with this text out for good
      oddpdfs fill OUT FILE NAME=VALUE...        fills in a form
      oddpdfs flatten OUT FILE                   makes notes and form fields a part of the pages
      oddpdfs lock OUT FILE                      asks for the new password in ODDPDFS_NEW_PASSWORD
      oddpdfs unlock OUT FILE                    takes the password away
      oddpdfs pictures FOLDER FILE [--dpi 150] [--jpeg] [--pages]

    A locked file needs its password in ODDPDFS_PASSWORD.
    """;

Console.OutputEncoding = new System.Text.UTF8Encoding(false);
if (args.Length < 2)
{
    Console.WriteLine(help);
    return args.Length == 0 || args[0] is "help" or "--help" or "-h" ? 0 : 2;
}

var words = new List<string>();
var options = new Dictionary<string, string>();
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--jpeg")
        options["jpeg"] = "";
    else if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
        options[args[i][2..]] = args[++i];
    else
        words.Add(args[i]);
}

try
{
    switch (words[0])
    {
        case "info":
            {
                using var document = Open(words[1]);
                var (width, height) = document.View.GetSize(0);
                Console.WriteLine($"Pages: {document.View.PageCount}");
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"First page: {width:0.#} x {height:0.#} points"));
                Console.WriteLine($"Title: {document.View.GetAbout("Title")}");
                Console.WriteLine($"Password: {(document.View.IsLocked ? "yes" : "no")}");
                Console.WriteLine($"Rights: {document.Rights}");
                Console.WriteLine($"Signatures: {document.SignatureCount}");
                foreach (var field in document.GetFields())
                    Console.WriteLine($"Field: {field.Name} ({field.Kind}) = {field.Value}{(field.On.Length > 0 ? $" of {field.On}" : "")}");
                break;
            }
        case "text":
            {
                using var document = Open(words[1]);
                foreach (int page in Numbers(document))
                    Console.WriteLine(document.View.GetText(page).Text);
                break;
            }
        case "find":
            {
                using var document = Open(words[1]);
                for (int page = 0; page < document.View.PageCount; page++)
                {
                    var text = document.View.GetText(page);
                    foreach (var (start, length) in text.Find(words[2]))
                        foreach (var line in text.LinesOf(start, length))
                            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Page {page + 1}: {line.Left:0.#}, {line.Top:0.#} to {line.Right:0.#}, {line.Bottom:0.#}"));
                }

                break;
            }
        case "merge":
            {
                using var made = PdfDocument.Create((edit, pages) =>
                {
                    foreach (var path in words.Skip(2))
                    {
                        if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                        {
                            using var document = Open(path);
                            pages.AddRange(Pages.Import(edit, document.Copy(), Enumerable.Range(0, document.View.PageCount)));
                        }
                        else
                            pages.Add(Pictures.AddPage(edit, File.ReadAllBytes(path)) ?? throw new PdfFormatException($"{path} is neither a PDF nor a picture."));
                    }
                });
                made.Save(words[1]);
                break;
            }
        case "pages":
            {
                using var document = Open(words[2]);
                var list = document.PageList;
                var wanted = Numbers(document);
                document.Change("Pages", edit =>
                {
                    var taken = new HashSet<int>();
                    Pages.Set(edit, [.. wanted.Select(page => taken.Add(page) ? list[page] : Pages.Duplicate(edit, list[page]))]);
                });
                document.Save(words[1]);
                break;
            }
        case "split":
            {
                using var document = Open(words[2]);
                Directory.CreateDirectory(words[1]);
                int every = int.Parse(options.GetValueOrDefault("every", "1"), CultureInfo.InvariantCulture), count = document.View.PageCount;
                for (int first = 0; first < count; first += every)
                {
                    var list = document.PageList;
                    int from = first;
                    document.Change("Split", edit => Pages.Set(edit, [.. list.Skip(from).Take(every)]));
                    document.Save(Path.Combine(words[1], $"{Path.GetFileNameWithoutExtension(words[2])} {(first / every + 1).ToString(new string('0', (count / every).ToString(CultureInfo.InvariantCulture).Length), CultureInfo.InvariantCulture)}.pdf"));
                    document.Undo();
                }

                break;
            }
        case "rotate":
            Change("Rotate", (document, edit) =>
            {
                foreach (int page in Numbers(document))
                    Pages.Rotate(edit, document.PageList[page], int.Parse(words[3], CultureInfo.InvariantCulture));
            });
            break;
        case "smaller":
            Change("Smaller", (_, edit) => Smaller.Apply(edit, words.ElementAtOrDefault(3) switch
            {
                null or "medium" => SmallerOptions.Medium,
                "light" => SmallerOptions.Light,
                "strong" => SmallerOptions.Strong,
                "lossless" => SmallerOptions.Lossless,
                var other => throw new ArgumentException($"{other} is not one of light, medium, strong and lossless.")
            }));
            break;
        case "black-out":
            {
                using var document = Open(words[2]);
                var areas = new Dictionary<int, IReadOnlyList<RectD>>();
                for (int page = 0; page < document.View.PageCount; page++)
                {
                    var text = document.View.GetText(page);
                    var found = words.Skip(3).SelectMany(word => text.Find(word)).SelectMany(place => text.LinesOf(place.Start, place.Length)).ToList();
                    if (found.Count > 0)
                        areas[page] = found;
                }

                if (areas.Count == 0)
                    throw new PdfFormatException("This text is not in the file.");
                document.BlackOut("Black out", areas);
                document.Save(words[1]);
                Console.WriteLine($"Blacked out {areas.Values.Sum(list => list.Count)} places on {areas.Count} pages.");
                break;
            }
        case "fill":
            Change("Fill", (document, edit) =>
            {
                var fields = document.GetFields();
                foreach (var word in words.Skip(3))
                {
                    var parts = word.Split('=', 2);
                    var field = fields.FirstOrDefault(field => field.Name == parts[0]) ?? throw new ArgumentException($"There is no field {parts[0]}.");
                    Fields.Fill(edit, field, parts.ElementAtOrDefault(1) ?? "");
                }
            }, true);
            break;
        case "flatten":
            Change("Flatten", (document, edit) =>
            {
                foreach (var page in document.PageList)
                    Notes.Flatten(edit, page);
            });
            break;
        case "lock":
            {
                using var document = Open(words[2]);
                document.SetLock("Lock", new PasswordLock(Environment.GetEnvironmentVariable("ODDPDFS_NEW_PASSWORD") is { Length: > 0 } wanted ? wanted : throw new ArgumentException("The new password has to be in ODDPDFS_NEW_PASSWORD."), null));
                document.Save(words[1]);
                break;
            }
        case "unlock":
            {
                using var document = Open(words[2]);
                if (document.Rights != Rights.All)
                    throw new ArgumentException("This needs the password for changing the file.");
                document.SetLock("Unlock", null);
                document.Save(words[1]);
                break;
            }
        case "pictures":
            {
                using var document = Open(words[2]);
                Directory.CreateDirectory(words[1]);
                double dpi = double.Parse(options.GetValueOrDefault("dpi", "150"), CultureInfo.InvariantCulture);
                bool jpeg = options.ContainsKey("jpeg");
                foreach (int page in Numbers(document))
                {
                    var image = document.View.DrawPage(page, dpi / 72);
                    var path = Path.Combine(words[1], $"{Path.GetFileNameWithoutExtension(words[2])} {page + 1}.{(jpeg ? "jpg" : "png")}");
                    SafeFile.Write(path, output => output.Write(jpeg ? Pictures.ToJpeg(image) : Pictures.ToPng(image)), false);
                }

                break;
            }
        default:
            Console.WriteLine(help);
            return 2;
    }

    return 0;
}
catch (PasswordNeededException)
{
    Console.Error.WriteLine("The file has a password. Put it into ODDPDFS_PASSWORD.");
    return 3;
}
catch (Exception ex) when (ex is PdfFormatException or IOException or UnauthorizedAccessException or ArgumentException or FormatException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

PdfDocument Open(string path) => PdfDocument.Open(path, Environment.GetEnvironmentVariable("ODDPDFS_PASSWORD"));

void Change(string name, Action<PdfDocument, PdfFile.Edit> change, bool onlyNotes = false)
{
    using var document = Open(words[2]);
    document.Change(name, edit => change(document, edit), onlyNotes);
    document.Save(words[1]);
}

List<int> Numbers(PdfDocument document)
{
    int count = document.View.PageCount;
    return !options.TryGetValue("pages", out var wanted) ? [.. Enumerable.Range(0, count)] : PageRanges.Read(wanted, count) ?? throw new ArgumentException($"{wanted} does not name pages of this file, which has {count}.");
}
