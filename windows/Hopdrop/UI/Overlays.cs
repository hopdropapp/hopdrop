using System.Numerics;
using Hopdrop.Model;
using Hopdrop.Theming;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Composition;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>Things above the window: the shelf and text pop-outs, confirmations, and the look wipe.</summary>
public sealed class Overlays : Grid
{
    private readonly Store _s;
    private readonly Region _shelf = new();
    private readonly Region _composer = new();
    private readonly Region _confirm = new();
    private TextBox? _draft;

    public Overlays(Store s)
    {
        _s = s;
        Children.Add(_shelf);
        Children.Add(_composer);
        Children.Add(_confirm);
        _shelf.HorizontalAlignment = HorizontalAlignment.Left;
        _shelf.VerticalAlignment = VerticalAlignment.Bottom;
        _shelf.Margin = new Thickness(314, 0, 0, 84);
        _composer.HorizontalAlignment = HorizontalAlignment.Left;
        _composer.VerticalAlignment = VerticalAlignment.Bottom;
        _composer.Margin = new Thickness(16, 0, 0, 84);
    }

    public void Render()
    {
        var th = _s.Theme;
        RenderShelf(th);
        _composer.Render(_s.TextOpen ? $"{th.GetHashCode()}|open" : "closed", _ =>
        {
            if (!_s.TextOpen) { _draft = null; return null; }
            return Pop(Composer(th));
        });
        _confirm.Render(_s.Confirm is { } c ? $"{th.GetHashCode()}|{c}" : "none", _ => _s.Confirm is { } cc ? Confirm(th, cc) : null);
        // Only the open parts take clicks.
        IsHitTestVisible = _s.ShelfOpen || _s.TextOpen || _s.Confirm is not null;
    }

    /// <summary>Where the shelf's "all" tile is, so the shelf can grow out of it.</summary>
    public Func<FrameworkElement?>? ShelfTile { get; set; }

    private FrameworkElement? _shelfCard;
    private Vector3? _growFrom;
    private bool _shelfShown;
    private string? _shelfSig;

    /// <summary>
    /// The shelf grows out of the middle of the "all" tile and shrinks back
    /// into it, as on macOS: from 8 % with a little spring, fading as it goes.
    /// </summary>
    private void RenderShelf(Theme th)
    {
        var open = _s.ShelfOpen && _s.Shelf.Count > 0;
        var sig = $"{th.GetHashCode()}|{string.Join(";", _s.Shelf.Select(b => b.Id + b.SentTo.Count))}";
        if (open)
        {
            if (!_shelfShown)
            {
                _shelfShown = true;
                _shelfSig = sig;
                _shelfCard = Shelf(th);
                _shelf.Child = _shelfCard;
                var card = _shelfCard;
                card.Opacity = 0;
                card.Loaded += (_, _) => Grow(card, true, null);
            }
            else if (sig != _shelfSig)
            {
                // Its contents changed while open: redraw in place.
                _shelfSig = sig;
                _shelfCard = Shelf(th);
                _shelf.Child = _shelfCard;
            }
        }
        else if (_shelfShown)
        {
            _shelfShown = false;
            var card = _shelfCard;
            if (card is null) { _shelf.Child = null; return; }
            Grow(card, false, () =>
            {
                // Unless it was opened again meanwhile.
                if (!_shelfShown && _shelf.Child == card) _shelf.Child = null;
            });
        }
    }

    private void Grow(FrameworkElement card, bool opening, Action? done)
    {
        var v = ElementCompositionPreview.GetElementVisual(card);
        if (Motion.Reduced || card.ActualWidth <= 0)
        {
            card.Opacity = 1;
            v.Opacity = opening ? 1 : 0;
            done?.Invoke();
            return;
        }
        card.Opacity = 1;
        // The middle of the tile, in the card's own coordinates.
        var center = _growFrom ?? new Vector3(0, (float)card.ActualHeight, 0);
        // Shrinking goes back to where it grew from: the tile is being redrawn by then.
        if (opening && ShelfTile?.Invoke() is { XamlRoot: not null, ActualWidth: > 0 } tile)
        {
            try
            {
                var p = tile.TransformToVisual(card).TransformPoint(new Windows.Foundation.Point(tile.ActualWidth / 2, tile.ActualHeight / 2));
                center = new Vector3((float)p.X, (float)p.Y, 0);
                _growFrom = center;
            }
            catch { }
        }
        var c = v.Compositor;
        v.CenterPoint = center;
        var scale = c.CreateVector3KeyFrameAnimation();
        var fade = c.CreateScalarKeyFrameAnimation();
        if (opening)
        {
            // spring(duration 0.25, bounce 0.2): a touch past full size, then settle.
            scale.InsertKeyFrame(0, new Vector3(0.08f, 0.08f, 1));
            scale.InsertKeyFrame(1, Vector3.One, c.CreateCubicBezierEasingFunction(new(0.25f, 1f), new(0.5f, 1.08f)));
            scale.Duration = TimeSpan.FromSeconds(0.3);
            fade.InsertKeyFrame(0, 0);
            fade.InsertKeyFrame(1, 1, c.CreateCubicBezierEasingFunction(new(0, 0), new(0.58f, 1)));
            fade.Duration = TimeSpan.FromSeconds(0.18);
        }
        else
        {
            scale.InsertKeyFrame(1, new Vector3(0.08f, 0.08f, 1), c.CreateCubicBezierEasingFunction(new(0.4f, 0), new(1, 1)));
            scale.Duration = TimeSpan.FromSeconds(0.2);
            fade.InsertKeyFrame(0.4f, 1);
            fade.InsertKeyFrame(1, 0);
            fade.Duration = scale.Duration;
        }
        var batch = c.CreateScopedBatch(Microsoft.UI.Composition.CompositionBatchTypes.Animation);
        v.StartAnimation("Scale", scale);
        v.StartAnimation("Opacity", fade);
        batch.End();
        if (done is not null) batch.Completed += (_, _) => done();
    }

    private static UIElement Pop(FrameworkElement e)
    {
        if (Motion.Reduced) return e;
        e.Loaded += (_, _) =>
        {
            var v = ElementCompositionPreview.GetElementVisual(e);
            var c = v.Compositor;
            v.CenterPoint = new Vector3(0, (float)e.ActualHeight, 0);
            var s = c.CreateVector3KeyFrameAnimation();
            s.InsertKeyFrame(0, new Vector3(0.6f, 0.6f, 1));
            s.InsertKeyFrame(1, Vector3.One, c.CreateCubicBezierEasingFunction(new(0, 0), new(0.58f, 1)));
            s.Duration = TimeSpan.FromSeconds(0.2);
            var o = c.CreateScalarKeyFrameAnimation();
            o.InsertKeyFrame(0, 0);
            o.InsertKeyFrame(1, 1);
            o.Duration = s.Duration;
            v.StartAnimation("Scale", s);
            v.StartAnimation("Opacity", o);
        };
        return e;
    }

    private FrameworkElement Shelf(Theme th)
    {
        var n = _s.Shelf.Count;
        var list = new StackPanel();
        foreach (var b in _s.Shelf)
        {
            var icon = new Border
            {
                Width = 32,
                Height = 30,
                CornerRadius = new CornerRadius(6),
                Background = Ui.Brush(b.IsText ? th.C2.Opaque() : th.C1.Opaque()),
                Child = Ui.Center(Ui.Text(b.Ext(0), 9, b.IsText ? th.C2Text : Microsoft.UI.Colors.White, FontWeights.ExtraBold)),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var line = b.SentTo.Count > 0 ? L.F("%@ · sent to %@", b.Meta, string.Join(", ", b.SentTo.Select(_s.NameOf))) : L.F("%@ · not sent yet", b.Meta);
            var text = Ui.Stack(0, Ui.Bold(th, b.Name), Ui.Text(line, 11.5, b.SentTo.Count > 0 ? th.OkFg : th.Muted));
            var main = Ui.HStack(10, icon, text);
            main.Padding = new Thickness(2, 8, 2, 8);
            var pick = Ui.Row(main, () => _s.Do(() => _s.PickFromShelf(b)), th.Field.Opaque(), 6, b.Name);
            ToolTipService.SetToolTip(pick, L.T("Put in pocket, or drag onto a bubble"));
            pick.CanDrag = true;
            pick.DragStarting += (_, a) => { a.Data.SetText("hopdrop:k:" + b.Id); _s.Do(() => _s.Dragging = "k:" + b.Id); };
            pick.DropCompleted += (_, _) => _s.Do(() => _s.Dragging = null);
            var x = Ui.Row(Ui.Center(Ui.Text("×", 16, th.Muted, FontWeights.ExtraBold)), () => _s.Do(() => _s.Confirm = new Confirmation.ShelfItem(b.Id, b.Name)), th.Track, 8, L.F("Remove %@ from the shelf", b.Name));
            x.Width = 28;
            x.Height = 28;
            var g = Ui.Spread(pick, x, 4);
            g.BorderBrush = Ui.Brush(th.Line);
            g.BorderThickness = new Thickness(0, 0, 0, 1);
            list.Children.Add(g);
        }
        var body = Ui.Stack(10,
            Ui.CardHead(th, L.F("Shelf · %lld batches", n), () => _s.Do(() => _s.ShelfOpen = false)),
            new ScrollViewer { Content = list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            Ui.Spread(Ui.Small(th, L.T("Removing keeps files and History")), Ui.Btn(th, L.T("Clear shelf"), () => _s.Do(() => _s.Confirm = new Confirmation.ShelfAll(_s.Shelf.Count)), Ui.Kind.Small)));
        var card = Ui.Popover(th, body);
        card.Width = 340;
        return card;
    }

    private FrameworkElement Composer(Theme th)
    {
        var count = Ui.Small(th, _s.TextDraft.Length > 0 ? L.F("%lld characters", _s.TextDraft.Length) : L.T("Arrives as copyable text"));
        _draft = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 96,
            PlaceholderText = L.T("Type or paste. It arrives as text they can copy, not as a file."),
            Text = _s.TextDraft,
            FontSize = 13.5,
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 10)),
            Padding = new Thickness(10),
            IsSpellCheckEnabled = true,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_draft, L.T("Text to send"));
        Ui.StyleField(th, _draft);
        _draft.TextChanged += (_, _) =>
        {
            _s.TextDraft = _draft.Text;
            count.Text = _draft.Text.Length > 0 ? L.F("%lld characters", _draft.Text.Length) : L.T("Arrives as copyable text");
        };
        _draft.KeyDown += (_, e) =>
        {
            var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (e.Key == Windows.System.VirtualKey.Enter && ctrl) { e.Handled = true; _s.Do(_s.PutText); }
        };
        _draft.Loaded += (_, _) => _draft.Focus(FocusState.Programmatic);
        var put = Ui.Btn(th, L.T("Put in pocket"), () => _s.Do(_s.PutText), Ui.Kind.Primary, tip: "Ctrl+Enter");
        var body = Ui.Stack(10, Ui.CardHead(th, L.T("Text"), () => _s.Do(() => _s.TextOpen = false)), _draft, Ui.Spread(count, put));
        var card = Ui.Popover(th, body);
        card.Width = 340;
        return card;
    }

    private UIElement Confirm(Theme th, Confirmation c)
    {
        var icon = new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Background = Ui.Brush(c.Destructive ? th.WarnBg : th.Soft),
            Child = c.Destructive ? Ui.Center(Ui.Icon(Icons.Trash, 22, th.WarnFg, 2))
                : c is Confirmation.Relaunch ? Ui.Center(Ui.Icon(Icons.Globe, 22, th.SoftText, 1.9)) : Ui.Center(Ui.Glyph(th, 22)),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var title = Ui.Display(th, c.Title, 16, 14);
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.TextAlignment = TextAlignment.Center;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var body = Ui.Text(c.Body, 12.5, th.Muted, wrap: true);
        body.TextAlignment = TextAlignment.Center;
        body.Margin = new Thickness(0, 0, 0, 6);
        Button Btn(string label, Color bg, Color fg, Stroke stroke, Action run)
        {
            var s = new Surface { Height = 32, Content = Ui.Center(Ui.Text(label, 13, fg, FontWeights.SemiBold)) };
            s.Look(Math.Min(th.Ctrl, 10), bg, stroke);
            var b = Ui.Bare(s, run, label);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            return b;
        }
        var cancel = Btn(L.T("Cancel"), th.Field, th.Text, th.SoftBtnBorder, () => _s.Do(() => _s.Confirm = null));
        var ok = c.Destructive
            ? Btn(c.Action, Color.FromArgb(255, 0xD9, 0x3A, 0x2B), Microsoft.UI.Colors.White, Stroke.None, () => _s.Do(_s.Confirmed))
            : Btn(c.Action, th.Accent, th.OnAccent, th.BtnBorder, () => _s.Do(_s.Confirmed));
        var buttons = new Grid { ColumnSpacing = 8 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        buttons.Children.Add(cancel);
        Grid.SetColumn(ok, 1);
        buttons.Children.Add(ok);
        var st = Ui.Stack(8, icon, title, body, buttons);
        var card = new Surface { Width = 300, Padding = new Thickness(18, 20, 18, 16), Content = st };
        card.Look(Math.Min(th.Radius, 16), Ui.CardFill(th, popover: true), th.SoftCardBorder, [new Shadow(0, 24, 60, 0, Color.FromArgb(89, 0, 0, 0), false)]);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(card, c.Title);
        var scrim = new Grid { Background = Ui.Brush(Color.FromArgb(71, 0, 0, 0)), Children = { card } };
        scrim.Tapped += (_, e) => { if (e.OriginalSource == scrim) _s.Do(() => _s.Confirm = null); };
        card.Loaded += (_, _) => ok.Focus(FocusState.Programmatic);
        return scrim;
    }

    // ---- the look wipe ----

    /// <summary>
    /// The design's wipe: the new look grows as a circle from the button that
    /// asked for it, the window swaps underneath, and the circle fades.
    /// </summary>
    public void Wipe(Theme next, Vector2 from, Action swap)
    {
        if (Motion.Reduced || ActualWidth <= 0)
        {
            swap();
            return;
        }
        var layer = new Grid { IsHitTestVisible = false };
        var paper = new CanvasControl { IsHitTestVisible = false };
        paper.Draw += (s, e) => StagePaper.Draw(e.DrawingSession, next, (float)s.ActualWidth, (float)s.ActualHeight);
        layer.Children.Add(paper);
        var label = Ui.HStack(14, Ui.Glyph(next, 44), Ui.Display(next, L.F(next.Dark ? "%@ · Dark" : "%@ · Light", next.Name), 36, 28));
        Ui.Center(label);
        layer.Children.Add(label);
        Children.Add(layer);

        var v = ElementCompositionPreview.GetElementVisual(layer);
        var c = v.Compositor;
        var circle = c.CreateEllipseGeometry();
        circle.Center = from;
        circle.Radius = Vector2.Zero;
        v.Clip = c.CreateGeometricClip(circle);
        var reach = (float)Math.Sqrt(ActualWidth * ActualWidth + ActualHeight * ActualHeight);
        var grow = c.CreateVector2KeyFrameAnimation();
        grow.InsertKeyFrame(1, new Vector2(reach, reach), c.CreateCubicBezierEasingFunction(new(0.6f, 0), new(0.35f, 1)));
        grow.Duration = TimeSpan.FromSeconds(0.56);
        var batch = c.CreateScopedBatch(CompositionBatchTypes.Animation);
        circle.StartAnimation("Radius", grow);
        batch.End();
        batch.Completed += (_, _) =>
        {
            swap();
            var fade = c.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0, 1);
            fade.InsertKeyFrame(1, 0);
            fade.Duration = TimeSpan.FromSeconds(0.32);
            var b2 = c.CreateScopedBatch(CompositionBatchTypes.Animation);
            v.StartAnimation("Opacity", fade);
            b2.End();
            b2.Completed += (_, _) => Children.Remove(layer);
        };
    }
}
