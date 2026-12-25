using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBlock = System.Windows.Controls.TextBlock;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>A line under the toolbar with what the tool in use can do. Without a tool it is not there.</summary>
internal sealed class ToolOptions : Border
{
    private static readonly string[] MarkColors = ["#FFD84D", "#A6E36B", "#7FD3FF", "#FF9EC4", "#FFB26B"];
    private static readonly string[] PenColors = ["#1A1A1A", "#C8202F", "#0B57D0", "#137A3F", "#E4570F", "#7B2FBE"];

    private readonly FileView _view;

    public ToolOptions(FileView view)
    {
        _view = view;
        Padding = new Thickness(12, 4, 12, 6);
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        Visibility = Visibility.Collapsed;
        view.File.MarksChanged += () => { if (view.Reader.Tool == Tool.BlackOut) Show(Tool.BlackOut); };
    }

    private static string T(string text) => Ui.T(text);

    public void Show(Tool tool)
    {
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var now = SettingsStore.Now;
        switch (tool)
        {
            case Tool.Highlight or Tool.Underline or Tool.StrikeOut:
                row.Children.Add(Switch(Icons.Highlight, "Highlight", Tool.Highlight, tool));
                row.Children.Add(Switch(Icons.Underline, "Underline", Tool.Underline, tool));
                row.Children.Add(Switch(Icons.Strike, "Strike out", Tool.StrikeOut, tool));
                row.Children.Add(Space());
                if (tool == Tool.Highlight)
                    AddColors(row, MarkColors, now.MarkColor, color => now.MarkColor = color);
                else
                    AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                break;
            case Tool.Pen:
                AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                row.Children.Add(Space());
                AddWidths(row);
                break;
            case Tool.Rectangle or Tool.Oval or Tool.Line or Tool.Arrow:
                row.Children.Add(Switch(Icons.Rectangle, "Rectangle", Tool.Rectangle, tool));
                row.Children.Add(Switch(Icons.Oval, "Oval", Tool.Oval, tool));
                row.Children.Add(Switch(Icons.Line, "Line", Tool.Line, tool));
                row.Children.Add(Switch(Icons.Arrow, "Arrow", Tool.Arrow, tool));
                row.Children.Add(Space());
                AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                row.Children.Add(Space());
                AddWidths(row);
                break;
            case Tool.Text:
                AddColors(row, PenColors, now.TextColor, color => now.TextColor = color);
                row.Children.Add(Space());
                AddSizes(row);
                row.Children.Add(Hint("Click where the text should go."));
                break;
            case Tool.Note:
                AddColors(row, MarkColors, now.MarkColor, color => now.MarkColor = color);
                row.Children.Add(Hint("Click where the note belongs."));
                break;
            case Tool.Place:
                row.Children.Add(Hint("Click where it should go. Escape lets go of it."));
                break;
            case Tool.BlackOut:
                AddBlackOut(row);
                break;
            default:
                Visibility = Visibility.Collapsed;
                Child = null;
                return;
        }

        Child = row;
        Visibility = Visibility.Visible;
    }

    private static FrameworkElement Space() => new Border { Width = 16 };

    private static TextBlock Hint(string text)
    {
        var hint = Ui.Text(T(text), quiet: true);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(12, 0, 0, 0);
        return hint;
    }

    private ToolButton Switch(string icon, string name, Tool which, Tool now) =>
        new(icon, name, clicked: () => _view.Reader.Tool = which) { IsOn = which == now, Margin = new Thickness(0, 0, 4, 0) };

    private void AddColors(WrapPanel row, string[] colors, string chosen, Action<string> choose)
    {
        string[] names = colors == MarkColors ? ["Yellow", "Green", "Blue", "Pink", "Orange"] : ["Black", "Red", "Blue", "Green", "Orange", "Purple"];
        for (int i = 0; i < colors.Length; i++)
        {
            string color = colors[i];
            var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Theme.Brush(Ui.ToColor(color)), BorderThickness = new Thickness(1), BorderBrush = Theme.Brush(Color.FromArgb(60, 128, 128, 128)) };
            row.Children.Add(new Swatch(dot, T(names[i]), color.Equals(chosen, StringComparison.OrdinalIgnoreCase), () =>
            {
                choose(color);
                SettingsStore.Save();
                Show(_view.Reader.Tool);
            }));
        }
    }

    private void AddWidths(WrapPanel row)
    {
        foreach (var (width, name) in ((double, string)[])[(1, "Thin"), (2, "Medium"), (4, "Thick"), (8, "Very thick")])
        {
            var line = new Border { Width = 18, Height = Math.Max(1.5, width), CornerRadius = new CornerRadius(width / 2) };
            line.SetResourceReference(BackgroundProperty, "TextFillColorPrimaryBrush");
            row.Children.Add(new Swatch(line, T(name), Math.Abs(SettingsStore.Now.PenWidth - width) < 0.01, () =>
            {
                SettingsStore.Now.PenWidth = width;
                SettingsStore.Save();
                Show(_view.Reader.Tool);
            }));
        }
    }

    private static void AddSizes(WrapPanel row)
    {
        double[] sizes = [8, 9, 10, 11, 12, 14, 16, 18, 24, 32, 48];
        var box = new ComboBox { Width = 84, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text };
        foreach (double size in sizes)
            box.Items.Add(size.ToString(System.Globalization.CultureInfo.CurrentCulture));
        box.SelectedIndex = Math.Max(0, Array.FindIndex(sizes, size => size >= SettingsStore.Now.TextSize));
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0)
                return;
            SettingsStore.Now.TextSize = sizes[box.SelectedIndex];
            SettingsStore.Save();
        };
        AutomationProperties.SetName(box, T("Text size"));
        row.Children.Add(box);
    }

    private void AddBlackOut(WrapPanel row)
    {
        int count = _view.File.MarkCount;
        if (count == 0)
        {
            row.Children.Add(new IconView(Icons.BlackOut));
            row.Children.Add(Hint("Drag over what should go, or search for a word and mark all of them."));
            var find = new ToolButton(Icons.Search, "Search", "Ctrl+F", () => _view.ShowSearch(), showText: true) { Margin = new Thickness(12, 0, 0, 0) };
            row.Children.Add(find);
            return;
        }

        var apply = WindowParts.Answer(Ui.Count(count, "Black out 1 place", "Black out {0} places"), () => _ = _view.BlackOutAsync(), does: true);
        row.Children.Add(apply);
        row.Children.Add(new ToolButton(null, "Remove all marks", clicked: _view.File.ClearMarks) { Margin = new Thickness(8, 0, 0, 0) });
        row.Children.Add(Hint("Click a mark to take it away again."));
    }

    /// <summary>A color or a thickness to choose.</summary>
    private sealed class Swatch : ToolButton
    {
        public Swatch(FrameworkElement shown, string name, bool isChosen, Action clicked) : base(shown, name, clicked)
        {
            Width = Height = Sizes.ControlHeight;
            shown.HorizontalAlignment = HorizontalAlignment.Center;
            shown.VerticalAlignment = VerticalAlignment.Center;
            ToolTip = name;
            BorderThickness = new Thickness(2);
            if (isChosen)
                SetResourceReference(BorderBrushProperty, "AccentFillColorDefaultBrush");
            else
                BorderBrush = Brushes.Transparent;
            AutomationProperties.SetHelpText(this, isChosen ? T("On") : "");
        }
    }
}
