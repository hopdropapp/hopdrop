using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>
/// The front's title bar: logo, the search field that also takes codes,
/// who can see this PC, and the ⋯ menu. The window's caption buttons sit in
/// the 146 px kept free on the right.
/// </summary>
public sealed class HeaderView : Grid
{
    public const double CaptionReserve = 146;

    private readonly Store _s;
    private readonly Region _left = new();
    private readonly Region _right = new();
    private readonly Grid _searchBox = new() { MaxWidth = 400, Height = 32 };
    private readonly TextBox _search;
    private bool _clearing;
    private readonly Popup _cmdPopup = new() { IsLightDismissEnabled = false, ShouldConstrainToRootBounds = false };
    private readonly Region _cmdList = new();
    private readonly Region _searchLook = new();
    private readonly TextBlock _kbd;
    private readonly Border _kbdTag = new();
    /// <summary>
    /// The field's placeholder, drawn here: the TextBox's own can't trim, and
    /// in a narrow window it ran under the Ctrl+K tag.
    /// </summary>
    private readonly TextBlock _prompt = new()
    {
        FontSize = 13,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(37, 0, 60, 0),
        IsHitTestVisible = false,
    };
    private DispatcherTimerLike? _blur;

    /// <summary>The interactive parts, kept clickable inside the drag region.</summary>
    public List<FrameworkElement> Passthrough { get; } = [];

    public HeaderView(Store s)
    {
        _s = s;
        Height = 48;
        Padding = new Thickness(14, 0, 0, 0);
        ColumnSpacing = 16;
        // The search field takes up to 400 px in the middle, the sides share
        // what's left (see FitField): in a narrow window the field gives way
        // instead of the right side running under the caption buttons.
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(400) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var watching = false;
        Loaded += (_, _) =>
        {
            if (!watching) XamlRoot.Changed += (_, _) => FitField();
            watching = true;
            FitField();
        };
        Children.Add(_left);
        _left.VerticalAlignment = VerticalAlignment.Center;

        _search = new TextBox
        {
            Height = 32,
            MinHeight = 32,
            Padding = new Thickness(36, 6, 60, 0),
            FontSize = 13,
            IsSpellCheckEnabled = false,
            BorderThickness = new Thickness(1),
        };
        AutomationProperties.SetName(_search, L.T("Send to a device, or type a pickup code"));
        _search.TextChanged += (_, _) =>
        {
            _kbdTag.Visibility = _search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            _prompt.Visibility = _kbdTag.Visibility;
            // Typing opens the list; emptying the field after a command
            // mustn't open it again.
            var typed = !_clearing;
            _clearing = false;
            _s.Do(() => { _s.Query = _search.Text; if (typed) _s.CmdOpen = true; });
        };
        // Windows focuses the field whenever the window comes to the front, so
        // focus alone mustn't open the list: a click in it, Ctrl+K or typing does.
        _search.GotFocus += (_, _) => _blur?.Stop();
        _search.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) =>
        {
            _blur?.Stop();
            if (!_s.CmdOpen) _s.Do(() => { _s.CmdOpen = true; _s.CmdIndex = 0; });
        }), true);
        _search.LostFocus += (_, _) =>
        {
            _blur ??= new DispatcherTimerLike(TimeSpan.FromMilliseconds(150), () => { _blur!.Stop(); _s.Do(() => _s.CmdOpen = false); });
            _blur.Start();
        };
        _search.PreviewKeyDown += OnSearchKey;
        _kbd = Ui.Text("Ctrl+K", 10.5, null, FontWeights.SemiBold);
        _kbdTag.Child = _kbd;
        _kbdTag.Padding = new Thickness(6, 2, 6, 2);
        _kbdTag.HorizontalAlignment = HorizontalAlignment.Right;
        _kbdTag.VerticalAlignment = VerticalAlignment.Center;
        _kbdTag.Margin = new Thickness(0, 0, 10, 0);
        _kbdTag.IsHitTestVisible = false;
        _searchBox.Children.Add(_search);
        _searchBox.Children.Add(_searchLook);
        _searchBox.Children.Add(_prompt);
        _searchBox.Children.Add(_kbdTag);
        _searchBox.Children.Add(_cmdPopup);
        _cmdPopup.Child = _cmdList;
        _cmdPopup.VerticalOffset = 46;
        Grid.SetColumn(_searchBox, 1);
        Children.Add(_searchBox);
        Passthrough.Add(_searchBox);

        Grid.SetColumn(_right, 2);
        _right.HorizontalAlignment = HorizontalAlignment.Right;
        _right.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(_right);
    }

    public void FocusSearch()
    {
        _search.Focus(FocusState.Keyboard);
        _search.SelectAll();
        _s.Do(() => { _s.CmdOpen = true; _s.CmdIndex = 0; });
    }

    private void OnSearchKey(object sender, KeyRoutedEventArgs e)
    {
        switch (e.Key)
        {
            case VirtualKey.Down:
                e.Handled = true;
                _s.Do(() => _s.MoveCommand(1));
                break;
            case VirtualKey.Up:
                e.Handled = true;
                _s.Do(() => _s.MoveCommand(-1));
                break;
            case VirtualKey.Enter:
                e.Handled = true;
                _s.Do(() => _s.RunCommand());
                ClearSearch();
                Unfocus();
                break;
            case VirtualKey.Escape:
                e.Handled = true;
                _s.Do(_s.CloseCommand);
                ClearSearch();
                Unfocus();
                break;
        }
    }

    /// <summary>Empties the field without opening the list again.</summary>
    private void ClearSearch()
    {
        if (_search.Text.Length == 0) return;
        _clearing = true;
        _search.Text = "";
    }

    private void Unfocus()
    {
        // Move focus off the field so its list closes.
        if (XamlRoot?.Content is Control root) root.Focus(FocusState.Programmatic);
        else _searchLook.Focus(FocusState.Programmatic);
    }

    public void Render()
    {
        var th = _s.Theme;
        Background = Ui.Brush(th.Glass ? Microsoft.UI.Colors.Transparent : th.Win);

        _left.Render($"{th.GetHashCode()}|{_s.Subtitle}", _ =>
        {
            // macOS: the name over the status line, the two left-aligned.
            var title = Ui.Text(L.T("Hopdrop"), 14.5, th.Text, FontWeights.SemiBold);
            var sub = Ui.Small(th, _s.Subtitle);
            var lines = Ui.Stack(1, title, sub);
            lines.VerticalAlignment = VerticalAlignment.Center;
            var logo = Ui.Logo(th, 24);
            logo.VerticalAlignment = VerticalAlignment.Center;
            var row = Ui.HStack(10, logo, lines);
            ToolTipService.SetToolTip(row, _s.Subtitle);
            return row;
        });

        _searchLook.Render($"{th.GetHashCode()}", _ =>
        {
            Ui.StyleField(th, _search);
            _search.CornerRadius = new CornerRadius(th.Pill ? 16 : Math.Min(th.Ctrl, 6));
            _prompt.Text = L.F("%@ to a device, or type a pickup code…", th.Verb);
            _prompt.Foreground = Ui.Brush(th.Muted);
            _kbd.Foreground = Ui.Brush(th.Muted);
            _kbdTag.Background = Ui.Brush(th.Track);
            _kbdTag.CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 5));
            var icon = Ui.Icon(Icons.Search, 16, th.Muted, 2.2);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(12, 0, 0, 0);
            return icon;
        });
        _searchLook.IsHitTestVisible = false;
        if (!_s.CmdOpen && _search.Text.Length > 0 && FocusManager.GetFocusedElement(XamlRoot) != _search) ClearSearch();

        // The suggestions under the field.
        var results = _s.CmdOpen ? _s.CommandResults : [];
        _cmdPopup.IsOpen = _s.CmdOpen && results.Count > 0 && !_s.Flipped;
        if (_cmdPopup.IsOpen)
        {
            _cmdList.Width = _searchBox.ActualWidth;
            _cmdList.Render($"{th.GetHashCode()}|{_s.CmdIndex}|{string.Join("|", results.Select(r => r.Label + r.Detail))}", _ =>
            {
                var list = new StackPanel { Spacing = 2 };
                foreach (var r in results)
                {
                    var on = r.Index == _s.CmdIndex;
                    var color = r.Kind switch { "CODE" => th.C2, "SEND" => th.C1, _ => th.Muted };
                    var dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.Brush(color), VerticalAlignment = VerticalAlignment.Center };
                    var text = Ui.Stack(1, Ui.Text(r.Label, 13, th.Text, FontWeights.SemiBold), Ui.Small(th, r.Detail));
                    var kind = new Border
                    {
                        Padding = new Thickness(6, 2, 6, 2),
                        CornerRadius = new CornerRadius(4),
                        Background = Ui.Brush(th.Track),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = Ui.Text(L.T(r.Kind), 9.5, th.Muted, FontWeights.Black),
                    };
                    ((TextBlock)kind.Child).CharacterSpacing = 80;
                    var g = new Grid { ColumnSpacing = 10, Padding = new Thickness(10, 7, 10, 7) };
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.Children.Add(dot);
                    Grid.SetColumn(text, 1);
                    g.Children.Add(text);
                    Grid.SetColumn(kind, 2);
                    g.Children.Add(kind);
                    // macOS: the accent at 24 % (dark) or 14 % (light), not the soft fill.
                    var selBrush = Ui.Brush(th.Accent.WithAlpha(th.Dark ? 0.24 : 0.14));
                    var border = new Border { CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 10)), Background = on ? selBrush : Ui.Clear, Child = g };
                    // Runs on press, before the field loses focus and closes the list.
                    border.PointerPressed += (_, e) =>
                    {
                        e.Handled = true;
                        _blur?.Stop();
                        _s.Do(() => _s.RunCommand(r.Index));
                        ClearSearch();
                        Unfocus();
                    };
                    // Hovering a row selects it, as on macOS.
                    border.PointerEntered += (_, _) => { if (_s.CmdIndex != r.Index) _s.Do(() => _s.CmdIndex = r.Index); };
                    AutomationProperties.SetName(border, r.Label);
                    list.Children.Add(border);
                }
                var card = new Surface { Padding = new Thickness(6), Content = list };
                card.Look(Math.Min(th.Radius, 16), Ui.CardFill(th, popover: true), th.SoftCardBorder,
                    [new Shadow(0, 18, 40, 0, Color.FromArgb(51, 0, 0, 0), false)]);
                return card;
            });
        }

        _right.Render($"{th.GetHashCode()}|{_s.Settings.Visibility}|{th.Dark}|{_s.ShownLane == Lane.History}", _ => Right(th));
        FitField();
    }

    /// <summary>
    /// Narrows the search field so both sides keep room for the wider of
    /// them, the field staying centred. Worked out from the window's width:
    /// the header's own would hold on to the field's last width.
    /// </summary>
    private void FitField()
    {
        if (XamlRoot is null) return;
        var room = new Windows.Foundation.Size(double.PositiveInfinity, Height);
        _left.Measure(room);
        _right.Measure(room);
        var side = Math.Ceiling(Math.Max(_left.DesiredSize.Width, _right.DesiredSize.Width));
        var free = XamlRoot.Size.Width - Padding.Left - Padding.Right - 2 * ColumnSpacing;
        var field = Math.Floor(Math.Clamp(free - 2 * side, 0, 400));
        if (ColumnDefinitions[1].Width.Value != field) ColumnDefinitions[1].Width = new GridLength(field);
    }

    private UIElement Right(Theme th)
    {
        var row = Ui.HStack(8);
        Passthrough.RemoveAll(e => e != _searchBox);

        // Who can see this PC.
        var vis = _s.Settings.Visibility;
        Color DotColor(DeviceVisibility v) => v switch { DeviceVisibility.Hidden => th.Muted, DeviceVisibility.MyDevices => th.C2, _ => th.OkFg };
        var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = Ui.Brush(DotColor(vis)), VerticalAlignment = VerticalAlignment.Center };
        var label = Ui.Text(vis.Label(), 12.5, th.Text, FontWeights.SemiBold);
        // As wide as the widest label, so it never changes width.
        var chip = new Surface { Width = 162, Height = 32, Padding = new Thickness(14, 0, 14, 0), Content = Ui.HStack(7, dot, label) };
        chip.Look(Math.Min(th.Ctrl, 16), Ui.CardFill(th), th.BtnBorder, th.BtnShadow);
        // As with ⋯: the pills open from an anchor reaching 6 px past the button's left edge,
        // and those 6 px sit inside the menu, so a pill growing on hover isn't clipped there.
        const double pillRoom = 6;
        var visAnchor = new Border { Margin = new Thickness(-pillRoom, 0, 0, 0), IsHitTestVisible = false };
        Flyout? visFly = null;
        var visBtn = Ui.Bare(chip, () => visFly?.ShowAt(visAnchor), L.F("Who can see this PC: %@", vis.Label()), L.T("Who can see this PC"));
        Ui.Hover(visBtn, chip, Ui.Tint(th, th.Card));
        Ui.Press(visBtn, chip);
        visBtn.Margin = new Thickness(0, 0, 4, 0);
        // macOS: the pills' left edges line up with the button's; wider ones run on to the right.
        var pills = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var v in Enum.GetValues<DeviceVisibility>())
        {
            var sel = v == vis;
            var pdot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.Brush(sel ? th.OnAccent : DotColor(v)), VerticalAlignment = VerticalAlignment.Center };
            var mark = Ui.Text(L.T("✓"), 11, sel ? th.OnAccent : th.Ink, FontWeights.Bold);
            mark.Opacity = sel ? 1 : 0;
            var g = new Grid { ColumnSpacing = 8 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(pdot);
            var pl = Ui.Text(v.Label(), 13, sel ? th.OnAccent : th.Text, FontWeights.SemiBold);
            Grid.SetColumn(pl, 1);
            g.Children.Add(pl);
            Grid.SetColumn(mark, 2);
            g.Children.Add(mark);
            var pill = new Surface { Width = 180, Height = 34, Padding = new Thickness(14, 0, 12, 0), Content = g };
            pill.Look(Math.Min(th.Ctrl, 17), sel ? th.Accent : th.Card, th.SoftBtnBorder,
                [.. th.BtnShadow.Where(x => x.Blur == 0 && !x.Inset), new Shadow(0, 8, 20, 0, Color.FromArgb(41, 0, 0, 0), false)]);
            var pb = Ui.Bare(pill, () =>
            {
                visFly?.Hide();
                _s.Do(() => { _s.Settings.Visibility = v; _s.ApplyNetwork(); });
            }, v.Label(), v.Summary());
            if (!sel) Ui.Hover(pb, pill, Ui.Tint(th, th.Card));
            Ui.SpringHover(pb, pill, 1.03f, 0.97f);
            AutomationProperties.SetItemStatus(pb, sel ? L.T("Selected") : "");
            pills.Children.Add(pb);
        }
        visFly = Menus.Flyout(new Border { Padding = new Thickness(pillRoom, 6, 16, 24), Child = pills }, FlyoutPlacementMode.BottomEdgeAlignedLeft);
        visFly.Opening += (_, _) => _s.Do(() => { _s.VisOpen = true; _s.MoreOpen = false; _s.CmdOpen = false; });
        visFly.Closed += (_, _) => _s.Do(() => _s.VisOpen = false);
        row.Children.Add(new Grid { Children = { visAnchor, visBtn } });
        Passthrough.Add(visBtn);

        // ⋯: light or dark, history, settings.
        var dark = th.Dark;
        var moreOn = _s.ShownLane == Lane.History;
        var moreIcon = Ui.Icon(Icons.More, 18, moreOn ? th.OnAccent : th.Text, 3.2);
        var spin = new RotateTransform { CenterX = 9, CenterY = 9 };
        moreIcon.RenderTransform = spin;
        var moreSurface = new Surface { Width = 36, Height = 36, Content = Ui.Center(moreIcon) };
        moreSurface.Look(Math.Min(th.Ctrl, 18), moreOn ? Ui.Brush(th.Accent) : Ui.CardFill(th), th.BtnBorder, th.BtnShadow);
        // The menu opens from an anchor that reaches past the ⋯ button by the room its
        // buttons need on the right to grow on hover; that room then sits in the menu, so
        // they still line up with ⋯ instead of being clipped at the menu's edge.
        const double room = 6;
        var moreAnchor = new Border { Margin = new Thickness(0, 0, -room, 0), IsHitTestVisible = false };
        Flyout? moreFly = null;
        var more = Ui.Bare(moreSurface, () => moreFly?.ShowAt(moreAnchor), L.T("More: history, settings, appearance"), L.T("More"));
        Ui.SpringHover(more, moreSurface, 1.08f, 0.96f);
        var drops = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        void Drop(string labelText, string kbd, string icon, double width, Action run, bool on = false)
        {
            var tag = new Border
            {
                Padding = new Thickness(10, 4, 10, 4),
                CornerRadius = new CornerRadius(th.Pill ? 12 : th.Ctrl),
                Background = Ui.Brush(th.Text),
                VerticalAlignment = VerticalAlignment.Center,
                Child = Ui.HStack(8, Ui.Text(labelText, 12, th.Win.Opaque(), FontWeights.SemiBold), Ui.Text(kbd, 12, th.Win.Opaque().WithAlpha(0.6), FontWeights.Medium)),
                Opacity = 0,
                IsHitTestVisible = false,
            };
            var b = Ui.IconBtn(th, icon, () => { moreFly?.Hide(); _s.Do(run); }, labelText, null, 36, width, on);
            ToolTipService.SetToolTip(b, null);
            var r = Ui.HStack(8, tag, b);
            r.HorizontalAlignment = HorizontalAlignment.Right;
            b.PointerEntered += (_, _) => tag.Opacity = 1;
            b.PointerExited += (_, _) => tag.Opacity = 0;
            // The tag is a hover hint: opening the menu focuses the first button, which mustn't show it.
            b.GotFocus += (_, _) => { if (b.FocusState == FocusState.Keyboard) tag.Opacity = 1; };
            b.LostFocus += (_, _) => tag.Opacity = 0;
            drops.Children.Add(r);
        }
        Drop(dark ? L.T("Light mode") : L.T("Dark mode"), "Ctrl+Shift+L", dark ? Icons.Sun : Icons.Moon, 1.9,
            () => _s.SetLook(appearance: dark ? AppearanceChoice.Light : AppearanceChoice.Dark));
        Drop(L.T("History"), "Ctrl+H", Icons.History, 1.9, () => _s.Open(Lane.History), moreOn);
        Drop(L.T("Settings"), "Ctrl+,", Icons.Gear, 1.8, () => { _s.MoreOpen = false; _s.Flipped = true; });
        moreFly = Menus.Flyout(new Border { Padding = new Thickness(16, 6, room, 24), Child = drops }, FlyoutPlacementMode.BottomEdgeAlignedRight);
        moreFly.Opening += (_, _) => { spin.Angle = 90; _s.Do(() => { _s.MoreOpen = true; _s.VisOpen = false; _s.CmdOpen = false; }); };
        moreFly.Closed += (_, _) => { spin.Angle = 0; _s.Do(() => _s.MoreOpen = false); };
        row.Children.Add(new Grid { Children = { moreAnchor, more } });
        Passthrough.Add(more);
        MoreButton = more;

        row.Children.Add(new Border { Width = CaptionReserve });
        return row;
    }

    /// <summary>Where the look wipe starts.</summary>
    public FrameworkElement? MoreButton { get; private set; }
}

/// <summary>The back's title bar: Settings, and the way home.</summary>
public sealed class BackHeaderView : Grid
{
    private readonly Store _s;
    private readonly Region _content = new();
    public List<FrameworkElement> Passthrough { get; } = [];

    public BackHeaderView(Store s)
    {
        _s = s;
        Height = 48;
        Padding = new Thickness(14, 0, 0, 0);
        Children.Add(_content);
    }

    public void Render()
    {
        var th = _s.Theme;
        Background = Ui.Brush(th.Glass ? Microsoft.UI.Colors.Transparent : th.Win);
        _content.Render($"{th.GetHashCode()}", _ =>
        {
            Passthrough.Clear();
            var title = Ui.Display(th, L.T("Settings"), 16, 13);
            ToolTipService.SetToolTip(title, L.T("Transfers keep going while you’re here"));
            var left = Ui.HStack(12, Ui.Logo(th, 24), title);
            left.VerticalAlignment = VerticalAlignment.Center;
            var back = Ui.IconBtn(th, Icons.Home, () => _s.Do(() => _s.Flipped = false), L.T("Back to Hopdrop"), L.T("Back · Esc"));
            Passthrough.Add(back);
            var right = Ui.HStack(0, back, new Border { Width = HeaderView.CaptionReserve });
            right.VerticalAlignment = VerticalAlignment.Center;
            return Ui.Spread(left, right);
        });
    }
}
