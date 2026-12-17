using System.Text;
using System.Text.Json.Nodes;
using static Kj.Core.Fmt;

namespace Kj.Core;

/// <summary>Zakázka s projekty, uložená data uživatele a vyhodnocení aktivního projektu.</summary>
public sealed class Session
{
    public Store Store = new();
    public Db DB = null!;
    public Workspace WS = new();
    public Dictionary<string, EvalResult> EV = new();
    public Summary SUM = new();
    public readonly string StorePath;
    public string? FilePath;   // cesta k otevřené / uložené zakázce .kjz
    public bool Dirty;

    public Project PRJ => WS.Projects[WS.Active];
    public Calc C => new(DB, PRJ);

    public Session(string storePath) { StorePath = storePath; }

    public static string DefaultStorePath()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Defs.APP_NAME);
        return Path.Combine(dir, "db-user.json");
    }

    /* ================= úložiště ================= */
    public void LoadStore()
    {
        try { if (File.Exists(StorePath)) Store = Json.Read<Store>(File.ReadAllText(StorePath, Encoding.UTF8)) ?? new Store(); }
        catch { Store = new Store(); }
        Store.Parts ??= new(); Store.Downloads ??= new(); Store.Parts.RemoveAll(x => x == null || string.IsNullOrEmpty(x.Key));
        Store.Prices ??= new(); Store.Log ??= new(); Store.Ui ??= new(); Store.Ui.Open ??= new(); Store.Recent ??= new();
        if (Store.Theme != "dark" && Store.Theme != "light") Store.Theme = "dark";
        if (!(Store.EurRate > 0)) Store.EurRate = 24.3;
        BuildDb();
        WsInit();
    }
    public void SaveStore()
    {
        SyncWs();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            var tmp = StorePath + ".tmp";
            File.WriteAllText(tmp, Json.Write(Store), new UTF8Encoding(false));
            File.Move(tmp, StorePath, true);
        }
        catch { /* uložení nastavení nesmí shodit aplikaci */ }
    }
    public void BuildDb() { DB = Db.Build(Store); }
    /// <summary>Data portálu bez cen zadaných uživatelem (import a synchronizace správy artiklů).</summary>
    public Db RawDb() { var st = new Store { Oez = Store.Oez, EurRate = Store.EurRate }; return Db.Build(st); }

    /* ================= datový portál a správa artiklů ================= */
    public (int added, int updated, int skipped) ImportParts(IEnumerable<PortalEntry> entries, ImportMode mode, bool withAccessories)
    {
        var list = entries.ToList();
        if (withAccessories) list.AddRange(list.SelectMany(e => Portal.Accessories(DB, e)).ToList());
        var r = Portal.Import(Store, RawDb(), list, mode); BuildDb(); return r;
    }
    public List<(LocalPart Local, PortalEntry? Current, List<string> Diffs)> SyncDiffs() => Portal.SyncDiffs(Store, RawDb());
    public int SyncParts(IEnumerable<string> keys)
    {
        var raw = RawDb(); int n = 0; var now = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var k in keys)
        {
            var p = Store.Parts.FirstOrDefault(x => x.Key == k); var e = Portal.Find(raw, k);
            if (p != null && e != null) { p.Data = e.D.Clone(); p.Data.User = false; p.Updated = now; n++; }
        }
        BuildDb(); return n;
    }
    public void RemoveParts(IEnumerable<string> keys) { var set = keys.ToHashSet(); Store.Parts.RemoveAll(p => set.Contains(p.Key)); BuildDb(); }
    /// <summary>Vloží artikl do projektu jako doplňkovou položku kusovníku.</summary>
    public ExtraPart AddExtra(PortalEntry e, double qty, string? bmk = null, string note = "")
    {
        var pre = Portal.BmkPrefix(e);
        int n = 1; while (PRJ.Extra.Any(x => x.Bmk == $"{pre}0.{n}")) n++;
        var x = new ExtraPart { Id = Ids.NewIid(), Key = e.Key, Bmk = string.IsNullOrWhiteSpace(bmk) ? $"{pre}0.{n}" : bmk!.Trim(), Qty = qty > 0 ? qty : 1, Note = note };
        PRJ.Extra.Add(x); Dirty = true; return x;
    }
    public void SyncWs() { Store.Ws = Json.Node(WS); Store.Prj = null; }

    /* ================= projekty ================= */
    public static string Pcode(Workspace ws, Project p, int i = -1)
    {
        if (i < 0) i = ws.Projects.IndexOf(p);
        return string.IsNullOrWhiteSpace(p.Code) ? $"+P{i + 1}" : p.Code.Trim();
    }
    public string Pcode(Project p, int i = -1) => Pcode(WS, p, i);
    public static string NProj(int n) => n + " " + (n == 1 ? "projekt" : n >= 2 && n <= 4 ? "projekty" : "projektů");

    /// <summary>Načte projekt ze souboru (doplní výchozí hodnoty, převede starší formáty).</summary>
    public Project LoadPrj(JsonNode src)
    {
        var o = (src.DeepClone() as JsonObject) ?? new JsonObject();
        var items = o["items"] as JsonArray; o.Remove("items");
        foreach (var k in new[] { "code", "note", "name", "category", "supply", "earth", "mfrMode", "manufacturer", "prot", "id" }) if (o[k] == null) o.Remove(k);
        Project p;
        try { p = Json.Read<Project>(o) ?? new Project(); } catch { p = new Project(); }
        var def = new Project();
        if (string.IsNullOrEmpty(p.Id)) p.Id = Ids.NewPid();
        p.Code = (p.Code ?? "").Length > 20 ? p.Code![..20] : p.Code ?? "";
        p.Note = (p.Note ?? "").Length > 200 ? p.Note![..200] : p.Note ?? "";
        // v1.5 a starší: síť IT byla napájecí soustavou „3f230“ (bez PE)
        if (p.Supply == "3f230") { p.Supply = "3f230PE"; if (o["earth"] == null) p.Earth = "IT"; }
        if (!Defs.NET.ContainsKey(p.Supply ?? "")) p.Supply = def.Supply;
        if (!Defs.EARTH.ContainsKey(p.Earth ?? "")) p.Earth = def.Earth;
        if (!(p.Ra >= 0) || double.IsNaN(p.Ra)) p.Ra = def.Ra;
        if (p.Category != "domestic" && p.Category != "industrial") p.Category = def.Category;
        if (!Defs.PROT.ContainsKey(p.Prot ?? "")) p.Prot = "mcb";
        if (p.MfrMode != "fixed") p.MfrMode = "auto";
        if (p.Terminals != "none") p.Terminals = "weidmuller";
        if (p.Psu != "generic") p.Psu = "weidmuller";
        if (p.Spd != "generic") p.Spd = "weidmuller";
        if (p.PartSource != "local") p.PartSource = "portal";
        p.Extra = (p.Extra ?? new()).Where(x => x != null && !string.IsNullOrEmpty(x.Key)).ToList();
        foreach (var x in p.Extra) { if (string.IsNullOrEmpty(x.Id)) x.Id = Ids.NewIid(); x.Bmk ??= ""; x.Note ??= ""; if (!(x.Qty > 0)) x.Qty = 1; }
        p.Manufacturer ??= "OEZ";
        p.Name = string.IsNullOrEmpty(p.Name) ? def.Name : (p.Name.Length > 80 ? p.Name[..80] : p.Name);
        p.Items = new();
        var c = new Calc(DB, p);
        if (items != null)
            foreach (var xn in items)
            {
                if (xn is not JsonObject x) continue;
                var kind = x["kind"]?.ToString();
                if (kind is not ("ac" or "dc" or "pv")) continue;
                string type = kind == "ac" ? (Defs.LOAD.ContainsKey(x["loadType"]?.ToString() ?? "") ? x["loadType"]!.ToString() : "general")
                    : kind == "dc" ? (Defs.DCT.ContainsKey(x["dcType"]?.ToString() ?? "") ? x["dcType"]!.ToString() : "dcGeneric") : "pv";
                var dn = Json.Node(c.ItemDefaults(kind, type))!.AsObject();
                foreach (var (k, v) in x) if (v != null) dn[k] = v.DeepClone();
                Item it;
                try { it = Json.Read<Item>(dn)!; } catch { it = c.ItemDefaults(kind, type); }
                it.Kind = kind; it.Type = type; if (kind == "ac") it.LoadType = type; if (kind == "dc") it.DcType = type;
                it.Name = (it.Name ?? "").Length > 80 ? it.Name![..80] : it.Name ?? "";
                if (string.IsNullOrEmpty(it.Id)) it.Id = Ids.NewIid();
                if (!double.IsFinite(it.X)) it.X = 0; if (!double.IsFinite(it.Y)) it.Y = 0;
                it.SelBr ??= ""; it.SelRcd ??= ""; it.SelCab ??= ""; it.Phase ??= "auto"; it.MinS ??= "4";
                if (it.DcProt != "elm") it.DcProt = "mcb";
                p.Items.Add(it);
            }
        p.Seq = Math.Max(p.Seq, p.Items.Select(x => x.Num).DefaultIfEmpty(0).Max());
        foreach (var it in p.Items)
        {
            if (it.Num == 0) it.Num = ++p.Seq;
            if (string.IsNullOrEmpty(it.Name)) it.Name = Calc.LabelOf(it);
            if (it.X == 0) Layout.AutoPlace(c, it);
        }
        return p;
    }

    void WsInit()
    {
        WS = null!;
        var st = Store.Ws as JsonObject;
        if (st != null && st["projects"] is JsonArray arr && arr.Count > 0)
        {
            var w = new Workspace
            {
                Name = st["name"]?.ToString() ?? "Zakázka1", Customer = st["customer"]?.ToString() ?? "", Site = st["site"]?.ToString() ?? "", Note = st["note"]?.ToString() ?? "",
                Active = int.TryParse(st["active"]?.ToString(), out var a) ? a : 0,
            };
            foreach (var p in arr) if (p is JsonObject po && po["items"] is JsonArray) w.Projects.Add(LoadPrj(po));
            if (w.Projects.Count > 0) WS = w;
        }
        else if (Store.Prj is JsonObject sp && sp["items"] is JsonArray)
        {
            var p = LoadPrj(sp); WS = new Workspace { Name = "Zakázka – " + p.Name, Projects = { p } };
        }
        if (WS == null || WS.Projects.Count == 0) DemoWs();
        WS!.Active = Math.Min(Math.Max(WS.Active, 0), WS.Projects.Count - 1);
    }

    public void DemoWs()
    {
        WS = new Workspace { Name = "Rodinný dům – ukázka" };
        void Mk(string name, string code, (string k, string t, string n)[] list)
        {
            var p = new Project { Name = name, Code = code }; var c = new Calc(DB, p);
            foreach (var (k, t, n) in list) { var it = c.MakeItem(k, t); it.Name = n; p.Items.Add(it); Layout.AutoPlace(c, it); }
            WS.Projects.Add(p);
        }
        Mk("Hlavní rozvaděč RD", "+RH", new[] { ("ac", "light", "Osvětlení – obytné místnosti"), ("ac", "socket", "Zásuvky – kuchyň"), ("ac", "socket", "Zásuvky – pokoje"), ("ac", "heating", "Sporák / trouba"), ("dc", "dcLed", "LED pásky 24 V") });
        Mk("Podružný rozvaděč – garáž", "+RG", new[] { ("ac", "light", "Osvětlení garáže"), ("ac", "socket", "Zásuvky garáž / dílna"), ("ac", "ev", "Wallbox EV") });
        WS.Active = 0;
    }

    public void Recalc()
    {
        var c = C; (EV, SUM) = c.Recalc();
    }

    static Project KeepSettings(Project src, string name, string code) => new()
    {
        Category = src.Category, Supply = src.Supply, Earth = src.Earth, Ra = src.Ra, Ik = src.Ik, Zs0 = src.Zs0, Beta = src.Beta, MfrMode = src.MfrMode, Manufacturer = src.Manufacturer, Prot = src.Prot, Terminals = src.Terminals, Psu = src.Psu, Spd = src.Spd, PartSource = src.PartSource, Name = name, Code = code,
    };
    public void NewProject()
    {
        int n = WS.Projects.Count + 1;
        WS.Projects.Add(KeepSettings(PRJ, $"Projekt{n}", $"+R{n}")); WS.Active = WS.Projects.Count - 1; Dirty = true;
    }
    public void DupProject()
    {
        var p = Json.DeepClone(PRJ); p.Id = Ids.NewPid(); p.Name = (PRJ.Name + " – kopie"); if (p.Name.Length > 80) p.Name = p.Name[..80];
        p.Code = string.IsNullOrEmpty(p.Code) ? "" : p.Code + "K";
        foreach (var it in p.Items) it.Id = Ids.NewIid();
        WS.Projects.Insert(WS.Active + 1, p); WS.Active++; Dirty = true;
    }
    public void RemoveProject()
    {
        if (WS.Projects.Count < 2) { PRJ.Items.Clear(); PRJ.Seq = 0; Dirty = true; return; }
        WS.Projects.RemoveAt(WS.Active); WS.Active = Math.Max(0, WS.Active - 1); Dirty = true;
    }
    public void MoveProject(int d)
    {
        int i = WS.Active, j = i + d; if (j < 0 || j >= WS.Projects.Count) return;
        (WS.Projects[i], WS.Projects[j]) = (WS.Projects[j], WS.Projects[i]); WS.Active = j; Dirty = true;
    }
    public void NewWs()
    {
        var p = KeepSettings(PRJ, "Projekt1", "+R1");
        WS = new Workspace { Projects = { p } }; FilePath = null; Dirty = false;
    }

    /* ================= soubory ================= */
    public string WsJson() => Json.Write(new JsonObject { ["app"] = "konfigurator-jisteni", ["ver"] = Defs.APP_VER, ["type"] = "zakazka", ["saved"] = DateTime.UtcNow.ToString("o"), ["ws"] = Json.Node(WS) }, true);
    public string PrjJson() => Json.Write(new JsonObject { ["app"] = "konfigurator-jisteni", ["ver"] = Defs.APP_VER, ["type"] = "projekt", ["saved"] = DateTime.UtcNow.ToString("o"), ["prj"] = Json.Node(PRJ) }, true);
    public void SaveWsTo(string path)
    {
        File.WriteAllText(path, WsJson(), new UTF8Encoding(false)); FilePath = path; Dirty = false; AddRecent(path);
    }
    public void AddRecent(string path)
    {
        Store.Recent.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase)); Store.Recent.Insert(0, path);
        if (Store.Recent.Count > 8) Store.Recent.RemoveRange(8, Store.Recent.Count - 8);
    }
    public static string ReadText(string path)
    {
        var buf = File.ReadAllBytes(path);
        var txt = new UTF8Encoding(false, false).GetString(buf);
        if (txt.Contains('�'))
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            txt = Encoding.GetEncoding(1250).GetString(buf); // české ceníky bývají v CP1250
        }
        return txt.TrimStart('﻿');
    }
    /// <summary>Otevře soubor: .kjz nahradí zakázku (asImport = false), projekt(y) se přidají do zakázky. Vrací popis pro stavový řádek.</summary>
    public string OpenFile(string path, bool asImport)
    {
        var o = JsonNode.Parse(ReadText(path)) as JsonObject ?? throw new InvalidDataException("soubor neobsahuje projekt ani zakázku konfigurátoru");
        if (o["ws"] is JsonObject ws && ws["projects"] is JsonArray && !asImport)
        {
            var prev = (WS, Store.Ws);
            Store.Ws = ws.DeepClone();
            try { WsInit(); } catch { (WS, Store.Ws) = prev; throw; }
            FilePath = path; Dirty = false; AddRecent(path);
            return $"Otevřena zakázka {WS.Name} ({NProj(WS.Projects.Count)})";
        }
        var list = o["ws"] is JsonObject w2 && w2["projects"] is JsonArray pa ? pa.OfType<JsonObject>().ToList() : new List<JsonObject> { (o["prj"] as JsonObject) ?? o };
        if (list.Count == 0 || !list.All(p => p["items"] is JsonArray)) throw new InvalidDataException("soubor neobsahuje projekt ani zakázku konfigurátoru");
        string last = "";
        foreach (var pn in list) { var p = LoadPrj(pn); if (WS.Projects.Any(x => x.Id == p.Id)) p.Id = Ids.NewPid(); WS.Projects.Add(p); last = p.Name; }
        WS.Active = WS.Projects.Count - 1; Dirty = true;
        return list.Count > 1 ? $"Do zakázky přidáno {NProj(list.Count)} ({Path.GetFileName(path)})" : $"Do zakázky přidán projekt {last} ({Path.GetFileName(path)})";
    }
    public static string SafeName(string s, string def) { var r = System.Text.RegularExpressions.Regex.Replace(string.IsNullOrEmpty(s) ? def : s, "[\\\\/:*?\"<>|]+", "_"); return r; }

    /* ================= vyhodnocení libovolného projektu a kusovník zakázky ================= */
    public PrjEval EvalPrj(Project p, int i)
    {
        var c = new Calc(DB, p);
        Dictionary<string, EvalResult> ev; Summary sum;
        if (p == PRJ && EV.Count == p.Items.Count) { ev = EV; sum = SUM; } else (ev, sum) = c.Recalc();
        return new PrjEval { P = p, I = i, Code = Pcode(p, i), EV = ev, SUM = sum, A = c.BomAggOf(ev, sum) };
    }
    public BomAgg BomPrj() => C.BomAggOf(EV, SUM);
    public BomAgg WsAgg()
    {
        var per = WS.Projects.Select((p, i) => EvalPrj(p, i)).ToList();
        var m = new Dictionary<string, BomLine>(); var order = new List<string>();
        for (int pi = 0; pi < per.Count; pi++)
            foreach (var r in per[pi].A.Rows)
            {
                var k = $"{r.M}|{r.Code}|{r.Unit}";
                if (!m.TryGetValue(k, out var a)) { a = r.Copy(); a.Q = 0; a.Qp = new double[per.Count]; a.Bmks = new(); m[k] = a; order.Add(k); }
                a.Q += r.Q; a.Qp![pi] += r.Q; foreach (var b in r.Bmks) a.Bmks.Add(per[pi].Code + b);
            }
        var res = Calc.FinishRows(order.Select(k => m[k]).ToList()); res.Per = per;
        return res;
    }
    public string BomScope() => Store.Ui.BomScope == "ws" && WS.Projects.Count > 1 ? "ws" : "prj";
    public static string PrjState(Summary? S) => S == null ? "—" : S.Bad.Count > 0 ? $"{S.Bad.Count} nevyhovuje" : (S.Ac.Count + S.Dc.Count + S.Pvs.Count) > 0 ? "vyhovuje" : "prázdný";
    public static string MainTxt(Project p, Summary? S) => S != null && S.MainIn != null && S.Ac.Count > 0 ? $"{(Defs.NET[p.Supply].Ph == 3 ? "3P" : "1P")} {J(S.MainIn)} A" : "—";
    public static string Qty(BomLine a) => a.Unit == "m" ? $"{F(a.Q, 0)} m" : $"{J(a.Q)} ks";

    public string BomCsv(BomAgg A, bool ws)
    {
        string CsvNum(double v) => Inv(v).Replace('.', ',');
        var head = new List<string> { "Poz.", "Množství celkem", "Jednotka" };
        if (ws) head.AddRange(A.Per.Select(x => x.Code));
        head.AddRange(new[] { "Popis", "Výrobce", "Typové číslo", "Objednací číslo", "Cena/j. s DPH [Kč]", "Celkem s DPH [Kč]", "Stav ceny", "BMK", "Zdroj ceny" });
        var lines = new List<List<string>>();
        if (ws) { lines.Add(new() { $"Zakázka: {WS.Name}" }); lines.Add(new() { "Projekty: " + string.Join("; ", A.Per.Select(x => $"{x.Code} = {x.P.Name}")) }); lines.Add(new()); }
        lines.Add(head);
        foreach (var a in A.Rows)
        {
            var l = new List<string> { a.Pos.ToString(), CsvNum(a.Q), a.Unit };
            if (ws) l.AddRange(a.Qp!.Select(v => v != 0 ? CsvNum(v) : ""));
            l.AddRange(new[] { a.Desc, a.M, a.Code, a.Ord, a.Pr.Vat != null ? a.Pr.Vat.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') : "", a.Pr.Vat != null ? (a.Pr.Vat.Value * a.Q).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') : "", a.Pr.St, string.Join(", ", a.Bmks), a.Pr.Src != null ? (string.IsNullOrEmpty(a.Pr.Src.Url) ? a.Pr.Src.Src : a.Pr.Src.Url) : "" });
            lines.Add(l);
        }
        return "﻿" + string.Join("\r\n", lines.Select(l => string.Join(";", l.Select(v => "\"" + v.Replace("\"", "\"\"") + "\""))));
    }

    public const string PRINT_NOTE = "Ceny jsou veřejné maloobchodní s DPH 21 %; * = cena odhadnuta z podobného výrobku stejného výrobce – ověřte v aktuálním ceníku. „Obecná položka“ = parametry dle výpočtu, výrobce a typ doplňte. Kódy označené v aplikaci jako „obj. klíč“ jsou sestaveny z objednacího klíče výrobce a je nutné je před objednáním ověřit. Hlavní jistič je orientační (Ib·β, bez posouzení selektivity). Výpočty: ČSN 33 2000-4-41, -4-43, -5-52, ČSN 33 2000-7-712, IEC 62548, ČSN EN 50618. Vytvořeno aplikací Konfigurátor jištění a kabeláže.";

    /* ================= ceny uživatele a import ceníku ================= */
    public void SetUserPrice(string code, double v)
    {
        Store.Prices[code] = new PriceSrc { V = v, Cur = "CZK", Vat = true, Src = "Vaše cena", Url = "", Date = Today() };
        BuildDb();
    }
    public static List<List<string>> ParseCsv(string t)
    {
        var first = t.Split('\n')[0]; char d = first.Count(c => c == ';') >= first.Count(c => c == ',') ? ';' : ',';
        var rows = new List<List<string>>(); var row = new List<string>(); var cur = new StringBuilder(); bool q = false;
        for (int i = 0; i < t.Length; i++)
        {
            char ch = t[i];
            if (q) { if (ch == '"') { if (i + 1 < t.Length && t[i + 1] == '"') { cur.Append('"'); i++; } else q = false; } else cur.Append(ch); }
            else if (ch == '"') q = true;
            else if (ch == d) { row.Add(cur.ToString()); cur.Clear(); }
            else if (ch is '\n' or '\r') { if (ch == '\r' && i + 1 < t.Length && t[i + 1] == '\n') i++; row.Add(cur.ToString()); rows.Add(row); row = new(); cur.Clear(); }
            else cur.Append(ch);
        }
        if (cur.Length > 0 || row.Count > 0) { row.Add(cur.ToString()); rows.Add(row); }
        return rows.Where(r => r.Any(c => c.Trim() != "")).ToList();
    }
    /// <summary>Odhad sloupců ceníku: (sloupec s kódem, sloupec s cenou).</summary>
    public (int code, int price) GuessCsvCols(List<List<string>> rows)
    {
        var head = rows[0];
        var codes = new HashSet<string>(DB.AllDev().SelectMany(x => new[] { x.Code, x.Ord, (x.Ord ?? "").Replace("OEZ:", "") }).Where(x => !string.IsNullOrEmpty(x)).Select(x => x.ToUpperInvariant()));
        int Score(int j) => rows.Skip(1).Take(200).Count(r => j < r.Count && codes.Contains(r[j].Trim().ToUpperInvariant()));
        int codeCol = Enumerable.Range(0, head.Count).OrderByDescending(Score).FirstOrDefault();
        int priceCol = head.FindIndex(h => System.Text.RegularExpressions.Regex.IsMatch(h, "cen|price|kč|czk", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        return (codeCol, priceCol < 0 ? Math.Min(1, head.Count - 1) : priceCol);
    }
    public int ImportPrices(List<List<string>> rows, int cc, int pc, string cur, bool vat, string fileName)
    {
        var byOrd = new Dictionary<string, string>();
        foreach (var x in DB.AllDev())
        {
            if (!string.IsNullOrEmpty(x.Ord)) { byOrd[x.Ord.ToUpperInvariant()] = x.Code; byOrd[x.Ord.Replace("OEZ:", "").ToUpperInvariant()] = x.Code; }
            byOrd[x.Code.ToUpperInvariant()] = x.Code;
        }
        int n = 0;
        foreach (var r in rows.Skip(1))
        {
            var key = (cc < r.Count ? r[cc] : "").Trim().ToUpperInvariant();
            var vs = System.Text.RegularExpressions.Regex.Replace(pc < r.Count ? r[pc] : "", "\\s", "").Replace(',', '.');
            if (byOrd.TryGetValue(key, out var code) && double.TryParse(vs, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0)
            { Store.Prices[code] = new PriceSrc { V = v, Cur = cur, Vat = vat, Src = "Ceník " + fileName, Url = "", Date = Today(), Imp = true }; n++; }
        }
        BuildDb(); return n;
    }
    public void ClearImported() { foreach (var k in Store.Prices.Where(kv => kv.Value.Imp).Select(kv => kv.Key).ToList()) Store.Prices.Remove(k); BuildDb(); }
}
