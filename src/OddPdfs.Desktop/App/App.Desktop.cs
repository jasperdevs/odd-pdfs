using System.Windows;
using OddSnap.Toolkit;

namespace OddSnap;

public partial class App
{
    /// <summary>The resources of the app take some of theirs from the look of the system, so that comes first.</summary>
    static partial void PrepareSystem()
    {
        // On a new account the folder for settings may not be there yet, and then .NET gives no path for it at all.
        Directory.CreateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify));
        try
        {
            Desktop.Current = Platform.Systems.Open();
        }
        catch (InvalidOperationException ex)
        {
            // Without a screen there is only the terminal to say it in.
            Console.Error.WriteLine(ex.Message);
            Environment.Exit(1);
        }

        Theme.OnSystemThemeChanged();
        ApplyFluentControlTheme();
    }

    /// <summary>A Mac does not start a program again for a file, it tells the one that runs.</summary>
    static partial void WatchSystem(Action<string[]> opened)
    {
        if (Avalonia.Application.Current?.TryGetFeature(typeof(Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime)) is not Avalonia.Controls.ApplicationLifetimes.IActivatableLifetime lifetime)
            return;
        lifetime.Activated += (_, e) =>
        {
            if (e is Avalonia.Controls.ApplicationLifetimes.FileActivatedEventArgs files)
                opened([.. files.Files.Select(file => file.Path is { IsFile: true } path ? path.LocalPath : "").Where(path => path.Length > 0)]);
        };
    }

    /// <summary>The controls look like those of the system, in its light or dark mode and its accent.</summary>
    internal static void ApplyFluentControlTheme()
    {
        SystemLook.Apply(Theme.IsDark, Theme.AccentFill);
        if (Current is null)
            return;
        Current.Resources[Look.OutlineKey] = Look.Outline;
        Theme.ApplyTo(Current.Resources);
    }
}
