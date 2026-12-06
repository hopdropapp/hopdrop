using System.Numerics;
using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>
/// The dock: fixed to the window, never flips. The pocket, the shelf of
/// earlier batches, and everything in flight.
/// </summary>
public sealed class DockView : Grid
{
    private readonly Store _s;
    private readonly Region _left = new();
    private readonly Region _chips = new();
    private int _nudge;

    public DockView(Store s)
    {
        _s = s;
        Height = 92;
        Padding = new Thickness(16, 12, 16, 12);
        ColumnSpacing = 16;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Children.Add(_left);
        Grid.SetColumn(_chips, 1);
        Children.Add(_chips);
        _left.VerticalAlignment = VerticalAlignment.Center;
        _chips.VerticalAlignment = VerticalAlignment.Center;

        // Files dropped on the dock go into the pocket.
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = DataPackageOperation.Copy;
                e.DragUIOverride.Caption = L.T("Put in pocket");
            }
        };
        Drop += async (_, e) =>
        {
            if (!e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var items = await e.DataView.GetStorageItemsAsync();
            _s.AddFiles(items.Select(i => i.Path).Where(p => p.Length > 0).ToList());
        };
    }

    /// <summary>The shelf's "all" tile, which the shelf grows out of.</summary>
    public FrameworkElement? MoreTile { get; private set; }

    public void Render()
    {
        var th = _s.Theme;
        Background = Ui.Brush(th.Glass ? Microsoft.UI.Colors.Transparent : th.Win);
        BorderBrush = Ui.Brush(th.Line);
        BorderThickness = new Thickness(0, 1, 0, 0);

        var p = _s.Pocket;
        var pocketSig = p is null ? "none" : $"{p.Id}|{p.Name}|{p.Meta}|{string.Join(",", p.SentTo)}|{string.Join(",", p.Exts)}";
        var shelfSig = string.Join(";", _s.Shelf.Select(b => $"{b.Id}{b.SentTo.Count}"));
        _left.Render($"{th.GetHashCode()}|{pocketSig}|{shelfSig}|{_s.ShelfOpen}", _ => Left(th));
        if (_s.Nudge != _nudge)
        {
            _nudge = _s.Nudge;
            Wiggle(_left);
        }

        var flights = _s.Flights.ToList();
        _chips.Render($"{th.GetHashCode()}|{string.Join(",", flights.Select(f => f.Id + f.Done + (f.Asking > 0) + f.Failure))}|{(_s.ShownLane == Lane.Detail && !_s.Flipped ? _s.DetailId : "")}", r => Chips(r, th, flights));
    }

    private UIElement Left(Theme th)
    {
        var row = Ui.HStack(8);
        row.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(_s.Pocket is { } p ? Pocket(th, p) : EmptyPocket(th));
        foreach (var b in _s.Shelf.Take(3)) row.Children.Add(ShelfTile(th, b));
        if (_s.Shelf.Count > 0)
        {
            var label = _s.Shelf.Count > 3 ? L.F("+%lld", _s.Shelf.Count - 3) : "⋯";
            var sub = _s.Shelf.Count > 3 ? L.T("more") : L.T("all");
            var content = Ui.Stack(0, Ui.Center(Ui.Text(label, 15, th.Text, FontWeights.ExtraBold, th.DisplayFont)), Ui.Center(Ui.Text(sub, 10.5, th.Muted, FontWeights.Bold)));
            content.VerticalAlignment = VerticalAlignment.Center;
            var s = new Surface { Width = 50, Height = 64, Content = content };
            s.Look(Math.Min(th.Radius, 14), th.Card, _s.ShelfOpen ? new Stroke(2, false, th.Accent) : new Stroke(1, false, th.Line));
            var aria = L.F("Show all %lld batches on the shelf", _s.Shelf.Count);
            var more = Ui.Bare(s, () => { Sound.Play(Cue.Tap); _s.Do(() => { _s.ShelfOpen = !_s.ShelfOpen; _s.TextOpen = false; }); }, aria, aria);
            Ui.Hover(more, s, Ui.Tint(th, th.Card));
            row.Children.Add(more);
            MoreTile = more;
        }
        return row;
    }

    private FrameworkElement Pocket(Theme th, Batch p)
    {
        var g = new Grid { ColumnSpacing = 12, Padding = new Thickness(8, 0, 10, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(p.IsText ? NoteIcon(th, p.Ext(0)) : Fan(th, p));
        var sent = p.SentTo;
        var to = sent.Count > 0
            ? "→ " + string.Join(", ", sent.Take(2).Select(_s.NameOf)) + (sent.Count > 2 ? $" +{sent.Count - 2}" : "")
            : L.F("Click bubbles to %@", th.VerbLower);
        var name = Ui.Display(th, p.Name, 15, 13);
        ToolTipService.SetToolTip(name, p.Text ?? p.Name);
        var text = Ui.Stack(1, name, Ui.Small(th, p.Meta), Ui.Text(to, 11.5, sent.Count > 0 ? th.OkFg : th.Ink, FontWeights.SemiBold));
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        var add = Ui.Btn(th, "+", () => _s.ChooseFiles(), Ui.Kind.Small, tip: p.IsText ? L.T("Edit or start new text") : L.T("Add files"));
        var fresh = Ui.Btn(th, L.T("New"), () => _s.Do(_s.EmptyPocket), Ui.Kind.Small, tip: L.T("Start a new batch"));
        add.HorizontalAlignment = fresh.HorizontalAlignment = HorizontalAlignment.Stretch;
        var btns = Ui.Stack(6, add, fresh);
        btns.Width = 52;
        btns.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(btns, 2);
        g.Children.Add(btns);
        var s = new Surface { Width = 290, Height = 64, Content = g };
        s.Look(th.Radius, Ui.CardFill(th), th.SoftCardBorder, th.BtnShadow);
        Draggable(s, "pocket");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(s,
            sent.Count > 0 ? L.F("%@, %@, sent to %lld. Drag onto a device", p.Name, p.Meta, sent.Count) : L.F("%@, %@. Drag onto a device", p.Name, p.Meta));
        return Removable(th, s, () => _s.Confirm = new Confirmation.PocketItem(p.Name), L.F("Remove %@ from your pocket", p.Name), L.T("Remove from pocket"));
    }

    private static Button PocketBtn(Theme th, string label, string tip, Action run)
    {
        var b = new Border
        {
            MinWidth = 40,
            Height = 24,
            Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 12)),
            BorderBrush = Ui.Brush(th.Line),
            BorderThickness = new Thickness(1),
            Background = Ui.Brush(th.Field),
            Child = Ui.Center(Ui.Text(label, 12, th.Text, FontWeights.Bold)),
        };
        var btn = Ui.Bare(b, run, tip, tip);
        btn.PointerEntered += (_, _) => b.Background = Ui.Brush(th.Soft);
        btn.PointerExited += (_, _) => b.Background = Ui.Brush(th.Field);
        return btn;
    }

    /// <summary>Three file cards fanned out, labelled with the batch's file types.</summary>
    private static FrameworkElement Fan(Theme th, Batch p)
    {
        var c = new Canvas { Width = 58, Height = 52 };
        Border Card(double x, double y, double angle, Color bg, Color fg, string label, bool line)
        {
            var b = new Border
            {
                Width = 30,
                Height = 38,
                CornerRadius = new CornerRadius(5),
                Background = Ui.Brush(bg),
                BorderBrush = line ? Ui.Brush(th.Line) : null,
                BorderThickness = new Thickness(line ? 1 : 0),
                Padding = new Thickness(0, 0, 0, 4),
                Child = new TextBlock { Text = label, FontSize = 8.5, FontWeight = FontWeights.ExtraBold, Foreground = Ui.Brush(fg), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom },
                RenderTransform = new RotateTransform { Angle = angle, CenterX = 15, CenterY = 19 },
            };
            b.Shadow = new ThemeShadow();
            b.Translation = new Vector3(0, 0, 2);
            return Ui.At(b, x, y);
        }
        // One card per file type (up to three), fanned like the macOS pocket.
        var exts = p.Exts.Where(e => e.Length > 0).Take(3).ToList();
        if (exts.Count == 0) exts.Add("FILE");
        (Color Bg, Color Fg, bool Line)[] looks = [(th.C1.Opaque(), Microsoft.UI.Colors.White, false), (th.C2.Opaque(), th.C2Text, false), (th.Card.Opaque(), th.Text, true)];
        var n = exts.Count;
        for (int i = 0; i < n; i++)
        {
            // Spread around the middle: one card stands straight, three fan out.
            var k = n == 1 ? 1 : n == 2 ? (i == 0 ? 0.5 : 1.5) : i;
            var (bg, fg, line) = looks[i];
            c.Children.Add(Card(14 + (k - 1) * 11, 6 + Math.Abs(k - 1) * 2, (k - 1) * 11, bg, fg, exts[i], line));
        }
        c.VerticalAlignment = VerticalAlignment.Center;
        return c;
    }

    private static FrameworkElement NoteIcon(Theme th, string label) => new Border
    {
        Width = 44,
        Height = 48,
        Margin = new Thickness(6, 0, 0, 0),
        CornerRadius = new CornerRadius(8),
        Background = Ui.Brush(th.C2.Opaque()),
        RenderTransform = new RotateTransform { Angle = -4, CenterX = 22, CenterY = 24 },
        VerticalAlignment = VerticalAlignment.Center,
        Child = Ui.Center(Ui.Text(label, 15, th.C2Text, FontWeights.ExtraBold, th.DisplayFont)),
    };

    private FrameworkElement EmptyPocket(Theme th)
    {
        var title = Ui.HStack(8, Ui.Display(th, L.T("Pocket is empty"), 14, 12.5), Ui.Small(th, L.T("drop files or")));
        var buttons = Ui.HStack(6,
            Ui.Btn(th, L.T("Files"), () => _s.ChooseFiles(), Ui.Kind.Small, tip: L.F("%@ · %@", L.T("Choose files or folders"), "Ctrl+O")),
            Ui.Btn(th, L.T("Text"), () => _s.Do(_s.OpenText), Ui.Kind.Small, tip: L.F("%@ · %@", L.T("Write text"), "Ctrl+T")),
            Ui.Btn(th, L.T("Paste"), () => _s.Paste(), Ui.Kind.Small, tip: L.F("%@ · %@", L.T("Paste"), "Ctrl+V")));
        var content = Ui.Stack(7, title, buttons);
        content.VerticalAlignment = VerticalAlignment.Center;
        var s = new Surface { Width = 290, Height = 64, Padding = new Thickness(14, 0, 14, 0), Content = content };
        s.Look(th.Radius, th.Field, new Stroke(2, true, th.Ink));
        return s;
    }

    private static Button AddBtn(Theme th, string label, string tip, Action run)
    {
        var b = new Border
        {
            Height = 24,
            Padding = new Thickness(12, 0, 12, 0),
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 12)),
            BorderBrush = Ui.Brush(th.Line),
            BorderThickness = new Thickness(1),
            Background = Ui.Brush(th.Card),
            Child = Ui.Center(Ui.Text(label, 12, th.Text, FontWeights.Bold)),
        };
        var btn = Ui.Bare(b, run, label, tip);
        btn.PointerEntered += (_, _) => b.Background = Ui.Brush(th.Soft);
        btn.PointerExited += (_, _) => b.Background = Ui.Brush(th.Card);
        return btn;
    }

    private FrameworkElement ShelfTile(Theme th, Batch b)
    {
        var icon = new Border
        {
            Width = 32,
            Height = 30,
            CornerRadius = new CornerRadius(6),
            Background = Ui.Brush(b.IsText ? th.C2.Opaque() : th.C1.Opaque()),
            Child = Ui.Center(Ui.Text(b.Ext(0), 9, b.IsText ? th.C2Text : Microsoft.UI.Colors.White, FontWeights.ExtraBold)),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var sub = Ui.Text(b.SentTo.Count > 0 ? L.F("→ %lld", b.SentTo.Count) : "new", 10.5, b.SentTo.Count > 0 ? th.OkFg : th.Muted, FontWeights.Bold);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        var col = Ui.Stack(4, icon, sub);
        col.VerticalAlignment = VerticalAlignment.Center;
        var s = new Surface { Width = 50, Height = 64, Content = col };
        s.Look(Math.Min(th.Radius, 14), th.Card, new Stroke(1, false, th.Line));
        var tip = b.SentTo.Count > 0
                ? L.F("%@, sent to %@. Click to use, or drag onto a bubble", b.Name, string.Join(", ", b.SentTo.Select(_s.NameOf)))
                : L.F("%@, not sent yet. Click to use, or drag onto a bubble", b.Name);
        var btn = Ui.Bare(s, () => _s.Do(() => _s.PickFromShelf(b)), tip, tip);
        Ui.Hover(btn, s, Ui.Tint(th, th.Card));
        Draggable(btn, "k:" + b.Id);
        return Removable(th, btn, () => _s.Confirm = new Confirmation.ShelfItem(b.Id, b.Name), L.F("Remove %@ from the shelf", b.Name), L.T("Remove from shelf"));
    }

    /// <summary>
    /// A pocket or shelf tile with an × on its corner while hovered or focused.
    /// The × is inside the tile's grid, so pointing at the part that sticks
    /// out still counts as pointing at the tile.
    /// </summary>
    private FrameworkElement Removable(Theme th, FrameworkElement content, Action remove, string aria, string tip)
    {
        var x = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 9)),
            Background = Ui.Brush(th.Card.Opaque()),
            BorderBrush = Ui.Brush(th.Line),
            BorderThickness = new Thickness(1),
            Child = Ui.Center(Ui.Icon("M8 8l8 8M16 8l-8 8", 9, th.Text, 3)),
        };
        var xb = Ui.Bare(x, () => _s.Do(remove), aria, tip);
        xb.HorizontalAlignment = HorizontalAlignment.Right;
        xb.VerticalAlignment = VerticalAlignment.Top;
        xb.Margin = new Thickness(0, -6, -6, 0);
        xb.Opacity = 0;
        var tile = new Grid { Children = { content, xb } };
        // ".hd-tile:hover .hd-x"
        tile.PointerEntered += (_, _) => xb.Opacity = 1;
        tile.PointerExited += (_, _) => xb.Opacity = 0;
        xb.GotFocus += (_, _) => xb.Opacity = 1;
        xb.LostFocus += (_, _) => xb.Opacity = 0;
        return tile;
    }

    private UIElement Chips(Region r, Theme th, List<Flight> flights)
    {
        if (flights.Count == 0)
            return Ui.Muted(th, L.F("Nothing in flight. Click a bubble to %@ your pocket there.", th.VerbLower), wrap: false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        foreach (var f in flights) row.Children.Add(Chip(r, th, f));
        // More than fit scroll sideways, the wheel too; the newest, on the right, stays in view.
        var scroll = new ScrollViewer
        {
            Content = row,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ZoomMode = ZoomMode.Disabled,
        };
        scroll.PointerWheelChanged += (_, e) =>
        {
            var delta = e.GetCurrentPoint(scroll).Properties.MouseWheelDelta;
            if (scroll.ScrollableWidth <= 0 || delta == 0) return;
            scroll.ChangeView(Math.Clamp(scroll.HorizontalOffset - delta, 0, scroll.ScrollableWidth), null, null);
            e.Handled = true;
        };
        row.SizeChanged += (_, _) => scroll.ChangeView(scroll.ScrollableWidth, null, null, disableAnimation: true);
        return scroll;
    }

    private Button Chip(Region r, Theme th, Flight f)
    {
        var sel = _s.ShownLane == Lane.Detail && _s.DetailId == f.Id && !_s.Flipped;
        var name = Ui.Text((f.Outgoing ? "→ " : "← ") + _s.NameOf(f.DeviceId), 12.5, th.Text, FontWeights.SemiBold);
        var pct = Ui.Text("", 12, th.Ink, FontWeights.Bold);
        var top = Ui.Spread(name, pct);
        var line = Ui.Text("", 11, th.Muted);
        var bar = new Border { Height = 4, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Brush(th.Arc) };
        var track = new Grid { Height = 4, CornerRadius = new CornerRadius(3), Background = Ui.Brush(th.Track), Children = { bar } };
        var text = Ui.Stack(4, top, line, track);
        text.VerticalAlignment = VerticalAlignment.Center;
        var glyph = Ui.Glyph(th, 16, f.Failure is not null ? th.WarnFg : f.Done ? th.OkFg : th.Pkt);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var g = new Grid { ColumnSpacing = 10, Padding = new Thickness(12, 0, 12, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(glyph);
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        // A finished one can be cleared: a × in place of its ✓ on hover, or right-click.
        var host = new Grid { Children = { g } };
        Button? clear = null;
        if (f.Done)
        {
            clear = Ui.Close(th, () => _s.Do(() => _s.ClearFlight(f.Id)), L.T("Remove"));
            clear.VerticalAlignment = VerticalAlignment.Top;
            clear.Margin = new Thickness(0, 6, 8, 0);
            clear.Opacity = 0;
            host.Children.Add(clear);
        }
        var s = new Surface { Height = 58, Width = 224, Content = host };
        s.Look(Math.Min(th.Radius, 14), sel ? Ui.Brush(th.Soft) : Ui.CardFill(th), sel ? new Stroke(2, false, th.Accent) : new Stroke(1, false, th.Line));
        var b = Ui.Bare(s, () => _s.Do(() => { _s.DetailId = f.Id; _s.Open(Lane.Detail); }), L.F("%@, %@", f.Title, _s.NameOf(f.DeviceId)),
            // Only a batch this PC has can go to more devices; an incoming one can't.
            f.Batch is not null ? L.T("Drag onto a bubble to send this batch there too") : null);
        if (!sel) Ui.Hover(b, s, Ui.Tint(th, th.Card));
        if (clear is not null)
        {
            b.PointerEntered += (_, _) => { clear.Opacity = 1; pct.Opacity = 0; };
            b.PointerExited += (_, _) => { clear.Opacity = 0; pct.Opacity = 1; };
        }
        var items = new StackPanel();
        Flyout? menu = null;
        if (f.Done) items.Children.Add(Menus.Action(th, L.T("Remove"), () => { menu?.Hide(); _s.Do(() => _s.ClearFlight(f.Id)); }));
        if (_s.AnyFinished) items.Children.Add(Menus.Action(th, L.T("Clear finished"), () => { menu?.Hide(); _s.Do(_s.ClearFinished); }));
        if (items.Children.Count > 0)
        {
            menu = Menus.Flyout(Menus.Card(th, items, 180), Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Top);
            b.ContextFlyout = menu;
        }
        if (f.Batch is not null) Draggable(b, f.Id);
        r.Live(() =>
        {
            if (_s.Flights.FirstOrDefault(x => x.Id == f.Id) is not { } t) return;
            // A note has no bytes to count: once it lands, the bar is full.
            var p = t.Done && t.Failure is null ? 100 : (int)Math.Round(t.Progress);
            pct.Text = t.Done ? (t.Failure is null ? L.T("✓") : "×") : t.Asking > 0 ? L.T("…") : $"{p}%";
            pct.Foreground = Ui.Brush(t.Done ? (t.Failure is null ? th.OkFg : th.WarnFg) : th.Ink);
            var sub = t.Done ? t.FailureTitle ?? (t.Outgoing ? L.T("Landed") : L.F("Saved to %@", t.Folder ?? L.T("Downloads")))
                : t.Asking > 0 ? L.T("Waiting for them to accept")
                : t.Paused ? L.T("Paused")
                : (_s.Demo ? t.Reach switch { Reach.Lan => "112 MB/s", Reach.Direct => "38 MB/s", _ => "3.1 MB/s" } : t.Rate is > 0 ? Format.Rate(t.Rate.Value) : L.T("starting")) + " · " + t.Reach.Route();
            line.Text = L.F("%@ · %@", t.Title, sub);
            line.Foreground = Ui.Brush(t.Reach == Reach.Relay && !t.Done ? th.WarnFg : th.Muted);
            bar.Width = track.ActualWidth * (t.Asking > 0 ? 0 : p) / 100.0;
            bar.Background = Ui.Brush(t.Done ? th.OkFg : th.Arc);
        });
        track.SizeChanged += (_, _) =>
        {
            if (_s.Flights.FirstOrDefault(x => x.Id == f.Id) is { } t)
                bar.Width = track.ActualWidth * (t.Asking > 0 ? 0 : t.Done && t.Failure is null ? 100 : Math.Round(t.Progress)) / 100.0;
        };
        return b;
    }

    /// <summary>Lets something be dragged onto a bubble.</summary>
    private void Draggable(UIElement e, string key) => Ui.Draggable(e, a =>
    {
        a.Data.SetText("hopdrop:" + key);
        a.Data.RequestedOperation = DataPackageOperation.Copy;
        _s.Do(() => _s.Dragging = key);
    }, () => _s.Do(() => _s.Dragging = null));

    /// <summary>The design's `wiggle`, when you click a bubble with nothing in the pocket.</summary>
    private static void Wiggle(UIElement e)
    {
        if (Motion.Reduced) return;
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        v.CenterPoint = new Vector3(145, 32, 0);
        var a = c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, 0);
        a.InsertKeyFrame(0.2f, -4);
        a.InsertKeyFrame(0.4f, 4);
        a.InsertKeyFrame(0.6f, -3);
        a.InsertKeyFrame(0.8f, 2);
        a.InsertKeyFrame(1, 0);
        a.Duration = TimeSpan.FromSeconds(0.6);
        v.StartAnimation("RotationAngleInDegrees", a);
    }
}
