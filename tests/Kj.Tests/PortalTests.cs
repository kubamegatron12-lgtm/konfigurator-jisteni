using System.Text.Json.Nodes;
using Kj.Core;
using Xunit;

namespace Kj.Tests;

/// <summary>Datový portál a správa artiklů.</summary>
public class PortalTests
{
    static Session New()
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid() + ".json")); s.LoadStore();
        return s;
    }

    [Fact(DisplayName = "Portál: všechny artikly, výrobci, skupiny, vyhledávání a číslo artiklu")]
    public void Browse()
    {
        var s = New(); var all = Portal.All(s.DB).ToList();
        Assert.Equal(s.DB.DeviceCount + s.DB.Cables.Count - 1, all.Count); // AEP 2C 10/16 je v datech pro velikost 10 i 16
        Assert.Equal(all.Count, all.Select(e => e.Key).Distinct().Count());
        Assert.Contains("Weidmüller", all.Select(e => e.Mfr)); Assert.Contains("OEZ", all.Select(e => e.Mfr));
        var hit = all.Where(e => Portal.Match(e, "A2C 2.5 PE")).ToList();
        Assert.Contains(hit, e => e.Code == "A2C 2.5 PE");
        var e1 = all.First(e => e.Code == "A2C 2.5");
        Assert.Equal("WM.A2C 2.5", Portal.ArticleNo(e1));
        Assert.Equal(e1, Portal.Find(s.DB, e1.Key));
        Assert.All(all, e => Assert.False(string.IsNullOrWhiteSpace(Portal.Describe(e))));
        Assert.Contains(Portal.Accessories(s.DB, e1), a => a.Code == "AEP 2C 2.5");
        Assert.Contains(Portal.Accessories(s.DB, e1), a => a.Code == "WEW 35/2");
        Assert.All(all, e => { var c = Portal.Symbol(e); if (c != null) Assert.True(Symbols.All.ContainsKey(c), c); });
    }

    [Fact(DisplayName = "Import do správy artiklů: jen nové / jen aktualizovat / obojí, s příslušenstvím")]
    public void ImportModes()
    {
        var s = New(); var e = Portal.All(s.DB).First(x => x.Code == "A2C 4");
        var r = s.ImportParts(new[] { e }, ImportMode.UpdateExisting, false); Assert.Equal((0, 0, 1), r);
        r = s.ImportParts(new[] { e }, ImportMode.AddNew, true); Assert.Equal(3, r.added); // svorka + koncová deska + držák
        Assert.Contains(e.Key, s.DB.LocalKeys);
        r = s.ImportParts(new[] { e }, ImportMode.AddNew, false); Assert.Equal((0, 0, 1), r);
        r = s.ImportParts(new[] { e }, ImportMode.Both, false); Assert.Equal((0, 1, 0), r);
        Assert.Empty(s.SyncDiffs());
    }

    [Fact(DisplayName = "Synchronizace: změna dat portálu se projeví a lze ji převzít")]
    public void Sync()
    {
        var s = New(); var e = Portal.All(s.DB).First(x => x.List == "mcb" && x.Mfr == "OEZ");
        s.ImportParts(new[] { e }, ImportMode.Both, false);
        var p = s.Store.Parts.Single(); p.Data.Ord = "OEZ:00000";
        var d = s.SyncDiffs(); Assert.Single(d); Assert.Contains(d[0].Diffs, x => x.Contains("objednací číslo"));
        Assert.Equal(1, s.SyncParts(new[] { p.Key })); Assert.Empty(s.SyncDiffs());
        // vlastní cena uživatele není změnou dat portálu
        s.SetUserPrice(e.Code, 123); Assert.Empty(s.SyncDiffs());
    }

    [Fact(DisplayName = "Návrh jen z artiklů správy artiklů")]
    public void LocalSource()
    {
        var s = New(); var p = s.PRJ; var it = p.Items.First(x => x.Kind == "ac" && x.LoadType == "socket");
        s.Recalc(); var auto = s.EV[it.Id].R!.Br.Code;
        p.PartSource = "local"; s.Recalc();
        Assert.Null(s.EV[it.Id].R); // prázdná správa artiklů – nelze navrhnout
        var mcb = Portal.All(s.DB).Where(e => e.List == "mcb" && e.D.Dc == null && e.D.P == "1" && e.D.Ch == "B" && e.D.In >= 16 && e.Mfr == "Eaton").OrderBy(e => e.D.In).First();
        var rcd = Portal.All(s.DB).Where(e => e.List == "rcd" && e.D.Kind == "RCCB" && e.D.P == "2" && e.D.T == "A" && e.D.In >= 25).OrderBy(e => e.D.In).First();
        var cab = Portal.All(s.DB).First(e => e.List == "cab" && e.D.Fam == "CYKY" && e.D.Fmt == "3G" && e.D.S == 2.5);
        s.ImportParts(new[] { mcb, rcd, cab }, ImportMode.Both, false); s.Recalc();
        var r = s.EV[it.Id].R!; Assert.Equal(mcb.Code, r.Br.Code); Assert.Equal(rcd.Code, r.Rc.Code);
        p.PartSource = "portal"; s.Recalc(); Assert.Equal(auto, s.EV[it.Id].R!.Br.Code);
        var p2 = s.LoadPrj(Json.Node(new Project { PartSource = "local" })!); Assert.Equal("local", p2.PartSource);
    }

    [Fact(DisplayName = "Vložení artiklu: doplňková položka kusovníku a přiřazení spotřebiči")]
    public void InsertAndAssign()
    {
        var s = New(); var c = s.C; s.Recalc();
        var psu = Portal.All(s.DB).First(e => e.Code == "PRO ECO 120W 24V 5A II");
        var x = s.AddExtra(psu, 2); s.Recalc();
        Assert.Equal("-G0.1", x.Bmk);
        var row = s.BomPrj().Rows.Single(r => r.Code == psu.Code && r.Bmks.Contains("-G0.1")); Assert.Equal(2, row.Q); Assert.Equal("Weidmüller", row.M);
        var json = Json.Write(s.PRJ); var back = s.LoadPrj(JsonNode.Parse(json)!); Assert.Single(back.Extra);
        // přiřazení jističe a kabelu zásuvkovému okruhu
        var it = s.PRJ.Items.First(i => i.LoadType == "socket");
        var mcb = Portal.All(s.DB).First(e => e.List == "mcb" && e.D.Dc == null && e.D.P == "1" && e.D.Ch == "B" && e.D.In == 16);
        Assert.Null(c.AssignPart(it, mcb)); Assert.Equal(mcb.Code, it.SelBr);
        var bad = Portal.All(s.DB).First(e => e.List == "mcb" && e.D.P == "3");
        Assert.NotNull(c.AssignPart(it, bad));
        var cab = Portal.All(s.DB).First(e => e.List == "cab" && e.D.Fam == "CYKY" && e.D.Fmt == "3G" && e.D.S == 4);
        Assert.Null(c.AssignPart(it, cab)); s.Recalc(); Assert.Equal(4, s.EV[it.Id].R!.Cab.S); Assert.Equal(mcb.Code, s.EV[it.Id].R!.Br.Code);
        var term = Portal.All(s.DB).First(e => e.Code == "A2C 4");
        Assert.NotNull(c.AssignPart(it, term));
    }

    [Fact(DisplayName = "Obchodní data CSV, výměnný soubor artiklů a seznam z CSV")]
    public void Files()
    {
        var s = New(); var es = Portal.All(s.DB).Where(e => e.Mfr == "Weidmüller").Take(3).ToList();
        var csv = Portal.CommercialCsv(s.DB, es);
        Assert.StartsWith("\uFEFF\"Výrobce\";\"Číslo artiklu\";\"Typové číslo\";\"Objednací číslo\"", csv);
        Assert.Equal(4, csv.Trim().Split("\r\n").Length);
        var rows = Session.ParseCsv(csv.TrimStart('\uFEFF'));
        Assert.Equal(es.Select(e => e.Key), Portal.FromCsv(s.DB, rows.Skip(1).ToList()).Select(e => e.Key));
        s.ImportParts(es, ImportMode.Both, false);
        var back = Portal.ReadParts(Portal.ExportParts(s.Store.Parts));
        Assert.Equal(s.Store.Parts.Select(p => p.Key), back.Select(p => p.Key));
        s.SaveStore(); var s2 = new Session(s.StorePath); s2.LoadStore(); Assert.Equal(3, s2.Store.Parts.Count); Assert.Equal(3, s2.DB.LocalKeys.Count);
    }
}
