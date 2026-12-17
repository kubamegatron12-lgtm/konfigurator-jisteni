namespace Kj.Core;

/// <summary>Barvy výkresu podle klíčů scény (Prim.Stroke / Prim.Fill) – světlé a tmavé prostředí, #RRGGBB nebo #AARRGGBB.
/// Barvy vodičů podle ČSN EN 60445: L1 hnědá, L2 černá, L3 šedá, N modrá, PE zelenožlutá (PE1 + PE2 čárkovaně).</summary>
public static class Palette
{
    public static readonly Dictionary<string, string> Light = new()
    {
        ["paper"] = "#FFFFFF", ["pen"] = "#000000", ["pen2"] = "#555555", ["grid"] = "#B8BEC6", ["frame"] = "#000000", ["tb"] = "#000000", ["acc"] = "#1D5FB4", ["hit"] = "#121D5FB4",
        ["ok"] = "#1F7A3A", ["bad"] = "#B3261E", ["warn"] = "#A86500", ["ink"] = "#1478C8",
        ["L1"] = "#7A4A22", ["L2"] = "#111111", ["L3"] = "#7D7D7D", ["N"] = "#1E63C9", ["PE1"] = "#2E9D3A", ["PE2"] = "#E3C400", ["LP"] = "#D01F1F", ["LM"] = "#111111",
    };
    public static readonly Dictionary<string, string> Dark = new()
    {
        ["paper"] = "#000000", ["pen"] = "#FFFFFF", ["pen2"] = "#BDBDBD", ["grid"] = "#3D3D3D", ["frame"] = "#00C000", ["tb"] = "#00C000", ["acc"] = "#00AAFF", ["hit"] = "#1400AAFF",
        ["ok"] = "#7CCF95", ["bad"] = "#F28B82", ["warn"] = "#F0B13D", ["ink"] = "#0EAAFF",
        ["L1"] = "#C07A3C", ["L2"] = "#E6E6E6", ["L3"] = "#9A9A9A", ["N"] = "#4D8EF0", ["PE1"] = "#3FBF4C", ["PE2"] = "#F0D300", ["LP"] = "#FF4B4B", ["LM"] = "#E6E6E6",
    };
}
