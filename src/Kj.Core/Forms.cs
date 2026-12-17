using System.Reflection;
using System.Text.Json.Serialization;
using Kj.Core;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.Core;

/// <summary>Vlastnost v dialogu vlastností (řádek tabulky Vlastnost / Hodnota).</summary>
public sealed class Field
{
    public string K = "", L = "", T = "txt";     // txt / num / sel / rad / chk
    public Func<object, List<(string v, string t)>>? O;
    public Func<object, bool>? Show, Dis;
    public Func<object, string>? Hf;
    public string? H;
    public double? Step, Min, Max;
    public bool Col;
}
public sealed class Section { public string T = ""; public List<Field> F = new(); }

/// <summary>Čtení a zápis vlastností podle názvu v souboru (JsonPropertyName).</summary>
public static class Props
{
    static readonly Dictionary<(Type, string), PropertyInfo> Map = new();
    static PropertyInfo? Pi(object o, string k)
    {
        var t = o.GetType();
        lock (Map)
        {
            if (Map.TryGetValue((t, k), out var p)) return p;
            foreach (var pi in t.GetProperties()) { var n = pi.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? pi.Name; Map[(t, n)] = pi; }
            return Map.TryGetValue((t, k), out p) ? p : null;
        }
    }
    public static object? Get(object o, string k) => Pi(o, k)?.GetValue(o);
    public static string Str(object o, string k)
    {
        var v = Get(o, k);
        return v switch { null => "", double d => Inv(d), int i => i.ToString(), bool b => b ? "true" : "false", _ => v.ToString() ?? "" };
    }
    public static bool Set(object o, string k, object? v)
    {
        var p = Pi(o, k); if (p == null || !p.CanWrite) return false;
        try
        {
            if (p.PropertyType == typeof(double)) p.SetValue(o, Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture));
            else if (p.PropertyType == typeof(int)) p.SetValue(o, Convert.ToInt32(Math.Round(Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture))));
            else if (p.PropertyType == typeof(bool)) p.SetValue(o, v is bool b ? b : Convert.ToString(v) == "true");
            else p.SetValue(o, Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "");
            return true;
        }
        catch { return false; }
    }
}

/// <summary>Formuláře dialogu vlastností (kategorie a vlastnosti) – stejné jako ve verzi 1.x.</summary>
public sealed class Forms
{
    readonly Func<Session> S;
    public Forms(Func<Session> s) { S = s; }
    Project PRJ => S().PRJ;
    Db DB => S().DB;

    static List<(string, string)> L(params (string, string)[] x) => x.ToList();
    static Item I(object o) => (Item)o;
    List<(string, string)> PhOpts() => L(("auto", "Automaticky (vyvážení fází)"), ("L1", "L1"), ("L2", "L2"), ("L3", "L3"));
    List<(string, string)> NetsAllowed() => (SUPPLY_ALLOWED.GetValueOrDefault(PRJ.Supply) ?? new[] { "1f230" }).Select(k => (k, NET[k].Label)).ToList();
    static List<(string, string)> Meth() => Engine.METHODS.Select(kv => (kv.Key, kv.Value)).ToList();
    static List<(string, string)> Grp() => Enumerable.Range(1, 9).Select(n => (n.ToString(), n.ToString())).ToList();

    /// <summary>Zápis hodnoty vlastnosti do konceptu (spotřebič, projekt, zakázka) včetně navazujících úprav –
    /// stejné chování jako dialog vlastností (změna druhu spotřebiče nastaví charakteristiku, úbytek, cos φ …).</summary>
    public bool Apply(string kind, object draft, string k, object v)
    {
        if (draft is Item d)
        {
            var prev = Props.Str(d, k);
            if (!Props.Set(d, k, v)) return false;
            var c = new Calc(DB, PRJ);
            if (kind == "ac")
            {
                if (k == "loadType" && LOAD.TryGetValue(d.LoadType, out var L))
                {
                    d.TripChar = L.Def; d.MaxDrop = L.Drop;
                    if (L.Motor && d.Cosphi > .9) d.Cosphi = .85; if (!L.Motor && d.Cosphi < .9) d.Cosphi = .95;
                    if (LOAD.TryGetValue(prev, out var pl) && d.Name == pl.Label) d.Name = L.Label;
                }
                if (k is "network" or "prot" or "loadType" or "tripChar") { d.SelBr = ""; d.SelRcd = ""; }
                if (k is "network" or "cableFamily") d.SelCab = "";
                c.NormItem(d);
            }
            if (kind == "dc")
            {
                if (k is "U" or "dcProt") d.SelBr = "";
                if (k is "mat" or "ins") d.SelCab = "";
                if (k == "dcType" && DCT.TryGetValue(d.DcType, out var t))
                {
                    if (DCT.TryGetValue(prev, out var pt) && d.Name == pt.Label) d.Name = t.Label;
                    d.U = t.U; d.Power = t.Power; d.MaxDrop = t.MaxDrop; d.SelBr = ""; d.SelCab = "";
                }
            }
            if (kind == "pv" && k == "acNet") d.Phase = "auto";
            return true;
        }
        return Props.Set(draft, k, v);
    }

    public List<Section> For(string kind) => kind switch { "ac" => Ac(), "dc" => Dc(), "pv" => Pv(), "prj" => Prj(), _ => Ws() };

    List<Section> Ac() => new()
    {
        new() { T = "Spotřebič", F = {
            new() { K = "name", L = "Popis spotřebiče", T = "txt" },
            new() { K = "loadType", L = "Druh spotřebiče", T = "sel", O = s => LOAD.Where(kv => kv.Value.Cats.Contains(PRJ.Category) || kv.Key == I(s).LoadType).Select(kv => (kv.Key, kv.Value.Label)).ToList() },
            new() { K = "network", L = "Připojení", T = "sel", O = _ => NetsAllowed() },
            new() { K = "phase", L = "Fáze", T = "sel", O = _ => PhOpts(), Show = s => NetOf(I(s).Network).Ph == 1 && NET[PRJ.Supply].Ph == 3, H = "automaticky = na nejméně zatíženou fázi" },
            new() { K = "currentMode", L = "Určení proudu", T = "rad", O = _ => L(("calc", "Z příkonu"), ("manual", "Ručně Ib")) },
            new() { K = "power", L = "Příkon P [kW]", T = "num", Step = .1, Min = 0, Show = s => I(s).CurrentMode == "calc" },
            new() { K = "ibManual", L = "Proud Ib [A]", T = "num", Step = .1, Min = 0, Show = s => I(s).CurrentMode == "manual" },
            new() { K = "cosphi", L = "Účiník cos φ", T = "num", Step = .01, Min = .1, Max = 1 },
            new() { K = "eta", L = "Účinnost η", T = "num", Step = .01, Min = .5, Max = 1, Show = s => LOAD[I(s).LoadType].Motor && I(s).CurrentMode == "calc", H = "P = výkon na hřídeli" },
            new() { K = "dcKind", L = "DC složka reziduálního proudu", T = "sel", O = _ => new List<(string, string)> { ("auto", "Automaticky podle druhu") }.Concat(Engine.DC_KIND.Select(kv => (kv.Key, kv.Value.Label))).ToList() },
        } },
        new() { T = "Vedení a prostředí", F = {
            new() { K = "length", L = "Délka vedení L [m]", T = "num", Step = 1, Min = 0 },
            new() { K = "installMethod", L = "Způsob uložení", T = "sel", O = _ => Meth(), Hf = s => $"{NetOf(I(s).Network).Ld} zatížené vodiče" },
            new() { K = "temp", L = "Teplota okolí [°C]", T = "num", Step = 1, Hf = s => $"kθ = {F(Engine.KT(FAM[I(s).CableFamily].Ins, I(s).InstallMethod, I(s).Temp))} ({(I(s).InstallMethod == "D1" ? "zemina, ref. 20 °C" : "vzduch, ref. 30 °C")})" },
            new() { K = "grouping", L = "Obvodů vedle sebe", T = "sel", O = _ => Grp(), Hf = s => $"kS = {F(Engine.KS(I(s).InstallMethod, I(s).Grouping))}" },
            new() { K = "humidity", L = "Vlhkost prostředí", T = "sel", O = _ => HUM.Select(kv => (kv.Key, kv.Value.Label)).ToList(), Hf = s => HUM.GetValueOrDefault(I(s).Humidity)?.Ip ?? "" },
            new() { K = "cableFamily", L = "Kabel", T = "sel", O = _ => FAM.Select(kv => (kv.Key, kv.Value.Label)).ToList() },
            new() { K = "maxDrop", L = "Max. úbytek ΔU [%]", T = "num", Step = .1, Min = .5 },
            new() { K = "upCable", L = "Kabel o jeden stupeň výš", T = "chk", H = "nižší úbytek a oteplení, rezerva pro budoucí zatížení" },
        } },
        new() { T = "Jištění a ochrana", F = {
            new() { K = "prot", L = "Jištění vedení", T = "rad", Col = true, O = _ => PROT.Select(kv => (kv.Key, kv.Value)).ToList() },
            new() { K = "tripChar", L = "Charakteristika", T = "sel", O = s => LOAD[I(s).LoadType].Chars.Select(c => (c, c)).ToList(), Show = s => I(s).Prot == "mcb" },
            new() { K = "ik", L = "Zkratový proud Ik [kA]", T = "num", Step = .1, Min = 0 },
            new() { K = "zs0", L = "Impedance Zs₀ [Ω]", T = "num", Step = .01, Min = 0, Show = s => NetOf(I(s).Network).Pe && PRJ.Earth != "TT", H = "naměřená na začátku vedení (v rozvaděči)" },
            new() { K = "rcdDemand", L = "Proudový chránič", T = "sel",
                O = s => PRJ.Earth == "TN-C" ? L(("no", "Dle norem (v TN-C nelze RCD)")) : new List<(string, string)> { ("no", "Dle norem"), ("30mA", "RCD 30 mA") }.Concat(I(s).Prot == "mcb" && NetOf(I(s).Network).Ph == 1 ? new[] { ("rcbo", "RCBO") } : Array.Empty<(string, string)>()).ToList(),
                Hf = s => { var c = new Calc(DB, PRJ); var r = c.RcdReqOf(c.AcS(I(s))); return r.Must ? $"Vynuceno: {string.Join(", ", r.Why)} → typ {r.T}" : $"Typ při použití: {r.T}"; } },
            new() { K = "upBreaker", L = "Jištění o jeden stupeň výš", T = "chk", H = "jen pokud stále platí In ≤ Iz,kor (kabel se případně zvětší)" },
        } },
    };

    List<Section> Dc() => new()
    {
        new() { T = "Spotřebič", F = {
            new() { K = "name", L = "Popis spotřebiče", T = "txt" },
            new() { K = "dcType", L = "Druh spotřebiče", T = "sel", O = _ => DCT.Select(kv => (kv.Key, kv.Value.Label)).ToList() },
            new() { K = "U", L = "Napětí U [V DC]", T = "num", Step = 1, Min = 1, H = "spotřebiče se stejným napětím sdílí DC přípojnici" },
            new() { K = "currentMode", L = "Určení proudu", T = "rad", O = _ => L(("calc", "Z výkonu"), ("manual", "Ručně I")) },
            new() { K = "power", L = "Výkon P [W]", T = "num", Step = 10, Min = 0, Show = s => I(s).CurrentMode == "calc" },
            new() { K = "ibManual", L = "Proud I [A]", T = "num", Step = .1, Min = 0, Show = s => I(s).CurrentMode == "manual" },
        } },
        new() { T = "Vedení", F = {
            new() { K = "length", L = "Délka L [m]", T = "num", Step = 1, Min = 0, H = "jedna cesta (úbytek se počítá pro 2·L)" },
            new() { K = "installMethod", L = "Způsob uložení", T = "sel", O = _ => Meth() },
            new() { K = "temp", L = "Teplota okolí [°C]", T = "num", Step = 1 },
            new() { K = "grouping", L = "Obvodů vedle sebe", T = "sel", O = _ => Grp() },
            new() { K = "ins", L = "Izolace", T = "rad", O = _ => L(("PVC", "PVC 70 °C"), ("XLPE", "XLPE 90 °C")) },
            new() { K = "mat", L = "Materiál", T = "rad", O = _ => L(("Cu", "Cu"), ("Al", "Al")) },
            new() { K = "maxDrop", L = "Max. úbytek ΔU [%]", T = "num", Step = .1, Min = .5 },
            new() { K = "upCable", L = "Vodič o jeden stupeň výš", T = "chk" },
        } },
        new() { T = "Jištění", F = {
            new() { K = "dcProt", L = "Jištění vedení", T = "rad", Col = true, O = _ => L(("mcb", "DC jistič"), ("elm", "Elektronický jistič Weidmüller maxGUARD (24 V DC)")), H = "elektronický jistič jen pro 24 V DC (napájení 18…30 V), max. 18 A" },
            new() { K = "ik", L = "Zkratový proud [kA]", T = "num", Step = .1, Min = 0, H = "u baterií i několik kA – viz datasheet zdroje / baterie", Show = s => I(s).DcProt != "elm" },
            new() { K = "tripChar", L = "Charakteristika", T = "rad", O = _ => L(("C", "C"), ("B", "B")), Show = s => I(s).DcProt != "elm" },
            new() { K = "upBreaker", L = "Jistič o jeden stupeň výš", T = "chk", H = "jen pokud stále platí In ≤ Iz,kor" },
        } },
    };

    List<Section> Pv() => new()
    {
        new() { T = "FV panel", F = {
            new() { K = "name", L = "Popis", T = "txt" },
            new() { K = "pmax", L = "Pmax [Wp]", T = "num", Step = 5, Min = 1 },
            new() { K = "voc", L = "Voc [V]", T = "num", Step = .01, Min = 1 },
            new() { K = "isc", L = "Isc [A]", T = "num", Step = .01, Min = .1 },
            new() { K = "vmp", L = "Vmp [V]", T = "num", Step = .01, Min = 1 },
            new() { K = "imp", L = "Imp [A]", T = "num", Step = .01, Min = .1 },
            new() { K = "betaVoc", L = "Teplotní koef. Voc [%/K]", T = "num", Step = .01, Max = 0 },
            new() { K = "irm", L = "Max. jištění IRM [A]", T = "num", Step = 1, Min = 1, H = "Maximum series fuse rating z datasheetu" },
            new() { K = "umod", L = "Max. systémové napětí [V]", T = "num", Step = 50, Min = 100 },
        } },
        new() { T = "Pole a kabely", F = {
            new() { K = "ns", L = "Panelů ve stringu", T = "num", Step = 1, Min = 1 },
            new() { K = "np", L = "Stringů na MPPT", T = "num", Step = 1, Min = 1 },
            new() { K = "tmin", L = "Min. teplota [°C]", T = "num", Step = 1, H = "ČR obvykle −20 °C" },
            new() { K = "tcell", L = "Max. teplota článku [°C]", T = "num", Step = 1 },
            new() { K = "tamb", L = "Okolí kabelu [°C]", T = "num", Step = 1, H = "pod panely až 60–70 °C" },
            new() { K = "L", L = "Stringový kabel [m]", T = "num", Step = 1, Min = 0, H = "jedna cesta" },
            new() { K = "Lmain", L = "Hlavní DC kabel [m]", T = "num", Step = 1, Min = 0, Show = s => I(s).Np > 1 },
            new() { K = "grouping", L = "Souběžných kabelů", T = "sel", O = _ => Grp() },
            new() { K = "maxDrop", L = "Max. úbytek DC [%]", T = "num", Step = .1, Min = .2 },
            new() { K = "minS", L = "Min. průřez [mm²]", T = "rad", O = _ => L(("2.5", "2,5"), ("4", "4"), ("6", "6")) },
            new() { K = "upCable", L = "Kabely o jeden stupeň výš", T = "chk" },
        } },
        new() { T = "Střídač a AC vývod", F = {
            new() { K = "udcMax", L = "Max. napětí DC [V]", T = "num", Step = 10 },
            new() { K = "mpptMin", L = "MPPT min [V]", T = "num", Step = 10 },
            new() { K = "mpptMax", L = "MPPT max [V]", T = "num", Step = 10 },
            new() { K = "idcMax", L = "Max. proud vstupu [A]", T = "num", Step = .5 },
            new() { K = "pac", L = "AC výkon [kW]", T = "num", Step = .1 },
            new() { K = "acNet", L = "AC připojení", T = "sel", O = _ => NetsAllowed() },
            new() { K = "phase", L = "Fáze", T = "sel", O = _ => PhOpts(), Show = s => NetOf(I(s).AcNet).Ph == 1 && NET[PRJ.Supply].Ph == 3 },
            new() { K = "acLen", L = "Délka AC kabelu [m]", T = "num", Step = 1 },
            new() { K = "ik", L = "Ik v místě připojení [kA]", T = "num", Step = .1, Min = 0 },
            new() { K = "invIso", L = "DC svod střídače", T = "rad", Col = true, O = _ => L(("iso", "Nedodává hladký DC → RCD typ A"), ("noiso", "Může dodávat hladký DC → RCD typ B"), ("none", "RCD nevyžadován (dle výrobce)")) },
        } },
    };

    List<Section> Prj() => new()
    {
        new() { T = "Projekt", F = {
            new() { K = "name", L = "Název projektu", T = "txt" },
            new() { K = "code", L = "Označení umístění", T = "txt", H = "např. +RH, +RG – v souhrnném kusovníku zakázky se předřadí BMK (+RH-F1)" },
            new() { K = "note", L = "Popis", T = "txt" },
            new() { K = "category", L = "Kategorie instalace", T = "rad", O = _ => L(("domestic", "Domovní"), ("industrial", "Průmyslová")), Hf = s => ((Project)s).Category == "domestic" ? "RCD 30 mA pro zásuvky a svítidla (411.3.3, 411.3.4), jističe min. 6 kA." : "Motory, charakteristika D, vypínací schopnost min. 10 kA." },
            new() { K = "supply", L = "Napájecí soustava", T = "sel", O = _ => NET.Select(kv => (kv.Key, kv.Value.Label)).ToList() },
            new() { K = "earth", L = "Soustava uzemnění", T = "sel", O = _ => EARTH.Select(kv => (kv.Key, kv.Value.Label)).ToList(), Hf = s => EARTH_HELP.GetValueOrDefault(((Project)s).Earth) ?? "" },
            new() { K = "ra", L = "Odpor zemniče RA [Ω]", T = "num", Step = 1, Min = 0, Show = s => ((Project)s).Earth == "TT", H = "součet odporu zemniče a ochranného vodiče k neživým částem" },
            new() { K = "ik", L = "Ik v rozvaděči [kA]", T = "num", Step = .1, Min = 0, H = "výchozí hodnota pro nově vložené spotřebiče" },
            new() { K = "zs0", L = "Zs₀ v rozvaděči [Ω]", T = "num", Step = .01, Min = 0, Show = s => ((Project)s).Earth != "TT", H = "výchozí hodnota pro nově vložené spotřebiče" },
            new() { K = "beta", L = "Soudobost β [–]", T = "num", Step = .05, Min = .1, Max = 1, H = "orientační; pro bytové domy viz ČSN 33 2130 ed. 3" },
        } },
        new() { T = "Výrobci a jištění", F = {
            new() { K = "prot", L = "Výchozí jištění", T = "rad", Col = true, O = _ => PROT.Select(kv => (kv.Key, kv.Value)).ToList() },
            new() { K = "mfrMode", L = "Volba výrobce", T = "rad", O = _ => L(("auto", "Automaticky (nejlevnější vyhovující)"), ("fixed", "Jen zvolený")) },
            new() { K = "manufacturer", L = "Výrobce", T = "sel", O = _ => DB.Mfrs.Concat(DB.MfrsFor("fuseD")).Concat(DB.MfrsFor("fuseC")).Distinct().Select(m => (m, m)).ToList(), Dis = s => ((Project)s).MfrMode != "fixed" },
        } },
        new() { T = "Příslušenství rozvaděče", F = {
            new() { K = "terminals", L = "Řadové svorky v kusovníku", T = "rad", Col = true, O = _ => L(("weidmuller", "Weidmüller A2C (PUSH IN) podle průřezu"), ("none", "Nezahrnovat")), H = "svorkovnice -X1 (AC) a -X2 (DC): svorky podle vodičů a průřezu kabelu, koncové desky a držáky" },
            new() { K = "psu", L = "Napájecí zdroj DC přípojnice", T = "rad", Col = true, O = _ => L(("weidmuller", "Weidmüller PRO ECO II (24 V DC)"), ("generic", "Obecná položka")), H = "zdroj ≥ ΣI + 25 %; pro jiné napětí než 24 V zůstává obecná položka" },
            new() { K = "spd", L = "Přepěťová ochrana DC (FV)", T = "rad", Col = true, O = _ => L(("weidmuller", "Weidmüller VPU PV II (T2)"), ("generic", "Obecná položka")), H = "Ucpv podle Voc,max stringu" },
        } },
    };

    List<Section> Ws() => new()
    {
        new() { T = "Zakázka", F = {
            new() { K = "name", L = "Název zakázky", T = "txt" },
            new() { K = "customer", L = "Zákazník / investor", T = "txt" },
            new() { K = "site", L = "Místo instalace", T = "txt" },
            new() { K = "note", L = "Poznámka", T = "txt" },
        } },
    };
}
