using System.IO.Compression;
using System.Text.Json.Nodes;
using Kj.Core;
using Xunit;
using Xunit.Abstractions;

namespace Kj.Tests;

/// <summary>Porovnání s verzí 1.6.0: referenční výsledky (ref-1.6.0.json.gz) vygenerovala původní aplikace pro celou matici
/// 5 soustav uzemnění × 4 napájení × 2 kategorie × 3 druhy jištění se všemi spotřebiči (120 kombinací).</summary>
public class ParityTests
{
    readonly ITestOutputHelper Out;
    public ParityTests(ITestOutputHelper o) { Out = o; }

    public static JsonArray Ref()
    {
        using var f = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "ref-1.6.0.json.gz"));
        using var gz = new GZipStream(f, CompressionMode.Decompress);
        return JsonNode.Parse(gz)!.AsArray();
    }

    public static (Session s, Calc c) Build(string earth, string supply, string category, string prot)
    {
        var s = new Session(Path.Combine(Path.GetTempPath(), "kj-test-" + Guid.NewGuid().ToString("N") + ".json"));
        s.BuildDb();
        var p = s.LoadPrj(new JsonObject { ["name"] = "T", ["supply"] = supply, ["earth"] = earth, ["category"] = category, ["prot"] = prot, ["ra"] = 30, ["items"] = new JsonArray(),
            // verze 1.6.0 neměla položky Weidmüller (svorky, zdroje, přepěťové ochrany) – pro porovnání vypnuto
            ["terminals"] = "none", ["psu"] = "generic", ["spd"] = "generic" });
        s.WS = new Workspace { Projects = { p } };
        var c = new Calc(s.DB, p);
        var types = Defs.LOAD.Where(kv => kv.Value.Cats.Contains(category)).Select(kv => ("ac", kv.Key)).ToList();
        types.AddRange(Defs.DCT.Keys.Select(k => ("dc", k))); types.Add(("pv", "pv"));
        foreach (var (k, t) in types) { var it = c.MakeItem(k, t); p.Items.Add(it); Layout.AutoPlace(c, it); }
        s.Recalc();
        return (s, c);
    }

    static double? R3(double? v) => v == null || !double.IsFinite(v.Value) ? null : Math.Round(v.Value * 1000, MidpointRounding.AwayFromZero) / 1000;
    static bool Eq(double? a, JsonNode? b) => b == null ? a == null : a != null && Math.Abs(a.Value - b.GetValue<double>()) <= 1.5e-3 * Math.Max(1, Math.Abs(a.Value));

    [Fact(DisplayName = "Výsledky návrhu jsou shodné s verzí 1.6.0 (120 kombinací, všechny spotřebiče)")]
    public void SameAsV160()
    {
        var diffs = new List<string>(); int items = 0, cases = 0;
        foreach (var cs in Ref())
        {
            string earth = cs!["earth"]!.ToString(), supply = cs["supply"]!.ToString(), category = cs["category"]!.ToString(), prot = cs["prot"]!.ToString();
            var id = $"{earth}/{supply}/{category}/{prot}";
            var (s, _) = Build(earth, supply, category, prot); cases++;
            var refItems = cs["items"]!.AsArray();
            if (refItems.Count != s.PRJ.Items.Count) { diffs.Add($"{id}: počet spotřebičů {s.PRJ.Items.Count} ≠ {refItems.Count}"); continue; }
            for (int i = 0; i < refItems.Count; i++)
            {
                var r = refItems[i]!; var it = s.PRJ.Items[i]; var ev = s.EV[it.Id]; items++;
                var iid = $"{id}/{it.Kind}:{it.Type}";
                void D(string what, object? a, object? b) { if (diffs.Count < 200) diffs.Add($"{iid}: {what}: C# «{a}» ≠ 1.6 «{b}»"); }
                if (it.X != r["x"]!.GetValue<double>() || it.Y != r["y"]!.GetValue<double>()) D("poloha", $"{it.X},{it.Y}", $"{r["x"]},{r["y"]}");
                if (ev.Pass != r["pass"]!.GetValue<bool>()) D("vyhovuje", ev.Pass, r["pass"]);
                if (!Eq(R3(ev.Ib), r["ib"])) D("Ib", ev.Ib, r["ib"]);
                if (!Eq(R3(ev.P), r["P"])) D("P", ev.P, r["P"]);
                if ((ev.Phase ?? "") != r["phase"]!.ToString()) D("fáze", ev.Phase, r["phase"]);
                var sh = r["short"]!;
                if (ev.Short.Prot != sh["prot"]!.ToString()) D("jištění", ev.Short.Prot, sh["prot"]);
                if (ev.Short.Rcd != sh["rcd"]!.ToString()) D("chránič", ev.Short.Rcd, sh["rcd"]);
                if (ev.Short.Cab != sh["cab"]!.ToString()) D("kabel", ev.Short.Cab, sh["cab"]);
                if (!Eq(R3(ev.Short.Du), sh["du"])) D("ΔU", ev.Short.Du, sh["du"]);
                var rm = r["msgs"]!.AsArray();
                if (rm.Count != ev.Msgs.Count) D("počet zpráv", string.Join(" | ", ev.Msgs.Select(m => m.T)), string.Join(" | ", rm.Select(m => m![1]!.ToString())));
                else for (int k = 0; k < rm.Count; k++)
                    {
                        var m = ev.Msgs[k]; var x = rm[k]!.AsArray();
                        if (m.Cls != x[0]!.ToString() || m.T != x[1]!.ToString() || m.P != x[2]!.ToString() || m.Std != x[3]!.ToString())
                            D($"zpráva {k}", $"{m.Cls} {m.T}: {m.P} [{m.Std}]", $"{x[0]} {x[1]}: {x[2]} [{x[3]}]");
                    }
                var rb = r["bom"]!.AsArray();
                if (rb.Count != ev.Bom.Count) D("počet položek kusovníku", ev.Bom.Count, rb.Count);
                else for (int k = 0; k < rb.Count; k++)
                    {
                        var l = ev.Bom[k]; var x = rb[k]!.AsArray();
                        var a = $"{l.Bmk}|{l.Desc}|{l.M}|{l.Code}|{l.Ord}|{l.Unit}|{l.Pr.St}|{l.Ver}";
                        var b = $"{x[0]}|{x[1]}|{x[2]}|{x[3]}|{x[4]}|{x[6]}|{x[8]}|{x[9]}";
                        if (a != b) D($"kusovník {k}", a, b);
                        if (!Eq(R3(l.Q), x[5])) D($"množství {k}", l.Q, x[5]);
                        if (!Eq(R3(l.Pr.Vat), x[7])) D($"cena {k}", l.Pr.Vat, x[7]);
                    }
            }
            var su = cs["sum"]!;
            if (!Eq(s.SUM.MainIn, su["mainIn"])) diffs.Add($"{id}: hlavní jistič {s.SUM.MainIn} ≠ {su["mainIn"]}");
            if (!Eq(R3(s.SUM.Lph["L1"]), su["L1"]) || !Eq(R3(s.SUM.Lph["L2"]), su["L2"]) || !Eq(R3(s.SUM.Lph["L3"]), su["L3"])) diffs.Add($"{id}: zatížení fází");
            if (!Eq(R3(s.SUM.Tot.Vat), su["tot"])) diffs.Add($"{id}: cena celkem {s.SUM.Tot.Vat} ≠ {su["tot"]}");
            if (s.SUM.Err != su["err"]!.GetValue<int>() || s.SUM.Warn != su["warn"]!.GetValue<int>()) diffs.Add($"{id}: počty chyb/upozornění {s.SUM.Err}/{s.SUM.Warn} ≠ {su["err"]}/{su["warn"]}");
        }
        Out.WriteLine($"kombinací {cases}, spotřebičů {items}, rozdílů {diffs.Count}");
        foreach (var d in diffs.Take(60)) Out.WriteLine("  ✕ " + d);
        Assert.Equal(120, cases);
        Assert.True(diffs.Count == 0, $"{diffs.Count} rozdílů, první: " + string.Join("\n", diffs.Take(15)));
    }
}
