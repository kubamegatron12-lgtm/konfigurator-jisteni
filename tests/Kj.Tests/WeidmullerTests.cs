using System.Text.Json.Nodes;
using Kj.Core;
using Xunit;

namespace Kj.Tests;

/// <summary>Sortiment Weidmüller: řadové svorky A2C, zdroje PRO ECO II, přepěťové ochrany VPU PV II, elektronické jističe maxGUARD.</summary>
public class WeidmullerTests
{
    static (Session s, Project p, Calc c) New(string supply = "3f400NPE", string earth = "TN-C-S", string category = "domestic", JsonObject? extra = null)
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid() + ".json")); s.BuildDb();
        var o = new JsonObject { ["name"] = "W", ["supply"] = supply, ["earth"] = earth, ["category"] = category, ["items"] = new JsonArray() };
        if (extra != null) foreach (var (k, v) in extra) o[k] = v?.DeepClone();
        var p = s.LoadPrj(o); s.WS = new Workspace { Projects = { p } };
        return (s, p, new Calc(s.DB, p));
    }
    static Item Add(Session s, Calc c, string kind, string type, Action<Item>? f = null) { var it = c.MakeItem(kind, type); f?.Invoke(it); s.PRJ.Items.Add(it); Layout.AutoPlace(c, it); return it; }

    [Fact(DisplayName = "Databáze obsahuje ověřená objednací čísla Weidmüller")]
    public void Database()
    {
        var (s, _, _) = New();
        Assert.Equal("1521850000", s.DB.Terminal.Single(x => x.Code == "A2C 2.5").Ord);
        Assert.Equal("1521680000", s.DB.Terminal.Single(x => x.Code == "A2C 2.5 PE").Ord);
        Assert.Equal("3025580000", s.DB.Psu.Single(x => x.Code == "PRO ECO 240W 24V 10A II").Ord);
        Assert.Equal("2530550000", s.DB.Spd.Single(x => x.Code == "VPU PV II 3 1000").Ord);
        Assert.Equal("2080490000", s.DB.Elm.Single(x => x.Code == "AMG ELM-4F").Ord);
        Assert.All(s.DB.Terminal.Concat(s.DB.Psu).Concat(s.DB.Spd).Concat(s.DB.Elm), x => { Assert.Equal("Weidmüller", x.M); Assert.Matches("^\\d{10}$", x.Ord); });
        Assert.Contains(Db.DsLinks(s.DB.Psu[0]), l => l.Url.StartsWith("https://datasheet.weidmueller.com/pdf/en/3025560000"));
    }

    [Fact(DisplayName = "Svorky: zásuvkový okruh 1f 2,5 mm² → A2C 2.5, A2C 2.5 BL, A2C 2.5 PE, koncová deska a držáky")]
    public void TerminalsSocket()
    {
        var (s, _, c) = New();
        var it = Add(s, c, "ac", "socket"); s.Recalc();
        var ev = s.EV[it.Id]; Assert.Equal(2.5, ev.R!.Cab.S);
        var x1 = ev.Bom.Where(l => l.Bmk == "-X1").ToList();
        Assert.Equal(new[] { "A2C 2.5", "A2C 2.5 BL", "A2C 2.5 PE" }, x1.Select(l => l.Code).OrderBy(x => x).ToArray());
        Assert.All(x1, l => Assert.Equal(1, l.Q));
        var A = s.BomPrj();
        Assert.Contains(A.Rows, r => r.Code == "AEP 2C 2.5" && r.Q == 1);
        Assert.Contains(A.Rows, r => r.Code == "WEW 35/2" && r.Q == 2);
    }

    [Fact(DisplayName = "Svorky: TN-C (PEN na svorce PE), motor 3f bez N, velký průřez a DC obvod")]
    public void TerminalsVarious()
    {
        var (s, _, c) = New(earth: "TN-C");
        var a = Add(s, c, "ac", "heating", i => i.Power = 7); var m = Add(s, c, "ac", "motorDol"); var big = Add(s, c, "ac", "subdist", i => { i.Power = 100; i.Length = 10; });
        var d = Add(s, c, "dc", "dcCtrl"); s.Recalc();
        var la = s.EV[a.Id].Bom.Where(l => l.Bmk == "-X1").ToList();
        Assert.Contains(la, l => l.Code.EndsWith(" PE") && l.Desc.Contains("PEN"));
        Assert.Equal(3, la.Where(l => !l.Code.EndsWith(" PE")).Sum(l => l.Q));
        var lm = s.EV[m.Id].Bom.Where(l => l.Bmk == "-X1").ToList();
        Assert.Equal(4, lm.Sum(l => l.Q)); // L1–L3 + PEN
        var lb = s.EV[big.Id].Bom.Where(l => l.Bmk == "-X1").ToList(); var S = s.EV[big.Id].R!.Cab.S;
        Assert.True(S >= 16, $"průřez {S}");
        if (S == 25) Assert.Contains(lb, l => l.Code == "A2C 35");
        Assert.All(lb, l => Assert.True(s.DB.Terminal.First(t => t.Code == l.Code).S >= S));
        var ld = s.EV[d.Id].Bom.Where(l => l.Bmk == "-X2").ToList();
        Assert.Equal(2, ld.Sum(l => l.Q)); Assert.All(ld, l => Assert.StartsWith("A2C ", l.Code));
    }

    [Fact(DisplayName = "Napájecí zdroj 24 V: PRO ECO II ≥ ΣI + 25 %, jiné napětí zůstává obecné")]
    public void PowerSupply()
    {
        var (s, _, c) = New();
        Add(s, c, "dc", "dcLed", i => i.Power = 100); // 4,17 A → 5,2 A
        Add(s, c, "dc", "dcMotor"); s.Recalc();          // 48 V
        var A = s.BomPrj();
        Assert.Contains(A.Rows, r => r.Code == "PRO ECO 240W 24V 10A II" && r.M == "Weidmüller");
        Assert.Contains(A.Rows, r => r.Code.StartsWith("zdroj 48 V DC") && r.Ver == "obecné");
    }

    [Fact(DisplayName = "Přepěťová ochrana FV: VPU PV II 3 podle Voc,max")]
    public void Spd()
    {
        var (s, _, c) = New();
        var pv = Add(s, c, "pv", "pv"); s.Recalc();
        var ev = s.EV[pv.Id]; double need = Math.Ceiling(ev.Pv!.VocMax / 50) * 50;
        var l = ev.Bom.Single(x => x.Bmk == $"-F{pv.Num}.2");
        Assert.Equal("Weidmüller", l.M); Assert.True(s.DB.Spd.Single(x => x.Code == l.Code).Dc >= need);
        Assert.Contains(ev.Reco, b => b.Fn.Contains("Weidmüller") && b.Rows.Any(r => r.V == l.Code));
        pv.Ns = 30; s.Recalc(); // Voc,max > 1000 V
        Assert.Equal("VPU PV II 3 1500", s.EV[pv.Id].Bom.Single(x => x.Bmk == $"-F{pv.Num}.2").Code);
    }

    [Fact(DisplayName = "Elektronický jistič maxGUARD: výběr podle Ib, napájecí modul, omezení na 24 V a 18 A")]
    public void ElectronicBreaker()
    {
        var (s, _, c) = New();
        var a = Add(s, c, "dc", "dcCtrl", i => i.DcProt = "elm");                      // 2,5 A → ELM-4F
        var b = Add(s, c, "dc", "dcMotor", i => i.DcProt = "elm");                     // 48 V → nelze
        var d = Add(s, c, "dc", "dcGeneric", i => { i.DcProt = "elm"; i.Power = 500; }); // 20,8 A → nelze
        s.Recalc();
        var ea = s.EV[a.Id]; Assert.True(ea.Dc!.Elm); Assert.Equal("AMG ELM-4F", ea.Dc.Br!.Code); Assert.True(ea.Pass);
        Assert.Contains(ea.Bom, l => l.Code == "AMG ELM-4F" && l.Ord == "2080490000");
        Assert.False(s.EV[b.Id].Pass); Assert.Null(s.EV[b.Id].Dc!.Br);
        Assert.False(s.EV[d.Id].Pass); Assert.Null(s.EV[d.Id].Dc!.Br);
        Assert.Contains(s.BomPrj().Rows, r => r.Code == "AMG FIM-0");
        var sc = Schematic.Page(s.C, "DC", s.EV, s.SUM, "W", 1, "+P1", true, true);
        Assert.Contains(sc.P, p => p.Text == "I>");
    }

    [Fact(DisplayName = "Volby projektu vypnou položky Weidmüller a uloží se do souboru")]
    public void OptionsOff()
    {
        var (s, p, c) = New(extra: new JsonObject { ["terminals"] = "none", ["psu"] = "generic", ["spd"] = "generic" });
        Add(s, c, "ac", "socket"); Add(s, c, "dc", "dcLed"); Add(s, c, "pv", "pv"); s.Recalc();
        Assert.DoesNotContain(s.BomPrj().Rows, r => r.M == "Weidmüller");
        var p2 = s.LoadPrj(Json.Node(p)!); Assert.Equal("none", p2.Terminals); Assert.Equal("generic", p2.Psu); Assert.Equal("generic", p2.Spd);
    }
}
