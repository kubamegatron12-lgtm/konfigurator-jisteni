// Výpočetní jádro – čisté funkce bez UI.
// Zdroje tabulek: ČSN 33 2000-5-52 ed. 2 (IEC 60364-5-52) příl. B, ČSN 33 2000-4-41 ed. 3, ČSN 33 2000-4-43,
// ČSN 33 2000-7-712 ed. 2 (IEC 60364-7-712), IEC 62548, ČSN EN 50618 (H1Z2Z2-K), ČSN 33 2130 ed. 3.
namespace Kj.Core;

public sealed class CondRow
{
    public double S, Iz, Izk, Du;
    public double? Zs, Ik1;
    public bool? Disc;
    public bool OkMin, Ok;
    // výsledek volby (pick)
    public bool Up, Manual;
    public CondRow? Base;
    public CondRow Clone() => (CondRow)MemberwiseClone();
}

public sealed class CondResult
{
    public List<CondRow> Rows = new();
    public int Idx;
    public double Kt, Ks;
    public string Ins = "PVC", Mat = "Cu";
}

/// <summary>Vstup dimenzování vodiče.</summary>
public sealed class CondInput
{
    public string Ins = "PVC", Mat = "Cu", Method = "C";
    public int Loaded = 2, Grouping = 1;
    public double Temp = 30, In, Ib, L, U, Cos = 1, MaxDrop = 5, MinS, U0;
    public object Ph = 1; // 1, 3 nebo "dc"
    public double? Zs0, Ia, Ulim;
    public string FuseNote = "";
    public CondInput Clone() => (CondInput)MemberwiseClone();
}

public sealed class NormType { public string Mat = "", Ins = "", Type = "", Cls = "", Std = "", Use = ""; }

public sealed class DcKindInfo { public string Label = "", Rcd = "", Note = ""; }

public sealed class PvInput
{
    public double Pmax, Voc, Isc, Vmp, Imp, BetaVoc, Irm, Ns, Np, Tmin, Tcell, Tamb, L, Lmain, MaxDrop, MinS;
    public double? BetaVmp;
    public int Grouping = 1;
}

public sealed class PvCab { public double S, Iz, Izk, Du; public bool Ok; }

public sealed class PvResult
{
    public double VocMax, VmpMin, VmpMax, IscStr, IArr, Pdc, FuseMin, FuseMax, ReqI, Kta;
    public bool FuseNeeded;
    public double? Fuse;
    public List<PvCab> Cab = new();
    public int Ci;
    public List<PvCab>? Main;
    public int Mi = -1;
}

public static class Engine
{
    public static readonly double[] SIZES = { 1.5, 2.5, 4, 6, 10, 16, 25, 35, 50, 70, 95, 120 };

    // Iz [A] Cu – tab. B.52.2 (PVC, 2 zatížené), B.52.4 (PVC, 3 zatížené), B.52.3 a B.52.5 (XLPE/EPR)
    public static readonly Dictionary<string, Dictionary<string, Dictionary<int, double[]>>> IZ = new()
    {
        ["PVC"] = new()
        {
            ["A2"] = new() { [2] = new double[] { 14, 18.5, 25, 32, 43, 57, 75, 92, 110, 139, 167, 192 }, [3] = new double[] { 13, 17.5, 23, 29, 39, 52, 68, 83, 99, 125, 150, 172 } },
            ["B2"] = new() { [2] = new double[] { 16.5, 23, 30, 38, 52, 69, 90, 111, 133, 168, 201, 232 }, [3] = new double[] { 15, 20, 27, 34, 46, 62, 80, 99, 118, 149, 179, 206 } },
            ["C"] = new() { [2] = new double[] { 19.5, 27, 36, 46, 63, 85, 112, 138, 168, 213, 258, 299 }, [3] = new double[] { 17.5, 24, 32, 41, 57, 76, 96, 119, 144, 184, 223, 259 } },
            ["E"] = new() { [2] = new double[] { 22, 30, 40, 51, 70, 94, 119, 148, 180, 232, 282, 328 }, [3] = new double[] { 18.5, 25, 34, 43, 60, 80, 101, 126, 153, 196, 238, 276 } },
            ["D1"] = new() { [2] = new double[] { 22, 29, 37, 46, 60, 78, 99, 119, 140, 173, 204, 231 }, [3] = new double[] { 18, 24, 30, 38, 50, 64, 82, 98, 116, 143, 169, 192 } },
        },
        ["XLPE"] = new()
        {
            ["A2"] = new() { [2] = new double[] { 18.5, 25, 33, 42, 57, 76, 99, 121, 145, 183, 220, 253 }, [3] = new double[] { 16.5, 22, 30, 38, 51, 68, 89, 109, 130, 164, 197, 227 } },
            ["B2"] = new() { [2] = new double[] { 22, 30, 40, 51, 69, 91, 119, 146, 175, 221, 265, 305 }, [3] = new double[] { 19.5, 26, 35, 44, 60, 80, 105, 128, 154, 194, 233, 268 } },
            ["C"] = new() { [2] = new double[] { 24, 33, 45, 58, 80, 107, 138, 171, 209, 269, 328, 382 }, [3] = new double[] { 22, 30, 40, 52, 71, 96, 119, 147, 179, 229, 278, 322 } },
            ["E"] = new() { [2] = new double[] { 26, 36, 49, 63, 86, 115, 149, 185, 225, 289, 352, 410 }, [3] = new double[] { 23, 32, 42, 54, 75, 100, 127, 158, 192, 246, 298, 346 } },
            ["D1"] = new() { [2] = new double[] { 25, 33, 43, 53, 71, 91, 116, 139, 164, 203, 239, 271 }, [3] = new double[] { 21, 28, 36, 44, 58, 75, 96, 115, 135, 167, 197, 223 } },
        },
    };

    public static readonly List<KeyValuePair<string, string>> METHODS = new()
    {
        new("C", "C – na zdi / pod omítkou bez trubky"),
        new("B2", "B2 – v trubce nebo liště na zdi"),
        new("A2", "A2 – v trubce v tepelně izolační stěně"),
        new("E", "E – volně ve vzduchu / perforovaný žlab"),
        new("D1", "D1 – v chráničce v zemi"),
    };
    public static string MethodLabel(string k) => METHODS.FirstOrDefault(x => x.Key == k).Value ?? k;

    static readonly Dictionary<string, Dictionary<string, double[][]>> TEMP = new()
    {
        ["PVC"] = new()
        {
            ["air"] = new[] { new[] { 10, 1.22 }, new[] { 15, 1.17 }, new[] { 20, 1.12 }, new[] { 25, 1.06 }, new[] { 30, 1.0 }, new[] { 35, .94 }, new[] { 40, .87 }, new[] { 45, .79 }, new[] { 50, .71 }, new[] { 55, .61 }, new[] { 60, .5 } },
            ["gnd"] = new[] { new[] { 10, 1.1 }, new[] { 15, 1.05 }, new[] { 20, 1.0 }, new[] { 25, .95 }, new[] { 30, .89 }, new[] { 35, .84 }, new[] { 40, .77 }, new[] { 45, .71 }, new[] { 50, .63 } },
        },
        ["XLPE"] = new()
        {
            ["air"] = new[] { new[] { 10, 1.15 }, new[] { 15, 1.12 }, new[] { 20, 1.08 }, new[] { 25, 1.04 }, new[] { 30, 1.0 }, new[] { 35, .96 }, new[] { 40, .91 }, new[] { 45, .87 }, new[] { 50, .82 }, new[] { 55, .76 }, new[] { 60, .71 }, new[] { 65, .65 }, new[] { 70, .58 } },
            ["gnd"] = new[] { new[] { 10, 1.07 }, new[] { 15, 1.04 }, new[] { 20, 1.0 }, new[] { 25, .96 }, new[] { 30, .93 }, new[] { 35, .89 }, new[] { 40, .85 }, new[] { 45, .8 }, new[] { 50, .76 }, new[] { 55, .71 }, new[] { 60, .65 } },
        },
    };
    static readonly Dictionary<string, double[]> GROUP = new()
    {
        ["bunched"] = new[] { 1, .8, .7, .65, .6, .57, .54, .52, .5 },
        ["tray"] = new[] { 1, .88, .82, .77, .75, .73, .73, .72, .72 },
        ["ground"] = new[] { 1, .85, .75, .7, .65, .6, .57, .55, .53 },
    };
    /// <summary>Ω·mm²/m pro výpočet úbytku (1,25 × ρ20, příl. G).</summary>
    public static readonly Dictionary<string, double> RHO = new() { ["Cu"] = 0.0225, ["Al"] = 0.036 };
    /// <summary>Orientační poměr Iz Al/Cu – ověřte v tab. B.52 pro Al.</summary>
    public const double AL_FACTOR = 0.78;
    /// <summary>Min. průřez pevného silového vedení (tab. 52.2).</summary>
    public static readonly Dictionary<string, double> MIN_S = new() { ["Cu"] = 1.5, ["Al"] = 16 };
    // H1Z2Z2-K dle ČSN EN 50618 tab. A.3: jeden kabel volně ve vzduchu, okolí 60 °C, vodič 120 °C
    public static readonly double[] PV_SIZES = { 1.5, 2.5, 4, 6, 10, 16, 25, 35 };
    public static readonly double[] PV_IZ = { 30, 41, 55, 70, 98, 132, 176, 218 };
    public static readonly double[] GPV = { 1, 2, 3, 4, 6, 8, 10, 12, 15, 16, 20, 25, 30, 32 };
    public static readonly Dictionary<string, double> MAG = new() { ["B"] = 5, ["C"] = 10, ["D"] = 20 };
    public static readonly Dictionary<string, double> MAGLO = new() { ["B"] = 3, ["C"] = 5, ["D"] = 10 };

    static double Factor(double[][] tbl, double t) { foreach (var r in tbl) if (r[0] >= t) return r[1]; return 0; }
    public static double KT(string ins, string method, double t) => Factor(TEMP[ins][method == "D1" ? "gnd" : "air"], t);
    public static double KS(string method, int n) => (method == "E" ? GROUP["tray"] : method == "D1" ? GROUP["ground"] : GROUP["bunched"])[Math.Min(Math.Max(n, 1), 9) - 1];

    /// <summary>Dimenzování vodiče: vrací všechny průřezy s parametry a index minimálního vyhovujícího.
    /// Ulim: mez Zs·Ia (TN: U0; IT 2. porucha: U/2 bez N, U0/2 s N – ČSN 33 2000-4-41, 411.6.4).</summary>
    public static CondResult Conductor(CondInput o)
    {
        string ins = string.IsNullOrEmpty(o.Ins) ? "PVC" : o.Ins, mat = string.IsNullOrEmpty(o.Mat) ? "Cu" : o.Mat;
        double kt = KT(ins, o.Method, o.Temp), ks = KS(o.Method, o.Grouping);
        var tbl = IZ[ins][o.Method][o.Loaded];
        bool dc = o.Ph is string;
        int ph = dc ? 0 : Convert.ToInt32(o.Ph);
        var res = new CondResult { Kt = kt, Ks = ks, Ins = ins, Mat = mat };
        for (int i = 0; i < SIZES.Length; i++)
        {
            double S = SIZES[i];
            double iz = tbl[i] * (mat == "Al" ? AL_FACTOR : 1), izk = iz * kt * ks;
            double rho = RHO[mat], cos = dc ? 1 : Math.Min(Math.Max(o.Cos == 0 ? 1 : o.Cos, .1), 1);
            double du = (ph == 3 ? Math.Sqrt(3) : 2) * o.Ib * o.L * rho * cos * 100 / (S * o.U);
            double? zs = o.Zs0 != null ? o.Zs0 + 2 * rho * o.L / S : null;
            bool? disc = zs != null && o.Ia is double ia && ia != 0 ? zs * ia <= (o.Ulim ?? o.U0) : null;
            bool okMin = S >= Math.Max(o.MinS, MIN_S[mat]);
            bool ok = okMin && izk >= o.In && du <= o.MaxDrop && disc != false;
            res.Rows.Add(new CondRow { S = S, Iz = iz, Izk = izk, Du = du, Zs = zs, Disc = disc, OkMin = okMin, Ok = ok, Ik1 = zs is double z && z != 0 ? o.U0 / z : null });
        }
        int idx = res.Rows.FindIndex(r => r.Ok);
        if (idx < 0) idx = res.Rows.FindIndex(r => r.OkMin && r.Izk >= o.In && r.Du <= o.MaxDrop);
        res.Idx = idx;
        return res;
    }

    public static CondRow? Pick(CondResult c, bool up)
    {
        if (c.Idx < 0) return null;
        int i = Math.Min(c.Idx + (up ? 1 : 0), c.Rows.Count - 1);
        var r = c.Rows[i].Clone(); r.Up = up && i > c.Idx; r.Base = c.Rows[c.Idx];
        return r;
    }

    /// <summary>Doporučené typy vodičů dle norem pro daný průřez a provedení.</summary>
    public static List<NormType> NormTypes(string fmt, string cat)
    {
        bool j = fmt.Contains('G');
        string n = System.Text.RegularExpressions.Regex.Replace(fmt, "[GX]", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return new()
        {
            new() { Mat = "Cu", Ins = "PVC", Type = $"CYKY-{(j ? "J" : "O")} {n}×S", Cls = "třída 1 (plný) do 16 mm², nad třída 2", Std = "ČSN 34 7659-3 / HD 603", Use = "pevné uložení v budovách, pod omítku, do země" },
            new() { Mat = "Cu", Ins = "XLPE", Type = $"1-CXKH-R-{(j ? "J" : "O")} {n}×S", Cls = "třída 1 / 2", Std = "ČSN EN 50575, B2ca-s1,d1,a1 (dle provedení)", Use = "únikové cesty, veřejné budovy (bezhalogenový, 90 °C)" },
            new() { Mat = "Cu", Ins = "PVC", Type = $"H05VV-F {n}×S", Cls = "třída 5 (jemně lanovaný)", Std = "ČSN EN 50525-2-11", Use = "pohyblivé přívody spotřebičů (do 2,5 mm²)" },
            new() { Mat = "Al", Ins = "PVC", Type = $"AYKY-{(j ? "J" : "O")} {n}×S", Cls = "třída 2 (lanovaný sektorový)", Std = "ČSN 34 7659-3", Use = "napájecí vedení od 16 mm² (" + (cat == "domestic" ? "v bytech nevhodné" : "průmysl, rozvody") + ")" },
        };
    }

    // DC složka reziduálního proudu → typ RCD (ČSN EN 61008/61009, IEC 62423, IEC 62955)
    public static readonly Dictionary<string, DcKindInfo> DC_KIND = new()
    {
        ["none"] = new() { Label = "Bez DC složky (odporová zátěž, žárovky)", Rcd = "A", Note = "Typ AC se pro nové instalace nedoporučuje; typ A je minimální volba." },
        ["pulse"] = new() { Label = "Pulzující DC (1f usměrňovač, spínaný zdroj, LED)", Rcd = "A", Note = "Typ A zachytí pulzující DC a hladkou složku do 6 mA." },
        ["mixed"] = new() { Label = "Smíšené frekvence (1f frekvenční měnič, TČ, pračka)", Rcd = "F", Note = "Typ F – smíšené frekvence, hladká DC složka do 10 mA." },
        ["smooth"] = new() { Label = "Hladký DC > 6 mA (3f měnič, 3f usměrňovač, FV střídač bez oddělení)", Rcd = "B", Note = "Typ B (IEC 62423) – hladké DC reziduální proudy; před ním nesmí být typ A/F." },
        ["ev"] = new() { Label = "Nabíjecí stanice EV (IEC 61851)", Rcd = "A+RDC-DD", Note = "Typ A + detekce DC 6 mA (RDC-DD, IEC 62955) v wallboxu, jinak typ B." },
    };

    /// <summary>Fotovoltaický string (IEC 62548, ČSN 33 2000-7-712 ed. 2).</summary>
    public static PvResult Pv(PvInput p)
    {
        double b = p.BetaVoc / 100, bv = (p.BetaVmp ?? p.BetaVoc) / 100;
        var r = new PvResult();
        r.VocMax = p.Ns * p.Voc * (1 + b * (p.Tmin - 25));
        r.VmpMin = p.Ns * p.Vmp * (1 + bv * (p.Tcell - 25));
        r.VmpMax = p.Ns * p.Vmp * (1 + bv * (p.Tmin - 25));
        r.IscStr = 1.25 * p.Isc; r.IArr = p.Np * r.IscStr;
        r.Pdc = p.Ns * p.Np * p.Pmax;
        r.FuseNeeded = p.Np >= 3 && (p.Np - 1) * r.IscStr > p.Irm;
        r.FuseMin = 1.5 * p.Isc; r.FuseMax = Math.Min(2.4 * p.Isc, p.Irm != 0 ? p.Irm : 1e9);
        if (r.FuseNeeded) { foreach (var i in GPV) if (i >= r.FuseMin && i <= r.FuseMax) { r.Fuse = i; break; } }
        double ta = p.Tamb; r.Kta = ta <= 60 ? 1 : Math.Sqrt(Math.Max(120 - ta, 0) / 60);
        r.ReqI = r.FuseNeeded ? (r.Fuse ?? r.FuseMax) : (p.Np <= 2 ? r.IscStr : (p.Np - 1) * r.IscStr);
        for (int i = 0; i < PV_SIZES.Length; i++)
        {
            double S = PV_SIZES[i];
            double izk = PV_IZ[i] * r.Kta * (p.Grouping > 1 ? KS("E", p.Grouping) : 1);
            double du = 2 * p.L * p.Imp * RHO["Cu"] * 100 / (S * p.Ns * p.Vmp);
            r.Cab.Add(new PvCab { S = S, Iz = PV_IZ[i], Izk = izk, Du = du, Ok = S >= p.MinS && izk >= r.ReqI && du <= p.MaxDrop });
        }
        r.Ci = r.Cab.FindIndex(x => x.Ok); if (r.Ci < 0) r.Ci = r.Cab.Count - 1;
        // Hlavní DC vedení (rozvaděč stringů → střídač)
        if (p.Np > 1)
        {
            r.Main = new();
            for (int i = 0; i < PV_SIZES.Length; i++)
            {
                double S = PV_SIZES[i], izk = PV_IZ[i] * r.Kta, du = 2 * p.Lmain * p.Np * p.Imp * RHO["Cu"] * 100 / (S * p.Ns * p.Vmp);
                r.Main.Add(new PvCab { S = S, Iz = PV_IZ[i], Izk = izk, Du = du, Ok = izk >= r.IArr && du <= p.MaxDrop });
            }
            r.Mi = r.Main.FindIndex(x => x.Ok); if (r.Mi < 0) r.Mi = r.Main.Count - 1;
        }
        return r;
    }
}

/// <summary>Pojistky gG (IEC 60269-1 / ČSN EN 60269-1).
/// Smluvní tavný proud I2 = k·In: k = 2,1 (In ≤ 4 A), 1,9 (4 &lt; In &lt; 16 A), 1,6 (In ≥ 16 A).
/// Brány tab. 3: [Imin(10 s), Imax(5 s), Imin(0,1 s), Imax(0,1 s)] pro In ≥ 16 A; pod 16 A orientační odhad.</summary>
public static class Fuse
{
    public static readonly Dictionary<double, double[]> GATE = new()
    {
        [16] = new double[] { 33, 65, 85, 150 }, [20] = new double[] { 42, 85, 110, 200 }, [25] = new double[] { 52, 110, 150, 260 },
        [32] = new double[] { 75, 150, 200, 350 }, [35] = new double[] { 87, 173, 230, 400 }, [40] = new double[] { 95, 190, 260, 450 },
        [50] = new double[] { 125, 250, 350, 610 }, [63] = new double[] { 160, 320, 450, 820 }, [80] = new double[] { 215, 425, 610, 1100 },
        [100] = new double[] { 290, 580, 820, 1450 }, [125] = new double[] { 355, 715, 1100, 1910 },
    };
    public static double K2(double In) => In <= 4 ? 2.1 : In < 16 ? 1.9 : 1.6;
    static (double[] g, bool est) Gate(double In) => GATE.TryGetValue(In, out var g) ? (g, In == 35) : (new[] { 2.1 * In, 4.6 * In, 5.5 * In, 10 * In }, true);
    /// <summary>Ia pro požadovaný čas odpojení: 5 s = Imax(5 s); 0,4 s = log-log interpolace mezi Imax(5 s) a Imax(0,1 s).</summary>
    public static (double Ia, bool Est) Ia(double In, double t)
    {
        var (g, est) = Gate(In);
        double v = t >= 5 ? g[1] : g[1] * Math.Pow(g[3] / g[1], Math.Log(5 / t) / Math.Log(50));
        return (v, est || t < 5);
    }
}
