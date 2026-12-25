using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>What a file says about itself.</summary>
/// <remarks>It stands in two places, in an old way and in a newer one, and programs differ in which one they read.</remarks>
public static class AboutFile
{
    /// <param name="values">Title, Author, Subject, and Keywords. What is not in it stays, and an empty one goes.</param>
    public static void Set(PdfFile.Edit edit, IReadOnlyDictionary<string, string> values)
    {
        if (edit.Trailer.Get("Info") is not PdfRef info || edit.Dict(info) is null)
            edit.Trailer["Info"] = info = edit.Add(new PdfDict());
        var dict = edit.ChangeDict(info);
        foreach (var (key, value) in values)
            if (value.Length > 0)
                dict[key] = PdfString.Text(value);
            else
                dict.Remove(key);
        if (edit.Get(edit.Catalog.Get("Metadata")) is not PdfStream stream)
            return;
        string text = Encoding.UTF8.GetString(edit.Unpack(stream)), before = text;
        foreach (var (key, value) in values)
        {
            string safe = SecurityElement.Escape(value).Replace("$", "$$", StringComparison.Ordinal);
            text = key switch
            {
                "Title" => Inner(text, "dc:title", safe),
                "Author" => Inner(text, "dc:creator", safe),
                "Subject" => Inner(text, "dc:description", safe),
                "Keywords" => Regex.Replace(Regex.Replace(text, @"(<pdf:Keywords>)[^<]*(</pdf:Keywords>)", "${1}" + safe + "${2}"), @"(pdf:Keywords="")[^""]*("")", "${1}" + safe + "${2}"),
                _ => text
            };
        }

        if (text != before)
            SetText(edit, stream, text);
    }

    /// <summary>Writes when it was changed last, if the file says that at all.</summary>
    internal static void Touch(PdfFile.Edit edit)
    {
        var now = DateTimeOffset.Now;
        if (edit.Trailer.Get("Info") is PdfRef info && edit.Dict(info) is not null)
            edit.ChangeDict(info)["ModDate"] = PdfString.Date(now);
        if (edit.Get(edit.Catalog.Get("Metadata")) is not PdfStream stream)
            return;
        string text = Encoding.UTF8.GetString(edit.Unpack(stream)), date = now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
        string done = Regex.Replace(Regex.Replace(text, @"(<xmp:ModifyDate>)[^<]*(</xmp:ModifyDate>)", "${1}" + date + "${2}"), @"(xmp:ModifyDate="")[^""]*("")", "${1}" + date + "${2}");
        if (done != text)
            SetText(edit, stream, done);
    }

    private static void SetText(PdfFile.Edit edit, PdfStream stream, string text)
    {
        var about = (PdfDict)PdfValues.Clone(stream.Dict)!;
        foreach (var packed in (string[])["Filter", "DecodeParms", "Length"])
            about.Remove(packed);
        // Not packed, so that programs that don't know PDF can read it too.
        edit.Catalog["Metadata"] = edit.Add(new PdfStream(about, Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>The first text in it becomes this one, and others, such as more authors, go.</summary>
    private static string Inner(string text, string tag, string value) =>
        Regex.Replace(text, $@"(<{tag}>\s*<rdf:(?:Alt|Seq|Bag)>\s*<rdf:li[^>]*?)(?:/>|>[^<]*</rdf:li>)(?:\s*<rdf:li[^>]*>[^<]*</rdf:li>)*", "${1}>" + value + "</rdf:li>");
}
