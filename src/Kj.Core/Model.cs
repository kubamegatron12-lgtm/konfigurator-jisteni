using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kj.Core;

public sealed class NetDef
{
    public string Key = "", Label = "", Short = "", P = "1", Rp = "2", Fmt = "3G";
    public double U, U0;
    public int Ph, Ld;
    public bool Pe, N;
    // podle soustavy uzemnění
    public string Earth = "TN-C-S";
    public bool Pen;
    public NetDef With() => (NetDef)MemberwiseClone();
}

public sealed class EarthDef { public string Label = "", Short = ""; public bool Tn, Tt, It; }

public sealed class LoadDef
{
    public string Label = "", Def = "B", Rcd = "no", DcK = "pulse", Sym = "box", Bmk = "-E1";
    public string[] Cats = Array.Empty<string>(), Chars = Array.Empty<string>();
    public double MinS = 1.5, Drop = 5;
    public bool Motor, Inv;
    public double? Ist;
}

public sealed class AcDefault { public int Net = 1; public bool NoN; public double Power, Cosphi = .95, Length = 20; public double? Eta; }
public sealed class DcTypeDef { public string Label = "", Sym = "dc", Bmk = "-E"; public double U, Power, MaxDrop; }
public sealed class HumDef { public string Label = "", Ip = ""; public bool Rcd; }
public sealed class FamDef { public string Label = "", Ins = "PVC"; public bool Ground; }

public static class Defs
{
    public const string APP_VER = "2.2.0";
    public const string APP_NAME = "Konfigurátor jištění a kabeláže";

    public static readonly Dictionary<string, NetDef> NET = new()
    {
        ["1f230"] = new() { Key = "1f230", Label = "1f 230 V AC (L + N + PE)", Short = "1/N/PE AC 50 Hz 230 V", U = 230, U0 = 230, Ph = 1, Ld = 2, P = "1", Rp = "2", Fmt = "3G", Pe = true, N = true },
        ["3f400NPE"] = new() { Key = "3f400NPE", Label = "3f 3×400/230 V AC + N + PE", Short = "3/N/PE AC 50 Hz 400/230 V", U = 400, U0 = 230, Ph = 3, Ld = 3, P = "3", Rp = "4", Fmt = "5G", Pe = true, N = true },
        ["3f400PE"] = new() { Key = "3f400PE", Label = "3f 3×400 V AC + PE (bez N)", Short = "3/PE AC 50 Hz 400 V", U = 400, U0 = 230, Ph = 3, Ld = 3, P = "3", Rp = "4", Fmt = "4G", Pe = true, N = false },
        ["3f230PE"] = new() { Key = "3f230PE", Label = "3f 3×230 V AC + PE (bez N)", Short = "3/PE AC 50 Hz 230 V", U = 230, U0 = 133, Ph = 3, Ld = 3, P = "3", Rp = "4", Fmt = "4G", Pe = true, N = false },
    };
    // Soustavy podle uzemnění – ČSN 33 2000-1 ed. 2, čl. 312.2 (IEC 60364-1)
    public static readonly Dictionary<string, EarthDef> EARTH = new()
    {
        ["TN-C-S"] = new() { Label = "TN-C-S – PEN rozdělen v rozvaděči na PE + N", Short = "TN-C-S", Tn = true },
        ["TN-S"] = new() { Label = "TN-S – samostatný PE a N od zdroje", Short = "TN-S", Tn = true },
        ["TN-C"] = new() { Label = "TN-C – společný vodič PEN (min. 10 mm² Cu)", Short = "TN-C", Tn = true },
        ["TT"] = new() { Label = "TT – neživé části na místním zemniči (RA)", Short = "TT", Tt = true },
        ["IT"] = new() { Label = "IT – izolovaná soustava, hlídač izolace", Short = "IT", It = true },
    };
    public static readonly Dictionary<string, string> EARTH_HELP = new()
    {
        ["TN-C-S"] = "Nejčastější v ČR: PEN z distribuční sítě rozdělen v hlavním rozvaděči, za ním TN-S.",
        ["TN-S"] = "Samostatný PE i N od zdroje (vlastní trafostanice).",
        ["TN-C"] = "PEN jen pevně uložený a min. 10 mm² Cu (ČSN 33 2000-5-54, 543.4); RCD nelze použít (411.4.5).",
        ["TT"] = "Odpojení zajišťují RCD: RA·IΔn ≤ 50 V (411.5.3).",
        ["IT"] = "Hlídač izolace povinný (411.6.3); při 2. poruše Zs ≤ U/(2·Ia), resp. U0/(2·Ia) s N (411.6.4).",
    };

    static readonly string[] DI = { "domestic", "industrial" };
    public static readonly Dictionary<string, LoadDef> LOAD = new()
    {
        ["light"] = new() { Label = "Osvětlení", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 1.5, Rcd = "dom", DcK = "pulse", Drop = 3, Sym = "lamp", Bmk = "-E1" },
        ["socket"] = new() { Label = "Zásuvkový okruh", Cats = new[] { "domestic" }, Chars = new[] { "B" }, Def = "B", MinS = 2.5, Rcd = "all", DcK = "pulse", Drop = 5, Sym = "socket", Bmk = "-XD1" },
        ["socketInd"] = new() { Label = "Zásuvky / průmyslové vývodky", Cats = new[] { "industrial" }, Chars = new[] { "B", "C" }, Def = "C", MinS = 2.5, Rcd = "all", DcK = "pulse", Drop = 5, Sym = "socket", Bmk = "-XD1" },
        ["heating"] = new() { Label = "Pec / sporák / topení", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Sym = "heat", Bmk = "-E1" },
        ["general"] = new() { Label = "Obecný spotřebič", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 1.5, Rcd = "no", DcK = "pulse", Drop = 5, Sym = "box", Bmk = "-E1" },
        ["heatpump"] = new() { Label = "Tepelné čerpadlo / klimatizace", Cats = DI, Chars = new[] { "C" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "mixed", Drop = 5, Motor = true, Inv = true, Sym = "hp", Bmk = "-E1" },
        ["ev"] = new() { Label = "Nabíjecí stanice EV (wallbox)", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 2.5, Rcd = "all", DcK = "ev", Drop = 5, Sym = "ev", Bmk = "-E1" },
        ["motorDol"] = new() { Label = "Motor 3f – přímý rozběh (DOL)", Cats = DI, Chars = new[] { "C", "D" }, Def = "D", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Motor = true, Ist = 7, Sym = "motor", Bmk = "-M1" },
        ["motor1f"] = new() { Label = "Motor 1f (kompresor, pila, vrata)", Cats = DI, Chars = new[] { "C", "D" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Motor = true, Ist = 6, Sym = "motor", Bmk = "-M1" },
        ["motorVfd"] = new() { Label = "Motor s frekvenčním měničem", Cats = DI, Chars = new[] { "B", "C" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "smooth", Drop = 5, Motor = true, Inv = true, Sym = "vfd", Bmk = "-T1" },
        ["pump"] = new() { Label = "Čerpadlo (oběhové, ponorné, studna)", Cats = DI, Chars = new[] { "C", "D" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Motor = true, Ist = 6, Sym = "motor", Bmk = "-M1" },
        ["fan"] = new() { Label = "Ventilátor / vzduchotechnika", Cats = DI, Chars = new[] { "B", "C" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "pulse", Drop = 5, Motor = true, Ist = 5, Sym = "fan", Bmk = "-M1" },
        ["boiler"] = new() { Label = "Ohřívač vody (bojler)", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Sym = "boiler", Bmk = "-E1" },
        ["ekotel"] = new() { Label = "Elektrokotel / průtokový ohřívač", Cats = DI, Chars = new[] { "B", "C" }, Def = "B", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Sym = "kotel", Bmk = "-E1" },
        ["socket3"] = new() { Label = "Zásuvka 400 V CEE (dílna, garáž)", Cats = new[] { "domestic" }, Chars = new[] { "B", "C" }, Def = "C", MinS = 2.5, Rcd = "all", DcK = "pulse", Drop = 5, Sym = "socket", Bmk = "-XD1" },
        ["subdist"] = new() { Label = "Podružný rozvaděč", Cats = DI, Chars = new[] { "B", "C" }, Def = "C", MinS = 2.5, Rcd = "no", DcK = "pulse", Drop = 3, Sym = "grid", Bmk = "-RP1" },
        ["trafo"] = new() { Label = "Řídicí transformátor 230/24 V AC", Cats = DI, Chars = new[] { "C", "D" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "none", Drop = 5, Ist = 12, Sym = "trafo", Bmk = "-T1" },
        ["psu"] = new() { Label = "Napájecí zdroj 24 V DC", Cats = DI, Chars = new[] { "B", "C" }, Def = "C", MinS = 1.5, Rcd = "no", DcK = "pulse", Drop = 5, Sym = "psu", Bmk = "-T1" },
    };
    /// <summary>Násobek záběrového proudu (motor DOL ≈ 6–8·In dle IEC 60034-12; transformátor – předpoklad, ověřte v datasheetu).</summary>
    public static double IstOf(LoadDef L) => L.Ist ?? (L.Motor && !L.Inv ? 7 : 0);

    public static readonly Dictionary<string, HumDef> HUM = new()
    {
        ["normal"] = new() { Label = "Normální (do 75 %)", Ip = "min. IP20 podle prostoru", Rcd = false },
        ["elevated"] = new() { Label = "Zvýšená (koupelna, sklep, venku)", Ip = "doporučeno min. IP44; koupelna – RCD 30 mA (ČSN 33 2000-7-701)", Rcd = true },
        ["wet"] = new() { Label = "Mokré prostředí", Ip = "doporučeno IPX4 až IPX5 podle zóny", Rcd = true },
    };
    public static readonly Dictionary<string, FamDef> FAM = new()
    {
        ["CYKY"] = new() { Label = "CYKY (Cu/PVC, pevné)", Ins = "PVC", Ground = true },
        ["CXKH"] = new() { Label = "1-CXKH-R (Cu/XLPE, bezhalogenový)", Ins = "XLPE", Ground = true },
        ["OLFLEX"] = new() { Label = "LAPP ÖLFLEX CLASSIC 100", Ins = "PVC", Ground = false },
    };
    public static readonly Dictionary<string, string> PROT = new() { ["mcb"] = "Jistič (MCB)", ["fuseD"] = "Pojistka závitová (D, D0)", ["fuseC"] = "Pojistka válcová (odpínač)" };

    /// <summary>Která připojení spotřebiče lze odebrat z dané napájecí soustavy.</summary>
    public static readonly Dictionary<string, string[]> SUPPLY_ALLOWED = new()
    {
        ["3f400NPE"] = new[] { "1f230", "3f400NPE", "3f400PE" }, ["1f230"] = new[] { "1f230" }, ["3f400PE"] = new[] { "3f400PE" }, ["3f230PE"] = new[] { "3f230PE" },
    };

    /// <summary>Výchozí štítkové hodnoty jednotlivých druhů (předpoklad – po vložení je upravte podle štítku spotřebiče).</summary>
    public static readonly Dictionary<string, AcDefault> ACDEF = new()
    {
        ["light"] = new() { Net = 1, Power = .5, Cosphi = .95, Length = 25 },
        ["socket"] = new() { Net = 1, Power = 2.3, Cosphi = .95, Length = 20 },
        ["socketInd"] = new() { Net = 3, Power = 6, Cosphi = .9, Length = 25 },
        ["heating"] = new() { Net = 3, Power = 7, Cosphi = 1, Length = 15 },
        ["general"] = new() { Net = 1, Power = 2, Cosphi = .95, Length = 15 },
        ["heatpump"] = new() { Net = 3, Power = 4, Cosphi = .9, Length = 15 },
        ["ev"] = new() { Net = 3, Power = 11, Cosphi = 1, Length = 20 },
        ["motorDol"] = new() { Net = 3, NoN = true, Power = 7.5, Cosphi = .85, Eta = .9, Length = 30 },
        ["motorVfd"] = new() { Net = 3, NoN = true, Power = 5.5, Cosphi = .95, Eta = .95, Length = 30 },
        ["motor1f"] = new() { Net = 1, Power = 1.5, Cosphi = .8, Eta = .75, Length = 20 },
        ["pump"] = new() { Net = 1, Power = .75, Cosphi = .8, Eta = .7, Length = 25 },
        ["fan"] = new() { Net = 1, Power = .37, Cosphi = .8, Eta = .7, Length = 20 },
        ["boiler"] = new() { Net = 1, Power = 2, Cosphi = 1, Length = 15 },
        ["ekotel"] = new() { Net = 3, Power = 9, Cosphi = 1, Length = 10 },
        ["socket3"] = new() { Net = 3, Power = 11, Cosphi = .9, Length = 20 },
        ["subdist"] = new() { Net = 3, Power = 15, Cosphi = .9, Length = 25 },
        ["trafo"] = new() { Net = 1, Power = .25, Cosphi = .9, Length = 5 },
        ["psu"] = new() { Net = 1, Power = .24, Cosphi = .95, Length = 5 },
    };
    public static readonly Dictionary<string, DcTypeDef> DCT = new()
    {
        ["dcGeneric"] = new() { Label = "Obecná DC zátěž", U = 24, Power = 240, Sym = "dc", Bmk = "-E", MaxDrop = 3 },
        ["dcLed"] = new() { Label = "LED osvětlení DC", U = 24, Power = 100, Sym = "lamp", Bmk = "-E", MaxDrop = 3 },
        ["dcCtrl"] = new() { Label = "Řídicí systém / PLC 24 V DC", U = 24, Power = 60, Sym = "plc", Bmk = "-A", MaxDrop = 3 },
        ["dcMotor"] = new() { Label = "DC motor / pohon", U = 48, Power = 500, Sym = "dcm", Bmk = "-M", MaxDrop = 5 },
        ["dcFan"] = new() { Label = "Ventilátor DC", U = 24, Power = 40, Sym = "fan", Bmk = "-M", MaxDrop = 5 },
        ["dcCoil"] = new() { Label = "Cívka relé / elektromagnetický ventil", U = 24, Power = 8, Sym = "coil", Bmk = "-Y", MaxDrop = 5 },
    };
    public const string PV_LABEL = "FV elektrárna (string + střídač)";

    public static NetDef NetOf(string key) => NET.TryGetValue(key ?? "", out var n) ? n : NET["1f230"];

    /// <summary>Síť větve se zohledněním soustavy uzemnění (TN-C: N a PE sloučeny do PEN).</summary>
    public static NetDef NetFor(string key, string earth)
    {
        var e = EARTH.ContainsKey(earth ?? "") ? earth! : "TN-C-S";
        var n = NetOf(key).With();
        bool pen = e == "TN-C" && n.N;
        n.Key = NET.ContainsKey(key ?? "") ? key! : "1f230"; n.Earth = e; n.Pen = pen;
        if (pen) n.Fmt = n.Ph == 3 ? "4G" : "2G";
        n.Short = (pen ? n.Short.Replace("N/PE", "PEN") : n.Short) + " · " + e;
        return n;
    }
}

/// <summary>Spotřebič projektu (AC, DC nebo FV). Názvy vlastností v JSON odpovídají souborům .kjz/.kjp verze 1.x.</summary>
public sealed class Item
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("num")] public int Num { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "ac";
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("x")] public double X { get; set; }
    [JsonPropertyName("y")] public double Y { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("phase")] public string Phase { get; set; } = "auto";
    // AC
    [JsonPropertyName("network")] public string Network { get; set; } = "1f230";
    [JsonPropertyName("loadType")] public string LoadType { get; set; } = "general";
    [JsonPropertyName("currentMode")] public string CurrentMode { get; set; } = "calc";
    [JsonPropertyName("power")] public double Power { get; set; }
    [JsonPropertyName("ibManual")] public double IbManual { get; set; } = 10;
    [JsonPropertyName("cosphi")] public double Cosphi { get; set; } = .95;
    [JsonPropertyName("eta")] public double Eta { get; set; } = .9;
    [JsonPropertyName("dcKind")] public string DcKind { get; set; } = "auto";
    [JsonPropertyName("length")] public double Length { get; set; } = 20;
    [JsonPropertyName("installMethod")] public string InstallMethod { get; set; } = "C";
    [JsonPropertyName("temp")] public double Temp { get; set; } = 30;
    [JsonPropertyName("grouping")] public int Grouping { get; set; } = 1;
    [JsonPropertyName("humidity")] public string Humidity { get; set; } = "normal";
    [JsonPropertyName("cableFamily")] public string CableFamily { get; set; } = "CYKY";
    [JsonPropertyName("maxDrop")] public double MaxDrop { get; set; } = 5;
    [JsonPropertyName("prot")] public string Prot { get; set; } = "mcb";
    [JsonPropertyName("tripChar")] public string TripChar { get; set; } = "B";
    [JsonPropertyName("ik")] public double Ik { get; set; } = 6;
    [JsonPropertyName("zs0")] public double Zs0 { get; set; } = .35;
    [JsonPropertyName("rcdDemand")] public string RcdDemand { get; set; } = "no";
    [JsonPropertyName("upCable")] public bool UpCable { get; set; }
    [JsonPropertyName("upBreaker")] public bool UpBreaker { get; set; }
    [JsonPropertyName("selBr")] public string SelBr { get; set; } = "";
    [JsonPropertyName("selRcd")] public string SelRcd { get; set; } = "";
    [JsonPropertyName("selCab")] public string SelCab { get; set; } = "";
    // DC
    [JsonPropertyName("dcType")] public string DcType { get; set; } = "dcGeneric";
    [JsonPropertyName("U")] public double U { get; set; } = 24;
    [JsonPropertyName("ins")] public string Ins { get; set; } = "PVC";
    [JsonPropertyName("mat")] public string Mat { get; set; } = "Cu";
    /// <summary>Jištění DC obvodu: mcb (DC jistič) / elm (elektronický jistič Weidmüller maxGUARD, 24 V DC).</summary>
    [JsonPropertyName("dcProt")] public string DcProt { get; set; } = "mcb";
    // FV
    [JsonPropertyName("pmax")] public double Pmax { get; set; } = 450;
    [JsonPropertyName("voc")] public double Voc { get; set; } = 41.5;
    [JsonPropertyName("isc")] public double Isc { get; set; } = 13.9;
    [JsonPropertyName("vmp")] public double Vmp { get; set; } = 34.5;
    [JsonPropertyName("imp")] public double Imp { get; set; } = 13.05;
    [JsonPropertyName("betaVoc")] public double BetaVoc { get; set; } = -0.27;
    [JsonPropertyName("irm")] public double Irm { get; set; } = 25;
    [JsonPropertyName("umod")] public double Umod { get; set; } = 1500;
    [JsonPropertyName("ns")] public double Ns { get; set; } = 12;
    [JsonPropertyName("np")] public double Np { get; set; } = 1;
    [JsonPropertyName("tmin")] public double Tmin { get; set; } = -20;
    [JsonPropertyName("tcell")] public double Tcell { get; set; } = 70;
    [JsonPropertyName("tamb")] public double Tamb { get; set; } = 60;
    [JsonPropertyName("L")] public double Lstr { get; set; } = 30;
    [JsonPropertyName("Lmain")] public double Lmain { get; set; } = 10;
    [JsonPropertyName("minS")] public string MinS { get; set; } = "4";
    [JsonPropertyName("udcMax")] public double UdcMax { get; set; } = 1000;
    [JsonPropertyName("mpptMin")] public double MpptMin { get; set; } = 200;
    [JsonPropertyName("mpptMax")] public double MpptMax { get; set; } = 850;
    [JsonPropertyName("idcMax")] public double IdcMax { get; set; } = 20;
    [JsonPropertyName("pac")] public double Pac { get; set; } = 5;
    [JsonPropertyName("acNet")] public string AcNet { get; set; } = "3f400NPE";
    [JsonPropertyName("acLen")] public double AcLen { get; set; } = 15;
    [JsonPropertyName("invIso")] public string InvIso { get; set; } = "iso";

    // kontext projektu pro výpočet (nesérializuje se)
    [JsonIgnore] public string CEarth = "TN-C-S", CCategory = "domestic", CMfrMode = "auto", CManufacturer = "OEZ";
    [JsonIgnore] public double CRa = 30;

    public Item Clone() => (Item)MemberwiseClone();
}

public sealed class Project
{
    [JsonPropertyName("v")] public int V { get; set; } = 1;
    [JsonPropertyName("id")] public string Id { get; set; } = Ids.NewPid();
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "Projekt1";
    [JsonPropertyName("category")] public string Category { get; set; } = "domestic";
    [JsonPropertyName("supply")] public string Supply { get; set; } = "3f400NPE";
    [JsonPropertyName("earth")] public string Earth { get; set; } = "TN-C-S";
    [JsonPropertyName("ra")] public double Ra { get; set; } = 30;
    [JsonPropertyName("ik")] public double Ik { get; set; } = 6;
    [JsonPropertyName("zs0")] public double Zs0 { get; set; } = .35;
    [JsonPropertyName("beta")] public double Beta { get; set; } = .7;
    [JsonPropertyName("mfrMode")] public string MfrMode { get; set; } = "auto";
    [JsonPropertyName("manufacturer")] public string Manufacturer { get; set; } = "OEZ";
    [JsonPropertyName("prot")] public string Prot { get; set; } = "mcb";
    /// <summary>Řadové svorky v kusovníku: weidmuller (Weidmüller A2C) / none.</summary>
    [JsonPropertyName("terminals")] public string Terminals { get; set; } = "weidmuller";
    /// <summary>Napájecí zdroje DC přípojnic: weidmuller (PRO ECO II, 24 V) / generic (obecná položka).</summary>
    [JsonPropertyName("psu")] public string Psu { get; set; } = "weidmuller";
    /// <summary>Přepěťová ochrana DC u FV: weidmuller (VPU PV II) / generic.</summary>
    [JsonPropertyName("spd")] public string Spd { get; set; } = "weidmuller";
    /// <summary>Zdroj artiklů pro návrh: portal (všechna data výrobců) / local (jen artikly ze správy artiklů).</summary>
    [JsonPropertyName("partSource")] public string PartSource { get; set; } = "portal";
    /// <summary>Doplňkové artikly vložené z datového portálu (položky kusovníku).</summary>
    [JsonPropertyName("extra")] public List<ExtraPart> Extra { get; set; } = new();
    [JsonPropertyName("seq")] public int Seq { get; set; }
    [JsonPropertyName("items")] public List<Item> Items { get; set; } = new();
    public Project CloneShallowSettings() { var p = (Project)MemberwiseClone(); p.Items = new(); p.Extra = new(); return p; }
}

public sealed class Workspace
{
    [JsonPropertyName("v")] public int V { get; set; } = 1;
    [JsonPropertyName("name")] public string Name { get; set; } = "Zakázka1";
    [JsonPropertyName("customer")] public string Customer { get; set; } = "";
    [JsonPropertyName("site")] public string Site { get; set; } = "";
    [JsonPropertyName("note")] public string Note { get; set; } = "";
    [JsonPropertyName("active")] public int Active { get; set; }
    [JsonPropertyName("projects")] public List<Project> Projects { get; set; } = new();
}

/// <summary>Stav rozhraní ukládaný mezi spuštěními.</summary>
public sealed class UiState
{
    [JsonPropertyName("color")] public bool Color { get; set; } = true;
    [JsonPropertyName("grid")] public bool Grid { get; set; } = true;
    [JsonPropertyName("drawing")] public bool Drawing { get; set; } = true;
    [JsonPropertyName("nav")] public bool Nav { get; set; } = true;
    [JsonPropertyName("right")] public bool Right { get; set; } = true;
    [JsonPropertyName("bottom")] public bool Bottom { get; set; }
    [JsonPropertyName("bottomH")] public double BottomH { get; set; } = 250;
    [JsonPropertyName("btab")] public string Btab { get; set; } = "msg";
    [JsonPropertyName("onlyBad")] public bool OnlyBad { get; set; } = true;
    [JsonPropertyName("open")] public Dictionary<string, bool> Open { get; set; } = new();
    [JsonPropertyName("bomScope")] public string BomScope { get; set; } = "prj";
    [JsonPropertyName("leftW")] public double LeftW { get; set; } = 300;
    [JsonPropertyName("rightW")] public double RightW { get; set; } = 380;
    [JsonPropertyName("winW")] public double WinW { get; set; } = 1480;
    [JsonPropertyName("winH")] public double WinH { get; set; } = 960;
    [JsonPropertyName("winMax")] public bool WinMax { get; set; }
}

/// <summary>Uložená data uživatele (stejný formát jako db-user.json verze 1.x).</summary>
public sealed class Store
{
    [JsonPropertyName("prices")] public Dictionary<string, PriceSrc> Prices { get; set; } = new();
    [JsonPropertyName("oez")] public OezData? Oez { get; set; }
    [JsonPropertyName("eurRate")] public double EurRate { get; set; } = 24.3;
    [JsonPropertyName("dsMode")] public string DsMode { get; set; } = "ext";
    [JsonPropertyName("theme")] public string? Theme { get; set; }
    [JsonPropertyName("log")] public Dictionary<string, string> Log { get; set; } = new();
    [JsonPropertyName("ui")] public UiState Ui { get; set; } = new();
    [JsonPropertyName("prj")] public JsonNode? Prj { get; set; }
    [JsonPropertyName("ws")] public JsonNode? Ws { get; set; }
    [JsonPropertyName("recent")] public List<string> Recent { get; set; } = new();
    /// <summary>Správa artiklů: artikly importované z datového portálu.</summary>
    [JsonPropertyName("parts")] public List<LocalPart> Parts { get; set; } = new();
    /// <summary>Seznam stahování datového portálu (klíče artiklů).</summary>
    [JsonPropertyName("downloads")] public List<string> Downloads { get; set; } = new();
}

public static class Ids
{
    static readonly Random R = new();
    static string B36(long v) { const string a = "0123456789abcdefghijklmnopqrstuvwxyz"; var s = ""; do { s = a[(int)(v % 36)] + s; v /= 36; } while (v > 0); return s; }
    static string Rnd(int n) { const string a = "0123456789abcdefghijklmnopqrstuvwxyz"; lock (R) return new string(Enumerable.Range(0, n).Select(_ => a[R.Next(36)]).ToArray()); }
    public static string NewPid() => "p" + B36(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) + Rnd(4);
    public static string NewIid() => "i" + B36(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) + Rnd(5);
}
