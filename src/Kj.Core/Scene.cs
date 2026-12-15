using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kj.Core;

public enum PrimKind { Line, Circle, Poly, Arc, Rect, Text, Bezier, GridDots }

/// <summary>Grafický prvek výkresu v jednotkách výkresu (1 j. = 0,25 mm, osa Y dolů).
/// Barvy jsou klíče tématu: pen, pen2, paper, frame, tb, grid, acc, warn, ok, bad, hit, L1, L2, L3, N, PE1, PE2, LP, LM.</summary>
public sealed class Prim
{
    public PrimKind K;
    public double X1, Y1, X2, Y2, R, W, H;
    public double[]? Pts;          // Poly: x0,y0,x1,y1,…; Bezier: c1x,c1y,c2x,c2y
    public bool Closed, Large, Sweep;
    public string? Stroke;         // barva čáry
    public double Sw = 1.3;        // tloušťka
    public double[]? Dash;
    public string? Fill;
    public string? Text;
    public double Size = 11;
    public string Anchor = "start"; // start / middle / end
    public bool Bold, Mono;
    public double Rot;
}

public sealed class HitBox { public string Id = ""; public double X, Y, W, H; public bool Pass; }

/// <summary>Scéna jedné strany výkresu.</summary>
public sealed class Scene
{
    public double W, H;
    public List<Prim> P = new();
    public List<HitBox> Hits = new();
    public bool Color = true;

    // styly odpovídající třídám s-* předchozí verze
    public void Line(double x1, double y1, double x2, double y2, string stroke = "pen", double sw = 1.3, double[]? dash = null) =>
        P.Add(new Prim { K = PrimKind.Line, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = stroke, Sw = sw, Dash = dash });
    public void Circle(double cx, double cy, double r, string? stroke = "pen", string? fill = null, double sw = 1.3) =>
        P.Add(new Prim { K = PrimKind.Circle, X1 = cx, Y1 = cy, R = r, Stroke = stroke, Fill = fill, Sw = sw });
    public void Rect(double x, double y, double w, double h, string? stroke = "pen", string? fill = null, double sw = 1.3, double[]? dash = null) =>
        P.Add(new Prim { K = PrimKind.Rect, X1 = x, Y1 = y, W = w, H = h, Stroke = stroke, Fill = fill, Sw = sw, Dash = dash });
    public void Poly(double[] pts, bool closed, string? stroke = "pen", string? fill = null, double sw = 1.3) =>
        P.Add(new Prim { K = PrimKind.Poly, Pts = pts, Closed = closed, Stroke = stroke, Fill = fill, Sw = sw });
    public void Arc(double x1, double y1, double x2, double y2, double r, bool large, bool sweep, string stroke = "pen", double sw = 1.3) =>
        P.Add(new Prim { K = PrimKind.Arc, X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, R = r, Large = large, Sweep = sweep, Stroke = stroke, Sw = sw });
    public void Bezier(double x0, double y0, double c1x, double c1y, double c2x, double c2y, double x3, double y3, string stroke = "pen", double sw = 1.3) =>
        P.Add(new Prim { K = PrimKind.Bezier, X1 = x0, Y1 = y0, X2 = x3, Y2 = y3, Pts = new[] { c1x, c1y, c2x, c2y }, Stroke = stroke, Sw = sw });

    /// <summary>Text: cls = txt / mono / bmk / tb / note / dim / bad / ok (barva a písmo jako ve verzi 1.x).</summary>
    public void T(double x, double y, string t, double s = 11, string a = "start", string cls = "txt", bool bold = false, double rot = 0)
    {
        if (string.IsNullOrEmpty(t)) return;
        string col = cls switch { "tb" => "tb", "note" or "dim" => "pen2", "bad" => "bad", "ok" => "ok", _ => "pen" };
        bool mono = cls is "mono" or "bmk";
        bool b = bold || cls is "bmk" or "bad" or "ok";
        P.Add(new Prim { K = PrimKind.Text, X1 = x, Y1 = y, Text = t, Size = s, Anchor = a, Fill = col, Mono = mono, Bold = b, Rot = rot });
    }

    /* vodiče s barvami podle ČSN EN 60445 */
    public void Wire(double x, double y1, double y2, string n)
    {
        if (y2 <= y1) return;
        Seg(x, y1, x, y2, n);
    }
    public void HWire(double x1, double x2, double y, string n)
    {
        if (x1 > x2) (x1, x2) = (x2, x1);
        if (x2 - x1 < .01) return;
        Seg(x1, y, x2, y, n);
    }
    static readonly double[] PEDASH = { 5, 5 };
    void Seg(double x1, double y1, double x2, double y2, string n)
    {
        if (!Color) { Line(x1, y1, x2, y2, "pen", 1.3); return; }
        if (n is "PE" or "PEN")
        {
            Line(x1, y1, x2, y2, "PE1", 1.8); Line(x1, y1, x2, y2, "PE2", 1.8, PEDASH);
            if (n == "PEN") Line(x1, y1, x2, y2, "N", .7);
            return;
        }
        string c = n switch { "L1" => "L1", "L2" => "L2", "L3" => "L3", "N" => "N", "L+" => "LP", "L−" => "LM", _ => "pen" };
        Line(x1, y1, x2, y2, c, 1.5);
    }
    public void Dot(double x, double y) => Circle(x, y, 2.6, null, "pen");
    /// <summary>Kroužek přípoje (s-symf).</summary>
    public void Term(double x, double y) => Circle(x, y, 2.6, "pen", "paper");
}

/// <summary>Prvek bloku značky (souřadnice v mm, osa Y nahoru).</summary>
public sealed class SymEl
{
    public string K = "";
    public double[] P = Array.Empty<double>();
    public double[][]? Pts;
    public bool C, F;
    public string T = "", A = "";
}

public sealed class SymBlock
{
    public string Name = "";
    public List<SymEl> G = new();
    public double[] Top = Array.Empty<double>(), Bot = Array.Empty<double>();
    public double Yb;
}

/// <summary>Značky ČSN převzaté 1:1 z DWG výkresů uživatele „Značky komplet“ a „Značky pro instalace budov“.</summary>
public static class Symbols
{
    static Dictionary<string, SymBlock>? _all;
    public static Dictionary<string, SymBlock> All
    {
        get
        {
            if (_all != null) return _all;
            using var st = typeof(Symbols).Assembly.GetManifestResourceStream("Kj.Core.Data.symbols.json")!;
            var root = JsonNode.Parse(st)!.AsObject();
            var d = new Dictionary<string, SymBlock>();
            foreach (var (k, v) in root)
            {
                var b = new SymBlock { Name = v!["n"]?.GetValue<string>() ?? k, Yb = v["yb"]?.GetValue<double>() ?? 0 };
                b.Top = v["t"]?.AsArray().Select(x => x!.GetValue<double>()).ToArray() ?? Array.Empty<double>();
                b.Bot = v["b"]?.AsArray().Select(x => x!.GetValue<double>()).ToArray() ?? Array.Empty<double>();
                foreach (var g in v["g"]!.AsArray())
                {
                    var e = new SymEl { K = g!["k"]!.GetValue<string>(), C = Truthy(g["c"]), F = Truthy(g["f"]), T = g["t"]?.GetValue<string>() ?? "", A = g["a"]?.GetValue<string>() ?? "" };
                    var p = g["p"]!.AsArray();
                    if (e.K == "p") e.Pts = p.Select(q => q!.AsArray().Select(z => z!.GetValue<double>()).ToArray()).ToArray();
                    else e.P = p.Select(z => z!.GetValue<double>()).ToArray();
                    b.G.Add(e);
                }
                d[k] = b;
            }
            _all = d; return d;
        }
    }
    public static SymBlock Get(string code) => All[code];
    static bool Truthy(JsonNode? n) => n != null && n.GetValueKind() switch { JsonValueKind.True => true, JsonValueKind.Number => n.GetValue<double>() != 0, _ => false };
}
