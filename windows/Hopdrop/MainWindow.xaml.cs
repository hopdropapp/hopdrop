using System.Numerics;
using Hopdrop.Model;
using Hopdrop.Theming;
using Hopdrop.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.System;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace Hopdrop;

/// <summary>
/// The Hopdrop window: the orbit on the front, settings on the back, and the
/// dock along the bottom that never flips. Closing it keeps Hopdrop running
/// in the system tray.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly Store _s;
    private readonly AppModel _model;
    private readonly UISettings _ui = new();
    private readonly HeaderView _header;
    private readonly BackHeaderView _backHeader;
    private readonly StageView _stage;
    private readonly SettingsView _settings;
    private readonly DockView _dock;
    private readonly Overlays _overlays;
    private readonly Grid _front = new(), _back = new(), _flip = new();
    private readonly CanvasControl _strip1, _strip2;
    private readonly PlaneProjection _frontTurn = new(), _backTurn = new();
    private TrayIcon? _tray;
    private bool _flippedShown;
    private bool _quitting;
    private Theme? _chromeTheme;
    private SurfaceMaterial? _backdropFor;

    public Store Store => _s;

    public MainWindow()
    {
        InitializeComponent();
        var settings = AppSettings.Load();
        // The language is picked once, at launch, as on macOS.
        L.Use(settings.Language);
        Title = L.T("Hopdrop");
        _model = new AppModel(DispatcherQueue);
        _model.Prepare(settings.Core);
        _s = new Store(settings, _model, DispatcherQueue) { Restart = () => _ = QuitAsync(restart: true), Quit = () => _ = QuitAsync() };
        _s.StartUpdateChecks();
        Platform.Hwnd = WindowNative.GetWindowHandle(this);

        ReadSystem();
        _ui.ColorValuesChanged += (_, _) => DispatcherQueue.TryEnqueue(() =>
        {
            var dark = _s.SystemDark;
            ReadSystem();
            if (dark != _s.SystemDark && _s.Settings.Appearance == AppearanceChoice.Auto) _s.RefreshTheme();
            _s.Touch();
        });
        _ui.AdvancedEffectsEnabledChanged += (_, _) => DispatcherQueue.TryEnqueue(() => { ReadSystem(); _s.RefreshTheme(); _s.Touch(); });
        _s.RefreshTheme();

        // Front: the orbit.
        _header = new HeaderView(_s);
        _strip1 = Strip.Make(() => _s.Theme);
        _stage = new StageView(_s);
        Stack(_front, _header, _strip1, _stage);
        // Back: settings.
        _backHeader = new BackHeaderView(_s);
        _strip2 = Strip.Make(() => _s.Theme);
        _settings = new SettingsView(_s);
        Stack(_back, _backHeader, _strip2, _settings);
        _settings.MaterialChanged += () => ApplyChrome(force: true);
        _front.Projection = _frontTurn;
        _back.Projection = _backTurn;
        _back.Visibility = Visibility.Collapsed;
        _flip.Children.Add(_front);
        _flip.Children.Add(_back);

        _dock = new DockView(_s);
        _overlays = new Overlays(_s) { ShelfTile = () => _dock.MoreTile };
        Root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Root.Children.Add(_flip);
        Grid.SetRow(_dock, 1);
        Root.Children.Add(_dock);
        Grid.SetRowSpan(_overlays, 2);
        Root.Children.Add(_overlays);
        Root.PreviewKeyDown += OnKey;
        Root.Loaded += (_, _) => { Render(); UpdateDragRegions(); };
        Root.SizeChanged += (_, _) => UpdateDragRegions();
        Root.LayoutUpdated += (_, _) => UpdateDragRegionsSoon();

        _s.Changed += Render;
        _s.LookChanging += OnLookChanging;
        _s.IncomingArrived += k =>
        {
            if (!AppWindow.IsVisible) Notifications.Knock(k);
        };

        // The title bar is ours; Windows keeps its caption buttons on the right.
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        SetTitleBar(_header);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        SizeForScale(DisplayScale());
        Root.Loaded += (_, _) =>
        {
            // The monitor's scale is only certain once XAML is up.
            var s = Root.XamlRoot.RasterizationScale;
            if (Math.Abs(s - DisplayScale()) > 0.01 || AppWindow.Size.Width < 1040 * s) SizeForScale(s);
        };
        AppWindow.Closing += OnClosing;

        try
        {
            _tray = new TrayIcon(Platform.Hwnd, Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
            _tray.Activated += () => DispatcherQueue.TryEnqueue(ShowWindow);
            _tray.MenuRequested += (x, y) => DispatcherQueue.TryEnqueue(() => ShowTrayMenu(x, y));
            _tray.Visible = _s.Settings.TrayIcon;
        }
        catch (Exception e)
        {
            Hopdrop.Model.Log.Write($"no tray icon: {e.Message}");
        }
        Notifications.Invoked += OnNotification;

        if (!_s.Demo) _ = _model.StartAsync();
        ShellIntegration.Apply(_s.Settings.ExplorerMenu);
        // The switch shows what Windows will really do; it is only written when flipped.
        _s.Settings.StartWithWindows = Platform.StartsWithWindows();
        Render();
    }

    /// <summary>Files from "Send with Hopdrop", or a hopdrop:// invite link.</summary>
    public void Handle(ShellIntegration.Request r, bool bringForward)
    {
        if (r.Send.Count > 0)
        {
            _s.AddFiles(r.Send);
            _s.Do(() => { _s.Flipped = false; _s.Lane = Lane.Log; });
            ShowWindow();
            return;
        }
        if (r.Open is { } link)
        {
            ShowWindow();
            _s.Do(() =>
            {
                _s.Open(Lane.Me);
                _s.MeTab = 0;
                _s.RxInput = link;
                _s.ConnectCode();
            });
            return;
        }
        if (bringForward) ShowWindow();
    }

    private static void Stack(Grid g, params UIElement[] rows)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = i == rows.Length - 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow((FrameworkElement)rows[i], i);
            g.Children.Add(rows[i]);
        }
    }

    private void ReadSystem()
    {
        var bg = _ui.GetColorValue(UIColorType.Background);
        _s.SystemDark = bg.R + bg.G + bg.B < 382;
        _s.SystemTransparency = _ui.AdvancedEffectsEnabled;
        Motion.Reduced = !_ui.AnimationsEnabled;
    }

    // ---- drawing ----

    private void Render()
    {
        Sound.Level = _s.Settings.Sounds;
        Sound.Volume = _s.Settings.SoundVolume / 100;
        Sound.Style = _s.Theme.Style;
        ApplyChrome();
        _header.Render();
        _backHeader.Render();
        _stage.Render();
        _settings.Render();
        _dock.Render();
        _overlays.Render();
        if (_s.Flipped != _flippedShown) Flip(_s.Flipped);
        // macOS shows the overall progress beside the menu bar mark; the tray has no room for
        // text, so it goes in the tip.
        _tray?.SetTip(_s.TotalProgress is { } done
            ? L.F("Hopdrop · %lld in flight · %lld%% — click to open, right-click for more", _s.LiveFlights.Count, (int)done)
            : L.T("Hopdrop — click to open, right-click for more"));
    }

    /// <summary>Window fill, backdrop and caption buttons for the current theme.</summary>
    private void ApplyChrome(bool force = false)
    {
        var th = _s.Theme;
        if (!force && ReferenceEquals(th, _chromeTheme)) return;
        _chromeTheme = th;
        Root.Background = Ui.Brush(th.WindowFill);
        Root.RequestedTheme = th.Dark ? ElementTheme.Dark : ElementTheme.Light;
        // Keyboard focus rings in the style's accent, like macOS, instead of black and white.
        Ui.FocusRing.Color = th.Accent;
        var material = th.Glass ? SurfaceMaterial.Glass : SurfaceMaterial.Solid;
        if (material != _backdropFor)
        {
            _backdropFor = material;
            SystemBackdrop = th.Glass ? new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt } : null;
        }
        var tb = AppWindow.TitleBar;
        tb.ButtonBackgroundColor = Colors.Transparent;
        tb.ButtonInactiveBackgroundColor = Colors.Transparent;
        tb.ButtonForegroundColor = th.Text;
        tb.ButtonInactiveForegroundColor = th.Muted;
        tb.ButtonHoverBackgroundColor = th.Track.Opaque();
        tb.ButtonHoverForegroundColor = th.Text;
        tb.ButtonPressedBackgroundColor = th.Soft.Opaque();
        tb.ButtonPressedForegroundColor = th.Text;
        _strip1.Invalidate();
        _strip2.Invalidate();
    }

    /// <summary>Settings live on the back: the window turns over.</summary>
    private void Flip(bool toBack)
    {
        _flippedShown = toBack;
        Sound.Play(Cue.Flip);
        SetTitleBar(toBack ? _backHeader : _header);
        var hide = toBack ? _front : _back;
        var show = toBack ? _back : _front;
        var hideTurn = toBack ? _frontTurn : _backTurn;
        var showTurn = toBack ? _backTurn : _frontTurn;
        if (Motion.Reduced)
        {
            hide.Visibility = Visibility.Collapsed;
            show.Visibility = Visibility.Visible;
            showTurn.RotationY = 0;
            UpdateDragRegions();
            return;
        }
        var dir = toBack ? 1 : -1;
        var first = new Storyboard();
        var a = new DoubleAnimation
        {
            From = 0,
            To = 90 * dir,
            Duration = TimeSpan.FromSeconds(0.22),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseIn },
            EnableDependentAnimation = true,
        };
        Storyboard.SetTarget(a, hideTurn);
        Storyboard.SetTargetProperty(a, "RotationY");
        first.Children.Add(a);
        first.Completed += (_, _) =>
        {
            hide.Visibility = Visibility.Collapsed;
            hideTurn.RotationY = 0;
            show.Visibility = Visibility.Visible;
            var second = new Storyboard();
            var b = new DoubleAnimation
            {
                From = -90 * dir,
                To = 0,
                Duration = TimeSpan.FromSeconds(0.55),
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 },
                EnableDependentAnimation = true,
            };
            Storyboard.SetTarget(b, showTurn);
            Storyboard.SetTargetProperty(b, "RotationY");
            second.Children.Add(b);
            second.Completed += (_, _) => UpdateDragRegions();
            second.Begin();
        };
        first.Begin();
    }

    private void OnLookChanging(Theme next)
    {
        Sound.Style = next.Style;
        Sound.Play(Cue.Wipe);
        // The wipe grows from the ⋯ button, where the switch usually comes from.
        var from = new Vector2((float)(Root.ActualWidth - 182), 24);
        if (_header.MoreButton is { } b && b.XamlRoot is not null)
        {
            var p = b.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(b.ActualWidth / 2, b.ActualHeight / 2));
            from = new Vector2((float)p.X, (float)p.Y);
        }
        if (_s.Flipped) from = new Vector2((float)Root.ActualWidth / 2, (float)Root.ActualHeight / 2);
        _overlays.Wipe(next, from, () =>
        {
            _s.RefreshTheme();
            Render();
        });
    }

    // ---- title bar ----

    private bool _dragQueued;

    private void UpdateDragRegionsSoon()
    {
        if (_dragQueued) return;
        _dragQueued = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            _dragQueued = false;
            UpdateDragRegions();
        });
    }

    /// <summary>Keeps the title bar's controls clickable; the rest of it drags the window.</summary>
    private void UpdateDragRegions()
    {
        if (Root.XamlRoot is null) return;
        var scale = Root.XamlRoot.RasterizationScale;
        var items = _s.Flipped ? _backHeader.Passthrough : _header.Passthrough;
        var rects = new List<RectInt32>();
        foreach (var e in items)
        {
            if (e.XamlRoot is null || e.ActualWidth <= 0) continue;
            try
            {
                var t = e.TransformToVisual(Root);
                var r = t.TransformBounds(new Windows.Foundation.Rect(0, 0, e.ActualWidth, e.ActualHeight));
                rects.Add(new RectInt32((int)(r.X * scale), (int)(r.Y * scale), (int)Math.Ceiling(r.Width * scale), (int)Math.Ceiling(r.Height * scale)));
            }
            catch { }
        }
        InputNonClientPointerSource.GetForWindowId(AppWindow.Id).SetRegionRects(NonClientRegionKind.Passthrough, rects.ToArray());
    }

    // ---- keys ----

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var typing = FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox;
        if (ctrl)
        {
            switch (e.Key)
            {
                case VirtualKey.K:
                    e.Handled = true;
                    _s.Do(() => { _s.Flipped = false; _s.CmdOpen = true; });
                    _header.FocusSearch();
                    return;
                case (VirtualKey)188: // ,
                    e.Handled = true;
                    _s.Do(() => { _s.Flipped = !_s.Flipped; _s.CmdOpen = false; });
                    return;
                case VirtualKey.H:
                    e.Handled = true;
                    _s.Do(() => _s.Open(Lane.History));
                    return;
                case VirtualKey.L when shift:
                    e.Handled = true;
                    _s.SetLook(appearance: _s.Theme.Dark ? AppearanceChoice.Light : AppearanceChoice.Dark);
                    return;
                case VirtualKey.O:
                    e.Handled = true;
                    _s.ChooseFiles();
                    return;
                case VirtualKey.T when !typing:
                    e.Handled = true;
                    _s.Do(_s.OpenText);
                    return;
                case VirtualKey.V when !typing:
                    e.Handled = true;
                    _s.Paste();
                    return;
            }
        }
        if (e.Key == VirtualKey.Enter && _s.Confirm is not null && !typing)
        {
            e.Handled = true;
            _s.Do(_s.Confirmed);
            return;
        }
        if (e.Key == VirtualKey.Escape && !typing)
        {
            var done = false;
            _s.Do(() => done = _s.Escape());
            e.Handled = done;
        }
    }

    // ---- window, tray, quitting ----

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_quitting) return;
        if (_s.Settings.TrayIcon && _tray is not null)
        {
            // Closing keeps Hopdrop in the tray, so nearby devices can still reach this PC.
            args.Cancel = true;
            AppWindow.Hide();
            if (!_s.Settings.TrayTold)
            {
                _s.Settings.TrayTold = true;
                _s.Settings.Save();
                Notifications.Show(L.T("Hopdrop is still running"),
                    L.T("Transfers keep going and nearby devices can still reach you. To quit, right-click Hopdrop in the system tray."));
            }
            return;
        }
        args.Cancel = true;
        _ = QuitAsync();
    }

    public void ShowWindow()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Activate();
        SetForegroundWindow(Platform.Hwnd);
    }

    /// <summary>
    /// The tray icon's right-click menu, as on macOS: things to do without the window.
    /// The system's own menu, like any other tray icon's.
    /// </summary>
    private void ShowTrayMenu(int x, int y)
    {
        if (_tray is null) return;
        var s = _s;
        void Show(Action a)
        {
            ShowWindow();
            s.Do(a);
        }
        var visibility = Enum.GetValues<DeviceVisibility>()
            .Select(v => new TrayMenuItem(v.Label(), () => s.Do(() => { s.Settings.Visibility = v; s.ApplyNetwork(); }), Checked: s.Settings.Visibility == v))
            .ToList();
        var paused = s.AllPaused;
        TrayMenuItem[] items =
        [
            new(L.T("Hopdrop"), Enabled: false, Bold: true),
            new(s.Subtitle, Enabled: false),
            TrayMenuItem.Separator,
            new(L.T("Add Files…") + "\tCtrl+O", () => { ShowWindow(); s.ChooseFiles(); }),
            new(L.T("Paste from Clipboard"), () => { ShowWindow(); s.Paste(); }),
            new(L.T("Receive with code…"), () => Show(() => { s.Flipped = false; s.Open(Lane.Me); s.MeTab = 0; })),
            TrayMenuItem.Separator,
            new(L.T("Who can see this PC"), Submenu: visibility),
            new(paused ? L.T("Resume All Transfers") : L.T("Pause All Transfers"), () => s.Do(() => s.SetAllPaused(!paused)), Enabled: s.CanPauseAll),
            TrayMenuItem.Separator,
            new(L.T("Settings…") + "\tCtrl+,", () => Show(() => s.Flipped = true)),
            new(L.T("Check for Updates…"), () => Show(() => { s.SettingsTab = 5; s.Flipped = true; s.CheckForUpdates(manual: true); })),
            TrayMenuItem.Separator,
            new(L.T("Quit Hopdrop"), () => _ = QuitAsync()),
        ];
        _tray.ShowMenu(items, x, y, s.Theme.Dark);
    }

    /// <summary>Stops the core and exits; with <paramref name="restart"/>, opens Hopdrop again right after.</summary>
    public async Task QuitAsync(bool restart = false)
    {
        if (_quitting) return;
        _quitting = true;
        _tray?.Dispose();
        _tray = null;
        AppWindow.Hide();
        try { await _model.StopAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
        catch { }
        Notifications.Unregister();
        if (restart && Environment.ProcessPath is { } exe)
        {
            // Let the new process be the one instance instead of handing over to this one.
            Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().UnregisterKey();
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }); }
            catch (Exception e) { Log.Write($"restart: {e.Message}"); }
        }
        Application.Current.Exit();
    }

    private void OnNotification(string action)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            switch (action)
            {
                case "review":
                    ShowWindow();
                    _s.Do(() => { _s.Flipped = false; if (_s.Knock is not null) _s.Lane = Lane.Incoming; });
                    break;
                case "decline":
                    _s.Do(_s.Decline);
                    break;
                default:
                    ShowWindow();
                    break;
            }
        });
    }

    private double _sizedFor;

    /// <summary>The design's 1200 × 704 window, at least 1040 × 640, centered.</summary>
    private void SizeForScale(double scale)
    {
        if (Math.Abs(scale - _sizedFor) < 0.01) return;
        _sizedFor = scale;
        AppWindow.Resize(new SizeInt32((int)(1200 * scale), (int)(704 * scale)));
        if (AppWindow.Presenter is OverlappedPresenter op)
        {
            op.PreferredMinimumWidth = (int)(1040 * scale);
            op.PreferredMinimumHeight = (int)(640 * scale);
        }
        CenterOnScreen();
    }

    private double DisplayScale()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var monitor = Microsoft.UI.Win32Interop.GetMonitorFromDisplayId(area.DisplayId);
        return GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : GetDpiForWindow(Platform.Hwnd) / 96.0;
    }

    [System.Runtime.InteropServices.DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);

    private void CenterOnScreen()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = AppWindow.Size;
        AppWindow.Move(new PointInt32(area.X + Math.Max(0, (area.Width - size.Width) / 2), area.Y + Math.Max(0, (area.Height - size.Height) / 2)));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);
}
