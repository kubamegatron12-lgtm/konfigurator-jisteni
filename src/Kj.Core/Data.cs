using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Kj.Core;

/// <summary>Zdroj ceny (veřejný katalog / e-shop / ceník uživatele).</summary>
public sealed class PriceSrc
{
    [JsonPropertyName("v")] public double V { get; set; }
    [JsonPropertyName("cur")] public string Cur { get; set; } = "CZK";
    [JsonPropertyName("vat")] public bool Vat { get; set; }
    [JsonPropertyName("src")] public string Src { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("imp")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Imp { get; set; }
}

/// <summary>Položka databáze: jistič, chránič/RCBO, pojistka, pojistkový odpínač nebo kabel.</summary>
public sealed class Dev
{
    [JsonPropertyName("m")] public string M { get; set; } = "";
    [JsonPropertyName("s")] public string Ser { get; set; } = "";
    [JsonPropertyName("code")] public string Code { get; set; } = "";
    [JsonPropertyName("ord")] public string Ord { get; set; } = "";
    [JsonPropertyName("In")] public double In { get; set; }
    [JsonPropertyName("ch")] public string Ch { get; set; } = "";
    [JsonPropertyName("p")] public string P { get; set; } = "";
    [JsonPropertyName("icn")] public double Icn { get; set; }
    [JsonPropertyName("dc")] public double? Dc { get; set; }
    [JsonPropertyName("ver")] public string Ver { get; set; } = "";
    [JsonPropertyName("doc")] public string Doc { get; set; } = "";
    [JsonPropertyName("price")] public PriceSrc? Price { get; set; }
    [JsonPropertyName("eaton")] public string? Eaton { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("t")] public string T { get; set; } = "";
    [JsonPropertyName("sys")] public string Sys { get; set; } = "";
    [JsonPropertyName("size")] public string Size { get; set; } = "";
    [JsonPropertyName("cls")] public string Cls { get; set; } = "";
    [JsonPropertyName("max")] public double? Max { get; set; }
    [JsonPropertyName("fuse")] public string Fuse { get; set; } = "";
    // kabely
    [JsonPropertyName("fam")] public string Fam { get; set; } = "";
    [JsonPropertyName("fmt")] public string Fmt { get; set; } = "";
    [JsonPropertyName("S")] public double S { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("art")] public string Art { get; set; } = "";
    /// <summary>Cena zadaná / importovaná uživatelem.</summary>
    [JsonIgnore] public bool User { get; set; }
    public Dev Clone() => (Dev)MemberwiseClone();
}

public sealed class DbFile
{
    [JsonPropertyName("date")] public string Date { get; set; } = "";
    [JsonPropertyName("mcb")] public List<Dev> Mcb { get; set; } = new();
    [JsonPropertyName("rcd")] public List<Dev> Rcd { get; set; } = new();
    [JsonPropertyName("cables")] public List<Dev> Cables { get; set; } = new();
    [JsonPropertyName("fuse")] public List<Dev> Fuse { get; set; } = new();
    [JsonPropertyName("fuseHolder")] public List<Dev> FuseHolder { get; set; } = new();
    // Weidmüller: řadové svorky, napájecí zdroje 24 V DC, přepěťové ochrany FV, elektronické jističe maxGUARD
    [JsonPropertyName("terminal")] public List<Dev> Terminal { get; set; } = new();
    [JsonPropertyName("psu")] public List<Dev> Psu { get; set; } = new();
    [JsonPropertyName("spd")] public List<Dev> Spd { get; set; } = new();
    [JsonPropertyName("elm")] public List<Dev> Elm { get; set; } = new();
}

/// <summary>Cena s DPH a její stav (ověřeno / vaše / odhad / chybí).</summary>
public sealed class Pr
{
    public double? Vat;
    public string St = "chybí";
    public PriceSrc? Src;
    public string? Basis;
    public static Pr None => new();
    public Pr Mul(double q) => new() { Vat = Vat * q, St = St, Src = Src, Basis = Basis };
    public static Pr Sum(params Pr?[] ps)
    {
        double? v = ps.All(p => p != null && p.Vat != null) ? ps.Sum(p => p!.Vat!.Value) : null;
        var sts = ps.Select(p => p?.St ?? "chybí").ToList();
        return new Pr { Vat = v, St = sts.Contains("chybí") ? "chybí" : sts.Contains("odhad") ? "odhad" : "ověřeno" };
    }
}

[JsonSerializable(typeof(DbFile))]
[JsonSerializable(typeof(Store))]
[JsonSerializable(typeof(Workspace))]
[JsonSerializable(typeof(Project))]
[JsonSerializable(typeof(Item))]
[JsonSerializable(typeof(List<LocalPart>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonNode))]
internal partial class KjJsonContext : JsonSerializerContext { }

public static class Json
{
    /// <summary>Řetězcové hodnoty přijmou i čísla a logické hodnoty (soubory starších verzí).</summary>
    sealed class FlexString : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
        {
            JsonTokenType.String => r.GetString(),
            JsonTokenType.Number => r.TryGetInt64(out var l) ? l.ToString(CultureInfo.InvariantCulture) : r.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => null,
            _ => throw new JsonException("Neplatná hodnota")
        };
        public override void Write(Utf8JsonWriter w, string v, JsonSerializerOptions o) => w.WriteStringValue(v);
        public override string ReadAsPropertyName(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.GetString() ?? "";
        public override void WriteAsPropertyName(Utf8JsonWriter w, string v, JsonSerializerOptions o) => w.WritePropertyName(v);
    }
    sealed class FlexBool : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => r.GetDouble() != 0,
            JsonTokenType.String => r.GetString() is "true" or "1",
            _ => false
        };
        public override void Write(Utf8JsonWriter w, bool v, JsonSerializerOptions o) => w.WriteBooleanValue(v);
    }
    sealed class FlexInt : JsonConverter<int>
    {
        public override int Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
        {
            JsonTokenType.Number => (int)Math.Round(r.GetDouble()),
            JsonTokenType.String => int.TryParse(r.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var i) ? i : (int)(double.TryParse(r.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var d) ? Math.Round(d) : 0),
            _ => 0
        };
        public override void Write(Utf8JsonWriter w, int v, JsonSerializerOptions o) => w.WriteNumberValue(v);
    }

    public static readonly JsonSerializerOptions Opt = Make(false);
    public static readonly JsonSerializerOptions Pretty = Make(true);
    static JsonSerializerOptions Make(bool indent)
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = indent,
            NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
            PropertyNameCaseInsensitive = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        };
        o.Converters.Add(new FlexString()); o.Converters.Add(new FlexBool()); o.Converters.Add(new FlexInt());
        // Metadata typů jádra z generátoru zdrojového kódu (nutné pro NativeAOT knihovnu kjcore),
        // ostatní typy (např. stav uživatelského rozhraní) přes reflexi.
        o.TypeInfoResolver = System.Text.Json.Serialization.Metadata.JsonTypeInfoResolver.Combine(KjJsonContext.Default, new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver());
        return o;
    }
    public static T? Read<T>(string s) => JsonSerializer.Deserialize<T>(s, Opt);
    public static T? Read<T>(JsonNode? n) => n == null ? default : n.Deserialize<T>(Opt);
    public static string Write<T>(T v, bool pretty = false) => JsonSerializer.Serialize(v, pretty ? Pretty : Opt);
    public static JsonNode? Node<T>(T v) => JsonSerializer.SerializeToNode(v, Opt);
    public static T DeepClone<T>(T v) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, Opt), Opt)!;
}

/// <summary>Formátování čísel podle české konvence (desetinná čárka, mezera jako oddělovač tisíců).</summary>
public static class Fmt
{
    public static readonly NumberFormatInfo NF = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = " ", NumberGroupSizes = new[] { 3 }, NegativeSign = "-" };
    /// <summary>Číslo s pevným počtem desetinných míst (jako Intl.NumberFormat cs-CZ ve verzi 1.x).</summary>
    public static string F(double? v, int d = 2)
    {
        if (v == null || double.IsNaN(v.Value) || double.IsInfinity(v.Value)) return "—";
        double x = v.Value; string r;
        if (Math.Abs(x) < 7.9e27) { var m = Math.Round(decimal.Parse(x.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture), d, MidpointRounding.AwayFromZero); r = Math.Abs(m).ToString("N" + d, NF); return (x < 0 && (m != 0 || x < 0) ? "-" : "") + r; }
        return Math.Round(x, d, MidpointRounding.AwayFromZero).ToString("N" + d, NF);
    }
    /// <summary>Číslo vypsané bez formátování (jako interpolace čísla v JavaScriptu, desetinná tečka).</summary>
    public static string J(double? v) => v == null ? "undefined" : double.IsNaN(v.Value) ? "NaN" : double.IsPositiveInfinity(v.Value) ? "Infinity" : v.Value.ToString("R", CultureInfo.InvariantCulture);
    public static string Czk(double? v) => v == null || double.IsNaN(v.Value) ? "—" : F(v, 0) + " Kč";
    /// <summary>Průřez / hodnota s desetinnou čárkou bez zaokrouhlení (2.5 → „2,5“).</summary>
    public static string Sz(double s) => s.ToString(CultureInfo.InvariantCulture).Replace('.', ',');
    public static string Sz(string s) => (s ?? "").Replace('.', ',');
    public static string Inv(double v) => v.ToString(CultureInfo.InvariantCulture);
    public static int PCount(string p) => p switch { "1" => 1, "1N" => 2, "2" => 2, "3" => 3, "3N" => 4, "4" => 4, _ => 1 };
    public static string Today() => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string DateCz(DateTime d) => d.ToString("d. M. yyyy", CultureInfo.InvariantCulture);
}

/// <summary>Uživatelská data online aktualizace katalogu OEZ.</summary>
public sealed class OezData
{
    [JsonPropertyName("mcb")] public List<Dev> Mcb { get; set; } = new();
    [JsonPropertyName("rcd")] public List<Dev> Rcd { get; set; } = new();
    [JsonPropertyName("errors")] public List<string> Errors { get; set; } = new();
    [JsonPropertyName("date")] public string Date { get; set; } = "";
}

/// <summary>Databáze přístrojů a kabelů po zapracování cen uživatele a online katalogů.</summary>
public sealed class Db
{
    public const double VAT = 0.21;
    public List<Dev> Mcb = new(), Rcd = new(), Fuse = new(), FuseHolder = new(), Cables = new();
    public List<Dev> Terminal = new(), Psu = new(), Spd = new(), Elm = new();
    public List<string> Mfrs = new(), RcdMfrs = new();
    public string BaseDate = "";
    public bool Online;
    public string OnlineDate = "";
    public double EurRate = 24.3;

    static DbFile? _base;
    public static DbFile Base
    {
        get
        {
            if (_base != null) return _base;
            using var st = typeof(Db).Assembly.GetManifestResourceStream("Kj.Core.Data.devices.json")!;
            _base = JsonSerializer.Deserialize<DbFile>(st, Json.Opt)!;
            return _base;
        }
    }

    public static Db Build(Store store)
    {
        var B = Base;
        Dev WithP(Dev x)
        {
            var key = string.IsNullOrEmpty(x.Code) ? x.Name : x.Code;
            if (store.Prices.TryGetValue(key, out var u) && u != null) { var c = x.Clone(); c.Price = u; c.User = true; return c; }
            return x;
        }
        IEnumerable<Dev> mcb = B.Mcb, rcd = B.Rcd;
        if (store.Oez != null && store.Oez.Mcb.Count > 0)
        {
            var bp = new Dictionary<string, PriceSrc>();
            foreach (var x in B.Mcb.Concat(B.Rcd)) if (x.M == "OEZ" && x.Price != null) bp[x.Code] = x.Price;
            mcb = store.Oez.Mcb.Select(x => { var c = x.Clone(); c.Price = bp.GetValueOrDefault(c.Code); return c; }).Concat(B.Mcb.Where(x => x.M != "OEZ")).ToList();
            rcd = store.Oez.Rcd.Select(x => { var c = x.Clone(); c.Price = bp.GetValueOrDefault(c.Code); return c; })
                .Concat(B.Rcd.Where(x => x.M != "OEZ"))
                .Concat(B.Rcd.Where(x => x.M == "OEZ" && !store.Oez.Rcd.Any(y => y.Code == x.Code))).ToList();
        }
        var db = new Db
        {
            Mcb = mcb.Select(WithP).ToList(), Rcd = rcd.Select(WithP).ToList(),
            Fuse = B.Fuse.Select(WithP).ToList(), FuseHolder = B.FuseHolder.Select(WithP).ToList(),
            Terminal = B.Terminal.Select(WithP).ToList(), Psu = B.Psu.Select(WithP).ToList(), Spd = B.Spd.Select(WithP).ToList(), Elm = B.Elm.Select(WithP).ToList(),
            Cables = B.Cables.Select(c => store.Prices.TryGetValue(c.Name, out var u) && u != null ? WithUser(c, u) : c).ToList(),
            BaseDate = B.Date, Online = store.Oez != null, OnlineDate = store.Oez?.Date ?? "", EurRate = store.EurRate > 0 ? store.EurRate : 24.3,
        };
        db.Mfrs = db.Mcb.Where(x => x.Dc == null).Select(x => x.M).Distinct().ToList();
        db.RcdMfrs = db.Rcd.Select(x => x.M).Distinct().ToList();
        db.LocalKeys = new HashSet<string>(store.Parts.Select(p => p.Key));
        return db;
        static Dev WithUser(Dev c, PriceSrc u) { var d = c.Clone(); d.Price = u; d.User = true; return d; }
    }

    /// <summary>Klíče artiklů ve správě artiklů uživatele.</summary>
    public HashSet<string> LocalKeys = new();
    Db? local;
    /// <summary>Databáze omezená na artikly ze správy artiklů (volba projektu „jen správa artiklů“).</summary>
    public Db LocalView()
    {
        if (local != null) return local;
        bool In(string list, Dev d) => LocalKeys.Contains(Portal.Key(list, d));
        local = (Db)MemberwiseClone();
        local.Mcb = Mcb.Where(d => In("mcb", d)).ToList(); local.Rcd = Rcd.Where(d => In("rcd", d)).ToList(); local.Fuse = Fuse.Where(d => In("fuse", d)).ToList();
        local.FuseHolder = FuseHolder.Where(d => In("holder", d)).ToList(); local.Cables = Cables.Where(d => In("cab", d)).ToList();
        local.Terminal = Terminal.Where(d => In("terminal", d)).ToList(); local.Psu = Psu.Where(d => In("psu", d)).ToList(); local.Spd = Spd.Where(d => In("spd", d)).ToList(); local.Elm = Elm.Where(d => In("elm", d)).ToList();
        local.Mfrs = local.Mcb.Where(x => x.Dc == null).Select(x => x.M).Distinct().ToList(); local.RcdMfrs = local.Rcd.Select(x => x.M).Distinct().ToList();
        local.local = local; local.Full = this;
        return local;
    }
    /// <summary>Úplná databáze (u místního pohledu odkaz na celek).</summary>
    public Db? Full;

    public int DeviceCount => Mcb.Count + Rcd.Count + Fuse.Count + FuseHolder.Count + Terminal.Count + Psu.Count + Spd.Count + Elm.Count;
    public string Info()
    {
        string d;
        if (Online && DateTime.TryParse(OnlineDate, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var od)) d = "OEZ online " + Fmt.DateCz(od.ToLocalTime());
        else d = DateTime.TryParse(BaseDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var bd) ? "data " + Fmt.DateCz(bd) : "data " + BaseDate;
        return $"{DeviceCount} přístrojů · {Cables.Count} kabelů · {d}";
    }

    public List<string> MfrsFor(string prot) => prot == "mcb" ? Mfrs : Fuse.Where(x => x.Sys == (prot == "fuseD" ? "D" : "C")).Select(x => x.M).Distinct().ToList();

    /* ================= ceny ================= */
    public double? ToVat(PriceSrc? pr)
    {
        if (pr == null) return null;
        double v = pr.Cur == "EUR" ? pr.V * EurRate : pr.V;
        return pr.Vat ? v : v * (1 + VAT);
    }
    Pr PriceOf(Dev item, List<Dev> list, params Func<Dev, bool>[] tiers)
    {
        if (item.Price != null) return new Pr { Vat = ToVat(item.Price), St = item.User ? "vaše" : "ověřeno", Src = item.Price };
        foreach (var same in tiers)
        {
            var peers = list.Where(x => x.Price != null && same(x)).ToList(); if (peers.Count == 0) continue;
            int pc = Fmt.PCount(item.P);
            var b = peers.OrderBy(a => Math.Abs(Fmt.PCount(a.P) - pc)).ThenBy(a => Math.Abs(a.In - item.In)).First();
            return new Pr { Vat = ToVat(b.Price) * Math.Pow((double)pc / Fmt.PCount(b.P), .7), St = "odhad", Src = b.Price, Basis = b.M != item.M ? $"{b.M} {b.Code}" : b.Code };
        }
        return Pr.None;
    }
    public Pr McbPrice(Dev x) => PriceOf(x, Mcb,
        y => y.M == x.M && y.Ser == x.Ser && Fmt.PCount(y.P) == Fmt.PCount(x.P),
        y => y.M == x.M && Fmt.PCount(y.P) == Fmt.PCount(x.P) && (y.Dc != null) == (x.Dc != null),
        y => y.M == x.M && y.Ser == x.Ser);
    public Pr RcdPrice(Dev x) => PriceOf(x, Rcd,
        y => y.M == x.M && y.Kind == x.Kind && y.T == x.T && Fmt.PCount(y.P) == Fmt.PCount(x.P),
        y => y.M == x.M && y.Kind == x.Kind && y.T == x.T,
        y => y.Kind == x.Kind && y.T == x.T && Fmt.PCount(y.P) == Fmt.PCount(x.P));
    public Pr FusePrice(Dev x) => PriceOf(x, Fuse, y => y.M == x.M && y.Ser == x.Ser);
    public Pr HolderPrice(Dev x) => PriceOf(x, FuseHolder, y => y.Ser == x.Ser);
    public Pr CablePrice(Dev? c)
    {
        if (c == null) return Pr.None;
        if (c.Price != null) return new Pr { Vat = ToVat(c.Price), St = c.User ? "vaše" : "ověřeno", Src = c.Price };
        static double Cu(Dev x) => (int.TryParse(new string(x.Fmt.TakeWhile(char.IsDigit).ToArray()), out var n) ? n : 1) * x.S;
        var peers = Cables.Where(x => x.Price != null && x.Fam == c.Fam).ToList();
        if (peers.Count == 0 || c.S <= 0) return Pr.None;
        var b = peers.OrderBy(a => Math.Abs(Math.Log(Cu(a) / Cu(c)))).First();
        return new Pr { Vat = ToVat(b.Price) * Math.Pow(Cu(c) / Cu(b), .85), St = "odhad", Src = b.Price, Basis = b.Name };
    }
    public IEnumerable<Dev> AllDev() => Mcb.Concat(Rcd).Concat(Fuse).Concat(FuseHolder).Concat(Terminal).Concat(Psu).Concat(Spd).Concat(Elm);
    /// <summary>Cena položky bez odhadu z podobných výrobků (sortiment Weidmüller zatím bez veřejných cen).</summary>
    public Pr PlainPrice(Dev x) => x.Price != null ? new Pr { Vat = ToVat(x.Price), St = x.User ? "vaše" : "ověřeno", Src = x.Price } : Pr.None;

    /* ================= datasheety ================= */
    public record DsLink(string Label, string Url, bool Schrack = false);
    public static List<DsLink> DsLinks(Dev? it)
    {
        var L = new List<DsLink>(); if (it == null) return L;
        var c = Uri.EscapeDataString(it.Code ?? "");
        if (it.M == "OEZ" && !string.IsNullOrEmpty(it.Doc)) L.Add(new(it.Kind == "OPVP" ? "Katalog OEZ OPVP" : !string.IsNullOrEmpty(it.Cls) ? "Tabulky OEZ Varius" : "Katalogový list OEZ", it.Doc));
        else if (it.M == "Siemens") { L.Add(new("Datasheet Siemens (PDF)", $"https://tableeditor.cicservice.siemens.com/teddatasheet/?format=PDF&mlfbs={c}&language=cs&caller=documentservice")); L.Add(new("SiePortal", $"https://sieportal.siemens.com/cs-cz/products-services/detail/{c}")); }
        else if (it.M == "Eaton") L.Add(!string.IsNullOrEmpty(it.Eaton) ? new($"Eaton {it.Eaton}", $"https://www.eaton.com/cz/cs-cz/skuPage.{it.Eaton}.html") : new("Vyhledat na eaton.com", $"https://www.eaton.com/cz/cs-cz/site-search.html.searchTerm${c}.tabs$all.html"));
        else if (it.M == "Schrack Technik") { L.Add(new("Datasheet Schrack", it.Doc, true)); L.Add(new("Datový list řady BM6", "https://image.schrackcdn.com/datenblaetter/h_bm61xxxx--_de.pdf")); }
        else if (it.M == "Weidmüller" && !string.IsNullOrEmpty(it.Ord)) { L.Add(new("Datový list Weidmüller (PDF)", $"https://datasheet.weidmueller.com/pdf/en/{it.Ord}/scope/2/")); L.Add(new("Katalog Weidmüller", $"https://catalog.weidmueller.com/catalog/Start.do?localeId=cz&ObjectID={it.Ord}")); }
        else if (it.Fam == "OLFLEX") L.Add(new("LAPP ÖLFLEX CLASSIC 100", "https://www.lapp.com/cs/cz/oelflex-classic-100-450/750-v/p/0010087"));
        return L;
    }
}
