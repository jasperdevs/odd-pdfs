using System.IO;
using System.Windows.Controls;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Services;

namespace OddPdfs.UI;

/// <summary>Finds what changed from one file to another.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The other files that are open, and one that is not.</summary>
    private MenuItem CompareMenu(FileView view)
    {
        var others = All.SelectMany(window => window.Views).Where(other => other != view && !other.IsBusy).ToList();
        if (others.Count == 0)
            return FileView.Entry("Compare with another file...", () => _ = CompareAsync(view));
        var entries = others.Take(12).Select(other => (MenuItem?)NamedLike(other.File.Title, () => _ = CompareAsync(view, other))).ToList();
        return Submenu("Compare with", [.. entries, null, FileView.Entry("Another file...", () => _ = CompareAsync(view))]);
    }

    /// <param name="with">Null asks for a file.</param>
    public async Task CompareAsync(FileView view, FileView? with = null)
    {
        view.Reader.EndTyping();
        if (!view.File.May(Rights.Copy) || with is not null && !with.File.May(Rights.Copy))
            return;
        PdfDocument? opened = null;
        try
        {
            string name;
            PdfDocument other;
            if (with is not null)
            {
                with.Reader.EndTyping();
                with.File.StraightenView();
                (name, other) = (with.File.Title, with.File.Document);
            }
            else
            {
                if (FilePicking.Open(this, "Compare with", many: false, pictures: false).FirstOrDefault() is not { } path || (opened = await ReadAsync(path)) is not { } read)
                    return;
                (name, other) = (Path.GetFileName(path), read);
                if (!read.Rights.HasFlag(Rights.Copy) && !PasswordDialog.Ask(this, Ui.T("Whoever made this file does not allow that. With the password for changing it you can."), read.Unlock))
                    return;
            }

            view.File.StraightenView();
            // The dates are only a guess, because a copy gets a new one.
            bool isOlder = Changed(view.File.Document) < Changed(other);
            string[] names = isOlder ? [name, view.File.Title] : [view.File.Title, name];
            int answer = Question.Ask(this, "Which one is the older file?", T("The changes are shown from the older one to the newer one.") + (Changed(view.File.Document) == Changed(other) ? "" : " " + Ui.T("{0} was changed first.", names[1])), "Cancel", names[0], names[1]);
            if (answer == 0)
                return;
            bool thisIsOld = (answer == 2) == isOlder;
            var (before, after) = thisIsOld ? (view.File.Document, other) : (other, view.File.Document);
            var (beforeName, afterName) = thisIsOld ? (view.File.Title, name) : (name, view.File.Title);
            var texts = new CompareTexts
            {
                Old = T("Old"), New = T("New"), Page = T("{0}, page {1}"), NoPage = T("{0}: no such page"), TextGone = T("Gone: {0}"), TextNew = T("New: {0}"), TextBefore = T("Before: {0}"), TextAfter = T("Now: {0}"),
                Looks = T("This looks different."), PageGone = T("This page is gone."), PageNew = T("This page is new."), Count = count => Ui.Count(count, "1 change", "{0} changes"),
            };
            var result = await view.Busy(T("Comparing..."), (progress, stop) =>
            {
                var found = Compare.Find(before, after, progress, stop);
                return Tuple.Create(found.Differences.Count, found.Differences.Count == 0 ? null : Compare.Show(before, after, found, beforeName, afterName, onlyChanged: false, texts, null, stop));
            }, canStop: true);
            if (result is null)
                return;
            if (result.Item2 is not { } made)
            {
                Question.Tell(this, "There are no changes", T("The words and the pictures are the same in both files."));
                return;
            }

            var shown = Add(made, T("Changes") + ".pdf");
            shown.IsOnlyToLookAt = true;
            shown.Panel.Show(PanelPart.Notes);
            shown.Say(Ui.Count(result.Item1, "1 change. It is marked, and in the list at the side.", "{0} changes. They are marked, and in the list at the side."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException or InvalidOperationException or ArgumentException or AggregateException)
        {
            AppDiagnostics.LogError("compare", ex);
            Question.Tell(this, "That did not work", Ui.Explain(ex));
        }
        finally
        {
            opened?.Dispose();
        }

        static DateTime Changed(PdfDocument document) => document.IsUnsaved ? DateTime.MaxValue : document.Path is { } path ? File.GetLastWriteTimeUtc(path) : DateTime.MaxValue;
    }
}
