using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>One of someone's signatures: lines they drew, letters, or the ink of a photo.</summary>
public sealed class Signature
{
    [JsonIgnore]
    public string File { get; set; } = "";

    /// <summary>In a space from 0,0 to 1,1.</summary>
    public double[][]? Strokes { get; set; }

    /// <summary>How thick the pen was, for a height of 1.</summary>
    public double Pen { get; set; }

    /// <summary>Letters as shapes, in a space of <see cref="Width"/> and <see cref="Height"/> that starts at the top.</summary>
    public string? Path { get; set; }

    /// <summary>A PNG that can be seen through where no ink is.</summary>
    public byte[]? Picture { get; set; }

    public double Width { get; set; } = 1;
    public double Height { get; set; } = 1;
    public string Color { get; set; } = "#1A1A1A";

    [JsonIgnore]
    public double Ratio => Height / Math.Max(1e-6, Width);

    public IReadOnlyList<IReadOnlyList<PointD>> Lines() => [.. (Strokes ?? []).Select(stroke => (IReadOnlyList<PointD>)[.. Enumerable.Range(0, stroke.Length / 2).Select(i => new PointD(stroke[2 * i], stroke[2 * i + 1]))])];
}

[JsonSerializable(typeof(Signature))]
internal sealed partial class SignatureJson : JsonSerializerContext;

/// <summary>The signatures that were kept. They are only on this computer, in the folder of the settings.</summary>
internal static class SignatureStore
{
    private const int Most = 12;

    public static IReadOnlyList<Signature> List()
    {
        var found = new List<Signature>();
        try
        {
            if (!Directory.Exists(AppStoragePaths.SignaturesDirectory))
                return found;
            foreach (string file in Directory.EnumerateFiles(AppStoragePaths.SignaturesDirectory, "*.json").Order(StringComparer.Ordinal).Take(Most))
            {
                try
                {
                    if (JsonSerializer.Deserialize(File.ReadAllBytes(file), SignatureJson.Default.Signature) is { } signature && (signature.Strokes ?? (object?)signature.Path ?? signature.Picture) is not null)
                    {
                        signature.File = file;
                        found.Add(signature);
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    AppDiagnostics.LogWarning("signatures.read", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.LogWarning("signatures.list", ex.GetType().Name);
        }

        return found;
    }

    public static void Add(Signature signature)
    {
        try
        {
            Directory.CreateDirectory(AppStoragePaths.SignaturesDirectory);
            signature.File = System.IO.Path.Combine(AppStoragePaths.SignaturesDirectory, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}.json");
            File.WriteAllBytes(signature.File, JsonSerializer.SerializeToUtf8Bytes(signature, SignatureJson.Default.Signature));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.LogWarning("signatures.add", ex.GetType().Name);
        }
    }

    public static void Remove(Signature signature)
    {
        try
        {
            File.Delete(signature.File);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            AppDiagnostics.LogWarning("signatures.remove", ex.GetType().Name);
        }
    }
}
