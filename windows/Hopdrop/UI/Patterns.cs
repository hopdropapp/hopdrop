using System.Numerics;
using Hopdrop.Theming;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace Hopdrop.UI;

/// <summary>
/// The stage paper of each style: dots, ruled lines, lab tiles, soft glows,
/// blueprint grid or riso halftone. Redrawn only when the style or size changes.
/// </summary>
public static class StagePaper
{
    public static CanvasControl Make(Func<Theme> theme)
    {
        var c = new CanvasControl { IsHitTestVisible = false };
        c.Draw += (s, e) => Draw(e.DrawingSession, theme(), (float)s.ActualWidth, (float)s.ActualHeight);
        return c;
    }

    public static void Draw(CanvasDrawingSession ds, Theme th, float w, float h)
    {
        var c = th.StageColors;
        var base_ = c.Length > 0 ? c[^1] : th.Win;
        var all = new Windows.Foundation.Rect(0, 0, w, h);
        switch (th.Style)
        {
            case ThemeStyle.Hop:
                ds.FillRectangle(all, base_);
                Dots(ds, w, h, 22, 1.5f, c[0]);
                break;
            case ThemeStyle.Courier:
                ds.FillRectangle(all, base_);
                for (float y = 27; y < h; y += 28) ds.FillRectangle(0, y, w, 1, c[1]);
                break;
            case ThemeStyle.Chamber:
                ds.FillRectangle(all, base_);
                Grid(ds, w, h, 48, c[0]);
                break;
            case ThemeStyle.Glide:
            {
                // linear-gradient(160deg, c4, c5): mostly top to bottom, leaning right.
                var a = new Vector2(w * 0.33f, 0);
                var b = new Vector2(w * 0.67f, h);
                using (var lin = new CanvasLinearGradientBrush(ds, c[4], c[5]) { StartPoint = a, EndPoint = b })
                    ds.FillRectangle(all, lin);
                Glow(ds, w, h, new Vector2(w * 0.8f, h * 0.1f), w * 0.6f, h * 0.5f, c[0], 0.7f);
                Glow(ds, w, h, new Vector2(w * 0.1f, h * 0.9f), w * 0.6f, h * 0.6f, c[2], 0.7f);
                break;
            }
            case ThemeStyle.Draft:
                ds.FillRectangle(all, base_);
                Grid(ds, w, h, 12, c[4]);
                Grid(ds, w, h, 60, c[0]);
                break;
            case ThemeStyle.Riso:
            {
                ds.FillRectangle(all, base_);
                var r = MathF.Max(w, h);
                Glow(ds, w, h, new Vector2(w * 0.75f, h * 0.25f), r * 0.4f, r * 0.4f, c[2], 1);
                Glow(ds, w, h, new Vector2(w * 0.2f, h * 0.75f), r * 0.4f, r * 0.4f, c[4], 1);
                Dots(ds, w, h, 5, 0.9f, c[0]);
                break;
            }
        }
    }

    /// <summary>One dot per step, drawn from a tile: Riso's 5 px halftone is otherwise tens of thousands of circles.</summary>
    private static void Dots(CanvasDrawingSession ds, float w, float h, float step, float radius, Color color)
    {
        using var tile = new CanvasRenderTarget(ds, step, step, ds.Dpi);
        using (var t = tile.CreateDrawingSession())
        {
            t.Clear(Color.FromArgb(0, 0, 0, 0));
            t.FillCircle(step / 2, step / 2, radius, color);
        }
        using var brush = new CanvasImageBrush(ds, tile)
        {
            ExtendX = CanvasEdgeBehavior.Wrap,
            ExtendY = CanvasEdgeBehavior.Wrap,
            SourceRectangle = new Windows.Foundation.Rect(0, 0, step, step),
        };
        // CSS puts the dot at the tile's center, so shift by half a step.
        brush.Transform = Matrix3x2.CreateTranslation(-step / 2, -step / 2);
        ds.FillRectangle(0, 0, w, h, brush);
    }

    private static void Grid(CanvasDrawingSession ds, float w, float h, float step, Color color)
    {
        for (float x = 0; x < w; x += step) ds.FillRectangle(x, 0, 1, h, color);
        for (float y = 0; y < h; y += step) ds.FillRectangle(0, y, w, 1, color);
    }

    /// <summary>An elliptical radial glow fading to transparent at 70 % of its radius, like the design's gradients.</summary>
    private static void Glow(CanvasDrawingSession ds, float w, float h, Vector2 center, float rx, float ry, Color color, float stop)
    {
        var clear = Color.FromArgb(0, color.R, color.G, color.B);
        using var brush = new CanvasRadialGradientBrush(ds, [
            new CanvasGradientStop { Position = 0, Color = color },
            new CanvasGradientStop { Position = stop, Color = clear },
            new CanvasGradientStop { Position = 1, Color = clear },
        ])
        {
            Center = center,
            RadiusX = rx,
            RadiusY = ry,
        };
        ds.FillRectangle(0, 0, w, h, brush);
    }
}

/// <summary>The 6 px band under the title bar: each style's signature.</summary>
public static class Strip
{
    public static CanvasControl Make(Func<Theme> theme)
    {
        var c = new CanvasControl { Height = 6, IsHitTestVisible = false };
        c.Draw += (s, e) => Draw(e.DrawingSession, theme(), (float)s.ActualWidth, (float)s.ActualHeight);
        return c;
    }

    public static void Draw(CanvasDrawingSession ds, Theme th, float w, float h)
    {
        var c = th.StripColors;
        switch (th.Style)
        {
            case ThemeStyle.Hop:
                Bands(ds, w, h, [(c[0], 26), (c[1], 4)]);
                break;
            case ThemeStyle.Courier:
            {
                // Airmail: slanted red, paper, blue, paper.
                (Color, float)[] seq = [(c[0], 12), (c[1], 10), (c[2], 12), (c[3], 10)];
                float x = -h;
                int i = 0;
                while (x < w + h)
                {
                    var (col, bw) = seq[i++ % seq.Length];
                    using var pb = new CanvasPathBuilder(ds);
                    pb.BeginFigure(x, h);
                    pb.AddLine(x + h, 0);
                    pb.AddLine(x + h + bw, 0);
                    pb.AddLine(x + bw, h);
                    pb.EndFigure(CanvasFigureLoop.Closed);
                    using var geo = CanvasGeometry.CreatePath(pb);
                    ds.FillGeometry(geo, col);
                    x += bw;
                }
                break;
            }
            case ThemeStyle.Chamber:
                ds.FillRectangle(0, 0, w / 2, h, c[0]);
                ds.FillRectangle(w / 2, 0, w / 2, h, c[1]);
                break;
            case ThemeStyle.Glide:
            {
                var stops = c.Select((col, i) => new CanvasGradientStop { Position = c.Length == 1 ? 0 : i / (float)(c.Length - 1), Color = col }).ToArray();
                using var brush = new CanvasLinearGradientBrush(ds, stops) { StartPoint = new(0, 0), EndPoint = new(w, 0) };
                ds.FillRectangle(0, 0, w, h, brush);
                break;
            }
            case ThemeStyle.Draft:
                ds.FillRectangle(0, 0, w, h, c[^1]);
                for (float x = 0; x < w; x += 12) ds.FillRectangle(x, 0, 1, h, c[0]);
                break;
            case ThemeStyle.Riso:
                Bands(ds, w, h, [(c[0], 40), (c[1], 40), (c[2], 40)]);
                break;
        }
    }

    private static void Bands(CanvasDrawingSession ds, float w, float h, (Color, float)[] seq)
    {
        float x = 0;
        int i = 0;
        while (x < w)
        {
            var (col, bw) = seq[i++ % seq.Length];
            ds.FillRectangle(x, 0, bw, h, col);
            x += bw;
        }
    }
}
