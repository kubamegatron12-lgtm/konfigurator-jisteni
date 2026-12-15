using System.IO.Compression;
using System.Text.Json.Nodes;
using Kj.Core;
using Xunit;
using Xunit.Abstractions;

namespace Kj.Tests;

/// <summary>Výkres: porovnání textů (obsah a poloha) a rozměrů listu s verzí 1.6.0 a kontrola pravidel soustav ve výkresu.</summary>
public class DrawingTests
{
    readonly ITestOutputHelper Out;
    public DrawingTests(ITestOutputHelper o) { Out = o; }

    static Scene Page(Session s, string pg) => Schematic.Page(s.C, pg, s.EV, s.SUM, "Rodinný dům – ukázka", 2, s.Pcode(s.PRJ), true, true);
    static readonly System.Text.RegularExpressions.Regex DATE = new(@"^\d{1,2}\. \d{1,2}\. \d{4}$");

    [Fact(DisplayName = "Výkres AC a DC odpovídá verzi 1.6.0 (texty, jejich poloha a rozměr listu; 80 kombinací)")]
    public void SameAsV160()
    {
        JsonArray refs;
        using (var f = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "draw-1.6.0.json.gz")))
        using (var gz = new GZipStream(f, CompressionMode.Decompress)) refs = JsonNode.Parse(gz)!.AsArray();
        var diffs = new List<string>(); int n = 0;
        foreach (var cs in refs)
        {
            string earth = cs!["earth"]!.ToString(), supply = cs["supply"]!.ToString(), category = cs["category"]!.ToString(), prot = cs["prot"]!.ToString();
            var (s, _) = ParityTests.Build(earth, supply, category, prot); n++;
            foreach (var pg in new[] { "AC", "DC" })
            {
                var id = $"{earth}/{supply}/{category}/{prot}/{pg}";
                var r = cs[pg.ToLowerInvariant()]!; var sc = Page(s, pg);
                if (Math.Abs(sc.W - r["W"]!.GetValue<double>()) > .01 || Math.Abs(sc.H - r["H"]!.GetValue<double>()) > .01) diffs.Add($"{id}: list {sc.W}×{sc.H} ≠ {r["W"]}×{r["H"]}");
                static string Key(string t, double x, double y) => $"{t}@{Math.Round(x, 1):0.0},{Math.Round(y, 1):0.0}";
                var mine = sc.P.Where(p => p.K == PrimKind.Text && !DATE.IsMatch(p.Text!)).Select(p => Key(p.Text!, Math.Round(p.X1 * 10, MidpointRounding.AwayFromZero) / 10, Math.Round(p.Y1 * 10, MidpointRounding.AwayFromZero) / 10)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var theirs = r["texts"]!.AsArray().Select(t => t!.AsArray()).Where(t => !DATE.IsMatch(t[0]!.ToString()) && t[0]!.ToString() != "")
                    .Select(t => Key(t[0]!.ToString(), t[1]!.GetValue<double>(), t[2]!.GetValue<double>())).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var extra = mine.Except(theirs).ToList(); var missing = theirs.Except(mine).ToList();
                if (mine.Count != theirs.Count || extra.Count > 0 || missing.Count > 0)
                    diffs.Add($"{id}: texty {mine.Count} ≠ {theirs.Count}; navíc [{string.Join("; ", extra.Take(4))}] chybí [{string.Join("; ", missing.Take(4))}]");
            }
        }
        Out.WriteLine($"kombinací {n}, rozdílů {diffs.Count}"); foreach (var d in diffs.Take(30)) Out.WriteLine("  ✕ " + d);
        Assert.Equal(80, n);
        Assert.True(diffs.Count == 0, string.Join("\n", diffs.Take(10)));
    }

    [Fact(DisplayName = "Matice: soustavy × napájení × kategorie × jištění – pravidla soustav a platná čísla ve výkresu")]
    public void Matrix()
    {
        var fails = new List<string>(); int cases = 0;
        foreach (var earth in Defs.EARTH.Keys) foreach (var supply in Defs.NET.Keys) foreach (var category in new[] { "domestic", "industrial" }) foreach (var prot in Defs.PROT.Keys)
                    {
                        var c = $"{earth}/{supply}/{category}/{prot}";
                        var (s, _) = ParityTests.Build(earth, supply, category, prot); cases++;
                        var ac = Page(s, "AC"); var dc = Page(s, "DC");
                        foreach (var sc in new[] { ac, dc })
                            foreach (var p in sc.P)
                            {
                                var nums = new[] { p.X1, p.Y1, p.X2, p.Y2, p.R, p.W, p.H }.Concat(p.Pts ?? Array.Empty<double>());
                                if (nums.Any(v => !double.IsFinite(v))) { fails.Add($"{c}: neplatná souřadnice"); break; }
                                if (p.Text != null && (p.Text.Contains("NaN") || p.Text.Contains("undefined") || p.Text.Contains("Infinity"))) { fails.Add($"{c}: text {p.Text}"); break; }
                            }
                        var texts = ac.P.Where(p => p.K == PrimKind.Text).Select(p => p.Text!).ToList();
                        foreach (var it in s.PRJ.Items)
                        {
                            var ev = s.EV[it.Id]; var id = $"{c}/{it.Kind}:{it.Type}";
                            if (ev.Msgs.Any(m => m.T == "Chyba výpočtu")) fails.Add($"{id}: chyba výpočtu {ev.Error}");
                            if (!double.IsFinite(ev.Ib)) fails.Add($"{id}: Ib není číslo");
                            if (it.Kind != "ac" || ev.R == null) continue;
                            var n = Defs.NetFor(it.Network, earth); var r = ev.R;
                            if (earth == "TN-C" && r.HasR) fails.Add($"{id}: RCD v TN-C");
                            if (earth == "TN-C" && n.Pen && r.Cab.S < 10 && ev.Pass) fails.Add($"{id}: PEN < 10 mm² vyhovuje");
                            if (earth == "TN-C" && ev.Req.Must && ev.Pass) fails.Add($"{id}: povinný RCD v TN-C vyhovuje");
                            if (earth == "TT" && !r.HasR && ev.Pass) fails.Add($"{id}: TT bez RCD vyhovuje");
                            if (earth == "TT" && !ev.Msgs.Any(m => m.T == "Samočinné odpojení (TT)")) fails.Add($"{id}: chybí kontrola RA·IΔn");
                            if (earth == "IT" && !ev.Msgs.Any(m => m.T == "Hlídač izolace (IMD)")) fails.Add($"{id}: chybí IMD");
                            if (earth == "IT" && r.D == true && r.Cab.Zs * r.Ia.Ia > (n.N ? n.U0 : n.U) / 2 + 1e-9) fails.Add($"{id}: 2. porucha IT – špatná mez");
                            if (n.Earth.StartsWith("TN") && r.D == true && r.Cab.Zs * r.Ia.Ia > n.U0 + 1e-9) fails.Add($"{id}: TN – Zs·Ia > U0 a přesto vyhovuje");
                            if (r.Cab.Du > it.MaxDrop + 1e-9 && ev.Pass) fails.Add($"{id}: ΔU nad limit a vyhovuje");
                            if (r.In < ev.Ib - 1e-9 && ev.Pass) fails.Add($"{id}: Ib > In a vyhovuje");
                        }
                        if (earth == "TN-C-S" && Defs.NET[supply].N && !texts.Contains("PEN → PE + N")) fails.Add($"{c}: chybí rozdělení PEN ve výkresu");
                        if (earth == "IT" && !texts.Any(t => t.Contains("IMD"))) fails.Add($"{c}: chybí hlídač izolace ve výkresu");
                        if (earth == "TN-C" && Defs.NET[supply].N && !texts.Contains("PEN")) fails.Add($"{c}: chybí přípojnice PEN");
                        if (s.PRJ.Items.Any(it => !ac.Hits.Any(h => h.Id == it.Id) && !dc.Hits.Any(h => h.Id == it.Id))) fails.Add($"{c}: spotřebič bez oblasti výběru");
                    }
        Out.WriteLine($"případů {cases}, chyb {fails.Count}"); foreach (var f in fails.Take(30)) Out.WriteLine("  ✕ " + f);
        Assert.Equal(120, cases);
        Assert.Empty(fails);
    }

    [Fact(DisplayName = "TT: odpor zemniče 2000 Ω vede k nevyhovění (RA·IΔn = 60 V > 50 V)")]
    public void TtRa()
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid() + ".json")); s.BuildDb();
        var p = s.LoadPrj(new JsonObject { ["name"] = "TT", ["supply"] = "3f400NPE", ["earth"] = "TT", ["category"] = "domestic", ["prot"] = "mcb", ["ra"] = 2000, ["items"] = new JsonArray() });
        s.WS = new Workspace { Projects = { p } }; var c = new Calc(s.DB, p); var it = c.MakeItem("ac", "socket"); p.Items.Add(it); Layout.AutoPlace(c, it); s.Recalc();
        Assert.False(s.EV[it.Id].Pass);
    }

    [Fact(DisplayName = "Migrace projektu v1.5 („3f230“ → 3f230PE + IT)")]
    public void Migration()
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid() + ".json")); s.BuildDb();
        var p = s.LoadPrj(new JsonObject { ["name"] = "old", ["supply"] = "3f230", ["category"] = "industrial", ["items"] = new JsonArray() });
        Assert.Equal("IT", p.Earth); Assert.Equal("3f230PE", p.Supply);
    }

    [Fact(DisplayName = "Zakázka .kjz: uložení a opětovné otevření zachová projekty, spotřebiče i ruční volby")]
    public void RoundTrip()
    {
        var dir = Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid()); Directory.CreateDirectory(dir);
        var s = new Session(Path.Combine(dir, "store.json")); s.LoadStore();
        Assert.Equal(2, s.WS.Projects.Count); // ukázková zakázka
        var it = s.PRJ.Items[1]; it.SelCab = "6"; it.Power = 3.1; s.Recalc();
        var before = s.EV[it.Id].Short.Cab;
        var f = Path.Combine(dir, "z.kjz"); s.SaveWsTo(f);
        var s2 = new Session(Path.Combine(dir, "store2.json")); s2.LoadStore(); s2.OpenFile(f, false); s2.Recalc();
        Assert.Equal(2, s2.WS.Projects.Count);
        var it2 = s2.PRJ.Items[1]; Assert.Equal("6", it2.SelCab); Assert.Equal(3.1, it2.Power); Assert.Equal(before, s2.EV[it2.Id].Short.Cab);
        // úložiště nastavení
        s.SaveStore(); var s3 = new Session(Path.Combine(dir, "store.json")); s3.LoadStore(); Assert.Equal(s.WS.Projects.Sum(p => p.Items.Count), s3.WS.Projects.Sum(p => p.Items.Count));
        // import projektu přidá projekt
        File.WriteAllText(Path.Combine(dir, "p.kjp"), s.PrjJson()); s2.OpenFile(Path.Combine(dir, "p.kjp"), true); Assert.Equal(3, s2.WS.Projects.Count);
        // kusovník zakázky a CSV
        var A = s2.WsAgg(); Assert.Equal(3, A.Per.Count); Assert.NotEmpty(A.Rows);
        var csv = s2.BomCsv(A, true); Assert.StartsWith("﻿\"Zakázka:", csv);
    }

    [Fact(DisplayName = "Import ceníku CSV spáruje kódy a přepíše cenu")]
    public void CsvImport()
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-" + Guid.NewGuid() + ".json")); s.LoadStore();
        var dev = s.DB.Mcb.First(x => x.M == "OEZ");
        var rows = Session.ParseCsv($"Kód;Název;Cena\r\n\"{dev.Code}\";jistič;\"123,50\"\r\nXYZ;nic;5\r\n");
        var (cc, pc) = s.GuessCsvCols(rows); Assert.Equal(0, cc); Assert.Equal(2, pc);
        Assert.Equal(1, s.ImportPrices(rows, cc, pc, "CZK", true, "test.csv"));
        var p = s.DB.McbPrice(s.DB.Mcb.First(x => x.Code == dev.Code)); Assert.Equal("vaše", p.St); Assert.Equal(123.5, p.Vat!.Value, 6);
    }

    [Fact(DisplayName = "Katalog OEZ: rozpoznání typových a objednacích čísel z textu katalogového listu")]
    public void OezParse()
    {
        var (m, r) = Online.ParseOez("LTN", "Jistič LTN-16B-1 OEZ:41998 a LTN-UC-10C-2 OEZ: 12345 LTN-25C-3N OEZ:42000");
        Assert.Equal(3, m.Count); Assert.Equal(220 * 2, m.First(x => x.Ser == "LTN-UC").Dc); Assert.Equal("3N", m[2].P); Assert.Empty(r);
        var (m2, r2) = Online.ParseOez("OLE", "OLE-16B-1N-030A OEZ:41111");
        Assert.Empty(m2); Assert.Single(r2); Assert.Equal("RCBO", r2[0].Kind);
    }
}
