using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>Commands for the app itself, and for printing.</summary>
public static partial class PdfCommands
{
    /// <summary>These printers write a file, and Windows would open a window to ask for its name.</summary>
    private static bool WritesFile(string printer) => printer.Contains("Print to PDF", StringComparison.OrdinalIgnoreCase) || printer.Contains("XPS Document Writer", StringComparison.OrdinalIgnoreCase);

    private static Command[] AppCommands(Host host) =>
    [
        new("print FILE...", "Prints files.", InApp(host, "Printing", (run, parts) => Print(run, host, parts)))
        {
            Options = [new("--printer NAME", "which printer. The usual one if you don't say"), Work.Pages, new("--copies NUMBER", "how many, from 1 to 999"), new("--sides one|both|short", "one side, both sides, or both sides turned at the short edge"),
                new("--size real|paper", "always the real size, or as large as the paper"),
                new("-o, --output PATH", "the file, for a printer that writes one"), Passwords.Option, Option.FilesFrom, Option.Yes, Option.DryRun, Option.Json, Option.Quiet],
            Examples = ["print report.pdf", "print *.pdf --printer Office --sides both", "print report.pdf --pages 1-3 --copies 2"],
        },
        new("printers", "Lists the printers.", InApp(host, "Printing", (run, parts) =>
        {
            var printers = parts.Printers();
            for (int i = 0; i < printers.Count; i++)
                run.Result(new PrinterResult(printers[i], i == 0), ResultJson.Default.PrinterResult, printer => printer.Name);
            if (printers.Count == 0)
                run.Fail("printers", "No printer was found. Add one in the settings of your system.");
            return Task.CompletedTask;
        }))
        {
            Options = [Option.Json, Option.Quiet],
            Examples = ["printers", "printers --json"],
        },
        new("open [FILE...]", "Opens files in the window.", run =>
        {
            if (host.OpenWindow is not { } open)
                throw new NeedsApp("The window");
            var files = new List<string>();
            foreach (string file in run.Words.Count > 0 ? host.Files(run) : [])
            {
                if (File.Exists(file))
                    files.Add(Path.GetFullPath(file));
                else
                    run.Fail(file, "There is no such file.");
            }

            if (files.Count > 0 || run.Words.Count == 0)
                open(files);
            return Task.CompletedTask;
        })
        {
            Examples = ["open report.pdf", "open"],
        },
        new("recent", "Lists the files that were open lately.", run => Recent(run, host))
        {
            Options = [new("--remove FILE...", "take this one off the list"), new("--clear", "forget all of them"), Option.Yes, Option.Json, Option.Quiet],
            Examples = ["recent", "recent --remove report.pdf", "recent --clear --yes"],
        },
        new("settings [NAME] [VALUE]", "Shows the settings, or changes one.", run => ChangeSettings(run, host))
        {
            Options = [new("--reset", "all of them as on the first day"), Option.Yes, Option.Json, Option.Quiet],
            Examples = ["settings", "settings dark-pages with-app", "settings name \"Jane Doe\"", "settings --json", "settings --reset --yes"],
        },
        new("update", "Looks for a newer version and puts it in place.", InApp(host, "Updating", (run, parts) => Update(run, host, parts)))
        {
            Options = [new("--check", "only say whether there is one"), Option.Yes, Option.Json, Option.Quiet],
            Examples = ["update --check", "update"],
        },
    ];

    private static Task Print(Run run, Host host, IAppParts parts)
    {
        var work = new Work(run, host);
        string? printer = run.Value("--printer"), output = run.Value("--output");
        var printers = parts.Printers();
        if (printers.Count == 0)
            throw new IOException("No printer was found. Add one in the settings of your system.");
        if (printer is not null)
            printer = printers.FirstOrDefault(name => name.Equals(printer, StringComparison.OrdinalIgnoreCase)) ?? throw new Mistake($"There is no printer \"{printer}\". {Name} printers lists them.");
        bool makesFile = WritesFile(printer ?? printers[0]);
        var files = host.Files(run);
        if (makesFile && output is null)
            throw new Mistake($"{printer ?? printers[0]} writes a file. Add -o and a name, or choose another one with --printer.");
        if (!makesFile && output is not null)
            throw new Mistake("This printer uses paper, so -o makes no sense.");
        if (makesFile && files.Count > 1)
            throw new Mistake("This printer writes one file. Print one after the other.");
        int copies = run.Number("--copies", 1, 999) ?? 1;
        foreach (string file in files)
        {
            run.Stop.ThrowIfCancellationRequested();
            work.Try(file, () =>
            {
                using var document = work.Open(file);
                Work.Need(document, Rights.Print);
                var pages = Places.Pages(run, document.View.PageCount);
                bool isReal = !run.Has(Option.DryRun);
                if (isReal)
                {
                    string? to = output is null ? null : Path.GetFullPath(output);
                    if (to is not null && File.Exists(to))
                        run.Confirm($"Replace {to}?");
                    parts.Print(document, file == "-" ? "pipe" : Path.GetFileName(file), new PrintJob(printer, copies, pages, run.Value("--sides"), to, run.Value("--size")), ProgressOf(run, file), run.Stop);
                }

                run.Result(new PrintedResult(Work.NameOf(file), printer ?? printers[0], pages.Count, copies, isReal), ResultJson.Default.PrintedResult,
                    job => $"{(job.Sent ? "Sent" : "Would send")} {file} to {job.Printer}: {Work.Count(job.Pages, "page")}" + (job.Copies > 1 ? $", {job.Copies} copies" : "") + ".");
            });
        }

        return Task.CompletedTask;
    }

    private static Task Recent(Run run, Host host)
    {
        if (run.Has("--clear") || run.Has("--remove"))
        {
            if (host.IsWindowOpen())
                throw new IOException("OddPDFs is open and keeps this list. Close it first, or change the list there.");
            var settings = SettingsFile.Load(host.SettingsPath);
            if (run.Has("--clear"))
            {
                run.Confirm("Forget all files on this list? The files themselves stay.");
                settings.Recent.Clear();
            }

            foreach (string file in run.Values("--remove"))
                if (settings.Recent.RemoveAll(one => Path.GetFileName(one.Path) == file || one.Path.Equals(Path.GetFullPath(file), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)) == 0)
                    run.Fail(file, "This is not on the list.");
            SettingsFile.Save(host.SettingsPath, settings);
            return Task.CompletedTask;
        }

        foreach (var one in SettingsFile.Load(host.SettingsPath).Recent)
            run.Result(new RecentResult(one.Path, new DateTimeOffset(one.Opened), one.Page + 1), ResultJson.Default.RecentResult, recent => recent.File);
        return Task.CompletedTask;
    }

    private static Task ChangeSettings(Run run, Host host)
    {
        var settings = SettingsFile.Load(host.SettingsPath);
        // Until somebody decides this, it depends on the copy. That stays so: only a decision is written down.
        string ValueOf(SettingName setting) => setting.Name == SettingNames.InTerminal && settings.UseInTerminal is null ? host.IsInTerminal() ? "on" : "off" : setting.Get(settings);
        SettingResult About(SettingName setting) => new(setting.Name, ValueOf(setting), setting.Title, setting.Choices);
        if (run.Has("--reset"))
        {
            if (run.Words.Count > 0)
                throw new Mistake("--reset is for all settings, so it takes no name.");
            run.Confirm("Reset all settings? Your files stay as they are.");
            SettingNames.Reset(settings);
            // An open window has them in its hands.
            if (SettingNames.ToReset.Count(each => host.TellWindow([RunningWindow.Setting, each.Name, each.Get(settings)])) == 0)
                SettingsFile.Save(host.SettingsPath, settings);
        }

        if (run.Words.Count == 0)
        {
            foreach (var each in SettingNames.All)
                run.Result(About(each), ResultJson.Default.SettingResult, one => $"{one.Name,-18}{one.Value,-12}{one.About}" + (one.Choices is { } list ? $" ({string.Join(", ", list)})" : ""));
            return Task.CompletedTask;
        }

        var setting = SettingNames.Find(run.Words[0]) ?? throw new Mistake($"There is no setting \"{run.Words[0]}\". {Name} settings lists them.");
        if (run.Words.Count > 1)
        {
            string value = run.Words[1];
            if (!SettingNames.Set(settings, setting, value))
                throw new Mistake(setting.Choices is { } choices ? $"{setting.Name} can be {string.Join(", ", choices.SkipLast(1))} or {choices[^1]}, not \"{value}\"." : $"{setting.Name} can't be \"{value}\".");
            if (setting.Name == SettingNames.InTerminal)
            {
                if (host.UseInTerminal is not { } use)
                    throw new IOException("This copy of OddPDFs can't do that, because it was not installed and is no portable copy either.");
                if (use(settings.UseInTerminal == true) is { } hint)
                    run.Note(hint);
            }

            // A window that is open has the settings in its hands, and would write its own over these.
            if (!host.TellWindow([RunningWindow.Setting, setting.Name, setting.Get(settings)]))
                SettingsFile.Save(host.SettingsPath, settings);
        }

        run.Result(About(setting), ResultJson.Default.SettingResult, one => one.Value);
        return Task.CompletedTask;
    }

    private static async Task Update(Run run, Host host, IAppParts parts)
    {
        bool only = run.Has("--check");
        if (!parts.CanUpdate && !only)
            throw new IOException("This copy can't update itself. Get the newest version from https://jasperdevs.github.io/odd-pdfs/downloads/");
        string? newer;
        try
        {
            newer = await parts.FindUpdateAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException("The newest version can't be looked up. Check your internet connection and try again.", ex);
        }

        run.Result(new UpdateResult(Version, newer, parts.CanUpdate), ResultJson.Default.UpdateResult, about => about.Newer is null ? $"You have the newest version, {about.Version}." : $"Version {about.Newer} is here. You have {about.Version}.");
        if (only || newer is null)
            return;
        // It would be closed in the middle of something.
        if (host.IsWindowOpen())
            throw new IOException("OddPDFs is open. Close it first, or update in its Settings.");
        run.Confirm($"Update to {newer}?");
        await parts.UpdateAsync(percent => run.Progress(percent, 100, $"Loading {newer}"), run.Stop).ConfigureAwait(false);
        run.Note($"Version {newer} is put in place now.");
    }
}
