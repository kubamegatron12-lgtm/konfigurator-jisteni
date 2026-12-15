using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Kj.Core;

namespace Kj.App;

/// <summary>Převod scény výkresu (Kj.Core.Scene) na vektorovou kresbu WPF.</summary>
public static class SceneRenderer
{
    static readonly Typeface Sans = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    static readonly Typeface SansB = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    static readonly Typeface Mono = new(new FontFamily("Consolas, Cascadia Mono, Courier New"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    static readonly Typeface MonoB = new(new FontFamily("Consolas, Cascadia Mono, Courier New"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    public static DrawingGroup Render(Scene s, Dictionary<string, Brush> pal, double pixelsPerDip = 1, bool grid = true)
    {
        var dg = new DrawingGroup();
        using (var dc = dg.Open()) Draw(dc, s, pal, pixelsPerDip, grid);
        dg.Freeze();
        return dg;
    }

    static Brush B(Dictionary<string, Brush> pal, string? key) => key != null && pal.TryGetValue(key, out var b) ? b : pal.TryGetValue("pen", out var p) ? p : Brushes.Black;

    readonly record struct PenKey(string Color, double W, string Dash);
    public static void Draw(DrawingContext dc, Scene s, Dictionary<string, Brush> pal, double ppd, bool grid)
    {
        var pens = new Dictionary<PenKey, Pen>();
        Pen P(string? c, double w, double[]? dash)
        {
            var key = new PenKey(c ?? "pen", w, dash == null ? "" : string.Join(",", dash));
            if (pens.TryGetValue(key, out var pen)) return pen;
            pen = new Pen(B(pal, c), w) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat, LineJoin = PenLineJoin.Round };
            if (dash != null) pen.DashStyle = new DashStyle(dash.Select(d => d / w), 0);
            pen.Freeze(); pens[key] = pen; return pen;
        }
        foreach (var p in s.P)
        {
            switch (p.K)
            {
                case PrimKind.Line:
                    dc.DrawLine(P(p.Stroke, p.Sw, p.Dash), new Point(p.X1, p.Y1), new Point(p.X2, p.Y2));
                    break;
                case PrimKind.Circle:
                    dc.DrawEllipse(p.Fill != null ? B(pal, p.Fill) : null, p.Stroke != null ? P(p.Stroke, p.Sw, null) : null, new Point(p.X1, p.Y1), p.R, p.R);
                    break;
                case PrimKind.Rect:
                    dc.DrawRectangle(p.Fill != null ? B(pal, p.Fill) : null, p.Stroke != null ? P(p.Stroke, p.Sw, p.Dash) : null, new Rect(p.X1, p.Y1, Math.Max(p.W, 0), Math.Max(p.H, 0)));
                    break;
                case PrimKind.Poly:
                    {
                        var pts = p.Pts!; if (pts.Length < 4) break;
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(new Point(pts[0], pts[1]), p.Fill != null, p.Closed);
                            var list = new List<Point>(); for (int i = 2; i + 1 < pts.Length; i += 2) list.Add(new Point(pts[i], pts[i + 1]));
                            c.PolyLineTo(list, true, true);
                        }
                        g.Freeze();
                        dc.DrawGeometry(p.Fill != null ? B(pal, p.Fill) : null, p.Stroke != null ? P(p.Stroke, p.Sw, null) : null, g);
                        break;
                    }
                case PrimKind.Arc:
                    {
                        var g = new StreamGeometry();
                        using (var c = g.Open())
                        {
                            c.BeginFigure(new Point(p.X1, p.Y1), false, false);
                            c.ArcTo(new Point(p.X2, p.Y2), new Size(p.R, p.R), 0, p.Large, p.Sweep ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, true);
                        }
                        g.Freeze(); dc.DrawGeometry(null, P(p.Stroke, p.Sw, null), g);
                        break;
                    }
                case PrimKind.Bezier:
                    {
                        var g = new StreamGeometry(); var c1 = p.Pts!;
                        using (var c = g.Open()) { c.BeginFigure(new Point(p.X1, p.Y1), false, false); c.BezierTo(new Point(c1[0], c1[1]), new Point(c1[2], c1[3]), new Point(p.X2, p.Y2), true, true); }
                        g.Freeze(); dc.DrawGeometry(null, P(p.Stroke, p.Sw, null), g);
                        break;
                    }
                case PrimKind.GridDots:
                    {
                        if (!grid) break;
                        var g = new StreamGeometry(); double step = p.R > 0 ? p.R : 20;
                        using (var c = g.Open())
                        {
                            // tečky v uzlech rastru (rastr začíná v počátku výkresu)
                            double x0 = Math.Ceiling(p.X1 / step) * step, y0 = Math.Ceiling(p.Y1 / step) * step;
                            for (double y = y0; y <= p.Y1 + p.H; y += step)
                                for (double x = x0; x <= p.X1 + p.W; x += step)
                                {
                                    c.BeginFigure(new Point(x - 1, y), true, true);
                                    c.ArcTo(new Point(x + 1, y), new Size(1, 1), 0, false, SweepDirection.Clockwise, false, false);
                                    c.ArcTo(new Point(x - 1, y), new Size(1, 1), 0, false, SweepDirection.Clockwise, false, false);
                                }
                        }
                        g.Freeze(); dc.DrawGeometry(B(pal, "grid"), null, g);
                        break;
                    }
                case PrimKind.Text:
                    {
                        var tf = p.Mono ? (p.Bold ? MonoB : Mono) : (p.Bold ? SansB : Sans);
                        var ft = new FormattedText(p.Text ?? "", CultureInfo.GetCultureInfo("cs-CZ"), FlowDirection.LeftToRight, tf, Math.Max(p.Size, .5), B(pal, p.Fill), ppd);
                        double x = p.X1 - (p.Anchor == "middle" ? ft.WidthIncludingTrailingWhitespace / 2 : p.Anchor == "end" ? ft.WidthIncludingTrailingWhitespace : 0);
                        double y = p.Y1 - ft.Baseline;
                        if (p.Rot != 0) dc.PushTransform(new RotateTransform(p.Rot, p.X1, p.Y1));
                        dc.DrawText(ft, new Point(x, y));
                        if (p.Rot != 0) dc.Pop();
                        break;
                    }
            }
        }
    }

    /// <summary>Piktogram (32 × 32) jako obrázek pro paletu, strom a seznamy.</summary>
    static readonly Dictionary<(string, bool), ImageSource> IconCache = new();
    public static ImageSource Icon(string sym)
    {
        var key = (sym, Theme.Dark);
        if (IconCache.TryGetValue(key, out var img)) return img;
        var s = Schematic.Icon(sym);
        var dg = new DrawingGroup();
        using (var dc = dg.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
            Draw(dc, s, Theme.IconDraw, 1, false);
        }
        dg.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 32, 32));
        dg.Freeze();
        var di = new DrawingImage(dg); di.Freeze();
        IconCache[key] = di; return di;
    }
}
