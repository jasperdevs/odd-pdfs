using System.Runtime.InteropServices.WindowsRuntime;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace OddPdfs.Services;

/// <summary>Reads text in pictures with what Windows has for that.</summary>
internal static class TextReading
{
    public const string Missing = "Windows has no language for reading text yet. Add one in Settings, Time and language, Language and region.";
    public static double LargestSide => Math.Min(8000, OcrEngine.MaxImageDimension);

    public static IReadOnlyList<(string Tag, string Name)> Languages() => [.. OcrEngine.AvailableRecognizerLanguages.Select(language => (language.LanguageTag, language.DisplayName))];

    /// <returns>The words with their places in the pixels of the picture.</returns>
    public static async Task<IReadOnlyList<(string Text, RectD Area)>> ReadAsync(PageImage picture, string tag, CancellationToken stop)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language(tag)) ?? throw new InvalidOperationException("This language is not there any more.");
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(picture.Pixels.AsBuffer(), BitmapPixelFormat.Bgra8, picture.Width, picture.Height, BitmapAlphaMode.Ignore);
        var result = await engine.RecognizeAsync(bitmap).AsTask(stop).ConfigureAwait(false);
        return [.. result.Lines.SelectMany(line => line.Words).Select(word => (word.Text, new RectD(word.BoundingRect.X, word.BoundingRect.Y, word.BoundingRect.X + word.BoundingRect.Width, word.BoundingRect.Y + word.BoundingRect.Height)))];
    }
}
