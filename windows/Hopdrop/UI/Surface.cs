using System.Numerics;
using Hopdrop.Theming;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using XPath = Microsoft.UI.Xaml.Shapes.Path;

namespace Hopdrop.UI;

/// <summary>
/// A themed surface: fill, border and the style's CSS-like shadows, behind
/// whatever goes in <see cref="Content"/>. Hard shadows are offset copies of
/// the shape; soft ones are composition drop shadows masked by the shape.
/// With glass, the fill is Acrylic.
/// </summary>
public sealed class Surface : Grid
{
    private readonly Canvas _softHost = new() { IsHitTestVisible = false };
    // Canvases measure as zero, so last frame's shapes never hold the surface at its old size.
    private readonly Canvas _hardHost = new() { IsHitTestVisible = false };
    private readonly Canvas _shapes = new() { IsHitTestVisible = false };
    private readonly XPath _fill = new() { IsHitTestVisible = false };
    private readonly XPath _border = new() { IsHitTestVisible = false };
    private readonly XPath _maskShape = new() { IsHitTestVisible = false, Opacity = 0 };
    private readonly Border _content = new();
    private SpriteVisual? _softVisual;
    private ContainerVisual? _softContainer;

    private BubbleShape _shape = BubbleShape.Rounded;
    private double _corner;
    private Brush? _fillBrush;
    private Stroke _stroke = Stroke.None;
    private Shadow[] _shadows = [];

    public Surface()
    {
        Children.Add(_softHost);
        Children.Add(_shapes);
        _shapes.Children.Add(_maskShape);
        _shapes.Children.Add(_hardHost);
        _shapes.Children.Add(_fill);
        _shapes.Children.Add(_border);
        Children.Add(_content);
        SizeChanged += (_, _) => Rebuild();
    }

    public UIElement? Content
    {
        get => _content.Child;
        set => _content.Child = value;
    }

    public new Thickness Padding
    {
        get => _content.Padding;
        set => _content.Padding = value;
    }

    /// <summary>Sets the look. Cheap to call again with the same values.</summary>
    public Surface Look(double corner, Brush? fill, Stroke stroke, Shadow[]? shadows = null, BubbleShape shape = BubbleShape.Rounded)
    {
        _shape = shape;
        _corner = corner;
        _fillBrush = fill;
        _stroke = stroke;
        _shadows = shadows ?? [];
        _fill.Fill = fill;
        Rebuild();
        return this;
    }

    public Surface Look(double corner, Color fill, Stroke stroke, Shadow[]? shadows = null, BubbleShape shape = BubbleShape.Rounded) =>
        Look(corner, Ui.Brush(fill), stroke, shadows, shape);

    /// <summary>The corner the shape really has at this size: a pill or circle is half the height.</summary>
    public double EffectiveCorner => _shape switch
    {
        BubbleShape.Circle or BubbleShape.Blob => Math.Min(ActualWidth, ActualHeight) / 2,
        _ => Math.Min(_corner, Math.Min(ActualWidth, ActualHeight) / 2),
    };

    /// <summary>The resting fill.</summary>
    public Brush? Fill => _fillBrush;

    /// <summary>Changes only the fill, for hover and selection.</summary>
    public void SetFill(Brush? fill)
    {
        _fillBrush = fill;
        _fill.Fill = fill;
    }

    /// <summary>Changes only the border.</summary>
    public void SetStroke(Stroke stroke)
    {
        _stroke = stroke;
        Rebuild();
    }

    private void Rebuild()
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        _fill.Data = Shapes.Outline(_shape, _corner, 0, 0, w, h);
        _fill.Fill = _fillBrush;

        if (_stroke.IsNone)
        {
            _border.Data = null;
        }
        else
        {
            // CSS borders sit inside the box; XAML strokes straddle the edge.
            var i = _stroke.Width / 2;
            _border.Data = Shapes.Outline(_shape, Math.Max(0, _corner - i), i, i, w - 2 * i, h - 2 * i);
            _border.Stroke = Ui.Brush(_stroke.Color);
            _border.StrokeThickness = _stroke.Width;
            _border.StrokeDashArray = _stroke.Dashed ? [3, 2] : null;
        }

        _hardHost.Children.Clear();
        var soft = new List<Shadow>();
        foreach (var s in _shadows)
        {
            if (s.Inset)
            {
                // Glass highlight along the top edge.
                if (s.Y > 0 && s.Color.A > 0)
                {
                    var r = Math.Max(0, _corner);
                    _hardHost.Children.Add(new XPath
                    {
                        Data = Shapes.Outline(_shape, r, 0.5, 0.5 + s.Y * 0.5, w - 1, h - 1 - s.Y),
                        Stroke = Ui.Brush(s.Color.WithAlpha(0.55)),
                        StrokeThickness = 1,
                        StrokeDashArray = null,
                        Clip = new RectangleGeometry { Rect = new(0, 0, w, Math.Min(h, r + 6)) },
                    });
                }
                continue;
            }
            if (s.Blur > 0) { soft.Add(s); continue; }
            var sp = s.Spread;
            _hardHost.Children.Add(new XPath
            {
                Data = Shapes.Outline(_shape, _corner + sp, s.X - sp, s.Y - sp, w + 2 * sp, h + 2 * sp),
                Fill = Ui.Brush(s.Color),
            });
        }

        UpdateSoft(soft, w, h);
    }

    private void UpdateSoft(List<Shadow> soft, double w, double h)
    {
        if (soft.Count == 0)
        {
            if (_softContainer is not null) _softContainer.Children.RemoveAll();
            return;
        }
        _maskShape.Data = Shapes.Outline(_shape, _corner, 0, 0, w, h);
        _maskShape.Fill = new SolidColorBrush(Microsoft.UI.Colors.Black);
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        if (_softContainer is null)
        {
            _softContainer = compositor.CreateContainerVisual();
            ElementCompositionPreview.SetElementChildVisual(_softHost, _softContainer);
        }
        _softContainer.Children.RemoveAll();
        CompositionBrush mask;
        try { mask = _maskShape.GetAlphaMask(); }
        catch { return; }
        foreach (var s in soft)
        {
            _softVisual = compositor.CreateSpriteVisual();
            _softVisual.Size = new Vector2((float)(w + 2 * s.Spread), (float)(h + 2 * s.Spread));
            _softVisual.Offset = new Vector3((float)-s.Spread, (float)-s.Spread, 0);
            var shadow = compositor.CreateDropShadow();
            shadow.BlurRadius = (float)s.Blur;
            shadow.Offset = new Vector3((float)s.X, (float)s.Y, 0);
            shadow.Color = s.Color.Opaque();
            shadow.Opacity = s.Color.A / 255f;
            shadow.Mask = mask;
            _softVisual.Shadow = shadow;
            _softContainer.Children.InsertAtTop(_softVisual);
        }
    }
}
