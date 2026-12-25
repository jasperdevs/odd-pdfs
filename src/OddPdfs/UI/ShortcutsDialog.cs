using System.Windows;
using System.Windows.Controls;
using OddSnap.Helpers;
using OddSnap.UI;
using static OddPdfs.UI.Ui;

namespace OddPdfs.UI;

/// <summary>Everything that the keys can do, in one list.</summary>
internal sealed class ShortcutsDialog : Dialog
{
    /// <summary>On a Mac, F11 shows the desktop.</summary>
    internal static readonly string FullScreen = OperatingSystem.IsMacOS() ? "Ctrl+L" : "F11";
    private const string NextTabOnMac = "\u2303Tab";

    /// <summary>What is said about them, and the keys as they are on Windows. A Mac shows its own signs.</summary>
    internal static readonly (string Name, (string What, string[] Keys)[] Rows)[] All =
    [
        ("Files", [("Open", ["Ctrl+O"]), ("Save", ["Ctrl+S"]), ("Save as...", ["Ctrl+Shift+S"]), ("Print", ["Ctrl+P"]), ("About this file", ["Ctrl+D"]), ("Close", ["Ctrl+W"]), ("Open the last closed file again", ["Ctrl+Shift+T"]), ("Next tab", [OperatingSystem.IsMacOS() ? NextTabOnMac : "Ctrl+Tab"])]),
        ("Reading", [("Search", ["Ctrl+F"]), ("Next, Previous", ["F3", "Shift+F3"]), ("Go to a page", ["Ctrl+G"]), ("Back, forward, after a link", ["Alt+Left", "Alt+Right"]), ("Zoom in, zoom out", ["Ctrl++", "Ctrl+-"]), ("Whole page", ["Ctrl+0"]), ("Real size", ["Ctrl+1"]), ("Fit width", ["Ctrl+2"]), ("Full screen", [FullScreen]), ("Side panel", ["F4"]), ("Read aloud", ["Ctrl+Shift+Y"]), ("Turn the view right, left", ["Ctrl+Shift++", "Ctrl+Shift+-"])]),
        ("Changing", [("Undo", ["Ctrl+Z"]), ("Redo", ["Ctrl+Y"]), ("Change text", ["Ctrl+E"]), ("Replace", [OperatingSystem.IsMacOS() ? "Ctrl+Alt+F" : "Ctrl+H"]), ("Turn this page", ["Ctrl+R"]), ("Add a chapter", ["Ctrl+B"]), ("Copy", ["Ctrl+C"]), ("Select all", ["Ctrl+A"])]),
        ("Tools", [("Select", ["V"]), ("Move the pages with the mouse", ["H"]), ("Highlight", ["M"]), ("Underline", ["U"]), ("Strike out", ["S"]), ("Draw", ["D"]), ("Write text", ["T"]), ("Note", ["N"]), ("Rectangle", ["R"]), ("Arrow", ["A"]), ("Black out", ["B"])]),
        ("When pages are arranged", [("Copy pages", ["Ctrl+C"]), ("Paste pages", ["Ctrl+V"]), ("Move pages back, forward", ["Ctrl+Left", "Ctrl+Right"]), ("Delete pages", ["Delete"])]),
    ];

    private ShortcutsDialog(Window? owner) : base(owner, "Keyboard shortcuts", 760)
    {
        var columns = new Grid();
        for (int side = 0; side < 2; side++)
        {
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            var stack = new StackPanel { Margin = new Thickness(side * 20, 0, side == 0 ? 20 : 0, 0) };
            foreach (var (name, rows) in side == 0 ? new[] { All[0], All[2], All[4] } : [All[1], All[3]])
            {
                var head = Text(T(name), bold: true);
                head.Margin = new Thickness(0, stack.Children.Count == 0 ? 0 : 16, 0, 6);
                stack.Children.Add(head);
                foreach (var (what, keys) in rows)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                    var shown = Text(string.Join(", ", keys.Select(key => key == NextTabOnMac ? key : HotkeyFormatter.Shown(key).Replace("Left", "←", StringComparison.Ordinal).Replace("Right", "→", StringComparison.Ordinal))), quiet: true);
                    shown.TextWrapping = TextWrapping.NoWrap;
                    shown.Margin = new Thickness(12, 0, 0, 0);
                    row.Children.Add(shown.Docked(Dock.Right));
                    row.Children.Add(Text(T(what).TrimEnd('.')));
                    stack.Children.Add(row);
                }
            }

            columns.Children.Add(stack.At(column: side));
        }

        Body.Children.Add(columns);
        Build(null, WindowParts.Answer("Close", Close, cancels: true));
    }

    public static void Open(Window owner) => new ShortcutsDialog(owner).ShowDialog();
    internal static ShortcutsDialog ForTest() => new(null);
}
