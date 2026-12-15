using System.Windows;
using System.Windows.Media;

namespace Kj.App;

/// <summary>Barvy prostředí a výkresu (tmavé / světlé). Barvy vodičů podle ČSN EN 60445.</summary>
public static class Theme
{
    public static bool Dark { get; private set; } = true;

    static readonly Dictionary<string, string> LightUi = new()
    {
        ["KjPaneBg"] = "#FFFFFF", ["KjPaneHeaderBg"] = "#E9E9EB", ["KjBorder"] = "#CFCFD4", ["KjText"] = "#1C1C1F", ["KjTextDim"] = "#62626A", ["KjTextFaint"] = "#8D8D95",
        ["KjAccent"] = "#1D5FB4", ["KjAccentText"] = "#1478C8", ["KjSelBg"] = "#D4E3F6", ["KjAltRow"] = "#F7F7F8", ["KjWork"] = "#C9CCD1", ["KjStatusBg"] = "#E1E1E1",
        ["KjOk"] = "#1F7A3A", ["KjOkBg"] = "#E3F3E6", ["KjWarn"] = "#A86500", ["KjWarnBg"] = "#FFF3D6", ["KjBad"] = "#B3261E", ["KjBadBg"] = "#FBE9E7", ["KjInfo"] = "#1D5FB4", ["KjInfoBg"] = "#DBE8F8",
        ["KjMeterTrack"] = "#E3E3E6", ["KjChromeBg"] = "#F3F3F3",
    };
    static readonly Dictionary<string, string> DarkUi = new()
    {
        ["KjPaneBg"] = "#2B2B2B", ["KjPaneHeaderBg"] = "#383838", ["KjBorder"] = "#484848", ["KjText"] = "#E9E9E9", ["KjTextDim"] = "#A0A0A0", ["KjTextFaint"] = "#7A7A7A",
        ["KjAccent"] = "#00AAFF", ["KjAccentText"] = "#3BA3F0", ["KjSelBg"] = "#264F78", ["KjAltRow"] = "#262626", ["KjWork"] = "#000000", ["KjStatusBg"] = "#3A3A3A",
        ["KjOk"] = "#7CCF95", ["KjOkBg"] = "#1F3524", ["KjWarn"] = "#F0B13D", ["KjWarnBg"] = "#3A2F17", ["KjBad"] = "#F28B82", ["KjBadBg"] = "#4A2826", ["KjInfo"] = "#00AAFF", ["KjInfoBg"] = "#1F2D3F",
        ["KjMeterTrack"] = "#404040", ["KjChromeBg"] = "#202020",
    };
    // barvy výkresu – klíče jako v Kj.Core.Scene
    static readonly Dictionary<string, string> LightDraw = new()
    {
        ["paper"] = "#FFFFFF", ["pen"] = "#000000", ["pen2"] = "#555555", ["grid"] = "#B8BEC6", ["frame"] = "#000000", ["tb"] = "#000000", ["acc"] = "#1D5FB4", ["hit"] = "#121D5FB4",
        ["ok"] = "#1F7A3A", ["bad"] = "#B3261E", ["warn"] = "#A86500", ["ink"] = "#1478C8",
        ["L1"] = "#7A4A22", ["L2"] = "#111111", ["L3"] = "#7D7D7D", ["N"] = "#1E63C9", ["PE1"] = "#2E9D3A", ["PE2"] = "#E3C400", ["LP"] = "#D01F1F", ["LM"] = "#111111",
    };
    static readonly Dictionary<string, string> DarkDraw = new()
    {
        ["paper"] = "#000000", ["pen"] = "#FFFFFF", ["pen2"] = "#BDBDBD", ["grid"] = "#3D3D3D", ["frame"] = "#00C000", ["tb"] = "#00C000", ["acc"] = "#00AAFF", ["hit"] = "#1400AAFF",
        ["ok"] = "#7CCF95", ["bad"] = "#F28B82", ["warn"] = "#F0B13D", ["ink"] = "#0EAAFF",
        ["L1"] = "#C07A3C", ["L2"] = "#E6E6E6", ["L3"] = "#9A9A9A", ["N"] = "#4D8EF0", ["PE1"] = "#3FBF4C", ["PE2"] = "#F0D300", ["LP"] = "#FF4B4B", ["LM"] = "#E6E6E6",
    };
    /// <summary>Tisk a PDF: vždy černá na bílé.</summary>
    public static readonly Dictionary<string, Brush> Print = Make(LightDraw);

    static Dictionary<string, Brush> Make(Dictionary<string, string> d) => d.ToDictionary(kv => kv.Key, kv => (Brush)Frozen(kv.Value));
    static SolidColorBrush Frozen(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }

    public static Dictionary<string, Brush> Draw { get; private set; } = Make(DarkDraw);
    public static Dictionary<string, Brush> IconDraw { get; private set; } = Make(DarkDraw);

    public static event Action? Changed;

    public static void Apply(ResourceDictionary res, bool dark)
    {
        Dark = dark;
        foreach (var (k, v) in dark ? DarkUi : LightUi) res[k] = Frozen(v);
        Draw = Make(dark ? DarkDraw : LightDraw);
        IconDraw = Draw;
        Changed?.Invoke();
    }

    public static Brush Ui(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    public static Brush Status(string cls) => Ui(cls switch { "ok" => "KjOk", "bad" => "KjBad", "warn" => "KjWarn", _ => "KjInfo" });
    public static Brush StatusBg(string cls) => Ui(cls switch { "ok" => "KjOkBg", "bad" => "KjBadBg", "warn" => "KjWarnBg", _ => "KjInfoBg" });
}
