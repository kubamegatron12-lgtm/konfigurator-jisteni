using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Kj.Core;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.App;

public partial class MainWindow
{
    /* ================= paleta komponent ================= */
    public sealed record PalItem(string Key, string Label, string Sub, string Icon);
    List<(string, List<PalItem>)> PaletteGroups()
    {
        var sup3 = NET[S.PRJ.Supply].Ph == 3;
        return new()
        {
            ("Spotřebiče AC", LOAD.Where(kv => kv.Value.Cats.Contains(S.PRJ.Category)).Select(kv => new PalItem($"ac:{kv.Key}", kv.Value.Label, $"{(ACDEF[kv.Key].Net == 3 && sup3 ? "3f" : "1f")} · {F(ACDEF[kv.Key].Power, 1)} kW (výchozí)", kv.Value.Sym)).ToList()),
            ("Spotřebiče DC", DCT.Select(kv => new PalItem($"dc:{kv.Key}", kv.Value.Label, $"{J(kv.Value.U)} V DC · {J(kv.Value.Power)} W (výchozí)", kv.Value.Sym)).ToList()),
            ("Zdroje", new() { new PalItem("pv:pv", "FV elektrárna", "string, DC ochrany, střídač, AC vývod", "pv") }),
        };
    }
    void RenderPalette()
    {
        Palette.Items.Clear();
        foreach (var (g, list) in PaletteGroups())
        {
            var h = UiKit.Txt(g.ToUpperInvariant(), 11, true, "KjTextDim"); h.Margin = new Thickness(6, 10, 0, 4);
            Palette.Items.Add(new ListBoxItem { Content = h, IsEnabled = false, Focusable = false });
            foreach (var p in list)
            {
                var gr = new Grid { Margin = new Thickness(2, 2, 2, 2) };
                gr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) }); gr.ColumnDefinitions.Add(new ColumnDefinition());
                gr.Children.Add(new Image { Source = SceneRenderer.Icon(p.Icon), Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center });
                var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                tx.Children.Add(UiKit.Txt(p.Label, 12.5, false, "KjText")); tx.Children.Add(UiKit.Txt(p.Sub, 11, false, "KjTextFaint"));
                Grid.SetColumn(tx, 1); gr.Children.Add(tx);
                Palette.Items.Add(new ListBoxItem { Content = gr, Tag = p.Key, ToolTip = "Klepnutím vložit, tažením umístit do výkresu" });
            }
        }
    }
    Point? palDown; string? palKey;
    void PaletteDown(object sender, MouseButtonEventArgs e)
    {
        palDown = null; palKey = null;
        var li = ItemsControl.ContainerFromElement(Palette, (DependencyObject)e.OriginalSource) as ListBoxItem;
        if (li?.Tag is string key) { palDown = e.GetPosition(Palette); palKey = key; }
    }
    void PaletteMove(object sender, MouseEventArgs e)
    {
        if (palDown == null || palKey == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(Palette);
        if (Math.Abs(p.X - palDown.Value.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - palDown.Value.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var key = palKey; palDown = null; palKey = null;
        try { DragDrop.DoDragDrop(Palette, new DataObject(SheetView.DragFormat, key), DragDropEffects.Copy); } catch (Exception ex) { App.Log(ex); }
    }
    void PaletteUp(object sender, MouseButtonEventArgs e)
    {
        if (palKey == null) return;
        var k = palKey.Split(':'); palDown = null; palKey = null;
        if (k.Length == 2) AddItem(k[0], k[1]);
        Palette.SelectedIndex = -1;
    }

    /* ================= navigátor (strom zakázky) ================= */
    bool IsOpen(string k, bool def = true) => UI.Open.TryGetValue(k, out var v) ? v : def;
    TreeViewItem Node(string text, ImageSource? img, string? glyph, string? glyphBrush, string? key, bool open, object tag, bool bold = false, string? mark = null, string? sub = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (img != null) sp.Children.Add(new Image { Source = img, Width = 18, Height = 18, Margin = new Thickness(0, 0, 6, 0) });
        else if (glyph != null) { var g = UiKit.Glyph(glyph, 14, glyphBrush); g.Margin = new Thickness(0, 0, 6, 0); sp.Children.Add(g); }
        sp.Children.Add(UiKit.Txt(text, 12.5, bold, "KjText"));
        if (sub != null) { var s = UiKit.Txt("  " + sub, 11, false, "KjTextFaint"); sp.Children.Add(s); }
        if (mark != null) { var m = UiKit.Glyph(mark == "ok" ? "" : "", 11, mark == "ok" ? "KjOk" : "KjBad"); m.Margin = new Thickness(8, 0, 0, 0); sp.Children.Add(m); }
        var tvi = new TreeViewItem { Header = sp, IsExpanded = open, Tag = tag };
        if (key != null)
        {
            tvi.Expanded += (_, e) => { if (e.OriginalSource == tvi) { UI.Open[key] = true; SaveUi(); } };
            tvi.Collapsed += (_, e) => { if (e.OriginalSource == tvi) { UI.Open[key] = false; SaveUi(); } };
        }
        tvi.Selected += TreeSelected;
        return tvi;
    }
    bool treeBuilding;
    void RenderTree()
    {
        treeBuilding = true;
        try
        {
            var q = (FltVal.Text ?? "").Trim().ToLowerInvariant(); var fk = (FltKind.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            bool OkF(Item it) => (fk == "" || (fk == "bad" ? S.EV.TryGetValue(it.Id, out var e) && !e.Pass : it.Kind == fk)) && (q == "" || $"{Calc.BmkOf(it)} {it.Name} {Calc.LabelOf(it)}".ToLowerInvariant().Contains(q));
            Tree.Items.Clear();
            var ws = Node(S.WS.Name, null, "", "KjAccentText", "ws", IsOpen("ws"), "ws", true, null, $"{S.WS.Projects.Count} proj.");
            Tree.Items.Add(ws);
            for (int pi = 0; pi < S.WS.Projects.Count; pi++)
            {
                var p = S.WS.Projects[pi]; bool act = pi == S.WS.Active;
                string? mark = act && p.Items.Count > 0 ? (S.SUM.Bad.Count > 0 ? "bad" : "ok") : null;
                var pn = Node($"{S.Pcode(p, pi)}  {p.Name}", null, "", act ? "KjAccentText" : "KjTextDim", "p:" + p.Id, IsOpen("p:" + p.Id, act), $"prj:{pi}", act, mark);
                ws.Items.Add(pn);
                foreach (var (t, code, lab) in new[] { ("AC", "=AC", "Střídavý rozvod"), ("DC", "=DC", "Stejnosměrný rozvod") })
                {
                    int n = p.Items.Count(x => Calc.PageOf(x) == t);
                    var sn = Node($"{code}  {lab}", null, "", "KjWarn", $"s:{p.Id}:{t}", IsOpen($"s:{p.Id}:{t}"), $"page:{pi}:{t}");
                    pn.Items.Add(sn);
                    var pg = Node(t == "AC" ? "1  Hlavní rozvod AC" : "2  Rozvod DC", null, "", "KjBad", $"g:{p.Id}:{t}", IsOpen($"g:{p.Id}:{t}", act), $"page:{pi}:{t}", act && TAB == t, null, $"({n})");
                    sn.Items.Add(pg);
                    if (act)
                        foreach (var it in p.Items.Where(x => Calc.PageOf(x) == t && OkF(x)))
                        {
                            var ev = S.EV.GetValueOrDefault(it.Id);
                            var inode = Node($"{Calc.BmkOf(it)}  {it.Name}", SceneRenderer.Icon(Calc.IconOf(it)), null, null, null, false, $"item:{it.Id}", it.Id == SELID, ev == null ? null : ev.Pass ? "ok" : "bad");
                            inode.ContextMenu = ItemMenu(it.Id);
                            pg.Items.Add(inode);
                        }
                }
            }
            var kd = Node("Kmenová data", null, "", "KjAccentText", "kd", IsOpen("kd"), "kd");
            kd.Items.Add(Node("Datový portál", null, "\uE8F1", "KjBad", null, false, "tab:portal", TAB == "portal"));
            kd.Items.Add(Node("Správa artiklů", null, "\uE8F1", "KjBad", null, false, "tab:parts", TAB == "parts", null, $"({S.Store.Parts.Count})"));
            kd.Items.Add(Node("Aktualizace a ceníky", null, "", "KjBad", null, false, "tab:upd", TAB == "upd"));
            Tree.Items.Add(kd);
            NavTitle.Text = $"Navigátor – {S.WS.Name}";
        }
        finally { treeBuilding = false; }
    }
    ContextMenu ItemMenu(string id)
    {
        var cm = new ContextMenu();
        cm.Items.Add(Mi("Vlastnosti…", G_PROPS, () => { Select(id, true); OpenProps(id); }, "Enter"));
        cm.Items.Add(Mi("Duplikovat", G_COPY, () => DupItem(id), "Ctrl+D"));
        cm.Items.Add(Mi("Odstranit", G_DEL, () => RemoveItem(id), "Delete"));
        return cm;
    }
    void TreeSelected(object sender, RoutedEventArgs e)
    {
        if (treeBuilding || sender is not TreeViewItem tvi || e.OriginalSource != tvi) return;
        e.Handled = true;
        var tag = tvi.Tag as string ?? "";
        Dispatcher.BeginInvoke(new Action(() => TreeAction(tag, false)));
    }
    void TreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Tree.SelectedItem is TreeViewItem tvi && tvi.Tag is string tag && tvi.IsMouseOver)
        {
            if (tag.StartsWith("item:") || tag.StartsWith("prj:") || tag == "ws") { e.Handled = true; Dispatcher.BeginInvoke(new Action(() => TreeAction(tag, true))); }
        }
    }
    void TreeAction(string tag, bool dbl)
    {
        if (tag == "ws") { if (dbl) OpenWsProps(); return; }
        if (tag.StartsWith("prj:")) { int i = int.Parse(tag[4..]); SetActive(i, TAB == "DC" ? "DC" : "AC"); if (dbl) OpenPrjProps(); return; }
        if (tag.StartsWith("page:")) { var p = tag.Split(':'); SetActive(int.Parse(p[1]), p[2]); return; }
        if (tag.StartsWith("item:")) { var id = tag[5..]; Select(id, true); if (dbl) OpenProps(id); return; }
        if (tag.StartsWith("tab:")) ShowTab(tag[4..]);
    }

    /* ================= pravý panel: vyhodnocení ================= */
    void RenderRight()
    {
        var B = EvalBody; B.Children.Clear();
        var SUM = S.SUM; var sup = S.C.SupNet(); int n = S.PRJ.Items.Count;
        Verdict.Content = n > 0 ? (SUM.Bad.Count > 0 ? UiKit.Tag($"{SUM.Bad.Count} nevyhovuje", "bad") : UiKit.Tag("vyhovuje", "ok")) : null;
        B.Children.Add(UiKit.Category($"Projekt {S.Pcode(S.PRJ)} – souhrn"));
        var kv = new List<Kv>
        {
            new("Spotřebiče", $"{SUM.Ac.Count} AC · {SUM.Dc.Count} DC · {SUM.Pvs.Count} FV"),
            new("Instalovaný příkon AC", $"{F(SUM.Pac, 2)} kW", $"β {F(SUM.Beta)} → {F(SUM.Pac * SUM.Beta, 2)} kW"),
        };
        if (SUM.Pvs.Count > 0) kv.Add(new("FV výkon (AC)", $"{F(SUM.Ppv, 1)} kW"));
        kv.Add(new("Hlavní jistič", SUM.MainIn != null && SUM.Ac.Count > 0 ? $"{(sup.Ph == 3 ? "3P" : "1P")} {J(SUM.MainIn)} A" : "—", "orientačně, bez selektivity", true));
        foreach (var g in SUM.Groups.Where(g => g.Items.Count > 0)) kv.Add(new($"DC přípojnice {J(g.U)} V", $"{F(g.I, 1)} A", $"zdroj ≥ {F(g.Src, 1)} A"));
        kv.Add(new("Cena celkem s DPH", Czk(SUM.Tot.Vat), SUM.Tot.St == "ověřeno" ? "ověřené ceny" : SUM.Tot.St == "odhad" ? "obsahuje odhady" : "některá cena chybí", true));
        B.Children.Add(UiKit.KvGrid(kv));
        if (SUM.Ac.Count > 0)
        {
            var phs = sup.Ph == 3 ? new[] { "L1", "L2", "L3" } : new[] { "L1" };
            foreach (var p in phs) B.Children.Add(UiKit.Meter(new Meter($"Fáze {p} (Ib·β)", SUM.Lph[p] * SUM.Beta, SUM.MainIn ?? 1, $"{F(SUM.Lph[p] * SUM.Beta, 1)} A{(SUM.MainIn != null ? " / " + J(SUM.MainIn) + " A" : "")}")));
            if (sup.Ph == 3)
            {
                var vals = phs.Select(p => SUM.Lph[p]).ToList(); double mx = vals.Max(), asym = mx > 0 ? (mx - vals.Min()) / mx * 100 : 0;
                var t = UiKit.Txt($"Nesymetrie fází {F(asym, 0)} % (z proudů Ib bez β)", 11.5, false, "KjTextDim"); t.Margin = new Thickness(8, 2, 8, 4); B.Children.Add(t);
            }
        }
        B.Children.Add(UiKit.Category("Vybraný spotřebič"));
        var it = ById(SELID); var ev = it != null ? S.EV.GetValueOrDefault(it.Id) : null;
        if (it == null || ev == null)
        {
            B.Children.Add(UiKit.Empty(n > 0 ? "Klepnutím na spotřebič ve výkresu, v navigátoru nebo v seznamu zobrazíte jeho vyhodnocení, navržené přístroje s datasheety a ruční volbu. Dvojklikem otevřete vlastnosti."
                : "Projekt je prázdný – vložte spotřebiče z panelu Komponenty vlevo nebo z nabídky Vložit."));
            return;
        }
        var head = new DockPanel { Margin = new Thickness(8, 6, 8, 6) };
        var pb = new Button { Content = UiKit.Glyph(G_PROPS, 13), Padding = new Thickness(6, 2, 6, 2), MinHeight = 0, ToolTip = "Vlastnosti (Enter)", Focusable = false, Margin = new Thickness(6, 0, 0, 0) };
        pb.Click += (_, _) => OpenProps(it.Id); DockPanel.SetDock(pb, Dock.Right); head.Children.Add(pb);
        var vt = UiKit.Verdict(ev.Pass); DockPanel.SetDock(vt, Dock.Right); head.Children.Add(vt);
        var hs = new StackPanel { Orientation = Orientation.Horizontal };
        hs.Children.Add(new Image { Source = SceneRenderer.Icon(Calc.IconOf(it)), Width = 22, Height = 22, Margin = new Thickness(0, 0, 6, 0) });
        hs.Children.Add(UiKit.Txt(Calc.BmkOf(it), 13, true, "KjAccentText", false, UiKit.Mono));
        var nm = UiKit.Txt(it.Name, 13, true, "KjText"); nm.Margin = new Thickness(8, 0, 0, 0); hs.Children.Add(nm);
        head.Children.Add(hs); B.Children.Add(head);
        B.Children.Add(UiKit.KvGrid(ev.Kpis));
        foreach (var m in ev.Meters) B.Children.Add(UiKit.Meter(m));
        if (ev.Mfr != "") { var t = UiKit.Txt(ev.Mfr, 11.5, ev.MfrManual, ev.MfrManual ? "KjWarn" : "KjTextDim", true); t.Margin = new Thickness(8, 4, 8, 2); B.Children.Add(t); }
        B.Children.Add(UiKit.ShortMsgs(ev.Msgs));
        var id = it.Id;
        foreach (var d in ev.Reco) B.Children.Add(UiKit.DevBlockView(d, (k, v) => Override(id, k, v), OpenDatasheet, LiveSchrack, OpenUrl));
    }

    /* ================= dolní panel: zprávy, seznam, kusovník … ================= */
    static readonly (string id, string label)[] BT = { ("msg", "Správa zpráv"), ("list", "Seznam spotřebičů"), ("bom", "Kusovník"), ("norm", "Vodiče dle norem"), ("dcc", "DC složka"), ("cmp", "Srovnání výrobců"), ("extra", "Doplňkové artikly") };
    sealed class MsgRow { public string Ic { get; set; } = ""; public Brush? Color { get; set; } public string Who { get; set; } = ""; public string T { get; set; } = ""; public string P { get; set; } = ""; public string Std { get; set; } = ""; public string Id { get; set; } = ""; }
    sealed class ListRow { public string Id { get; set; } = ""; public string Bmk { get; set; } = ""; public string Name { get; set; } = ""; public string Kind { get; set; } = ""; public string Net { get; set; } = ""; public string Phase { get; set; } = ""; public string P { get; set; } = ""; public string Ib { get; set; } = ""; public string Prot { get; set; } = ""; public string Rcd { get; set; } = ""; public string Cab { get; set; } = ""; public string L { get; set; } = ""; public string Du { get; set; } = ""; public string State { get; set; } = ""; public Brush? StateColor { get; set; } public string Price { get; set; } = ""; }

    void RenderBottom()
    {
        if (!UI.Bottom && UI.Drawing) { SyncToolbar(); return; }
        if (!BT.Any(b => b.id == UI.Btab)) UI.Btab = "msg";
        var dp = new DockPanel();
        // záložky
        var tabs = new DockPanel { LastChildFill = false, Margin = new Thickness(4, 3, 4, 0) };
        var close = new Button { Content = UiKit.Glyph("", 10), Padding = new Thickness(6, 3, 6, 3), MinHeight = 0, MinWidth = 0, Background = Brushes.Transparent, BorderThickness = new Thickness(0), ToolTip = "Zavřít panel", Focusable = false };
        close.Click += (_, _) => { if (!UI.Drawing) SetDrawing(true); UI.Bottom = false; ApplyLayout(); SaveUi(); BuildMenu(); };
        DockPanel.SetDock(close, Dock.Right); tabs.Children.Add(close);
        foreach (var (id, label) in BT)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            if (id == "msg") sp.Children.Add(UiKit.Tag(S.SUM.Err > 0 ? S.SUM.Err.ToString() : S.SUM.Warn.ToString(), S.SUM.Err > 0 ? "bad" : S.SUM.Warn > 0 ? "warn" : "ok"));
            if (id == "list") sp.Children.Add(UiKit.Tag(S.PRJ.Items.Count.ToString(), "none"));
            if (id == "extra" && S.PRJ.Extra.Count > 0) sp.Children.Add(UiKit.Tag(S.PRJ.Extra.Count.ToString(), "none"));
            var tb = new RadioButton { Content = sp, GroupName = "btabs", IsChecked = UI.Btab == id, Margin = new Thickness(0, 0, 4, 0), Padding = new Thickness(8, 3, 8, 3) };
            tb.SetResourceReference(StyleProperty, typeof(ToggleButton));
            var tid = id; tb.Checked += (_, _) => { if (UI.Btab != tid) { UI.Btab = tid; RenderBottom(); SaveUi(); } };
            DockPanel.SetDock(tb, Dock.Left); tabs.Children.Add(tb);
        }
        DockPanel.SetDock(tabs, Dock.Top); dp.Children.Add(tabs);
        var sep = new Border { Height = 1, Margin = new Thickness(0, 3, 0, 0) }; sep.SetResourceReference(Border.BackgroundProperty, "KjBorder"); DockPanel.SetDock(sep, Dock.Top); dp.Children.Add(sep);
        FrameworkElement body;
        try { body = BottomBody(UI.Btab); } catch (Exception e) { App.Log(e); body = UiKit.Empty("Panel nelze zobrazit: " + e.Message); }
        dp.Children.Add(body);
        bottomHost.Child = dp;
        SyncToolbar();
    }

    FrameworkElement Tool(params UIElement[] els)
    {
        var sp = new WrapPanel { Margin = new Thickness(6, 4, 6, 4), VerticalAlignment = VerticalAlignment.Center };
        foreach (var e in els) { if (e is FrameworkElement fe) { fe.Margin = new Thickness(0, 0, 8, 0); fe.VerticalAlignment = VerticalAlignment.Center; } sp.Children.Add(e); }
        return sp;
    }

    FrameworkElement BottomBody(string tab)
    {
        var it = ById(SELID); var ev = it != null ? S.EV.GetValueOrDefault(it.Id) : null;
        var dp = new DockPanel();
        switch (tab)
        {
            case "msg":
                {
                    var only = new CheckBox { Content = "Jen chyby a upozornění", IsChecked = UI.OnlyBad };
                    only.Click += (_, _) => { UI.OnlyBad = only.IsChecked == true; RenderBottom(); SaveUi(); };
                    var tl = Tool(only, UiKit.Txt($"{S.SUM.Err} chyb · {S.SUM.Warn} upozornění · {S.PRJ.Items.Count} spotřebičů", 12, false, "KjTextDim"));
                    DockPanel.SetDock(tl, Dock.Top); dp.Children.Add(tl);
                    var SEV = new Dictionary<string, int> { ["bad"] = 0, ["warn"] = 1, ["info"] = 2, ["ok"] = 3 };
                    var rows = S.PRJ.Items.SelectMany(x => (S.EV.GetValueOrDefault(x.Id)?.Msgs ?? new()).Where(m => !UI.OnlyBad || m.Cls is "bad" or "warn").Select(m => (x, m)))
                        .OrderBy(r => SEV.GetValueOrDefault(r.m.Cls, 2))
                        .Select(r => new MsgRow { Ic = UiKit.MsgGlyph(r.m.Cls), Color = Theme.Status(r.m.Cls), Who = $"{Calc.BmkOf(r.x)} {r.x.Name}", T = r.m.T, P = r.m.P, Std = r.m.Std, Id = r.x.Id }).ToList();
                    if (rows.Count == 0) { dp.Children.Add(UiKit.Empty("Žádné zprávy.")); break; }
                    var dg = UiKit.Table(new UiKit.Col[] { new("", "Ic", 30, ColorPath: "Color"), new("Spotřebič", "Who", 200), new("Kontrola", "T", 200), new("Popis", "P", -1, Wrap: true), new("Norma", "Std", 200) });
                    ((DataGridTextColumn)dg.Columns[0]).ElementStyle.Setters.Add(new Setter(TextBlock.FontFamilyProperty, UiKit.IconFont));
                    dg.ItemsSource = rows;
                    dg.SelectionChanged += (_, _) => { if (dg.SelectedItem is MsgRow r && r.Id != SELID) Dispatcher.BeginInvoke(new Action(() => Select(r.Id, true))); };
                    dg.MouseDoubleClick += (_, _) => { if (dg.SelectedItem is MsgRow r) OpenProps(r.Id); };
                    dp.Children.Add(dg);
                    break;
                }
            case "list":
                {
                    var bPal = new Button { Content = "Komponenty" }; bPal.Click += (_, _) => { UI.Nav = true; ApplyLayout(); BuildMenu(); };
                    var bDraw = new Button { Content = UI.Drawing ? "Skrýt výkres" : "Zobrazit výkres" }; bDraw.Click += (_, _) => SetDrawing(!UI.Drawing);
                    var tl = Tool(bPal, bDraw, UiKit.Txt("Klepnutím vyberete, dvojklikem otevřete vlastnosti. Spotřebiče lze vkládat a upravovat i se skrytým výkresem.", 11.5, false, "KjTextDim"));
                    DockPanel.SetDock(tl, Dock.Top); dp.Children.Add(tl);
                    var rows = S.PRJ.Items.Select(x =>
                    {
                        var e = S.EV.GetValueOrDefault(x.Id); var sh = e?.Short ?? new ShortInfo();
                        var pr = e != null && e.Bom.Count > 0 ? Pr.Sum(e.Bom.Select(l => l.Pr.Mul(l.Q)).ToArray()) : Pr.None;
                        return new ListRow
                        {
                            Id = x.Id, Bmk = Calc.BmkOf(x), Name = x.Name, Kind = Calc.LabelOf(x), Net = x.Kind == "dc" ? $"{J(x.U)} V DC" : NetOf(x.Kind == "pv" ? x.AcNet : x.Network).Short,
                            Phase = x.Kind == "dc" ? "L+ / L−" : e?.Phase == "L1L2L3" ? "L1–L3" : e?.Phase ?? "", P = F(e?.P, 2), Ib = F(e?.Ib, 1), Prot = sh.Prot, Rcd = sh.Rcd, Cab = sh.Cab,
                            L = F(x.Kind == "pv" ? x.AcLen : x.Length, 0), Du = sh.Du != null ? F(sh.Du) + " %" : "—", State = e != null && e.Pass ? "vyhovuje" : "nevyhovuje", StateColor = Theme.Status(e != null && e.Pass ? "ok" : "bad"), Price = Czk(pr.Vat),
                        };
                    }).ToList();
                    if (rows.Count == 0) { dp.Children.Add(UiKit.Empty("Projekt neobsahuje žádné spotřebiče – vložte je z panelu Komponenty vlevo.")); break; }
                    var dg = UiKit.Table(new UiKit.Col[] { new("BMK", "Bmk", 70, Mono: true), new("Popis", "Name", 190), new("Druh", "Kind", 180), new("Připojení", "Net", 170), new("Fáze", "Phase", 60), new("P [kW]", "P", 70, true), new("Ib [A]", "Ib", 64, true),
                        new("Jištění", "Prot", 110, Mono: true), new("Chránič", "Rcd", 110, Mono: true), new("Kabel", "Cab", 170, Mono: true), new("L [m]", "L", 56, true), new("ΔU", "Du", 70, true), new("Stav", "State", 96, ColorPath: "StateColor"), new("Cena s DPH", "Price", 100, true) });
                    dg.ItemsSource = rows;
                    var sel = rows.FirstOrDefault(r => r.Id == SELID); if (sel != null) dg.SelectedItem = sel;
                    dg.SelectionChanged += (_, _) => { if (dg.SelectedItem is ListRow r && r.Id != SELID) Dispatcher.BeginInvoke(new Action(() => Select(r.Id, true))); };
                    dg.MouseDoubleClick += (_, _) => { if (dg.SelectedItem is ListRow r) OpenProps(r.Id); };
                    dg.ContextMenuOpening += (_, e) => { if (dg.SelectedItem is ListRow r) dg.ContextMenu = ItemMenu(r.Id); else e.Handled = true; };
                    dg.ContextMenu = new ContextMenu();
                    dp.Children.Add(dg);
                    break;
                }
            case "bom": return BomView();
            case "extra": return ExtraView();
            case "norm":
                {
                    if (ev?.Norm == null) { dp.Children.Add(UiKit.Empty(ev == null ? "Vyberte spotřebič – zobrazí se normativní typy a průřezy vodičů pro jeho vedení." : "Pro FV systém je stringový kabel H1Z2Z2-K dimenzován podle ČSN EN 50618 – viz vyhodnocení vpravo.")); break; }
                    var note = UiKit.Txt(ev.Norm.Note, 11.5, false, "KjTextDim", true); note.Margin = new Thickness(8, 6, 8, 6); DockPanel.SetDock(note, Dock.Bottom); dp.Children.Add(note);
                    var dg = UiKit.Table(new UiKit.Col[] { new("Typ vodiče", "Type", 170, Mono: true), new("Materiál / izolace", "MatIns", 120), new("Min. průřez", "S", 90, true), new("Iz,kor", "Izk", 80, true), new("ΔU", "Du", 70, true), new("+1 stupeň", "Up", 130, true), new("Třída vodiče · norma · použití", "Info", -1, Wrap: true) });
                    dg.ItemsSource = ev.Norm.Rows.Select(r => new { Type = r.Type, r.MatIns, S = r.Bad ? "nevyhovuje do 120 mm²" : r.S, r.Izk, r.Du, r.Up, r.Info }).ToList();
                    dp.Children.Add(dg);
                    break;
                }
            case "dcc":
                {
                    if (ev == null || ev.Kind != "ac") { dp.Children.Add(UiKit.Empty("Vyberte AC spotřebič – zobrazí se očekávaná DC složka reziduálního proudu a požadovaný typ RCD.")); break; }
                    var sp = new StackPanel();
                    foreach (var m in ev.DcInfo)
                    {
                        var g = new Grid { Margin = new Thickness(8, 6, 8, 2) };
                        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        g.Children.Add(UiKit.MsgIcon(m.Cls));
                        var tx = new StackPanel(); tx.Children.Add(UiKit.Txt(m.T, 12.5, true, "KjText", true)); tx.Children.Add(UiKit.Txt(m.P, 12, false, "KjTextDim", true)); Grid.SetColumn(tx, 1); g.Children.Add(tx);
                        var st = UiKit.Txt(m.Std, 11, false, "KjTextFaint"); Grid.SetColumn(st, 2); g.Children.Add(st);
                        sp.Children.Add(g);
                    }
                    var note = UiKit.Txt(ev.DcNote, 11.5, false, "KjTextDim", true); note.Margin = new Thickness(36, 8, 8, 8); sp.Children.Add(note);
                    dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
                    break;
                }
            case "cmp":
                {
                    if (ev == null || ev.Kind != "ac") { dp.Children.Add(UiKit.Empty("Vyberte AC spotřebič – zobrazí se srovnání výrobců (cena, vypínací schopnost, vyhovění).")); break; }
                    var dg = UiKit.Table(new UiKit.Col[] { new("Výrobce", "M", 140), new("Jištění", "Prot", 150, Mono: true), new("Icn", "Icn", 60, true), new("Chránič", "Rcd", 150, Mono: true), new("Kabel", "Cab", 170, Mono: true), new("Cena s DPH", "Total", 110, true), new("Ceny", "Pst", 100), new("Stav", "State", 100, ColorPath: "StateColor") });
                    dg.ItemsSource = ev.Cmp.Select(x => new
                    {
                        M = x.M + (x.Manual ? " (ruční)" : ""), x.Prot, Icn = $"{J(x.Icn)} kA", Rcd = x.RcdMissing ? "chybí" : x.Rcd, x.Cab, Total = Czk(x.Total),
                        Pst = x.Pst == "ověřeno" ? "ověřená cena" : x.Pst == "odhad" ? "odhad" : "cena chybí", State = x.Pass ? (x.Chosen ? "zvoleno" : "vyhovuje") : "nevyhovuje", StateColor = Theme.Status(x.Pass ? "ok" : "bad"),
                    }).ToList();
                    dp.Children.Add(dg);
                    break;
                }
        }
        return dp;
    }

    void BomWs()
    {
        UI.BomScope = S.WS.Projects.Count > 1 ? "ws" : "prj"; UI.Bottom = false; OpenBottom("bom");
        if (S.WS.Projects.Count < 2) Status("Zakázka obsahuje jediný projekt – souhrnný kusovník odpovídá kusovníku projektu");
    }
}
