using System.Runtime.InteropServices;
using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>
/// The tray icon's right-click menu: macOS's menu bar menu (MenuBar.swift), item for item,
/// drawn in the app's own style: themed cards with round corners and soft shadows, so the
/// corners are the theme's and not the 8 px of Windows' menus. "Who can see this PC" opens
/// its choices in a card to the side, as a submenu does.
/// <para>
/// The cards are windowed popups, which Windows draws see-through around them; a WinUI
/// window can't be (its backing stays solid). The window itself is a single pixel hidden
/// under the menu: it holds the keyboard focus, and closes the menu when it loses it.
/// </para>
/// </summary>
public sealed class TrayMenuWindow : Window
{
    private const double W = 272;
    private const double SubW = 224;
    // Room around a card for its shadow: the window is this much bigger than the card.
    private static readonly Thickness Room = new(24, 18, 24, 32);

    private const string PasteIcon = "M9 3.5h6v3H9zM9 5H6.5A1.5 1.5 0 0 0 5 6.5v13A1.5 1.5 0 0 0 6.5 21h11a1.5 1.5 0 0 0 1.5-1.5v-13A1.5 1.5 0 0 0 17.5 5H15M9 12h6M9 16h4";
    private const string ReceiveIcon = "M12 3.5v11M7.5 10 12 14.5 16.5 10M4.5 15v3.5A1.5 1.5 0 0 0 6 20h12a1.5 1.5 0 0 0 1.5-1.5V15";
    private const string EyeIcon = "M2.5 12s3.5-6.5 9.5-6.5S21.5 12 21.5 12s-3.5 6.5-9.5 6.5S2.5 12 2.5 12zM12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6z";
    private const string PauseIcon = "M9 5.5v13M15 5.5v13";
    private const string ResumeIcon = "M8 5.5v13l10.5-6.5z";
    private const string UpdateIcon = "M19.5 12a7.5 7.5 0 1 1-2.2-5.3M19.5 4v4.5H15";
    private const string CheckIcon = "M5 12.5l4.5 4.5L19 7.5";
    private const string ChevronRight = "M9.5 6l6 6-6 6";

    private readonly MainWindow _main;
    private readonly Store _s;
    // From the window's pixel to the menu card's top-left corner.
    private const double Inset = 40;

    private readonly Grid _root = new();
    private readonly Popup _menu = new() { ShouldConstrainToRootBounds = false, IsLightDismissEnabled = false };
    private Surface? _card;
    private readonly List<Button> _rows = [];
    private readonly List<Button> _subRows = [];
    private readonly Popup _sub = new() { ShouldConstrainToRootBounds = false, IsLightDismissEnabled = false };
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _hover;
    private Button? _subOwner;
    private Action? _paintOwner;
    private TextBlock? _status;
    private bool _open;
    // Whether the pointer or the keys have picked a row yet: until then the focus the
    // window hands its first row by itself doesn't count, and the first ↓ lands there.
    private bool _picked;
    // The side the submenu opens on: left when the menu sits at the screen's right edge.
    private bool _subLeft = true;

    public TrayMenuWindow(MainWindow main)
    {
        _main = main;
        _s = main.Store;
        Title = "Hopdrop";
        Content = _root;
        _root.Children.Add(_menu);
        _root.Children.Add(_sub);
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
        _hover = DispatcherQueue.CreateTimer();
        _hover.Interval = TimeSpan.FromMilliseconds(180);
        _hover.IsRepeating = false;
        _hover.Tick += (_, _) => OpenSub(focus: false);
    }

    public bool IsOpen => _open;

    /// <summary>Opens with the card's corner at the pointer, like a menu, kept on the screen.</summary>
    public void ShowAt(int x, int y)
    {
        CloseSub();
        _picked = false;
        Build(_s.Theme);
        var display = DisplayArea.GetFromPoint(new PointInt32(x, y), DisplayAreaFallback.Primary);
        var scale = Scale(display);
        int Px(double v) => (int)Math.Ceiling(v * scale);
        _card!.Measure(new Windows.Foundation.Size(W, 4000));
        var cardW = Px(W);
        var cardH = Px(_card.DesiredSize.Height);
        var area = display.WorkArea;
        int margin = Px(8), gap = Px(6);
        var left = Math.Clamp(x - cardW, area.X + margin, area.X + area.Width - cardW - margin);
        var top = y - cardH - gap;
        // A taskbar at the top: open downwards.
        if (top < area.Y + margin) top = y + gap;
        top = Math.Clamp(top, area.Y + margin, Math.Max(area.Y + margin, area.Y + area.Height - cardH - margin));
        _subLeft = left - Px(SubW + 4) >= area.X;
        AppWindow.MoveAndResize(new RectInt32(left + Px(Inset), top + Px(Inset), 1, 1));
        ApplyFrame();
        _open = true;
        AppWindow.Show();
        Activate();
        SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        // A popup opens only once the window's content is up: the first time, that's later.
        if (_root.IsLoaded) OpenMenu();
        else _root.Loaded += Loaded;

        void Loaded(object sender, RoutedEventArgs e)
        {
            _root.Loaded -= Loaded;
            if (_open) OpenMenu();
        }
    }

    private void OpenMenu()
    {
        // The popup's own padding is the shadow's room.
        _menu.HorizontalOffset = -Inset - Room.Left;
        _menu.VerticalOffset = -Inset - Room.Top;
        _menu.IsOpen = true;
        // Somewhere for the keys to go; this focus doesn't light the row (see _picked).
        _rows.FirstOrDefault(r => r.IsEnabled)?.Focus(FocusState.Programmatic);
    }

    public void Hide()
    {
        if (!_open) return;
        _open = false;
        CloseSub();
        _menu.IsOpen = false;
        AppWindow.Hide();
    }

    /// <summary>Keeps the status line current while the menu is open.</summary>
    public void Refresh()
    {
        if (_open && _status is not null) _status.Text = _s.Subtitle;
    }

    // ---- content ----

    private double Corner(Theme th) => th.Pill ? 20 : Math.Clamp(th.Radius, 12, 18);

    private Surface Card(Theme th, double width, UIElement content)
    {
        var card = new Surface
        {
            Width = width,
            Padding = new Thickness(6),
            Content = content,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Shadow[] shadows =
        [
            .. th.BtnShadow.Where(x => x.Blur == 0 && !x.Inset),
            new Shadow(0, 12, 30, 0, Color.FromArgb((byte)(th.Dark ? 110 : 60), 0, 0, 0), false),
            new Shadow(0, 2, 6, 0, Color.FromArgb((byte)(th.Dark ? 60 : 24), 0, 0, 0), false),
        ];
        // Glass's Acrylic samples only what's behind it in the same popup, which is nothing: solid reads better.
        card.Look(Corner(th), Ui.Brush(th.Card.Opaque()), th.SoftCardBorder, shadows);
        return card;
    }

    private void Build(Theme th)
    {
        _rows.Clear();
        var inner = Math.Max(Corner(th) - 6, 6);
        var list = new StackPanel();
        list.Children.Add(Header(th));
        list.Children.Add(Separator(th));

        void Act(Action a)
        {
            Hide();
            a();
        }
        void Show(Action a) => Act(() =>
        {
            _s.Do(a);
            _main.ShowWindow();
        });

        list.Children.Add(Item(th, inner, Icons.Plus, L.T("Add Files…"), "Ctrl+O", () => Act(() => { _main.ShowWindow(); _s.ChooseFiles(); })));
        list.Children.Add(Item(th, inner, PasteIcon, L.T("Paste from Clipboard"), null, () => Act(() => { _main.ShowWindow(); _s.Paste(); })));
        list.Children.Add(Item(th, inner, ReceiveIcon, L.T("Receive with code…"), null,
            () => Show(() => { _s.Flipped = false; _s.Open(Lane.Me); _s.MeTab = 0; })));
        list.Children.Add(Separator(th));

        list.Children.Add(Visibility(th, inner));
        var paused = _s.AllPaused;
        list.Children.Add(Item(th, inner, paused ? ResumeIcon : PauseIcon, paused ? L.T("Resume All Transfers") : L.T("Pause All Transfers"), null,
            () => Act(() => _s.Do(() => _s.SetAllPaused(!paused))), _s.CanPauseAll));
        list.Children.Add(Separator(th));

        list.Children.Add(Item(th, inner, Icons.Gear, L.T("Settings…"), "Ctrl+,", () => Show(() => _s.Flipped = true)));
        list.Children.Add(Item(th, inner, UpdateIcon, L.T("Check for Updates…"), null,
            () => Show(() => { _s.SettingsTab = 5; _s.Flipped = true; _s.CheckForUpdates(manual: true); })));
        list.Children.Add(Separator(th));

        list.Children.Add(Item(th, inner, Icons.Power, L.T("Quit Hopdrop"), null, () => Act(() => _ = _main.QuitAsync())));

        _card = Card(th, W, list);
        _root.RequestedTheme = th.Dark ? ElementTheme.Dark : ElementTheme.Light;
        _menu.Child = Holder(_card);
    }

    private FrameworkElement Header(Theme th)
    {
        var name = Ui.Text(L.T("Hopdrop"), 14, th.Text, FontWeights.Bold);
        _status = Ui.Text(_s.Subtitle, 11.5, th.Muted, wrap: true);
        var text = Ui.Stack(1, name, _status);
        text.VerticalAlignment = VerticalAlignment.Center;
        var top = new Grid { ColumnSpacing = 10, Padding = new Thickness(10, 8, 10, 8) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var logo = Ui.Logo(th, 32);
        logo.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(logo);
        Grid.SetColumn(text, 1);
        top.Children.Add(text);
        return top;
    }

    private static Border Separator(Theme th) =>
        new() { Height = 1, Background = Ui.Brush(th.Line), Margin = new Thickness(10, 5, 10, 5) };

    /// <summary>Icon, label and whatever goes on the right, as one 34 px row.</summary>
    private static Grid Line(Theme th, UIElement lead, string label, UIElement? trail, double height = 34, Windows.UI.Text.FontWeight? weight = null)
    {
        var g = new Grid { ColumnSpacing = 10, Height = height, Padding = new Thickness(10, 0, 8, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(lead);
        var text = Ui.Text(label, 13, th.Text, weight ?? FontWeights.Medium);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        if (trail is FrameworkElement t)
        {
            t.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(t, 2);
            g.Children.Add(t);
        }
        return g;
    }

    private static FrameworkElement Glyph(Theme th, string icon)
    {
        var glyph = Ui.Icon(icon, 16, th.Text, 1.8);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.Opacity = 0.85;
        return glyph;
    }

    private static Border Dot(Color c) => new()
    {
        Width = 8,
        Height = 8,
        CornerRadius = new CornerRadius(4),
        Background = Ui.Brush(c),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static Color DotColor(Theme th, DeviceVisibility v) =>
        v switch { DeviceVisibility.Hidden => th.Muted, DeviceVisibility.MyDevices => th.C2, _ => th.OkFg };

    private Button Item(Theme th, double radius, string icon, string label, string? keys, Action run, bool enabled = true)
    {
        Border? tag = keys is null ? null : new Border
        {
            Padding = new Thickness(6, 1, 6, 2),
            CornerRadius = new CornerRadius(5),
            Background = Ui.Brush(th.Text.Opaque().WithAlpha(th.Dark ? 0.10 : 0.06)),
            Child = Ui.Text(keys, 11, th.Muted, FontWeights.Medium),
        };
        var g = Line(th, Glyph(th, icon), label, tag);
        var b = Row(th, radius, g, run, label, _rows, out _);
        if (!enabled)
        {
            b.IsEnabled = false;
            g.Opacity = 0.4;
        }
        return b;
    }

    /// <summary>"Who can see this PC ›": the current choice's dot, and the choices to the side.</summary>
    private Button Visibility(Theme th, double radius)
    {
        var current = _s.Settings.Visibility;
        var chevron = Ui.Icon(ChevronRight, 14, th.Muted, 2);
        var trail = Ui.HStack(8, Dot(DotColor(th, current)), chevron);
        var label = L.T("Who can see this PC");
        var b = Row(th, radius, Line(th, Glyph(th, EyeIcon), label, trail), () => OpenSub(focus: false), label, _rows, out var paint);
        AutomationProperties.SetItemStatus(b, current.Label());
        _subOwner = b;
        _paintOwner = paint;
        b.PointerEntered += (_, _) =>
        {
            if (!_sub.IsOpen) _hover.Start();
        };
        b.PointerExited += (_, _) => _hover.Stop();
        return b;
    }

    private void OpenSub(bool focus)
    {
        _hover.Stop();
        if (!_open || _subOwner is null) return;
        var th = _s.Theme;
        if (!_sub.IsOpen)
        {
            _subRows.Clear();
            var inner = Math.Max(Corner(th) - 6, 6);
            var list = new StackPanel();
            foreach (var v in Enum.GetValues<DeviceVisibility>())
            {
                var selected = v == _s.Settings.Visibility;
                var check = Ui.Icon(CheckIcon, 15, th.Accent, 2.4);
                check.Opacity = selected ? 1 : 0;
                var g = Line(th, Dot(DotColor(th, v)), v.Label(), check, 32, selected ? FontWeights.SemiBold : FontWeights.Normal);
                var row = Row(th, inner, g, () =>
                {
                    Hide();
                    _s.Do(() => { _s.Settings.Visibility = v; _s.ApplyNetwork(); });
                }, v.Label(), _subRows, out _);
                ToolTipService.SetToolTip(row, v.Summary());
                AutomationProperties.SetItemStatus(row, selected ? L.T("Selected") : "");
                list.Children.Add(row);
            }
            _sub.Child = Holder(Card(th, SubW, list));
            // Beside the menu, its first choice level with the row; 4 px between the cards.
            var at = _subOwner.TransformToVisual(_card).TransformPoint(new Windows.Foundation.Point(0, 0));
            _sub.HorizontalOffset = (_subLeft ? -Inset - 4 - SubW : -Inset + W + 4) - Room.Left;
            _sub.VerticalOffset = -Inset + at.Y - 6 - Room.Top;
            _sub.IsOpen = true;
            _paintOwner?.Invoke();
        }
        if (focus && _subRows.Count > 0) _subRows[0].Focus(FocusState.Keyboard);
    }

    private void CloseSub()
    {
        _hover.Stop();
        if (!_sub.IsOpen) return;
        _sub.IsOpen = false;
        _sub.Child = null;
        _subRows.Clear();
        _paintOwner?.Invoke();
    }

    /// <summary>A popup's content: the card, with room around it for its shadow.</summary>
    private Grid Holder(Surface card)
    {
        var holder = new Grid { Padding = Room, Children = { card }, RequestedTheme = _root.RequestedTheme };
        holder.PreviewKeyDown += OnKey;
        return holder;
    }

    /// <summary>
    /// A menu row: filled under the pointer or with the keyboard on it. The pointer takes
    /// the keyboard's place, as in a menu, so only one row is ever lit. The row that owns
    /// the open submenu stays lit.
    /// </summary>
    private Button Row(Theme th, double radius, UIElement content, Action run, string name, List<Button> group, out Action paint)
    {
        var lit = Ui.Brush(Ui.Tint(th, th.Card.Opaque(), th.Dark ? 0.10 : 0.07));
        var border = new Border { CornerRadius = new CornerRadius(radius), Background = Ui.Clear, Child = content };
        var b = Ui.Bare(border, run, name);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.UseSystemFocusVisuals = false;
        var over = false;
        void Paint() => border.Background =
            b.IsEnabled && (over || b.FocusState == FocusState.Keyboard || (b == _subOwner && _sub.IsOpen)) ? lit : Ui.Clear;
        paint = Paint;
        b.PointerEntered += (_, _) =>
        {
            over = true;
            // Moving onto another row of the menu closes the submenu, as in a menu.
            if (group == _rows && b != _subOwner) CloseSub();
            if (b.IsEnabled)
            {
                _picked = true;
                b.Focus(FocusState.Pointer);
            }
            Paint();
        };
        void Leave() { over = false; Paint(); }
        b.PointerExited += (_, _) => Leave();
        b.PointerCanceled += (_, _) => Leave();
        b.PointerCaptureLost += (_, _) => Leave();
        b.GotFocus += (_, _) => Paint();
        b.LostFocus += (_, _) => Paint();
        group.Add(b);
        return b;
    }

    // ---- keyboard ----

    private Button? Focused() =>
        _menu.XamlRoot is { } xr && FocusManager.GetFocusedElement(xr) is Button b ? b : null;

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var focused = Focused();
        var inSub = focused is not null && _subRows.Contains(focused);
        // Toward the submenu opens it; away from it, or Esc inside it, goes back.
        var into = _subLeft ? VirtualKey.Left : VirtualKey.Right;
        var back = _subLeft ? VirtualKey.Right : VirtualKey.Left;
        switch (e.Key)
        {
            case VirtualKey.Escape when inSub:
            case var k when k == back && inSub:
                CloseSub();
                _subOwner?.Focus(FocusState.Keyboard);
                break;
            case VirtualKey.Escape:
                Hide();
                break;
            case var k when _picked && (k == into || k == VirtualKey.Enter || k == VirtualKey.Space) && focused == _subOwner && focused is not null:
                OpenSub(focus: true);
                break;
            case VirtualKey.Down or VirtualKey.Up or VirtualKey.Home or VirtualKey.End or VirtualKey.Tab:
                Move(inSub ? _subRows : _rows, _picked || inSub ? focused : null, e.Key == VirtualKey.Tab
                    ? (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down) ? VirtualKey.Up : VirtualKey.Down)
                    : e.Key);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void Move(List<Button> rows, Button? focused, VirtualKey key)
    {
        _picked = true;
        var live = rows.Where(r => r.IsEnabled).ToList();
        if (live.Count == 0) return;
        var at = focused is null ? -1 : live.IndexOf(focused);
        var next = key switch
        {
            VirtualKey.Home => 0,
            VirtualKey.End => live.Count - 1,
            VirtualKey.Down => at < 0 ? 0 : (at + 1) % live.Count,
            _ => at < 0 ? live.Count - 1 : (at - 1 + live.Count) % live.Count,
        };
        live[next].Focus(FocusState.Keyboard);
    }

    // ---- window ----

    private double Scale(DisplayArea display)
    {
        var monitor = Microsoft.UI.Win32Interop.GetMonitorFromDisplayId(display.DisplayId);
        return GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0
            : GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96.0;
    }

    private void ApplyFrame()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        // A plain pop-up: without its title bar the window keeps WS_DLGFRAME and friends.
        const long WS_POPUP = 0x80000000, WS_DLGFRAME = 0x00400000, WS_BORDER = 0x00800000, WS_SYSMENU = 0x00080000, WS_THICKFRAME = 0x00040000;
        const long WS_EX_WINDOWEDGE = 0x100, WS_EX_CLIENTEDGE = 0x200, WS_EX_DLGMODALFRAME = 0x1, WS_EX_TOOLWINDOW = 0x80;
        var style = (long)GetWindowLongPtr(hwnd, -16);
        var next = (style & ~(WS_DLGFRAME | WS_BORDER | WS_SYSMENU | WS_THICKFRAME)) | WS_POPUP;
        var ex = (long)GetWindowLongPtr(hwnd, -20);
        var nextEx = (ex & ~(WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_DLGMODALFRAME)) | WS_EX_TOOLWINDOW;
        if (next != style || nextEx != ex)
        {
            SetWindowLongPtr(hwnd, -16, (IntPtr)next);
            SetWindowLongPtr(hwnd, -20, (IntPtr)nextEx);
            // SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0020 | 0x0002 | 0x0001 | 0x0004 | 0x0010);
        }
        // A bare pixel: no corners, border or shadow of its own.
        int square = 1; // DWMWCP_DONOTROUND
        DwmSetWindowAttribute(hwnd, 33, ref square, sizeof(int));
        int none = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE
        DwmSetWindowAttribute(hwnd, 34, ref none, sizeof(int));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
