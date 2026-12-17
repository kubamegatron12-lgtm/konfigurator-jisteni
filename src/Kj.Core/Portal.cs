using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using static Kj.Core.Fmt;

namespace Kj.Core;

/// <summary>Artikl ve správě artiklů uživatele (importovaný z datového portálu).</summary>
public sealed class LocalPart
{
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("list")] public string List { get; set; } = "";
    [JsonPropertyName("data")] public Dev Data { get; set; } = new();
    [JsonPropertyName("imported")] public string Imported { get; set; } = "";
    [JsonPropertyName("updated")] public string Updated { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

/// <summary>Doplňkový artikl vložený do projektu (položka kusovníku mimo návrh obvodů).</summary>
public sealed class ExtraPart
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("bmk")] public string Bmk { get; set; } = "";
    [JsonPropertyName("qty")] public double Qty { get; set; } = 1;
    [JsonPropertyName("note")] public string Note { get; set; } = "";
}

/// <summary>Položka datového portálu: artikl výrobce z databáze (vestavěná data, online katalogy).</summary>
public sealed record PortalEntry(string List, string Key, Dev D, string Mfr, string Group)
{
    public string Code => List == "cab" ? D.Name : D.Code;
    public string Ord => D.Ord != D.Code ? D.Ord : "";
}

public enum ImportMode { AddNew, UpdateExisting, Both }

/// <summary>Datový portál: výrobci, skupiny produktů, vyhledávání, příslušenství, obchodní data, import a synchronizace artiklů.</summary>
public static class Portal
{
    /// <summary>Seznamy databáze (klíč, popis skupiny pro filtr).</summary>
    public static readonly (string List, string Label)[] Lists =
    {
        ("mcb", "Jističe"), ("rcd", "Proudové chrániče a RCBO"), ("fuse", "Pojistkové vložky gG"), ("holder", "Pojistkové odpínače"),
        ("cab", "Kabely"), ("terminal", "Řadové svorky a příslušenství"), ("psu", "Napájecí zdroje"), ("spd", "Přepěťové ochrany"), ("elm", "Elektronické jističe"),
    };

    public static List<Dev> ListOf(Db db, string list) => list switch
    {
        "mcb" => db.Mcb, "rcd" => db.Rcd, "fuse" => db.Fuse, "holder" => db.FuseHolder, "cab" => db.Cables,
        "terminal" => db.Terminal, "psu" => db.Psu, "spd" => db.Spd, "elm" => db.Elm, _ => new(),
    };

    public static string Key(string list, Dev d) => list + "|" + (list == "cab" ? d.Name : d.Code);

    public static string MfrOf(string list, Dev d) => list != "cab" ? d.M : d.Fam == "OLFLEX" ? "LAPP" : "Kabely (obecné)";

    public static string GroupOf(string list, Dev d) => list switch
    {
        "mcb" => d.Dc != null ? "DC jističe" : "Jističe",
        "rcd" => d.Kind == "RCBO" ? "Chrániče s nadproudovou ochranou (RCBO)" : "Proudové chrániče (RCCB)",
        "fuse" => d.Sys == "C" ? "Pojistkové vložky válcové gG" : "Pojistkové vložky závitové gG",
        "holder" => "Pojistkové odpínače",
        "cab" => d.Fam == "PV" ? "Solární kabely" : "Silové kabely",
        "terminal" => d.Kind is "EP" or "EB" ? "Příslušenství svorek" : "Řadové svorky",
        "psu" => "Napájecí zdroje",
        "spd" => "Přepěťové ochrany",
        "elm" => d.Kind == "FIM" ? "Příslušenství elektronických jističů" : "Elektronické jističe",
        _ => list,
    };

    /// <summary>Všechny artikly portálu (každý klíč jednou – např. koncová deska AEP 2C 10/16 slouží dvěma velikostem svorek).</summary>
    public static IEnumerable<PortalEntry> All(Db db) =>
        Lists.SelectMany(l => ListOf(db, l.List).Select(d => new PortalEntry(l.List, Key(l.List, d), d, MfrOf(l.List, d), GroupOf(l.List, d)))).DistinctBy(e => e.Key);

    public static PortalEntry? Find(Db db, string key)
    {
        var i = key.IndexOf('|'); if (i < 0) return null;
        string list = key[..i], code = key[(i + 1)..];
        var d = ListOf(db, list).FirstOrDefault(x => (list == "cab" ? x.Name : x.Code) == code);
        return d == null ? null : new PortalEntry(list, key, d, MfrOf(list, d), GroupOf(list, d));
    }

    /// <summary>Zkratka výrobce pro číslo artiklu (zkratka.typové číslo, např. OEZ.LTN-16C-1).</summary>
    public static string MfrShort(string m) => m switch
    {
        "OEZ" => "OEZ", "Siemens" => "SIE", "Eaton" => "ETN", "Schrack Technik" => "SCH", "Weidmüller" => "WM", "LAPP" => "LAPP",
        _ => "KAB",
    };
    public static string ArticleNo(PortalEntry e) => $"{MfrShort(e.Mfr)}.{e.Code}";

    /// <summary>Popis artiklu (pro seznam, kusovník a obchodní data).</summary>
    public static string Describe(PortalEntry e)
    {
        var d = e.D;
        return e.List switch
        {
            "mcb" => d.Dc != null ? $"DC jistič {d.Ch}{J(d.In)} {d.P}P, {J(d.Dc)} V DC, {J(d.Icn)} kA" : $"Jistič {d.Ch}{J(d.In)} {d.P}P, {J(d.Icn)} kA",
            "rcd" => d.Kind == "RCBO" ? $"Chránič s nadproudovou ochranou {d.Ch}{J(d.In)} {d.P}, 30 mA, typ {d.T}" : $"Proudový chránič {d.P}P {J(d.In)} A, 30 mA, typ {d.T}",
            "fuse" => $"Pojistková vložka {d.Cls} {J(d.In)} A, {d.Size} ({(d.Sys == "C" ? "válcová" : "závitová")})",
            "holder" => $"Pojistkový odpínač {d.Ser} {d.P}P, max. {J(d.Max)} A, pro vložky {d.Fuse}",
            "cab" => $"Kabel {d.Name}",
            "terminal" => d.Kind switch
            {
                "FT" => $"Řadová svorka průchozí {d.Size} mm², PUSH IN", "PE" => $"Řadová svorka ochranná PE {d.Size} mm², PUSH IN",
                "BL" => $"Řadová svorka průchozí modrá (N) {d.Size} mm², PUSH IN", "EP" => $"Koncová deska pro svorky A2C {d.Size}", "EB" => "Koncový držák na lištu TS 35", _ => d.Code,
            },
            "psu" => $"Napájecí zdroj 24 V DC {J(d.In)} A / {J(d.Max)} W",
            "spd" => $"Přepěťová ochrana DC T2 pro FV, Ucpv {J(d.Dc)} V",
            "elm" => d.Kind == "FIM" ? "Napájecí modul systému maxGUARD 24 V DC" : $"Elektronický jistič {J(d.In)} A, 24 V DC (maxGUARD)",
            _ => d.Code,
        };
    }

    /// <summary>Technické vlastnosti artiklu (tabulka Vlastnost / Hodnota).</summary>
    public static List<(string K, string V)> Properties(PortalEntry e)
    {
        var d = e.D; var r = new List<(string, string)> { ("Výrobce", e.Mfr), ("Číslo artiklu", ArticleNo(e)), ("Typové číslo", e.Code) };
        if (e.Ord != "") r.Add(("Objednací číslo", e.Ord));
        r.Add(("Skupina produktů", e.Group)); if (d.Ser != "" && e.List != "cab") r.Add(("Řada", d.Ser));
        switch (e.List)
        {
            case "mcb": r.Add(("Jmenovitý proud In", $"{J(d.In)} A")); r.Add(("Charakteristika", d.Ch)); r.Add(("Počet pólů", d.P)); r.Add(("Vypínací schopnost Icn", $"{J(d.Icn)} kA")); if (d.Dc != null) r.Add(("Jmenovité napětí DC", $"{J(d.Dc)} V")); break;
            case "rcd": r.Add(("Druh", d.Kind)); r.Add(("Jmenovitý proud In", $"{J(d.In)} A")); if (d.Ch != "") r.Add(("Charakteristika", d.Ch)); r.Add(("Počet pólů", d.P)); r.Add(("Typ", d.T)); r.Add(("Reziduální proud IΔn", "30 mA")); if (d.Icn > 0) r.Add(("Vypínací schopnost", $"{J(d.Icn)} kA")); break;
            case "fuse": r.Add(("Jmenovitý proud In", $"{J(d.In)} A")); r.Add(("Charakteristika", d.Cls)); r.Add(("Velikost", d.Size)); r.Add(("Systém", d.Sys == "C" ? "válcové" : "závitové")); if (d.Icn > 0) r.Add(("Vypínací schopnost", $"{J(d.Icn)} kA")); break;
            case "holder": r.Add(("Max. proud", $"{J(d.Max)} A")); r.Add(("Počet pólů", d.P)); r.Add(("Pro vložky", d.Fuse)); break;
            case "cab": r.Add(("Řada", d.Fam)); r.Add(("Provedení", d.Fmt)); r.Add(("Průřez", $"{Sz(d.S)} mm²")); if (d.Art != "") r.Add(("Číslo výrobce", d.Art)); break;
            case "terminal": if (d.S > 0) r.Add(("Max. průřez", $"{Sz(d.S)} mm²")); if (d.Size != "") r.Add(("Velikost", d.Size)); r.Add(("Připojení", d.Kind is "EP" or "EB" ? "—" : "PUSH IN")); break;
            case "psu": r.Add(("Výstupní napětí", $"{J(d.Dc)} V DC")); r.Add(("Výstupní proud", $"{J(d.In)} A")); r.Add(("Výkon", $"{J(d.Max)} W")); break;
            case "spd": r.Add(("Typ", "T2, 3pólová")); r.Add(("Ucpv", $"{J(d.Dc)} V DC")); break;
            case "elm": if (d.In > 0) r.Add(("Jmenovitý proud", $"{J(d.In)} A")); r.Add(("Napětí", "24 V DC")); break;
        }
        r.Add(("Ověření", d.Ver switch { "klíč" => "sestaveno z objednacího klíče – ověřte", "e-shop" => "e-shop a datový list výrobce", "katalog" => "katalogový list výrobce", "" => "—", _ => d.Ver }));
        return r;
    }

    public static Pr Price(Db db, PortalEntry e) => e.List switch
    {
        "mcb" => db.McbPrice(e.D), "rcd" => db.RcdPrice(e.D), "fuse" => db.FusePrice(e.D), "holder" => db.HolderPrice(e.D), "cab" => db.CablePrice(e.D), _ => db.PlainPrice(e.D),
    };

    /// <summary>Příslušenství artiklu (nabízí se k importu spolu s hlavním artiklem).</summary>
    public static List<PortalEntry> Accessories(Db db, PortalEntry e)
    {
        var r = new List<PortalEntry>(); var d = e.D;
        void Add(string list, Dev? x) { if (x != null) r.Add(new PortalEntry(list, Key(list, x), x, MfrOf(list, x), GroupOf(list, x))); }
        if (e.List == "terminal" && d.Kind is "FT" or "PE" or "BL")
        {
            Add("terminal", db.Terminal.FirstOrDefault(t => t.Kind == "EP" && t.Size == d.Size));
            Add("terminal", db.Terminal.FirstOrDefault(t => t.Kind == "EB"));
        }
        if (e.List == "fuse" && d.Sys == "C")
            foreach (var h in db.FuseHolder.Where(h => h.Ser == d.Ser.Replace("PV", "OPVP"))) Add("holder", h);
        if (e.List == "elm" && d.Kind == "ELM") Add("elm", db.Elm.FirstOrDefault(x => x.Kind == "FIM"));
        return r;
    }

    /// <summary>Kód bloku značky ČSN pro náhled artiklu (null = vlastní kresba).</summary>
    public static string? Symbol(PortalEntry e) => e.List switch
    {
        "mcb" => $"JS{Math.Clamp(PCount(e.D.P), 1, 4)}P",
        "rcd" => e.D.Kind == "RCBO" ? "PRCH2PTO" : PCount(e.D.P) <= 2 ? "PRCH2P" : "PRCH4P",
        "fuse" => e.D.Sys == "C" ? "OD1P" : "PO1P",
        "holder" => $"OD{Math.Clamp(PCount(e.D.P), 1, 3)}P",
        "terminal" => e.D.Kind is "FT" or "PE" or "BL" ? "SVVR30" : null,
        "psu" => "US1FOZ",
        "spd" => "BJ3P",
        _ => null,
    };

    /// <summary>Hledání: všechna slova dotazu se musí vyskytnout v typovém, objednacím čísle, popisu, řadě nebo výrobci.</summary>
    public static bool Match(PortalEntry e, string q)
    {
        if (string.IsNullOrWhiteSpace(q)) return true;
        var hay = $"{e.Code} {e.D.Ord} {ArticleNo(e)} {Describe(e)} {e.D.Ser} {e.Mfr} {e.Group} {e.D.Fam}".ToLowerInvariant();
        return q.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => hay.Contains(w.Replace(',', '.')) || hay.Contains(w));
    }

    /* ================= správa artiklů ================= */
    /// <summary>Import do správy artiklů; raw = data portálu bez cen zadaných uživatelem.</summary>
    public static (int added, int updated, int skipped) Import(Store st, Db raw, IEnumerable<PortalEntry> entries, ImportMode mode)
    {
        int a = 0, u = 0, s = 0; var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        foreach (var e0 in entries.GroupBy(x => x.Key).Select(g => g.First()))
        {
            var e = Find(raw, e0.Key) ?? e0;
            var ex = st.Parts.FirstOrDefault(p => p.Key == e.Key);
            if (ex == null)
            {
                if (mode == ImportMode.UpdateExisting) { s++; continue; }
                st.Parts.Add(new LocalPart { Key = e.Key, List = e.List, Data = Snapshot(e.D), Imported = now, Updated = now }); a++;
            }
            else
            {
                if (mode == ImportMode.AddNew) { s++; continue; }
                ex.Data = Snapshot(e.D); ex.Updated = now; u++;
            }
        }
        return (a, u, s);
    }
    static Dev Snapshot(Dev d) { var c = d.Clone(); c.User = false; return c; }

    /// <summary>Rozdíly mezi artikly ve správě artiklů a aktuálními daty portálu (raw = bez cen uživatele) – synchronizace.</summary>
    public static List<(LocalPart Local, PortalEntry? Current, List<string> Diffs)> SyncDiffs(Store st, Db db)
    {
        var r = new List<(LocalPart, PortalEntry?, List<string>)>();
        foreach (var p in st.Parts)
        {
            var cur = Find(db, p.Key);
            if (cur == null) { r.Add((p, null, new() { "artikl už v datech portálu není" })); continue; }
            var a = p.Data; var b = cur.D; var diffs = new List<string>();
            if (a.Ord != b.Ord) diffs.Add($"objednací číslo {Show(a.Ord)} → {Show(b.Ord)}");
            if (a.In != b.In || a.Icn != b.Icn || a.S != b.S || a.Dc != b.Dc || a.P != b.P || a.Ch != b.Ch || a.T != b.T || a.Size != b.Size) diffs.Add("technická data");
            double? pa = a.Price?.V, pb = b.Price?.V;
            if (pa != pb || a.Price?.Cur != b.Price?.Cur) diffs.Add($"cena {(pa == null ? "—" : F(pa))} → {(pb == null ? "—" : F(pb))} {b.Price?.Cur ?? a.Price?.Cur}");
            if (a.Doc != b.Doc) diffs.Add("odkaz na dokument");
            if (a.Ver != b.Ver) diffs.Add($"ověření {Show(a.Ver)} → {Show(b.Ver)}");
            if (diffs.Count > 0) r.Add((p, cur, diffs));
        }
        return r;
        static string Show(string s) => string.IsNullOrEmpty(s) ? "—" : s;
    }

    /* ================= obchodní data ================= */
    /// <summary>Obchodní data artiklů (CSV oddělené středníky, UTF-8 s BOM): výrobce, číslo artiklu, typové a objednací číslo, skupina, popis, cena, dokument.</summary>
    public static string CommercialCsv(Db db, IEnumerable<PortalEntry> entries)
    {
        var sb = new StringBuilder("\uFEFF");
        string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        sb.Append(string.Join(";", new[] { "Výrobce", "Číslo artiklu", "Typové číslo", "Objednací číslo", "Skupina produktů", "Popis", "Cena s DPH [Kč]", "Stav ceny", "Ověření", "Dokument" }.Select(Q))).Append("\r\n");
        foreach (var e in entries)
        {
            var pr = Price(db, e); var doc = Db.DsLinks(e.D).FirstOrDefault()?.Url ?? "";
            sb.Append(string.Join(";", new[] { e.Mfr, ArticleNo(e), e.Code, e.Ord, e.Group, Describe(e), pr.Vat != null ? pr.Vat.Value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',') : "", pr.St, e.D.Ver, doc }.Select(Q))).Append("\r\n");
        }
        return sb.ToString();
    }

    /// <summary>Výměnný soubor artiklů konfigurátoru (.kja, JSON).</summary>
    public static string ExportParts(IEnumerable<LocalPart> parts) =>
        Json.Write(new System.Text.Json.Nodes.JsonObject { ["app"] = "konfigurator-jisteni", ["ver"] = Defs.APP_VER, ["type"] = "artikly", ["saved"] = DateTime.UtcNow.ToString("o"), ["parts"] = Json.Node(parts.ToList()) }, true);
    public static List<LocalPart> ReadParts(string json)
    {
        var o = System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject ?? throw new InvalidDataException("soubor neobsahuje artikly konfigurátoru");
        var list = Json.Read<List<LocalPart>>(o["parts"]) ?? throw new InvalidDataException("soubor neobsahuje artikly konfigurátoru");
        return list.Where(p => !string.IsNullOrEmpty(p.Key) && Lists.Any(l => l.List == p.List)).ToList();
    }

    /// <summary>Kódy z CSV (externí seznam) → artikly portálu: hledá se typové nebo objednací číslo v libovolném sloupci.</summary>
    public static List<PortalEntry> FromCsv(Db db, List<List<string>> rows)
    {
        var all = All(db).ToList(); var idx = new Dictionary<string, PortalEntry>();
        foreach (var e in all)
            foreach (var k in new[] { e.Code, e.D.Ord, e.D.Ord.Replace("OEZ:", ""), ArticleNo(e) }.Where(x => !string.IsNullOrEmpty(x)))
                idx.TryAdd(k.Trim().ToUpperInvariant(), e);
        var r = new List<PortalEntry>();
        foreach (var row in rows) foreach (var c in row) if (idx.TryGetValue(c.Trim().ToUpperInvariant(), out var e) && !r.Contains(e)) { r.Add(e); break; }
        return r;
    }

    /// <summary>Výchozí označení (BMK) doplňkového artiklu podle skupiny.</summary>
    public static string BmkPrefix(PortalEntry e) => e.List switch
    {
        "cab" => "-W", "terminal" => "-X", "psu" => "-G", "rcd" => e.D.Kind == "RCBO" ? "-F" : "-Q", _ => "-F",
    };
}
