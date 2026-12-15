using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using Kj.Core;

namespace Kj.App;

/// <summary>Stavební prvky panelů (tabulka vlastností, ukazatele, zprávy, navržené přístroje).</summary>
public static class UiKit
{
    public static readonly FontFamily Mono = new("Consolas, Cascadia Mono, Courier New");
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static T Dyn<T>(T el, DependencyProperty p, string key) where T : FrameworkElement { el.SetResourceReference(p, key); return el; }

    public static TextBlock Txt(string t, double size = 12, bool bold = false, string? brushKey = null, bool wrap = false, FontFamily? font = null)
    {
        var tb = new TextBlock { Text = t, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
        if (!wrap) tb.TextTrimming = TextTrimming.CharacterEllipsis;
        if (font != null) tb.FontFamily = font;
        if (brushKey != null) tb.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return tb;
    }
    public static TextBlock Glyph(string g, double size = 14, string? brushKey = null)
    {
        var t = new TextBlock { Text = g, FontFamily = IconFont, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        if (brushKey != null) t.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
        return t;
    }

    /// <summary>Značka stavu (vyhovuje, odhad, chybí …).</summary>
    public static Border Tag(string text, string cls)
    {
        var b = new Border { CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 1, 6, 1), Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        b.SetResourceReference(Border.BackgroundProperty, cls switch { "ok" => "KjOkBg", "bad" => "KjBadBg", "warn" => "KjWarnBg", "info" => "KjInfoBg", _ => "KjPaneHeaderBg" });
        var t = Txt(text, 11, true, cls switch { "ok" => "KjOk", "bad" => "KjBad", "warn" => "KjWarn", "info" => "KjInfo", _ => "KjTextDim" });
        b.Child = t; return b;
    }
    public static Border PriceTag(string st) => st switch
    {
        "ověřeno" => Tag("ověřená cena", "ok"), "vaše" => Tag("vaše cena", "info"), "odhad" => Tag("odhad", "warn"), _ => Tag("cena chybí", "none"),
    };
    public static Border Verdict(bool pass) => pass ? Tag("vyhovuje", "ok") : Tag("nevyhovuje", "bad");

    /// <summary>Nadpis kategorie (jako řádek kategorie v tabulce vlastností).</summary>
    public static Border Category(string t)
    {
        var b = new Border { Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 6, 0, 0), BorderThickness = new Thickness(0, 0, 0, 1) };
        b.SetResourceReference(Border.BackgroundProperty, "KjPaneHeaderBg"); b.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        b.Child = Txt(t, 12, true, "KjText"); return b;
    }

    /// <summary>Tabulka klíč – hodnota (dva sloupce s mřížkou).</summary>
    public static Grid KvGrid(IEnumerable<Kv> rows)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
        int r = 0;
        foreach (var kv in rows)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = Cell(Txt(kv.K, 12, false, "KjTextDim"), false); Grid.SetRow(k, r); g.Children.Add(k);
            var sp = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(Txt(kv.V, 12.5, true, "KjText", false, Mono));
            if (!string.IsNullOrEmpty(kv.Sub)) { var s = Txt(" " + kv.Sub, 11, false, "KjTextFaint"); s.Margin = new Thickness(4, 0, 0, 0); sp.Children.Add(s); }
            var v = Cell(sp, kv.Hl); Grid.SetRow(v, r); Grid.SetColumn(v, 1); g.Children.Add(v);
            r++;
        }
        return g;
    }
    public static Grid RowGrid(IEnumerable<PRow> rows, Action<string>? openUrl = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58, GridUnitType.Star) });
        int r = 0;
        foreach (var row in rows)
        {
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = Cell(Txt(row.K, 12, false, "KjTextDim"), false); Grid.SetRow(k, r); g.Children.Add(k);
            FrameworkElement val;
            if (row.Cls == "link" && !string.IsNullOrEmpty(row.Url) && openUrl != null)
            {
                var h = new Hyperlink(new Run(row.V)) { ToolTip = row.Url }; var url = row.Url; h.Click += (_, _) => openUrl(url);
                val = new TextBlock(h) { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            }
            else if (row.Cls is "bad" or "warn" or "ok") val = Tag(row.V, row.Cls);
            else val = Txt(row.V, row.Cls == "small" || row.Cls == "link" ? 11.5 : 12.5, row.Cls == null, row.Cls == "small" ? "KjTextDim" : "KjText", true, row.Cls == null ? Mono : null);
            var v = Cell(val, false); Grid.SetRow(v, r); Grid.SetColumn(v, 1); g.Children.Add(v);
            r++;
        }
        return g;
    }
    static Border Cell(UIElement child, bool hl)
    {
        var b = new Border { Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(0, 0, 0, 1), Child = child, MinHeight = 26 };
        b.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        if (hl) b.SetResourceReference(Border.BackgroundProperty, "KjSelBg");
        return b;
    }

    public static FrameworkElement Meter(Meter m)
    {
        var sp = new StackPanel { Margin = new Thickness(8, 4, 8, 4) };
        var top = new DockPanel();
        var val = Txt(m.Txt, 12, true, "KjText", false, Mono); DockPanel.SetDock(val, Dock.Right); top.Children.Add(val);
        top.Children.Add(Txt(m.Label, 12, false, "KjTextDim"));
        sp.Children.Add(top);
        var track = new Grid { Height = 5, Margin = new Thickness(0, 3, 0, 0) };
        var bg = new Border { CornerRadius = new CornerRadius(2) }; bg.SetResourceReference(Border.BackgroundProperty, "KjMeterTrack"); track.Children.Add(bg);
        double ratio = Math.Min(Math.Max(m.Ratio, 0), 1);
        var fillGrid = new Grid();
        fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(ratio, 0.0001), GridUnitType.Star) });
        fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(1 - ratio, 0.0001), GridUnitType.Star) });
        var fill = new Border { CornerRadius = new CornerRadius(2) };
        fill.SetResourceReference(Border.BackgroundProperty, m.Cls == "bad" ? "KjBad" : m.Cls == "warn" ? "KjWarn" : "KjOk");
        fillGrid.Children.Add(fill); track.Children.Add(fillGrid);
        sp.Children.Add(track);
        return sp;
    }

    public static string MsgGlyph(string cls) => cls switch { "ok" => "", "bad" => "", "warn" => "", _ => "" };
    public static FrameworkElement MsgIcon(string cls)
    {
        var b = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
        b.SetResourceReference(Border.BackgroundProperty, cls switch { "ok" => "KjOkBg", "bad" => "KjBadBg", "warn" => "KjWarnBg", _ => "KjInfoBg" });
        b.Child = Glyph(MsgGlyph(cls), 10, cls switch { "ok" => "KjOk", "bad" => "KjBad", "warn" => "KjWarn", _ => "KjInfo" });
        return b;
    }
    /// <summary>Stručné zprávy (jen chyby, upozornění a informace).</summary>
    public static FrameworkElement ShortMsgs(IEnumerable<Msg> msgs)
    {
        var sp = new StackPanel { Margin = new Thickness(4, 4, 4, 6) };
        var list = msgs.Where(m => m.Cls != "ok").ToList();
        if (list.Count == 0) list.Add(new Msg("ok", "Všechny kontroly vyhovují.", ""));
        foreach (var m in list)
        {
            var g = new Grid { Margin = new Thickness(4, 3, 4, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(MsgIcon(m.Cls));
            var tx = new StackPanel(); tx.Children.Add(Txt(m.T, 12, true, "KjText", true));
            if (m.P != "") tx.Children.Add(Txt(m.P, 11.5, false, "KjTextDim", true));
            Grid.SetColumn(tx, 1); g.Children.Add(tx); sp.Children.Add(g);
        }
        return sp;
    }

    /// <summary>Navržený přístroj s ruční volbou a odkazy na datasheety.</summary>
    public static FrameworkElement DevBlockView(DevBlock d, Action<string, string>? onOverride, Action<Db.DsLink>? onDs, Action<string>? onLive, Action<string>? openUrl)
    {
        var outer = new Border { Margin = new Thickness(0, 8, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0) };
        outer.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        var sp = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(8, 6, 8, 4) };
        if (d.Pr != null) { var t = PriceTag(d.Pr.St); DockPanel.SetDock(t, Dock.Right); head.Children.Add(t); }
        var hb = new StackPanel { Orientation = Orientation.Horizontal };
        hb.Children.Add(Txt(d.Bmk, 13, true, "KjAccentText", false, Mono));
        var fn = Txt(" " + d.Fn, 12.5, true, "KjText"); fn.Margin = new Thickness(6, 0, 0, 0); hb.Children.Add(fn);
        head.Children.Add(hb); sp.Children.Add(head);
        var rows = new List<PRow>(d.Rows);
        if (d.Pr != null) rows.Add(new PRow("Cena s DPH", Fmt.Czk(d.Pr.Vat)));
        sp.Children.Add(RowGrid(rows, openUrl));
        if (d.Ov != null && onOverride != null)
        {
            var ov = d.Ov;
            var dp = new DockPanel { Margin = new Thickness(8, 6, 8, 2) };
            var lab = Txt(ov.Val != "" ? "Ruční volba" : "Volba", 12, ov.Val != "", ov.Val != "" ? "KjWarn" : "KjTextDim"); lab.Width = 86; DockPanel.SetDock(lab, Dock.Left); dp.Children.Add(lab);
            var cb = new ComboBox { MinWidth = 120, ToolTip = "Ruční volba přístroje – „Automaticky“ obnoví návrh podle norem" };
            cb.Items.Add(new ComboBoxItem { Content = ov.AutoLabel, Tag = "" });
            string? lastGroup = null; int sel = 0;
            foreach (var o in ov.Opts)
            {
                if (o.Group != "" && o.Group != lastGroup) { cb.Items.Add(new ComboBoxItem { Content = o.Group, IsEnabled = false, FontWeight = FontWeights.SemiBold }); lastGroup = o.Group; }
                var it = new ComboBoxItem { Content = o.Text, Tag = o.Value, Padding = new Thickness(o.Group != "" ? 16 : 6, 2, 6, 2) };
                cb.Items.Add(it); if (o.Value == ov.Val) sel = cb.Items.Count - 1;
            }
            cb.SelectedIndex = sel;
            cb.SelectionChanged += (_, _) => { if (cb.SelectedItem is ComboBoxItem ci && ci.Tag is string v && v != ov.Val) onOverride(ov.Key, v); };
            dp.Children.Add(cb); sp.Children.Add(dp);
        }
        var links = d.Its.SelectMany(Db.DsLinks).ToList();
        if ((links.Count > 0 && onDs != null) || (d.LiveCode != null && onLive != null))
        {
            var wp = new WrapPanel { Margin = new Thickness(6, 4, 6, 4) };
            foreach (var l in links)
            {
                var b = LinkButton("", l.Label); b.ToolTip = l.Url; b.Click += (_, _) => onDs!(l); wp.Children.Add(b);
            }
            if (d.LiveCode != null && onLive != null) { var code = d.LiveCode; var b = LinkButton("", "Aktuální cena z e-shopu"); b.Click += (_, _) => onLive(code); wp.Children.Add(b); }
            sp.Children.Add(wp);
        }
        outer.Child = sp; return outer;
    }
    public static Button LinkButton(string glyph, string text)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Glyph(glyph, 12, "KjAccentText"));
        var t = Txt(text, 11.5, false, "KjAccentText"); t.Margin = new Thickness(5, 0, 0, 0); sp.Children.Add(t);
        return new Button { Content = sp, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(2), MinHeight = 24, Focusable = false };
    }
    public static Button IconButton(string glyph, string? text, string tip)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(Glyph(glyph, 15));
        if (text != null) { var t = new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(t); }
        var b = new Button { Content = sp, ToolTip = tip };
        b.SetResourceReference(FrameworkElement.StyleProperty, "KjToolButton");
        return b;
    }

    /// <summary>Tabulka (DataGrid jen pro čtení) se sloupci podle definice.</summary>
    public sealed record Col(string Header, string Path, double Width = double.NaN, bool Right = false, bool Mono = false, string? ColorPath = null, bool Wrap = false);
    public static DataGrid Table(IEnumerable<Col> cols)
    {
        var dg = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, CanUserResizeRows = false, HeadersVisibility = DataGridHeadersVisibility.Column,
            SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            RowHeaderWidth = 0, EnableRowVirtualization = true, BorderThickness = new Thickness(0), CanUserSortColumns = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinColumnWidth = 24,
        };
        VirtualizingPanel.SetIsVirtualizing(dg, true);
        foreach (var c in cols)
        {
            var col = new DataGridTextColumn { Header = c.Header, Binding = new System.Windows.Data.Binding(c.Path) };
            // pevné šířky (sloupec „*“ by v úzkém panelu stlačil ostatní sloupce); záporná šířka = široký sloupec
            if (!double.IsNaN(c.Width)) col.Width = new DataGridLength(c.Width < 0 ? -c.Width * 320 : c.Width);
            var st = new Style(typeof(TextBlock));
            st.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(4, 2, 4, 2)));
            if (c.Right) st.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
            if (c.Mono) st.Setters.Add(new Setter(TextBlock.FontFamilyProperty, Mono));
            if (c.Wrap) st.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
            if (c.ColorPath != null) { st.Setters.Add(new Setter(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(c.ColorPath))); st.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold)); }
            col.ElementStyle = st;
            dg.Columns.Add(col);
        }
        return dg;
    }

    public static Border Empty(string text)
    {
        var b = new Border { Padding = new Thickness(14) };
        b.Child = Txt(text, 12, false, "KjTextDim", true); return b;
    }
}
