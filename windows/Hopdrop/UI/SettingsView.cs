using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>Settings live on the back of the window: tabs on top, one column of groups.</summary>
public sealed class SettingsView : Grid
{
    private readonly Store _s;
    private readonly Region _tabs = new();
    private readonly Region _page = new();
    private readonly ScrollViewer _scroll;

    private static readonly (string Label, string Icon)[] Tabs =
    [
        ("General", Icons.SecGeneral), ("Appearance", Icons.SecAppearance), ("Network", Icons.SecNetwork),
        ("Transfer", Icons.SecTransfer), ("About", Icons.SecAbout),
    ];

    public SettingsView(Store s)
    {
        _s = s;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Children.Add(_tabs);
        _scroll = new ScrollViewer { Content = _page, Padding = new Thickness(0, 18, 0, 26), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(_scroll, 1);
        Children.Add(_scroll);
    }

    public void Render()
    {
        var th = _s.Theme;
        Background = Ui.Brush(th.Field);
        _tabs.Render($"{th.GetHashCode()}|{_s.SettingsTab}", _ =>
        {
            var row = Ui.HStack(6);
            row.HorizontalAlignment = HorizontalAlignment.Center;
            for (int i = 0; i < Tabs.Length; i++)
            {
                var on = i == _s.SettingsTab;
                var (label, icon) = Tabs[i];
                var col = Ui.Stack(3, Ui.Center(Ui.Icon(icon, 18, on ? th.SoftText : th.Muted, 1.7)), Ui.Center(Ui.Text(label, 11.5, on ? th.SoftText : th.Muted, on ? FontWeights.SemiBold : FontWeights.Normal)));
                col.VerticalAlignment = VerticalAlignment.Center;
                var idx = i;
                var b = Ui.Row(new Grid { Width = 76, Height = 50, Children = { col } }, () => { Sound.Play(Cue.Tap); _s.Do(() => _s.SettingsTab = idx); },
                    on ? th.Soft : Ui.Tint(th, th.Field, 0.06), Math.Min(th.Ctrl, 10), label, on ? th.Soft : null);
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, on ? "Selected" : "");
                row.Children.Add(b);
            }
            return new Border
            {
                Padding = new Thickness(0, 8, 0, 8),
                Background = Ui.Brush(th.Glass ? Microsoft.UI.Colors.Transparent : th.Card),
                BorderBrush = Ui.Brush(th.Line),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = row,
            };
        });
        var sig = $"{th.GetHashCode()}|{_s.SettingsTab}|" + _s.SettingsTab switch
        {
            0 => $"{_s.Settings.Sounds}|{_s.Settings.Language}|{_s.Settings.SaveTo}|{string.Join(",", _s.Settings.Folders.Select(f => f.Path))}|{_s.Settings.StartWithWindows}{_s.Settings.ExplorerMenu}{_s.Settings.AutoAcceptMine}{_s.Settings.TrayIcon}|{string.Join(",", _s.PairedList.Select(d => d.Id))}",
            1 => $"{_s.Settings.Appearance}|{_s.Settings.Material}|{_s.SystemDark}|{_s.SystemTransparency}",
            2 => $"{_s.Settings.Reach}{_s.Settings.RelayFallback}{_s.Settings.BypassVpn}{_s.Settings.PortMapping}{_s.Settings.LocalSend}",
            3 => $"{_s.Settings.Congestion}{_s.Settings.CircuitBreaker}",
            _ => $"{_s.Demo}|{_s.Model.Status}",
        };
        _page.Render(sig, _ =>
        {
            var col = new StackPanel { Width = 640, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
            switch (_s.SettingsTab)
            {
                case 0: General(col, th); break;
                case 1: Appearance(col, th); break;
                case 2: Network(col, th); break;
                case 3: Transfer(col, th); break;
                default: About(col, th); break;
            }
            return col;
        });
    }

    // ---- pieces ----

    private static Surface Group(Theme th, params UIElement[] rows)
    {
        var st = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) st.Children.Add(new Border { Height = 1, Background = Ui.Brush(th.Line) });
            st.Children.Add(rows[i]);
        }
        var s = new Surface { Content = st };
        s.Look(Math.Min(th.Radius, 14), Ui.CardFill(th), th.SoftCardBorder);
        return s;
    }

    private static Grid Row(Theme th, string title, string? sub, UIElement? control, double minHeight = 52)
    {
        var text = Ui.Stack(2, Ui.Text(title, 13, th.Text), sub is null ? null : Ui.Small(th, sub));
        text.VerticalAlignment = VerticalAlignment.Center;
        var g = Ui.Spread(text, control, 10);
        g.Padding = new Thickness(12, 8, 12, 8);
        g.MinHeight = minHeight;
        if (control is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
        return g;
    }

    private static TextBlock H(Theme th, string text)
    {
        var t = Ui.Display(th, text, 16, 13);
        t.Height = 20;
        t.VerticalAlignment = VerticalAlignment.Bottom;
        t.Margin = new Thickness(2, 12, 2, 0);
        return t;
    }

    private static TextBlock Note(Theme th, string text)
    {
        var t = Ui.Small(th, text, wrap: true);
        t.Margin = new Thickness(4, 0, 4, 0);
        return t;
    }

    private Button Toggle(Theme th, bool on, string name, Action<bool> set, bool disabled = false) =>
        Ui.Switch(th, on, () => _s.Do(() => set(!on)), name, disabled);

    // ---- general ----

    private void General(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        // Language.
        var langLabel = Ui.Text(st.LanguageName, 13, th.Text, FontWeights.SemiBold);
        var chev = Ui.Icon(Icons.Chevron, 14, th.Text, 2.2);
        chev.Opacity = 0.6;
        var lg = Ui.Spread(langLabel, chev, 7);
        var ls = new Surface { Width = 170, Height = 32, Padding = new Thickness(th.Pill ? 14 : 10, 0, 10, 0), Content = lg };
        ls.Look(Math.Min(th.Ctrl, 16), th.Card, th.SoftBtnBorder, th.BtnShadow);
        var langBtn = Ui.Bare(ls, () => { }, $"Language: {st.LanguageName}", st.LanguageName);
        Ui.Hover(langBtn, ls, th.Card, th.Soft, lift: true);
        var langList = new StackPanel();
        Flyout? lf = null;
        langList.Children.Add(Menus.Item(th, "Follow System", st.Language is null, () => { lf?.Hide(); _s.Do(() => { st.Language = null; st.Save(); }); }));
        langList.Children.Add(Ui.Divider(th));
        foreach (var (code, name) in Languages.All)
            langList.Children.Add(Menus.Item(th, name, st.Language == code, () => { lf?.Hide(); _s.Do(() => { st.Language = code; st.Save(); }); }));
        lf = Menus.Flyout(Menus.Card(th, langList, 220, 320));
        langBtn.Flyout = lf;

        // Save received to.
        var recent = st.Folders;
        var def = st.DefaultFolder;
        var items = new List<(string, string, bool, Action, SavedFolder?)>
        {
            ($"Last used ({recent.FirstOrDefault()?.Label ?? "Downloads"})", "The folder you saved to last time", st.SaveTo is null, () => { st.SaveTo = null; st.Save(); }, null),
        };
        foreach (var f in recent)
            items.Add((f.Label, f.Path, st.SaveTo == f.Path, () => { st.SaveTo = f.Path; st.Save(); },
                recent.Count == 1 && f.Path == SavedFolder.Downloads.Path ? null : f));
        var folder = Menus.FolderPicker(_s, th, st.SaveTo is null ? "Last used" : def.Label,
            st.SaveTo is null ? $"Last used · now {def.Path}" : def.Path,
            $"Save received files to {(st.SaveTo is null ? "the last used folder" : def.Label)}", 140, items, _s.ChooseDefaultFolder);

        col.Children.Add(Group(th,
            Row(th, "Language", st.Language is null ? "Uses the Windows language, or English if it isn’t listed" : "Ignores the Windows setting", langBtn),
            Row(th, "Save received to", st.SaveTo is null ? "Starts where you saved last time" : "Always starts here", folder)));

        col.Children.Add(H(th, "On this PC"));
        col.Children.Add(Group(th,
            Row(th, "Start with Windows", "Ready to receive after you sign in",
                Toggle(th, st.StartWithWindows, "Start with Windows", v => { st.StartWithWindows = v; st.Save(); Platform.SetStartWithWindows(v); })),
            Row(th, "Show in the system tray", "Quick drop and progress from the taskbar corner",
                Toggle(th, st.TrayIcon, "Show in the system tray", v => { st.TrayIcon = v; st.Save(); TrayChanged?.Invoke(); })),
            Row(th, "Send with Hopdrop in File Explorer", "Right-click any file or folder",
                Toggle(th, st.ExplorerMenu, "Send with Hopdrop in File Explorer", v => { st.ExplorerMenu = v; st.Save(); ShellIntegration.Apply(v); })),
            Row(th, "Auto-accept my devices", "Others always ask first",
                Toggle(th, st.AutoAcceptMine, "Auto-accept my devices", v => { st.AutoAcceptMine = v; st.Save(); }))));

        // Sound.
        var vol = Ui.Text($"{(int)st.SoundVolume}%", 11.5, th.Muted);
        vol.Width = 52;
        vol.TextAlignment = TextAlignment.Right;
        var volume = Ui.Range(th, 0, 100, st.SoundVolume, v => { st.SoundVolume = v; vol.Text = $"{(int)v}%"; Sound.Volume = v / 100; st.Save(); }, 200, "Sound volume",
            st.Sounds != SoundLevel.Off);
        volume.PointerCaptureLost += (_, _) => Sound.Play(Cue.Land, preview: true);
        var cues = new (Cue Cue, string Label)[]
        {
            (Cue.Send, "Send"), (Cue.Accept, "Accept"), (Cue.Land, "Landed"), (Cue.Received, "Received"),
            (Cue.Knock, "Knock"), (Cue.Paired, "Paired"), (Cue.Fail, "Declined"), (Cue.Tap, "Click"),
            (Cue.Pocket, "Pocket"), (Cue.Flip, "Flip"), (Cue.Copy, "Copy"), (Cue.Wipe, "New look"),
        };
        var chips = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 100, ItemHeight = 34 };
        foreach (var (cue, label) in cues)
        {
            var b = Ui.Btn(th, "▶ " + label, () => Sound.Play(cue, preview: true), Ui.Kind.Small, tip: Sound.IsKey(cue) ? "Key moment" : "Everything only");
            b.Margin = new Thickness(0, 0, 6, 6);
            chips.Children.Add(b);
        }
        chips.Margin = new Thickness(12, 4, 12, 6);
        col.Children.Add(H(th, "Sound"));
        col.Children.Add(Group(th,
            Row(th, "Sounds", st.Sounds switch
            {
                SoundLevel.Off => "Silent",
                SoundLevel.KeyMoments => "Transfers starting and landing, knocks, pairing",
                _ => "Key moments, plus clicks, the pocket and the flip",
            }, Ui.Seg(th, ["Off", "Key moments", "Everything"], (int)st.Sounds, i => _s.Do(() =>
            {
                st.Sounds = (SoundLevel)i;
                Sound.Level = st.Sounds;
                st.Save();
                if (i > 0) Sound.Play(Cue.Land, preview: true);
            }), 300, "Sounds")),
            Row(th, "Volume", "Under the system volume", Ui.HStack(10, volume, vol)),
            Ui.Stack(4, Note(th, $"Each style has its own voice. Now: {th.Name}. Try one:"), chips)));

        // Paired devices.
        var paired = _s.PairedList;
        col.Children.Add(H(th, "My devices"));
        if (paired.Count == 0)
        {
            col.Children.Add(Note(th, "No paired devices yet. Pair with a code from “Someone far away” on the orbit."));
            return;
        }
        var rows = new List<UIElement>();
        foreach (var d in paired)
        {
            var icon = new Surface { Width = 32, Height = 32, Content = Ui.Center(Ui.Icon(Icons.Of(d.Icon), 18, th.BubIcon, 1.8)) };
            icon.Look(th.BubbleCorner * 32 / 60, th.Bub, th.BubBorder, null, th.BubbleShape);
            var number = _s.SafetyNumberFor(d.Id);
            var text = Ui.Stack(2, Ui.Text(d.Name, 13, th.Text), Ui.Small(th, d.Kind + (number is null ? "" : $" · safety number {number}")));
            text.VerticalAlignment = VerticalAlignment.Center;
            var left = Ui.HStack(10, icon, text);
            var forget = Ui.Btn(th, "Forget", () => _s.Do(() => _s.Confirm = new Confirmation.ForgetDevice(d.Id, d.Name)), Ui.Kind.Small);
            var g = Ui.Spread(left, forget, 10);
            g.Padding = new Thickness(12, 8, 12, 8);
            rows.Add(g);
        }
        col.Children.Add(Group(th, [.. rows]));
        col.Children.Add(Note(th, "Paired devices can reach this PC from anywhere and skip the safety-number check. Compare the number with theirs if you’re unsure."));
    }

    /// <summary>Raised when the tray icon is turned on or off.</summary>
    public event Action? TrayChanged;

    // ---- appearance ----

    private void Appearance(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var reduce = !_s.SystemTransparency;
        var glassOff = st.Material != SurfaceMaterial.Glass || reduce;
        var tText = Ui.Text($"{(int)st.GlassTransparency}%", 11.5, th.Muted);
        tText.Width = 52;
        tText.TextAlignment = TextAlignment.Right;
        var bText = Ui.Text($"{(int)st.GlassBlur} px", 11.5, th.Muted);
        bText.Width = 52;
        bText.TextAlignment = TextAlignment.Right;
        var trans = Ui.Range(th, 0, 100, st.GlassTransparency, v =>
        {
            st.GlassTransparency = v;
            tText.Text = $"{(int)v}%";
            st.Save();
            _s.RefreshTheme();
            _s.Touch();
        }, 200, "Transparency", !glassOff);
        var blur = Ui.Range(th, 0, 40, st.GlassBlur, v => { st.GlassBlur = v; bText.Text = $"{(int)v} px"; st.Save(); }, 200, "Blur", !glassOff);
        var tRow = Row(th, "Transparency", "How much shows through", Ui.HStack(10, trans, tText));
        var bRow = Row(th, "Blur", "How soft the background gets", Ui.HStack(10, blur, bText));
        if (glassOff) { tRow.Opacity = 0.45; bRow.Opacity = 0.45; }
        col.Children.Add(Group(th,
            Row(th, "Appearance", st.Appearance == AppearanceChoice.Auto ? $"Follows Windows (now {(_s.SystemDark ? "dark" : "light")})" : "Ignores the Windows setting",
                Ui.Seg(th, ["Auto", "Light", "Dark"], (int)st.Appearance, i => _s.SetLook(appearance: (AppearanceChoice)i), 246, "Appearance")),
            Row(th, "Material", reduce ? "Solid while Transparency effects is off" : st.Material == SurfaceMaterial.Glass ? "Mica window, Acrylic pop-outs" : "Opaque surfaces",
                Ui.Seg(th, ["Solid", "Glass"], reduce ? 0 : (int)st.Material, i => _s.Do(() =>
                {
                    st.Material = (SurfaceMaterial)i;
                    st.Save();
                    _s.RefreshTheme();
                    MaterialChanged?.Invoke();
                }), 246, "Material", reduce)),
            tRow, bRow));

        col.Children.Add(H(th, "Style"));
        var grid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (int c = 0; c < 3; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var styles = Enum.GetValues<ThemeStyle>();
        for (int i = 0; i < styles.Length; i++)
        {
            if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var card = StyleCard(th, styles[i]);
            Grid.SetColumn(card, i % 3);
            Grid.SetRow(card, i / 3);
            grid.Children.Add(card);
        }
        col.Children.Add(grid);
        col.Children.Add(Note(th, "Every style has a light and a dark version. A style changes shapes, type, the stage and what your files ride on, not only colors."));
    }

    /// <summary>Raised when Solid or Glass changes, so the window can swap its backdrop.</summary>
    public event Action? MaterialChanged;

    private FrameworkElement StyleCard(Theme th, ThemeStyle style)
    {
        var m = new Theme(style, th.Dark, th.Glass ? SurfaceMaterial.Glass : SurfaceMaterial.Solid, _s.Settings.GlassTransparency);
        var sel = style == th.Style;
        var preview = new Grid { Height = 48, CornerRadius = new CornerRadius(8) };
        var paper = new CanvasControl { IsHitTestVisible = false };
        paper.Draw += (s, e) => StagePaper.Draw(e.DrawingSession, m, (float)s.ActualWidth, (float)s.ActualHeight);
        preview.Children.Add(paper);
        var arc = new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = Shapes.Path("M24 34 Q60 -2 96 22"),
            Stroke = Ui.Brush(m.Arc),
            StrokeThickness = m.ArcWidth,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeDashCap = PenLineCap.Round,
            IsHitTestVisible = false,
        };
        if (m.ArcDash.Length > 0)
        {
            var dc = new DoubleCollection();
            foreach (var d in m.ArcDash) dc.Add(Math.Max(d, 0.01) / m.ArcWidth);
            arc.StrokeDashArray = dc;
        }
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(arc);
        Surface Bub(bool far)
        {
            var b = new Surface { Width = 24, Height = 24 };
            var border = far && m.BubFarBorder is { } fb ? fb : m.BubBorder;
            b.Look(m.BubbleCorner * 24 / 60, m.Bub, border with { Width = Math.Max(1, Math.Round(border.Width * 0.6)) },
                m.BubShadow.Select(x => x with { X = Math.Round(x.X / 2), Y = Math.Round(x.Y / 2), Blur = Math.Round(x.Blur / 2), Spread = Math.Round(x.Spread / 2) }).ToArray(), m.BubbleShape);
            return b;
        }
        canvas.Children.Add(Ui.At(Bub(false), 12, 20));
        var b2 = Bub(true);
        canvas.Children.Add(b2);
        preview.SizeChanged += (_, e) => Canvas.SetLeft(b2, e.NewSize.Width - 36);
        Canvas.SetTop(b2, 10);
        canvas.Children.Add(Ui.At(Ui.Glyph(m, 16), 52, 4));
        preview.Children.Add(canvas);
        var name = Ui.Display(m, m.Name, 15, 12.5, th.Text);
        name.Height = 20;
        name.Margin = new Thickness(2, 4, 2, 0);
        var tag = Ui.Text(m.Tagline, 11, th.Muted, wrap: true);
        tag.Height = 28;
        tag.MaxLines = 2;
        tag.TextTrimming = TextTrimming.CharacterEllipsis;
        tag.VerticalAlignment = VerticalAlignment.Top;
        tag.Margin = new Thickness(2, 0, 2, 0);
        var col = Ui.Stack(0, preview, name, tag);
        var s = new Surface { Padding = new Thickness(6, 6, 6, 8), Content = col };
        s.Look(Math.Min(th.Radius, 12), Ui.CardFill(th), new Stroke(2, false, sel ? th.Accent : th.Line));
        var b = Ui.Bare(s, () => _s.SetLook(style: style), $"Style: {m.Name}", m.Tagline);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (!sel) Ui.Hover(b, s, Ui.Tint(th, th.Card, 0.05));
        Ui.SpringHover(b, s, 1.03f, 0.98f);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, sel ? "Selected" : "");
        return b;
    }

    // ---- network ----

    private void Network(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var reach = new StackPanel { Spacing = 10, Padding = new Thickness(12) };
        reach.Children.Add(Ui.Text("Reach", 13, th.Text, FontWeights.SemiBold));
        foreach (var (mode, label, desc) in new[]
                 {
                     (ReachMode.Everywhere, "Everywhere", "Nearby and over the internet"),
                     (ReachMode.LocalOnly, "This network only", "Same Wi-Fi or LAN, nothing online"),
                 })
        {
            var rb = new RadioButton
            {
                GroupName = "reach",
                IsChecked = st.Reach == mode,
                Content = Ui.Stack(0, Ui.Text(label, 13, th.Text), Ui.Small(th, desc)),
                MinWidth = 0,
            };
            foreach (var key in new[] { "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStroke", "RadioButtonOuterEllipseCheckedStrokePointerOver" })
                Ui.Res(rb.Resources, key, Ui.Brush(th.Accent));
            rb.Checked += (_, _) => { if (st.Reach != mode) _s.Do(() => { st.Reach = mode; _s.ApplyNetwork(); }); };
            reach.Children.Add(rb);
        }
        var lan = st.Reach == ReachMode.LocalOnly;
        col.Children.Add(Group(th,
            reach,
            Row(th, "Public relay fallback", "n0’s free relay, only if direct fails",
                Toggle(th, st.RelayFallback, "Public relay fallback", v => { st.RelayFallback = v; _s.ApplyNetwork(); }, lan)),
            Row(th, "Bypass VPN / TUN", "Use the physical network",
                Toggle(th, st.BypassVpn, "Bypass VPN / TUN", v => { st.BypassVpn = v; _s.ApplyNetwork(); })),
            Row(th, "UPnP / NAT-PMP", "Open a port on your router",
                Toggle(th, st.PortMapping, "UPnP / NAT-PMP", v => { st.PortMapping = v; _s.ApplyNetwork(); })),
            Row(th, "LocalSend compatibility", "See LocalSend apps nearby",
                Toggle(th, st.LocalSend, "LocalSend compatibility", v => { st.LocalSend = v; _s.ApplyNetwork(); }))));
        col.Children.Add(Note(th, "No servers to run, ours or yours. Discovery uses mDNS and the public Mainline DHT, NAT checks use public STUN, and the only relays are n0’s free public ones."));
    }

    // ---- transfer ----

    private void Transfer(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var brutal = st.Congestion == CongestionControl.Brutal;
        var head = Ui.Text("BRUTAL", 10.5, th.Muted, FontWeights.ExtraBold);
        head.CharacterSpacing = 100;
        var limit = st.UploadLimit >= 100 ? "measured on start" : $"{(int)(st.UploadLimit * 8)} Mbps";
        var target = Ui.HStack(6, head, Ui.Text("Target", 13, th.Text), Ui.Text(limit, 13, th.Text, FontWeights.Bold),
            Ui.Small(th, st.UploadLimit >= 100 ? "· set an upload limit to fix it" : "· the upload limit"));
        target.VerticalAlignment = VerticalAlignment.Center;
        var breaker = Ui.Spread(
            Ui.HStack(6, Ui.Text("Circuit breaker", 13, th.Text), Ui.Small(th, "Back to BBR above 20% loss")),
            Toggle(th, st.CircuitBreaker, "Circuit breaker", v => { st.CircuitBreaker = v; _s.ApplyNetwork(); }, !brutal));
        var sub = new StackPanel
        {
            Spacing = 4,
            Padding = new Thickness(24, 8, 12, 10),
            Background = Ui.Brush(th.Field),
            Opacity = brutal ? 1 : 0.45,
            IsHitTestVisible = brutal,
            Children = { new Grid { MinHeight = 28, Children = { target } }, breaker },
        };
        var upl = Ui.Text(st.UploadText, 11.5, th.Muted);
        upl.Width = 52;
        upl.TextAlignment = TextAlignment.Right;
        var slider = Ui.Range(th, 10, 100, st.UploadLimit, v => { st.UploadLimit = v; upl.Text = st.UploadText; _s.ApplyNetwork(); }, 200, "Upload limit");
        col.Children.Add(Group(th,
            Row(th, "Congestion control", st.Congestion.Summary(),
                Ui.Seg(th, ["BBR", "Cubic", "Brutal"], (int)st.Congestion, i => _s.Do(() => { st.Congestion = (CongestionControl)i; _s.ApplyNetwork(); }), 246, "Congestion control")),
            sub,
            Row(th, "Upload limit", "Leave room for everything else", Ui.HStack(10, slider, upl))));
    }

    // ---- about ----

    private void About(StackPanel col, Theme th)
    {
        var top = Ui.Stack(6, Ui.Center(Ui.Logo(th, 72)), Ui.Center(Ui.Display(th, "Hopdrop", 24, 18)),
            Ui.Center(Ui.Small(th, $"Version {typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.1.0"} · Windows 10 or later")),
            Ui.Center(Ui.Btn(th, "Check for updates", () => _s.Say("You’re up to date"))));
        top.Padding = new Thickness(0, 8, 0, 14);
        col.Children.Add(top);
        col.Children.Add(Group(th,
            Row(th, "Website", "hopdropapp.github.io", Ui.Btn(th, "Open", () => Platform.OpenUrl("https://hopdropapp.github.io"), Ui.Kind.Small)),
            Row(th, "Source code", "github.com/hopdropapp/hopdrop", Ui.Btn(th, "Open", () => Platform.OpenUrl("https://github.com/hopdropapp/hopdrop"), Ui.Kind.Small)),
            Row(th, "License", "MIT or Apache-2.0, at your option", null),
            Row(th, "Support development", "Sponsor on GitHub", Ui.Btn(th, "Sponsor", () => Platform.OpenUrl("https://github.com/sponsors/0xnoahzhu"), Ui.Kind.Small))));

        col.Children.Add(H(th, "Developer"));
        var status = _s.Demo ? "Plays the design’s scenario: made-up devices and transfers"
            : _s.Model.Status switch
            {
                AppModel.State.Running => $"Live · this PC is {Short(_s.Model.NodeId)}",
                AppModel.State.Starting => "Live · starting the core…",
                _ => $"Live · the core didn’t start: {_s.Model.Failure}",
            };
        col.Children.Add(Group(th,
            Row(th, "Design demo", status, Ui.Switch(th, _s.Demo, () => _s.SetDemo(!_s.Demo), "Design demo"))));
    }

    private static string Short(string? id) => id is null ? "…" : id.Length > 12 ? id[..6] + "…" + id[^4..] : id;
}
