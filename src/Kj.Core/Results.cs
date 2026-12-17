namespace Kj.Core;

/// <summary>Zpráva kontroly: cls = ok / bad / warn / info.</summary>
public sealed record Msg(string Cls, string T, string P, string Std = "");

/// <summary>Klíčová hodnota (název, hodnota, doplněk, zvýraznění).</summary>
public sealed record Kv(string K, string V, string Sub = "", bool Hl = false);

/// <summary>Ukazatel vytížení.</summary>
public sealed record Meter(string Label, double Val, double Max, string Txt)
{
    public double Ratio => Max > 0 ? Math.Min(Val / Max, 1.25) : 0;
    public string Cls => Ratio > 1 ? "bad" : Ratio > .9 ? "warn" : "ok";
}

/// <summary>Řádek tabulky přístroje: Cls = null / small / bad / warn / ok / link.</summary>
public sealed record PRow(string K, string V, string? Cls = null, string? Url = null);

public sealed record OptItem(string Value, string Text, string Group = "");

/// <summary>Ruční volba přístroje (klíč vlastnosti spotřebiče: selBr / selRcd / selCab).</summary>
public sealed class Override
{
    public string Key = "";
    public string Val = "";
    public string AutoLabel = "Automaticky (doporučeno)";
    public List<OptItem> Opts = new();
}

/// <summary>Navržený přístroj v panelu vyhodnocení.</summary>
public sealed class DevBlock
{
    public string Bmk = "", Fn = "";
    public Pr? Pr;
    public List<PRow> Rows = new();
    public List<Dev> Its = new();
    public Override? Ov;
    /// <summary>Kód jističe Schrack pro načtení aktuální ceny z e-shopu.</summary>
    public string? LiveCode;
}

public sealed class NormRow
{
    public string Type = "", MatIns = "", S = "", Izk = "", Du = "", Up = "", Info = "";
    public bool Bad, UpBold;
}

public sealed class NormTable { public List<NormRow> Rows = new(); public string Note = ""; }

public sealed class CmpRow
{
    public string M = "", Prot = "", Rcd = "", Cab = "", Pst = "";
    public double Icn;
    public double? Total;
    public bool Manual, Pass, Chosen, RcdMissing;
}

public sealed class BomLine
{
    public string Bmk = "", Desc = "", M = "—", Code = "", Ord = "", Unit = "ks", Ver = "";
    public double Q;
    public Pr Pr = Pr.None;
    // agregace
    public int Pos;
    public List<string> Bmks = new();
    public double[]? Qp;
    public BomLine Copy() { var b = (BomLine)MemberwiseClone(); b.Bmks = new(Bmks); b.Qp = Qp == null ? null : (double[])Qp.Clone(); return b; }
}

public sealed class ShortInfo { public string Prot = "—", Rcd = "—", Cab = "—"; public double? Du; }

/// <summary>Jisticí přístroj (jistič nebo pojistka gG s odpínačem/spodkem).</summary>
public sealed class ProtDev
{
    public Dev D = new();
    public string Kind = "mcb"; // mcb / fuse
    public bool Out, Manual;
    public Pr Pr = Pr.None;
    public List<Dev> Pool = new();
    public double? NextIn, BaseIn;
    public Holder? Holder;
    public int Q = 1;
    public double In => D.In;
    public string Ch => D.Ch;
    public string P => D.P;
    public double Icn => D.Icn;
    public string M => D.M;
    public string Ser => D.Ser;
    public string Code => D.Code;
    public string Ord => D.Ord;
    public string Ver => D.Ver;
    public string Size => D.Size;
    public string Sys => D.Sys;
}

public sealed class Holder
{
    public Dev? D;
    public bool Generic;
    public string M = "", S = "", Code = "", Ord = "", P = "", Note = "", Ver = "";
    public int Q = 1;
    public Pr Pr = Pr.None;
}

/// <summary>Proudový chránič: Kind = none / missing / RCCB / RCBO.</summary>
public sealed class RcdSel
{
    public string Kind = "none";
    public Dev? D;
    public Pr Pr = Pr.None;
    public bool Replaces, Manual;
    public string Note = "";
    public string T => D?.T ?? "";
    public string Ch => D?.Ch ?? "";
    public double In => D?.In ?? 0;
    public string P => D?.P ?? "";
    public string Code => D?.Code ?? "";
    public string M => D?.M ?? "";
    public string Ser => D?.Ser ?? "";
    public double Icn => D?.Icn ?? 0;
    public string Ver => D?.Ver ?? "";
    public string Ord => D?.Ord ?? "";
}

/// <summary>Zvolený kabel (řádek dimenzování + položka databáze + cena).</summary>
public sealed class CabSel
{
    public CondRow R = new();
    public Dev Row = new();
    public Pr Pr = Pr.None;
    public string Name => Row.Name;
    public double S => R.S;
    public double Izk => R.Izk;
    public double Iz => R.Iz;
    public double Du => R.Du;
    public double? Zs => R.Zs;
    public double? Ik1 => R.Ik1;
    public bool Up => R.Up;
    public bool Manual => R.Manual;
}

public sealed class RcdReq
{
    public string Mode = "no", T = "A", Dk = "pulse", Earth = "TN-C-S";
    public List<string> Why = new();
    public bool Must, Forbid;
}

public sealed class IaInfo { public double Ia, T; public bool Est; }

/// <summary>Výsledek návrhu AC obvodu pro jednoho výrobce.</summary>
public sealed class AcR
{
    public string M = "";
    public ProtDev Br = new();
    public RcdSel Rc = new();
    public CabSel Cab = new();
    public double Icn, In, Ieff;
    public bool? D;
    public bool TtOk, Pass, UpB, Ground, HasR, TypeOk, Manual;
    public double? Total;
    public string Pst = "";
    public CondResult C = new();
    public IaInfo Ia = new();
}

public sealed class AcCompute
{
    public double Ib;
    public RcdReq Req = new();
    public List<AcR> Rows = new();
    public AcR? R;
    public NetDef N = new();
    public LoadDef L = new();
}

public sealed class DcCompute
{
    public double Ib, In;
    public string? Poles;
    public List<Dev> All = new();
    public Dev? Br;
    public double? BaseIn;
    public bool UpB, Manual, Ok;
    /// <summary>Elektronický jistič Weidmüller maxGUARD místo DC jističe.</summary>
    public bool Elm;
    public CondInput Base = new();
    public CondResult C = new();
    public CondRow? Cs;
    public Pr? Pr;
    public string CabName = "—";
}

/// <summary>Vyhodnocení spotřebiče.</summary>
public sealed class EvalResult
{
    public string Kind = "ac";
    public Item It = new();
    public Item S = new();
    public double Ib, P;
    public int Ph = 1;
    public string Phase = "";
    public bool Pass;
    public List<Msg> Msgs = new();
    public int Err, Warn;
    public List<Kv> Kpis = new();
    public List<Meter> Meters = new();
    public List<DevBlock> Reco = new();
    public string Mfr = "";
    public bool MfrManual;
    public NormTable? Norm;
    public List<Msg> DcInfo = new();
    public string DcNote = "";
    public List<CmpRow> Cmp = new();
    public List<BomLine> Bom = new();
    public ShortInfo Short = new();
    public double? Total;
    public string? Error;
    // AC
    public NetDef N = new();
    public LoadDef L = new();
    public RcdReq Req = new();
    public AcR? R;
    public List<AcR> Rows = new();
    // DC
    public DcCompute? Dc;
    // FV
    public PvResult? Pv;
    public PvCab? PvCab;
    public int Ci;
    public PvCab? Mm;
    public Item? AcSide;
    public AcCompute? Ac;
    public AcR? Ar;
}

public sealed class DcGroup { public double U; public List<Item> Items = new(); public double I, P, Src; }

/// <summary>Souhrn projektu.</summary>
public sealed class Summary
{
    public Dictionary<string, double> Lph = new() { ["L1"] = 0, ["L2"] = 0, ["L3"] = 0 };
    public Dictionary<string, double> Lpv = new() { ["L1"] = 0, ["L2"] = 0, ["L3"] = 0 };
    public double Beta, Imax, Pac, Ppv;
    public double? MainIn;
    public List<Item> Ac = new(), Dc = new(), Pvs = new(), Bad = new();
    public List<DcGroup> Groups = new();
    public Pr Tot = new() { Vat = 0, St = "ověřeno" };
    public int Err, Warn;
}

public sealed class BomAgg
{
    public List<BomLine> Rows = new();
    public double Known;
    public int Missing;
    public bool Est;
    public List<PrjEval> Per = new();
}

public sealed class PrjEval
{
    public Project P = new();
    public int I;
    public string Code = "";
    public Dictionary<string, EvalResult> EV = new();
    public Summary SUM = new();
    public BomAgg A = new();
}
