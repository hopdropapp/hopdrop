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
    /// <summary>The Transparency slider is held: the page waits, as rebuilding it would drop the slider mid-drag.</summary>
    private bool _holding;
    /// <summary>Focus to give the Transparency slider when the page is rebuilt under it.</summary>
    private FocusState _transFocus = FocusState.Unfocused;

    private static readonly (string Label, string Icon)[] Tabs =
    [
        // As on macOS: paired devices get their own tab, third, after Appearance.
        (L.T("General"), Icons.SecGeneral), (L.T("Appearance"), Icons.SecAppearance), (L.T("Devices"), Icons.SecDevices),
        (L.T("Network"), Icons.SecNetwork), (L.T("Transfer"), Icons.SecTransfer), (L.T("About"), Icons.SecAbout),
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
        // Transparency changes the theme, and the theme rebuilds the page. The
        // rest of the window shows each step; the page catches up on release.
        if (_holding) return;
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
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, on ? L.T("Selected") : "");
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
            0 => $"{_s.Settings.Language}|{_s.Settings.SaveTo}|{string.Join(",", _s.Settings.Folders.Select(f => f.Path))}|{_s.Settings.StartWithWindows}{_s.Settings.ExplorerMenu}",
            1 => $"{_s.Settings.Appearance}|{_s.Settings.Material}|{_s.SystemDark}|{_s.SystemTransparency}",
            2 => $"{_s.Settings.AutoAcceptPaired}|{string.Join(",", _s.PairedList.Select(d => d.Id + d.Name))}",
            3 => $"{_s.Settings.Reach}{_s.Settings.RelayFallback}{string.Join(",", _s.Settings.RelayUrls)}|{_s.Settings.BypassVpn}{_s.Settings.PortMapping}{_s.Settings.LocalSend}",
            4 => $"{_s.Settings.Congestion}{_s.Settings.CircuitBreaker}",
            _ => $"{_s.Demo}|{_s.Model.Status}|{_s.Update}|{(int)(_s.UpdateProgress * 100)}|{_s.Settings.AutoUpdate}|{_s.UpdateNote}",
        };
        _page.Render(sig, _ =>
        {
            var col = new StackPanel { Width = 640, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
            switch (_s.SettingsTab)
            {
                case 0: General(col, th); break;
                case 1: Appearance(col, th); break;
                case 2: Devices(col, th); break;
                case 3: Network(col, th); break;
                case 4: Transfer(col, th); break;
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

    /// <summary>Saves the pick and offers to restart in it: the language is read once, at launch.</summary>
    private void PickLanguage(string? code)
    {
        var st = _s.Settings;
        if (code == st.Language) return;
        _s.Do(() =>
        {
            st.Language = code;
            st.Save();
            _s.Confirm = new Confirmation.Relaunch(L.NameOf(code));
        });
    }

    private void General(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        // Language.
        var langLabel = Ui.Text(st.LanguageName, 13, th.Text, FontWeights.SemiBold);
        var chev = Ui.Icon(Icons.Chevron, 14, th.Text, 2.2);
        chev.Opacity = 0.6;
        var lg = Ui.Spread(langLabel, chev, 7);
        var ls = new Surface { Width = 200, Height = 32, Padding = new Thickness(th.Pill ? 14 : 10, 0, 10, 0), Content = lg };
        ls.Look(Math.Min(th.Ctrl, 16), th.Card, th.SoftBtnBorder, th.BtnShadow);
        var langBtn = Ui.Bare(ls, () => { }, L.F("Language: %@", st.LanguageName), st.LanguageName);
        Ui.Hover(langBtn, ls, th.Card, th.Soft, lift: true);
        var langList = new StackPanel();
        Flyout? lf = null;
        langList.Children.Add(Menus.Item(th, L.T("Follow System"), st.Language is null, () => { lf?.Hide(); PickLanguage(null); }));
        langList.Children.Add(Ui.Divider(th));
        foreach (var (code, name) in L.Languages)
            langList.Children.Add(Menus.Item(th, name, st.Language == code, () => { lf?.Hide(); PickLanguage(code); }));
        lf = Menus.Flyout(Menus.Card(th, langList, 220, 320));
        langBtn.Flyout = lf;

        // Save received to.
        var recent = st.Folders;
        var def = st.DefaultFolder;
        var items = new List<(string, string, bool, Action, SavedFolder?)>
        {
            (L.F("Last used (%@)", recent.FirstOrDefault()?.Label ?? L.T("Downloads")), L.T("The folder you saved to last time"), st.SaveTo is null, () => { st.SaveTo = null; st.Save(); }, null),
        };
        foreach (var f in recent)
            items.Add((f.Label, f.Path, st.SaveTo == f.Path, () => { st.SaveTo = f.Path; st.Save(); },
                recent.Count == 1 && f.Path == SavedFolder.Downloads.Path ? null : f));
        var folder = Menus.FolderPicker(_s, th, st.SaveTo is null ? L.T("Last used") : def.Label,
            st.SaveTo is null ? L.F("Last used · now %@", def.Path) : def.Path,
            st.SaveTo is null ? L.T("Save received files to the last used folder") : L.F("Save received files to %@", def.Label), 200, items, _s.ChooseDefaultFolder);

        col.Children.Add(Group(th,
            Row(th, L.T("Language"), st.Language is null ? L.T("Uses the Windows language, or English if it isn’t listed") : L.T("Ignores the Windows setting"), langBtn),
            Row(th, L.T("Save received to"), st.SaveTo is null ? L.T("Starts where you saved last time") : L.T("Always starts here"), folder)));

        col.Children.Add(H(th, L.T("On this PC")));
        col.Children.Add(Group(th,
            Row(th, L.T("Start with Windows"), L.T("Ready to receive after you sign in"),
                Toggle(th, st.StartWithWindows, L.T("Start with Windows"), v => { st.StartWithWindows = v; st.Save(); Platform.SetStartWithWindows(v); })),
            Row(th, L.T("Send with Hopdrop in File Explorer"), L.T("Right-click any file or folder"),
                Toggle(th, st.ExplorerMenu, L.T("Send with Hopdrop in File Explorer"), v => { st.ExplorerMenu = v; st.Save(); ShellIntegration.Apply(v); }))));
    }

    // ---- devices ----

    /// <summary>Everything this PC is paired with: auto-accept, forgetting one, pairing another.</summary>
    private void Devices(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        col.Children.Add(Group(th,
            Row(th, L.T("Auto-accept paired devices"), L.T("Others always ask first"),
                Toggle(th, st.AutoAcceptPaired, L.T("Auto-accept paired devices"), v => { st.AutoAcceptPaired = v; st.Save(); }))));

        var pair = Ui.Btn(th, L.T("Pair a device…"), () => _s.Do(() => { _s.Flipped = false; _s.Open(Lane.Invite); _s.InvTab = 0; }), Ui.Kind.Small);
        pair.VerticalAlignment = VerticalAlignment.Bottom;
        col.Children.Add(Ui.Spread(H(th, L.T("Paired devices")), pair));

        var paired = _s.PairedList;
        if (paired.Count == 0)
        {
            col.Children.Add(Note(th, L.T("None yet. Pair with a code from Someone far away, or by accepting a device nearby.")));
        }
        else
        {
            var rows = new List<UIElement>();
            foreach (var d in paired)
            {
                var id = d.Id;
                var name = d.Name;
                rows.Add(Row(th, d.Name, d.Kind,
                    Ui.Btn(th, L.T("Forget"), () => _s.Do(() => _s.Confirm = new Confirmation.ForgetDevice(id, name)), Ui.Kind.Small)));
            }
            col.Children.Add(Group(th, [.. rows]));
        }
        var note = Note(th, L.T("Paired devices can always send to you, even while you’re hidden."));
        note.Margin = new Thickness(4, 4, 4, 0);
        col.Children.Add(note);
    }

    // ---- appearance ----

    private void Appearance(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var reduce = !_s.SystemTransparency;
        var glassOff = st.Material != SurfaceMaterial.Glass || reduce;
        var tText = Ui.Text($"{(int)st.GlassTransparency}%", 11.5, th.Muted);
        tText.Width = 52;
        tText.TextAlignment = TextAlignment.Right;
        var bText = Ui.Text(L.F("%lld px", (int)st.GlassBlur), 11.5, th.Muted);
        bText.Width = 52;
        bText.TextAlignment = TextAlignment.Right;
        Slider? trans = null;
        trans = Ui.Range(th, 0, 100, st.GlassTransparency, v =>
        {
            st.GlassTransparency = v;
            tText.Text = $"{(int)v}%";
            st.Save();
            // Arrow keys rebuild the page at once: the new slider takes over the focus.
            _transFocus = trans!.FocusState;
            _s.RefreshTheme();
            _s.Touch();
        }, 200, L.T("Transparency"), !glassOff);
        trans.AddHandler(PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => _holding = true), true);
        void Let()
        {
            if (!_holding) return;
            _holding = false;
            _s.Touch();
        }
        trans.AddHandler(PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Let()), true);
        trans.AddHandler(PointerCaptureLostEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Let()), true);
        if (_transFocus != FocusState.Unfocused)
        {
            var focus = _transFocus;
            _transFocus = FocusState.Unfocused;
            trans.Loaded += (_, _) => trans.Focus(focus == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic);
        }
        var blur = Ui.Range(th, 0, 40, st.GlassBlur, v => { st.GlassBlur = v; bText.Text = L.F("%lld px", (int)v); st.Save(); }, 200, L.T("Blur"), !glassOff);
        var tRow = Row(th, L.T("Transparency"), L.T("How much shows through"), Ui.HStack(10, trans, tText));
        var bRow = Row(th, L.T("Blur"), L.T("How soft the background gets"), Ui.HStack(10, blur, bText));
        if (glassOff) { tRow.Opacity = 0.45; bRow.Opacity = 0.45; }
        col.Children.Add(Group(th,
            Row(th, L.T("Appearance"), st.Appearance == AppearanceChoice.Auto ? L.T(_s.SystemDark ? "Follows Windows (now dark)" : "Follows Windows (now light)") : L.T("Ignores the Windows setting"),
                Ui.Seg(th, [L.T("Auto"), L.T("Light"), L.T("Dark")], (int)st.Appearance, i => _s.SetLook(appearance: (AppearanceChoice)i), 246, L.T("Appearance"))),
            Row(th, L.T("Material"), reduce ? L.T("Solid while Transparency effects is off") : st.Material == SurfaceMaterial.Glass ? L.T("Mica window, Acrylic pop-outs") : L.T("Opaque surfaces"),
                Ui.Seg(th, [L.T("Solid"), L.T("Glass")], reduce ? 0 : (int)st.Material, i => _s.Do(() =>
                {
                    st.Material = (SurfaceMaterial)i;
                    st.Save();
                    _s.RefreshTheme();
                    MaterialChanged?.Invoke();
                }), 246, L.T("Material"), reduce)),
            tRow, bRow));

        col.Children.Add(H(th, L.T("Style")));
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
        col.Children.Add(Note(th, L.T("Every style has a light and a dark version. A style changes shapes, type, the stage and what your files ride on, not only colors.")));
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
        var b = Ui.Bare(s, () => _s.SetLook(style: style), L.F("Style: %@", m.Name), m.Tagline);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (!sel) Ui.Hover(b, s, Ui.Tint(th, th.Card, 0.05));
        Ui.SpringHover(b, s, 1.03f, 0.98f);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetItemStatus(b, sel ? L.T("Selected") : "");
        return b;
    }

    // ---- network ----

    private void Network(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var reach = new StackPanel { Spacing = 10, Padding = new Thickness(12) };
        reach.Children.Add(Ui.Text(L.T("Reach"), 13, th.Text, FontWeights.SemiBold));
        foreach (var (mode, label, desc) in new[]
                 {
                     (ReachMode.Everywhere, L.T("Everywhere"), L.T("Nearby and over the internet")),
                     (ReachMode.LocalOnly, L.T("This network only"), L.T("Same local network, nothing over the internet")),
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
            Row(th, L.T("Relay servers"), st.RelayUrls.Count == 0 ? L.T("n0’s free public relays") : L.T("Yours. Each device uses the closest one."), RelayField(th, lan)),
            Row(th, L.T("Relay fallback"), L.T("Send data through the relay when there’s no direct path"),
                Toggle(th, st.RelayFallback, L.T("Relay fallback"), v => { st.RelayFallback = v; _s.ApplyNetwork(); }, lan)),
            Row(th, L.T("Bypass VPN / TUN"), L.T("Use the physical network"),
                Toggle(th, st.BypassVpn, L.T("Bypass VPN / TUN"), v => { st.BypassVpn = v; _s.ApplyNetwork(); })),
            Row(th, L.T("UPnP / NAT-PMP"), L.T("Open a port on your router"),
                Toggle(th, st.PortMapping, L.T("UPnP / NAT-PMP"), v => { st.PortMapping = v; _s.ApplyNetwork(); })),
            Row(th, L.T("LocalSend compatibility"), L.T("See LocalSend apps nearby"),
                Toggle(th, st.LocalSend, L.T("LocalSend compatibility"), v => { st.LocalSend = v; _s.ApplyNetwork(); }))));
        col.Children.Add(Note(th, L.T("No servers to run, ours or yours. Devices find each other with mDNS and the public Mainline DHT. The relay tells each device its public address and helps punch through NATs; with Relay fallback off, it never carries your files.")));
    }

    /// <summary>
    /// Relay addresses: empty for n0's, or URLs of your own separated by commas or spaces,
    /// taken on Enter or when you leave the field.
    /// </summary>
    private FrameworkElement RelayField(Theme th, bool disabled)
    {
        var st = _s.Settings;
        var draft = string.Join(", ", st.RelayUrls);
        var field = Ui.Field(th, L.T("n0 public relays"), draft, v => draft = v, name: L.T("Relay servers"));
        field.Width = 246;
        field.IsEnabled = !disabled;
        void Commit()
        {
            var urls = draft.Split((char[])[',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
            if (urls.SequenceEqual(st.RelayUrls)) return;
            if (urls.Count == 0)
            {
                _s.Do(() => { st.RelayUrls = []; _s.ApplyNetwork(); _s.Say(L.T("Back to n0’s public relays")); });
                return;
            }
            var bad = urls.FirstOrDefault(u => !Uri.TryCreate(u, UriKind.Absolute, out var x) || x.Scheme is not ("https" or "http") || x.Host.Length == 0);
            if (bad is not null)
            {
                _s.Do(() => _s.Say(L.F("%@ isn’t a relay address. It starts with https://", bad)));
                return;
            }
            _s.Do(() => { st.RelayUrls = urls; _s.ApplyNetwork(); _s.Say(L.F("Using %lld relays of your own", urls.Count)); });
        }
        field.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; Commit(); } };
        field.LostFocus += (_, _) => Commit();
        return field;
    }

    // ---- transfer ----

    private void Transfer(StackPanel col, Theme th)
    {
        var st = _s.Settings;
        var brutal = st.Congestion == CongestionControl.Brutal;
        var head = Ui.Text("BRUTAL", 10.5, th.Muted, FontWeights.ExtraBold);
        head.CharacterSpacing = 100;
        var limit = st.UploadLimit >= 100 ? L.T("measured on start") : $"{(int)(st.UploadLimit * 8)} Mbps";
        var target = Ui.HStack(6, head, Ui.Text(L.T("Target"), 13, th.Text), Ui.Text(limit, 13, th.Text, FontWeights.Bold),
            Ui.Small(th, st.UploadLimit >= 100 ? L.T("· set an upload limit to fix it") : L.T("· the upload limit")));
        target.VerticalAlignment = VerticalAlignment.Center;
        var breaker = Ui.Spread(
            Ui.HStack(6, Ui.Text(L.T("Circuit breaker"), 13, th.Text), Ui.Small(th, L.T("Back to BBR above 20% loss"))),
            Toggle(th, st.CircuitBreaker, L.T("Circuit breaker"), v => { st.CircuitBreaker = v; _s.ApplyNetwork(); }, !brutal));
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
        var slider = Ui.Range(th, 10, 100, st.UploadLimit, v => { st.UploadLimit = v; upl.Text = st.UploadText; _s.ApplyNetwork(); }, 200, L.T("Upload limit"));
        col.Children.Add(Group(th,
            Row(th, L.T("Congestion control"), st.Congestion.Summary(),
                Ui.Seg(th, ["BBR", "Cubic", "Brutal"], (int)st.Congestion, i => _s.Do(() => { st.Congestion = (CongestionControl)i; _s.ApplyNetwork(); }), 246, L.T("Congestion control"))),
            sub,
            Row(th, L.T("Upload limit"), L.T("Leave room for everything else"), Ui.HStack(10, slider, upl))));
    }

    // ---- about ----

    private void About(StackPanel col, Theme th)
    {
        var next = _s.NewRelease?.Version ?? "";
        // As on macOS: one row says where updates stand, with the action beside it.
        var headline = _s.Update switch
        {
            UpdateState.Checking => L.T("Checking for updates…"),
            UpdateState.Available => L.F("Hopdrop %@ is available", next),
            UpdateState.Downloading => L.F("Downloading Hopdrop %@ · %lld%%", next, (int)(_s.UpdateProgress * 100)),
            UpdateState.Ready => L.F("Hopdrop %@ is ready to install", next),
            UpdateState.Installing => L.F("Installing Hopdrop %@…", next),
            _ => _s.UpdateNote ?? L.T("Check for updates"),
        };
        var action = _s.Update switch
        {
            UpdateState.Idle or UpdateState.Checking => Ui.Btn(th, L.T("Check Now"), () => _s.Do(() => _s.CheckForUpdates(manual: true)), Ui.Kind.Small,
                enabled: _s.Update == UpdateState.Idle),
            UpdateState.Available or UpdateState.Downloading => Ui.Btn(th, L.T("Update"), () => _s.Do(_s.InstallUpdate), Ui.Kind.SmallPrimary,
                enabled: _s.Update == UpdateState.Available),
            _ => Ui.Btn(th, L.T("Restart to Update"), () => _s.Do(_s.InstallUpdate), Ui.Kind.SmallPrimary,
                enabled: _s.Update == UpdateState.Ready),
        };
        var whatsNew = _s.Update is UpdateState.Available or UpdateState.Ready && _s.NewRelease is { } r
            ? Ui.Btn(th, L.T("What’s New"), () => Platform.OpenUrl(r.Page), Ui.Kind.Small)
            : null;
        var top = Ui.Stack(6, Ui.Center(Ui.Logo(th, 72)), Ui.Center(Ui.Display(th, L.T("Hopdrop"), 24, 18)),
            Ui.Center(Ui.Small(th, L.F("Version %@ · Windows 10 or later", Updater.Current))));
        top.Padding = new Thickness(0, 8, 0, 14);
        col.Children.Add(top);
        // Updates ask for administrator rights each time, so they are never installed unasked:
        // automatic ones are found and downloaded, then wait for a click.
        var auto = Row(th, L.T("Check for updates automatically"), L.T("Downloads new versions, then waits for you to restart"),
            Toggle(th, _s.Settings.AutoUpdate, L.T("Check for updates automatically"), _s.SetAutoUpdate, disabled: !Updater.Installed));
        if (!Updater.Installed) auto.Opacity = 0.45;
        col.Children.Add(Group(th, Row(th, headline, null, Ui.HStack(6, whatsNew, action)), auto));
        col.Children.Add(Group(th,
            Row(th, L.T("Website"), "hopdropapp.github.io", Ui.Btn(th, L.T("Open"), () => Platform.OpenUrl("https://hopdropapp.github.io"), Ui.Kind.Small)),
            Row(th, L.T("Source code"), "github.com/hopdropapp/hopdrop", Ui.Btn(th, L.T("Open"), () => Platform.OpenUrl("https://github.com/hopdropapp/hopdrop"), Ui.Kind.Small)),
            Row(th, L.T("License"), L.T("MIT or Apache-2.0, at your option"), null),
            Row(th, L.T("Support development"), L.T("Sponsor on GitHub"), Ui.Btn(th, L.T("Sponsor"), () => Platform.OpenUrl("https://github.com/sponsors/0xnoahzhu"), Ui.Kind.Small))));

#if DEBUG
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
#endif
    }

    private static string Short(string? id) => id is null ? L.T("…") : id.Length > 12 ? id[..6] + L.T("…") + id[^4..] : id;
}
