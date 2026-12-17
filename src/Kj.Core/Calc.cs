using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.Core;

/// <summary>Vyhodnocení obvodů jednoho projektu (návrh jištění, RCD a kabelů, kontroly norem, kusovník).</summary>
public sealed class Calc
{
    public readonly Db DB;
    public readonly Project PRJ;
    /// <summary>Úplná databáze portálu (doplňkové artikly se dohledávají vždy v ní).</summary>
    public readonly Db FullDb;
    public Calc(Db db, Project prj) { FullDb = db.Full ?? db; PRJ = prj; DB = prj.PartSource == "local" ? FullDb.LocalView() : FullDb; }

    static readonly Dictionary<string, int> TR = new() { ["AC"] = 0, ["A"] = 1, ["F"] = 2, ["B"] = 3 };
    static int Tr(string t) => TR.TryGetValue(t ?? "", out var v) ? v : 0;
    static Msg M(string cls, string t, string p, string std = "") => new(cls, t, p, std);

    /* ================= výchozí hodnoty spotřebičů ================= */
    public static Item DefAcDomestic() => new() { Network = "1f230", LoadType = "socket", CurrentMode = "calc", Power = 2.3, IbManual = 10, Cosphi = .95, Eta = .9, DcKind = "auto", Length = 20, InstallMethod = "C", Temp = 30, Grouping = 1, Humidity = "normal", CableFamily = "CYKY", MaxDrop = 5, Prot = "mcb", TripChar = "B", Ik = 6, Zs0 = .35, RcdDemand = "no" };
    public static Item DefAcIndustrial() => new() { Network = "3f400NPE", LoadType = "motorDol", CurrentMode = "calc", Power = 7.5, IbManual = 16, Cosphi = .85, Eta = .9, DcKind = "auto", Length = 30, InstallMethod = "E", Temp = 30, Grouping = 3, Humidity = "normal", CableFamily = "CYKY", MaxDrop = 5, Prot = "mcb", TripChar = "D", Ik = 10, Zs0 = .2, RcdDemand = "no" };
    public static Item DefDc() => new() { U = 24, CurrentMode = "calc", Power = 500, IbManual = 10, Ik = 1, TripChar = "C", Length = 10, InstallMethod = "C", Temp = 30, Grouping = 1, Ins = "PVC", Mat = "Cu", MaxDrop = 3 };
    public static Item DefPv() => new() { Pmax = 450, Voc = 41.5, Isc = 13.9, Vmp = 34.5, Imp = 13.05, BetaVoc = -0.27, Irm = 25, Umod = 1500, Ns = 12, Np = 1, Tmin = -20, Tcell = 70, Tamb = 60, Lstr = 30, Lmain = 10, Grouping = 2, MaxDrop = 1, MinS = "4", UdcMax = 1000, MpptMin = 200, MpptMax = 850, IdcMax = 20, Pac = 5, AcNet = "3f400NPE", AcLen = 15, InvIso = "iso" };

    public string[] Allowed => SUPPLY_ALLOWED.TryGetValue(PRJ.Supply, out var a) ? a : new[] { "1f230" };

    public string PickNet(int want, bool noN = false)
    {
        var al = Allowed;
        if (want == 1 && al.Contains("1f230")) return "1f230";
        if (want == 3)
        {
            var t = (noN ? al.FirstOrDefault(k => NET[k].Ph == 3 && !NET[k].N) : null) ?? al.FirstOrDefault(k => NET[k].Ph == 3 && NET[k].N) ?? al.FirstOrDefault(k => NET[k].Ph == 3);
            if (t != null) return t;
        }
        return al[0];
    }

    public Item ItemDefaults(string kind, string type)
    {
        if (kind == "ac")
        {
            var b = PRJ.Category == "industrial" ? DefAcIndustrial() : DefAcDomestic();
            var t = ACDEF.GetValueOrDefault(type) ?? ACDEF["general"]; var L = LOAD.GetValueOrDefault(type) ?? LOAD["general"];
            var network = PickNet(t.Net, t.NoN);
            double power = t.Power; if (NET[network].Ph == 1 && t.Net == 3) power = Math.Min(power, 3.7);
            b.Kind = "ac"; b.Type = type; b.LoadType = type; b.Network = network; b.Phase = "auto"; b.Power = power; b.Cosphi = t.Cosphi; b.Eta = t.Eta ?? b.Eta;
            b.Length = t.Length; b.TripChar = L.Def; b.MaxDrop = L.Drop; b.Ik = PRJ.Ik; b.Zs0 = PRJ.Zs0; b.Prot = PRJ.Prot;
            return b;
        }
        if (kind == "dc")
        {
            var t = DCT.GetValueOrDefault(type) ?? DCT["dcGeneric"]; var d = DefDc();
            d.Kind = "dc"; d.Type = type; d.DcType = type; d.U = t.U; d.Power = t.Power; d.MaxDrop = t.MaxDrop; return d;
        }
        var al = Allowed; var p = DefPv();
        p.Kind = "pv"; p.Type = "pv"; p.AcNet = al.Contains("3f400NPE") ? "3f400NPE" : al.Contains("1f230") ? "1f230" : al[0]; p.Phase = "auto"; p.Ik = PRJ.Ik;
        return p;
    }

    public static string LabelOf(Item it) => it.Kind == "ac" ? (LOAD.GetValueOrDefault(it.LoadType)?.Label ?? "") : it.Kind == "dc" ? (DCT.GetValueOrDefault(it.DcType)?.Label ?? "") : PV_LABEL;
    public static string PageOf(Item it) => it.Kind == "dc" ? "DC" : "AC";
    public static string BmkOf(Item it)
    {
        if (it.Kind == "ac") return System.Text.RegularExpressions.Regex.Replace((LOAD.GetValueOrDefault(it.LoadType) ?? LOAD["general"]).Bmk, @"\d+$", "") + it.Num;
        if (it.Kind == "dc") return (DCT.GetValueOrDefault(it.DcType) ?? DCT["dcGeneric"]).Bmk + it.Num;
        return "-G" + it.Num;
    }
    public static string IconOf(Item it) => it.Kind == "ac" ? (LOAD.GetValueOrDefault(it.LoadType) ?? LOAD["general"]).Sym : it.Kind == "dc" ? (DCT.GetValueOrDefault(it.DcType) ?? DCT["dcGeneric"]).Sym : "pv";

    public Item MakeItem(string kind, string type)
    {
        int num = ++PRJ.Seq;
        var it = ItemDefaults(kind, type);
        it.Id = Ids.NewIid(); it.Num = num; it.Kind = kind; it.Type = type; it.X = 0; it.Y = 0;
        it.Name = LabelOf(it);
        return it;
    }

    /// <summary>Normalizace parametrů po změně projektu (napájení, kategorie, výrobce).</summary>
    public void NormItem(Item it)
    {
        var al = Allowed;
        if (it.Kind == "ac")
        {
            if (!LOAD.ContainsKey(it.LoadType)) it.LoadType = "general";
            if (!al.Contains(it.Network)) { it.Network = PickNet(NET.TryGetValue(it.Network, out var nn) ? nn.Ph : 1); it.SelBr = it.SelRcd = it.SelCab = ""; }
            if (!LOAD[it.LoadType].Chars.Contains(it.TripChar)) it.TripChar = LOAD[it.LoadType].Def;
            if (it.RcdDemand == "rcbo" && !(it.Prot == "mcb" && NET[it.Network].Ph == 1)) it.RcdDemand = "30mA";
            if (!PROT.ContainsKey(it.Prot)) it.Prot = "mcb";
            if (!FAM.ContainsKey(it.CableFamily)) it.CableFamily = "CYKY";
            if (!HUM.ContainsKey(it.Humidity)) it.Humidity = "normal";
            if (it.DcKind != "auto" && !Engine.DC_KIND.ContainsKey(it.DcKind)) it.DcKind = "auto";
        }
        if (it.Kind == "dc" && !DCT.ContainsKey(it.DcType)) it.DcType = "dcGeneric";
        if (it.Kind == "pv" && !al.Contains(it.AcNet)) it.AcNet = PickNet(NET.TryGetValue(it.AcNet, out var pn) ? pn.Ph : 3);
        if (!Engine.METHODS.Any(m => m.Key == it.InstallMethod)) it.InstallMethod = "C";
        if (it.Ins != "PVC" && it.Ins != "XLPE") it.Ins = "PVC";
        if (it.Mat != "Cu" && it.Mat != "Al") it.Mat = "Cu";
        if (NET[PRJ.Supply].Ph != 3 && it.Phase != "auto") it.Phase = "auto";
        var my = Layout.MinY(this, PageOf(it)); if (it.Y < my) it.Y = my;
    }

    public string FixMfr(string m, string prot) { var l = DB.MfrsFor(prot); return l.Contains(m) ? m : (l.FirstOrDefault() ?? m); }

    public Item AcS(Item it)
    {
        var s = it.Clone();
        s.CEarth = PRJ.Earth; s.CRa = PRJ.Ra; s.CCategory = PRJ.Category; s.CMfrMode = PRJ.MfrMode; s.CManufacturer = FixMfr(PRJ.Manufacturer, it.Prot);
        return s;
    }
    static NetDef NX(Item s) => NetFor(s.Network, s.CEarth);
    public NetDef SupNet() => NetFor(PRJ.Supply, PRJ.Earth);

    /* ================= jištění: jistič / pojistka ================= */
    Holder? HolderFor(Dev f, NetDef n)
    {
        if (f.Sys == "C")
        {
            string want = n.Ph == 1 ? (n.N ? "1N" : "1") : (n.N ? "3N" : "3"), ser = f.Ser.Replace("PV", "OPVP");
            var h = DB.FuseHolder.FirstOrDefault(x => x.Ser == ser && x.P == want) ?? DB.FuseHolder.FirstOrDefault(x => x.Ser == ser && x.P == (n.Ph == 1 ? "1" : "3"));
            return h != null ? new Holder { D = h, M = h.M, S = h.Ser, Code = h.Code, Ord = h.Ord, P = h.P, Ver = h.Ver, Q = 1, Pr = DB.HolderPrice(h) } : null;
        }
        return new Holder { Generic = true, M = f.M, S = f.Ser, Code = $"spodek {f.Size}", Ord = "", P = n.Ph == 1 ? "1" : "3", Q = n.Ph, Pr = Pr.None, Note = "pojistkový spodek, kroužek, kalibrační vložka a hlavice" };
    }
    public List<Dev> ProtCands(Item s)
    {
        var n = NX(s); var L = LOAD[s.LoadType];
        if (s.Prot == "mcb") return DB.Mcb.Where(x => x.Dc == null && x.P == n.P && L.Chars.Contains(x.Ch)).OrderBy(a => a.M, StringComparer.Ordinal).ThenBy(a => a.Ch, StringComparer.Ordinal).ThenBy(a => a.In).ThenBy(a => a.Icn).ToList();
        var sys = s.Prot == "fuseD" ? "D" : "C";
        return DB.Fuse.Where(x => x.Sys == sys).OrderBy(a => a.M, StringComparer.Ordinal).ThenBy(a => a.Ser, StringComparer.Ordinal).ThenBy(a => a.In).ToList();
    }
    ProtDev? AsProt(Item s, Dev? x)
    {
        if (x == null) return null; var n = NX(s);
        if (s.Prot == "mcb") return new ProtDev { D = x, Kind = "mcb", Pr = DB.McbPrice(x), Pool = new() { x } };
        return new ProtDev { D = x, Kind = "fuse", Holder = HolderFor(x, n), Q = n.Ph, Pr = DB.FusePrice(x), Pool = new() { x } };
    }
    static readonly string[] FRANK = { "PV10", "PV14", "PV22", "NEOZED D01", "NEOZED D02", "DIAZED DII", "DIAZED DIII" };
    ProtDev? PickProt(Item s, string m, double ib)
    {
        var n = NX(s); var L = LOAD[s.LoadType];
        if (s.Prot == "mcb")
        {
            double minIcn = Math.Max(s.Ik, s.CCategory == "industrial" ? 10 : 6);
            var c = DB.Mcb.Where(x => x.M == m && x.Dc == null && x.Ch == s.TripChar && x.P == n.P).ToList(); if (c.Count == 0) return null;
            double need = ib; if (IstOf(L) > 0) need = Math.Max(ib, IstOf(L) * ib / Engine.MAGLO[s.TripChar] + 1e-9);
            var ok = c.Where(x => x.Icn >= minIcn).ToList();
            var pool = ok.Count > 0 ? ok : c.Where(x => x.Icn == c.Max(y => y.Icn)).ToList();
            var sorted = pool.Where(x => x.In >= need).OrderBy(a => a.In).ThenBy(a => DB.McbPrice(a).Vat ?? 1e9).ToList();
            if (sorted.Count == 0) { var b = pool.OrderByDescending(a => a.In).First(); return new ProtDev { D = b, Kind = "mcb", Out = true, Pr = DB.McbPrice(b), Pool = new() }; }
            var ins = sorted.Select(x => x.In).Distinct().ToList();
            return new ProtDev { D = sorted[0], Kind = "mcb", Pr = DB.McbPrice(sorted[0]), NextIn = ins.Count > 1 ? ins[1] : null, Pool = sorted };
        }
        var sys = s.Prot == "fuseD" ? "D" : "C";
        int Rank(Dev x) => Array.IndexOf(FRANK, x.Ser);
        var list = DB.Fuse.Where(x => x.M == m && x.Sys == sys).ToList(); if (list.Count == 0) return null;
        double need2 = IstOf(L) > 0 ? 2 * ib : ib;
        var sorted2 = list.Where(x => x.In >= need2 && x.Icn >= s.Ik && (sys == "D" || HolderFor(x, n) != null)).OrderBy(a => a.In).ThenBy(Rank).ToList();
        if (sorted2.Count == 0) { var b = list.OrderByDescending(a => a.In).First(); var pd = AsProt(s, b)!; pd.Out = true; pd.Pool = new(); return pd; }
        var r = AsProt(s, sorted2[0])!; var ins2 = sorted2.Select(x => x.In).Distinct().ToList();
        r.NextIn = ins2.Count > 1 ? ins2[1] : null; r.Pool = sorted2; return r;
    }
    static IaInfo ProtIa(string kind, string ch, double In)
    {
        if (kind == "mcb") return new IaInfo { Ia = Engine.MAG.GetValueOrDefault(ch, 10) * In, T = 0.1, Est = false };
        double t = In <= 32 ? 0.4 : 5; var (ia, est) = Fuse.Ia(In, t);
        return new IaInfo { Ia = ia, T = t, Est = est };
    }
    static double ProtIeff(string kind, double In) => kind == "fuse" ? In * Fuse.K2(In) / 1.45 : In;

    /* ================= AC ================= */
    public RcdReq RcdReqOf(Item s)
    {
        var L = LOAD[s.LoadType]; var why = new List<string>();
        if (L.Rcd == "all") why.Add("zásuvky / EV do 32 A (411.3.3)");
        if (L.Rcd == "dom" && s.CCategory == "domestic") why.Add("svítidla v domácnosti (411.3.4)");
        if ((HUM.GetValueOrDefault(s.Humidity) ?? HUM["normal"]).Rcd) why.Add("zvýšená vlhkost / koupelna");
        var ea = NX(s).Earth;
        if (ea == "TT") why.Add("soustava TT – samočinné odpojení zajišťuje RCD (411.5)");
        var mode = s.RcdDemand; if (why.Count > 0 && mode == "no") mode = "30mA";
        bool forbid = ea == "TN-C"; if (forbid) mode = "no";
        if (mode == "rcbo" && s.Prot != "mcb") mode = "30mA";
        var dk = s.DcKind == "auto" || !Engine.DC_KIND.ContainsKey(s.DcKind) ? L.DcK : s.DcKind;
        var t = Engine.DC_KIND[dk].Rcd; if (t == "A+RDC-DD") t = "A";
        if (t == "B" && NX(s).Ph == 1 && dk != "smooth") t = "F";
        return new RcdReq { Mode = mode, Why = why, T = t, Must = why.Count > 0, Dk = dk, Forbid = forbid, Earth = ea };
    }
    public List<Dev> RcdCands(Item s)
    {
        var n = NX(s);
        return DB.Rcd.Where(x => (x.Kind == "RCCB" && (x.P == n.Rp || (n.Rp == "2" && x.P == "4" && x.T == "B"))) || (x.Kind == "RCBO" && s.Prot == "mcb" && n.Ph == 1))
            .OrderBy(a => a.M, StringComparer.Ordinal).ThenBy(a => a.Kind, StringComparer.Ordinal).ThenBy(a => Tr(a.T)).ThenBy(a => a.In).ToList();
    }
    RcdSel PickRcd(Item s, string m, ProtDev? br, RcdReq req)
    {
        var n = NX(s);
        if (req.Forbid) return new RcdSel { Kind = "none", Note = "V soustavě TN-C nelze použít proudový chránič (ČSN 33 2000-4-41, 411.4.5) – PEN neprochází RCD. Rozdělte PEN na PE + N (TN-C-S)." };
        if (req.Mode == "no" || br == null) return new RcdSel { Kind = "none" };
        if (req.Mode == "rcbo" && n.Ph == 1 && br.Kind == "mcb")
        {
            var r = DB.Rcd.Where(x => x.M == m && x.Kind == "RCBO" && x.Ch == br.Ch && x.In >= br.In && Tr(x.T) >= Tr(req.T)).OrderBy(a => a.In).ThenBy(a => Tr(a.T)).FirstOrDefault();
            if (r != null) return new RcdSel { Kind = "RCBO", D = r, Pr = DB.RcdPrice(r), Replaces = true, Note = $"RCBO nahrazuje jistič, Icn {J(r.Icn)} kA." };
        }
        var types = req.T == "A" ? new[] { "A", "F", "B" } : req.T == "F" ? new[] { "F", "B" } : new[] { "B" };
        var mlist = s.CMfrMode == "fixed" && s.Prot == "mcb" ? new List<string> { m } : new List<string> { m }.Concat(DB.RcdMfrs.Where(x => x != m)).ToList();
        foreach (var mm in mlist)
        {
            var r = DB.Rcd.Where(x => x.M == mm && x.Kind == "RCCB" && x.In >= br.In && types.Contains(x.T) && (x.P == n.Rp || (x.T == "B" && x.P == "4")))
                .OrderBy(a => Array.IndexOf(types, a.T)).ThenBy(a => a.P != n.Rp ? 1 : 0).ThenBy(a => a.In).ThenBy(a => DB.RcdPrice(a).Vat ?? 1e9).FirstOrDefault();
            if (r != null)
            {
                var notes = new[] { r.T != req.T ? $"Typ {r.T} pokrývá požadavky typu {req.T}." : "", r.P != n.Rp ? "4pólový RCCB typ B v 1f obvodu – zapojení L/N dle návodu výrobce." : "", !n.N && r.P == "4" ? "4pólový RCCB v síti bez N – zapojit dle návodu výrobce." : "", r.Ver == "klíč" ? "Kód sestaven z objednacího klíče – ověřte." : "" };
                return new RcdSel { Kind = "RCCB", D = r, Pr = DB.RcdPrice(r), Note = string.Join(" ", notes.Where(x => x != "")) };
            }
        }
        return new RcdSel { Kind = "missing", Note = $"RCCB {n.Rp}P typ {req.T} ≥ {J(br.In)} A není v databázi – doplňte z katalogu." };
    }
    public CondInput AcBase(Item s, double ib, double In)
    {
        var n = NX(s);
        return new CondInput
        {
            Method = s.InstallMethod, Loaded = n.Ld, Temp = s.Temp, Grouping = s.Grouping, In = In, Ib = ib, L = s.Length, U = n.U, Ph = n.Ph, Cos = s.Cosphi, MaxDrop = s.MaxDrop,
            MinS = Math.Max(LOAD[s.LoadType].MinS, n.Pen ? 10 : 0), Zs0 = n.Pe && n.Earth != "TT" ? s.Zs0 : null, U0 = n.U0, Ulim = n.Earth == "IT" ? (n.N ? n.U0 : n.U) / 2 : n.U0,
        };
    }
    AcR? AcEval(Item s, string m, double ib, RcdReq req, bool ov)
    {
        var n = NX(s); var fam = FAM[s.CableFamily];
        ProtDev? br = null; bool upB = false;
        if (ov && s.SelBr != "") { br = AsProt(s, ProtCands(s).FirstOrDefault(x => x.Code == s.SelBr)); if (br != null) { br.Manual = true; m = br.M; } }
        if (br == null)
        {
            br = PickProt(s, m, ib); if (br == null) return null;
            if (s.UpBreaker && br.NextIn != null)
            {
                var nb = br.Pool.FirstOrDefault(x => x.In == br.NextIn);
                if (nb != null) { var np = AsProt(s, nb)!; np.Pool = br.Pool; np.BaseIn = br.In; br = np; upB = true; }
            }
        }
        RcdSel rc;
        if (req.Forbid) rc = PickRcd(s, m, br, req);
        else if (ov && s.SelRcd == "none") rc = new RcdSel { Kind = "none", Manual = true };
        else if (ov && s.SelRcd != "")
        {
            var x = RcdCands(s).FirstOrDefault(y => y.Code == s.SelRcd);
            rc = x != null ? new RcdSel { Kind = x.Kind, D = x, Pr = DB.RcdPrice(x), Manual = true, Replaces = x.Kind == "RCBO" } : PickRcd(s, m, br, req);
        }
        else rc = PickRcd(s, m, br, req);
        bool hasR = rc.Kind == "RCCB" || rc.Kind == "RCBO";
        string pKind = rc.Replaces ? "mcb" : br.Kind, pCh = rc.Replaces ? rc.Ch : br.Ch;
        double In = rc.Replaces ? rc.In : br.In, icn = rc.Replaces ? rc.Icn : br.Icn;
        var ia = ProtIa(pKind, pCh, In); double Ieff = ProtIeff(pKind, In);
        var bas = AcBase(s, ib, Ieff); bas.Ia = n.Pe ? ia.Ia : null; bas.Ins = fam.Ins; bas.Mat = "Cu";
        var c = Engine.Conductor(bas);
        if (hasR && c.Idx < 0) c.Idx = c.Rows.FindIndex(r => r.OkMin && r.Izk >= Ieff && r.Du <= s.MaxDrop);
        CondRow? cs = null;
        if (ov && s.SelCab != "")
        {
            var row = c.Rows.FirstOrDefault(r => Inv(r.S) == s.SelCab);
            if (row != null) { cs = row.Clone(); cs.Up = false; cs.Base = c.Idx >= 0 ? c.Rows[c.Idx] : row; cs.Manual = true; }
        }
        cs ??= Engine.Pick(c, s.UpCable) ?? WithBase(c.Rows[^1]);
        var crow = DB.Cables.FirstOrDefault(x => x.Fam == s.CableFamily && x.Fmt == n.Fmt && x.S == cs.S) ?? new Dev { Name = $"{s.CableFamily} {n.Fmt}{Sz(cs.S)}", Fam = s.CableFamily, Fmt = n.Fmt, S = cs.S };
        var cab = new CabSel { R = cs, Row = crow, Pr = DB.CablePrice(crow) };
        bool? d = cs.Disc; bool ground = !(s.InstallMethod == "D1" && !fam.Ground);
        bool typeOk = !hasR || Tr(rc.T) >= Tr(req.T);
        bool ttOk = n.Earth != "TT" || (hasR && s.CRa * 0.03 <= 50);
        bool pass = !br.Out && ib <= In && Ieff <= cab.Izk && cab.Du <= s.MaxDrop && icn >= s.Ik && rc.Kind != "missing" && cs.OkMin && (d != false || hasR) && ground && !(req.Must && !hasR) && typeOk && ttOk;
        // ceny
        var prs = new List<Pr>();
        if (!rc.Replaces)
        {
            if (br.Kind == "mcb") prs.Add(br.Pr);
            else { prs.Add(br.Pr.Mul(br.Q)); if (br.Holder != null) prs.Add(br.Holder.Pr.Mul(br.Holder.Q)); }
        }
        if (hasR) prs.Add(rc.Pr);
        prs.Add(cab.Pr.Mul(s.Length));
        var tp = Pr.Sum(prs.ToArray());
        return new AcR { M = m, Br = br, Rc = rc, Cab = cab, Icn = icn, D = d, TtOk = ttOk, Pass = pass, Total = tp.Vat, Pst = tp.St, UpB = upB, C = c, Ground = ground, Ia = ia, In = In, Ieff = Ieff, HasR = hasR, TypeOk = typeOk };
        static CondRow WithBase(CondRow r) { var x = r.Clone(); x.Base = r; return x; }
    }
    public AcCompute ComputeAc(Item s)
    {
        var n = NX(s); var L = LOAD[s.LoadType];
        double ib;
        if (s.CurrentMode == "manual") ib = Math.Max(s.IbManual, 0);
        else
        {
            double P = Math.Max(s.Power, 0) * 1e3, c = Math.Min(Math.Max(s.Cosphi, .1), 1), eta = L.Motor ? Math.Min(Math.Max(s.Eta, .5), 1) : 1;
            ib = n.Ph == 3 ? P / (Math.Sqrt(3) * n.U * c * eta) : P / (n.U * c * eta);
        }
        var req = RcdReqOf(s);
        var names = s.CMfrMode == "fixed" ? new List<string> { s.CManufacturer } : DB.MfrsFor(s.Prot);
        var rows = names.Select(m => AcEval(s, m, ib, req, false)).Where(x => x != null).Select(x => x!)
            .OrderByDescending(a => a.Pass ? 1 : 0).ThenBy(a => a.Total == null ? 1 : 0).ThenBy(a => a.Total ?? 0).ToList();
        var r = rows.FirstOrDefault();
        if (s.SelBr != "" || s.SelRcd != "" || s.SelCab != "")
        {
            var o = AcEval(s, rows.FirstOrDefault()?.M ?? names.FirstOrDefault() ?? "", ib, req, true);
            if (o != null) { o.Manual = true; r = o; }
        }
        return new AcCompute { Ib = ib, Req = req, Rows = rows, R = r, N = n, L = L };
    }
    static string PDevCh(AcR r) => r.Rc.Replaces ? r.Rc.Ch : r.Br.Ch;

    /* ================= DC ================= */
    public DcCompute ComputeDc(Item s)
    {
        var R = new DcCompute();
        R.Ib = s.CurrentMode == "manual" ? Math.Max(s.IbManual, 0) : Math.Max(s.Power, 0) / Math.Max(s.U, 1);
        R.Elm = s.DcProt == "elm";
        R.Poles = R.Elm ? (s.U >= 18 && s.U <= 30 ? "1" : null) : s.U <= 220 ? "1" : s.U <= 440 ? "2" : null;
        R.All = R.Poles == null ? new() : R.Elm ? DB.Elm.Where(x => x.Kind == "ELM").OrderBy(a => a.In).ToList()
            : DB.Mcb.Where(x => x.Dc != null && x.P == R.Poles).OrderBy(a => a.Ch, StringComparer.Ordinal).ThenBy(a => a.In).ToList();
        var cand = R.All.Where(x => (R.Elm || x.Ch == s.TripChar) && x.In >= R.Ib).ToList();
        R.Br = cand.FirstOrDefault();
        if (s.SelBr != "") { var x = R.All.FirstOrDefault(y => y.Code == s.SelBr); if (x != null) { R.Br = x; R.Manual = true; } }
        if (R.Br != null && !R.Manual && s.UpBreaker) { var cur = R.Br; var nb = cand.FirstOrDefault(x => x.In > cur.In); if (nb != null) { R.BaseIn = cur.In; R.Br = nb; R.UpB = true; } }
        R.In = R.Br != null ? R.Br.In : R.Ib * 1.25;
        R.Base = new CondInput { Method = s.InstallMethod, Loaded = 2, Temp = s.Temp, Grouping = s.Grouping, In = R.In, Ib = R.Ib, L = s.Length, U = s.U, Ph = "dc", MaxDrop = s.MaxDrop, MinS = 0, Ins = s.Ins, Mat = s.Mat };
        R.C = Engine.Conductor(R.Base);
        if (s.SelCab != "") { var row = R.C.Rows.FirstOrDefault(r => Inv(r.S) == s.SelCab); if (row != null) { R.Cs = row.Clone(); R.Cs.Up = false; R.Cs.Base = R.C.Idx >= 0 ? R.C.Rows[R.C.Idx] : row; R.Cs.Manual = true; } }
        R.Cs ??= Engine.Pick(R.C, s.UpCable);
        R.Ok = R.Br != null && R.Cs != null && R.Ib <= R.In && R.In <= R.Cs.Izk && R.Cs.Du <= s.MaxDrop && (R.Elm || R.Br.Icn >= s.Ik);
        R.Pr = R.Br != null ? (R.Elm ? DB.PlainPrice(R.Br) : DB.McbPrice(R.Br)) : null;
        R.CabName = R.Cs != null ? $"{(s.Mat == "Cu" ? (s.Ins == "PVC" ? "CYKY-O" : "1-CXKH-R-O") : "AYKY-O")} 2×{Sz(R.Cs.S)}" : "—";
        return R;
    }

    /* ================= vložení artiklu z datového portálu ke spotřebiči ================= */
    /// <summary>Přiřadí artikl spotřebiči jako ruční volbu. Vrací null, nebo důvod, proč to nejde.</summary>
    public string? AssignPart(Item it, PortalEntry e)
    {
        var d = e.D;
        if (it.Kind == "ac" || it.Kind == "pv")
        {
            if (it.Kind == "pv" && e.List != "cab") return "U FV elektrárny lze ručně zvolit jen stringový kabel; jistič a chránič AC vývodu se navrhují automaticky.";
            var s = it.Kind == "ac" ? AcS(it) : null;
            switch (e.List)
            {
                case "mcb":
                    if (d.Dc != null) return "DC jistič nelze použít v AC obvodu.";
                    var n = NetFor(it.Network, PRJ.Earth);
                    if (d.P != n.P) return $"Obvod potřebuje jistič {n.P}P, artikl je {d.P}P.";
                    if (!LOAD[it.LoadType].Chars.Contains(d.Ch)) return $"Pro druh spotřebiče jsou přípustné charakteristiky {string.Join(", ", LOAD[it.LoadType].Chars)}.";
                    it.Prot = "mcb"; it.TripChar = d.Ch; it.SelBr = d.Code; it.SelRcd = it.SelRcd == "" ? "" : it.SelRcd; return null;
                case "fuse":
                    it.Prot = d.Sys == "C" ? "fuseC" : "fuseD"; it.SelBr = d.Code; return null;
                case "rcd":
                    if (RcdCands(AcS(it)).All(x => x.Code != d.Code))
                    {
                        if (d.Kind == "RCBO") it.Prot = "mcb";
                        if (RcdCands(AcS(it)).All(x => x.Code != d.Code)) return "Chránič neodpovídá počtu pólů nebo druhu obvodu.";
                    }
                    it.SelRcd = d.Code; return null;
                case "cab":
                    if (it.Kind == "pv")
                    {
                        if (d.Fam != "PV") return "Pro string FV je třeba solární kabel H1Z2Z2-K.";
                        it.SelCab = Inv(d.S); return null;
                    }
                    if (!FAM.ContainsKey(d.Fam)) return "Tento kabel nelze použít pro AC obvod.";
                    var fmt = NetFor(it.Network, PRJ.Earth).Fmt;
                    if (d.Fmt != fmt) return $"Obvod potřebuje kabel {fmt}, artikl je {d.Fmt}.";
                    it.CableFamily = d.Fam; it.SelCab = Inv(d.S); return null;
            }
            return "Tento druh artiklu se spotřebiči nepřiřazuje – vložte jej do projektu jako doplňkový artikl.";
        }
        if (it.Kind == "dc")
        {
            switch (e.List)
            {
                case "mcb":
                    if (d.Dc == null) return "Pro DC obvod je třeba DC jistič.";
                    it.DcProt = "mcb"; it.TripChar = d.Ch is "B" or "C" ? d.Ch : it.TripChar; it.SelBr = d.Code; return null;
                case "elm":
                    if (d.Kind != "ELM") return "Napájecí modul se přidává automaticky ke DC přípojnici.";
                    if (it.U < 18 || it.U > 30) return "Elektronický jistič maxGUARD je pro 24 V DC.";
                    it.DcProt = "elm"; it.SelBr = d.Code; return null;
                case "cab":
                    if (d.Fam is not ("CYKY" or "CXKH") || !d.Fmt.StartsWith("2")) return "Pro DC obvod je třeba dvoužilový kabel CYKY nebo 1-CXKH-R.";
                    it.Mat = "Cu"; it.Ins = d.Fam == "CYKY" ? "PVC" : "XLPE"; it.SelCab = Inv(d.S); return null;
            }
            return "Tento druh artiklu se DC spotřebiči nepřiřazuje – vložte jej do projektu jako doplňkový artikl.";
        }
        return "Artikl nelze přiřadit.";
    }

    /* ================= vyhodnocení spotřebičů ================= */
    static BomLine Bl(string bmk, string desc, string? m, string code, string? ord, double q, string unit, Pr? pr, string? ver = "") =>
        new() { Bmk = bmk, Desc = desc, M = string.IsNullOrEmpty(m) ? "—" : m!, Code = code, Ord = !string.IsNullOrEmpty(ord) && ord != code ? ord! : "", Q = q, Unit = unit, Pr = pr ?? Pr.None, Ver = ver ?? "" };
    static string CabMfr(string fam) => fam == "OLFLEX" ? "LAPP" : "—";
    static (int err, int warn) Cnt(List<Msg> C) => (C.Count(x => x.Cls == "bad"), C.Count(x => x.Cls == "warn"));

    List<BomLine> AcBomLines(AcR r, Item s, int num)
    {
        var L = new List<BomLine>(); var br = r.Br; var rc = r.Rc; var cab = r.Cab;
        if (!rc.Replaces)
        {
            if (br.Kind == "mcb") L.Add(Bl($"-F{num}", $"Jistič {br.Ch}{J(br.In)} {br.P}P, {J(br.Icn)} kA ({br.Ser})", br.M, br.Code, br.Ord, 1, "ks", br.Pr, br.Ver));
            else
            {
                L.Add(Bl($"-F{num}", $"Pojistková vložka gG {J(br.In)} A, {br.Size}", br.M, br.Code, br.Ord, br.Q, "ks", br.Pr, br.Ver));
                if (br.Holder != null) L.Add(br.Holder.Generic
                    ? Bl($"-F{num}", $"Pojistkový spodek {br.Size} komplet ({br.Holder.Note})", br.M, $"{br.Ser} – spodek {br.Size}", "", br.Holder.Q, "ks", br.Holder.Pr, "obecné")
                    : Bl($"-F{num}", $"Pojistkový odpínač {br.Holder.S} {br.Holder.P}P", br.Holder.M, br.Holder.Code, br.Holder.Ord, 1, "ks", br.Holder.Pr, br.Holder.Ver));
            }
        }
        if (r.HasR) L.Add(Bl(rc.Replaces ? $"-F{num}" : $"-Q{num}", rc.Kind == "RCBO" ? $"Chránič s nadproud. ochranou {rc.Ch}{J(rc.In)}, 30 mA, typ {rc.T}" : $"Proudový chránič {rc.P}P {J(rc.In)} A, 30 mA, typ {rc.T}", rc.M, rc.Code, rc.Ord, 1, "ks", rc.Pr, rc.Ver));
        L.Add(Bl($"-W{num}", $"Kabel {cab.Name}", CabMfr(cab.Row.Fam), cab.Name, cab.Row.Art, s.Length, "m", cab.Pr));
        return L;
    }
    /* ================= řadové svorky Weidmüller (A2C, PUSH IN) ================= */
    static List<string> AcConds(NetDef n)
    {
        var c = new List<string> { "L1" }; if (n.Ph == 3) { c.Add("L2"); c.Add("L3"); }
        if (n.Pen) c.Add("PEN"); else { if (n.N) c.Add("N"); if (n.Pe) c.Add("PE"); }
        return c;
    }
    public Dev? TerminalFor(string cond, double S)
    {
        string kind = cond is "PE" or "PEN" ? "PE" : cond == "N" ? "BL" : "FT";
        return DB.Terminal.Where(x => x.Kind == kind && x.S >= S - 1e-9).OrderBy(x => x.S).FirstOrDefault()
            ?? (kind == "BL" ? DB.Terminal.Where(x => x.Kind == "FT" && x.S >= S - 1e-9).OrderBy(x => x.S).FirstOrDefault() : null);
    }
    /// <summary>Svorky jedné větve na svorkovnici rozvaděče (-X1 AC, -X2 DC) podle vodičů a průřezu kabelu.</summary>
    public List<BomLine> TermLines(string strip, IEnumerable<string> conds, double S)
    {
        var L = new List<BomLine>(); if (PRJ.Terminals != "weidmuller" || S <= 0) return L;
        foreach (var g in conds.GroupBy(c => c))
        {
            var t = TerminalFor(g.Key, S); int q = g.Count();
            if (t == null) { L.Add(Bl(strip, $"Řadová svorka ≥ {Sz(S)} mm² (doplňte z katalogu)", "—", $"svorka {Sz(S)} mm²", "", q, "ks", Pr.None, "obecné")); continue; }
            string what = t.Kind == "PE" ? (g.Key == "PEN" ? "ochranná PE (pro PEN, označte modře)" : "ochranná PE") : t.Kind == "BL" ? "průchozí modrá (N)" : g.Key == "N" ? "průchozí (N – označte modře)" : "průchozí";
            L.Add(Bl(strip, $"Řadová svorka {what} {t.Size} mm², PUSH IN", t.M, t.Code, t.Ord, q, "ks", DB.PlainPrice(t), t.Ver));
        }
        return L;
    }

    static ShortInfo AcShort(AcR? r)
    {
        if (r == null) return new ShortInfo();
        var br = r.Br; var rc = r.Rc;
        return new ShortInfo
        {
            Prot = rc.Replaces ? $"RCBO {rc.Ch}{J(rc.In)}" : br.Kind == "fuse" ? $"{J(br.In)} A gG ×{br.Q}" : $"{br.Ch}{J(br.In)} {br.P}P",
            Rcd = r.HasR ? (rc.Replaces ? $"RCBO typ {rc.T}" : $"{J(rc.In)} A typ {rc.T}") : "—",
            Cab = r.Cab.Name, Du = r.Cab.Du,
        };
    }
    static string Ist(double v) => F(v, 0);
    static PRow SrcRow(Pr? p) => p?.Src != null ? new PRow("Zdroj ceny", p.Src.Src + (p.Basis != null ? $" (dle {p.Basis})" : ""), "link", p.Src.Url) : new PRow("Zdroj ceny", "—", "small");

    static void Groups(Override ov, IEnumerable<Dev> list, Func<Dev, string> group, Func<Dev, string> text)
    {
        foreach (var x in list) ov.Opts.Add(new OptItem(x.Code, text(x), group(x)));
    }

    EvalResult EvalAc(Item it)
    {
        var s = AcS(it); int num = it.Num;
        var X = ComputeAc(s); double ib = X.Ib; var n = X.N; var L = X.L; var req = X.Req; var r = X.R;
        double P = (n.Ph == 3 ? Math.Sqrt(3) * n.U : n.U) * ib * Math.Min(Math.Max(s.Cosphi, .1), 1) / 1e3;
        var E = new EvalResult { Kind = "ac", It = it, S = s, Ib = ib, P = P, N = n, L = L, Req = req, Rows = X.Rows, R = r, Ph = n.Ph };
        if (r == null)
        {
            var m = M("bad", "Návrh nelze provést", $"Výrobce {s.CManufacturer} nemá v databázi {(s.Prot == "mcb" ? $"jistič {n.P}P s charakteristikou {s.TripChar}" : "zvolený typ pojistek")}.");
            E.Pass = false; E.Msgs = new() { m }; E.Err = 1; E.Kpis = new() { new Kv("Proud Ib", $"{F(ib)} A") }; E.Error = m.P;
            return E;
        }
        var br = r.Br; var rc = r.Rc; var cab = r.Cab; bool isF = br.Kind == "fuse";
        E.MfrManual = r.Manual;
        E.Mfr = r.Manual ? "Ruční volba – výsledky platí pro vybrané přístroje" : s.CMfrMode == "fixed" ? $"Jen výrobce {r.M}" : $"Automaticky nejlevnější vyhovující: {r.M}";
        var K = E.Kpis;
        K.Add(new("Proud Ib", $"{F(ib)} A", s.CurrentMode == "manual" ? "zadáno" : $"P {F(s.Power, 1)} kW"));
        K.Add(new("Jištění", rc.Replaces ? $"RCBO {rc.Ch}{J(rc.In)}" : isF ? $"{J(br.In)} A gG" : $"{br.Ch}{J(br.In)} {br.P}P", $"{J(r.Icn)} kA{(r.UpB ? " · +1" : "")}", true));
        K.Add(new("Kabel", $"{Sz(cab.S)} mm²", cab.Name + (cab.Up ? " · +1" : ""), true));
        K.Add(new("Úbytek ΔU", $"{F(cab.Du)} %", $"limit {F(s.MaxDrop, 1)} %"));
        if (n.Pe && n.Earth != "TT") K.Add(new("Zs / Ik1", $"{F(cab.Zs, 3)} Ω", $"{F(cab.Ik1, 0)} A"));
        K.Add(new("Cena s DPH", Czk(r.Total), r.Pst == "ověřeno" ? "ověřené" : r.Pst == "odhad" ? "obsahuje odhad" : "neúplná"));
        E.Meters.Add(new("Vytížení jištění Ib / In", ib, r.In, $"{F(ib / r.In * 100, 0)} %"));
        E.Meters.Add(new(isF ? "Využití kabelu 1,6·In / 1,45·Iz" : "Využití kabelu In / Iz,kor", r.Ieff, cab.Izk, $"{F(r.Ieff / cab.Izk * 100, 0)} %"));
        E.Meters.Add(new("Úbytek ΔU / limit", cab.Du, s.MaxDrop, $"{F(cab.Du / s.MaxDrop * 100, 0)} %"));
        // navržené přístroje
        var cands = ProtCands(s);
        Override BrOv() { var o = new Override { Key = "selBr", Val = s.SelBr }; Groups(o, cands, x => $"{x.M} {x.Ser}", x => s.Prot == "mcb" ? $"{x.Code} · {x.Ch}{J(x.In)} · {J(x.Icn)} kA" : $"{x.Code} · {J(x.In)} A · {x.Size}"); return o; }
        if (!rc.Replaces)
        {
            if (!isF)
            {
                var b = new DevBlock { Bmk = $"-F{num}", Fn = $"Jistič · {br.M} {br.Ser}", Pr = br.Pr, Its = { br.D }, Ov = BrOv(), LiveCode = br.M == "Schrack Technik" ? br.Code : null };
                b.Rows.Add(new("Typové číslo", br.Code));
                b.Rows.Add(new("Obj. číslo", !string.IsNullOrEmpty(br.Ord) && br.Ord != br.Code ? br.Ord : br.Ver == "klíč" ? "dle obj. klíče – ověřte" : (string.IsNullOrEmpty(br.Ord) ? "—" : br.Ord)));
                b.Rows.Add(new("Parametry", $"{br.P}P · {J(br.In)} A · char. {br.Ch}"));
                b.Rows.Add(new("Vyp. schopnost Icn", $"{J(br.Icn)} kA"));
                if (r.UpB) b.Rows.Add(new("Předimenzováno", $"z {J(br.BaseIn)} A"));
                b.Rows.Add(SrcRow(br.Pr));
                E.Reco.Add(b);
            }
            else
            {
                var b = new DevBlock { Bmk = $"-F{num}", Fn = $"Pojistky gG · {br.M} {br.Ser}", Pr = Pr.Sum(br.Pr.Mul(br.Q), br.Holder != null ? br.Holder.Pr.Mul(br.Holder.Q) : Pr.None), Ov = BrOv() };
                b.Its.Add(br.D); if (br.Holder is { Generic: false, D: not null }) b.Its.Add(br.Holder.D);
                b.Rows.Add(new("Pojistková vložka", $"{br.Code} ×{br.Q}"));
                b.Rows.Add(new("Obj. číslo", string.IsNullOrEmpty(br.Ord) ? "dle ceníku výrobce" : br.Ord));
                b.Rows.Add(new("Velikost", br.Size));
                b.Rows.Add(new("Charakteristika", $"gG · I2 = {F(Fuse.K2(br.In), 1)}·In"));
                b.Rows.Add(br.Holder != null ? new(br.Holder.Generic ? "Spodek" : "Odpínač", br.Holder.Generic ? br.Holder.Note : $"{br.Holder.Code} ({br.Holder.Ord})") : new("Spodek", "chybí", "bad"));
                b.Rows.Add(new("Vyp. schopnost", $"≥ {J(br.Icn)} kA (dle datasheetu)"));
                if (r.UpB) b.Rows.Add(new("Předimenzováno", $"z {J(br.BaseIn)} A"));
                E.Reco.Add(b);
            }
        }
        var rcOv = new Override { Key = "selRcd", Val = s.SelRcd, AutoLabel = "Automaticky (dle norem)" };
        rcOv.Opts.Add(new OptItem("none", "Bez proudového chrániče"));
        Groups(rcOv, RcdCands(s), x => $"{x.M} {x.Ser}", x => $"{x.Code} · {x.Kind} {(x.Kind == "RCBO" ? x.Ch : "")}{J(x.In)} A · typ {x.T}");
        if (r.HasR)
        {
            var b = new DevBlock { Bmk = rc.Replaces ? $"-F{num}" : $"-Q{num}", Fn = $"{rc.Kind} · {rc.M} {rc.Ser}", Pr = rc.Pr, Its = { rc.D! }, Ov = rcOv };
            b.Rows.Add(new("Typové číslo", rc.Code));
            b.Rows.Add(new("Parametry", $"{rc.P}P · {(rc.Kind == "RCBO" ? rc.Ch : "")}{J(rc.In)} A · IΔn 30 mA"));
            b.Rows.Add(r.TypeOk ? new("Typ", rc.T) : new("Typ", $"{rc.T} – požadován {req.T}", "bad"));
            if (rc.Note != "") b.Rows.Add(new("Poznámka", rc.Note, "small"));
            b.Rows.Add(SrcRow(rc.Pr));
            E.Reco.Add(b);
        }
        else
        {
            var b = new DevBlock { Bmk = $"-Q{num}", Fn = "Proudový chránič", Ov = rcOv };
            b.Rows.Add(rc.Kind == "missing" ? new("Stav", "není v databázi", "bad") : req.Must ? new("Stav", "povinný – nezvolen", "bad") : new("Stav", "nepožaduje se", "small"));
            if (rc.Note != "") b.Rows.Add(new("Poznámka", rc.Note, "small"));
            E.Reco.Add(b);
        }
        {
            var famL = FAM[s.CableFamily].Label;
            var cabOv = new Override { Key = "selCab", Val = s.SelCab };
            foreach (var x in r.C.Rows) cabOv.Opts.Add(new OptItem(Inv(x.S), $"{s.CableFamily} {n.Fmt}{Sz(x.S)} · Iz,kor {F(x.Izk, 1)} A · ΔU {F(x.Du)} %", $"{famL} {n.Fmt}"));
            var b = new DevBlock { Bmk = $"-W{num}", Fn = $"Kabel · {famL}", Pr = cab.Pr.Mul(s.Length), Its = { cab.Row }, Ov = cabOv };
            b.Rows.Add(new("Typ", cab.Name));
            b.Rows.Add(new("Iz → Iz,kor", $"{F(cab.Iz, 1)} → {F(cab.Izk, 1)} A"));
            b.Rows.Add(new("Uložení", Engine.MethodLabel(s.InstallMethod), "small"));
            b.Rows.Add(new("Délka", $"{F(s.Length, 0)} m · {Czk(cab.Pr.Vat)}/m"));
            if (cab.Up && cab.R.Base != null) b.Rows.Add(new("Předimenzováno", $"z {Sz(cab.R.Base.S)} mm²"));
            E.Reco.Add(b);
        }
        var nb = AcBase(s, ib, r.Ieff); nb.Ia = n.Pe ? r.Ia.Ia : null;
        nb.FuseNote = isF && !rc.Replaces ? $"pojistky gG: vodič dimenzován na In·{F(Fuse.K2(br.In), 1)}/1,45 = {F(r.Ieff, 1)} A" : "";
        E.Norm = NormTableOf(nb, n.Fmt, s.CCategory, s.UpCable);
        var dk = Engine.DC_KIND[req.Dk];
        E.DcInfo.Add(M(req.T == "B" ? "warn" : "info", $"Očekávaná DC složka: {dk.Label}", dk.Note, "ČSN EN 61008-1"));
        E.DcInfo.Add(M("info", $"Požadovaný typ RCD: {dk.Rcd}", req.Dk == "smooth" ? "Hladký DC reziduální proud může „zaslepit“ RCD typu A/F. Typ B nesmí být za chráničem typu A/F." : req.Dk == "ev" ? "Ověřte v datasheetu wallboxu, zda obsahuje RDC-DD (detekce 6 mA DC)." : $"Hladká DC složka nepřekročí mez typu {req.T}.", req.Dk == "ev" ? "IEC 62955" : "ČSN EN 62423"));
        E.DcNote = "Typy: AC – jen sinusový; A – pulzující DC + hladký do 6 mA; F – smíšené frekvence, hladký do 10 mA; B – hladký DC (ČSN EN 61008-1, ČSN EN 62423, IEC 62955).";
        // kontroly
        var C = E.Msgs; var d = r.D;
        if (r.Manual) C.Add(M(r.Pass ? "info" : "warn", "Ruční volba přístrojů", r.Pass ? "Vybrané přístroje splňují všechny kontroly." : "Vybrané přístroje nesplňují některou kontrolu – viz níže."));
        C.Add(M(ib <= r.In && !br.Out ? "ok" : "bad", "Ib ≤ In", $"{F(ib)} A ≤ {J(r.In)} A{(br.Out ? " – mimo rozsah řady" : "")}", "ČSN 33 2000-4-43, 433.1"));
        if (isF && !rc.Replaces) C.Add(M(r.Ieff <= cab.Izk ? "ok" : "bad", "I2 ≤ 1,45·Iz (pojistka gG)", $"I2 = {F(Fuse.K2(br.In), 1)}·{J(br.In)} = {F(Fuse.K2(br.In) * br.In, 1)} A ≤ 1,45·{F(cab.Izk, 1)} = {F(1.45 * cab.Izk, 1)} A", "ČSN EN 60269-1, tab. 2"));
        else C.Add(M(r.In <= cab.Izk ? "ok" : "bad", "In ≤ Iz,kor", $"{J(r.In)} A ≤ {F(cab.Izk, 1)} A (kθ {F(r.C.Kt)}, kS {F(r.C.Ks)}); I2 ≤ 1,45·Iz splněno pro MCB", "ČSN 33 2000-4-43"));
        C.Add(M(cab.Du <= s.MaxDrop ? "ok" : "bad", "Úbytek napětí", $"{F(cab.Du)} % ≤ {F(s.MaxDrop, 1)} % (ρ = 0,0225 Ω·mm²/m)", "ČSN 33 2000-5-52, 525"));
        C.Add(M(r.Icn >= s.Ik ? "ok" : "bad", "Vypínací schopnost", $"{(isF && !rc.Replaces ? "Pojistka" : "Icn")} {J(r.Icn)} kA ≥ Ik {F(s.Ik, 1)} kA{(r.Icn < s.Ik ? " – nutné předjištění (back-up)" : "")}", "ČSN 33 2000-4-43, 434.5"));
        C.Add(M("info", $"Soustava {n.Earth}", EARTH[n.Earth].Label, "ČSN 33 2000-1 ed. 2, 312.2"));
        string tStr = r.Ia.T >= 5 ? "5" : r.Ia.T == .4 ? "0,4" : "0,1";
        if (n.Earth == "TT")
        {
            double ra = s.CRa;
            C.Add(M(!r.HasR ? "bad" : r.TtOk ? "ok" : "bad", "Samočinné odpojení (TT)", r.HasR ? $"RA·IΔn = {F(ra, 0)}·0,03 = {F(ra * .03, 1)} V ≤ 50 V; koncový obvod ≤ 32 A: t ≤ 0,2 s – RCD při 5·IΔn vypíná do 40 ms" : "V soustavě TT musí být obvod chráněn proudovým chráničem.", "ČSN 33 2000-4-41, 411.5.3, tab. 41.1"));
        }
        else if (n.Earth == "IT")
        {
            C.Add(M("warn", "Hlídač izolace (IMD)", "První porucha se nevypíná – musí být signalizována hlídačem izolace (ČSN EN 61557-8) a odstraněna co nejdříve.", "ČSN 33 2000-4-41, 411.6.3"));
            C.Add(M(d == true ? (r.Ia.Est ? "warn" : "ok") : r.HasR ? "warn" : "bad", "Odpojení při 2. poruše (IT)", $"Zs·Ia = {F(cab.Zs, 3)}·{F(r.Ia.Ia, 0)} = {F(cab.Zs * r.Ia.Ia, 0)} V ≤ {(n.N ? "U0/2" : "U/2")} = {F(n.N ? n.U0 / 2 : n.U / 2, 0)} V (neživé části propojeny PE){(d != true && r.HasR ? " – zajištěno RCD" : "")}", "ČSN 33 2000-4-41, 411.6.4 b)"));
        }
        else
        {
            if (n.Pen) C.Add(M(cab.S >= 10 ? "ok" : "bad", "Vodič PEN", $"{Sz(cab.S)} mm² ≥ 10 mm² Cu – PEN jen v pevném uložení, značení zelenožlutá + modrá na koncích", "ČSN 33 2000-5-54, 543.4"));
            if (n.Earth == "TN-C" && req.Must) C.Add(M("bad", "RCD v TN-C", "Obvod vyžaduje proudový chránič, ten ale v TN-C nelze použít – rozdělte PEN v rozvaděči (TN-C-S).", "ČSN 33 2000-4-41, 411.4.5"));
            C.Add(M(d == true ? (r.Ia.Est ? "warn" : "ok") : r.HasR ? "warn" : "bad", "Samočinné odpojení", $"Zs·Ia = {F(cab.Zs, 3)}·{F(r.Ia.Ia, 0)} = {F(cab.Zs * r.Ia.Ia, 0)} V ≤ U0 {J(n.U0)} V (t ≤ {tStr} s{(r.Ia.Est ? "; Ia gG odhadem z bran IEC 60269-1 – ověřte v charakteristice výrobce" : "")}){(d != true && r.HasR ? " – zajištěno RCD" : "")}", "ČSN 33 2000-4-41, tab. 41.1"));
        }
        C.Add(M(cab.R.OkMin ? "ok" : "bad", "Minimální průřez", $"{Sz(cab.S)} mm² ≥ {Sz(L.MinS)} mm²", "ČSN 33 2130 ed. 3"));
        C.Add(M(req.Must && !r.HasR ? "bad" : rc.Kind == "missing" ? "bad" : !r.TypeOk ? "bad" : req.Mode == "no" && !r.HasR ? "info" : "ok",
            $"Proudový chránič – {(req.Must ? "povinný" : req.Mode == "no" ? "nepovinný" : "zvolený")}",
            req.Must && !r.HasR ? (req.Forbid ? "Chránič je povinný, ale v TN-C jej nelze použít." : "Chránič je povinný – ruční volba „bez chrániče“ nevyhovuje.") : !r.TypeOk ? $"Zvolen typ {rc.T}, požadován typ {req.T}." : req.Mode == "no" && !r.HasR ? "Lze doplnit volitelně." : $"30 mA typ {(r.HasR ? rc.T : req.T)}{(req.Why.Count > 0 ? " – " + string.Join(", ", req.Why) : "")}",
            "ČSN 33 2000-4-41, 411.3.3"));
        if (IstOf(L) > 0)
        {
            double k = IstOf(L); string nm = L.Motor ? "Rozběh motoru" : "Záběrový proud", ex = L.Motor ? "Doporučen motorový spouštěč." : "Ověřte záběrový proud v datasheetu výrobce.";
            if (isF && !rc.Replaces) C.Add(M("warn", $"{nm} (gG)", $"Zvolena gG ≥ 2·Ib (orientační). Pro motory jsou vhodné pojistky aM nebo motorový spouštěč – ověřte v charakteristice při záběrovém proudu ~{J(k)}·Ib = {F(k * ib, 0)} A.", "ČSN EN 60947-4-1"));
            else
            {
                double lo = Engine.MAGLO.GetValueOrDefault(PDevCh(r), 5);
                bool okk = k * ib < lo * r.In;
                C.Add(M(okk ? "ok" : "warn", nm, $"{J(k)}·Ib = {F(k * ib, 0)} A {(okk ? "<" : "≥")} {J(lo)}·In = {J(lo * r.In)} A (dolní mez okamžité spouště). {ex}", "ČSN EN 60898-1"));
            }
        }
        if (!r.Ground) C.Add(M("bad", "Vhodnost kabelu", "ÖLFLEX CLASSIC 100 není určen do země – použijte CYKY nebo CXKH.", "výrobce"));
        else C.Add(M("info", "Prostředí", (HUM.GetValueOrDefault(s.Humidity) ?? HUM["normal"]).Ip, "ČSN EN 60529"));
        if (br.Ver == "klíč" || (rc.Ver == "klíč" && r.HasR)) C.Add(M("info", "Ověření kódů", "Některý kód je sestaven z objednacího klíče výrobce – před objednáním ověřte v katalogu.", ""));
        var cmpRows = r.Manual ? new List<AcR> { r }.Concat(X.Rows).ToList() : X.Rows;
        foreach (var x in cmpRows) E.Cmp.Add(new CmpRow { M = x.M, Manual = x.Manual, Prot = x.Rc.Replaces ? "—" : x.Br.Code, Icn = x.Icn, Rcd = !x.HasR ? "—" : x.Rc.Code, RcdMissing = !x.HasR && x.Rc.Kind == "missing", Cab = x.Cab.Name, Total = x.Total, Pst = x.Pst, Pass = x.Pass, Chosen = x == r });
        E.Pass = r.Pass; (E.Err, E.Warn) = Cnt(C);
        E.Bom = AcBomLines(r, s, num); E.Bom.AddRange(TermLines("-X1", AcConds(n), cab.S)); E.Short = AcShort(r); E.Total = r.Total;
        return E;
    }

    /// <summary>Tabulka „vodič dle norem“.</summary>
    public static NormTable NormTableOf(CondInput b, string fmtStr, string cat, bool upOn)
    {
        var T = new NormTable();
        foreach (var t in Engine.NormTypes(fmtStr, cat))
        {
            if (t.Type.StartsWith("H05VV-F") && b.In > 16) continue;
            var ci = b.Clone(); ci.Ins = t.Ins; ci.Mat = t.Mat;
            var c = Engine.Conductor(ci); var p = Engine.Pick(c, false); var u = Engine.Pick(c, true);
            if (p == null) { T.Rows.Add(new NormRow { Type = t.Type.Replace("S", "?"), MatIns = $"{t.Mat}/{t.Ins}", Info = t.Std, Bad = true }); continue; }
            if (t.Type.StartsWith("H05VV-F") && p.S > 2.5) continue;
            T.Rows.Add(new NormRow
            {
                Type = ReplaceFirst(t.Type, "S", Sz(p.S)), MatIns = $"{t.Mat} / {t.Ins}", S = $"{Sz(p.S)} mm²", Izk = $"{F(p.Izk, 1)} A", Du = $"{F(p.Du)} %",
                Up = u != null && u.Up ? $"{Sz(u.S)} mm² · {F(u.Du)} %" : "—", UpBold = upOn, Info = $"{t.Cls} · {t.Std} · {t.Use}",
            });
        }
        T.Note = $"Iz dle ČSN 33 2000-5-52 ed. 2 příl. B (IEC 60364-5-52), uložení {b.Method}, {b.Loaded} zatížené vodiče, kθ a kS dle tab. B.52.14–B.52.19{(b.FuseNote != "" ? "; " + b.FuseNote : "")}. Hliník: Iz orientačně {F(Engine.AL_FACTOR * 100, 0)} % hodnoty Cu, min. 16 mm² – ověřte v tab. B.52 pro Al. Třída vodičů dle ČSN EN 60228.";
        return T;
        static string ReplaceFirst(string s, string a, string b) { int i = s.IndexOf(a, StringComparison.Ordinal); return i < 0 ? s : s[..i] + b + s[(i + a.Length)..]; }
    }

    EvalResult EvalDc(Item it)
    {
        var s = it; int num = it.Num; var R = ComputeDc(s); double ib = R.Ib; var br = R.Br; var cs = R.Cs; double In = R.In;
        var E = new EvalResult { Kind = "dc", It = it, S = s, Ib = ib, P = ib * s.U / 1e3, Dc = R, Ph = 0 };
        E.Kpis.Add(new("Proud I", $"{F(ib)} A", s.CurrentMode == "manual" ? "zadáno" : $"P {F(s.Power, 0)} W / {J(s.U)} V"));
        if (R.Elm) E.Kpis.Add(new("Elektronický jistič", br != null ? br.Code : "—", br != null ? $"{J(br.In)} A · 24 V DC · maxGUARD{(R.UpB ? " · +1" : "")}" : "mimo rozsah", true));
        else E.Kpis.Add(new("DC jistič", br != null ? $"{br.Ch}{J(br.In)} {br.P}P" : "—", br != null ? $"DC {J(br.Dc)} V · {J(br.Icn)} kA{(R.UpB ? " · +1" : "")}" : "mimo rozsah", true));
        E.Kpis.Add(new("Vodič", cs != null ? $"{Sz(cs.S)} mm²" : "—", $"{R.CabName}{(cs != null && cs.Up ? " · +1" : "")}", true));
        E.Kpis.Add(new("Úbytek ΔU", cs != null ? $"{F(cs.Du)} %" : "—", cs != null ? $"{F(cs.Du * s.U / 100)} V" : ""));
        E.Kpis.Add(new("Ztráty ve vedení", cs != null ? $"{F(ib * ib * 2 * s.Length * Engine.RHO[s.Mat] / cs.S, 1)} W" : "—", "P = I²·R"));
        if (cs != null)
        {
            E.Meters.Add(new("Vytížení jističe", ib, In, $"{F(ib / In * 100, 0)} %"));
            E.Meters.Add(new("Využití vodiče In / Iz,kor", In, cs.Izk, $"{F(In / cs.Izk * 100, 0)} %"));
            E.Meters.Add(new("Úbytek / limit", cs.Du, s.MaxDrop, $"{F(cs.Du / s.MaxDrop * 100, 0)} %"));
        }
        var brOv = new Override { Key = "selBr", Val = s.SelBr };
        if (R.Elm) Groups(brOv, R.All, x => $"{x.M} {x.Ser}", x => $"{x.Code} · {J(x.In)} A · 24 V DC");
        else Groups(brOv, R.All, x => $"{x.M} {x.Ser} {x.P}P", x => $"{x.Code} · {x.Ch}{J(x.In)} · DC {J(x.Dc)} V");
        var cabOv = new Override { Key = "selCab", Val = s.SelCab };
        foreach (var x in R.C.Rows) cabOv.Opts.Add(new OptItem(Inv(x.S), $"2×{Sz(x.S)} mm² · Iz,kor {F(x.Izk, 1)} A · ΔU {F(x.Du)} %", $"{s.Mat}/{s.Ins} 2 žíly"));
        Dev? cabRow = cs != null ? (DB.Cables.FirstOrDefault(x => x.Fam == (s.Ins == "PVC" ? "CYKY" : "CXKH") && x.Fmt.StartsWith("2") && x.S == cs.S) ?? new Dev { Name = R.CabName, Fam = s.Mat == "Cu" ? (s.Ins == "PVC" ? "CYKY" : "CXKH") : "AYKY", Fmt = "2X", S = cs.S }) : null;
        var cabPr = cabRow != null ? DB.CablePrice(cabRow) : Pr.None;
        if (br != null && R.Elm)
        {
            var b = new DevBlock { Bmk = $"-F{num}", Fn = $"Elektronický jistič · {br.M} {br.Ser}", Pr = R.Pr, Its = { br }, Ov = brOv };
            b.Rows.Add(new("Typové číslo", br.Code)); b.Rows.Add(new("Obj. číslo", br.Ord));
            b.Rows.Add(new("Jmenovitý proud", $"{J(br.In)} A")); b.Rows.Add(new("Napětí", "24 V DC (napájení 18…30 V DC)"));
            if (R.UpB) b.Rows.Add(new("Předimenzováno", $"z {J(R.BaseIn)} A"));
            b.Rows.Add(new("Poznámka", "modul systému maxGUARD; napájecí modul AMG FIM-0 je v kusovníku DC přípojnice – skladbu systému ověřte v katalogu výrobce", "small"));
            E.Reco.Add(b);
        }
        else if (br != null)
        {
            var b = new DevBlock { Bmk = $"-F{num}", Fn = $"DC jistič · {br.M} {br.Ser}", Pr = R.Pr, Its = { br }, Ov = brOv };
            b.Rows.Add(new("Typové číslo", br.Code)); b.Rows.Add(new("Obj. číslo", string.IsNullOrEmpty(br.Ord) ? "—" : br.Ord));
            b.Rows.Add(new("Parametry", $"{br.P}P · {J(br.In)} A · char. {br.Ch}")); b.Rows.Add(new("DC napětí / Icn", $"{J(br.Dc)} V DC · {J(br.Icn)} kA"));
            if (R.UpB) b.Rows.Add(new("Předimenzováno", $"z {J(R.BaseIn)} A"));
            b.Rows.Add(new("Poznámka", "polarizovaný přístroj – dodržte polaritu", "small"));
            E.Reco.Add(b);
        }
        else
        {
            var b = new DevBlock { Bmk = $"-F{num}", Fn = R.Elm ? "Elektronický jistič" : "DC jistič", Ov = R.Poles != null ? brOv : null };
            if (R.Elm) b.Rows.Add(new("Stav", R.Poles == null ? $"Elektronické jističe maxGUARD jsou pro 24 V DC (napájení 18…30 V); obvod má {J(s.U)} V DC – zvolte DC jistič." : $"Pro {F(ib)} A není elektronický jistič maxGUARD (max. 18 A) – zvolte DC jistič.", "small"));
            else b.Rows.Add(new("Stav", R.Poles != null ? $"Pro {F(ib)} A není jistič LTN-UC (max. 63 A)." : $"{J(s.U)} V DC překračuje 440 V (LTN-UC 2P) – použijte DC odpojovač s pojistkami gPV/gR nebo DC jistič vyššího napětí.", "small"));
            E.Reco.Add(b);
        }
        if (cs != null)
        {
            var b = new DevBlock { Bmk = $"-W{num}", Fn = "Vodič", Pr = cabPr.Mul(s.Length), Ov = cabOv };
            b.Rows.Add(new("Typ", R.CabName)); b.Rows.Add(new("Alternativa", "2× H07V-K (třída 5) v trubce", "small"));
            b.Rows.Add(new("Iz → Iz,kor", $"{F(cs.Iz, 1)} → {F(cs.Izk, 1)} A")); b.Rows.Add(new("Uložení", Engine.MethodLabel(s.InstallMethod), "small"));
            if (cs.Up && cs.Base != null) b.Rows.Add(new("Předimenzováno", $"z {Sz(cs.Base.S)} mm²"));
            E.Reco.Add(b);
        }
        var C = E.Msgs;
        if (R.Manual || (cs != null && cs.Manual)) C.Add(M(R.Ok ? "info" : "warn", "Ruční volba přístrojů", R.Ok ? "Vybrané přístroje vyhovují." : "Vybrané přístroje nesplňují některou kontrolu."));
        if (R.Elm)
        {
            C.Add(M(br != null ? "ok" : "bad", "Elektronický jistič (maxGUARD)", br != null ? $"{br.Code}: {J(br.In)} A, 24 V DC; napájení 18…30 V DC – obvod {J(s.U)} V DC" : "Pro tento obvod není vhodný modul maxGUARD (24 V DC, max. 18 A).", "datový list výrobce"));
            C.Add(M("info", "Vypnutí zkratu", "Elektronický jistič vypíná řízeně podle proudu; zdroj musí dodat proud potřebný k vypnutí a vypínací schopnost se neposuzuje jako u jističe – ověřte v datovém listu.", "datový list výrobce"));
        }
        else C.Add(M(br != null ? ((br.Dc ?? 0) >= s.U && br.Icn >= s.Ik ? "ok" : "bad") : "bad", "DC napětí a vypínací schopnost", br != null ? $"{br.Ser} {br.P}P: DC {J(br.Dc)} V {((br.Dc ?? 0) >= s.U ? "≥" : "<")} {J(s.U)} V, Icn {J(br.Icn)} kA {(br.Icn >= s.Ik ? "≥" : "<")} {F(s.Ik, 1)} kA" : "Není vhodný DC jistič v databázi.", "ČSN EN 60898-2"));
        if (br != null) C.Add(M(ib <= In ? "ok" : "bad", "Ib ≤ In", $"{F(ib)} A ≤ {J(In)} A", "ČSN 33 2000-4-43"));
        if (cs != null)
        {
            C.Add(M(In <= cs.Izk ? "ok" : "bad", "In ≤ Iz,kor", $"{F(In, 1)} A ≤ {F(cs.Izk, 1)} A", "ČSN 33 2000-4-43"));
            C.Add(M(cs.Du <= s.MaxDrop ? "ok" : "bad", "Úbytek napětí DC", $"ΔU = 2·I·L·ρ/(S·U) = {F(cs.Du)} % ≤ {F(s.MaxDrop, 1)} %", "ČSN 33 2000-5-52, 525"));
        }
        else C.Add(M("bad", "Vodič", "Žádný průřez do 120 mm² nevyhovuje.", "ČSN 33 2000-5-52"));
        if (!R.Elm) C.Add(M("info", "Polarita a oblouk", "DC oblouk nemá průchod nulou – jen přístroje s DC jmenovitými hodnotami; LTN-UC je polarizovaný.", "ČSN EN 60898-2"));
        if (s.U <= 60) C.Add(M("info", "SELV / PELV", "Do 60 V DC lze řešit jako SELV/PELV při bezpečném zdroji.", "ČSN 33 2000-4-41, 414"));
        if (br != null) E.Bom.Add(R.Elm ? Bl($"-F{num}", $"Elektronický jistič {J(br.In)} A, 24 V DC (maxGUARD)", br.M, br.Code, br.Ord, 1, "ks", R.Pr, br.Ver)
            : Bl($"-F{num}", $"DC jistič {br.Ch}{J(br.In)} {br.P}P, {J(br.Dc)} V DC", br.M, br.Code, br.Ord, 1, "ks", R.Pr, br.Ver));
        if (cs != null) E.Bom.Add(Bl($"-W{num}", $"Kabel {R.CabName}", "—", R.CabName, "", s.Length, "m", cabPr));
        if (cs != null) E.Bom.AddRange(TermLines("-X2", new[] { "L+", "L−" }, cs.S));
        E.Pass = R.Ok; (E.Err, E.Warn) = Cnt(C);
        E.Norm = NormTableOf(R.Base, "2X", "industrial", s.UpCable);
        E.Short = new ShortInfo { Prot = br == null ? "—" : R.Elm ? $"{br.Code}" : $"{br.Ch}{J(br.In)} {br.P}P DC", Rcd = "—", Cab = R.CabName, Du = cs?.Du };
        E.Total = Pr.Sum(E.Bom.Select(l => l.Pr.Mul(l.Q)).ToArray()).Vat;
        return E;
    }

    public Item PvAcSide(Item s)
    {
        var a = DefAcDomestic();
        a.CCategory = PRJ.Category; a.Network = s.AcNet; a.LoadType = "general"; a.CurrentMode = "calc"; a.Power = s.Pac; a.Cosphi = 1; a.Length = s.AcLen; a.InstallMethod = "C";
        a.RcdDemand = s.InvIso == "none" ? "no" : "30mA"; a.DcKind = s.InvIso == "noiso" ? "smooth" : "pulse"; a.CMfrMode = PRJ.MfrMode; a.CManufacturer = FixMfr(PRJ.Manufacturer, "mcb");
        a.TripChar = "B"; a.UpCable = s.UpCable; a.Ik = s.Ik; a.Zs0 = PRJ.Zs0; a.CEarth = PRJ.Earth; a.CRa = PRJ.Ra; a.Prot = "mcb"; a.Phase = s.Phase;
        return a;
    }

    EvalResult EvalPv(Item it)
    {
        var s = it; int num = it.Num;
        double minS = double.TryParse(s.MinS, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var ms) ? ms : 4;
        var r = Engine.Pv(new PvInput { Pmax = s.Pmax, Voc = s.Voc, Isc = s.Isc, Vmp = s.Vmp, Imp = s.Imp, BetaVoc = s.BetaVoc, Irm = s.Irm, Ns = s.Ns, Np = s.Np, Tmin = s.Tmin, Tcell = s.Tcell, Tamb = s.Tamb, L = s.Lstr, Lmain = s.Lmain, MaxDrop = s.MaxDrop, MinS = minS, Grouping = s.Grouping });
        bool okVoc = r.VocMax <= Math.Min(Math.Min(s.UdcMax, s.Umod), 1500), okMin = r.VmpMin >= s.MpptMin, okMax = r.VmpMax <= s.MpptMax, okI = r.IArr <= s.IdcMax;
        int ci = Math.Min(r.Ci + (s.UpCable ? 1 : 0), r.Cab.Count - 1); bool manual = false;
        if (s.SelCab != "") { int j = r.Cab.FindIndex(x => Inv(x.S) == s.SelCab); if (j >= 0) { ci = j; manual = true; } }
        var cab = r.Cab[ci]; bool cabOk = cab.Izk >= r.ReqI && cab.Du <= s.MaxDrop && cab.S >= minS;
        bool dcOk = okVoc && okMin && okMax && okI && cabOk && (!r.FuseNeeded || r.Fuse != null);
        var acSide = PvAcSide(s);
        var ac = ComputeAc(acSide); var ar = ac.R;
        var E = new EvalResult { Kind = "pv", It = it, S = s, Pv = r, PvCab = cab, Ci = ci, AcSide = acSide, Ac = ac, Ar = ar, Ib = ac.Ib, P = s.Pac, Ph = NetOf(s.AcNet).Ph, N = NetFor(s.AcNet, PRJ.Earth) };
        E.Kpis.Add(new("Výkon pole", $"{F(r.Pdc / 1000)} kWp", $"{J(s.Ns)}×{J(s.Np)} · DC/AC {F(r.Pdc / 1000 / Math.Max(s.Pac, .1))}"));
        E.Kpis.Add(new("Voc,max", $"{F(r.VocMax, 0)} V", $"při {J(s.Tmin)} °C", true));
        E.Kpis.Add(new("Vmp min–max", $"{F(r.VmpMin, 0)}–{F(r.VmpMax, 0)} V", $"MPPT {J(s.MpptMin)}–{J(s.MpptMax)}"));
        E.Kpis.Add(new("Proud stringu", $"{F(r.IscStr)} A", "1,25·Isc"));
        E.Kpis.Add(new("Stringový kabel", $"{Sz(cab.S)} mm²", $"H1Z2Z2-K{(ci > r.Ci ? " · +1" : "")}", true));
        if (ar != null) E.Kpis.Add(new("AC vývod", $"{ar.Br.Ch}{J(ar.Br.In)} {ar.Br.P}P", $"{ar.Cab.Name} · Ib {F(ac.Ib, 1)} A", true));
        E.Meters.Add(new("Voc,max / Udc,max", r.VocMax, s.UdcMax, $"{F(r.VocMax / s.UdcMax * 100, 0)} %"));
        E.Meters.Add(new("Proud pole / max. vstup", r.IArr, s.IdcMax, $"{F(r.IArr / s.IdcMax * 100, 0)} %"));
        E.Meters.Add(new("Úbytek DC / limit", cab.Du, s.MaxDrop, $"{F(cab.Du, 2)} %"));
        var C = E.Msgs;
        if (manual) C.Add(M(cabOk ? "info" : "warn", "Ruční volba kabelu", cabOk ? "Zvolený průřez vyhovuje." : "Zvolený průřez nevyhovuje."));
        C.Add(M(okVoc ? "ok" : "bad", "Maximální napětí stringu", $"Voc,max = {J(s.Ns)}·{F(s.Voc)}·(1 + {F(s.BetaVoc)}/100·({J(s.Tmin)} − 25)) = {F(r.VocMax, 0)} V ≤ {J(Math.Min(s.UdcMax, s.Umod))} V", "IEC 62548, 7.2"));
        C.Add(M(okMin ? "ok" : "warn", "MPPT – minimum", $"Vmp při {J(s.Tcell)} °C = {F(r.VmpMin, 0)} V ≥ {J(s.MpptMin)} V", "datasheet střídače"));
        C.Add(M(okMax ? "ok" : "warn", "MPPT – maximum", $"Vmp při {J(s.Tmin)} °C = {F(r.VmpMax, 0)} V ≤ {J(s.MpptMax)} V", "datasheet střídače"));
        C.Add(M(okI ? "ok" : "bad", "Proud do MPPT", $"{J(s.Np)} × 1,25·Isc = {F(r.IArr)} A ≤ {J(s.IdcMax)} A", "datasheet střídače"));
        C.Add(M(r.FuseNeeded ? (r.Fuse != null ? "warn" : "bad") : "ok", "Stringové pojistky", r.FuseNeeded ? (r.Fuse != null ? $"Nutné: (Np−1)·1,25·Isc = {F((s.Np - 1) * r.IscStr, 1)} A > IRM {J(s.Irm)} A → gPV {J(r.Fuse)} A" : "Nutné, ale žádná velikost gPV nesplní 1,5·Isc ≤ In ≤ min(2,4·Isc; IRM).") : $"Nevyžadují se (Np = {J(s.Np)})", "ČSN 33 2000-7-712, IEC 62548"));
        C.Add(M(cab.Izk >= r.ReqI ? "ok" : "bad", "Zatížitelnost H1Z2Z2-K", $"Iz,kor = {F(cab.Izk, 1)} A (kθ {F(r.Kta)}) ≥ {F(r.ReqI, 1)} A", "ČSN EN 50618, tab. A.3"));
        C.Add(M(cab.Du <= s.MaxDrop ? "ok" : "warn", "Úbytek na stringu", $"{F(cab.Du, 2)} % ≤ {F(s.MaxDrop, 1)} % (Imp, 2·L)", "doporučení ≤ 1 %"));
        C.Add(ar != null ? M(ar.Pass ? "ok" : "bad", "AC vývod střídače", ar.Pass ? $"{ar.Br.Code} · {ar.Cab.Name} · ΔU {F(ar.Cab.Du)} % – jistič, RCD i kabel vyhovují." : "Některá kontrola AC vývodu nevyhovuje (Ib/In, Iz, ΔU, Icn nebo RCD).", "ČSN 33 2000-4-43") : M("bad", "AC vývod střídače", "AC vývod nelze navrhnout."));
        C.Add(M("info", "RCD a DC složka", s.InvIso == "noiso" ? "Střídač může dodávat hladký DC poruchový proud → RCD typ B." : s.InvIso == "iso" ? "Výrobce deklaruje, že střídač nedodává hladký DC → postačí typ A." : "RCD není vyžadován – ověřte deklaraci výrobce střídače.", "ČSN 33 2000-7-712, 712.531.3.101"));
        Dev? PvRow(double S) => DB.Cables.FirstOrDefault(x => x.Fam == "PV" && x.S == S);
        var cabOv = new Override { Key = "selCab", Val = s.SelCab };
        foreach (var x in r.Cab) cabOv.Opts.Add(new OptItem(Inv(x.S), $"1×{Sz(x.S)} mm² · Iz,kor {F(x.Izk, 1)} A · ΔU {F(x.Du, 2)} %", "H1Z2Z2-K 1×S"));
        var strPr = PvRow(cab.S) is Dev pr0 ? DB.CablePrice(pr0) : Pr.None; double ul = Math.Ceiling(r.VocMax / 100) * 100;
        {
            var b = new DevBlock { Bmk = $"-W{num}.1", Fn = "Stringový kabel", Pr = strPr.Mul(2 * s.Lstr * s.Np), Ov = cabOv };
            if (PvRow(cab.S) is Dev pr1) b.Its.Add(pr1);
            b.Rows.Add(new("Typ", $"H1Z2Z2-K 1×{Sz(cab.S)}")); b.Rows.Add(new("Norma", "ČSN EN 50618, 1,5 kV DC, 120 °C, třída 5", "small"));
            b.Rows.Add(new("Iz (60 °C) → Iz,kor", $"{J(cab.Iz)} → {F(cab.Izk, 1)} A")); b.Rows.Add(new("Délka", $"{J(s.Np)} × 2 × {J(s.Lstr)} m = {F(2 * s.Lstr * s.Np, 0)} m"));
            if (ci > r.Ci) b.Rows.Add(new("Předimenzováno", $"z {Sz(r.Cab[r.Ci].S)} mm²"));
            E.Reco.Add(b);
        }
        PvCab? mm = null;
        if (r.Main != null)
        {
            int mi = Math.Min(r.Mi + (s.UpCable ? 1 : 0), r.Main.Count - 1); mm = r.Main[mi];
            var b = new DevBlock { Bmk = $"-W{num}.2", Fn = "Hlavní DC kabel" };
            b.Rows.Add(new("Typ", $"H1Z2Z2-K 1×{Sz(mm.S)}")); b.Rows.Add(new("I / Iz,kor", $"{F(r.IArr, 1)} / {F(mm.Izk, 1)} A")); b.Rows.Add(new("ΔU", $"{F(mm.Du, 2)} %")); b.Rows.Add(new("Délka", $"2 × {J(s.Lmain)} m"));
            E.Reco.Add(b);
        }
        E.Mm = mm;
        {
            var b = new DevBlock { Bmk = $"-F{num}.1", Fn = "Stringové pojistky gPV" };
            b.Rows.Add(r.FuseNeeded ? (r.Fuse != null ? new PRow("Volba", $"gPV {J(r.Fuse)} A, 10×38, ≥ {J(ul)} V DC") : new PRow("Volba", "nelze zvolit", "bad")) : new PRow("Volba", "nevyžadují se", "small"));
            if (r.FuseNeeded) b.Rows.Add(new("Počet", $"+ i − pól, {J(s.Np * 2)} ks"));
            E.Reco.Add(b);
        }
        E.Reco.Add(new DevBlock { Bmk = $"-Q{num}.1", Fn = "DC odpojovač", Rows = { new("Napětí / proud", $"≥ {J(ul)} V DC · ≥ {J(Math.Ceiling(r.IArr))} A"), new("Kategorie", "DC-PV2 (ČSN EN 60947-3)") } });
        E.Reco.Add(new DevBlock { Bmk = $"-F{num}.2", Fn = "Přepěťová ochrana DC", Rows = { new("Typ", $"SPD T2, Ucpv ≥ {J(Math.Ceiling(r.VocMax / 50) * 50)} V"), new("Norma", "ČSN EN 61643-31; T1+T2 při hromosvodu bez dostatečné vzdálenosti (ČSN EN 62305-3)", "small") } });
        if (ar != null)
        {
            E.Reco.Add(new DevBlock { Bmk = $"-F{num}", Fn = $"Jistič AC · {ar.Br.M} {ar.Br.Ser}", Pr = ar.Br.Pr, Its = { ar.Br.D }, Rows = { new("Typové číslo", ar.Br.Code), new("Parametry", $"{ar.Br.P}P · {ar.Br.Ch}{J(ar.Br.In)} · Ib {F(ac.Ib, 1)} A") } });
            if (ar.HasR)
            {
                var b = new DevBlock { Bmk = $"-Q{num}", Fn = $"RCD · {ar.Rc.M}", Pr = ar.Rc.Pr, Its = { ar.Rc.D! }, Rows = { new("Typové číslo", ar.Rc.Code), new("Parametry", $"{J(ar.Rc.In)} A · 30 mA · typ {ar.Rc.T}") } };
                if (ar.Rc.Note != "") b.Rows.Add(new("Poznámka", ar.Rc.Note, "small"));
                E.Reco.Add(b);
            }
            else if (ar.Rc.Kind == "missing") E.Reco.Add(new DevBlock { Bmk = $"-Q{num}", Fn = "RCD", Rows = { new("Stav", $"typ {ac.Req.T} není v databázi", "bad") } });
            E.Reco.Add(new DevBlock { Bmk = $"-W{num}", Fn = "AC kabel", Pr = ar.Cab.Pr.Mul(s.AcLen), Its = { ar.Cab.Row }, Rows = { new("Typ", ar.Cab.Name), new("Iz,kor / ΔU", $"{F(ar.Cab.Izk, 1)} A · {F(ar.Cab.Du)} %"), new("Délka", $"{J(s.AcLen)} m") } });
        }
        var bom = E.Bom;
        bom.Add(Bl($"-G{num}", $"FV panel {J(s.Pmax)} Wp (dle zvoleného typu)", "—", $"FV panel {J(s.Pmax)} Wp", "", s.Ns * s.Np, "ks", Pr.None, "obecné"));
        bom.Add(Bl($"-W{num}.1", $"Solární kabel H1Z2Z2-K 1×{Sz(cab.S)}", "—", $"H1Z2Z2-K 1x{Sz(cab.S)}", "", 2 * s.Lstr * s.Np, "m", strPr));
        if (mm != null) bom.Add(Bl($"-W{num}.2", $"Solární kabel H1Z2Z2-K 1×{Sz(mm.S)}", "—", $"H1Z2Z2-K 1x{Sz(mm.S)}", "", 2 * s.Lmain, "m", PvRow(mm.S) is Dev pr2 ? DB.CablePrice(pr2) : Pr.None));
        if (r.FuseNeeded && r.Fuse != null) bom.Add(Bl($"-F{num}.1", $"Pojistková vložka gPV {J(r.Fuse)} A 10×38, ≥ {J(ul)} V DC (+ odpínač)", "—", $"gPV {J(r.Fuse)} A 10x38", "", 2 * s.Np, "ks", Pr.None, "obecné"));
        double spd = Math.Ceiling(r.VocMax / 50) * 50;
        var wspd = PRJ.Spd == "weidmuller" ? DB.Spd.Where(x => (x.Dc ?? 0) >= spd).OrderBy(x => x.Dc).FirstOrDefault() : null;
        if (wspd != null) bom.Add(Bl($"-F{num}.2", $"Přepěťová ochrana DC T2 pro FV, Ucpv {J(wspd.Dc)} V ({wspd.Ser} 3)", wspd.M, wspd.Code, wspd.Ord, 1, "ks", DB.PlainPrice(wspd), wspd.Ver));
        else bom.Add(Bl($"-F{num}.2", $"Přepěťová ochrana DC T2, Ucpv ≥ {J(spd)} V", "—", $"SPD T2 DC {J(spd)} V", "", 1, "ks", Pr.None, "obecné"));
        if (wspd != null && E.Reco.FirstOrDefault(b => b.Fn == "Přepěťová ochrana DC") is DevBlock sb)
        {
            sb.Fn = $"Přepěťová ochrana DC · {wspd.M} {wspd.Ser}"; sb.Pr = DB.PlainPrice(wspd); sb.Its.Add(wspd);
            sb.Rows.Insert(0, new PRow("Typové číslo", wspd.Code)); sb.Rows.Insert(1, new PRow("Obj. číslo", wspd.Ord));
            sb.Rows[2] = new PRow("Typ", $"T2, 3pólová, Ucpv {J(wspd.Dc)} V DC (požadavek ≥ {J(spd)} V)");
        }
        bom.Add(Bl($"-Q{num}.1", $"DC odpojovač DC-PV2 ≥ {J(ul)} V, ≥ {J(Math.Ceiling(r.IArr))} A", "—", $"DC odpojovač {J(ul)} V {J(Math.Ceiling(r.IArr))} A", "", 1, "ks", Pr.None, "obecné"));
        bom.Add(Bl($"-U{num}", $"Střídač {F(s.Pac, 1)} kW AC (dle zvoleného typu)", "—", $"Střídač {F(s.Pac, 1)} kW", "", 1, "ks", Pr.None, "obecné"));
        if (ar != null) { bom.AddRange(AcBomLines(ar, acSide, num)); bom.AddRange(TermLines("-X1", AcConds(ac.N), ar.Cab.S)); }
        E.Pass = dcOk && ar != null && ar.Pass; (E.Err, E.Warn) = Cnt(C);
        var sh = AcShort(ar);
        E.Short = new ShortInfo { Prot = ar != null ? sh.Prot : "—", Rcd = ar != null ? sh.Rcd : "—", Cab = $"H1Z2Z2-K 1×{Sz(cab.S)} / {(ar != null ? ar.Cab.Name : "—")}", Du = cab.Du };
        E.Total = Pr.Sum(bom.Select(l => l.Pr.Mul(l.Q)).ToArray()).Vat;
        return E;
    }

    public EvalResult EvalItem(Item it)
    {
        try { return it.Kind == "ac" ? EvalAc(it) : it.Kind == "dc" ? EvalDc(it) : EvalPv(it); }
        catch (Exception e)
        {
            return new EvalResult { Kind = it.Kind, It = it, S = it, Pass = false, Msgs = { M("bad", "Chyba výpočtu", e.Message) }, Err = 1, Error = e.Message };
        }
    }

    /* ================= souhrn projektu ================= */
    public static readonly double[] MAIN_IN = { 16, 20, 25, 32, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400 };

    public List<DcGroup> DcGroups()
    {
        var m = new SortedDictionary<double, List<Item>>();
        foreach (var x in PRJ.Items.Where(x => x.Kind == "dc")) { if (!m.ContainsKey(x.U)) m[x.U] = new(); m[x.U].Add(x); }
        if (m.Count == 0) m[24] = new();
        return m.Select(kv => new DcGroup { U = kv.Key, Items = kv.Value }).ToList();
    }

    /// <summary>Přepočte celý projekt (normalizace, vyhodnocení, přiřazení fází, souhrn).</summary>
    public (Dictionary<string, EvalResult> EV, Summary SUM) Recalc()
    {
        foreach (var it in PRJ.Items) NormItem(it);
        var EV = new Dictionary<string, EvalResult>();
        foreach (var it in PRJ.Items) EV[it.Id] = EvalItem(it);
        // přiřazení fází – jednofázové spotřebiče na nejméně zatíženou fázi (orientační vyvážení)
        var sup = SupNet(); var S = new Summary();
        foreach (var it in PRJ.Items.OrderBy(a => a.Phase == "auto" ? 1 : 0))
        {
            if (it.Kind == "dc" || !EV.TryGetValue(it.Id, out var ev)) continue;
            var tgt = it.Kind == "pv" ? S.Lpv : S.Lph; double I = double.IsFinite(ev.Ib) ? ev.Ib : 0;
            if (ev.Ph == 3) { foreach (var p in new[] { "L1", "L2", "L3" }) tgt[p] += I; ev.Phase = "L1L2L3"; continue; }
            string ph = "L1";
            if (sup.Ph == 3) ph = it.Phase is "L1" or "L2" or "L3" ? it.Phase : new[] { "L1", "L2", "L3" }.OrderBy(a => S.Lph[a]).ThenBy(a => a, StringComparer.Ordinal).First();
            ev.Phase = ph; tgt[ph] += I;
        }
        S.Beta = Math.Min(Math.Max(PRJ.Beta > 0 ? PRJ.Beta : 1, .1), 1);
        S.Imax = (sup.Ph == 3 ? new[] { "L1", "L2", "L3" } : new[] { "L1" }).Max(p => S.Lph[p]) * S.Beta;
        S.MainIn = MAIN_IN.Where(x => x >= S.Imax).Select(x => (double?)x).FirstOrDefault();
        S.Ac = PRJ.Items.Where(x => x.Kind == "ac").ToList(); S.Dc = PRJ.Items.Where(x => x.Kind == "dc").ToList(); S.Pvs = PRJ.Items.Where(x => x.Kind == "pv").ToList();
        S.Groups = DcGroups();
        foreach (var g in S.Groups) { g.I = g.Items.Sum(x => EV.TryGetValue(x.Id, out var e) ? e.Ib : 0); g.P = g.I * g.U; g.Src = g.I > 0 ? 1.25 * g.I : 0; }
        var allLines = PRJ.Items.SelectMany(x => EV.TryGetValue(x.Id, out var e) ? e.Bom : new()).ToList();
        S.Tot = allLines.Count > 0 ? Pr.Sum(allLines.Select(l => l.Pr.Mul(l.Q)).ToArray()) : new Pr { Vat = 0, St = "ověřeno" };
        S.Bad = PRJ.Items.Where(x => EV.TryGetValue(x.Id, out var e) && !e.Pass).ToList();
        S.Pac = S.Ac.Sum(x => EV.TryGetValue(x.Id, out var e) ? e.P : 0); S.Ppv = S.Pvs.Sum(x => x.Pac);
        S.Err = PRJ.Items.Sum(x => EV.TryGetValue(x.Id, out var e) ? e.Err : 0); S.Warn = PRJ.Items.Sum(x => EV.TryGetValue(x.Id, out var e) ? e.Warn : 0);
        return (EV, S);
    }

    /* ================= kusovník projektu ================= */
    public BomAgg BomAggOf(Dictionary<string, EvalResult> EV, Summary SUM)
    {
        var lines = PRJ.Items.SelectMany(it => EV.TryGetValue(it.Id, out var e) ? e.Bom : new()).Select(l => l.Copy()).ToList();
        for (int k = 0; k < SUM.Groups.Count; k++)
        {
            var g = SUM.Groups[k];
            if (g.Items.Count == 0) continue;
            var psu = PRJ.Psu == "weidmuller" && g.U == 24 ? DB.Psu.Where(x => x.In >= g.Src - 1e-9).OrderBy(x => x.In).FirstOrDefault() : null;
            if (psu != null) lines.Add(Bl($"-G0.{k + 1}", $"Napájecí zdroj 24 V DC {J(psu.In)} A / {J(psu.Max)} W, vstup 1f AC (ΣI {F(g.I, 1)} A + 25 % = {F(g.Src, 1)} A)", psu.M, psu.Code, psu.Ord, 1, "ks", DB.PlainPrice(psu), psu.Ver));
            else lines.Add(Bl($"-G0.{k + 1}", $"Napájecí zdroj {J(g.U)} V DC, výstup ≥ {F(g.Src, 1)} A (doporučení ΣI + 25 %)", "—", $"zdroj {J(g.U)} V DC ≥ {J(Math.Ceiling(g.Src))} A", "", 1, "ks", Pr.None, "obecné"));
            if (g.Items.Any(x => x.DcProt == "elm" && EV.TryGetValue(x.Id, out var e) && e.Dc?.Elm == true && e.Dc.Br != null))
            {
                var fim = DB.Elm.FirstOrDefault(x => x.Kind == "FIM");
                if (fim != null) lines.Add(Bl($"-F0.{k + 1}", "Napájecí modul systému maxGUARD 24 V DC (skladbu systému ověřte v katalogu)", fim.M, fim.Code, fim.Ord, 1, "ks", DB.PlainPrice(fim), fim.Ver));
            }
        }
        // doplňkové artikly vložené z datového portálu
        foreach (var x in PRJ.Extra)
        {
            var e = Portal.Find(FullDb, x.Key);
            if (e == null) { lines.Add(Bl(x.Bmk, $"Artikl {x.Key} (v datech portálu nenalezen)", "—", x.Key, "", x.Qty, "ks", Pr.None, "obecné")); continue; }
            lines.Add(Bl(x.Bmk, Portal.Describe(e) + (x.Note != "" ? $" – {x.Note}" : ""), e.Mfr == "Kabely (obecné)" ? "—" : e.Mfr, e.Code, e.D.Ord, x.Qty, e.List == "cab" ? "m" : "ks", Portal.Price(FullDb, e), e.D.Ver));
        }
        // koncové desky (jedna na velikost svorky) a koncové držáky (dva na svorkovnici)
        if (PRJ.Terminals == "weidmuller")
            foreach (var strip in new[] { "-X1", "-X2" })
            {
                var sizes = lines.Where(l => l.Bmk == strip).Select(l => DB.Terminal.FirstOrDefault(t => t.Code == l.Code)).Where(t => t != null).Select(t => t!.Size).Distinct().ToList();
                if (sizes.Count == 0) continue;
                foreach (var sz in sizes)
                {
                    var ep = DB.Terminal.FirstOrDefault(t => t.Kind == "EP" && t.Size == sz);
                    if (ep != null) lines.Add(Bl(strip, $"Koncová deska pro svorky {ep.Code.Replace("AEP 2C ", "A2C ")}", ep.M, ep.Code, ep.Ord, 1, "ks", DB.PlainPrice(ep), ep.Ver));
                }
                var eb = DB.Terminal.FirstOrDefault(t => t.Kind == "EB");
                if (eb != null) lines.Add(Bl(strip, "Koncový držák na lištu TS 35", eb.M, eb.Code, eb.Ord, 2, "ks", DB.PlainPrice(eb), eb.Ver));
            }
        var m = new Dictionary<string, BomLine>(); var order = new List<string>();
        foreach (var l in lines)
        {
            var key = $"{l.M}|{l.Code}|{l.Unit}";
            if (!m.TryGetValue(key, out var a)) { a = l.Copy(); a.Q = 0; a.Bmks = new(); m[key] = a; order.Add(key); }
            a.Q += l.Q; if (!a.Bmks.Contains(l.Bmk)) a.Bmks.Add(l.Bmk);
        }
        return FinishRows(order.Select(k => m[k]).ToList());
    }
    static readonly StringComparer CS = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"), false);
    public static BomAgg FinishRows(List<BomLine> list)
    {
        var rows = list.OrderBy(a => a.Unit == "m" ? 1 : 0).ThenBy(a => a.Ver == "obecné" ? 1 : 0).ThenBy(a => a.Desc, CS).ToList();
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; r.Pos = i + 1;
            if (r.Unit == "m") { r.Q = Math.Round(r.Q * 10) / 10; if (r.Qp != null) r.Qp = r.Qp.Select(v => Math.Round(v * 10) / 10).ToArray(); }
        }
        return new BomAgg { Rows = rows, Known = rows.Sum(r => r.Pr.Vat != null ? r.Pr.Vat.Value * r.Q : 0), Missing = rows.Count(r => r.Pr.Vat == null), Est = rows.Any(r => r.Pr.St == "odhad") };
    }
}
