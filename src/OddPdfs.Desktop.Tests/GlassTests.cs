using System.Windows;
using System.Windows.Media;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.Toolkit;
using SkiaSharp;
using static OddPdfs.Desktop.Tests.AppThread;

namespace OddPdfs.Desktop.Tests;

/// <summary>On a Mac the side of the window is the glass of the system, and elsewhere nothing is.</summary>
public sealed class GlassTests
{
    private static List<GlassArea> GlassOf(Window window)
    {
        Settle();
        using var picture = new SKBitmap(10, 10);
        using var canvas = new SKCanvas(picture);
        return Glass.Collect(() => window.Surface!.Draw(canvas));
    }

    [Theory]
    [InlineData(true, GlassKind.Liquid)]
    [InlineData(true, GlassKind.Blurred)]
    [InlineData(false, GlassKind.None)]
    public void The_side_is_glass_and_the_pages_are_not(bool mac, GlassKind kind) => Run(() =>
    {
        UseLook(mac, dark: true, kind);
        var window = LookTests.OpenWindow(LookTests.Guide);
        var view = window.Current!;
        var side = GlassOf(window);
        double pages = view.Reader.TransformToAncestor(window.Surface!.Root).Transform(default).X;
        SettingsStore.Now.ShowsPanel = false;
        view.ShowPanel();
        var top = GlassOf(window);
        var settings = new SettingsWindow();
        settings.Show();
        var menu = GlassOf(settings);
        settings.Close();
        LookTests.CloseWithoutSaving(window);
        UseLook(mac: false, dark: false);

        if (!mac)
        {
            Assert.Empty(side.Concat(top).Concat(menu));
            return;
        }

        // From the top of the window to its bottom, and never below the pages.
        double room = kind == GlassKind.Liquid && !OperatingSystem.IsMacOSVersionAtLeast(27) ? 8 : 0;
        var beside = Assert.Single(side);
        Assert.Equal(GlassUse.Sidebar, beside.Use);
        Assert.Equal(room, beside.Bounds.Top, 1);
        Assert.Equal(780 - room, beside.Bounds.Bottom, 1);
        Assert.True(beside.Bounds.Right <= pages);
        // Without the panel, the tabs and the toolbar are on it.
        var above = Assert.Single(top);
        Assert.Equal(0, above.Bounds.Left, 1);
        Assert.Equal(1180, above.Bounds.Right, 1);
        Assert.True(above.Bounds.Height < 120);
        Assert.Equal(GlassUse.Sidebar, Assert.Single(menu).Use);
    });
}
