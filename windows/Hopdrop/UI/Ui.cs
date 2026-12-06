using Hopdrop.Theming;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.UI.Text;
using XPath = Microsoft.UI.Xaml.Shapes.Path;

namespace Hopdrop.UI;

/// <summary>
/// Builders for the design's controls, styled from the current theme. Each
/// mirrors one of the prototype's style entries (S.btn, S.seg, S.kicker…).
/// </summary>
public static class Ui
{
    public static SolidColorBrush Brush(Color c) => new(c);

    /// <summary>Sets a resource, replacing one already there (WinUI throws on a second insert).</summary>
    public static void Res(ResourceDictionary d, object key, object value)
    {
        try { d[key] = value; }
        catch
        {
            // Already there: replace it.
            try { d.Remove(key); d[key] = value; }
            catch (Exception e) { Hopdrop.Model.Log.Write($"resource {key}: {e.Message}"); }
        }
    }

    public static readonly SolidColorBrush Clear = new(Microsoft.UI.Colors.Transparent);

    /// <summary>The keyboard focus ring: one brush for every control, recolored with the theme.</summary>
    public static readonly SolidColorBrush FocusRing = new(Microsoft.UI.Colors.Orange);

    // ---- text ----

    /// <summary>Wrapping text where **this** is bold, as in the string catalog.</summary>
    public static TextBlock Marked(string text, double size, Color color, double lineHeight)
    {
        var t = new TextBlock
        {
            FontSize = size,
            TextWrapping = TextWrapping.WrapWholeWords,
            Foreground = Brush(color),
            LineHeight = lineHeight,
            IsTextScaleFactorEnabled = false,
        };
        var parts = text.Split("**");
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            var run = new Microsoft.UI.Xaml.Documents.Run { Text = parts[i] };
            t.Inlines.Add(i % 2 == 1 ? new Microsoft.UI.Xaml.Documents.Bold { Inlines = { run } } : run);
        }
        return t;
    }

    public static TextBlock Text(string text, double size = 13, Color? color = null, FontWeight? weight = null,
        FontFamily? font = null, bool wrap = false, bool trim = true)
    {
        var t = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.WrapWholeWords : TextWrapping.NoWrap,
            TextTrimming = trim && !wrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            VerticalAlignment = VerticalAlignment.Center,
            IsTextScaleFactorEnabled = false,
        };
        if (color is { } c) t.Foreground = Brush(c);
        if (font is not null) t.FontFamily = font;
        return t;
    }

    /// <summary>Type in the style's display face, in capitals when the style asks.</summary>
    public static TextBlock Display(Theme th, string text, double normal, double upper, Color? color = null)
    {
        var t = Text(th.Title(text), th.Size(normal, upper), color ?? th.Text, th.DisplayWeight, th.DisplayFont);
        if (th.Upper) t.CharacterSpacing = 60;
        return t;
    }

    public static TextBlock Small(Theme th, string text, Color? color = null, bool wrap = false) =>
        Text(text, 11.5, color ?? th.Muted, wrap: wrap);

    public static TextBlock Muted(Theme th, string text, bool wrap = true) => Text(text, 12.5, th.Muted, wrap: wrap);

    public static TextBlock Bold(Theme th, string text, double size = 13) => Text(text, size, th.Text, FontWeights.SemiBold);

    // ---- icons ----

    /// <summary>A stroked icon from 24 × 24 SVG path data (or another view box).</summary>
    public static FrameworkElement Icon(string data, double size, Color stroke, double width = 1.8, double box = 24, Color? fill = null)
    {
        var p = new XPath
        {
            Data = Shapes.Path(data),
            Stroke = Brush(stroke),
            StrokeThickness = width,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Fill = fill is { } f ? Brush(f) : null,
            RenderTransform = new ScaleTransform { ScaleX = size / box, ScaleY = size / box },
            IsHitTestVisible = false,
        };
        return new Canvas { Width = size, Height = size, Children = { p }, IsHitTestVisible = false };
    }

    /// <summary>The Hopdrop mark: a lowercase h whose leg drops into an arrow.</summary>
    public static FrameworkElement Logo(Theme th, double size)
    {
        var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        g.GradientStops.Add(new GradientStop { Color = th.LogoTop, Offset = 0 });
        g.GradientStops.Add(new GradientStop { Color = th.LogoBottom, Offset = 1 });
        var s = size / 100;
        var bg = new XPath { Data = Shapes.RoundRect(4, 4, 92, 92, 24), Fill = g, RenderTransform = new ScaleTransform { ScaleX = s, ScaleY = s } };
        var h = new XPath
        {
            Data = Shapes.Path("M33 22 V80 M33 53 C33 41 40 37 48 37 C57 37 63 42 63 52 V75 M53 65 L63 76 L73 65"),
            Stroke = Brush(Microsoft.UI.Colors.White),
            StrokeThickness = 11,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = new ScaleTransform { ScaleX = s, ScaleY = s },
        };
        return new Canvas { Width = size, Height = size, Children = { bg, h }, IsHitTestVisible = false };
    }

    /// <summary>The style's mark for things in flight, in an 18 × 18 box.</summary>
    public static FrameworkElement Glyph(Theme th, double size, Color? fill = null, string? data = null, Color? stroke = null) =>
        Icon(data ?? th.Glyph, size, stroke ?? th.PktStroke, 1.4, 18, fill ?? th.Pkt);

    // ---- buttons ----

    /// <summary>A button with no look of its own around <paramref name="content"/>. Keeps the arrow pointer, as macOS does.</summary>
    /// <summary>
    /// Makes an element draggable, with <paramref name="starting"/> filling in the data.
    /// A button takes the pointer when pressed, so CanDrag alone never starts a drag from
    /// one: there the drag starts here, once the pointer moves a few pixels while pressed.
    /// A press that doesn't move is still a click.
    /// </summary>
    public static void Draggable(UIElement e, Action<Microsoft.UI.Xaml.DragStartingEventArgs> starting, Action ended)
    {
        e.CanDrag = true;
        e.DragStarting += (_, a) => starting(a);
        e.DropCompleted += (_, _) => ended();
        if (e is not Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return;
        Windows.Foundation.Point? down = null;
        e.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, a) =>
        {
            var p = a.GetCurrentPoint(e);
            down = p.Properties.IsLeftButtonPressed ? p.Position : null;
        }), true);
        e.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(async (_, a) =>
        {
            if (down is not { } d) return;
            var p = a.GetCurrentPoint(e);
            if (!p.Properties.IsLeftButtonPressed) { down = null; return; }
            if (Math.Abs(p.Position.X - d.X) < 6 && Math.Abs(p.Position.Y - d.Y) < 6) return;
            down = null;
            await e.StartDragAsync(p);
        }), true);
        e.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => down = null), true);
    }

    public static Button Bare(UIElement content, Action onClick, string? name = null, string? tip = null)
    {
        var b = new Button
        {
            Style = (Style)Application.Current.Resources["BareButton"],
            Content = content,
            IsTabStop = true,
        };
        b.Click += (_, _) => onClick();
        if (name is not null) AutomationProperties.SetName(b, name);
        if (tip is not null) ToolTipService.SetToolTip(b, tip);
        // The keyboard focus ring follows the control's own shape, 3 px out.
        void Shape()
        {
            var r = content switch
            {
                Surface s => s.EffectiveCorner,
                Border bd => bd.CornerRadius.TopLeft,
                _ => 6,
            };
            b.CornerRadius = new CornerRadius(r + 3);
        }
        b.GettingFocus += (_, _) => Shape();
        b.FocusVisualPrimaryBrush = FocusRing;
        b.FocusVisualSecondaryBrush = Clear;
        return b;
    }

    /// <summary>A blend of two colors: <paramref name="t"/> of the way from a to b.</summary>
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)Math.Round(a.A + (b.A - a.A) * t), (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>A fill a little toward the text color: the hover tint for cards and buttons.</summary>
    public static Color Tint(Theme th, Color fill, double amount = 0.06) => Mix(fill.Opaque(), th.Text.Opaque(), amount).WithAlpha(fill.A / 255.0);

    public enum Kind { Normal, Primary, Danger, Proto, Small, Copy, Field, SmallPrimary }

    /// <summary>
    /// macOS's ThemedButtonStyle: 32 high (26 small, 30 beside a field or code),
    /// 13 or 12 semibold, padding 14 or 10, corner min(control radius, height / 2).
    /// Pressed: down 1 px and a touch darker. Hover adds a light tint (Windows).
    /// </summary>
    public static Button Btn(Theme th, string label, Action onClick, Kind kind = Kind.Normal, bool enabled = true,
        string? tip = null, double? width = null, UIElement? icon = null)
    {
        var height = kind switch { Kind.Small or Kind.SmallPrimary => 26, Kind.Copy => 30, _ => 32 };
        var small = height < 30;
        var primary = kind is Kind.Primary or Kind.SmallPrimary;
        var radius = Math.Min(th.Ctrl, height / 2);
        Color fill = kind switch
        {
            _ when primary => th.Accent,
            Kind.Proto => Microsoft.UI.Colors.Transparent,
            Kind.Field => th.Field,
            _ => th.Card,
        };
        Color fg = kind switch
        {
            _ when primary => th.OnAccent,
            Kind.Danger => th.SoftText,
            Kind.Proto => th.Ink,
            _ => th.Text,
        };
        var stroke = kind switch
        {
            _ when primary => th.BtnBorder,
            Kind.Proto => new Stroke(1.5, true, th.Ink),
            _ => th.SoftBtnBorder,
        };
        // A disabled button sits flat: no lift to suggest it can be pressed.
        Shadow[] shadows = kind is Kind.Proto || !enabled ? [] : th.BtnShadow;
        var text = Text(label, small ? 12 : 13, fg, FontWeights.SemiBold, trim: false);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        UIElement inner = text;
        if (icon is not null)
            inner = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, text } };
        var surface = new Surface
        {
            Height = height,
            MinWidth = kind == Kind.Copy ? 64 : small ? 28 : 0,
            Padding = new Thickness(small ? 10 : 14, 0, small ? 10 : 14, 0),
            Content = inner,
        };
        if (width is { } w) surface.Width = w;
        surface.Look(radius, kind is Kind.Normal or Kind.Danger or Kind.Small or Kind.Copy ? CardFill(th) : Brush(fill), stroke, shadows);
        var b = Bare(surface, () => { if (!primary && kind is not (Kind.Proto or Kind.Copy)) Sound.Play(Cue.Tap); onClick(); }, label, tip);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.IsEnabled = enabled;
        if (!enabled) { surface.Opacity = 0.45; return b; }
        Color hover = primary
            ? Mix(th.Accent, th.Dark ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black, th.Dark ? 0.12 : 0.08)
            : kind == Kind.Proto ? th.Ink.WithAlpha(0.08) : Tint(th, fill);
        Hover(b, surface, hover);
        Press(b, surface);
        return b;
    }

    /// <summary>
    /// macOS's IconButton: springs to 1.08 on hover. "On" (the open panel's
    /// button) fills with the accent.
    /// </summary>
    public static Button IconBtn(Theme th, string data, Action onClick, string name, string? tip = null, double size = 36,
        double width = 1.9, bool on = false)
    {
        var surface = new Surface
        {
            Width = size,
            Height = size,
            Content = Center(Icon(data, 18, on ? th.OnAccent : th.Text, width)),
        };
        surface.Look(Math.Min(th.Ctrl, size / 2), on ? Brush(th.Accent) : CardFill(th), on ? th.BtnBorder : th.SoftBtnBorder, th.BtnShadow);
        var b = Bare(surface, () => { Sound.Play(Cue.Tap); onClick(); }, name, tip ?? name);
        if (on) AutomationProperties.SetItemStatus(b, "Selected");
        SpringHover(b, surface, 1.08f, 0.96f);
        return b;
    }

    /// <summary>
    /// macOS's hover: the element springs up to <paramref name="scale"/> under the
    /// pointer (bouncy, about 0.2 s) and settles back when it leaves.
    /// </summary>
    public static void SpringHover(UIElement hit, UIElement target, float scale = 1.06f, float press = 0.97f)
    {
        var v = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(target);
        var c = v.Compositor;
        void To(float s)
        {
            if (target is FrameworkElement fe) v.CenterPoint = new System.Numerics.Vector3((float)fe.ActualWidth / 2, (float)fe.ActualHeight / 2, 0);
            if (Motion.Reduced) return;
            var a = c.CreateSpringVector3Animation();
            a.FinalValue = new System.Numerics.Vector3(s, s, 1);
            a.DampingRatio = 0.5f;
            a.Period = TimeSpan.FromMilliseconds(40);
            v.StartAnimation("Scale", a);
        }
        var over = false;
        hit.PointerEntered += (_, _) => { over = true; To(scale); };
        hit.PointerExited += (_, _) => { over = false; To(1); };
        hit.PointerCanceled += (_, _) => { over = false; To(1); };
        hit.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => To(press)), true);
        hit.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => To(over ? scale : 1)), true);
    }

    /// <summary>macOS's pressed button: down 1 px and a touch darker.</summary>
    public static void Press(UIElement hit, FrameworkElement target)
    {
        var t = new TranslateTransform();
        target.RenderTransform = t;
        hit.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => { t.Y = 1; target.Opacity = 0.93; }), true);
        void Up() { t.Y = 0; target.Opacity = 1; }
        hit.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Up()), true);
        hit.PointerExited += (_, _) => Up();
        hit.PointerCaptureLost += (_, _) => Up();
    }

    /// <summary>A hover tint on a surface. The resting fill (Acrylic too) comes back when the pointer leaves.</summary>
    public static void Hover(Button b, Surface s, Color hover)
    {
        Brush? rest = null;
        b.PointerEntered += (_, _) => { rest ??= s.Fill; s.SetFill(Brush(hover)); };
        void Reset() { if (rest is not null) s.SetFill(rest); }
        b.PointerExited += (_, _) => Reset();
        b.PointerCanceled += (_, _) => Reset();
        b.PointerCaptureLost += (_, _) => Reset();
    }

    /// <summary>Older call shape: hover to a color, back to <paramref name="normal"/>.</summary>
    public static void Hover(Button b, Surface s, Color normal, Color? hover, bool lift = false)
    {
        if (hover is { } h) Hover(b, s, h);
        if (lift) SpringHover(b, s, 1.04f, 0.98f);
    }

    /// <summary>
    /// macOS's RowButtonStyle: a row that fills with the field color under the
    /// pointer. With <paramref name="bleed"/> the fill reaches 10 px past the
    /// content on both sides, so the row's text stays lined up with the card's.
    /// </summary>
    public static Button Row(UIElement content, Action onClick, Color hover, double radius = 8, string? name = null,
        Color? normal = null, Thickness? padding = null, bool bleed = false)
    {
        var pad = padding ?? new Thickness(0);
        if (bleed) pad = new Thickness(pad.Left + 10, pad.Top, pad.Right + 10, pad.Bottom);
        var rest = Brush(normal ?? Microsoft.UI.Colors.Transparent);
        var border = new Border
        {
            Background = rest,
            CornerRadius = new CornerRadius(radius),
            Padding = pad,
            Child = content,
        };
        var b = Bare(border, onClick, name);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        if (bleed) b.Margin = new Thickness(-10, 0, -10, 0);
        b.PointerEntered += (_, _) => border.Background = Brush(hover);
        b.PointerExited += (_, _) => border.Background = rest;
        b.PointerCanceled += (_, _) => border.Background = rest;
        b.PointerCaptureLost += (_, _) => border.Background = rest;
        return b;
    }

    /// <summary>The round × that closes a card: 26 × 26 on the track color.</summary>
    public static Button Close(Theme th, Action onClick, string? name = null)
    {
        var e = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(th.Pill ? 13 : Math.Min(th.Ctrl, 13)),
            Background = Brush(th.Track),
            Child = Center(Icon("M8 8l8 8M16 8l-8 8", 12, th.Muted, 2.4)),
        };
        var b = Bare(e, () => { Sound.Play(Cue.Tap); onClick(); }, name ?? L.T("Close"), name ?? L.T("Close"));
        b.VerticalAlignment = VerticalAlignment.Center;
        b.HorizontalAlignment = HorizontalAlignment.Right;
        b.PointerEntered += (_, _) => e.Background = Brush(Tint(th, th.Track, 0.1));
        b.PointerExited += (_, _) => e.Background = Brush(th.Track);
        SpringHover(b, e, 1.08f, 0.94f);
        return b;
    }

    // ---- pieces ----

    /// <summary>The tilted label at the top of a card: S.kicker / S.kickerWarn.</summary>
    public static FrameworkElement Kicker(Theme th, string text, bool warn = false)
    {
        var b = new Border
        {
            Padding = new Thickness(8, 3, 8, 3),
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 6)),
            Background = Brush(warn ? th.WarnBg : th.Soft),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = new RotateTransform { Angle = th.Tilt * 3 },
            RenderTransformOrigin = new(0.5, 0.5),
            Child = new TextBlock
            {
                Text = text.ToUpperInvariant(),
                FontSize = 10.5,
                FontWeight = FontWeights.ExtraBold,
                CharacterSpacing = 100,
                Foreground = Brush(warn ? th.WarnFg : th.SoftText),
                IsTextScaleFactorEnabled = false,
            },
        };
        return b;
    }

    /// <summary>A card's top line: kicker on the left, an optional close button on the right.</summary>
    public static FrameworkElement CardHead(Theme th, string kicker, Action? close = null, bool warn = false)
    {
        var g = new Grid { MinHeight = 24, ColumnSpacing = 8 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(Kicker(th, kicker, warn));
        if (close is not null)
        {
            var c = Close(th, close);
            Grid.SetColumn(c, 1);
            g.Children.Add(c);
        }
        return g;
    }

    /// <summary>A card: S.card.</summary>
    public static Surface Card(Theme th, UIElement content, double padding = 16)
    {
        var s = new Surface { Content = content, Padding = new Thickness(padding) };
        s.Look(th.Radius, CardFill(th), th.CardBorder, th.CardShadow);
        return s;
    }

    /// <summary>A pop-out card (shelf, composer, menus): softer border and a big soft shadow.</summary>
    public static Surface Popover(Theme th, UIElement content, double padding = 14, double? radius = null)
    {
        var s = new Surface { Content = content, Padding = new Thickness(padding) };
        Shadow[] shadows = [.. th.BtnShadow.Where(x => !x.Inset && x.Blur == 0), new Shadow(0, 18, 44, 0, Color.FromArgb(71, 0, 0, 0), false)];
        s.Look(radius ?? Math.Min(th.Radius, 16), CardFill(th, popover: true), th.SoftCardBorder, shadows);
        return s;
    }

    /// <summary>Cards are Acrylic with glass, else solid.</summary>
    public static Brush CardFill(Theme th, bool popover = false)
    {
        if (!th.Glass) return Brush(th.Card);
        return new AcrylicBrush
        {
            TintColor = th.Card.Opaque(),
            TintOpacity = Math.Clamp(th.Card.A / 255.0 * (popover ? 1.15 : 1), 0, 1),
            TintLuminosityOpacity = th.Dark ? 0.5 : 0.75,
            FallbackColor = th.Card.Opaque(),
        };
    }

    /// <summary>A soft rounded panel (S.tips, S.steps, S.approve).</summary>
    public static Border SoftBox(Theme th, UIElement child, Color? background = null, double padding = 12)
    {
        return new Border
        {
            Padding = new Thickness(padding, padding - 2, padding, padding - 2),
            CornerRadius = new CornerRadius(Math.Min(th.Radius, 12)),
            Background = Brush(background ?? th.Soft),
            Child = child,
        };
    }

    /// <summary>A segmented control: S.seg with tabStyle.</summary>
    public static FrameworkElement Seg(Theme th, IReadOnlyList<string> labels, int selected, Action<int> pick, double? width = null,
        string? name = null, bool disabled = false)
    {
        var outer = th.Pill ? 999 : th.Ctrl + 2;
        var g = new Grid { Padding = new Thickness(3), ColumnSpacing = 0 };
        var bg = new Border { CornerRadius = new CornerRadius(Math.Min(outer, 17)), Background = Brush(th.Track), Child = g };
        if (width is { } w) bg.Width = w;
        for (int i = 0; i < labels.Count; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var on = i == selected;
            var tab = new Border
            {
                Height = 28,
                CornerRadius = new CornerRadius(Math.Min(th.Pill ? 14 : th.Ctrl, 14)),
                Background = on ? Brush(th.Card.Opaque()) : Clear,
                Child = Center(Text(labels[i], 12.5, th.Text, on ? FontWeights.Bold : FontWeights.Medium)),
            };
            if (on)
            {
                var s = new Surface { Height = 28, Content = Center(Text(labels[i], 12.5, th.Text, FontWeights.Bold)) };
                s.Look(Math.Min(th.Pill ? 14 : th.Ctrl, 14), th.Card.Opaque(), Stroke.None,
                    [new Shadow(0, 1, 3, 0, Color.FromArgb(31, 0, 0, 0), false)]);
                var idx = i;
                var b = Bare(s, () => { if (!disabled) { Sound.Play(Cue.Tap); pick(idx); } }, labels[i]);
                AutomationProperties.SetItemType(b, "tab");
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
            else
            {
                var idx = i;
                var b = Bare(tab, () => { if (!disabled) { Sound.Play(Cue.Tap); pick(idx); } }, labels[i]);
                b.PointerEntered += (_, _) => { if (!disabled) tab.Background = Brush(Tint(th, th.Track, 0.08)); };
                b.PointerExited += (_, _) => tab.Background = Clear;
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                Grid.SetColumn(b, i);
                g.Children.Add(b);
            }
        }
        if (disabled) bg.Opacity = 0.45;
        if (name is not null) AutomationProperties.SetName(bg, name);
        return bg;
    }

    /// <summary>The design's switch: a 36 × 20 track with a sliding knob.</summary>
    public static Button Switch(Theme th, bool on, Action flip, string name, bool disabled = false)
    {
        var knob = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Background = Brush(Microsoft.UI.Colors.White),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(on ? 18 : 2, 0, 0, 0),
            Shadow = null,
        };
        var track = new Border
        {
            Width = 36,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = Brush(on ? th.Accent : th.Track),
            Child = knob,
            Opacity = disabled ? 0.35 : 1,
        };
        var b = Bare(track, () => { if (!disabled) { Sound.Play(Cue.Tap); flip(); } }, name);
        AutomationProperties.SetItemStatus(b, on ? L.T("On") : L.T("Off"));
        b.VerticalAlignment = VerticalAlignment.Center;
        b.HorizontalAlignment = HorizontalAlignment.Right;
        return b;
    }

    /// <summary>A text field: S.field.</summary>
    public static TextBox Field(Theme th, string placeholder, string text, Action<string> changed, double height = 32,
        double? radius = null, string? name = null, bool mono = false)
    {
        var tb = new TextBox
        {
            PlaceholderText = placeholder,
            Text = text,
            MinHeight = height,
            Height = height,
            Padding = new Thickness(9, 6, 9, 0),
            FontSize = 13,
            CornerRadius = new CornerRadius(radius ?? Math.Min(th.Ctrl, 10)),
            BorderThickness = new Thickness(1),
            IsSpellCheckEnabled = false,
        };
        if (mono) tb.FontFamily = Theme.Mono;
        StyleField(th, tb);
        tb.TextChanged += (_, _) => changed(tb.Text);
        if (name is not null) AutomationProperties.SetName(tb, name);
        return tb;
    }

    /// <summary>Recolors a TextBox's built-in states to the theme.</summary>
    public static void StyleField(Theme th, Control tb)
    {
        var field = Brush(th.Field.Opaque());
        var line = Brush(th.Line.A < 40 ? th.Muted.WithAlpha(0.3) : th.Line);
        tb.Background = field;
        tb.BorderBrush = line;
        tb.Foreground = Brush(th.Text);
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused", "TextControlBackgroundDisabled" })
            Res(tb.Resources, key, field);
        foreach (var key in new[] { "TextControlBorderBrush", "TextControlBorderBrushDisabled" })
            Res(tb.Resources, key, line);
        Res(tb.Resources, "TextControlBorderBrushFocused", Brush(th.Accent));
        foreach (var key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" })
            Res(tb.Resources, key, Brush(th.Text));
        foreach (var key in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" })
            Res(tb.Resources, key, Brush(th.Muted));
        Res(tb.Resources, "TextControlSelectionHighlightColor", Brush(th.Accent));
        Res(tb.Resources, "TextControlBorderThemeThicknessFocused", new Thickness(2));
        foreach (var key in new[] { "TextControlBorderBrushPointerOver" })
            Res(tb.Resources, key, Brush(Tint(th, th.Line.A < 40 ? th.Muted.WithAlpha(0.3) : th.Line, 0.25)));
    }

    /// <summary>A themed slider: S.range.</summary>
    public static Slider Range(Theme th, double min, double max, double value, Action<double> changed, double width, string name,
        bool enabled = true)
    {
        var s = new Slider
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Width = width,
            StepFrequency = 1,
            IsEnabled = enabled,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var accent = Brush(th.Accent);
        foreach (var key in new[] { "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed",
                     "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed" })
            Res(s.Resources, key, accent);
        foreach (var key in new[] { "SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed" })
            Res(s.Resources, key, Brush(th.Track.A < 60 ? th.Muted.WithAlpha(0.35) : th.Track));
        s.ValueChanged += (_, e) => changed(e.NewValue);
        AutomationProperties.SetName(s, name);
        return s;
    }

    /// <summary>A themed checkbox.</summary>
    public static CheckBox Check(Theme th, string label, bool on, Action<bool> changed)
    {
        var c = new CheckBox { IsChecked = on, Content = Text(label, 13, th.Text), MinWidth = 0, Padding = new Thickness(6, 0, 0, 0) };
        foreach (var key in new[] { "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundFillCheckedPressed" })
            Res(c.Resources, key, Brush(th.Accent));
        foreach (var key in new[] { "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeCheckedPointerOver" })
            Res(c.Resources, key, Brush(th.Accent));
        foreach (var key in new[] { "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed" })
            Res(c.Resources, key, Brush(th.OnAccent));
        foreach (var key in new[] { "CheckBoxForegroundUnchecked", "CheckBoxForegroundChecked", "CheckBoxForegroundUncheckedPointerOver", "CheckBoxForegroundCheckedPointerOver" })
            Res(c.Resources, key, Brush(th.Text));
        c.Checked += (_, _) => changed(true);
        c.Unchecked += (_, _) => changed(false);
        return c;
    }

    /// <summary>A hairline: S.divider.</summary>
    public static Border Divider(Theme th) => new() { Height = 1, Background = Brush(th.Line), Margin = new Thickness(0, 2, 0, 2) };

    /// <summary>The copy row: a value and a Copy button (S.copyRow).</summary>
    public static Grid CopyRow(Theme th, UIElement value, Button copy)
    {
        var g = new Grid { ColumnSpacing = 6 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(value);
        Grid.SetColumn(copy, 1);
        copy.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(copy);
        return g;
    }

    /// <summary>A code in monospace on a field: S.copyMono.</summary>
    public static Border Mono(Theme th, string text)
    {
        var t = Text(text, 11.5, th.Text, font: Theme.Mono);
        return new Border
        {
            Height = 30,
            Padding = new Thickness(9, 0, 9, 0),
            CornerRadius = new CornerRadius(Math.Min(th.Ctrl, 8)),
            Background = Brush(th.Field),
            BorderBrush = Brush(th.Line),
            BorderThickness = new Thickness(1),
            Child = t,
        };
    }

    public static StackPanel Stack(double spacing, params UIElement?[] children)
    {
        var s = new StackPanel { Spacing = spacing };
        foreach (var c in children) if (c is not null) s.Children.Add(c);
        return s;
    }

    public static StackPanel HStack(double spacing, params UIElement?[] children)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) if (c is not null) s.Children.Add(c);
        return s;
    }

    /// <summary>Two things on one line, pushed to the ends.</summary>
    public static Grid Spread(UIElement left, UIElement? right, double spacing = 8)
    {
        var g = new Grid { ColumnSpacing = spacing };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(left);
        if (right is not null)
        {
            Grid.SetColumn((FrameworkElement)right, 1);
            g.Children.Add(right);
        }
        return g;
    }

    public static T Center<T>(T e) where T : FrameworkElement
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.VerticalAlignment = VerticalAlignment.Center;
        return e;
    }

    public static T At<T>(T e, double x, double y) where T : UIElement
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        return e;
    }

    public static T Named<T>(T e, string name) where T : UIElement
    {
        AutomationProperties.SetName(e, name);
        return e;
    }
}

/// <summary>
/// A part of the window that rebuilds only when what it shows changes, so
/// buttons under the pointer survive the 0.4 s transfer ticks. Values that
/// change every tick (percentages, bars) update in place through the
/// callbacks registered with <see cref="Live"/>.
/// </summary>
public sealed class Region : Grid
{
    private string? _sig;
    private readonly List<Action> _live = [];

    public UIElement? Child
    {
        get => Children.Count > 0 ? Children[0] : null;
        set
        {
            Children.Clear();
            if (value is not null) Children.Add(value);
        }
    }

    /// <summary>Rebuilds when <paramref name="sig"/> differs from last time, then runs the live updates.</summary>
    public void Render(string sig, Func<Region, UIElement?> build)
    {
        if (sig != _sig)
        {
            _live.Clear();
            Child = build(this);
            _sig = sig;
        }
        foreach (var a in _live) a();
    }

    /// <summary>Registers something to run on every render, and runs it now.</summary>
    public void Live(Action update)
    {
        _live.Add(update);
    }

    public void Reset() => _sig = null;
}
