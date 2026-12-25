using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;

namespace OddPdfs;

/// <summary>What only the app has, for the commands. The dialogs of the window use the same classes behind it.</summary>
internal sealed class AppParts : IAppParts
{
    public static readonly AppParts Now = new();
    private Velopack.UpdateInfo? _update;

    public string NoLanguages => TextReading.Missing;
    public double LargestPicture => TextReading.LargestSide;
    public IReadOnlyList<(string Tag, string Name)> Languages() => TextReading.Languages();
    public Task<IReadOnlyList<(string Text, RectD Area)>> ReadTextAsync(PageImage picture, string language, CancellationToken stop) => TextReading.ReadAsync(picture, language, stop);
    public Signature? Type(string text, int style, string color) => SignatureDialog.Typed(text, Letters.Handwriting[style - 1].Family, color);

    public IReadOnlyList<string> Printers() => Printing.Printers();
    public void Print(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop) => Printing.Send(document, title, job, progress, stop);

    public bool CanUpdate => Updates.CanUpdate;

    public async Task<string?> FindUpdateAsync()
    {
        if (CanUpdate)
            return (_update = await Updates.FindAsync().ConfigureAwait(false))?.TargetFullRelease.Version.ToString();
        // A copy that can't update itself can still say so.
        string newest = await Updates.NewestAsync().ConfigureAwait(false);
        return Version.TryParse(newest, out var there) && there > Version.Parse(Updates.Version) ? newest : null;
    }

    public async Task UpdateAsync(Action<int> progress, CancellationToken stop)
    {
        await Updates.LoadAsync(_update!, progress, stop).ConfigureAwait(false);
        Updates.InstallAfterExit(_update!, opens: false);
    }
}
