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
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace OddPdfs.UI;

/// <summary>The pages over the whole screen, one at a time, for showing them to others or for reading in peace.</summary>
internal sealed class ShowWindow : Window
{
    private readonly FileView _view;
    private readonly Reader _reader;
    private readonly System.Windows.Threading.DispatcherTimer _hide = new() { Interval = TimeSpan.FromSeconds(2) };
    private System.Windows.Point _pointer;

    private ShowWindow(FileView view)
    {
        _view = view;
        Title = view.File.Title;
        Owner = view.File.Window;
        Background = System.Windows.Media.Brushes.Black;
        ShowInTaskbar = false;
        FullScreen.Fill(this);
        _reader = new Reader(view.File, isShow: true) { IsActive = true };
        _reader.StartAt(view.Reader.CurrentPage, 0, Reader.FitPage);
        Content = _reader;
        _reader.LinkFollowed += link =>
        {
            if (link.Page >= 0)
                _reader.JumpTo(link.Page);
        };
        PreviewKeyDown += Pressed;
        // The pointer is in the way of what is shown, unless someone moves it.
        _hide.Tick += (_, _) => { _hide.Stop(); Cursor = Cursors.None; _reader.IsPointerHidden = true; };
        PreviewMouseMove += (_, e) =>
        {
            var now = e.GetPosition(this);
            if ((now - _pointer).Length < 3)
                return;
            _pointer = now;
            Cursor = null;
            _reader.IsPointerHidden = false;
            _hide.Stop();
            _hide.Start();
        };
        Loaded += (_, _) => { FullScreen.Shown(this); _reader.KeyTarget.Focus(); _hide.Start(); };
        Closed += (_, _) =>
        {
            _hide.Stop();
            _reader.Leave();
            view.Reader.GoTo(_reader.CurrentPage);
            // Both share their pictures, and the ones that are there now have the size of the whole screen.
            view.Reader.LookChanged();
            // Not every system goes back to the window by itself, and then no key would be heard.
            view.File.Window?.Activate();
            view.Reader.KeyTarget.Focus();
        };
        WindowReveal.ShowWhenDrawn(this);
    }

    private void Pressed(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        Action? act = (e.Key, control) switch
        {
            (Key.Escape or Key.F11 or Key.F5, false) or (Key.L, true) => Close,
            (Key.OemPlus or Key.Add, true) => () => _reader.Step(true),
            (Key.OemMinus or Key.Subtract, true) => () => _reader.Step(false),
            (Key.D0 or Key.NumPad0, true) => () => _reader.Zoom = Reader.FitPage,
            (Key.Enter or Key.Down, false) when _reader.Zoom == Reader.FitPage => () => _reader.GoToRow(1),
            (Key.Up, false) when _reader.Zoom == Reader.FitPage => () => _reader.GoToRow(-1),
            _ => null
        };
        if (act is null)
            return;
        e.Handled = true;
        act();
    }

    public static ShowWindow Open(FileView view)
    {
        view.Reader.EndTyping();
        view.Reader.FinishStrokes();
        var window = new ShowWindow(view);
        window.Show();
        return window;
    }

    internal Reader Reader => _reader;
}
