using System.Text.Json.Serialization;

namespace OddPdfs.Commands;

// What --json writes. These names are promised to scripts: new ones may come, and none is ever renamed.

/// <summary>A file that was made. With --dry-run it is only what would be made.</summary>
/// <param name="StillReadableOn">After a black-out: pages where the same can still be read.</param>
public sealed record MadeFile(string? File, int? Pages, long? Bytes, bool Written, long? BytesBefore = null, IReadOnlyList<int>? StillReadableOn = null);
public sealed record FileInfoResult(string? File, long Bytes, int Pages, string? Paper, double Width, double Height, string? Title, string? Author, string? Subject, string? MadeWith, DateTimeOffset? Created, DateTimeOffset? Changed, bool HasPassword, IReadOnlyList<string> NotAllowed, int Signatures, int Fields, int Notes, IReadOnlyList<int> ScannedPages);
public sealed record PageTextResult(string? File, int Page, string Text);
public sealed record AreaResult(double Left, double Top, double Width, double Height);
public sealed record FoundResult(string? File, int Page, string Text, string Line, IReadOnlyList<AreaResult> Areas);
public sealed record ChapterResult(string? File, int Level, string Title, int? Page, string? Address, string Number);
public sealed record LinkResult(string? File, int Page, int? ToPage, string? Address, AreaResult Area, int Number);
public sealed record NoteResult(string? File, int Number, int Page, string Kind, string Text, string Author, string Color, DateTimeOffset? Changed, AreaResult Area);
public sealed record PagePictureResult(string? File, int Number, int Page, int Width, int Height, AreaResult Area);
public sealed record FieldResult(string? File, string Name, string Kind, string Value, IReadOnlyList<string>? Choices, int Page, bool ReadOnly, AreaResult Area);
public sealed record SettingResult(string Name, string Value, string About, IReadOnlyList<string>? Choices);
public sealed record RecentResult(string File, DateTimeOffset Opened, int Page);
public sealed record SignatureResult(int Number, string Kind, string Color);
public sealed record LanguageResult(string Language, string Name);
public sealed record PrinterResult(string Name, bool Usual);
public sealed record PrintedResult(string? File, string? Printer, int Pages, int Copies, bool Sent);
public sealed record UpdateResult(string Version, string? Newer, bool CanUpdate);
public sealed record PlaceResult(int Page, IReadOnlyList<AreaResult> Areas);

/// <summary>One change between two files. Its kind is gone, new, changed, looks, page gone, or page new.</summary>
public sealed record ChangeResult(string Kind, string Before, string After, IReadOnlyList<PlaceResult> OldPlaces, IReadOnlyList<PlaceResult> NewPlaces);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(MadeFile))]
[JsonSerializable(typeof(FileInfoResult))]
[JsonSerializable(typeof(PageTextResult))]
[JsonSerializable(typeof(FoundResult))]
[JsonSerializable(typeof(ChapterResult))]
[JsonSerializable(typeof(LinkResult))]
[JsonSerializable(typeof(NoteResult))]
[JsonSerializable(typeof(FieldResult))]
[JsonSerializable(typeof(PagePictureResult))]
[JsonSerializable(typeof(SettingResult))]
[JsonSerializable(typeof(RecentResult))]
[JsonSerializable(typeof(SignatureResult))]
[JsonSerializable(typeof(LanguageResult))]
[JsonSerializable(typeof(PrinterResult))]
[JsonSerializable(typeof(PrintedResult))]
[JsonSerializable(typeof(UpdateResult))]
[JsonSerializable(typeof(ChangeResult))]
internal sealed partial class ResultJson : JsonSerializerContext;
