using Hopdrop.Theming;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Hopdrop.UI;

/// <summary>Geometry for themed surfaces: rounded rectangles, circles and Riso's blob.</summary>
public static class Shapes
{
    private static readonly Dictionary<string, string> Cache = [];

    /// <summary>Parses SVG-style path data. Each call returns a fresh Geometry; XAML can't share one.</summary>
    public static Geometry Path(string data) =>
        (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), data);

    /// <summary>The outline of a surface in the box (x, y, w, h).</summary>
    public static PathGeometry Outline(BubbleShape shape, double corner, double x, double y, double w, double h) => shape switch
    {
        BubbleShape.Circle => RoundRect(x, y, w, h, Math.Min(w, h) / 2),
        BubbleShape.Blob => Blob(x, y, w, h),
        _ => RoundRect(x, y, w, h, corner),
    };

    /// <summary>A rounded rectangle, starting at the top middle and running clockwise.</summary>
    public static PathGeometry RoundRect(double x, double y, double w, double h, double r)
    {
        w = Math.Max(w, 0);
        h = Math.Max(h, 0);
        r = Math.Max(0, Math.Min(r, Math.Min(w, h) / 2));
        var f = new PathFigure { StartPoint = new Point(x + w / 2, y), IsClosed = true, IsFilled = true };
        void Line(double px, double py) => f.Segments.Add(new LineSegment { Point = new Point(px, py) });
        void Arc(double px, double py)
        {
            if (r <= 0) { Line(px, py); return; }
            f.Segments.Add(new ArcSegment { Point = new Point(px, py), Size = new Size(r, r), SweepDirection = SweepDirection.Clockwise });
        }
        Line(x + w - r, y);
        Arc(x + w, y + r);
        Line(x + w, y + h - r);
        Arc(x + w - r, y + h);
        Line(x + r, y + h);
        Arc(x, y + h - r);
        Line(x, y + r);
        Arc(x + r, y);
        Line(x + w / 2, y);
        var g = new PathGeometry();
        g.Figures.Add(f);
        return g;
    }

    /// <summary>
    /// Riso's hand-cut blob: CSS `border-radius: 46% 54% 52% 48% / 55% 45% 55% 45%`,
    /// starting at the top middle and running clockwise.
    /// </summary>
    public static PathGeometry Blob(double x, double y, double w, double h)
    {
        double[] hr = [0.46, 0.54, 0.52, 0.48], vr = [0.55, 0.45, 0.55, 0.45];
        const double k = 0.5523;
        var (tl, tr, br, bl) = ((hr[0] * w, vr[0] * h), (hr[1] * w, vr[1] * h), (hr[2] * w, vr[2] * h), (hr[3] * w, vr[3] * h));
        // CSS scales radii down when they overflow a side.
        var s = Math.Min(1, Math.Min(Math.Min(w / (tl.Item1 + tr.Item1), w / (bl.Item1 + br.Item1)),
            Math.Min(h / (tl.Item2 + bl.Item2), h / (tr.Item2 + br.Item2))));
        tl = (tl.Item1 * s, tl.Item2 * s); tr = (tr.Item1 * s, tr.Item2 * s);
        br = (br.Item1 * s, br.Item2 * s); bl = (bl.Item1 * s, bl.Item2 * s);
        double minX = x, minY = y, maxX = x + w, maxY = y + h;
        var f = new PathFigure { StartPoint = new Point(x + w / 2, minY), IsClosed = true, IsFilled = true };
        void Line(double px, double py) => f.Segments.Add(new LineSegment { Point = new Point(px, py) });
        void Curve(Point c1, Point c2, Point to) => f.Segments.Add(new BezierSegment { Point1 = c1, Point2 = c2, Point3 = to });
        Line(maxX - tr.Item1, minY);
        Curve(new(maxX - tr.Item1 * (1 - k), minY), new(maxX, minY + tr.Item2 * (1 - k)), new(maxX, minY + tr.Item2));
        Line(maxX, maxY - br.Item2);
        Curve(new(maxX, maxY - br.Item2 * (1 - k)), new(maxX - br.Item1 * (1 - k), maxY), new(maxX - br.Item1, maxY));
        Line(minX + bl.Item1, maxY);
        Curve(new(minX + bl.Item1 * (1 - k), maxY), new(minX, maxY - bl.Item2 * (1 - k)), new(minX, maxY - bl.Item2));
        Line(minX, minY + tl.Item2);
        Curve(new(minX, minY + tl.Item2 * (1 - k)), new(minX + tl.Item1 * (1 - k), minY), new(minX + tl.Item1, minY));
        Line(x + w / 2, minY);
        var g = new PathGeometry();
        g.Figures.Add(f);
        return g;
    }

    /// <summary>Rough length of an outline, for drawing progress along it with a dash.</summary>
    public static double Perimeter(BubbleShape shape, double corner, double w, double h) => shape switch
    {
        BubbleShape.Circle when Math.Abs(w - h) < 0.5 => Math.PI * w,
        BubbleShape.Blob => Math.PI * (3 * (w + h) / 2 - Math.Sqrt((3 * w / 2 + h / 2) * (w / 2 + 3 * h / 2))) * 0.98,
        _ => 2 * (w + h) - (8 - 2 * Math.PI) * Math.Min(corner, Math.Min(w, h) / 2),
    };
}
