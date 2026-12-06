using System.Numerics;
using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.UI;
using XPath = Microsoft.UI.Xaml.Shapes.Path;

namespace Hopdrop.UI;

/// <summary>
/// The orbit: you in the middle, nearby devices on the inner ring, far ones on
/// the outer ring, arcs with things riding them, and the lane of cards on the right.
/// </summary>
public sealed class StageView : Grid
{
    /// <summary>Room kept on the right for the lane, as in the design's 1200 px stage.</summary>
    public const double LaneReserve = 364;

    private readonly Store _s;
    private readonly CanvasControl _paper;
    private readonly Canvas _orbit = new();
    private readonly Canvas _arcLayer = new() { IsHitTestVisible = false };
    private readonly Ellipse _far = new() { IsHitTestVisible = false }, _near = new() { IsHitTestVisible = false };
    private readonly Border _farLabel = new() { IsHitTestVisible = false }, _nearLabel = new() { IsHitTestVisible = false };
    private readonly Border _relay = new() { IsHitTestVisible = false };
    private readonly XPath _connector = new() { IsHitTestVisible = false };
    private readonly YouView _you;
    private readonly Dictionary<string, BubbleView> _bubbles = [];
    private readonly Dictionary<string, ArcView> _arcs = [];
    private readonly Region _clusters = new();
    private readonly Region _slot = new();
    private readonly Region _visitor = new();
    private readonly Border _toast = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Border _dim = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly LaneView _lane;
    private Theme? _paperTheme;
    private int _toastSerial;
    private bool _animating;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    public StageView(Store store)
    {
        _s = store;
        _paper = StagePaper.Make(() => _s.Theme);
        _you = new YouView(store);
        _lane = new LaneView(store);
        Children.Add(_paper);
        Children.Add(_orbit);
        _orbit.Children.Add(_far);
        _orbit.Children.Add(_near);
        _orbit.Children.Add(_farLabel);
        _orbit.Children.Add(_nearLabel);
        _orbit.Children.Add(_connector);
        _orbit.Children.Add(_arcLayer);
        _orbit.Children.Add(_relay);
        _orbit.Children.Add(_you);
        _orbit.Children.Add(_clusters);
        _orbit.Children.Add(_slot);
        _orbit.Children.Add(_visitor);
        Children.Add(_toast);
        Children.Add(_lane);
        Children.Add(_dim);
        _toast.HorizontalAlignment = HorizontalAlignment.Left;
        _toast.VerticalAlignment = VerticalAlignment.Top;
        _lane.HorizontalAlignment = HorizontalAlignment.Right;
        _lane.Margin = new Thickness(0, 16, 16, 16);
        _lane.Width = 348;
        IsTabStop = false;
        SizeChanged += (_, _) => { _paper.Invalidate(); Render(); };
        Loaded += (_, _) => Render();

        // Files dropped anywhere on the stage go into the pocket.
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

    public LaneView Lane => _lane;

    /// <summary>Where things sit, scaled from the design's 1200 × 550 stage.</summary>
    public readonly struct Geo(double width, double height)
    {
        public readonly double Free = Math.Max(width - LaneReserve, 300);
        public readonly double Scale = Math.Min(Math.Min(Math.Max(width - LaneReserve, 300) / 838, height / 550), 1.25);
        public double Cx => Free / 2 + 20 * Scale;
        public double Cy => Height * 0.495;
        public readonly double Height = height;
        public readonly double Width = width;
        public double NearX => 175 * Scale;
        public double NearY => 118 * Scale;
        public double FarX => 320 * Scale;
        public double FarY => 205 * Scale;
        public Point Center => new(Cx, Cy);
        /// <summary>Where relayed paths bend, top right of the orbit.</summary>
        public Point Relay => new(Cx + 250 * Scale, Cy - 224 * Scale);

        public Point P(Ring ring, double angle)
        {
            var a = angle * Math.PI / 180;
            return ring == Ring.Near
                ? new Point(Math.Round(Cx + NearX * Math.Cos(a)), Math.Round(Cy + NearY * Math.Sin(a)))
                : new Point(Math.Round(Cx + FarX * Math.Cos(a)), Math.Round(Cy + FarY * Math.Sin(a)));
        }
    }

    public Geo Geometry => new(ActualWidth, ActualHeight);

    public void Render()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        var th = _s.Theme;
        var g = Geometry;
        if (!ReferenceEquals(_paperTheme, th))
        {
            _paperTheme = th;
            _paper.Invalidate();
        }

        // Rings.
        void RingShape(Ellipse e, double rx, double ry)
        {
            e.Width = rx * 2;
            e.Height = ry * 2;
            Canvas.SetLeft(e, g.Cx - rx);
            Canvas.SetTop(e, g.Cy - ry);
            e.Stroke = Ui.Brush(th.Ring);
            e.StrokeThickness = th.RingWidth;
            e.StrokeDashArray = Dashes(th.RingDash, th.RingWidth);
        }
        RingShape(_far, g.FarX, g.FarY);
        RingShape(_near, g.NearX, g.NearY);
        RingLabel(_farLabel, th.FarLabel, g.Cx, g.Cy - 224 * g.Scale, th);
        RingLabel(_nearLabel, th.NearLabel, g.Cx, g.Cy - 130 * g.Scale, th);

        // Who sits where.
        var layout = _s.Crowded ? _s.Layout() : null;
        var seated = layout?.Seated ?? _s.RingIds.Select(_s.Device).Where(d => d is not null).Cast<Device>().ToList();
        var positions = seated.ToDictionary(d => d.Id, d => g.P(d.Ring, d.Angle));

        RenderBubbles(seated, positions, th);
        RenderClusters(layout, g, th);
        var slot = g.P(Ring.Far, _s.Crowded ? CrowdLayout.AddAngle : _s.Sam == Store.SamState.Paired ? 40 : 75);
        RenderSlot(slot, th);
        var visitorAt = g.P(Ring.Far, 140);
        RenderVisitor(visitorAt, th);
        RenderArcs(positions, g, th);
        _you.Render(g, th);

        // Relay badge when something goes through a relay.
        var relayOn = _s.LiveFlights.Any(f => f.Reach == Reach.Relay);
        _relay.Visibility = relayOn ? Visibility.Visible : Visibility.Collapsed;
        if (relayOn)
        {
            _relay.Padding = new Thickness(10, 4, 10, 4);
            _relay.CornerRadius = new CornerRadius(99);
            _relay.Background = Ui.Brush(th.WarnBg);
            _relay.Child = Ui.HStack(6, Ui.Icon(Icons.Cloud, 16, th.WarnFg, 2), Ui.Text(_s.RelayLabel, 11, th.WarnFg, FontWeights.Bold));
            _relay.Measure(new Size(400, 100));
            Canvas.SetLeft(_relay, g.Relay.X - _relay.DesiredSize.Width / 2);
            Canvas.SetTop(_relay, g.Relay.Y - _relay.DesiredSize.Height / 2);
        }

        // Connector from what you clicked to its card.
        Point? anchor = _s.ShownLane switch
        {
            Model.Lane.Me => new Point(g.Cx + 46, g.Cy - 30),
            Model.Lane.Invite => new Point(slot.X + 30, slot.Y),
            Model.Lane.Incoming => new Point(visitorAt.X + 30, visitorAt.Y),
            Model.Lane.Detail when _s.DetailFlight is { } f && positions.TryGetValue(f.DeviceId, out var p) => new Point(p.X + 30, p.Y),
            _ => null,
        };
        if (anchor is { } a && !_s.Flipped)
        {
            var end = new Point(ActualWidth - LaneReserve + 14, 44);
            var fig = new PathFigure { StartPoint = a };
            fig.Segments.Add(new BezierSegment { Point1 = new(a.X + 120, a.Y), Point2 = new(end.X - 74, end.Y), Point3 = end });
            var geo = new PathGeometry();
            geo.Figures.Add(fig);
            _connector.Data = geo;
            _connector.Stroke = Ui.Brush(th.Muted.WithAlpha(0.6));
            _connector.StrokeThickness = 1.5;
            _connector.StrokeDashArray = [2, 3.3];
            _connector.Visibility = Visibility.Visible;
        }
        else _connector.Visibility = Visibility.Collapsed;

        RenderToast(g, th);
        _lane.Render();

        _dim.Background = Ui.Brush(Color.FromArgb((byte)(th.Dark ? 102 : 51), 0, 0, 0));
        _dim.Visibility = _s.VisOpen || _s.MoreOpen ? Visibility.Visible : Visibility.Collapsed;

        var animate = _s.LiveFlights.Any(f => f.Asking == 0 && !f.Paused) || (_s.Theme.ArcDash.Length > 0 && _s.LiveFlights.Count > 0);
        SetAnimating(animate);
    }

    private static DoubleCollection? Dashes(double[] dash, double width)
    {
        if (dash.Length == 0 || width <= 0) return null;
        var c = new DoubleCollection();
        foreach (var d in dash) c.Add(Math.Max(d, 0.01) / width);
        return c;
    }

    private static void RingLabel(Border b, string text, double cx, double top, Theme th)
    {
        b.Padding = new Thickness(10, 3, 10, 3);
        b.CornerRadius = new CornerRadius(99);
        b.Background = Ui.Brush(th.LabelBg.WithAlpha(0.7));
        var t = Ui.Text(text.ToUpperInvariant(), 10.5, th.Muted, FontWeights.Bold);
        t.CharacterSpacing = 115;
        b.Child = t;
        b.Measure(new Size(400, 100));
        Canvas.SetLeft(b, cx - b.DesiredSize.Width / 2);
        Canvas.SetTop(b, top);
    }

    // ---- devices ----

    private void RenderBubbles(List<Device> seated, Dictionary<string, Point> positions, Theme th)
    {
        var keep = new HashSet<string>();
        var pocketSent = _s.Pocket?.SentTo ?? [];
        for (int i = 0; i < seated.Count; i++)
        {
            var d = seated[i];
            keep.Add(d.Id);
            if (!_bubbles.TryGetValue(d.Id, out var b))
            {
                b = new BubbleView(_s, d.Id, i);
                _bubbles[d.Id] = b;
                _orbit.Children.Add(b);
            }
            var p = positions[d.Id];
            Canvas.SetLeft(b, p.X - 70);
            Canvas.SetTop(b, p.Y - 34);
            b.Render(d, th, pocketSent.Contains(d.Id));
        }
        foreach (var id in _bubbles.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _orbit.Children.Remove(_bubbles[id]);
            _bubbles.Remove(id);
        }
    }

    private void RenderClusters(CrowdLayout? layout, Geo g, Theme th)
    {
        if (layout is null)
        {
            _clusters.Render("none", _ => null);
            return;
        }
        var sig = $"{th.GetHashCode()}|{g.Width}x{g.Height}|{string.Join(",", layout.Groups.Select(x => x.Owner + x.Ids.Count + x.Angle))}|{layout.Rest.Count}|{layout.Offline.Count}";
        _clusters.Render(sig, _ =>
        {
            var c = new Canvas();
            int i = 0;
            foreach (var grp in layout.Groups)
            {
                var p = g.P(grp.Ring, grp.Angle);
                var icon = _s.Device(grp.Ids[0])?.Icon ?? DeviceIcon.Laptop;
                c.Children.Add(Ui.At(Cluster(th, Ui.Icon(Icons.Of(icon), 26, th.BubIcon, 1.8), grp.Owner, L.F("%lld devices", grp.Ids.Count),
                    () => _s.Do(() => _s.OpenCrowd("owner:" + grp.Owner)), L.F("%@’s %lld devices. Choose one", grp.Owner, grp.Ids.Count), stacked: true, index: i++), p.X - 70, p.Y - 34));
            }
            if (layout.Rest.Count > 0)
            {
                var p = g.P(Ring.Far, CrowdLayout.MoreAngle);
                c.Children.Add(Ui.At(Cluster(th, Ui.Text(L.F("+%lld", layout.Rest.Count), 17, th.Text, FontWeights.ExtraBold), L.T("More nearby"), L.T("Find, pin"),
                    () => _s.Do(() => _s.OpenCrowd(null)), L.F("%lld more devices. Show all", layout.Rest.Count), soft: true, index: 1), p.X - 70, p.Y - 34));
            }
            if (layout.Offline.Count > 0)
            {
                var p = g.P(Ring.Far, CrowdLayout.OffAngle);
                c.Children.Add(Ui.At(Cluster(th, Ui.Text($"{layout.Offline.Count}", 17, th.Muted, FontWeights.ExtraBold), L.F("%lld offline", layout.Offline.Count),
                    L.T("Not taking a seat"), () => _s.Do(() => _s.OpenCrowd("off")), L.F("%lld offline devices. Show them", layout.Offline.Count), dashed: true, index: 2), p.X - 70, p.Y - 34));
            }
            return c;
        });
    }

    private static FrameworkElement Cluster(Theme th, FrameworkElement inner, string name, string sub, Action onClick, string aria,
        bool stacked = false, bool soft = false, bool dashed = false, int index = 0)
    {
        var shape = th.BubbleShape;
        var box = new Grid { Width = 68, Height = 68 };
        if (stacked)
        {
            var back = new Surface { Width = 60, Height = 60, Margin = new Thickness(9, -1, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            back.Look(th.BubbleCorner, th.Bub, new Stroke(1, false, th.Line), null, shape);
            box.Children.Add(back);
        }
        var s = new Surface { Width = 60, Height = 60, Content = Ui.Center(inner) };
        s.Look(th.BubbleCorner, dashed ? Microsoft.UI.Colors.Transparent : soft ? th.Soft : th.Bub,
            dashed ? new Stroke(2, true, th.Muted) : th.BubBorder, dashed ? null : th.BubShadow, shape);
        if (dashed) s.Opacity = 0.8;
        var b = Ui.Bare(s, onClick, aria);
        b.Width = 60;
        b.Height = 60;
        Ui.Center(b);
        box.Children.Add(b);
        Ui.SpringHover(b, box, 1.06f, 0.96f);
        var col = Label(th, name, Ui.Small(th, sub), box);
        Bob(col, index * 0.41);
        return col;
    }

    /// <summary>A bubble with its label underneath, 140 px wide, centered on the bubble.</summary>
    public static StackPanel Label(Theme th, string name, TextBlock status, FrameworkElement bubble)
    {
        bubble.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel { Width = 140, Spacing = 6, Children = { bubble, LabelBox(th, name, status) } };
    }

    /// <summary>The name and status under a bubble: S.devLabel.</summary>
    public static Border LabelBox(Theme th, string name, TextBlock status)
    {
        var nameText = Ui.Display(th, name, 13, 11.5);
        nameText.HorizontalAlignment = HorizontalAlignment.Center;
        status.HorizontalAlignment = HorizontalAlignment.Center;
        status.FontSize = 11;
        return new Border
        {
            Padding = new Thickness(9, 3, 9, 3),
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 10)),
            Background = Ui.Brush(th.LabelBg.WithAlpha(0.5)),
            MaxWidth = 140,
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new StackPanel { Children = { nameText, status } },
            IsHitTestVisible = false,
        };
    }

    /// <summary>The design's `bob`: a slow 5 px float, each bubble a little out of step.</summary>
    public static void Bob(UIElement e, double delay)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        var a = c.CreateScalarKeyFrameAnimation();
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.42f, 0), new Vector2(0.58f, 1));
        a.InsertKeyFrame(0, 0, ease);
        a.InsertKeyFrame(0.5f, -5, ease);
        a.InsertKeyFrame(1, 0, ease);
        a.Duration = TimeSpan.FromSeconds(4.2);
        a.DelayTime = TimeSpan.FromSeconds(delay);
        a.IterationBehavior = AnimationIterationBehavior.Forever;
        if (Motion.Reduced) return;
        v.StartAnimation("Translation.Y", a);
    }

    private void RenderSlot(Point at, Theme th)
    {
        var on = _s.ShownLane == Model.Lane.Invite;
        _slot.Render($"{th.GetHashCode()}|{on}", _ =>
        {
            var s = new Surface { Width = 60, Height = 60, Content = Ui.Center(Ui.Icon(Icons.Plus, 22, th.Text, 1.6)) };
            s.Look(th.BubbleCorner, on ? th.Soft : Microsoft.UI.Colors.Transparent, new Stroke(1.5, true, th.Text.WithAlpha(0.7)), null, th.BubbleShape);
            var b = Ui.Bare(s, () => { Sound.Play(Cue.Tap); _s.Do(() => _s.ToggleLane(Model.Lane.Invite)); }, L.T("Send to someone far away"));
            b.Width = 60;
            b.Height = 60;
            b.Margin = new Thickness(4);
            Ui.Hover(b, s, th.Soft.WithAlpha(0.6));
            Ui.SpringHover(b, s, 1.06f, 0.96f);
            return Label(th, L.T("Someone far away"), Ui.Small(th, L.T("Code · QR · Manual")), b);
        });
        Canvas.SetLeft(_slot, at.X - 70);
        Canvas.SetTop(_slot, at.Y - 34);
    }

    private void RenderVisitor(Point at, Theme th)
    {
        var k = _s.Knock;
        _visitor.Render(k is null ? "none" : $"{th.GetHashCode()}|{k.Id}|{k.DeviceName}|{k.Items.Count}", _ =>
        {
            if (k is null) return null;
            var box = new Grid { Width = 68, Height = 68 };
            var pulse = new Surface { Width = 60, Height = 60 };
            pulse.Look(th.BubbleCorner, Microsoft.UI.Colors.Transparent, new Stroke(2, false, th.WarnFg), null, th.BubbleShape);
            Ui.Center(pulse);
            box.Children.Add(pulse);
            Pulse(pulse, 1.6, 0);
            var s = new Surface { Width = 60, Height = 60, Content = Ui.Center(Ui.Icon(Icons.Of(k.Icon), 26, th.BubIcon, 1.7)) };
            s.Look(th.BubbleCorner, th.Bub, new Stroke(2, false, th.WarnFg), th.BubShadow, th.BubbleShape);
            var b = Ui.Bare(s, () => _s.Do(() => _s.Lane = Model.Lane.Incoming), L.F("%@ wants to send you files", k.DeviceName));
            b.Width = 60;
            b.Height = 60;
            Ui.Center(b);
            box.Children.Add(b);
            Ui.SpringHover(b, s, 1.06f, 0.96f);
            var col = Label(th, k.DeviceName, Ui.Text(L.F("Knocking · %lld items", k.Items.Count), 11.5, th.WarnFg, FontWeights.SemiBold), box);
            Land(col);
            return col;
        });
        Canvas.SetLeft(_visitor, at.X - 70);
        Canvas.SetTop(_visitor, at.Y - 34);
    }

    /// <summary>The design's `pulse`: a ring that grows and fades, forever.</summary>
    public static void Pulse(FrameworkElement e, double seconds, double delay, float to = 1.85f, float from = 0.6f)
    {
        if (Motion.Reduced) { e.Opacity = 0; return; }
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        void Center() => v.CenterPoint = new Vector3((float)e.Width / 2, (float)e.Height / 2, 0);
        Center();
        e.SizeChanged += (_, _) => v.CenterPoint = new Vector3((float)e.ActualWidth / 2, (float)e.ActualHeight / 2, 0);
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1));
        var scale = c.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0, Vector3.One, ease);
        scale.InsertKeyFrame(1, new Vector3(to, to, 1), ease);
        scale.Duration = TimeSpan.FromSeconds(seconds);
        scale.DelayTime = TimeSpan.FromSeconds(delay);
        scale.IterationBehavior = AnimationIterationBehavior.Forever;
        var fade = c.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, from, ease);
        fade.InsertKeyFrame(1, 0, ease);
        fade.Duration = scale.Duration;
        fade.DelayTime = scale.DelayTime;
        fade.IterationBehavior = AnimationIterationBehavior.Forever;
        v.Opacity = 0;
        v.StartAnimation("Scale", scale);
        v.StartAnimation("Opacity", fade);
    }

    /// <summary>The design's `land`: dropping in from above with a bounce.</summary>
    public static void Land(UIElement e)
    {
        if (Motion.Reduced) return;
        ElementCompositionPreview.SetIsTranslationEnabled(e, true);
        var v = ElementCompositionPreview.GetElementVisual(e);
        var c = v.Compositor;
        var ease = c.CreateCubicBezierEasingFunction(new Vector2(0.3f, 1.4f), new Vector2(0.5f, 1));
        var a = c.CreateScalarKeyFrameAnimation();
        a.InsertKeyFrame(0, -160);
        a.InsertKeyFrame(1, 0, ease);
        a.Duration = TimeSpan.FromSeconds(0.7);
        var f = c.CreateScalarKeyFrameAnimation();
        f.InsertKeyFrame(0, 0);
        f.InsertKeyFrame(0.6f, 1);
        f.InsertKeyFrame(1, 1);
        f.Duration = a.Duration;
        v.StartAnimation("Translation.Y", a);
        v.StartAnimation("Opacity", f);
    }

    // ---- arcs ----

    private void RenderArcs(Dictionary<string, Point> positions, Geo g, Theme th)
    {
        var keep = new HashSet<string>();
        foreach (var f in _s.LiveFlights)
        {
            if (!positions.TryGetValue(f.DeviceId, out var p)) continue;
            keep.Add(f.Id);
            if (!_arcs.TryGetValue(f.Id, out var a))
            {
                a = new ArcView();
                _arcs[f.Id] = a;
                _arcLayer.Children.Add(a.Path);
                _arcLayer.Children.Add(a.Packet);
            }
            a.Update(f, p, g, th);
        }
        foreach (var id in _arcs.Keys.Where(k => !keep.Contains(k)).ToList())
        {
            _arcLayer.Children.Remove(_arcs[id].Path);
            _arcLayer.Children.Remove(_arcs[id].Packet);
            _arcs.Remove(id);
        }
    }

    private void SetAnimating(bool on)
    {
        if (on == _animating) return;
        _animating = on;
        if (on) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, object e)
    {
        var t = _clock.Elapsed.TotalSeconds;
        foreach (var a in _arcs.Values) a.Frame(t);
    }

    // ---- toast ----

    private void RenderToast(Geo g, Theme th)
    {
        if (_s.Toast is not { } text)
        {
            _toast.Visibility = Visibility.Collapsed;
            return;
        }
        _toast.Visibility = Visibility.Visible;
        _toast.Padding = new Thickness(16, 8, 16, 8);
        _toast.CornerRadius = new CornerRadius(th.Pill ? 18 : th.Ctrl);
        _toast.Background = Ui.Brush(th.Text);
        _toast.Child = Ui.Text(text, 13, th.Win.Opaque(), FontWeights.SemiBold, trim: false);
        _toast.Margin = new Thickness(0);
        _toast.Measure(new Size(2000, 100));
        var w = _toast.DesiredSize.Width;
        _toast.Margin = new Thickness(Math.Max(8, Math.Min(g.Cx - w / 2, ActualWidth - w - 8)), 12, 0, 0);
        if (_toastSerial != _s.ToastSerial)
        {
            _toastSerial = _s.ToastSerial;
            if (!Motion.Reduced)
            {
                ElementCompositionPreview.SetIsTranslationEnabled(_toast, true);
                var v = ElementCompositionPreview.GetElementVisual(_toast);
                var c = v.Compositor;
                var a = c.CreateScalarKeyFrameAnimation();
                a.InsertKeyFrame(0, -14);
                a.InsertKeyFrame(1, 0, c.CreateCubicBezierEasingFunction(new Vector2(0, 0), new Vector2(0.58f, 1)));
                a.Duration = TimeSpan.FromSeconds(0.25);
                v.StartAnimation("Translation.Y", a);
            }
        }
    }
}

/// <summary>Whether to keep things still: Windows' "Animation effects" setting.</summary>
public static class Motion
{
    public static bool Reduced { get; set; }
}

/// <summary>One device on the orbit: its bubble, progress ring, badge and label.</summary>
public sealed class BubbleView : StackPanel
{
    private readonly Store _s;
    private readonly string _id;
    private readonly Grid _box = new() { Width = 68, Height = 68 };
    private readonly XPath _track = new() { IsHitTestVisible = false };
    private readonly XPath _prog = new() { IsHitTestVisible = false };
    private readonly XPath _dragRing = new() { IsHitTestVisible = false };
    private readonly Surface _bubble = new() { Width = 60, Height = 60 };
    private readonly Button _button;
    private readonly Border _badge;
    private readonly Region _label = new();
    private string? _lookSig;

    public BubbleView(Store store, string id, int index)
    {
        _s = store;
        _id = id;
        Width = 140;
        Spacing = 6;
        _button = Ui.Bare(_bubble, () => _s.Do(() => _s.Send(_id)), "");
        _button.Width = 60;
        _button.Height = 60;
        Ui.Center(_button);
        _badge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, -2, -2, 0),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        _dragRing.Margin = new Thickness(-7);
        // The ring goes above the bubble, so the bubble's shadow can't cover it.
        _box.Children.Add(_button);
        _box.Children.Add(_track);
        _box.Children.Add(_prog);
        _box.Children.Add(_dragRing);
        _box.Children.Add(_badge);
        _box.HorizontalAlignment = HorizontalAlignment.Center;
        // macOS: the bubble springs to 1.06 under the pointer and while something is dragged over it.
        Ui.SpringHover(_button, _box, 1.06f, 0.96f);
        _button.DragEnter += (_, _) => Grow(1.06f);
        _button.DragLeave += (_, _) => Grow(1);
        _button.Drop += (_, _) => Grow(1);
        Children.Add(_box);
        Children.Add(_label);
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        StageView.Bob(this, index * 0.37);

        _button.AllowDrop = true;
        _button.DragOver += (_, e) =>
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = L.F("%@ to %@", _s.Verb, _s.NameOf(_id));
            e.Handled = true;
        };
        _button.Drop += async (_, e) =>
        {
            e.Handled = true;
            var key = _s.Dragging;
            if (e.DataView.Contains(StandardDataFormats.Text))
            {
                var text = await e.DataView.GetTextAsync();
                if (text.StartsWith("hopdrop:")) key = text[8..];
            }
            if (key is not null)
            {
                _s.Do(() => _s.Send(_id, _s.DraggedBatch(key)));
                return;
            }
            if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                var items = await e.DataView.GetStorageItemsAsync();
                _s.AddFiles(items.Select(i => i.Path).Where(p => p.Length > 0).ToList());
                _s.Do(() => _s.Send(_id));
            }
        };
    }

    private void Grow(float s)
    {
        var v = ElementCompositionPreview.GetElementVisual(_box);
        v.CenterPoint = new Vector3(34, 34, 0);
        if (Motion.Reduced) return;
        var a = v.Compositor.CreateSpringVector3Animation();
        a.FinalValue = new Vector3(s, s, 1);
        a.DampingRatio = 0.5f;
        a.Period = TimeSpan.FromMilliseconds(40);
        v.StartAnimation("Scale", a);
    }

    public void Render(Device d, Theme th, bool got)
    {
        var f = _s.LastFlight(_id);
        var blocked = _s.IsBlocked(d);
        var off = _s.IsUnavailable(d);
        var active = f is { Done: false };
        string status = L.F("%@ · %@", d.Kind, d.Reach.Label());
        var color = th.Muted;
        var bold = false;
        if (d.LocalSend && !_s.Settings.LocalSend) status = L.T("LocalSend is off");
        if (blocked) status = _s.Settings.Reach == ReachMode.LocalOnly ? L.T("Outside this network") : L.T("Needs the relay");
        if (active)
        {
            var pct = (int)Math.Round(f!.Progress);
            status = f.Asking > 0 ? L.T("Asking…") : f.Paused ? L.F("Paused · %lld%%", pct) : L.F("%lld%% · %@", pct, Speed(f));
            color = th.Ink;
            bold = true;
        }
        else if (f is { Done: true })
        {
            if (f.FailureTitle is { } why) { status = why; color = th.WarnFg; }
            else { status = f.Outgoing ? L.T("Landed ✓") : L.T("Received ✓"); color = th.OkFg; }
        }

        var far = d.Ring == Ring.Far && th.BubFarBorder is not null;
        var dragTarget = _s.Dragging is not null && !off && !got;
        var lookSig = $"{th.GetHashCode()}|{d.Icon}|{far}|{off}|{d.Paired}";
        if (lookSig != _lookSig)
        {
            // As on macOS: right-click a paired device to forget it.
            if (d.Paired && !d.LocalSend)
            {
                var name = d.Name;
                Flyout? menu = null;
                menu = Menus.Flyout(Menus.Card(th, Menus.Action(th, L.T("Forget…"), () =>
                {
                    menu?.Hide();
                    _s.Do(() => _s.Confirm = new Confirmation.ForgetDevice(_id, name));
                }, danger: true), 160), Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom);
                _button.ContextFlyout = menu;
            }
            else _button.ContextFlyout = null;
            _lookSig = lookSig;
            _bubble.Content = Ui.Center(Ui.Icon(Icons.Of(d.Icon), 26, th.BubIcon, 1.7));
            _bubble.Look(th.BubbleCorner, th.Bub, far ? th.BubFarBorder!.Value : th.BubBorder, th.BubShadow, th.BubbleShape);
            _bubble.Opacity = off ? 0.45 : 1;
            var ring = Shapes.Outline(th.BubbleShape, th.BubbleCorner + 4, 2, 2, 64, 64);
            _track.Data = ring;
            _prog.Data = Shapes.Outline(th.BubbleShape, th.BubbleCorner + 4, 2, 2, 64, 64);
            _track.StrokeThickness = 4;
            _prog.StrokeThickness = 4;
            _dragRing.Data = Shapes.Outline(th.BubbleShape, th.BubbleCorner + 8, 1, 1, 80, 80);
            _dragRing.StrokeThickness = 2;
            _dragRing.StrokeDashArray = [3, 2];
            _badge.Background = Ui.Brush(th.OkFg);
            _badge.BorderBrush = Ui.Brush(th.Win.Opaque());
            _badge.BorderThickness = new Thickness(2);
            _badge.Child = Ui.Center(Ui.Text(L.T("✓"), 11, th.Win.Opaque(), FontWeights.ExtraBold));
        }
        _track.Stroke = Ui.Brush(th.Track);
        _prog.Stroke = Ui.Brush(th.Arc);
        var showProg = active && f!.Asking == 0;
        _track.Visibility = _prog.Visibility = showProg ? Visibility.Visible : Visibility.Collapsed;
        if (showProg)
        {
            var len = Shapes.Perimeter(th.BubbleShape, th.BubbleCorner + 4, 64, 64) / 4;
            var on = Math.Max(0.001, len * f!.Progress / 100);
            _prog.StrokeDashArray = [on, len + 1];
        }
        _dragRing.Stroke = Ui.Brush(th.Accent);
        _dragRing.Visibility = dragTarget ? Visibility.Visible : Visibility.Collapsed;
        _badge.Visibility = got ? Visibility.Visible : Visibility.Collapsed;

        AutomationProperties.SetName(_button, off ? L.F("%@, unavailable", d.Name) : got ? L.F("%@, already has this batch", d.Name) : L.F("%@ your pocket to %@", th.Verb, d.Name));
        ToolTipService.SetToolTip(_button, AutomationProperties.GetName(_button));

        _label.Render($"{th.GetHashCode()}|{d.Name}|{status}|{color}|{bold}", _ =>
        {
            var st = Ui.Text(status, 11, color, bold ? FontWeights.SemiBold : FontWeights.Normal);
            return StageView.LabelBox(th, d.Name, st);
        });
    }

    private string Speed(Flight f)
    {
        if (!_s.Demo) return f.Rate is > 0 ? Format.Rate(f.Rate.Value) : L.T("starting");
        return f.Reach switch { Reach.Lan => "112 MB/s", Reach.Direct => "38 MB/s", _ => "3.1 MB/s" };
    }
}

/// <summary>An arc from you to a device, and the style's glyph riding it.</summary>
public sealed class ArcView
{
    public XPath Path { get; } = new() { IsHitTestVisible = false, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeDashCap = PenLineCap.Round };
    public Canvas Packet { get; } = new() { Width = 20, Height = 20, IsHitTestVisible = false };
    private Point[] _pts = [];
    private bool _moving, _paused, _dashed;
    private double _duration = 1.5, _phase, _pausedAt;
    private double _dashLen;
    private string? _glyphSig;

    public void Update(Flight f, Point p, StageView.Geo g, Theme th)
    {
        var c = g.Center;
        Point[] pts;
        if (f.Reach == Reach.Relay)
        {
            var r = g.Relay;
            var s = g.Scale;
            var q1 = new Point((c.X + r.X) / 2 - 40 * s, r.Y - 10 * s);
            var q2 = new Point(r.X + 70 * s, Math.Round((r.Y + p.Y) / 2) - 20 * s);
            pts = f.Outgoing ? [c, q1, r, q2, p] : [p, q2, r, q1, c];
        }
        else
        {
            var q = new Point(Math.Round((c.X + p.X) / 2), Math.Round(Math.Min(c.Y, p.Y) - 80 * g.Scale));
            pts = f.Outgoing ? [c, q, p] : [p, q, c];
        }
        _pts = pts;
        var fig = new PathFigure { StartPoint = pts[0] };
        for (int i = 1; i + 1 < pts.Length; i += 2)
            fig.Segments.Add(new QuadraticBezierSegment { Point1 = pts[i], Point2 = pts[i + 1] });
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        Path.Data = geo;
        Path.Stroke = Ui.Brush(th.Arc);
        Path.StrokeThickness = th.ArcWidth;
        double[] dash = f.Asking > 0 ? [4, 8] : th.ArcDash;
        _dashed = dash.Length > 0;
        _dashLen = dash.Sum() / th.ArcWidth;
        if (_dashed)
        {
            var dc = new DoubleCollection();
            foreach (var d in dash) dc.Add(Math.Max(d, 0.01) / th.ArcWidth);
            Path.StrokeDashArray = dc;
        }
        else Path.StrokeDashArray = null;
        Path.Opacity = f.Asking > 0 || f.Paused ? 0.45 : 0.9;

        var glyphSig = $"{th.GetHashCode()}";
        if (glyphSig != _glyphSig)
        {
            _glyphSig = glyphSig;
            Packet.Children.Clear();
            Packet.Children.Add(Ui.Glyph(th, 20));
        }
        _moving = f.Asking == 0;
        _duration = f.Reach switch { Reach.Lan => 0.9, Reach.Direct => 1.5, _ => 2.6 };
        if (f.Paused && !_paused) _pausedAt = _phase;
        _paused = f.Paused;
        Packet.Visibility = _moving ? Visibility.Visible : Visibility.Collapsed;
        if (_moving) Place(_phase);
    }

    public void Frame(double seconds)
    {
        if (_moving && !_paused)
        {
            _phase = (seconds / _duration) % 1;
            Place(_phase);
            if (_dashed && !Motion.Reduced) Path.StrokeDashOffset = -(seconds / 1.2 * 44 / Path.StrokeThickness) % (_dashLen * 100);
        }
        else if (_paused) Place(_pausedAt);
    }

    private void Place(double phase)
    {
        if (_pts.Length < 3) return;
        // ease-in-out over the whole path.
        var u = phase < 0.5 ? 2 * phase * phase : 1 - Math.Pow(-2 * phase + 2, 2) / 2;
        var segs = (_pts.Length - 1) / 2;
        var x = u * segs;
        var i = Math.Min((int)x, segs - 1);
        var t = x - i;
        var a = _pts[2 * i];
        var b = _pts[2 * i + 1];
        var c = _pts[2 * i + 2];
        var mt = 1 - t;
        var px = mt * mt * a.X + 2 * mt * t * b.X + t * t * c.X;
        var py = mt * mt * a.Y + 2 * mt * t * b.Y + t * t * c.Y;
        Canvas.SetLeft(Packet, px - 10);
        Canvas.SetTop(Packet, py - 10);
    }
}

/// <summary>You, in the middle: the logo, the pulses while visible, total progress, and the label.</summary>
public sealed class YouView : Canvas
{
    private readonly Store _s;
    private readonly Region _look = new();
    private readonly XPath _track = new() { IsHitTestVisible = false };
    private readonly XPath _prog = new() { IsHitTestVisible = false };
    private readonly Region _label = new();

    public YouView(Store s)
    {
        _s = s;
        Width = 120;
        Height = 120;
        Children.Add(_track);
        Children.Add(_prog);
        Children.Add(_look);
        Children.Add(_label);
        Canvas.SetLeft(_track, 6);
        Canvas.SetTop(_track, 6);
        Canvas.SetLeft(_prog, 6);
        Canvas.SetTop(_prog, 6);
    }

    public void Render(StageView.Geo g, Theme th)
    {
        Canvas.SetLeft(this, g.Cx - 60);
        Canvas.SetTop(this, g.Cy - 60);
        var visible = _s.Settings.Visibility != DeviceVisibility.Hidden;
        _look.Render($"{th.GetHashCode()}|{visible}", _ =>
        {
            var root = new Canvas { Width = 120, Height = 120 };
            if (visible)
            {
                for (int i = 0; i < 2; i++)
                {
                    var p = new Border
                    {
                        Width = 92,
                        Height = 92,
                        CornerRadius = new CornerRadius(30),
                        BorderBrush = Ui.Brush(th.C1),
                        BorderThickness = new Thickness(2),
                        IsHitTestVisible = false,
                    };
                    Canvas.SetLeft(p, 14);
                    Canvas.SetTop(p, 14);
                    root.Children.Add(p);
                    StageView.Pulse(p, 2.8, i * 1.4);
                }
            }
            var logo = Ui.Logo(th, 92);
            var b = Ui.Bare(logo, () => { Sound.Play(Cue.Tap); _s.Do(() => _s.ToggleLane(Model.Lane.Me)); }, L.T("This PC: receive files"), L.T("Receive files"));
            b.Width = 92;
            b.Height = 92;
            b.Opacity = visible ? 1 : 0.55;
            AddShadow(logo);
            Ui.SpringHover(b, logo, 1.04f, 0.97f);
            Canvas.SetLeft(b, 14);
            Canvas.SetTop(b, 14);
            root.Children.Add(b);
            return root;
        });

        var total = _s.TotalProgress;
        _track.Visibility = _prog.Visibility = total is null ? Visibility.Collapsed : Visibility.Visible;
        if (total is { } t)
        {
            _track.Data = Shapes.RoundRect(4, 4, 100, 100, 26);
            _prog.Data = Shapes.RoundRect(4, 4, 100, 100, 26);
            _track.Stroke = Ui.Brush(th.Track);
            _prog.Stroke = Ui.Brush(th.Arc);
            _track.StrokeThickness = _prog.StrokeThickness = 8;
            _track.Opacity = _prog.Opacity = 0.9;
            var len = Shapes.Perimeter(BubbleShape.Rounded, 26, 100, 100) / 8;
            _prog.StrokeDashArray = [Math.Max(0.001, len * t / 100), len + 1];
        }

        var sub = visible ? L.F("%@ · %@", _s.DeviceName, _s.Settings.Visibility == DeviceVisibility.Everyone ? L.T("visible") : L.T("paired only")) : L.T("Hidden");
        _label.Render($"{th.GetHashCode()}|{sub}", _ =>
        {
            var you = Ui.Display(th, L.T("You"), 13, 11.5);
            you.HorizontalAlignment = HorizontalAlignment.Center;
            var s = Ui.Small(th, sub);
            s.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border
            {
                Padding = new Thickness(10, 3, 10, 3),
                CornerRadius = new CornerRadius(10),
                Background = Ui.Brush(th.LabelBg),
                Child = new StackPanel { Children = { you, s } },
                IsHitTestVisible = false,
            };
            return b;
        });
        _label.Measure(new Size(400, 100));
        Canvas.SetLeft(_label, 60 - _label.DesiredSize.Width / 2);
        Canvas.SetTop(_label, 118);
    }

    private static void AddShadow(FrameworkElement logo)
    {
        // filter: drop-shadow(0 6px 10px rgba(0,0,0,0.2)) under the rounded square.
        var host = new Canvas { Width = 92, Height = 92, IsHitTestVisible = false };
        if (logo is Canvas c) c.Children.Insert(0, host);
        var mask = new Rectangle { Width = 92, Height = 92, RadiusX = 24 * 0.92, RadiusY = 24 * 0.92, Fill = Ui.Brush(Microsoft.UI.Colors.Black), Opacity = 0 };
        host.Children.Add(mask);
        host.Loaded += (_, _) =>
        {
            var comp = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var sprite = comp.CreateSpriteVisual();
            sprite.Size = new Vector2(84, 84);
            sprite.Offset = new Vector3(4, 4, 0);
            var shadow = comp.CreateDropShadow();
            shadow.BlurRadius = 10;
            shadow.Offset = new Vector3(0, 6, 0);
            shadow.Color = Color.FromArgb(255, 0, 0, 0);
            shadow.Opacity = 0.2f;
            shadow.Mask = mask.GetAlphaMask();
            sprite.Shadow = shadow;
            ElementCompositionPreview.SetElementChildVisual(host, sprite);
        };
    }
}
