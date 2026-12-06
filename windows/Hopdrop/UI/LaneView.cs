using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>The cards beside the orbit. They unfold from whatever you clicked.</summary>
public sealed class LaneView : Grid
{
    private readonly Store _s;
    private readonly Region _card = new();
    private Lane _shown = (Lane)(-1);
    private readonly DispatcherTimerLike _clock;

    // Fields that keep their caret across renders.
    private TextBox? _rx, _reply, _crowdQ;

    public LaneView(Store s)
    {
        _s = s;
        Children.Add(_card);
        _card.VerticalAlignment = VerticalAlignment.Top;
        // The invite countdown ticks while its card is open.
        _clock = new DispatcherTimerLike(TimeSpan.FromSeconds(1), () =>
        {
            if (_s.ShownLane is Lane.Invite && !_s.Flipped) _s.Touch();
        });
    }

    public void Render()
    {
        var th = _s.Theme;
        var lane = _s.ShownLane;
        var full = lane is Lane.History or Lane.Crowd;
        _card.VerticalAlignment = full ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        var sig = $"{th.GetHashCode()}|{lane}|{_s.Demo}|" + lane switch
        {
            Lane.Detail => $"{_s.DetailId}",
            Lane.Incoming => $"{_s.Knock?.Id}",
            _ => "",
        };
        if (lane != _shown)
        {
            _shown = lane;
            _rx = _reply = _crowdQ = null;
        }
        _card.Render(sig, r => Build(r, lane, th));
        if (lane is Lane.Invite) _clock.Start(); else _clock.Stop();
    }

    /// <summary>Plays the design's `slidein` when a new card appears.</summary>
    private static UIElement SlideIn(UIElement e)
    {
        if (Motion.Reduced) return e;
        Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        var v = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new(0.2f, 0.9f), new(0.3f, 1.25f));
        var a = c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, 28);
        a.InsertKeyFrame(1, 0, ease);
        a.Duration = TimeSpan.FromSeconds(0.32);
        var o = c.CreateScalarKeyFrameAnimation();
        o.InsertKeyFrame(0, 0);
        o.InsertKeyFrame(1, 1);
        o.Duration = a.Duration;
        v.StartAnimation("Translation.X", a);
        v.StartAnimation("Opacity", o);
        return e;
    }

    private UIElement Build(Region r, Lane lane, Theme th) => SlideIn(lane switch
    {
        Lane.History => History(r, th),
        Lane.Crowd => Crowd(r, th),
        Lane.Me => Me(r, th),
        Lane.Invite => Invite(r, th),
        Lane.Incoming => Incoming(r, th),
        Lane.Detail => Detail(r, th),
        _ => Log(r, th),
    });

    private static Surface Card(Theme th, StackPanel body, bool full = false)
    {
        body.Spacing = 11;
        var card = Ui.Card(th, body);
        if (full) card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
    }

    /// <summary>A card whose middle scrolls: head on top, list in the middle, foot at the bottom.</summary>
    private static Surface FullCard(Theme th, UIElement top, UIElement middle, UIElement? foot)
    {
        var g = new Grid { RowSpacing = 11 };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.Children.Add(top);
        // macOS's rowHighlightRoom: row highlights reach past the text without being clipped.
        var sv = new ScrollViewer { Content = middle, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(-10, 0, -10, 0), Padding = new Thickness(10, 0, 10, 0) };
        Grid.SetRow(sv, 1);
        g.Children.Add(sv);
        if (foot is not null)
        {
            Grid.SetRow((FrameworkElement)foot, 2);
            g.Children.Add(foot);
        }
        var card = Ui.Card(th, g);
        card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
    }

    private static Border Arrow(Theme th, bool outgoing)
    {
        var shape = new Surface { Width = 28, Height = 28, Content = Ui.Center(Ui.Text(outgoing ? "↗" : "↙", 13, outgoing ? th.SoftText : th.OkFg, FontWeights.ExtraBold)) };
        shape.Look(th.BubbleCorner * 28 / 60, outgoing ? th.Soft : th.OkBg, Stroke.None, null, th.BubbleShape);
        return new Border { Child = shape, VerticalAlignment = VerticalAlignment.Center };
    }

    // ---- log ----

    private UIElement Log(Region r, Theme th)
    {
        var body = new StackPanel();
        body.Children.Add(Ui.CardHead(th, L.T("Flight log")));
        body.Children.Add(Ui.Display(th, th.Upper ? L.T("Recent") : L.T("What hopped lately"), 20, 17));
        var tips = new StackPanel { Spacing = 6 };
        TextBlock Tip(string marked) => Ui.Marked(marked, 12.5, th.Text, 18);
        tips.Children.Add(Tip(L.F("**Click bubbles** to %@ your pocket to one person or several. It stays filled until you start a new batch.", th.VerbLower)));
        tips.Children.Add(Tip(L.T("**Earlier batches** wait on the shelf beside the pocket. Click one, or drag it onto a bubble.")));
        tips.Children.Add(Tip(L.T("**Text and the clipboard** work too: Text, Paste, or ⌘V anywhere.")));
        tips.Children.Add(Tip(L.T("**Click yourself** to receive. ⌘K finds everything else.")));
        body.Children.Add(Ui.SoftBox(th, tips));

        var rows = new Region();
        body.Children.Add(rows);
        r.Live(() => rows.Render(string.Join("|", _s.History.Take(3).Select(h => h.Id + h.Title + Format.When(h.Date))), _ =>
        {
            var list = new StackPanel();
            foreach (var h in _s.History.Take(3))
            {
                var who = L.F(h.Outgoing ? "to %@ · %@" : "from %@ · %@", h.DeviceName, h.How);
                var text = Ui.Stack(1, Ui.Bold(th, h.Title), Ui.Small(th, who));
                text.VerticalAlignment = VerticalAlignment.Center;
                var g = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 9, 0, 9) };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.Children.Add(Arrow(th, h.Outgoing));
                Grid.SetColumn(text, 1);
                g.Children.Add(text);
                var when = Ui.Small(th, Format.When(h.Date));
                Grid.SetColumn(when, 2);
                g.Children.Add(when);
                var entry = h;
                var row = Ui.Row(g, () => _s.Do(() => _s.OpenEntry(entry)), th.Field.Opaque(), 8, h.Title, bleed: true);
                ToolTipService.SetToolTip(row, h.IsText ? L.T("Click to copy") : h.Outgoing ? L.T("Click to show in File Explorer") : L.T("Click to open"));
                list.Children.Add(row);
                list.Children.Add(new Border { Height = 1, Background = Ui.Brush(th.Line) });
            }
            if (_s.History.Count == 0) list.Children.Add(Ui.Muted(th, L.T("Nothing yet. Things you send and receive show up here.")));
            return list;
        }));
        return Card(th, body);
    }

    // ---- history ----

    private UIElement History(Region r, Theme th)
    {
        var top = new StackPanel { Spacing = 11 };
        top.Children.Add(Ui.CardHead(th, L.T("History"), () => _s.Do(_s.CloseLane)));
        var title = new Region();
        top.Children.Add(title);
        var tabs = new Region();
        top.Children.Add(tabs);
        var list = new Region();
        var foot = new Region();
        r.Live(() =>
        {
            var n = _s.History.Count;
            title.Render($"{n}", _ => Ui.Stack(2, Ui.Display(th, L.F("%lld transfers", n), 20, 17), Ui.Small(th, L.T("Kept on this PC only"))));
            tabs.Render($"{_s.HistoryTab}", _ => Ui.Seg(th, [L.T("All"), L.T("Sent"), L.T("Received")], _s.HistoryTab, i => _s.Do(() => _s.HistoryTab = i), name: L.T("Show")));
            var rows = _s.HistoryRows;
            list.Render($"{_s.HistoryTab}|{string.Join(",", rows.Select(h => h.Id + Format.When(h.Date)))}", _ => HistoryList(th, rows));
            foot.Render($"{n == 0}", _ => Ui.Spread(Ui.Small(th, "Removing an entry keeps the file"),
                Ui.Btn(th, L.T("Clear history"), () => _s.Do(() => _s.Confirm = new Confirmation.HistoryAll(_s.History.Count)), enabled: n > 0)));
        });
        return FullCard(th, top, list, foot);
    }

    private UIElement HistoryList(Theme th, List<HistoryEntry> rows)
    {
        var list = new StackPanel();
        foreach (var h in rows)
        {
            var sub = (h.Outgoing, h.Folder) switch
            {
                (true, null) => L.F("to %@ · %@ · %@", h.DeviceName, h.Detail, Format.When(h.Date)),
                (true, { } f) => L.F("to %@ · %@ · in %@ · %@", h.DeviceName, h.Detail, f, Format.When(h.Date)),
                (false, null) => L.F("from %@ · %@ · %@", h.DeviceName, h.Detail, Format.When(h.Date)),
                (false, { } f) => L.F("from %@ · %@ · in %@ · %@", h.DeviceName, h.Detail, f, Format.When(h.Date)),
            };
            var text = Ui.Stack(0, Ui.Bold(th, h.Title), Ui.Small(th, sub));
            var main = Ui.HStack(10, Arrow(th, h.Outgoing), text);
            main.Padding = new Thickness(0, 8, 0, 8);
            var open = Ui.Row(main, () => _s.Do(() => _s.OpenEntry(h)), th.Field.Opaque(), 8, h.Title, bleed: true);
            open.Margin = new Thickness(-10, 0, 0, 0);
            ToolTipService.SetToolTip(open, h.IsText ? L.T("Click to copy") : h.Outgoing ? L.T("Click to show in File Explorer") : L.T("Click to open"));

            var more = Ui.Row(Ui.Center(Ui.Text(L.T("⋯"), 15, th.Muted, FontWeights.Bold)), () => { }, th.Field.Opaque(), 8, L.F("More for %@", h.Title));
            more.Width = 28;
            more.Height = 28;
            var menu = new StackPanel();
            Flyout? fl = null;
            void Run(Action a) { fl?.Hide(); _s.Do(a); }
            if (h.IsText) menu.Children.Add(Menus.Action(th, L.T("Copy text"), () => Run(() => _s.OpenEntry(h))));
            else
            {
                if (!h.Outgoing) menu.Children.Add(Menus.Action(th, L.T("Open"), () => Run(() => _s.OpenEntry(h))));
                menu.Children.Add(Menus.Action(th, h.Folder is { } f2 ? L.F("Show in %@", f2) : L.T("Show in File Explorer"), () => Run(() => _s.ShowEntry(h))));
            }
            menu.Children.Add(Menus.Action(th, L.F("%@ to others…", th.Verb), () => Run(() => _s.Resend(h))));
            menu.Children.Add(Menus.Action(th, L.T("Remove from history"), () => Run(() => _s.Confirm = new Confirmation.HistoryItem(h.Id, h.Title, h.IsText)), danger: true));
            fl = Menus.Flyout(Menus.Card(th, menu, 180));
            more.Flyout = fl;

            var g = new Grid { ColumnSpacing = 4, BorderBrush = Ui.Brush(th.Line), BorderThickness = new Thickness(0, 0, 0, 1) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(open);
            Grid.SetColumn(more, 1);
            g.Children.Add(more);
            list.Children.Add(g);
        }
        if (rows.Count == 0) list.Children.Add(Ui.Muted(th, L.T("Nothing here yet.")));
        return list;
    }

    // ---- crowd ----

    private UIElement Crowd(Region r, Theme th)
    {
        var top = new StackPanel { Spacing = 11 };
        var head = new Region();
        top.Children.Add(head);
        _crowdQ = Ui.Field(th, L.T("Find a device"), _s.CrowdQuery, v => _s.Do(() => _s.CrowdQuery = v), 36, th.Pill ? 18 : th.Ctrl, L.T("Find a device"));
        top.Children.Add(_crowdQ);
        var list = new Region();
        r.Live(() =>
        {
            var f = _s.CrowdFilter;
            var everyone = _s.EveryoneIds;
            var kicker = f == "off" ? L.T("Offline") : f is not null ? L.T("Devices") : L.T("Everyone around");
            var title = f == "off" ? L.T("Not around right now") : f is not null ? L.F("%@’s devices", f[6..]) : L.F("%lld devices", everyone.Count(id => _s.Device(id)?.Reach != Reach.Offline));
            var sub = f == "off" ? L.T("They come back on their own") : L.T("Pin one to keep it on the ring");
            head.Render($"{kicker}|{title}|{f}", _ =>
            {
                var t = Ui.Stack(2, Ui.Display(th, title, 20, 17), Ui.Small(th, sub));
                var all = f is not null ? Ui.Btn(th, L.T("Show all"), () => _s.Do(() => _s.CrowdFilter = null), Ui.Kind.Small) : null;
                if (all is not null) all.VerticalAlignment = VerticalAlignment.Bottom;
                return Ui.Stack(11, Ui.CardHead(th, kicker, () => _s.Do(_s.CloseLane)), Ui.Spread(t, all));
            });
            var sections = _s.CrowdSections();
            list.Render($"{f}|{_s.CrowdQuery}|{string.Join(",", _s.Pins)}|{string.Join(";", sections.Select(x => x.Title + string.Join(",", x.Ids)))}", _ =>
            {
                var l = new StackPanel();
                foreach (var (name, ids) in sections)
                {
                    var hd = Ui.Text(name.ToUpperInvariant(), 11, th.Muted, FontWeights.Bold);
                    hd.CharacterSpacing = 60;
                    hd.Margin = new Thickness(2, 12, 2, 4);
                    l.Children.Add(hd);
                    foreach (var id in ids)
                    {
                        if (_s.Device(id) is not { } d) continue;
                        l.Children.Add(CrowdRow(th, d));
                    }
                }
                if (sections.Count == 0) l.Children.Add(Ui.Muted(th, L.T("No device by that name.")));
                return l;
            });
        });
        return FullCard(th, top, list, null);
    }

    private FrameworkElement CrowdRow(Theme th, Device d)
    {
        var off = d.Reach == Reach.Offline;
        var pinned = _s.Pins.Contains(d.Id);
        var icon = new Surface { Width = 34, Height = 34, Content = Ui.Center(Ui.Icon(Icons.Of(d.Icon), 17, th.BubIcon, 1.8)) };
        icon.Look(th.BubbleCorner * 34 / 60, th.Bub, new Stroke(1, false, th.Line), null, th.BubbleShape);
        var text = Ui.Stack(0, Ui.Bold(th, d.Name), Ui.Small(th, d.Kind + (off ? "" : " · " + d.Reach.Label())));
        text.VerticalAlignment = VerticalAlignment.Center;
        var main = Ui.HStack(10, icon, text);
        main.Padding = new Thickness(0, 5, 0, 5);
        if (off) main.Opacity = 0.5;
        var send = Ui.Row(main, () => _s.Do(() =>
        {
            if (off) { _s.Say(L.F("%@ is offline", d.Name)); return; }
            _s.Lane = Lane.Log;
            _s.Send(d.Id);
        }), th.Field.Opaque(), 8, off ? L.F("%@, offline", d.Name) : L.F("%@ your pocket to %@", th.Verb, d.Name), bleed: true);
        send.Margin = new Thickness(-10, 0, 0, 0);
        var pinName = pinned ? L.F("Unpin %@", d.Name) : L.F("Keep on the ring: %@", d.Name);
        var pin = Ui.Row(Ui.Center(Ui.Icon(Icons.Pin, 16, pinned ? th.Accent : th.Muted, 2, fill: pinned ? th.Accent : null)),
            () => _s.Do(() => _s.TogglePin(d.Id)), th.Field.Opaque(), 8, pinName);
        pin.Width = 30;
        pin.Height = 30;
        ToolTipService.SetToolTip(pin, pinName);
        var g = new Grid { ColumnSpacing = 4, BorderBrush = Ui.Brush(th.Line), BorderThickness = new Thickness(0, 0, 0, 1) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(send);
        Grid.SetColumn(pin, 1);
        pin.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(pin);
        return g;
    }

    // ---- receive ----

    private UIElement Me(Region r, Theme th)
    {
        var body = new StackPanel();
        body.Children.Add(Ui.CardHead(th, L.T("Receive · this PC"), () => _s.Do(_s.CloseLane)));
        body.Children.Add(Ui.Display(th, _s.DeviceName, 20, 17));
        var vis = _s.Settings.Visibility;
        body.Children.Add(Ui.Muted(th, vis switch
        {
            DeviceVisibility.Everyone => L.T("Visible to everyone nearby. Paired devices can always reach you."),
            DeviceVisibility.MyDevices => L.T("Visible to paired devices only. They can always reach you."),
            _ => L.T("Visible to no one. Paired devices can always reach you."),
        }));
        var tabs = new Region();
        body.Children.Add(tabs);
        var codeTab = new StackPanel { Spacing = 11 };
        var qrTab = new Region();
        body.Children.Add(codeTab);
        body.Children.Add(qrTab);

        codeTab.Children.Add(Ui.Text(L.T("Paste or type what they sent you"), 13, th.Text, FontWeights.SemiBold));
        _rx = Ui.Field(th, L.T("maple river orbit, a link, or hd1:…"), _s.RxInput, v => _s.Do(() => _s.RxInput = v), name: L.T("Code, link or hd1 code"));
        _rx.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; _s.Do(_s.ConnectCode); } };
        var paste = Ui.Btn(th, L.T("Paste"), () => _s.PasteCode(), Ui.Kind.Copy);
        paste.VerticalAlignment = VerticalAlignment.Center;
        codeTab.Children.Add(Ui.Spread(_rx, paste, 6));
        var rest = new Region();
        codeTab.Children.Add(rest);

        r.Live(() =>
        {
            tabs.Render($"{_s.MeTab}", _ => Ui.Seg(th, [L.T("Enter code"), L.T("My QR")], _s.MeTab, i => _s.Do(() => _s.MeTab = i), name: L.T("Receive with")));
            codeTab.Visibility = _s.MeTab == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_rx is not null && _rx.Text != _s.RxInput) _rx.Text = _s.RxInput;
            var kind = _s.RxKind;
            var needsReply = kind == Store.CodeKind.Manual && _s.RxReply;
            rest.Render($"{kind}|{needsReply}|{_s.Redeeming}|{_s.RedeemSafetyNumber}|{_s.ReplyCode}|{_s.CopyLabel("reply")}|{_s.CheckingCode}|{_s.AlreadyPaired}", _ =>
            {
                var st = new StackPanel { Spacing = 11 };
                if (_s.AlreadyPaired is { } known)
                {
                    var ok = Ui.Btn(th, L.T("Done"), () => _s.Do(_s.DismissAlreadyPaired), Ui.Kind.Primary);
                    ok.HorizontalAlignment = HorizontalAlignment.Right;
                    st.Children.Add(Ui.SoftBox(th, Ui.Stack(6,
                        Ui.Bold(th, L.F("Already paired with %@", known)),
                        Ui.Muted(th, L.T("Names stay up to date on their own, so there’s nothing to do.")), ok)));
                    return st;
                }
                if (_s.Redeeming)
                {
                    // The person who made the code sees these digits with your request.
                    var num = Ui.Text(_s.RedeemSafetyNumber ?? L.T("Finding them…"), _s.RedeemSafetyNumber is null ? 13 : 26,
                        _s.RedeemSafetyNumber is null ? th.Muted : th.SoftText, FontWeights.Bold, _s.RedeemSafetyNumber is null ? null : Theme.Mono);
                    num.CharacterSpacing = 40;
                    st.Children.Add(Ui.SoftBox(th, Ui.Stack(6,
                        Ui.Bold(th, L.T("Waiting for them to say yes")),
                        Ui.Muted(th, L.T("Check their screen shows the same safety number.")), num)));
                }
                var color = kind == Store.CodeKind.Bad ? th.WarnFg : kind == Store.CodeKind.Empty ? th.Muted : th.OkFg;
                st.Children.Add(Ui.Text(_s.CodeHint, 11.5, color, kind is Store.CodeKind.Empty or Store.CodeKind.Bad ? FontWeights.Normal : FontWeights.Bold, wrap: true));
                if (needsReply)
                {
                    var box = Ui.Stack(6,
                        Ui.Bold(th, L.T("Send this reply back")),
                        Ui.CopyRow(th, Ui.Mono(th, _s.ReplyCode), Ui.Btn(th, _s.CopyLabel("reply"), () => _s.Copy(_s.ReplyCode, "reply", L.T("Copied your reply code")), Ui.Kind.Copy)),
                        Ui.Small(th, _s.Redeeming ? L.T("Trying to reach them. Connects the moment they paste it.") : L.T("Connects the moment they paste it, if they do within a minute."), wrap: true),
                        _s.Demo ? Ui.Btn(th, L.T("Prototype: they pasted it"), () => _s.Do(_s.StartIncoming), Ui.Kind.Proto) : null);
                    st.Children.Add(Ui.SoftBox(th, box));
                }
                else
                {
                    var empty = kind is Store.CodeKind.Empty or Store.CodeKind.Bad;
                    var cta = _s.Redeeming ? L.T("Waiting for them…") : _s.CheckingCode ? L.T("Finding them…")
                        : kind == Store.CodeKind.Manual ? L.T("Make reply code") : L.T("Connect");
                    st.Children.Add(Ui.Btn(th, cta, () => _s.Do(_s.ConnectCode), Ui.Kind.Primary, enabled: !empty && !_s.Redeeming && !_s.CheckingCode));
                    st.Children.Add(Ui.Small(th, L.T("One box for all three: pickup codes, invite links and manual codes. No account, no server of ours."), wrap: true));
                }
                return st;
            });
            qrTab.Visibility = _s.MeTab == 1 ? Visibility.Visible : Visibility.Collapsed;
            qrTab.Render($"{_s.MeTab}|{_s.MyLink}|{_s.InviteBusy}|{_s.CopyLabel("mylink")}", _ =>
            {
                if (_s.MeTab != 1) return null;
                var link = _s.MyLink;
                var st = new StackPanel { Spacing = 11 };
                FrameworkElement qr = link.Length > 0 ? Qr.View(link, 104, Color.FromArgb(255, 0x17, 0x18, 0x1C)) : QrPlaceholder(th);
                var note = Ui.Muted(th, link.Length > 0 ? L.T("Someone scans this with their phone camera to send to this PC.") : _s.InviteBusy ? L.T("Making a link…") : L.T("Codes need the internet. Turn Reach to Everywhere in Settings."));
                note.VerticalAlignment = VerticalAlignment.Center;
                var row = new Grid { ColumnSpacing = 14 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(qr);
                Grid.SetColumn(note, 1);
                row.Children.Add(note);
                st.Children.Add(row);
                if (link.Length > 0)
                    st.Children.Add(Ui.CopyRow(th, Ui.Mono(th, Store.ShortLink(link)), Ui.Btn(th, _s.CopyLabel("mylink"), () => _s.Copy(link, "mylink", L.T("Copied this PC’s link")), Ui.Kind.Copy)));
                return st;
            });
        });
        return Scroll(Card(th, body));
    }

    private static FrameworkElement QrPlaceholder(Theme th) => new Border
    {
        Width = 104,
        Height = 104,
        CornerRadius = new CornerRadius(6),
        Background = Ui.Brush(th.Field),
        BorderBrush = Ui.Brush(th.Line),
        BorderThickness = new Thickness(1),
        Child = Ui.Center(Ui.Text(L.T("…"), 20, th.Muted)),
    };

    /// <summary>S.cardScroll: the card scrolls when it is taller than the lane.</summary>
    private static UIElement Scroll(UIElement card) =>
        new ScrollViewer { Content = card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 0, 10) };

    // ---- invite ----

    private UIElement Invite(Region r, Theme th)
    {
        var body = new StackPanel();
        body.Children.Add(Ui.CardHead(th, L.T("Someone far away"), () => _s.Do(_s.CloseLane)));
        body.Children.Add(Ui.Display(th, L.T("Send without a server"), 20, 17));
        var tabs = new Region();
        body.Children.Add(tabs);
        var codeTab = new Region();
        var qrTab = new Region();
        var manualTab = new StackPanel { Spacing = 11 };
        body.Children.Add(codeTab);
        body.Children.Add(qrTab);
        body.Children.Add(manualTab);

        // Manual: built once so the reply field keeps its caret.
        var manualCode = new Region();
        manualTab.Children.Add(Ui.Bold(th, L.T("1 · Send them your code")));
        manualTab.Children.Add(manualCode);
        manualTab.Children.Add(Ui.Stack(2, Ui.Bold(th, L.T("2 · They paste it in Hopdrop")), Ui.Small(th, L.T("Their own bubble → Enter code. It gives them a reply code."), wrap: true)));
        manualTab.Children.Add(Ui.Bold(th, L.T("3 · Paste their reply")));
        _reply = Ui.Field(th, L.T("hd1:…"), _s.ReplyInput, v => _s.Do(() => _s.ReplyInput = v), name: L.T("Their reply code"));
        _reply.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { e.Handled = true; _s.Do(_s.SubmitReply); } };
        var paste = Ui.Btn(th, L.T("Paste"), () => _s.PasteReply(), Ui.Kind.Copy);
        paste.VerticalAlignment = VerticalAlignment.Center;
        manualTab.Children.Add(Ui.Spread(_reply, paste, 6));
        manualTab.Children.Add(Ui.Small(th, L.T("No relay, no DHT. Paste their reply within a minute of getting it."), wrap: true));

        var asking = new Region();
        body.Children.Add(asking);

        r.Live(() =>
        {
            tabs.Render($"{_s.InvTab}", _ => Ui.Seg(th, [L.T("Code"), L.T("QR & link"), L.T("Manual")], _s.InvTab, i => _s.Do(() => _s.InvTab = i), name: L.T("Invite with")));
            codeTab.Visibility = _s.InvTab == 0 ? Visibility.Visible : Visibility.Collapsed;
            qrTab.Visibility = _s.InvTab == 1 ? Visibility.Visible : Visibility.Collapsed;
            manualTab.Visibility = _s.InvTab == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (_reply is not null && _reply.Text != _s.ReplyInput) _reply.Text = _s.ReplyInput;

            codeTab.Render($"{_s.InvTab}|{_s.InviteCode}|{_s.CopyLabel("code")}", cr =>
            {
                if (_s.InvTab != 0) return null;
                var words = new Border
                {
                    Height = 38,
                    Padding = new Thickness(12, 0, 12, 0),
                    CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 10)),
                    Background = Ui.Brush(th.Soft),
                    Child = Ui.Display(th, _s.InviteCode, 22, 18, th.SoftText),
                };
                var st = new StackPanel { Spacing = 11 };
                st.Children.Add(Ui.CopyRow(th, words, Ui.Btn(th, _s.CopyLabel("code"), () => _s.Copy(_s.Demo || _s.LiveInvite is not null ? _s.InviteCode : "", "code", L.F("Copied “%@”", _s.InviteCode)), Ui.Kind.Copy)));
                var exp = Ui.Small(th, "");
                st.Children.Add(exp);
                cr.Live(() =>
                {
                    var l = _s.InviteExpiry - DateTime.Now;
                    exp.Text = _s.Demo || _s.LiveInvite is not null
                        ? (l.TotalSeconds <= 0 ? L.T("Expired. Open this card again for a new code.") : L.F("On the DHT · expires in %@ · works once", $"{(int)l.TotalMinutes:00}:{l.Seconds:00}"))
                        : _s.InviteBusy ? L.T("Putting a code on the DHT…") : L.T("Codes need the internet. Turn Reach to Everywhere in Settings.");
                });
                st.Children.Add(Steps(th, [L.T("Say it or send it to them."), L.T("In Hopdrop they click their own bubble and paste or type it."), L.T("You both check the same safety number.")]));
                st.Children.Add(Ui.Small(th, L.T("No Hopdrop yet? Send the link instead.")));
                return st;
            });
            qrTab.Render($"{_s.InvTab}|{_s.InviteLink}|{_s.CopyLabel("link")}", _ =>
            {
                if (_s.InvTab != 1) return null;
                var link = _s.InviteLink;
                var st = new StackPanel { Spacing = 11 };
                var row = new Grid { ColumnSpacing = 14 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.Children.Add(link.Length > 0 ? Qr.View(link, 104, Color.FromArgb(255, 0x17, 0x18, 0x1C)) : QrPlaceholder(th));
                var note = Ui.Muted(th, L.T("Scan with a phone camera, or send the link below. The QR is this same link."));
                note.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(note, 1);
                row.Children.Add(note);
                st.Children.Add(row);
                if (link.Length > 0)
                    st.Children.Add(Ui.CopyRow(th, Ui.Mono(th, Store.ShortLink(link)), Ui.Btn(th, _s.CopyLabel("link"), () => _s.Copy(link, "link", L.T("Copied the invite link")), Ui.Kind.Copy)));
                st.Children.Add(Steps(th, [L.T("**Phone nearby:** they point the camera at the QR. Hopdrop opens and connects."), L.T("**In a chat:** they click the link. Hopdrop opens, or a download page if they don’t have it.")]));
                st.Children.Add(Ui.Small(th, L.T("The link page is static. The part after # never leaves their device."), wrap: true));
                return st;
            });
            manualCode.Render($"{_s.ManualCode}|{_s.CopyLabel("manual")}", _ =>
                Ui.CopyRow(th, Ui.Mono(th, _s.ManualCode.Length > 0 ? _s.ManualCode : L.T("…")), Ui.Btn(th, _s.CopyLabel("manual"), () => _s.Copy(_s.ManualCode, "manual", L.T("Copied your hd1 code")), Ui.Kind.Copy)));

            var ask = _s.Asking;
            asking.Render($"{ask}|{_s.Sam}|{_s.InvTab}|{_s.Pocket is null}", _ =>
            {
                if (ask is null)
                {
                    if (!_s.Demo || _s.Sam != Store.SamState.None) return null;
                    var label = _s.InvTab == 2 ? L.T("Prototype: they replied") : _s.InvTab == 1 ? L.T("Prototype: they opened it") : L.T("Prototype: they entered it");
                    return Ui.Btn(th, label, () => _s.Do(() => _s.Sam = Store.SamState.Asking), Ui.Kind.Proto);
                }
                var num = Ui.Text(ask.SafetyNumber, 26, th.SoftText, FontWeights.Bold, Theme.Mono);
                num.CharacterSpacing = 40;
                var buttons = Ui.HStack(8,
                    Ui.Btn(th, L.T("Not them"), () => _s.Do(_s.DenyPairing)),
                    Ui.Btn(th, _s.Pocket is not null ? L.F("Pair and %@", th.VerbLower) : L.T("Pair"), () => _s.Do(_s.ApprovePairing), Ui.Kind.Primary));
                buttons.HorizontalAlignment = HorizontalAlignment.Right;
                return Ui.SoftBox(th, Ui.Stack(6, Ui.Bold(th, L.F("%@ is on the line", ask.Name)), Ui.Muted(th, L.T("Check their screen shows the same safety number.")), num, buttons));
            });
        });
        return Scroll(Card(th, body));
    }

    private static FrameworkElement Steps(Theme th, string[] steps)
    {
        var st = new StackPanel { Spacing = 5 };
        for (int i = 0; i < steps.Length; i++)
        {
            var g = new Grid { ColumnSpacing = 6 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var n = Ui.Text(L.F("%lld.", i + 1), 12.5, th.Text);
            n.VerticalAlignment = VerticalAlignment.Top;
            g.Children.Add(n);
            var t = Ui.Marked(steps[i], 12.5, th.Text, 18);
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            st.Children.Add(g);
        }
        return Ui.SoftBox(th, st);
    }

    // ---- incoming ----

    private UIElement Incoming(Region r, Theme th)
    {
        var k = _s.Knock!;
        var body = new StackPanel();
        body.Children.Add(Ui.CardHead(th, L.T("Knock knock"), warn: true));
        body.Children.Add(Ui.Display(th, k.DeviceName, 20, 17));
        body.Children.Add(Ui.Muted(th, L.F("wants to send you %@", k.Summary)));
        if (k.SafetyNumber is { } sn)
        {
            var num = Ui.Text(sn, 26, th.SoftText, FontWeights.Bold, Theme.Mono);
            num.CharacterSpacing = 40;
            body.Children.Add(Ui.SoftBox(th, Ui.Stack(6, Ui.Muted(th, L.T("Same number on their screen?")), num)));
        }
        var list = new StackPanel();
        for (int i = 0; i < k.Items.Count; i++)
        {
            var it = k.Items[i];
            var row = Ui.Spread(Ui.Text(it.Name, 13, th.Text), Ui.Small(th, it.Detail));
            list.Children.Add(new Border
            {
                Padding = new Thickness(10, 8, 10, 8),
                BorderBrush = Ui.Brush(th.Line),
                BorderThickness = new Thickness(0, 0, 0, i == k.Items.Count - 1 ? 0 : 1),
                Child = row,
            });
        }
        body.Children.Add(new Border { CornerRadius = new CornerRadius(Math.Min(th.Radius, 10)), BorderBrush = Ui.Brush(th.Line), BorderThickness = new Thickness(1), Child = list });
        var folder = new Region();
        body.Children.Add(folder);
        if (_s.Demo)
        {
            body.Children.Add(Ui.Check(th, L.F("Keep %@ as a device", k.Owner ?? k.DeviceName), _s.KeepVisitor, v => _s.Do(() => _s.KeepVisitor = v)));
        }
        var buttons = Ui.HStack(8, Ui.Btn(th, L.T("Decline"), () => _s.Do(_s.Decline)), Ui.Btn(th, L.T("Accept"), () => _s.Do(_s.Accept), Ui.Kind.Primary));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(buttons);
        r.Live(() =>
        {
            var inFolder = _s.InFolder ?? _s.Settings.DefaultFolder;
            folder.Render($"{inFolder.Path}|{string.Join(",", _s.Settings.Folders.Select(f => f.Path))}", _ =>
            {
                var recent = _s.Settings.Folders;
                var items = new[] { inFolder }.Concat(recent.Where(f => f.Path != inFolder.Path)).Select(f => (
                    f.Label, f.Path, f.Path == inFolder.Path, (Action)(() => _s.InFolder = f),
                    recent.Any(x => x.Path == f.Path) && !(recent.Count == 1 && f.Path == SavedFolder.Downloads.Path) ? f : null));
                var picker = Menus.FolderPicker(_s, th, inFolder.Label, inFolder.Path, L.F("Save to %@. Change folder", inFolder.Label), 140, items, _s.ChooseIncomingFolder);
                var label = Ui.Text(L.T("Save to"), 13, th.Text);
                return Ui.Spread(label, picker);
            });
        });
        return Card(th, body);
    }

    // ---- detail ----

    private UIElement Detail(Region r, Theme th)
    {
        var f = _s.DetailFlight!;
        var dn = _s.NameOf(f.DeviceId);
        var body = new StackPanel();
        body.Children.Add(Ui.CardHead(th, f.Outgoing ? th.Verbing : L.T("Receiving"), () => _s.Do(_s.CloseLane)));
        body.Children.Add(Ui.Display(th, f.Title, 20, 17));
        body.Children.Add(Ui.Muted(th, f.Meta.Length > 0 ? L.F(f.Outgoing ? "to %@ · %@" : "from %@ · %@", dn, f.Meta) : L.F(f.Outgoing ? "To %@" : "From %@", dn)));
        var big = new TextBlock { FontFamily = th.DisplayFont, FontWeight = th.DisplayWeight, FontSize = 40, Foreground = Ui.Brush(th.Text), LineHeight = 40, IsTextScaleFactorEnabled = false };
        var speed = Ui.Text("", 17, th.Text, FontWeights.Bold);
        speed.HorizontalAlignment = HorizontalAlignment.Right;
        var rtt = Ui.Small(th, "");
        rtt.HorizontalAlignment = HorizontalAlignment.Right;
        var right = Ui.Stack(0, speed, rtt);
        right.VerticalAlignment = VerticalAlignment.Bottom;
        body.Children.Add(Ui.Spread(big, right));
        var bar = new Border { Height = 8, HorizontalAlignment = HorizontalAlignment.Left, Background = Ui.Brush(th.Arc) };
        var track = new Grid { Height = 8, Background = Ui.Brush(th.Track), CornerRadius = new CornerRadius(4), Children = { bar } };
        body.Children.Add(track);
        var path = Ui.Text("", 11.5, th.Muted, font: Theme.Mono, wrap: true);
        body.Children.Add(path);
        var controls = new Region();
        body.Children.Add(controls);

        r.Live(() =>
        {
            if (_s.DetailFlight is not { } t) return;
            var pct = (int)Math.Round(t.Progress);
            big.Text = t.Asking > 0 ? L.T("Asking…") : t.Done ? t.FailureTitle ?? L.T("Done") : $"{pct}%";
            big.FontSize = t.Asking > 0 || t.Done ? 30 : 44;
            big.LineHeight = big.FontSize;
            speed.Text = t.Done || t.Asking > 0 || t.Paused ? "—" : _s.Demo
                ? t.Reach switch { Reach.Lan => "112 MB/s", Reach.Direct => "38 MB/s", _ => "3.1 MB/s" }
                : t.Rate is > 0 ? Format.Rate(t.Rate.Value) : "—";
            rtt.Text = _s.Demo ? t.Reach switch { Reach.Lan => "RTT 2 ms", Reach.Direct => "RTT 31 ms", _ => "RTT 182 ms" } : t.Reach.Route();
            bar.Width = Math.Max(0, track.ActualWidth > 0 ? track.ActualWidth * pct / 100 : 0);
            bar.Background = Ui.Brush(t.Done && t.Failure is null ? th.OkFg : th.Arc);
            path.Foreground = Ui.Brush(t.FailureDetail is null ? th.Muted : th.WarnFg);
            path.Text = t.FailureDetail is { } why ? why : t.Asking > 0 ? L.F("Waiting for %@ to accept on their screen", dn) : _s.Demo
                ? t.Reach switch
                {
                    Reach.Lan => "LAN · 192.168.1.23 · QUIC",
                    Reach.Direct => "Direct · IPv6 240e:3a1::9c · hole punched",
                    _ => "Relay n0 (ap-southeast) · punching a hole…",
                }
                : _s.Device(t.DeviceId) is { LocalSend: true } || t.DeviceId.StartsWith("ls:") ? "LAN · LocalSend · HTTPS"
                : t.Reach switch { Reach.Lan => L.T("LAN · QUIC"), Reach.Direct => L.T("Direct · hole punched · QUIC"), _ => L.F("%@ · trying to go direct…", _s.RelayLabel) };
            controls.Render($"{t.Done}|{t.Paused}|{_s.Settings.Congestion}|{t.Outgoing}", _ =>
            {
                var st = new StackPanel { Spacing = 11 };
                if (!t.Done)
                {
                    st.Children.Add(Ui.HStack(8,
                        Ui.Btn(th, t.Paused ? L.T("Resume") : L.T("Pause"), () => _s.Do(_s.TogglePause)),
                        Ui.Btn(th, L.T("Cancel"), () => _s.Do(_s.CancelShown), Ui.Kind.Danger),
                        t.Outgoing && t.Batch is not null ? Ui.Btn(th, L.T("Send to others"), () => _s.Do(_s.SendToOthers)) : null));
                    st.Children.Add(Ui.Divider(th));
                    st.Children.Add(Ui.Bold(th, L.T("Congestion control")));
                    st.Children.Add(Ui.Seg(th, ["BBR", "Cubic", "Brutal"], (int)_s.Settings.Congestion,
                        i => _s.Do(() => { _s.Settings.Congestion = (CongestionControl)i; _s.ApplyNetwork(); }), name: L.T("Congestion control")));
                    st.Children.Add(Ui.Small(th, _s.Settings.Congestion.Summary()));
                    var upl = Ui.Small(th, _s.Settings.UploadText);
                    st.Children.Add(Ui.Spread(Ui.Bold(th, L.T("Upload limit")), upl));
                    var slider = Ui.Range(th, 10, 100, _s.Settings.UploadLimit, v =>
                    {
                        _s.Settings.UploadLimit = v;
                        upl.Text = _s.Settings.UploadText;
                        _s.ApplyNetwork();
                    }, 316, L.T("Upload limit"));
                    slider.HorizontalAlignment = HorizontalAlignment.Stretch;
                    slider.Width = double.NaN;
                    st.Children.Add(slider);
                }
                else
                {
                    st.Children.Add(Ui.HStack(8,
                        t.Outgoing && t.Batch is not null ? Ui.Btn(th, L.T("Send to others"), () => _s.Do(_s.SendToOthers), Ui.Kind.Primary) : null,
                        !t.Outgoing && _s.History.FirstOrDefault(h => h.Id == t.Id) is { } h && !h.IsText
                            ? Ui.Btn(th, L.T("Show in File Explorer"), () => _s.Do(() => _s.ShowEntry(h))) : null,
                        Ui.Btn(th, L.T("Done"), () => _s.Do(_s.CloseLane))));
                }
                return st;
            });
        });
        track.SizeChanged += (_, _) =>
        {
            if (_s.DetailFlight is { } t) bar.Width = track.ActualWidth * Math.Round(t.Progress) / 100;
        };
        return Card(th, body);
    }
}

/// <summary>A repeating UI-thread timer that only runs while started.</summary>
public sealed class DispatcherTimerLike
{
    private readonly DispatcherTimer _t = new();

    public DispatcherTimerLike(TimeSpan every, Action tick)
    {
        _t.Interval = every;
        _t.Tick += (_, _) => tick();
    }

    public void Start() { if (!_t.IsEnabled) _t.Start(); }
    public void Stop() { if (_t.IsEnabled) _t.Stop(); }
}
