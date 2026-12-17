using static Kj.Core.Fmt;

namespace Kj.Core;

/// <summary>Rozmístění na výkresu: 1 jednotka = 0,25 mm; rastr 20 j. = 5 mm; list A3 na šířku (420 × 297 mm).</summary>
public static class Layout
{
    public const double K = 4, GRIDU = 20, PAGE_W = 1680, PAGE_H = 1188, D = 20, BUS_Y0 = 80, BUS_DY = 20, DC_DY = 60, DC_PAIR = 20, LEFTW = 118, LBLW = 300, SUPW = 180;
    public static double Snap(double v) => Math.Round(v / GRIDU) * GRIDU;

    public static List<string> CondsAc(string net, string earth)
    {
        var n = Defs.NetFor(net, earth); var c = new List<string> { "L1" };
        if (n.Ph == 3) { c.Add("L2"); c.Add("L3"); }
        if (n.Earth == "TN-C") { c.Add("PEN"); return c; }
        if (n.N) c.Add("N");
        if (n.Pe) c.Add("PE");
        return c;
    }
    public static double BusBottom(Calc c, string page) => page == "AC"
        ? BUS_Y0 + (CondsAc(c.PRJ.Supply, c.PRJ.Earth).Count - 1) * BUS_DY
        : BUS_Y0 + (c.DcGroups().Count - 1) * DC_DY + DC_PAIR;
    public static double MinY(Calc c, string page) => Math.Ceiling((BusBottom(c, page) + 40) / GRIDU) * GRIDU;

    public static Dictionary<string, double> BusAc(Calc c)
    {
        var m = new Dictionary<string, double>(); var l = CondsAc(c.PRJ.Supply, c.PRJ.Earth);
        for (int i = 0; i < l.Count; i++) m[l[i]] = BUS_Y0 + i * BUS_DY;
        if (m.TryGetValue("PEN", out var pen)) m["PE"] = pen;
        return m;
    }
    public static Dictionary<double, Dictionary<string, double>> BusDc(Calc c)
    {
        var m = new Dictionary<double, Dictionary<string, double>>(); var g = c.DcGroups();
        for (int k = 0; k < g.Count; k++) m[g[k].U] = new() { ["L+"] = BUS_Y0 + k * DC_DY, ["L−"] = BUS_Y0 + DC_PAIR + k * DC_DY };
        return m;
    }

    public static List<string> BranchConds(Calc c, Item it, EvalResult? ev)
    {
        if (it.Kind == "dc") return new() { "L+", "L−" };
        var net = Defs.NetFor(it.Kind == "pv" ? it.AcNet : it.Network, c.PRJ.Earth);
        var p = ev != null && ev.Phase is "L1" or "L2" or "L3" ? ev.Phase : "L1";
        var r = net.Ph == 3 ? new List<string> { "L1", "L2", "L3" } : new List<string> { p };
        if (net.Pen) { r.Add("PEN"); return r; }
        if (net.N) r.Add("N"); if (net.Pe) r.Add("PE");
        return r;
    }
    static int NCond(Calc c, Item it, Dictionary<string, EvalResult>? EV) { int n = BranchConds(c, it, EV != null && EV.TryGetValue(it.Id, out var e) ? e : null).Count; return it.Kind == "pv" ? Math.Max(n, 3) : n; }
    public static (double x1, double x2) Fp(Calc c, Item it, Dictionary<string, EvalResult>? EV = null) { double half = (NCond(c, it, EV) - 1) * D / 2; return (it.X - half - LEFTW, it.X + half + LBLW); }

    public static void AutoPlace(Calc c, Item it, Dictionary<string, EvalResult>? EV = null)
    {
        var pg = Calc.PageOf(it);
        double right = c.PRJ.Items.Where(o => o != it && Calc.PageOf(o) == pg).Select(o => Fp(c, o, EV).x2).DefaultIfEmpty(double.MinValue).Max();
        right = Math.Max(right, pg == "AC" ? SUPW : 24);
        double half = (NCond(c, it, EV) - 1) * D / 2;
        it.X = Math.Ceiling((right + 24 + LEFTW + half) / GRIDU) * GRIDU; it.Y = MinY(c, pg) + 2 * GRIDU;
    }
}

/// <summary>Vícepólové schéma: přívod, přípojnice a větve spotřebičů. Kresba bloků beze změny podle výkresů DWG uživatele.</summary>
public sealed class Schematic
{
    const double K = Layout.K, JOG = 8, D = Layout.D, GRIDU = Layout.GRIDU;
    readonly Scene g;
    public Schematic(Scene s) { g = s; }

    static double R2(double v) => Math.Round(v * 100) / 100;
    static readonly Dictionary<string, string> CODE = new() { ["L1"] = "BN", ["L2"] = "BK", ["L3"] = "GY", ["N"] = "BU", ["PE"] = "GNYE", ["PEN"] = "GNYE", ["L+"] = "RD", ["L−"] = "BK" };

    /// <summary>Kresba bloku: (x0, y0) = základní bod bloku ve výkresu; k = měřítko (j./mm).</summary>
    public static void Csn(Scene g, string code, double x0, double y0, double k = K, Func<SymEl, int, bool>? only = null, string stroke = "pen", double sw = 1.3)
    {
        if (!Symbols.All.TryGetValue(code, out var d)) return;
        double X(double v) => R2(x0 + v * k);
        double Y(double v) => R2(y0 - v * k);
        for (int i = 0; i < d.G.Count; i++)
        {
            var e = d.G[i]; if (only != null && !only(e, i)) continue; var p = e.P;
            switch (e.K)
            {
                case "l": g.Line(X(p[0]), Y(p[1]), X(p[2]), Y(p[3]), stroke, sw); break;
                case "c": if (e.F) g.Circle(X(p[0]), Y(p[1]), R2(p[2] * k), stroke, stroke, .6); else g.Circle(X(p[0]), Y(p[1]), R2(p[2] * k), stroke, null, sw); break;
                case "p":
                    {
                        var pts = e.Pts!.SelectMany(q => new[] { X(q[0]), Y(q[1]) }).ToArray();
                        if (e.F) g.Poly(pts, e.C, stroke, stroke, .6); else g.Poly(pts, e.C, stroke, null, sw);
                        break;
                    }
                case "a":
                    {
                        double cx = p[0], cy = p[1], r = p[2], a = p[3], b = p[4];
                        double Rd(double v) => v * Math.PI / 180;
                        double sweep = (((b - a) % 360) + 360) % 360;
                        g.Arc(X(cx + r * Math.Cos(Rd(a))), Y(cy + r * Math.Sin(Rd(a))), X(cx + r * Math.Cos(Rd(b))), Y(cy + r * Math.Sin(Rd(b))), R2(r * k), sweep > 180, false, stroke, sw);
                        break;
                    }
                case "t":
                    g.P.Add(new Prim { K = PrimKind.Text, X1 = X(p[0]), Y1 = Y(p[1] - p[2] / 2), Text = e.T, Size = R2(p[2] * k * 1.4), Anchor = e.A == "m" ? "middle" : "start", Fill = stroke });
                    break;
            }
        }
    }
    /// <summary>Obalový obdélník bloku v mm (osa Y nahoru).</summary>
    public static double[] CsnBox(string code, Func<SymEl, int, bool>? only = null)
    {
        var d = Symbols.Get(code); var b = new[] { 1e9, 1e9, -1e9, -1e9 };
        void Add(double x, double y) { b[0] = Math.Min(b[0], x); b[1] = Math.Min(b[1], y); b[2] = Math.Max(b[2], x); b[3] = Math.Max(b[3], y); }
        for (int i = 0; i < d.G.Count; i++)
        {
            var e = d.G[i]; if (only != null && !only(e, i)) continue; var p = e.P;
            if (e.K == "l") { Add(p[0], p[1]); Add(p[2], p[3]); }
            else if (e.K == "p") foreach (var q in e.Pts!) Add(q[0], q[1]);
            else if (e.K is "c" or "a") { Add(p[0] - p[2], p[1] - p[2]); Add(p[0] + p[2], p[1] + p[2]); }
            else if (e.K == "t") { double w = p[2] * .8 * e.T.Length, x = e.A == "m" ? p[0] - w / 2 : p[0]; Add(x, p[1] - p[2]); Add(x + w, p[1]); }
        }
        return b;
    }
    /// <summary>Piktogram vepsaný do obdélníku se středem (cx, cy) a rozměry w × h.</summary>
    public static void CsnFit(Scene g, string code, double cx, double cy, double w, double h, Func<SymEl, int, bool>? only = null, double kmax = K, string stroke = "pen", double sw = 1.3)
    {
        var b = CsnBox(code, only); double bw = Math.Max(b[2] - b[0], .1), bh = Math.Max(b[3] - b[1], .1);
        double k = Math.Min(kmax, Math.Min(w / bw, h / bh)), mx = (b[0] + b[2]) / 2, my = (b[1] + b[3]) / 2;
        Csn(g, code, cx - mx * k, cy + my * k, k, only, stroke, sw);
    }
    /// <summary>Výběr prvků bloku bez svislých přívodů k přípojům.</summary>
    public static Func<SymEl, int, bool> NoLeads(string code)
    {
        var d = Symbols.Get(code);
        bool On(double x, double y) => (Math.Abs(y) < 1e-6 && d.Top.Contains(x)) || (Math.Abs(y - d.Yb) < 1e-6 && d.Bot.Contains(x));
        return (e, _) => !(e.K == "l" && e.P[0] == e.P[2] && (On(e.P[0], e.P[1]) || On(e.P[2], e.P[3])));
    }

    /* ================= stupně větve ================= */
    public sealed class Stage
    {
        public string T = "", Bmk = "", Sym = "";
        public List<string>? Poles, Uses;
        public List<string> Lines = new();
        public bool Hl, Motor, One, Dc;
        public Dictionary<string, string>? Codes;
        public double MinW, ExtraH;
    }
    public sealed class Col { public double Cx, Y0, D = 20; public List<string> Conds = new(); public List<Stage> Stages = new(); }

    static string? StageCode(Stage st, int n) => st.T switch
    {
        "mcb" => $"JS{Math.Min(Math.Max(n, 1), 4)}P",
        "rcd" => n <= 2 ? "PRCH2P" : "PRCH4P",
        "rcbo" => n <= 2 ? "PRCH2PTO" : "PRCH4PTO",
        "fuse" => $"PO{Math.Min(Math.Max(n, 1), 3)}P",
        "fsd" => $"OD{Math.Min(Math.Max(n, 1), 3)}P",
        "sw" => $"SIVP{Math.Min(Math.Max(n, 1), 4)}P",
        "spd" => $"BJ{Math.Min(Math.Max(n, 1), 3)}P",
        _ => null,
    };
    sealed record Blk(SymBlock D, double Bx, double[] Top, double[] Bot);
    static Blk BlockAt(string code, List<(double x, string n)> px)
    {
        var d = Symbols.Get(code); double bx = px[0].x - d.Top[0] * K;
        return new Blk(d, bx, d.Top.Select(x => R2(bx + x * K)).ToArray(), d.Bot.Select(x => R2(bx + x * K)).ToArray());
    }
    static bool NeedJog(List<(double x, string n)> px, double[] pos) { for (int i = 0; i < px.Count; i++) if (i < pos.Length && Math.Abs(pos[i] - px[i].x) > .01) return true; return false; }
    static double StageH(Stage st, List<(double x, string n)> px)
    {
        var code = StageCode(st, px.Count);
        if (code == null || st.T == "spd" || px.Count == 0) return st.T == "term" ? 44 : st.T == "cable" ? 74 : st.T == "spd" ? 100 : 72;
        var b = BlockAt(code, px);
        return 12 + (-b.D.Yb) * K + (NeedJog(px, b.Top) ? JOG : 0) + (NeedJog(px, b.Bot) ? JOG : 0);
    }
    (double? l, double? r) BlockStage(string code, List<(double x, string n)> px, double y, double h)
    {
        var b = BlockAt(code, px); bool jt = NeedJog(px, b.Top), jb = NeedJog(px, b.Bot);
        double y0 = y + 6 + (jt ? JOG : 0), y1 = y0 + (-b.D.Yb) * K;
        Csn(g, code, b.Bx, y0);
        for (int i = 0; i < px.Count; i++)
        {
            var (x, n) = px[i]; double t = i < b.Top.Length ? b.Top[i] : x, u = i < b.Bot.Length ? b.Bot[i] : t;
            if (jt) { g.Wire(x, y, y + 4, n); g.HWire(x, t, y + 4, n); g.Wire(t, y + 4, y0, n); } else g.Wire(x, y, y0, n);
            if (jb) { g.Wire(u, y1, y + h - 4, n); g.HWire(u, x, y + h - 4, n); g.Wire(x, y + h - 4, y + h, n); } else g.Wire(x, y1, y + h, n);
        }
        var bb = CsnBox(code);
        return (b.Bx + bb[0] * K, b.Bx + bb[2] * K);
    }

    (double? l, double? r) Sym(Stage st, double y, double h, List<(double x, string n)> px, double xL, double xR, Func<string, double?> X)
    {
        switch (st.T)
        {
            case "mcb": case "rcd": case "rcbo": case "fuse": case "fsd": case "sw":
                if (px.Count == 0) return (null, null);
                return BlockStage(StageCode(st, px.Count)!, px, y, h);
            case "elm":
                {
                    // elektronický jistič: obdélník s kvalifikátorem I> (vlastní kresba podle IEC 60617), vodiče procházejí
                    if (px.Count == 0) return (null, null);
                    double yb = y + 12, hb = h - 24, l = px.Min(p => p.x) - 12, r = px.Max(p => p.x) + 12;
                    foreach (var (x, n) in px) { g.Wire(x, y, yb, n); g.Wire(x, yb + hb, y + h, n); }
                    g.Rect(l, yb, r - l, hb, "pen", "paper");
                    g.T((l + r) / 2, yb + hb / 2 + 4, "I>", 11, "middle", "mono", true);
                    return (l, r);
                }
            case "term":
                {
                    var sv = Symbols.Get("SVVR30"); double y0 = y + 14, y1 = y0 - sv.Yb * K;
                    for (int i = 0; i < px.Count; i++) { var (x, n) = px[i]; g.Wire(x, y, y0, n); Csn(g, "SVVR30", x, y0); g.Wire(x, y1, y + h, n); g.T(x + 8, y0 + 12, n == "PE" ? "PE" : (i + 1).ToString(), 9, "start", "mono"); }
                    return (null, null);
                }
            case "cable":
                {
                    foreach (var (x, n) in px) { g.Wire(x, y, y + h, n); g.T(x + 4, y + h - 6, (st.Codes ?? CODE).GetValueOrDefault(n, ""), 8.5, "start", "mono", false, -90); }
                    g.Bezier(xL - 14, y + h / 2 - 2, xL - 5, y + h / 2 - 14, xR + 5, y + h / 2 - 14, xR + 14, y + h / 2 - 2);
                    return (null, null);
                }
            case "spd":
                {
                    if (px.Count == 0) return (null, null);
                    var code = StageCode(st, px.Count)!; double bx0 = xR + 30; var d = Symbols.Get(code); double bx = bx0 - d.Top[0] * K, yT = y + 30, yB = yT - d.Yb * K + 8;
                    Csn(g, code, bx, yT);
                    var tops = d.Top.Select(x => bx + x * K).ToArray(); var bots = d.Bot.Select(x => bx + x * K).ToArray();
                    for (int i = 0; i < px.Count; i++)
                    {
                        var (x, n) = px[i]; double yy = y + 8 + i * 6, tx = tops[Math.Min(i, tops.Length - 1)];
                        g.Wire(x, y, y + h, n); g.Dot(x, yy); g.HWire(x, tx, yy, n); g.Wire(tx, yy, yT, n); g.Wire(bots[Math.Min(i, bots.Length - 1)], yT - d.Yb * K, yB, "PE");
                    }
                    double? pe = X("PE"); double bl = bots[0], br = bots[Math.Min(px.Count - 1, bots.Length - 1)];
                    if (pe != null) { g.HWire(pe.Value, br, yB, "PE"); g.Dot(pe.Value, yB); }
                    else { g.HWire(bl, br, yB, "PE"); Csn(g, "PROFEL00C44W7A", br, yB, 2.4); }
                    var bb = CsnBox(code);
                    return (null, bx + bb[2] * K + 8);
                }
        }
        return (null, null);
    }

    // piktogramy spotřebičů v rámečku přístroje (instalační značky ČSN)
    static readonly Dictionary<string, (string code, bool noLeads)> LOAD_PICT = new()
    {
        ["lamp"] = ("KTOBZNVR", true), ["socket"] = ("PROFEL0046UDHA", false), ["heat"] = ("PROFEL00C8FB8A", false), ["hp"] = ("PROFEL00CESUOA", false),
        ["vfd"] = ("PROFEL00D23H8A", false), ["inv"] = ("PROFEL00D539VA", false), ["boiler"] = ("PROFEL00CTR61A", false), ["kotel"] = ("PROFEL00C8FB8A", false),
        ["fan"] = ("PROFEL00CU7UAA", false), ["trafo"] = ("TR1FSI", false), ["psu"] = ("US1FOZ", false), ["coil"] = ("CVOBZN", false),
    };
    sealed record BlkOf(string Code, Dictionary<string, int> Map, Dictionary<string, int>? BMap);
    static BlkOf? BlkOfStage(Stage st)
    {
        if (st.Sym == "motor") return st.Dc ? new("MOSS", new() { ["L+"] = 0, ["L−"] = 1 }, null) : st.One ? new("MOST1F", new() { ["L"] = 0, ["N"] = 1, ["PE"] = 4 }, null) : new("MOST3F", new() { ["L1"] = 0, ["L2"] = 1, ["L3"] = 2, ["PE"] = 3 }, null);
        if (st.Sym == "fan" && !st.Dc) return st.One ? new("VEST1F", new() { ["L"] = 0, ["N"] = 1, ["PE"] = 2 }, null) : new("VEST3F", new() { ["L1"] = 0, ["L2"] = 1, ["L3"] = 2, ["PE"] = 3 }, null);
        if (st.Sym == "kotel" && !st.One) return new("KOTL3F", new() { ["L1"] = 0, ["L2"] = 1, ["L3"] = 2 }, null);
        if (st.Sym is "trafo" or "psu") return new(st.Sym == "trafo" ? "TR1FSI" : "US1FOZ", st.One ? new() { ["L"] = 0, ["N"] = 1 } : new() { ["L1"] = 0, ["L2"] = 1 }, null);
        if (st.Sym == "coil" && st.Dc) return new("CVOBZN", new() { ["L+"] = 0 }, new() { ["L−"] = 0 });
        return null;
    }

    void SymLoad(Stage st, double y, double h, double[] xs, Col col, HashSet<string> alive)
    {
        var uses = st.Uses ?? col.Conds;
        var used = new List<(double x, string n)>();
        for (int i = 0; i < col.Conds.Count; i++) if (alive.Contains(col.Conds[i]) && uses.Contains(col.Conds[i])) used.Add((xs[i], col.Conds[i]));
        if (st.T == "gen")
        {
            double a = xs.Min() - 22, b = xs.Max() + 22, top = y + 18;
            for (int i = 0; i < col.Conds.Count; i++) if (alive.Contains(col.Conds[i])) { g.Wire(xs[i], y, top, col.Conds[i]); g.Term(xs[i], top); }
            g.Rect(a, top, b - a, 46, "pen", "paper"); g.Line(a, top + 46, b, top); g.T(a + 6, top + 16, "PV", 11, "start", "txt", true);
            g.Line(b - 18, top + 34, b - 6, top + 34); g.Line(b - 18, top + 38, b - 6, top + 38);
            // šipky záření
            foreach (var (ox, oy) in new[] { (b + 8, top - 14), (b + 20, top - 20) })
            { g.Line(ox, oy, ox + 14, oy + 12); g.Line(ox + 8, oy + 12, ox + 14, oy + 12); g.Line(ox + 14, oy + 12, ox + 14, oy + 6); }
            g.T(a - 10, top + 28, st.Bmk, 12, "end", "bmk");
            for (int i = 0; i < st.Lines.Count; i++) g.T(b + 16, top + 22 + i * 13, st.Lines[i], 11, "start", i == 0 ? "mono" : "txt", i == 0);
            return;
        }
        // konce nepoužitých vodičů
        for (int i = 0; i < col.Conds.Count; i++) { var c = col.Conds[i]; if (alive.Contains(c) && !used.Any(u => u.n == c)) { g.Line(xs[i] - 5, y, xs[i] + 5, y); alive.Remove(c); } }
        if (used.Count == 0) return;
        double a2 = used.Min(u => u.x) - 18, b2 = used.Max(u => u.x) + 18;
        if (st.MinW > 0) { a2 = Math.Min(a2, col.Cx - st.MinW / 2); b2 = Math.Max(b2, col.Cx + st.MinW / 2); }
        double top2 = y + 18, cx = (a2 + b2) / 2;
        string Lbl(string n) => System.Text.RegularExpressions.Regex.IsMatch(n, "^L\\d$") && st.One ? "L" : n.Replace("L1", st.Motor ? "U1" : "L1").Replace("L2", st.Motor ? "V1" : "L2").Replace("L3", st.Motor ? "W1" : "L3");
        var bk = BlkOfStage(st);
        if (bk != null)
        {
            var d = Symbols.Get(bk.Code); var map = bk.Map; var bmap = bk.BMap ?? new();
            string Key(string n) { if (st.One && System.Text.RegularExpressions.Regex.IsMatch(n, "^L\\d$")) return "L"; if (n == "PEN") return map.ContainsKey("N") || bmap.ContainsKey("N") ? "N" : "PE"; return n; }
            var conn = used.Where(u => map.ContainsKey(Key(u.n))).ToList(); var bot = used.Where(u => bmap.ContainsKey(Key(u.n))).ToList();
            var first = conn.FirstOrDefault(u => map[Key(u.n)] == 0); if (first == default) first = conn.Count > 0 ? conn[0] : used[0];
            double bx = first.x - d.Top[0] * K, y0 = top2 + 8;
            foreach (var (x, _) in used.Where(u => !map.ContainsKey(Key(u.n)) && !bmap.ContainsKey(Key(u.n)))) g.Line(x - 5, y, x + 5, y);
            foreach (var (x, n) in conn)
            {
                double tx = R2(bx + d.Top[Math.Min(map[Key(n)], d.Top.Length - 1)] * K);
                g.Wire(x, y, top2, n); g.Term(x, top2); g.T(x + 4, top2 - 4, Lbl(n), 8.5, "start", "mono"); g.HWire(x, tx, top2, n); g.Wire(tx, top2, y0, n);
            }
            Csn(g, bk.Code, bx, y0);
            var bb = CsnBox(bk.Code); double yb = R2(y0 - d.Yb * K), xo = R2(bx + bb[2] * K + 14);
            foreach (var (x, n) in bot)
            {
                double bxb = R2(bx + d.Bot[Math.Min(bmap[Key(n)], d.Bot.Length - 1)] * K);
                g.Wire(x, y, top2, n); g.Term(x, top2); g.T(x + 4, top2 - 4, Lbl(n), 8.5, "start", "mono"); g.HWire(x, xo, top2, n); g.Wire(xo, top2, yb + 14, n); g.HWire(xo, bxb, yb + 14, n); g.Wire(bxb, yb, yb + 14, n);
            }
            g.T(bx + bb[0] * K - 10, y0 + 30, st.Bmk, 12, "end", "bmk");
            for (int i = 0; i < st.Lines.Count; i++) g.T(Math.Max(b2, bx + bb[2] * K) + 16, top2 + 14 + i * 13, st.Lines[i], 11, "start", i == 0 ? "mono" : "txt", i == 0);
            return;
        }
        foreach (var (x, n) in used) { g.Wire(x, y, top2, n); g.Term(x, top2); g.T(x + 4, top2 - 4, Lbl(n), 8.5, "start", "mono"); }
        g.Rect(a2, top2, b2 - a2, 56, "pen", "paper");
        double sx = cx, sy = top2 + 28;
        if (LOAD_PICT.TryGetValue(st.Sym, out var pic)) CsnFit(g, pic.code, sx, sy, Math.Min(b2 - a2 - 12, 22 * K), 44, pic.noLeads ? NoLeads(pic.code) : null);
        else switch (st.Sym)
            {
                case "box": g.T(sx, sy + 4, "spotřebič", 10.5, "middle"); break;
                case "ev": g.T(sx, sy - 2, "EV", 13, "middle", "txt", true); g.T(sx, sy + 13, "wallbox", 9.5, "middle"); break;
                case "dc": g.T(sx, sy + 4, "DC zátěž", 10.5, "middle"); break;
                case "plc": g.T(sx, sy - 1, "PLC", 13, "middle", "txt", true); g.T(sx, sy + 13, "24 V DC", 9, "middle"); break;
                case "grid": g.T(sx, sy - 2, "rozvaděč", 10.5, "middle"); g.T(sx, sy + 12, "přípojnice", 9.5, "middle"); break;
            }
        g.T(a2 - 10, top2 + 30, st.Bmk, 12, "end", "bmk");
        for (int i = 0; i < st.Lines.Count; i++) g.T(b2 + 16, top2 + 14 + i * 13, st.Lines[i], 11, "start", i == 0 ? "mono" : "txt", i == 0);
    }

    double DrawCol(Col col)
    {
        int n = col.Conds.Count; double d = col.D;
        var xs = col.Conds.Select((c, i) => col.Cx - (n - 1) * d / 2 + i * d).ToArray();
        double? X(string nm) { int i = col.Conds.IndexOf(nm); return i < 0 ? null : xs[i]; }
        double xL = xs[0], xR = xs[n - 1], y = col.Y0;
        var alive = new HashSet<string>(col.Conds);
        foreach (var st in col.Stages)
        {
            if (st.T is "load" or "gen")
            {
                var bk = st.T == "load" ? BlkOfStage(st) : null;
                double h = (bk != null ? Math.Max(92, 26 + Math.Round(-Symbols.Get(bk.Code).Yb * K) + (bk.BMap != null ? 40 : 18)) : st.T == "load" ? 92 : 74) + st.ExtraH;
                SymLoad(st, y, h, xs, col, alive); y += h; continue;
            }
            var P = new HashSet<string>(st.T is "term" or "cable" ? alive : (IEnumerable<string>)(st.Poles ?? new()));
            var px = new List<(double x, string n)>();
            for (int i = 0; i < n; i++) if (P.Contains(col.Conds[i])) px.Add((xs[i], col.Conds[i]));
            double hh = StageH(st, px) + st.ExtraH;
            // kresba stupně do dočasné scény, procházející vodiče se kreslí nejdřív
            int mark = g.P.Count;
            var (sl, sr) = Sym(st, y, hh, px, xL, xR, X);
            var symPrims = g.P.GetRange(mark, g.P.Count - mark); g.P.RemoveRange(mark, g.P.Count - mark);
            int k = 0; double far = sr ?? xR;
            for (int i = 0; i < n; i++)
            {
                var c = col.Conds[i]; if (!alive.Contains(c) || P.Contains(c)) continue;
                double x = xs[i];
                if (sl != null && x > sl - 4 && x < sr + 4)
                {
                    double xd = sr!.Value + 12 + k * 10, ya = y + 2 + k * 3, yb = y + hh - 2 - k * 3; k++; far = Math.Max(far, xd);
                    g.Wire(x, y, ya, c); g.HWire(x, xd, ya, c); g.Wire(xd, ya, yb, c); g.HWire(xd, x, yb, c); g.Wire(x, yb, y + hh, c);
                }
                else g.Wire(x, y, y + hh, c);
            }
            g.P.AddRange(symPrims);
            double left = Math.Min(xL - 52, (sl ?? xL) - 10), right = Math.Max(xR + 30, far + 14);
            g.T(left, y + hh / 2 + 4, st.Bmk, 12, "end", "bmk");
            for (int i = 0; i < st.Lines.Count; i++) g.T(right, y + hh / 2 - ((st.Lines.Count - 1) * 13) / 2.0 + 4 + i * 13, st.Lines[i], 11, "start", i == 0 ? "mono" : "txt", i == 0);
            if (st.Hl) g.Rect(left - 30, y + 3, right - left + 60, hh - 6, "warn", null, 1, new double[] { 3, 2 });
            y += hh;
        }
        return y;
    }

    static List<Stage> AcStagesB(Item s, AcR r, List<string> conds, int num)
    {
        var n = Defs.NetFor(s.Network, s.CEarth); var br = r.Br; var rc = r.Rc; var cab = r.Cab;
        var ph = conds.Where(c => System.Text.RegularExpressions.Regex.IsMatch(c, "^L\\d$")).ToList(); bool one = n.Ph == 1; var st = new List<Stage>();
        if (!rc.Replaces)
        {
            if (br.Kind == "mcb") st.Add(new Stage { T = "mcb", Bmk = $"-F{num}", Poles = ph, Lines = { br.Code, $"{br.M} {br.Ser}", $"{br.Ch}{J(br.In)} · {br.P}P · {J(br.Icn)} kA" }, Hl = br.Manual });
            else st.Add(new Stage { T = br.Sys == "C" ? "fsd" : "fuse", Bmk = $"-F{num}", Poles = ph, Lines = { $"{br.Code}{(br.Q > 1 ? " ×" + br.Q : "")}", br.Holder != null ? (br.Holder.Generic ? $"spodek {br.Size}" : br.Holder.Code) : "", $"gG {J(br.In)} A · {br.Size}" }, Hl = br.Manual });
        }
        if (rc.Kind == "RCBO") st.Add(new Stage { T = "rcbo", Bmk = $"-F{num}", Poles = new() { ph[0], "N" }, Lines = { rc.Code, $"{rc.M} · {rc.Ch}{J(rc.In)}", $"30 mA · typ {rc.T}" }, Hl = rc.Manual });
        else if (rc.Kind == "RCCB") st.Add(new Stage { T = "rcd", Bmk = $"-Q{num}", Poles = ph.Concat(n.N ? new[] { "N" } : Array.Empty<string>()).ToList(), Lines = { rc.Code, $"{rc.M} · {rc.P}P · {J(rc.In)} A", $"IΔn 30 mA · typ {rc.T}" }, Hl = rc.Manual });
        st.Add(new Stage { T = "term", Bmk = "-X1", Lines = { "svorky rozvaděče" } });
        st.Add(new Stage
        {
            T = "cable", Bmk = $"-W{num}", Codes = one ? new() { [ph[0]] = "BN", ["N"] = "BU", ["PE"] = "GNYE", ["PEN"] = "GNYE" } : CODE,
            Lines = { cab.Name, $"{F(s.Length, 0)} m · ΔU {F(cab.Du)} %", $"Iz,kor {F(cab.Izk, 1)} A{(cab.Up ? " · +1" : "")}" }, Hl = cab.Manual,
        });
        return st;
    }

    /// <summary>Větev spotřebiče; vrací pravý a spodní okraj.</summary>
    (double x2, double y2) DrawBranch(Calc c, Item it, Dictionary<string, EvalResult> EV, Dictionary<string, double> busAc, Dictionary<double, Dictionary<string, double>> busDc)
    {
        EV.TryGetValue(it.Id, out var ev);
        var conds = Layout.BranchConds(c, it, ev); int n = conds.Count;
        var xs = conds.Select((cc, i) => it.X - (n - 1) * D / 2 + i * D).ToArray();
        double yEnd = it.Y + 70;
        for (int i = 0; i < n; i++)
        {
            double? by = it.Kind == "dc" ? (busDc.TryGetValue(it.U, out var m) && m.TryGetValue(conds[i], out var v) ? v : null) : (busAc.TryGetValue(conds[i], out var v2) ? v2 : null);
            if (by != null) { g.Wire(xs[i], by.Value, it.Y, conds[i]); g.Dot(xs[i], by.Value); }
        }
        if (it.Kind == "ac" && ev?.R != null)
        {
            var L = ev.L; bool motor = L.Sym == "motor"; var np = ev.N;
            var uses = motor && np.Ph == 3 ? conds.Where(x => x.StartsWith("L")).Concat(conds.Contains("PEN") ? new[] { "PEN" } : np.Pe ? new[] { "PE" } : Array.Empty<string>()).ToList() : conds;
            var stages = AcStagesB(ev.S, ev.R, conds, it.Num);
            stages.Add(new Stage { T = "load", Sym = L.Sym, Motor = motor, One = np.Ph == 1, Bmk = Calc.BmkOf(it), Uses = uses, Lines = { it.Name, $"Ib {F(ev.Ib, 1)} A · {F(ev.P, 2)} kW", $"cos φ {F(ev.S.Cosphi)}{(np.Ph == 1 ? " · fáze " + (ev.Phase == "" ? "L1" : ev.Phase) : "")}" } });
            yEnd = DrawCol(new Col { Cx = it.X, Y0 = it.Y, D = D, Conds = conds, Stages = stages });
        }
        else if (it.Kind == "dc" && ev?.Dc != null)
        {
            var R = ev.Dc; var t = Defs.DCT.GetValueOrDefault(it.DcType) ?? Defs.DCT["dcGeneric"]; var st = new List<Stage>();
            if (R.Br != null && R.Elm) st.Add(new Stage { T = "elm", Bmk = $"-F{it.Num}", Poles = new() { "L+" }, Lines = { R.Br.Code, $"{R.Br.M} {R.Br.Ser}", $"{J(R.Br.In)} A · 24 V DC" }, Hl = R.Manual });
            else if (R.Br != null) st.Add(new Stage { T = "mcb", Bmk = $"-F{it.Num}", Poles = R.Br.P == "2" ? new() { "L+", "L−" } : new() { "L+" }, Lines = { R.Br.Code, $"{R.Br.M} {R.Br.Ser}", $"{R.Br.Ch}{J(R.Br.In)} · {R.Br.P}P · DC {J(R.Br.Dc)} V" }, Hl = R.Manual });
            st.Add(new Stage { T = "term", Bmk = "-X2", Lines = { "svorky DC rozvodu" } });
            if (R.Cs != null) st.Add(new Stage { T = "cable", Bmk = $"-W{it.Num}", Codes = new() { ["L+"] = "RD", ["L−"] = "BK" }, Lines = { R.CabName, $"{F(it.Length, 0)} m · ΔU {F(R.Cs.Du)} %", $"Iz,kor {F(R.Cs.Izk, 1)} A" }, Hl = R.Cs.Manual });
            st.Add(new Stage { T = "load", Sym = t.Sym == "dcm" ? "motor" : t.Sym, Motor = t.Sym == "dcm", Dc = true, MinW = 84, Bmk = Calc.BmkOf(it), Lines = { it.Name, $"I {F(ev.Ib, 1)} A · {J(it.U)} V DC", $"P {F(ev.Ib * it.U, 0)} W" } });
            yEnd = DrawCol(new Col { Cx = it.X, Y0 = it.Y, D = D, Conds = new() { "L+", "L−" }, Stages = st });
        }
        else if (it.Kind == "pv" && ev?.Pv != null)
        {
            var pr = ev.Pv; var cab = ev.PvCab!; var ar = ev.Ar; var s = it; double ul = Math.Ceiling(pr.VocMax / 100) * 100;
            var acSt = ar != null ? AcStagesB(ev.AcSide!, ar, conds, it.Num) : new();
            acSt.Add(new Stage { T = "load", Sym = "inv", MinW = 150, Bmk = $"-U{it.Num}", Uses = conds, Lines = { it.Name, $"střídač {F(s.Pac, 1)} kW AC", $"MPPT {J(s.MpptMin)}–{J(s.MpptMax)} V" } });
            double y1 = DrawCol(new Col { Cx = it.X, Y0 = it.Y, D = D, Conds = conds, Stages = acSt });
            var dcSt = new List<Stage>
            {
                new() { T = "sw", Bmk = $"-Q{it.Num}.1", Poles = new() { "L+", "L−" }, Lines = { "DC odpojovač", $"≥ {J(ul)} V DC · {J(Math.Ceiling(pr.IArr))} A", "DC-PV2" } },
                new() { T = "spd", Bmk = $"-F{it.Num}.2", Poles = new() { "L+", "L−" }, Lines = { "SPD T2 DC", $"Ucpv ≥ {J(Math.Ceiling(pr.VocMax / 50) * 50)} V" } },
            };
            if (pr.FuseNeeded) dcSt.Add(new Stage { T = "fuse", Bmk = $"-F{it.Num}.1", Poles = new() { "L+", "L−" }, Lines = { $"gPV {(pr.Fuse != null ? J(pr.Fuse) : "?")} A", "10×38" } });
            dcSt.Add(new Stage { T = "cable", Bmk = $"-W{it.Num}.1", Codes = new() { ["L+"] = "RD", ["L−"] = "BK", ["PE"] = "GNYE" }, Lines = { $"H1Z2Z2-K 1×{Sz(cab.S)}", $"{J(s.Lstr)} m · ΔU {F(cab.Du, 2)} %", $"Iz,kor {F(cab.Izk, 1)} A" }, Hl = s.SelCab != "" });
            dcSt.Add(new Stage { T = "gen", Bmk = $"-G{it.Num}", Lines = { $"FV pole {J(s.Ns)} × {J(s.Np)}", $"{F(pr.Pdc / 1000)} kWp", $"Voc,max {F(pr.VocMax, 0)} V" } });
            yEnd = DrawCol(new Col { Cx = it.X, Y0 = y1 - 18, D = D, Conds = new() { "L+", "L−", "PE" }, Stages = dcSt });
        }
        else g.T(it.X, it.Y + 30, $"{Calc.BmkOf(it)} – návrh nelze provést", 12, "middle", "bad");
        var f = Layout.Fp(c, it, EV); double ya = it.Y - 12, yb2 = yEnd + 8;
        bool pass = ev?.Pass ?? false;
        g.T(f.x1 + 6, ya + 17, pass ? "✓" : "✕", 15, "start", pass ? "ok" : "bad");
        g.Hits.Add(new HitBox { Id = it.Id, X = f.x1, Y = ya, W = f.x2 - f.x1, H = yb2 - ya, Pass = pass });
        return (f.x2, yb2);
    }

    public sealed class TitleBlock { public string Prj = "", Title = "", State = "", Eq = "", Page = ""; }

    void PageFrame(double W, double H, TitleBlock tb, bool grid)
    {
        double yT = H - 70;
        g.P.Insert(0, new Prim { K = PrimKind.Rect, X1 = 0, Y1 = 0, W = W, H = H, Fill = "paper" });
        if (grid) g.P.Insert(1, new Prim { K = PrimKind.GridDots, X1 = 12, Y1 = 24, W = W - 24, H = yT - 26, R = GRIDU });
        g.Rect(10, 10, W - 20, H - 20, "frame", null, 1.4); g.Line(10, 22, W - 10, 22, "frame", .7);
        int nc = Math.Max(10, (int)Math.Round((W - 20) / 168)); double cw = (W - 20) / nc;
        for (int i = 0; i < nc; i++) { double x = 10 + i * cw; if (i > 0) g.Line(x, 10, x, 22, "frame", .7); g.T(x + cw / 2, 20, i.ToString(), 9, "middle", "tb"); }
        double w = W - 20; var c = new[] { 10, 140, 140 + w * .36, 140 + w * .58, 140 + w * .72, W - 10 };
        g.Rect(10, yT, w, 60, "frame", null, 1.4);
        foreach (var x in c.Skip(1).Take(c.Length - 2)) g.Line(x, yT, x, H - 10, "frame", .7);
        g.Line(140, yT + 30, W - 10, yT + 30, "frame", .7);
        g.T(75, yT + 28, "KJ", 22, "middle", "tb", true); g.T(75, yT + 46, "Konfigurátor", 9.5, "middle", "tb");
        void Cell(int i, string a, string va, string b, string vb) { g.T(c[i] + 6, yT + 11, a, 8, "start", "tb"); g.T(c[i] + 6, yT + 25, va, 12, "start", "tb", true); g.T(c[i] + 6, yT + 41, b, 8, "start", "tb"); g.T(c[i] + 6, yT + 54, vb, 10.5, "start", "tb"); }
        Cell(1, "Projekt", tb.Prj, "Strana", tb.Title); Cell(2, "Normy", "ČSN EN 60617 · ČSN EN 61082-1", "Zpracoval", Defs.APP_NAME);
        Cell(3, "Datum", DateCz(DateTime.Now), "Stav", tb.State); Cell(4, "Označení", tb.Eq, "List", tb.Page);
    }

    /// <summary>Přívodní část podle soustavy uzemnění: rozdělení PEN (TN-C-S), uzemnění HOP / zemnič (TT), hlídač izolace (IT).</summary>
    void EarthG(NetDef sup, Dictionary<string, double> m, double ra)
    {
        double yb = m.Values.Max(), yE = yb + 46;
        void Note(double x, double y, string t) => g.T(x, y, t, 9, "start", "note");
        void Gnd(double x, double y0, string lab) { g.Wire(x, y0, yE, "PE"); g.Dot(x, y0); Csn(g, "PROFEL00C44W7A", x, yE, 2.4); Note(x + 12, yE + 4, lab); }
        if (sup.Earth == "TN-C-S" && m.ContainsKey("N") && m.ContainsKey("PE"))
        {
            g.Wire(56, m["N"], m["PE"], "N"); g.Dot(56, m["N"]); g.Dot(56, m["PE"]); Note(60, m["N"] - 4, "PEN → PE + N");
            Gnd(100, m["PE"], "HOP – uzemnění PEN");
        }
        else if (sup.Earth == "TN-C" && m.ContainsKey("PEN")) Gnd(100, m["PEN"], "uzemnění PEN");
        else if (sup.Earth == "TN-S" && m.ContainsKey("PE")) { Note(48, yb + 18, "PE a N samostatně od zdroje"); Gnd(100, m["PE"], "HOP"); }
        else if (sup.Earth == "TT" && m.ContainsKey("PE")) { Gnd(100, m["PE"], $"zemnič RA {Sz(ra)} Ω"); Note(48, yb + 18, "N není spojen s PE"); }
        else if (sup.Earth == "IT" && m.ContainsKey("PE"))
        {
            // hlídač izolace – měřicí relé (vlastní kresba dle popisu IEC 60617, třída měřicích relé)
            double x = 64, yT = yb + 16, w = 32, h = 22, yL = m["L1"];
            g.Wire(x, yL, yT, "L1"); g.Dot(x, yL); g.Rect(x - w / 2, yT, w, h); g.T(x, yT + 15, "R<", 10, "middle", "mono", true);
            g.HWire(x + w / 2, 100, yT + h / 2, "PE"); g.T(x - w / 2, yT + h + 11, "-P0 IMD", 8.5, "start", "mono", true); Gnd(100, m["PE"], "uzemnění neživých částí");
        }
    }

    /// <summary>Sestaví stranu výkresu „AC“ nebo „DC“.</summary>
    public static Scene Page(Calc c, string pg, Dictionary<string, EvalResult> EV, Summary? SUM, string wsName, int wsCount, string pcode, bool color, bool grid)
    {
        var sc = new Scene { Color = color }; var sch = new Schematic(sc);
        var busAc = Layout.BusAc(c); var busDc = Layout.BusDc(c);
        var items = c.PRJ.Items.Where(x => Calc.PageOf(x) == pg).ToList();
        double W = Layout.PAGE_W, H = Layout.PAGE_H;
        foreach (var it in items) { var (x2, y2) = sch.DrawBranch(c, it, EV, busAc, busDc); W = Math.Max(W, x2 + 80); H = Math.Max(H, y2 + 110); }
        W = Math.Ceiling(W / GRIDU) * GRIDU; H = Math.Ceiling(H / GRIDU) * GRIDU;
        // přípojnice se kreslí pod větvemi
        var body = sc.P.ToList(); sc.P.Clear();
        if (pg == "AC")
        {
            var sup = c.SupNet();
            foreach (var cn in Layout.CondsAc(c.PRJ.Supply, c.PRJ.Earth)) { double y = busAc[cn]; sc.HWire(40, W - 40, y, cn); sc.T(34, y + 4, cn, 10, "end", "mono", true); sc.T(W - 34, y + 4, cn, 10, "start", "mono", true); }
            sch.EarthG(sup, busAc, c.PRJ.Ra);
            sc.T(40, Layout.BUS_Y0 - 22, $"Přívod: {sup.Short} · Ik {Sz(c.PRJ.Ik)} kA{(sup.Earth == "TT" ? $" · RA {Sz(c.PRJ.Ra)} Ω" : sup.Pe ? $" · Zs₀ {Sz(c.PRJ.Zs0)} Ω" : "")}", 11, "start", "note");
            if (SUM != null && SUM.MainIn != null && SUM.Ac.Count > 0) sc.T(W - 40, Layout.BUS_Y0 - 22, $"Hlavní jistič orientačně {(sup.Ph == 3 ? "3P" : "1P")} {J(SUM.MainIn)} A (Imax·β = {F(SUM.Imax, 1)} A)", 11, "end", "note");
        }
        else
        {
            foreach (var gr in c.DcGroups())
            {
                var b = busDc[gr.U]; var sg = SUM?.Groups.FirstOrDefault(x => x.U == gr.U);
                foreach (var n in new[] { "L+", "L−" }) { sc.HWire(40, W - 40, b[n], n); sc.T(34, b[n] + 4, n, 10, "end", "mono", true); sc.T(W - 34, b[n] + 4, n, 10, "start", "mono", true); }
                sc.T(W - 40, b["L+"] - 6, $"DC {J(gr.U)} V · ΣI {F(sg?.I ?? 0, 1)} A · zdroj ≥ {F(sg?.Src ?? 0, 1)} A (doporučení, rezerva 25 %)", 10.5, "end", "note");
            }
        }
        sc.P.AddRange(body);
        int bad = items.Count(x => EV.TryGetValue(x.Id, out var e) && !e.Pass);
        sch.PageFrame(W, H, new TitleBlock
        {
            Prj = wsCount > 1 ? $"{wsName} – {c.PRJ.Name}" : c.PRJ.Name, Title = pg == "AC" ? "=AC  Hlavní rozvod AC" : "=DC  Rozvod DC",
            State = items.Count > 0 ? (bad > 0 ? $"{bad} nevyhovuje" : "vyhovuje") : "prázdná", Eq = $"={pg}{pcode}", Page = pg == "AC" ? "1 / 2" : "2 / 2",
        }, grid);
        sc.W = W; sc.H = H;
        return sc;
    }

    /// <summary>Piktogram palety 32 × 32 (instalační značky ČSN z výkresů uživatele).</summary>
    public static Scene Icon(string sym)
    {
        var s = new Scene { W = 32, H = 32 };
        void Pic(string code, Func<SymEl, int, bool>? only = null) => CsnFit(s, code, 16, 16, 26, 24, only, 9, "ink", 1.6);
        void Box(string t) { Pic("PROFEL00C6YGGA", (e, _) => e.K != "t"); s.P.Add(new Prim { K = PrimKind.Text, X1 = 16, Y1 = 19, Text = t, Size = 8, Anchor = "middle", Fill = "ink", Bold = true }); }
        switch (sym)
        {
            case "lamp": Pic("KTOBZNVR", NoLeads("KTOBZNVR")); break;
            case "socket": Pic("PROFEL0046UDHA"); break;
            case "heat": Pic("PROFEL00C8FB8A"); break;
            case "hp": Pic("PROFEL00CESUOA"); break;
            case "ev": Box("EV"); break;
            case "motor": Pic("MOST3F"); break;
            case "vfd": Pic("PROFEL00D23H8A"); break;
            case "dc": Box("DC"); break;
            case "plc": Box("PLC"); break;
            case "dcm": Pic("MOSS"); break;
            case "fan": Pic("PROFEL00CU7UAA"); break;
            case "boiler": Pic("PROFEL00CTR61A"); break;
            case "kotel": Pic("KOTL3F"); break;
            case "grid": Box("RP"); break;
            case "trafo": Pic("TR1FSI"); break;
            case "psu": Pic("US1FOZ"); break;
            case "coil": Pic("CVOBZN"); break;
            case "pv":
                s.Rect(4, 10, 20, 16, "ink", null, 1.6); s.Line(4, 26, 24, 10, "ink", 1.6);
                s.P.Add(new Prim { K = PrimKind.Text, X1 = 6, Y1 = 18, Text = "PV", Size = 7, Fill = "ink", Bold = true });
                s.Line(23, 3, 27, 7, "ink", 1.4); s.Line(25, 7, 27, 7, "ink", 1.4); s.Line(27, 7, 27, 5, "ink", 1.4);
                s.Line(27, 1, 31, 5, "ink", 1.4); s.Line(29, 5, 31, 5, "ink", 1.4); s.Line(31, 5, 31, 3, "ink", 1.4);
                break;
            default: Pic("PROFEL00C6YGGA", (e, _) => e.K != "t"); break;
        }
        return s;
    }
}
