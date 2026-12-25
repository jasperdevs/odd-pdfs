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
using CheckBox = System.Windows.Controls.CheckBox;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using FlowDirection = System.Windows.FlowDirection;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using MenuItem = System.Windows.Controls.MenuItem;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using TextBox = Wpf.Ui.Controls.TextBox;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Puts signatures and other pictures on a page.</summary>
internal static class Signing
{
    private const double UsualWidth = 150;

    public static void ShowMenu(FileView view, UIElement from)
    {
        var kept = SignatureStore.List();
        if (kept.Count == 0)
        {
            Make(view);
            return;
        }

        var menu = new ContextMenu { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        for (int i = 0; i < kept.Count; i++)
        {
            var signature = kept[i];
            var picture = new SignatureView { Signature = signature, Width = 168, Height = 52, Margin = new Thickness(0, 4, 0, 4) };
            var item = new MenuItem { Header = picture };
            AutomationProperties.SetName(item, Ui.T("Signature {0}", i + 1));
            item.Click += (_, _) => Place(view, signature);
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(FileView.Entry("New signature...", () => Make(view)));
        var remove = new MenuItem { Header = Ui.T("Remove") };
        for (int i = 0; i < kept.Count; i++)
        {
            var signature = kept[i];
            var item = new MenuItem { Header = new SignatureView { Signature = signature, Width = 120, Height = 36 } };
            AutomationProperties.SetName(item, Ui.T("Signature {0}", i + 1));
            item.Click += (_, _) => SignatureStore.Remove(signature);
            remove.Items.Add(item);
        }

        menu.Items.Add(remove);
        LocalizationService.ApplyTo(menu);
        menu.IsOpen = true;
    }

    public static void Make(FileView view)
    {
        if (SignatureDialog.Ask(view.File.Window) is { } signature)
            Place(view, signature);
    }

    public static void Place(FileView view, Signature signature)
    {
        if (!view.File.May(Rights.Annotate))
            return;
        if (view.IsOrganizing)
            view.Organize(false);
        double width = signature.Ratio > 0.8 ? UsualWidth * 0.8 / signature.Ratio : UsualWidth;
        view.Reader.Take(new Placeable("Signature", signature.Ratio, width, (drawing, area) => SignatureView.Draw(drawing, signature, area), (edit, page, shape, area) => Put(edit, page, shape, area, signature)));
    }

    internal static PdfRef Put(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area, Signature signature)
    {
        string name = Ui.T("Signature");
        if (signature.Strokes is not null)
            return Notes.StampDrawing(edit, page, shape, area, signature.Lines(), Ui.ToInk(signature.Color), signature.Pen, name, SettingsStore.Now.Author);
        if (signature.Path is { } path)
            return Notes.StampPath(edit, page, shape, area, Letters.ToPdf(path, signature.Height), signature.Width, signature.Height, Ui.ToInk(signature.Color), name, SettingsStore.Now.Author);
        var picture = Pictures.Add(edit, signature.Picture!) ?? throw new PdfFormatException("The picture can't be read.");
        return Notes.Stamp(edit, page, shape, area, picture.Reference, name, SettingsStore.Now.Author);
    }

    /// <summary>Any picture, which stays as it is.</summary>
    public static void AddPicture(FileView view)
    {
        if (!view.File.May(Rights.Annotate) || FilePicking.Open(view.File.Window, "Add a picture", many: false, documents: false).FirstOrDefault() is not { } path)
            return;
        try
        {
            byte[] data = System.IO.File.ReadAllBytes(path);
            if (Pictures.Read(data) is not { } read)
            {
                Question.Tell(view.File.Window, "This picture can't be used", Ui.T("Its kind is not known here."));
                return;
            }

            // A camera notes how it was held. The picture itself lies on its side then.
            int turn = Pictures.TurnOf(data);
            if (turn != 0)
                data = Pictures.ToPng(read = Pictures.Turn(read, turn));
            var image = Bitmap(read);
            double ratio = (double)read.Height / read.Width;
            view.Reader.Take(new Placeable("Picture", ratio, ratio > 1 ? 200 / ratio : 200, (drawing, area) => drawing.DrawImage(image, area), (edit, page, shape, area) =>
                Notes.Stamp(edit, page, shape, area, Pictures.Add(edit, data)!.Value.Reference, Ui.T("Picture"), SettingsStore.Now.Author)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Question.Tell(view.File.Window, "This picture can't be used", Ui.Explain(ex));
        }
    }

    public static BitmapSource Bitmap(Pictures.Raw picture)
    {
        var pixels = new byte[picture.Rgba.Length];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int strength = picture.Rgba[i + 3];
            pixels[i] = (byte)(picture.Rgba[i + 2] * strength / 255);
            pixels[i + 1] = (byte)(picture.Rgba[i + 1] * strength / 255);
            pixels[i + 2] = (byte)(picture.Rgba[i] * strength / 255);
            pixels[i + 3] = (byte)strength;
        }

        var image = BitmapSource.Create(picture.Width, picture.Height, 96, 96, PixelFormats.Pbgra32, null, pixels, picture.Width * 4);
        image.Freeze();
        return image;
    }
}

/// <summary>Shows a signature as it will be on the page.</summary>
internal sealed class SignatureView : FrameworkElement
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Signature, BitmapSource> Images = [];
    private Signature? _signature;

    public Signature? Signature
    {
        get => _signature;
        set
        {
            _signature = value;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        // On paper, also in a dark menu: most are in black ink.
        drawing.DrawRoundedRectangle(Brushes.White, null, new Rect(RenderSize), 4, 4);
        if (_signature is null)
            return;
        double width = RenderSize.Width - 16, height = RenderSize.Height - 12, scale = Math.Min(width, height / _signature.Ratio);
        var area = new Rect((RenderSize.Width - scale) / 2, (RenderSize.Height - scale * _signature.Ratio) / 2, scale, scale * _signature.Ratio);
        Draw(drawing, _signature, area);
    }

    public static void Draw(DrawingContext drawing, Signature signature, Rect area)
    {
        var ink = Theme.Brush(Ui.ToColor(signature.Color));
        if (signature.Strokes is not null)
        {
            var pen = new Pen(ink, Math.Max(0.5, signature.Pen * area.Height)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            foreach (var line in signature.Lines())
                Reader.DrawLine(drawing, pen, [.. line.Select(point => new Point(area.X + point.X * area.Width, area.Y + point.Y * area.Height))]);
        }
        else if (signature.Path is { } path)
        {
            drawing.PushTransform(new MatrixTransform(new Matrix(area.Width / signature.Width, 0, 0, area.Height / signature.Height, area.X, area.Y)));
            drawing.DrawGeometry(ink, null, IconView.Outline("F1 " + path));
            drawing.Pop();
        }
        else if (signature.Picture is { } picture)
        {
            var image = Images.GetValue(signature, _ => Signing.Bitmap(Pictures.Read(picture) ?? new Pictures.Raw(1, 1, new byte[4])));
            drawing.DrawImage(image, area);
        }
    }
}

/// <summary>Makes a signature: drawn with the mouse, a pen, or a finger, typed, or from a photo.</summary>
internal sealed class SignatureDialog : Dialog
{
    private static readonly string[] Inks = ["#1A1A1A", "#1F3FA8"];

    private readonly ToolButton _draw, _type, _photo;
    private readonly DrawPad _pad = new();
    private readonly SignatureView _view = new() { Height = 168 };
    private readonly TextBox _name;
    private readonly StackPanel _typing, _choosing;
    private readonly CheckBox _keep;
    private readonly Wpf.Ui.Controls.Button _use;
    private readonly List<ToolButton> _fonts = [];
    private readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
    private string _ink = Inks[0];
    private int _font;
    private Pictures.Raw? _ofPhoto;
    private Signature? _made;
    private int _way;

    private SignatureDialog(Window? owner) : base(owner, "New signature", 520)
    {
        _draw = new ToolButton(Icons.Pen, "Draw", null, () => Choose(0), showText: true) { Margin = new Thickness(0, 0, 4, 0) };
        _type = new ToolButton(Icons.Text, "Type", null, () => Choose(1), showText: true) { Margin = new Thickness(0, 0, 4, 0) };
        _photo = new ToolButton(Icons.Picture, "Photo", null, () => Choose(2), showText: true);
        Body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12), Children = { _draw, _type, _photo } });
        _pad.Changed += Update;
        Body.Children.Add(_pad);
        Body.Children.Add(_view);

        _name = Entry(SettingsStore.Now.Author, "Your name");
        _name.Named(T("Your name"));
        _name.TextChanged += (_, _) => Update();
        var fonts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        for (int i = 0; i < Letters.Handwriting.Length; i++)
        {
            int number = i;
            var font = new ToolButton(null, Ui.T("Style {0}", i + 1), clicked: () => { _font = number; Update(); }) { Margin = new Thickness(0, 0, 4, 0) };
            _fonts.Add(font);
            fonts.Children.Add(font);
        }

        _typing = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { _name, fonts } };
        Body.Children.Add(_typing);
        var choose = WindowParts.Answer("Choose a photo", ChoosePhoto);
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        var hint = Ui.Text(T("Sign on white paper with a dark pen and take a photo of it. The paper is taken away."), Sizes.SmallText, quiet: true);
        hint.Margin = new Thickness(0, 8, 0, 0);
        _choosing = new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { choose, hint } };
        Body.Children.Add(_choosing);
        Body.Children.Add(_inks);
        _keep = Check("Keep it on this computer for the next time");
        _keep.IsChecked = true;
        Body.Children.Add(_keep);
        _use = WindowParts.Answer("Use it", Use, does: true);
        _use.IsDefault = true;
        var clear = new ToolButton(Icons.Eraser, "Start over", null, _pad.Clear, showText: true);
        _pad.Changed += () => clear.IsEnabled = _pad.HasInk;
        clear.IsEnabled = false;
        Build(clear, WindowParts.Answer("Cancel", Close, cancels: true), _use);
        _clear = clear;
        Choose(0);
    }

    private readonly ToolButton? _clear;

    private void Choose(int way)
    {
        _way = way;
        (_draw.IsOn, _type.IsOn, _photo.IsOn) = (way == 0, way == 1, way == 2);
        static Visibility If(bool shows) => shows ? Visibility.Visible : Visibility.Collapsed;
        _pad.Visibility = If(way == 0);
        _view.Visibility = If(way != 0);
        _typing.Visibility = If(way == 1);
        _choosing.Visibility = If(way == 2);
        _inks.Visibility = If(way != 2);
        if (_clear is not null)
            _clear.Visibility = If(way == 0);
        Say("");
        Update();
        if (way == 1 && IsLoaded)
            _name.Focus();
    }

    private void Update()
    {
        _inks.Children.Clear();
        string[] names = ["Black ink", "Blue ink"];
        for (int i = 0; i < Inks.Length; i++)
        {
            string ink = Inks[i];
            _inks.Children.Add(new Swatch(ink, T(names[i]), ink == _ink, () => { _ink = ink; Update(); }));
        }

        for (int i = 0; i < _fonts.Count; i++)
            _fonts[i].IsOn = i == _font;
        _pad.Ink = _ink;
        _made = _way switch { 0 => _pad.Make(_ink), 1 => Typed(_name.Text.Trim(), Letters.Handwriting[_font].Family, _ink), _ => FromPhoto(_ofPhoto) };
        _view.Signature = _made;
        _use.IsEnabled = _made is not null;
    }

    internal static Signature? Typed(string text, string font, string ink)
    {
        if (text.Length == 0)
            return null;
        string path = Letters.OutlineOf(text, font, 100);
        if (path.Length == 0)
            return null;
        var around = IconView.Outline("F1 " + path).Bounds;
        if (around.IsEmpty || around.Width <= 0 || around.Height <= 0)
            return null;
        // Moved so that it begins at the top left of its own space.
        return new Signature { Path = Letters.Move(path, -around.X, -around.Y), Width = around.Width, Height = around.Height, Color = ink };
    }

    private static Signature? FromPhoto(Pictures.Raw? photo) => photo is null ? null : new Signature { Picture = Pictures.ToPng(photo), Width = photo.Width, Height = photo.Height };

    private void ChoosePhoto()
    {
        if (FilePicking.Open(this, "Choose a photo", many: false, documents: false).FirstOrDefault() is { } path)
            TakePhoto(path);
    }

    internal void TakePhoto(string path)
    {
        try
        {
            byte[] data = File.ReadAllBytes(path);
            _ofPhoto = Pictures.Read(data) is { } read ? SignaturePhoto.Clean(Pictures.Shrink(Pictures.Turn(read, Pictures.TurnOf(data)), 1600)) : null;
            Say(_ofPhoto is null ? T("No signature was found in this picture.") : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            Say(Ui.Explain(ex));
        }

        Update();
    }

    private void Use()
    {
        if (_made is null)
            return;
        if (_keep.IsChecked == true)
            SignatureStore.Add(_made);
        _isDone = true;
        Close();
    }

    private bool _isDone;

    /// <summary>For tests, which draw none.</summary>
    internal static Func<Signature?>? AnswerInstead { get; set; }

    public static Signature? Ask(Window? owner)
    {
        if (AnswerInstead is not null)
            return AnswerInstead();
        var window = new SignatureDialog(owner);
        window.ShowDialog();
        return window._isDone ? window._made : null;
    }

    internal static SignatureDialog ForTest(int way, string name)
    {
        var window = new SignatureDialog(null);
        window._name.Text = name;
        window.Choose(way);
        return window;
    }

    private sealed class Swatch : ToolButton
    {
        public Swatch(string color, string name, bool isChosen, Action clicked)
            : base(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Theme.Brush(Ui.ToColor(color)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1), BorderBrush = Theme.Brush(Color.FromArgb(90, 128, 128, 128)) }, name, clicked)
        {
            Width = Height = Sizes.ControlHeight;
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

/// <summary>A piece of paper to sign on.</summary>
internal sealed class DrawPad : System.Windows.Controls.Panel
{
    private const double PenWidth = 2.6;
    private readonly List<List<Point>> _strokes = [];
    private List<Point>? _now;
    private string _ink = "#1A1A1A";

    public DrawPad()
    {
        Background = System.Windows.Media.Brushes.Transparent; // without one, the mouse goes through it on Linux and macOS
        Height = 168;
        Cursor = Cursors.Cross;
        ClipToBounds = true;
        LocalizationService.SetIsLeftToRight(this, true);
        AutomationProperties.SetName(this, Ui.T("Sign here with the mouse, a pen, or a finger"));
    }

    public event Action? Changed;
    public bool HasInk => _strokes.Count > 0;
    public string Ink { set { _ink = value; InvalidateVisual(); } }

    public void Clear()
    {
        _strokes.Clear();
        _now = null;
        InvalidateVisual();
        Changed?.Invoke();
    }

    internal void Add(IEnumerable<Point> stroke)
    {
        _strokes.Add([.. stroke]);
        InvalidateVisual();
        Changed?.Invoke();
    }

    public Signature? Make(string ink)
    {
        var points = _strokes.SelectMany(stroke => stroke).ToList();
        if (points.Count < 4)
            return null;
        double left = points.Min(p => p.X) - PenWidth, top = points.Min(p => p.Y) - PenWidth, right = points.Max(p => p.X) + PenWidth, bottom = points.Max(p => p.Y) + PenWidth;
        double width = right - left, height = bottom - top;
        return new Signature
        {
            Strokes = [.. _strokes.Select(stroke => stroke.SelectMany(p => new[] { Math.Round((p.X - left) / width, 5), Math.Round((p.Y - top) / height, 5) }).ToArray())],
            Pen = PenWidth / height, Width = width, Height = height, Color = ink,
        };
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        e.Handled = true;
        CaptureMouse();
        _strokes.Add(_now = [e.GetPosition(this)]);
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_now is null)
            return;
        var p = e.GetPosition(this);
        if ((p - _now[^1]).Length < 1.2)
            return;
        _now.Add(p);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_now is null)
            return;
        // A dot, as over an i.
        if (_now.Count == 1)
            _now.Add(new Point(_now[0].X + 0.6, _now[0].Y));
        _now = null;
        ReleaseMouseCapture();
        e.Handled = true;
        Changed?.Invoke();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var area = new Rect(RenderSize);
        drawing.DrawRoundedRectangle(Brushes.White, null, area, 6, 6);
        var line = Theme.Brush(Color.FromRgb(200, 200, 200));
        drawing.DrawLine(new Pen(line, 1), new Point(24, area.Height * 0.74), new Point(area.Width - 24, area.Height * 0.74));
        if (_strokes.Count == 0)
        {
            var text = new FormattedText(Ui.T("Sign here"), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(UiChrome.UiFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Sizes.Text, Theme.Brush(Color.FromRgb(118, 118, 118)), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text, new Point((area.Width - text.Width) / 2, area.Height * 0.74 + 8));
        }

        var pen = new Pen(Theme.Brush(Ui.ToColor(_ink)), PenWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        foreach (var stroke in _strokes)
            Reader.DrawLine(drawing, pen, stroke);
    }
}
