using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace Kj.Core;

/// <summary>Online přístup ke katalogům výrobců (jen weby výrobců a jejich CDN).</summary>
public static class Online
{
    static readonly string[] ALLOWED = { "oez.cz", "oez.com", "schrack.com", "schrackcdn.com", "schrack.cz", "siemens.com", "cicservice.siemens.com", "eaton.com", "lapp.com", "lappkabel.cz", "hornbach.cz", "weidmueller.com" };
    public static bool Allowed(string url)
    {
        try { var h = new Uri(url).Host; return ALLOWED.Any(d => h == d || h.EndsWith("." + d)); } catch { return false; }
    }
    static readonly HttpClient Http = MakeHttp();
    static HttpClient MakeHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KonfiguratorJisteni/2.0");
        h.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "cs-CZ,cs;q=0.9,en;q=0.8");
        return h;
    }
    static async Task<HttpResponseMessage> Get(string url, CancellationToken ct)
    {
        if (!Allowed(url)) throw new InvalidOperationException("Nepovolený server: " + url);
        var r = await Http.GetAsync(url, ct);
        if (!r.IsSuccessStatusCode) throw new HttpRequestException($"HTTP {(int)r.StatusCode} – {url}");
        return r;
    }
    public static async Task<string> GetText(string url, CancellationToken ct = default) => await (await Get(url, ct)).Content.ReadAsStringAsync(ct);
    public static async Task<byte[]> GetBytes(string url, CancellationToken ct = default) => await (await Get(url, ct)).Content.ReadAsByteArrayAsync(ct);

    /* ---------- katalog OEZ Minia z oficiálních PDF ---------- */
    public static readonly Dictionary<string, (string url, double icn)> SERIES = new()
    {
        ["LTE"] = ("https://www.oez.cz/zbozi-prilohy/150926_LTE-MI01-2024-CZ.pdf", 6),
        ["LTN"] = ("https://www.oez.cz/zbozi-prilohy/151349_LTN-MI01-2024-CZ.pdf", 10),
        ["LTP"] = ("https://www.oez.cz/zbozi-prilohy/150928_LTP-MI01-2024-CZ.pdf", 6),
        ["LFE"] = ("https://www.oez.cz/zbozi-prilohy/150923_LFE-MI01-2024-CZ.pdf", 6),
        ["OLE"] = ("https://www.oez.cz/zbozi-prilohy/141059_OLE_MI01-2022-CZ.pdf", 6),
        ["OLI"] = ("https://www.oez.cz/zbozi-prilohy/150968_OLI-MI01-2024-CZ.pdf", 10),
    };
    public static string PdfText(byte[] buf)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(buf);
        var sb = new System.Text.StringBuilder();
        foreach (var page in doc.GetPages()) sb.Append(string.Join(" ", page.GetWords().Select(w => w.Text))).Append('\n');
        return Regex.Replace(sb.ToString(), "\\s+", " ");
    }
    static double Num(string s) => double.Parse(s.Replace(',', '.'), CultureInfo.InvariantCulture);
    /// <summary>Hledá dvojice „typové označení  OEZ:číslo“ v textu katalogového listu.</summary>
    public static (List<Dev> mcb, List<Dev> rcd) ParseOez(string ser, string text)
    {
        var (doc, icn) = SERIES[ser];
        var mcb = new List<Dev>(); var rcd = new List<Dev>(); var seen = new HashSet<string>();
        var re = new Regex("\\b(" + ser + "-[0-9A-Z,-]+?)\\s+OEZ:\\s?(\\d{5})");
        foreach (Match m in re.Matches(text))
        {
            string t = m.Groups[1].Value, ord = "OEZ:" + m.Groups[2].Value;
            if (!seen.Add(t)) continue;
            Match x;
            if ((x = Regex.Match(t, "^LTN-UC-([0-9,]+)([BCZ])-(1|2)$")).Success)
                mcb.Add(new Dev { M = "OEZ", Ser = "LTN-UC", Code = t, Ord = ord, In = Num(x.Groups[1].Value), Ch = x.Groups[2].Value, P = x.Groups[3].Value, Icn = 10, Dc = x.Groups[3].Value == "1" ? 220 : 440, Ver = "katalog", Doc = doc });
            else if ((x = Regex.Match(t, "^" + ser + "-([0-9,]+)([BCDKZ])-(1|1N|3|3N)$")).Success)
                mcb.Add(new Dev { M = "OEZ", Ser = ser, Code = t, Ord = ord, In = Num(x.Groups[1].Value), Ch = x.Groups[2].Value, P = x.Groups[3].Value, Icn = icn, Ver = "katalog", Doc = doc });
            else if ((x = Regex.Match(t, "^LFE-(\\d+)-(2|4)-030(A|AC|F|B)$")).Success)
                rcd.Add(new Dev { M = "OEZ", Ser = "LFE", Kind = "RCCB", Code = t, Ord = ord, In = Num(x.Groups[1].Value), P = x.Groups[2].Value, T = x.Groups[3].Value, Icn = 6, Ver = "katalog", Doc = doc });
            else if ((x = Regex.Match(t, "^(OLE|OLI)-(\\d+)([BC])-1N-030(A|AC|F)(-K)?$")).Success)
                rcd.Add(new Dev { M = "OEZ", Ser = x.Groups[1].Value, Kind = "RCBO", Code = t, Ord = ord, In = Num(x.Groups[2].Value), Ch = x.Groups[3].Value, P = "1N", T = x.Groups[4].Value, Icn = icn, Ver = "katalog", Doc = doc });
        }
        return (mcb, rcd);
    }
    public static async Task<OezData> RefreshOez(IProgress<string>? prog, CancellationToken ct = default)
    {
        var o = new OezData { Date = DateTime.UtcNow.ToString("o") };
        foreach (var (ser, cfg) in SERIES)
        {
            try
            {
                prog?.Report($"Stahuji katalog OEZ {ser}…");
                var buf = await GetBytes(cfg.url, ct);
                prog?.Report($"Zpracovávám katalog OEZ {ser} ({buf.Length / 1e6:0.0} MB)…");
                var txt = await Task.Run(() => PdfText(buf), ct);
                var (m, r) = ParseOez(ser, txt); o.Mcb.AddRange(m); o.Rcd.AddRange(r);
            }
            catch (Exception e) when (e is not OperationCanceledException) { o.Errors.Add($"{ser}: {e.Message}"); }
        }
        return o;
    }

    /* ---------- Schrack: aktuální cena a datasheet z e-shopu výrobce ---------- */
    static string SchrackUrl(Dev it) => $"https://www.schrack.com/shop/miniature-circuit-breaker-mcb-{it.Ch.ToLowerInvariant()}-{Fmt.Inv(it.In)}a-{it.P}-pole-6ka-{it.Code.ToLowerInvariant()}.html";
    public static async Task<(PriceSrc price, List<string> datasheets)> SchrackItem(Dev it, CancellationToken ct = default)
    {
        var url = !string.IsNullOrEmpty(it.Doc) && it.Doc.Contains("schrack.com/shop") ? it.Doc : SchrackUrl(it);
        var html = await GetText(url, ct);
        var m = Regex.Match(html, "\"id\":\"([A-Z0-9]+)--\",\"brand\":\"[^\"]*\",\"category\":\"[^\"]*\",\"price\":([0-9.]+)");
        if (!m.Success || m.Groups[1].Value != it.Code.ToUpperInvariant()) throw new InvalidDataException("Produkt nenalezen: " + it.Code);
        var ds = Regex.Matches(html, "https://image\\.schrackcdn\\.com/datenblaetter/[^\"']+\\.pdf").Select(x => x.Value).Distinct().ToList();
        return (new PriceSrc { V = Math.Round(double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 100) / 100, Cur = "EUR", Vat = false, Src = "Schrack e-shop (ceník)", Url = url, Date = Fmt.Today() }, ds);
    }
    public static async Task<List<string>> SchrackDatasheets(string url, CancellationToken ct = default)
    {
        var html = await GetText(url, ct);
        return Regex.Matches(html, "https://image\\.schrackcdn\\.com/datenblaetter/[^\"']+\\.pdf").Select(x => x.Value).Distinct().ToList();
    }
}
