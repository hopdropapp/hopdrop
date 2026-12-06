using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>
/// Quick drop: the tray icon's right-click pop-up. What's in flight, four
/// devices to send the pocket to, receive with a code, and quit.
/// </summary>
public sealed class QuickDropWindow : Window
{
    private readonly MainWindow _main;
    private readonly Store _s;
    private readonly Region _content = new();
    private bool _asking;
    private const int W = 340;

    public QuickDropWindow(MainWindow main)
    {
        _main = main;
        _s = main.Store;
        Title = L.T("Quick drop");
        Content = new Grid { Children = { _content } };
        ExtendsContentIntoTitleBar = true;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsAlwaysOnTop = true;
            p.IsResizable = false;
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.SetBorderAndTitleBar(false, false);
        }
        AppWindow.IsShownInSwitchers = false;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) Hide();
        };
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
    }

    public void ShowAt(int x, int y)
    {
        _asking = false;
        _s.QuickOpen = true;
        Render(force: true);
        var scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
        _content.Measure(new Windows.Foundation.Size(W, 2000));
        var h = (int)Math.Ceiling(_content.DesiredSize.Height * scale);
        var w = (int)(W * scale);
        var area = DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Primary).WorkArea;
        var left = Math.Clamp(x - w + (int)(24 * scale), area.X + 8, area.X + area.Width - w - 8);
        var top = Math.Clamp(y - h - (int)(12 * scale), area.Y + 8, area.Y + area.Height - h - 8);
        AppWindow.MoveAndResize(new RectInt32(left, top, w, h));
        ApplyFrame(_s.Theme);
        AppWindow.Show();
        Activate();
    }

    public void Hide()
    {
        _s.QuickOpen = false;
        AppWindow.Hide();
    }

    private string? _sig;

    public void Render(bool force = false)
    {
        if (!AppWindow.IsVisible && !force) return;
        var th = _s.Theme;
        var sig = $"{th.GetHashCode()}|{_asking}|{_s.Pocket?.Id}|{_s.Pocket?.Meta}|{string.Join(",", _s.Flights.Select(f => f.Id + f.Done))}";
        if (sig == _sig && !force) { _content.Render(sig, _ => null); return; }
        _sig = sig;
        _content.Reset();
        _content.Render(sig, r => _asking ? Quit(th) : Body(r, th));
        if (AppWindow.Presenter is OverlappedPresenter) { }
        var tb = AppWindow.TitleBar;
        tb.ButtonForegroundColor = th.Text;
        ApplyFrame(th);
    }

    /// <summary>
    /// The panel's outline, drawn by Windows: rounded corners like other Windows 11 pop-ups,
    /// and the border in the theme's line color. Drawing our own square line inside the
    /// window left it out of step with the corners Windows rounds on its own.
    /// </summary>
    private void ApplyFrame(Theme th)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        // A plain pop-up: without its title bar the window keeps WS_DLGFRAME, whose own
        // 1 px frame sat inside the rounded border Windows draws and squared off the corners.
        const long WS_POPUP = 0x80000000, WS_DLGFRAME = 0x00400000, WS_BORDER = 0x00800000, WS_SYSMENU = 0x00080000, WS_THICKFRAME = 0x00040000;
        const long WS_EX_WINDOWEDGE = 0x100, WS_EX_CLIENTEDGE = 0x200, WS_EX_DLGMODALFRAME = 0x1;
        var style = GetWindowLongPtr(hwnd, -16);
        var next = (style & ~(WS_DLGFRAME | WS_BORDER | WS_SYSMENU | WS_THICKFRAME)) | WS_POPUP;
        var ex = GetWindowLongPtr(hwnd, -20);
        var nextEx = ex & ~(WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_DLGMODALFRAME);
        if (next != style || nextEx != ex)
        {
            SetWindowLongPtr(hwnd, -16, (IntPtr)next);
            SetWindowLongPtr(hwnd, -20, (IntPtr)nextEx);
            // SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0002 | 0x0001 | 0x0004 | 0x0010);
        }
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE
        // The theme's line is often see-through; Windows wants a solid color, so lay it on the card.
        var line = Ui.Mix(th.Card.Opaque(), th.Line.Opaque(), Math.Max(th.Line.A / 255.0, 0.14));
        int color = line.R | (line.G << 8) | (line.B << 16); // COLORREF
        DwmSetWindowAttribute(hwnd, 34, ref color, sizeof(int)); // DWMWA_BORDER_COLOR
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern long GetWindowLongPtr(IntPtr hwnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private UIElement Body(Region r, Theme th)
    {
        var st = new StackPanel { Spacing = 12, Padding = new Thickness(14) };
        st.Children.Add(Ui.Spread(Ui.Display(th, L.T("Quick drop"), 21, 17), Ui.Small(th, _s.Pocket is { } p ? L.F("%@ · %@", p.Name, p.Meta) : L.T("Pocket is empty"))));
        foreach (var f in _s.Flights.TakeLast(3))
        {
            var pct = Ui.Text("", 12.5, th.Ink, FontWeights.Bold);
            var bar = new Border { Height = 5, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Brush(th.Arc) };
            var track = new Grid { Height = 5, CornerRadius = new CornerRadius(3), Background = Ui.Brush(th.Track), Children = { bar } };
            var sub = Ui.Small(th, "");
            var row = Ui.Stack(5, Ui.Spread(Ui.Text((f.Outgoing ? "→ " : "← ") + _s.NameOf(f.DeviceId), 13, th.Text, FontWeights.SemiBold), pct), track, sub);
            row.Padding = new Thickness(10, 9, 10, 9);
            var b = Ui.Row(row, () => { _main.ShowWindow(); _s.Do(() => _s.OpenDetail(f.Id)); Hide(); }, th.Soft, Math.Min(th.Radius, 10), f.Title, th.Field);
            r.Live(() =>
            {
                if (_s.Flights.FirstOrDefault(x => x.Id == f.Id) is not { } t) return;
                var p = (int)Math.Round(t.Progress);
                pct.Text = t.Done ? L.T("✓") : t.Asking > 0 ? L.T("…") : $"{p}%";
                pct.Foreground = Ui.Brush(t.Done ? th.OkFg : th.Ink);
                bar.Width = 312 * (t.Asking > 0 ? 0 : p) / 100.0;
                bar.Background = Ui.Brush(t.Done ? th.OkFg : th.Arc);
                sub.Text = t.Done ? (t.Outgoing ? L.T("Landed") : L.T("Saved")) : t.Asking > 0 ? L.T("Waiting for them to accept") : t.Paused ? L.T("Paused") : t.Title;
            });
            st.Children.Add(b);
        }
        // Four devices: yours first.
        var ids = _s.RingIds.Where(id => _s.Device(id) is { Reach: not Reach.Offline }).OrderByDescending(id => _s.Device(id)!.Paired).Take(4).ToList();
        if (ids.Count > 0)
        {
            var grid = new Grid { ColumnSpacing = 8 };
            for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < ids.Count; i++)
            {
                var d = _s.Device(ids[i])!;
                var bub = new Surface { Width = 44, Height = 44, Content = Ui.Center(Ui.Icon(Icons.Of(d.Icon), 20, th.BubIcon, 1.7)) };
                bub.Look(th.BubbleCorner * 44 / 60, th.Bub, th.BubBorder, null, th.BubbleShape);
                var name = Ui.Small(th, d.Name.Replace("Studio ", ""));
                name.HorizontalAlignment = HorizontalAlignment.Center;
                var col = Ui.Stack(4, Ui.Center(bub), name);
                col.Padding = new Thickness(0, 6, 0, 6);
                var id = d.Id;
                var b = Ui.Row(col, () => { _s.Do(() => _s.Send(id)); }, th.Field.Opaque(), 8, L.F("%@ your pocket to %@", th.Verb, d.Name));
                Grid.SetColumn(b, i);
                grid.Children.Add(b);
            }
            st.Children.Add(grid);
        }
        st.Children.Add(Buttons(th, W - 30));
        st.Children.Add(new Border { Height = 1, Background = Ui.Brush(th.Line), Margin = new Thickness(-8, 0, -8, 0) });
        var live = _s.LiveFlights.Count;
        var quit = Ui.Spread(Ui.HStack(12, Ui.Icon(Icons.Power, 16, th.Text, 1.8), Ui.Text(L.T("Quit Hopdrop"), 13, th.Text)), Ui.Small(th, live > 0 ? L.F("%lld in flight", live) : ""));
        quit.Padding = new Thickness(10, 0, 10, 0);
        quit.Height = 34;
        st.Children.Add(Ui.Row(quit, () =>
        {
            if (_s.LiveFlights.Count == 0 && _s.Demo is false) { _ = _main.QuitAsync(); return; }
            _asking = true;
            Render(force: true);
        }, th.Track, 4, L.T("Quit Hopdrop")));
        return Frame(th, st);
    }

    private UIElement Quit(Theme th)
    {
        var live = _s.LiveFlights.Count;
        var body = live > 0
            ? L.F("%lld transfers are still in flight. They will stop, and nearby devices won’t find this PC until you open Hopdrop again.", live)
            : L.T("Nearby devices won’t find this PC until you open Hopdrop again.");
        var buttons = new Grid { ColumnSpacing = 8 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var cancel = Ui.Btn(th, L.T("Cancel"), () => { _asking = false; Render(force: true); }, Ui.Kind.Field);
        cancel.HorizontalAlignment = HorizontalAlignment.Stretch;
        var quit = Ui.Btn(th, L.T("Quit"), () => _ = _main.QuitAsync(), Ui.Kind.Primary);
        quit.HorizontalAlignment = HorizontalAlignment.Stretch;
        Grid.SetColumn(quit, 1);
        buttons.Children.Add(cancel);
        buttons.Children.Add(quit);
        var st = Ui.Stack(8, Ui.HStack(8, Ui.Logo(th, 16), Ui.Text(L.T("Hopdrop"), 12, th.Text)), Ui.Display(th, L.T("Quit Hopdrop?"), 19, 15),
            Ui.Text(body, 13.5, th.Text, wrap: true), buttons);
        st.Padding = new Thickness(20, 14, 20, 18);
        return Frame(th, st);
    }

    /// <summary>
    /// As on macOS: side by side, the first at its own width and the second taking the rest,
    /// so both outer edges line up with the panel; each on a row of its own when the words
    /// don't fit on one.
    /// </summary>
    private UIElement Buttons(Theme th, double width)
    {
        var receive = Ui.Btn(th, L.T("Receive with code…"), () => { _main.ShowWindow(); _s.Do(() => { _s.Open(Lane.Me); _s.MeTab = 0; }); Hide(); });
        var open = Ui.Btn(th, L.T("Open Hopdrop"), () => { _main.ShowWindow(); Hide(); });
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        receive.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        open.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        if (receive.DesiredSize.Width + 8 + open.DesiredSize.Width > width)
        {
            receive.HorizontalAlignment = HorizontalAlignment.Stretch;
            return Ui.Stack(8, receive, open);
        }
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(receive);
        Grid.SetColumn(open, 1);
        row.Children.Add(open);
        return row;
    }

    private static UIElement Frame(Theme th, UIElement content)
    {
        // Windows rounds the corners and draws the border (see ApplyFrame).
        var s = new Surface { Content = content };
        s.Look(0, Ui.CardFill(th, popover: true), Stroke.None);
        return s;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
