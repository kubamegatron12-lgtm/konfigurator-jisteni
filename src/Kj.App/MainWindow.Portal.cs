using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Kj.Core;
using Microsoft.Win32;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.App;

/// <summary>Datový portál (výrobci, vyhledávání, detail artiklu, seznam stahování) a správa artiklů.</summary>
public partial class MainWindow
{
    /* ================= stav portálu ================= */
    string portalView = "mfr";             // mfr / list / dl
    string portalMfr = "", portalGroup = "";
    PortalEntry? portalSel;
    readonly TextBox portalQ = new() { Width = 260, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Typové nebo objednací číslo, popis, řada (více slov = všechna musí odpovídat)" };
    readonly ContentControl portalBody = new();
    readonly ToggleButton pvMfr = new(), pvList = new(), pvDl = new();
    readonly CheckBox pfDoc = new() { Content = "S datovým listem" }, pfPrice = new() { Content = "S cenou" }, pfLocal = new() { Content = "Ve správě artiklů" }, pfVer = new() { Content = "Ověřené kódy" };
    readonly ComboBox pfMfr = new(), pfGroup = new();
    readonly DataGrid portalGrid = UiKit.Table(Array.Empty<UiKit.Col>());
    readonly ContentControl portalDetail = new();
    readonly TextBlock portalInfo = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    readonly Border syncBanner = new() { Padding = new Thickness(10, 6, 10, 6), Visibility = Visibility.Collapsed };
    bool portalBuilding;

    public sealed class PortalRow
    {
        public PortalEntry E { get; set; } = null!;
        public string Local { get; set; } = "";
        public string Mfr => E.Mfr;
        public string Art { get; set; } = "";
        public string Code => E.Code;
        public string Ord => E.Ord;
        public string Desc { get; set; } = "";
        public string Group => E.Group;
        public string Price { get; set; } = "";
        public string St { get; set; } = "";
        public Brush? StColor { get; set; }
    }

    DockPanel? portalRoot;
    Window? portalWin;
    /// <summary>Datový portál v samostatném okně (zavřením okna se vrátí jako záložka).</summary>
    void UndockPortal()
    {
        if (portalRoot == null) return;
        if (portalWin != null) { portalWin.Activate(); return; }
        tabPortal.Content = UiKit.Empty("Datový portál je otevřený v samostatném okně. Zavřením okna se vrátí sem jako záložka.");
        portalWin = new Window { Title = $"Datový portál – {APP_NAME}", Owner = this, Width = Math.Min(1300, SystemParameters.WorkArea.Width - 60), Height = Math.Min(860, SystemParameters.WorkArea.Height - 60), WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = portalRoot, Icon = Icon, ShowInTaskbar = true };
        portalWin.Closed += (_, _) => { portalWin.Content = null; portalWin = null; tabPortal.Content = portalRoot; if (TAB != "portal") ShowTab("AC"); };
        portalWin.Show(); RenderPortal();
        if (TAB == "portal") ShowTab("AC");
    }

    FrameworkElement BuildPortalView()
    {
        var root = new DockPanel(); root.SetResourceReference(Panel.BackgroundProperty, "KjPaneBg"); portalRoot = root;
        // navigační lišta
        var nav = new DockPanel { Margin = new Thickness(8, 6, 8, 6), LastChildFill = false };
        var title = UiKit.Txt("Datový portál", 15, true, "KjText"); title.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(title, Dock.Left); nav.Children.Add(title);
        ToggleButton NavBtn(ToggleButton b, string glyph, string text, string view)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal }; sp.Children.Add(UiKit.Glyph(glyph, 14)); sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0) });
            b.Content = sp; b.Margin = new Thickness(0, 0, 4, 0); b.Click += (_, _) => { portalView = view; RenderPortal(); };
            DockPanel.SetDock(b, Dock.Left); nav.Children.Add(b); return b;
        }
        NavBtn(pvMfr, "\uE8F1", "Výrobci", "mfr"); NavBtn(pvList, "\uE8FD", "Artikly", "list"); NavBtn(pvDl, "\uE896", "Seznam stahování", "dl");
        var search = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        search.Children.Add(UiKit.Glyph("\uE721", 14)); portalQ.Margin = new Thickness(6, 0, 0, 0); search.Children.Add(portalQ);
        DockPanel.SetDock(search, Dock.Left); nav.Children.Add(search);
        portalQ.TextChanged += (_, _) => { if (portalBuilding) return; if (portalView == "mfr" && portalQ.Text.Trim() != "") portalView = "list"; RenderPortal(); };
        DockPanel.SetDock(portalInfo, Dock.Left); nav.Children.Add(portalInfo);
        var undock = UiKit.IconButton("\uE8A7", null, "Otevřít datový portál v samostatném okně / vrátit jako záložku"); undock.Click += (_, _) => { if (portalWin != null) portalWin.Close(); else UndockPortal(); };
        DockPanel.SetDock(undock, Dock.Right); nav.Children.Add(undock);
        portalInfo.SetResourceReference(TextBlock.ForegroundProperty, "KjTextDim");
        DockPanel.SetDock(nav, Dock.Top); root.Children.Add(nav);
        syncBanner.SetResourceReference(Border.BackgroundProperty, "KjInfoBg");
        DockPanel.SetDock(syncBanner, Dock.Top); root.Children.Add(syncBanner);
        var sep = new Border { Height = 1 }; sep.SetResourceReference(Border.BackgroundProperty, "KjBorder"); DockPanel.SetDock(sep, Dock.Top); root.Children.Add(sep);
        root.Children.Add(portalBody);

        // filtry
        foreach (var cb in new[] { pfDoc, pfPrice, pfLocal, pfVer }) cb.Click += (_, _) => RenderPortal();
        pfMfr.SelectionChanged += (_, _) => { if (portalBuilding) return; portalMfr = (pfMfr.SelectedItem as ComboBoxItem)?.Tag as string ?? ""; RenderPortal(); };
        pfGroup.SelectionChanged += (_, _) => { if (portalBuilding) return; portalGroup = (pfGroup.SelectedItem as ComboBoxItem)?.Tag as string ?? ""; RenderPortal(); };
        portalGrid.SelectionMode = DataGridSelectionMode.Extended;
        portalGrid.SelectionChanged += (_, _) => { portalSel = (portalGrid.SelectedItem as PortalRow)?.E; RenderPortalDetail(); };
        portalGrid.MouseDoubleClick += (_, e) => { if (portalSel != null && e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(portalGrid, d) is DataGridRow) PortalInsertOrAssign(portalSel); };
        portalGrid.PreviewMouseLeftButtonDown += (_, e) => { gridDragStart = e.GetPosition(portalGrid); gridDragRow = ItemsControl.ContainerFromElement(portalGrid, (DependencyObject)e.OriginalSource) as DataGridRow; };
        portalGrid.PreviewMouseMove += PortalGridDrag;
        portalGrid.ContextMenuOpening += (_, e) => { if (portalSel == null) { e.Handled = true; return; } portalGrid.ContextMenu = PartMenu(SelectedEntries()); };
        portalGrid.ContextMenu = new ContextMenu();
        return root;
    }

    Point? gridDragStart; DataGridRow? gridDragRow;
    void PortalGridDrag(object sender, MouseEventArgs e)
    {
        if (gridDragStart == null || gridDragRow == null || e.LeftButton != MouseButtonState.Pressed) return;
        var p = e.GetPosition(portalGrid);
        if (Math.Abs(p.X - gridDragStart.Value.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y - gridDragStart.Value.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (gridDragRow.Item is not PortalRow r) return;
        gridDragStart = null;
        try { DragDrop.DoDragDrop(portalGrid, new DataObject(SheetView.PartFormat, r.E.Key), DragDropEffects.Copy); } catch (Exception ex) { App.Log(ex); }
    }

    List<PortalEntry> SelectedEntries() => portalGrid.SelectedItems.OfType<PortalRow>().Select(r => r.E).ToList();

    IEnumerable<PortalEntry> PortalFiltered()
    {
        var q = portalQ.Text ?? "";
        return Portal.All(S.DB).Where(e =>
            (portalMfr == "" || e.Mfr == portalMfr) && (portalGroup == "" || e.Group == portalGroup) && Portal.Match(e, q)
            && (pfDoc.IsChecked != true || Db.DsLinks(e.D).Count > 0) && (pfPrice.IsChecked != true || e.D.Price != null)
            && (pfLocal.IsChecked != true || S.DB.LocalKeys.Contains(e.Key)) && (pfVer.IsChecked != true || (e.D.Ver != "klíč" && e.D.Ver != "")));
    }

    PortalRow Row(PortalEntry e)
    {
        var pr = Portal.Price(S.DB, e);
        return new PortalRow
        {
            E = e, Local = S.DB.LocalKeys.Contains(e.Key) ? "✓" : "", Art = Portal.ArticleNo(e), Desc = Portal.Describe(e), Price = Czk(pr.Vat),
            St = pr.St switch { "ověřeno" => "ověřená cena", "vaše" => "vaše cena", "odhad" => "odhad", _ => "cena chybí" }, StColor = Theme.Status(pr.St switch { "ověřeno" => "ok", "vaše" => "info", "odhad" => "warn", _ => "bad" }),
        };
    }

    void RenderPortal()
    {
        if (S?.DB == null) return;
        portalBuilding = true;
        try
        {
            pvMfr.IsChecked = portalView == "mfr"; pvList.IsChecked = portalView == "list"; pvDl.IsChecked = portalView == "dl";
            ((TextBlock)((StackPanel)pvDl.Content).Children[1]).Text = $"Seznam stahování ({S.Store.Downloads.Count})";
            var diffs = S.SyncDiffs();
            if (diffs.Count > 0)
            {
                var sp = new DockPanel();
                var b = new Button { Content = "Synchronizovat…", Margin = new Thickness(10, 0, 0, 0) }; b.Click += (_, _) => SyncDialog(); DockPanel.SetDock(b, Dock.Right); sp.Children.Add(b);
                sp.Children.Add(UiKit.Txt($"{diffs.Count} artiklů ve správě artiklů se liší od aktuálních dat portálu (objednací číslo, cena nebo technická data).", 12, false, "KjInfo", true));
                syncBanner.Child = sp; syncBanner.Visibility = Visibility.Visible;
            }
            else syncBanner.Visibility = Visibility.Collapsed;
            portalBody.Content = portalView switch { "mfr" => PortalMfrView(), "dl" => PortalDlView(), _ => PortalListView() };
        }
        finally { portalBuilding = false; }
    }

    /* ----- výrobci ----- */
    FrameworkElement PortalMfrView()
    {
        var all = Portal.All(S.DB).ToList();
        portalInfo.Text = $"{all.Count} artiklů · {all.Select(e => e.Mfr).Distinct().Count()} výrobců · {S.Store.Parts.Count} ve správě artiklů";
        var wp = new WrapPanel { Margin = new Thickness(8) };
        foreach (var g in all.GroupBy(e => e.Mfr).OrderBy(g => g.Key == "Kabely (obecné)" ? 1 : 0).ThenBy(g => g.Key))
        {
            var sp = new StackPanel { Width = 230 };
            sp.Children.Add(UiKit.Txt(g.Key, 16, true, "KjText"));
            sp.Children.Add(UiKit.Txt($"{g.Count()} artiklů · {g.Count(e => S.DB.LocalKeys.Contains(e.Key))} ve správě artiklů", 11.5, false, "KjTextDim"));
            var groups = g.GroupBy(e => e.Group).Select(x => $"{x.Key} ({x.Count()})");
            var gt = UiKit.Txt(string.Join("\n", groups), 11.5, false, "KjText", true); gt.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(gt);
            int doc = g.Count(e => Db.DsLinks(e.D).Count > 0), price = g.Count(e => e.D.Price != null);
            var info = UiKit.Txt($"datové listy {doc}/{g.Count()} · ceny {price}/{g.Count()}", 11, false, "KjTextFaint"); info.Margin = new Thickness(0, 6, 0, 0); sp.Children.Add(info);
            var tile = new Button { Content = sp, Margin = new Thickness(6), Padding = new Thickness(12, 10, 12, 10), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top, MinHeight = 150 };
            var m = g.Key; tile.Click += (_, _) => { portalMfr = m; portalGroup = ""; portalView = "list"; RenderPortal(); };
            wp.Children.Add(tile);
        }
        return new ScrollViewer { Content = wp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    /* ----- seznam artiklů s filtry a detailem ----- */
    FrameworkElement PortalListView()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(portalDetailW, 220, 700)), MinWidth = 220 });
        var all = Portal.All(S.DB).ToList();
        pfMfr.Items.Clear(); pfMfr.Items.Add(new ComboBoxItem { Content = "Všichni výrobci", Tag = "" });
        foreach (var m in all.Select(e => e.Mfr).Distinct().OrderBy(x => x)) pfMfr.Items.Add(new ComboBoxItem { Content = m, Tag = m });
        pfMfr.SelectedItem = pfMfr.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == portalMfr) ?? pfMfr.Items[0];
        pfGroup.Items.Clear(); pfGroup.Items.Add(new ComboBoxItem { Content = "Všechny skupiny", Tag = "" });
        foreach (var gname in all.Where(e => portalMfr == "" || e.Mfr == portalMfr).Select(e => e.Group).Distinct().OrderBy(x => x)) pfGroup.Items.Add(new ComboBoxItem { Content = gname, Tag = gname });
        pfGroup.SelectedItem = pfGroup.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == portalGroup) ?? pfGroup.Items[0];
        if (pfGroup.SelectedIndex == 0) portalGroup = "";
        var list = PortalFiltered().ToList();
        portalInfo.Text = $"{list.Count} artiklů{(portalMfr != "" ? " · " + portalMfr : "")}{(portalGroup != "" ? " · " + portalGroup : "")}";
        var lp = new DockPanel();
        // filtry
        var filt = new WrapPanel { Margin = new Thickness(6, 4, 6, 0) };
        pfMfr.MinWidth = 150; pfGroup.MinWidth = 190;
        foreach (var c in new FrameworkElement[] { pfMfr, pfGroup, pfDoc, pfPrice, pfVer, pfLocal }) { (c.Parent as Panel)?.Children.Remove(c); c.Margin = new Thickness(0, 2, 10, 2); c.VerticalAlignment = VerticalAlignment.Center; filt.Children.Add(c); }
        var reset = new Button { Content = "Zrušit filtry", Margin = new Thickness(0, 2, 0, 2) };
        reset.Click += (_, _) => { portalMfr = ""; portalGroup = ""; portalQ.Text = ""; foreach (var cb in new[] { pfDoc, pfPrice, pfLocal, pfVer }) cb.IsChecked = false; RenderPortal(); };
        filt.Children.Add(reset);
        DockPanel.SetDock(filt, Dock.Top); lp.Children.Add(filt);
        // akce
        var tools = new WrapPanel { Margin = new Thickness(6, 2, 6, 4) };
        Button TB(string glyph, string text, string tip, Action a) { var b = UiKit.IconButton(glyph, text, tip); b.Click += (_, _) => { try { a(); } catch (Exception ex) { App.Log(ex); Status("Chyba: " + ex.Message); } }; tools.Children.Add(b); return b; }
        TB("\uE710", "Vložit do projektu", "Vložit vybraný artikl do projektu (doplňková položka kusovníku)", () => { if (portalSel != null) InsertPart(portalSel.Key); else Status("Vyberte artikl"); });
        TB("\uE8F4", "Přiřadit spotřebiči", "Přiřadit vybraný artikl vybranému spotřebiči jako ruční volbu", () => { if (portalSel == null) Status("Vyberte artikl"); else if (SELID == null) Status("Nejprve vyberte spotřebič ve výkresu nebo v seznamu"); else AssignPartTo(SELID, portalSel.Key); });
        TB("\uE896", "Importovat…", "Importovat vybrané artikly do správy artiklů", () => ImportDialog(SelectedEntries()));
        TB("\uE8B5", "Do seznamu stahování", "Přidat vybrané artikly do seznamu stahování", () => AddToDownloads(SelectedEntries()));
        TB("\uE9F9", "Obchodní data…", "Uložit obchodní data vybraných artiklů (CSV)", () => SaveCommercial(SelectedEntries().Count > 0 ? SelectedEntries() : list));
        DockPanel.SetDock(tools, Dock.Top); lp.Children.Add(tools);
        var help = UiKit.Txt("Dvojklik nebo nabídka (pravé tlačítko): vložit do projektu, nebo přiřadit vybranému spotřebiči. Řádek lze přetáhnout na větev spotřebiče ve výkresu.", 11, false, "KjTextDim", true);
        help.Margin = new Thickness(8, 2, 8, 4); DockPanel.SetDock(help, Dock.Bottom); lp.Children.Add(help);
        portalGrid.Columns.Clear();
        var tmp = UiKit.Table(new UiKit.Col[] { new("✓", "Local", 28), new("Výrobce", "Mfr", 110), new("Číslo artiklu", "Art", 170, Mono: true), new("Obj. číslo", "Ord", 105, Mono: true), new("Popis", "Desc", 300), new("Skupina produktů", "Group", 170), new("Cena s DPH", "Price", 90, true), new("Cena", "St", 95, ColorPath: "StColor") });
        foreach (var c in tmp.Columns.ToList()) { tmp.Columns.Remove(c); portalGrid.Columns.Add(c); }
        var rows = list.Take(3000).Select(Row).ToList();
        var keep = portalSel?.Key;
        (portalGrid.Parent as Panel)?.Children.Remove(portalGrid);
        portalGrid.ItemsSource = rows;
        var sel = keep != null ? rows.FirstOrDefault(r => r.E.Key == keep) : null;
        if (sel != null) { portalGrid.SelectedItem = sel; portalGrid.ScrollIntoView(sel); } else portalSel = null;
        lp.Children.Add(portalGrid);
        grid.Children.Add(lp);
        var split = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch }; split.SetResourceReference(Control.BackgroundProperty, "KjBorder");
        split.DragCompleted += (_, _) => portalDetailW = grid.ColumnDefinitions[2].ActualWidth;
        Grid.SetColumn(split, 1); grid.Children.Add(split);
        (portalDetail.Parent as ContentControl)?.SetValue(ContentControl.ContentProperty, null);
        var dsv = new ScrollViewer { Content = portalDetail, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetColumn(dsv, 2); grid.Children.Add(dsv);
        RenderPortalDetail();
        return grid;
    }
    double portalDetailW = 340;

    /* ----- detail artiklu ----- */
    void RenderPortalDetail()
    {
        var e = portalSel;
        if (e == null) { portalDetail.Content = UiKit.Empty("Vyberte artikl v seznamu – zobrazí se jeho vlastnosti, náhled značky, dokumenty a příslušenství."); return; }
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        var head = new StackPanel { Margin = new Thickness(10, 8, 10, 4) };
        head.Children.Add(UiKit.Txt(e.Code, 15, true, "KjAccentText", false, UiKit.Mono));
        head.Children.Add(UiKit.Txt(Portal.Describe(e), 12.5, false, "KjText", true));
        var tags = new WrapPanel { Margin = new Thickness(-4, 4, 0, 0) };
        tags.Children.Add(UiKit.Tag(e.Mfr, "none"));
        if (S.DB.LocalKeys.Contains(e.Key)) tags.Children.Add(UiKit.Tag("ve správě artiklů", "ok"));
        tags.Children.Add(UiKit.PriceTag(Portal.Price(S.DB, e).St));
        head.Children.Add(tags); sp.Children.Add(head);
        // náhled značky
        var img = PartPreview(e);
        if (img != null)
        {
            var bd = new Border { Margin = new Thickness(10, 6, 10, 6), Height = 120, Padding = new Thickness(8), BorderThickness = new Thickness(1), Child = new Image { Source = img, Stretch = Stretch.Uniform } };
            bd.SetResourceReference(Border.BorderBrushProperty, "KjBorder"); bd.SetResourceReference(Border.BackgroundProperty, "KjWork");
            sp.Children.Add(bd);
        }
        // akce
        var act = new WrapPanel { Margin = new Thickness(6, 2, 6, 4) };
        Button A(string glyph, string text, Action a) { var b = UiKit.LinkButton(glyph, text); b.Click += (_, _) => { try { a(); } catch (Exception ex) { App.Log(ex); Status("Chyba: " + ex.Message); } }; act.Children.Add(b); return b; }
        A("\uE710", "Vložit do projektu", () => InsertPart(e.Key));
        A("\uE8F4", "Přiřadit spotřebiči", () => { if (SELID == null) Status("Nejprve vyberte spotřebič"); else AssignPartTo(SELID, e.Key); });
        A("\uE896", "Importovat…", () => ImportDialog(new() { e }));
        A("\uE8B5", "Do seznamu stahování", () => AddToDownloads(new() { e }));
        A("\uE9F9", "Obchodní data…", () => SaveCommercial(new() { e }));
        A("\uE8EC", "Vlastní cena…", () => EditPartPrice(e));
        sp.Children.Add(act);
        sp.Children.Add(UiKit.Category("Vlastnosti"));
        sp.Children.Add(UiKit.RowGrid(Portal.Properties(e).Select(p => new PRow(p.K, p.V)).Append(new PRow("Cena s DPH", Czk(Portal.Price(S.DB, e).Vat))).Append(PriceSrcRow(e))));
        sp.Children.Add(UiKit.Category("Dokumenty"));
        var links = Db.DsLinks(e.D);
        if (links.Count == 0) sp.Children.Add(UiKit.Empty("Pro artikl není uložen odkaz na dokument."));
        else { var wp = new WrapPanel { Margin = new Thickness(6) }; foreach (var l in links) { var b = UiKit.LinkButton("\uE8A5", l.Label); b.ToolTip = l.Url; b.Click += (_, _) => OpenDatasheet(l); wp.Children.Add(b); } sp.Children.Add(wp); }
        sp.Children.Add(UiKit.Category("Příslušenství"));
        var acc = Portal.Accessories(S.DB, e);
        if (acc.Count == 0) sp.Children.Add(UiKit.Empty("Artikl nemá v datech portálu příslušenství."));
        else
        {
            var ap = new StackPanel { Margin = new Thickness(6) };
            foreach (var a in acc)
            {
                var b = new Button { HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(2), Padding = new Thickness(8, 4, 8, 4) };
                var t = new StackPanel(); t.Children.Add(UiKit.Txt(a.Code, 12, true, "KjText", false, UiKit.Mono)); t.Children.Add(UiKit.Txt(Portal.Describe(a), 11, false, "KjTextDim", true)); b.Content = t;
                var aa = a; b.Click += (_, _) => { portalSel = aa; portalMfr = ""; portalGroup = ""; portalQ.Text = aa.Code; };
                ap.Children.Add(b);
            }
            sp.Children.Add(ap);
        }
        portalDetail.Content = sp;
    }
    PRow PriceSrcRow(PortalEntry e) { var p = Portal.Price(S.DB, e); return p.Src != null ? new PRow("Zdroj ceny", p.Src.Src + (p.Basis != null ? $" (dle {p.Basis})" : ""), "link", p.Src.Url) : new PRow("Zdroj ceny", "—", "small"); }

    /// <summary>Náhled značky artiklu (blok ČSN z výkresů uživatele, u kabelu a elektronického jističe vlastní kresba).</summary>
    ImageSource? PartPreview(PortalEntry e)
    {
        try
        {
            var sc = new Scene { W = 120, H = 100 };
            var code = Portal.Symbol(e);
            if (code != null) Schematic.CsnFit(sc, code, 60, 50, 100, 86, null, 6, "pen", 1.2);
            else if (e.List == "elm") { sc.Line(60, 5, 60, 30, "pen", 1.2); sc.Rect(42, 30, 36, 40, "pen", null, 1.2); sc.T(60, 55, "I>", 12, "middle", "mono", true); sc.Line(60, 70, 60, 95, "pen", 1.2); }
            else if (e.List == "cab") { for (int i = 0; i < 3; i++) sc.Line(40 + i * 20, 10, 40 + i * 20, 90, "pen", 1.2); sc.Bezier(28, 52, 40, 40, 80, 40, 92, 52, "pen", 1.2); }
            else if (e.List == "terminal") { sc.Rect(40, 20, 40, 60, "pen", null, 1.2); sc.T(60, 55, e.D.Kind == "EB" ? "TS 35" : "", 10, "middle"); }
            else return null;
            var dg = new DrawingGroup();
            using (var dc = dg.Open()) { dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 120, 100)); SceneRenderer.Draw(dc, sc, Theme.Draw, 1, false); }
            dg.Freeze(); var di = new DrawingImage(dg); di.Freeze(); return di;
        }
        catch (Exception ex) { App.Log(ex); return null; }
    }

    /* ----- seznam stahování ----- */
    readonly DataGrid dlGrid = UiKit.Table(new UiKit.Col[] { new("✓", "Local", 28), new("Výrobce", "Mfr", 110), new("Číslo artiklu", "Art", 170, Mono: true), new("Obj. číslo", "Ord", 105, Mono: true), new("Popis", "Desc", 320), new("Skupina produktů", "Group", 170), new("Cena s DPH", "Price", 90, true) });
    FrameworkElement PortalDlView()
    {
        var dp = new DockPanel();
        var entries = S.Store.Downloads.Select(k => Portal.Find(S.DB, k)).Where(x => x != null).Select(x => x!).ToList();
        portalInfo.Text = $"{entries.Count} artiklů v seznamu stahování";
        var tools = new WrapPanel { Margin = new Thickness(6, 4, 6, 4) };
        List<PortalEntry> Sel() { var s = dlGrid.SelectedItems.OfType<PortalRow>().Select(r => r.E).ToList(); return s.Count > 0 ? s : entries; }
        Button TB(string glyph, string text, string tip, Action a) { var b = UiKit.IconButton(glyph, text, tip); b.Click += (_, _) => { try { a(); } catch (Exception ex) { App.Log(ex); Status("Chyba: " + ex.Message); } }; tools.Children.Add(b); return b; }
        TB("\uE896", "Importovat…", "Importovat vybrané (nebo všechny) artikly do správy artiklů", () => ImportDialog(Sel()));
        TB("\uE9F9", "Obchodní data…", "Uložit obchodní data vybraných (nebo všech) artiklů jako CSV", () => SaveCommercial(Sel()));
        TB("\uE8B5", "Načíst seznam z CSV…", "Přidat do seznamu stahování artikly podle typových nebo objednacích čísel z CSV", LoadDownloadsCsv);
        TB("\uE738", "Odebrat vybrané", "Odebrat vybrané artikly ze seznamu stahování", () => { var keys = dlGrid.SelectedItems.OfType<PortalRow>().Select(r => r.E.Key).ToHashSet(); S.Store.Downloads.RemoveAll(keys.Contains); S.SaveStore(); RenderPortal(); });
        TB("\uE74D", "Vyprázdnit", "Vyprázdnit seznam stahování", () => { S.Store.Downloads.Clear(); S.SaveStore(); RenderPortal(); });
        DockPanel.SetDock(tools, Dock.Top); dp.Children.Add(tools);
        (dlGrid.Parent as Panel)?.Children.Remove(dlGrid);
        dlGrid.SelectionMode = DataGridSelectionMode.Extended;
        dlGrid.ItemsSource = entries.Select(Row).ToList();
        if (entries.Count == 0) dp.Children.Add(UiKit.Empty("Seznam stahování je prázdný. Artikly přidáte v seznamu artiklů tlačítkem „Do seznamu stahování“ nebo načtením seznamu z CSV."));
        else dp.Children.Add(dlGrid);
        return dp;
    }

    /* ================= akce s artikly ================= */
    ContextMenu PartMenu(List<PortalEntry> sel)
    {
        var cm = new ContextMenu(); var one = sel.FirstOrDefault();
        if (one != null)
        {
            cm.Items.Add(Mi("Vložit do projektu…", "\uE710", () => InsertPart(one.Key)));
            cm.Items.Add(Mi("Přiřadit vybranému spotřebiči", "\uE8F4", () => { if (SELID == null) Status("Nejprve vyberte spotřebič"); else AssignPartTo(SELID, one.Key); }, null, null, SELID != null));
        }
        cm.Items.Add(Mi($"Importovat do správy artiklů… ({sel.Count})", "\uE896", () => ImportDialog(sel)));
        cm.Items.Add(Mi("Přidat do seznamu stahování", "\uE8B5", () => AddToDownloads(sel)));
        cm.Items.Add(Mi("Stáhnout obchodní data…", "\uE9F9", () => SaveCommercial(sel)));
        if (one != null)
        {
            cm.Items.Add(new Separator());
            foreach (var l in Db.DsLinks(one.D)) { var ll = l; cm.Items.Add(Mi(l.Label, "\uE8A5", () => OpenDatasheet(ll))); }
            cm.Items.Add(Mi("Kopírovat typové číslo", "\uE8C8", () => { try { Clipboard.SetText(one.Code); } catch { } }));
        }
        return cm;
    }

    void PortalInsertOrAssign(PortalEntry e)
    {
        var it = ById(SELID);
        if (it != null && e.List is "mcb" or "rcd" or "fuse" or "cab" or "elm") AssignPartTo(it.Id, e.Key);
        else InsertPart(e.Key);
    }

    void AssignPartTo(string id, string key)
    {
        var it = ById(id); var e = Portal.Find(S.DB, key);
        if (it == null || e == null) return;
        var test = it.Clone(); var err = S.C.AssignPart(test, e);
        if (err != null) { Status($"{e.Code} nelze přiřadit spotřebiči {Calc.BmkOf(it)}: {err}"); MessageBox.Show(this, err, "Přiřazení artiklu", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        PushUndo(); S.C.AssignPart(it, e); SELID = id; Update(); Changed();
        var ev = S.EV.GetValueOrDefault(id);
        Status($"{e.Code} přiřazen spotřebiči {Calc.BmkOf(it)} jako ruční volba – {(ev != null && ev.Pass ? "vyhovuje" : "NEVYHOVUJE, viz zprávy")}");
    }

    void InsertPart(string key)
    {
        var e = Portal.Find(S.DB, key); if (e == null) return;
        var d = new InsertPartDialog(this, e, Portal.BmkPrefix(e) + "0." + (S.PRJ.Extra.Count(x => x.Bmk.StartsWith(Portal.BmkPrefix(e) + "0.")) + 1));
        if (d.ShowDialog() != true) return;
        PushUndo(); var x = S.AddExtra(e, d.Qty, d.Bmk, d.Note); Update(); Changed();
        UI.Bottom = true; UI.Btab = "extra"; ApplyLayout(); RenderBottom();
        Status($"Artikl {e.Code} vložen do projektu {S.Pcode(S.PRJ)} jako {x.Bmk} ({J(x.Qty)} {(e.List == "cab" ? "m" : "ks")})");
    }

    void AddToDownloads(List<PortalEntry> sel)
    {
        if (sel.Count == 0) { Status("Vyberte artikly"); return; }
        int n = 0; foreach (var e in sel) if (!S.Store.Downloads.Contains(e.Key)) { S.Store.Downloads.Add(e.Key); n++; }
        S.SaveStore(); RenderPortal(); Status($"Do seznamu stahování přidáno {n} artiklů (celkem {S.Store.Downloads.Count})");
    }

    void SaveCommercial(List<PortalEntry> sel)
    {
        if (sel.Count == 0) { Status("Vyberte artikly"); return; }
        var dlg = new SaveFileDialog { Filter = "Obchodní data CSV (*.csv)|*.csv", FileName = sel.Count == 1 ? $"obchodni-data-{Session.SafeName(sel[0].Code, "artikl")}.csv" : "obchodni-data-artikly.csv", Title = "Stáhnout obchodní data" };
        if (dlg.ShowDialog(this) != true) return;
        File.WriteAllText(dlg.FileName, Portal.CommercialCsv(S.DB, sel), new System.Text.UTF8Encoding(false));
        Status($"Obchodní data {sel.Count} artiklů uložena: {dlg.FileName}");
    }

    void LoadDownloadsCsv()
    {
        var dlg = new OpenFileDialog { Filter = "Seznam artiklů CSV (*.csv;*.txt)|*.csv;*.txt|Všechny soubory (*.*)|*.*", Title = "Načíst seznam artiklů z CSV" };
        if (dlg.ShowDialog(this) != true) return;
        var rows = Session.ParseCsv(Session.ReadText(dlg.FileName));
        var found = Portal.FromCsv(S.DB, rows);
        AddToDownloads(found);
        Status($"Ze souboru {Path.GetFileName(dlg.FileName)} rozpoznáno {found.Count} artiklů z {Math.Max(0, rows.Count)} řádků");
    }

    void ImportDialog(List<PortalEntry> sel)
    {
        if (sel.Count == 0) { Status("Vyberte artikly k importu"); return; }
        var d = new ImportPartsDialog(this, sel.Count, sel.SelectMany(e => Portal.Accessories(S.DB, e)).Select(a => a.Key).Distinct().Count(), sel.Count(e => S.DB.LocalKeys.Contains(e.Key)));
        if (d.ShowDialog() != true) return;
        var (a, u, sk) = S.ImportParts(sel, d.Mode, d.WithAccessories); S.SaveStore(); Update();
        RenderPortal(); if (TAB == "parts") RenderParts();
        Status($"Import do správy artiklů: přidáno {a}, aktualizováno {u}, přeskočeno {sk}");
    }

    void EditPartPrice(PortalEntry e)
    {
        var key = e.List == "cab" ? e.D.Name : e.D.Code;
        var v = InputBox.Ask(this, "Vlastní cena", $"Cena s DPH v Kč pro {key}:", S.Store.Prices.TryGetValue(key, out var cur) && cur.Cur == "CZK" && cur.Vat ? Inv(cur.V).Replace('.', ',') : "");
        if (v == null) return;
        if (v.Trim() == "") { S.Store.Prices.Remove(key); S.BuildDb(); S.SaveStore(); Update(); RenderPortal(); Status($"Vlastní cena {key} odstraněna"); return; }
        if (double.TryParse(v.Replace(" ", "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dd) && dd > 0)
        { S.SetUserPrice(key, dd); S.SaveStore(); Update(); RenderPortal(); Status($"Cena {key} uložena jako vaše cena"); }
        else Status("Neplatná cena");
    }

    /* ================= správa artiklů ================= */
    readonly DataGrid partsGrid = UiKit.Table(new UiKit.Col[] { new("Výrobce", "Mfr", 110), new("Číslo artiklu", "Art", 170, Mono: true), new("Obj. číslo", "Ord", 105, Mono: true), new("Popis", "Desc", 300), new("Skupina produktů", "Group", 170), new("Importováno", "Imported", 120), new("Aktualizováno", "Updated", 120), new("Stav", "Sync", 150, ColorPath: "SyncColor"), new("Poznámka", "Note", 200) });
    readonly ContentControl partsBody = new();
    public sealed class PartRow { public string Key { get; set; } = ""; public string Mfr { get; set; } = ""; public string Art { get; set; } = ""; public string Ord { get; set; } = ""; public string Desc { get; set; } = ""; public string Group { get; set; } = ""; public string Imported { get; set; } = ""; public string Updated { get; set; } = ""; public string Sync { get; set; } = ""; public Brush? SyncColor { get; set; } public string Note { get; set; } = ""; }

    FrameworkElement BuildPartsView()
    {
        var root = new DockPanel(); root.SetResourceReference(Panel.BackgroundProperty, "KjPaneBg");
        var title = UiKit.Txt("Správa artiklů", 15, true, "KjText"); title.Margin = new Thickness(10, 8, 10, 2); DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        partsGrid.SelectionMode = DataGridSelectionMode.Extended;
        partsGrid.MouseDoubleClick += (_, _) => { if (partsGrid.SelectedItem is PartRow r && Portal.Find(S.DB, r.Key) is PortalEntry e) { portalSel = e; portalQ.Text = e.Code; portalView = "list"; ShowTab("portal"); } };
        root.Children.Add(partsBody);
        return root;
    }

    void RenderParts()
    {
        var dp = new DockPanel();
        var diffs = S.SyncDiffs().ToDictionary(x => x.Local.Key);
        var tools = new WrapPanel { Margin = new Thickness(6, 4, 6, 4) };
        List<string> SelKeys() => partsGrid.SelectedItems.OfType<PartRow>().Select(r => r.Key).ToList();
        Button TB(string glyph, string text, string tip, Action a) { var b = UiKit.IconButton(glyph, text, tip); b.Click += (_, _) => { try { a(); } catch (Exception ex) { App.Log(ex); Status("Chyba: " + ex.Message); } }; tools.Children.Add(b); return b; }
        TB("\uE895", diffs.Count > 0 ? $"Synchronizovat… ({diffs.Count})" : "Synchronizovat…", "Porovnat artikly s aktuálními daty portálu a aktualizovat je", SyncDialog);
        TB("\uE710", "Vložit do projektu", "Vložit vybraný artikl do projektu", () => { var k = SelKeys().FirstOrDefault(); if (k != null) InsertPart(k); else Status("Vyberte artikl"); });
        TB("\uE8F4", "Přiřadit spotřebiči", "Přiřadit vybraný artikl vybranému spotřebiči", () => { var k = SelKeys().FirstOrDefault(); if (k == null) Status("Vyberte artikl"); else if (SELID == null) Status("Nejprve vyberte spotřebič"); else AssignPartTo(SELID, k); });
        TB("\uE70F", "Poznámka…", "Upravit poznámku k artiklu", () =>
        {
            var k = SelKeys().FirstOrDefault(); var p = S.Store.Parts.FirstOrDefault(x => x.Key == k); if (p == null) { Status("Vyberte artikl"); return; }
            var v = InputBox.Ask(this, "Poznámka k artiklu", $"Poznámka k {p.Data.Code}{p.Data.Name}:", p.Note); if (v == null) return;
            p.Note = v.Trim(); S.SaveStore(); RenderParts();
        });
        TB("\uE738", "Odebrat", "Odebrat vybrané artikly ze správy artiklů", () =>
        {
            var keys = SelKeys(); if (keys.Count == 0) { Status("Vyberte artikly"); return; }
            if (MessageBox.Show(this, $"Odebrat {keys.Count} artiklů ze správy artiklů?", APP_NAME, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            S.RemoveParts(keys); S.SaveStore(); Update(); RenderParts();
        });
        TB("\uEDE1", "Exportovat (.kja)…", "Uložit artikly správy artiklů do výměnného souboru", () =>
        {
            var dlg = new SaveFileDialog { Filter = "Artikly konfigurátoru (*.kja)|*.kja", FileName = "artikly.kja" }; if (dlg.ShowDialog(this) != true) return;
            var keys = SelKeys(); var list = keys.Count > 0 ? S.Store.Parts.Where(p => keys.Contains(p.Key)) : S.Store.Parts;
            File.WriteAllText(dlg.FileName, Portal.ExportParts(list), new System.Text.UTF8Encoding(false)); Status("Artikly uloženy: " + dlg.FileName);
        });
        TB("\uE8B5", "Importovat (.kja)…", "Načíst artikly z výměnného souboru", () =>
        {
            var dlg = new OpenFileDialog { Filter = "Artikly konfigurátoru (*.kja)|*.kja|Všechny soubory (*.*)|*.*" }; if (dlg.ShowDialog(this) != true) return;
            var list = Portal.ReadParts(Session.ReadText(dlg.FileName)); int a = 0, u = 0;
            foreach (var p in list) { var ex = S.Store.Parts.FindIndex(x => x.Key == p.Key); if (ex >= 0) { S.Store.Parts[ex] = p; u++; } else { S.Store.Parts.Add(p); a++; } }
            S.BuildDb(); S.SaveStore(); Update(); RenderParts(); Status($"Ze souboru načteno {a} nových a {u} aktualizovaných artiklů");
        });
        var src = new CheckBox { Content = $"Navrhovat v projektu {S.Pcode(S.PRJ)} jen z artiklů správy artiklů", IsChecked = S.PRJ.PartSource == "local", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        src.Click += (_, _) => { PushUndo(); S.PRJ.PartSource = src.IsChecked == true ? "local" : "portal"; Update(); Changed(); RenderParts(); Status(S.PRJ.PartSource == "local" ? "Návrh projektu používá jen artikly ze správy artiklů" : "Návrh projektu používá všechna data portálu"); };
        tools.Children.Add(src);
        DockPanel.SetDock(tools, Dock.Top); dp.Children.Add(tools);
        var info = UiKit.Txt($"{S.Store.Parts.Count} artiklů · import z datového portálu (Seznam stahování → Importovat). Synchronizace porovná uložená data s aktuálními daty portálu (vestavěná data, online katalog OEZ, ceny).", 11.5, false, "KjTextDim", true);
        info.Margin = new Thickness(10, 0, 10, 6); DockPanel.SetDock(info, Dock.Bottom); dp.Children.Add(info);
        (partsGrid.Parent as Panel)?.Children.Remove(partsGrid);
        partsGrid.ItemsSource = S.Store.Parts.Select(p =>
        {
            var e = new PortalEntry(p.List, p.Key, p.Data, Portal.MfrOf(p.List, p.Data), Portal.GroupOf(p.List, p.Data));
            var df = diffs.GetValueOrDefault(p.Key);
            return new PartRow
            {
                Key = p.Key, Mfr = e.Mfr, Art = Portal.ArticleNo(e), Ord = e.Ord, Desc = Portal.Describe(e), Group = e.Group, Imported = p.Imported, Updated = p.Updated, Note = p.Note,
                Sync = df.Local == null ? "aktuální" : df.Current == null ? "není v portálu" : "liší se: " + string.Join(", ", df.Diffs), SyncColor = Theme.Status(df.Local == null ? "ok" : df.Current == null ? "bad" : "warn"),
            };
        }).OrderBy(r => r.Mfr).ThenBy(r => r.Group).ThenBy(r => r.Art).ToList();
        if (S.Store.Parts.Count == 0) dp.Children.Add(UiKit.Empty("Správa artiklů je prázdná. Artikly importujete z datového portálu (Data → Datový portál): vyberte artikly, Importovat…"));
        else dp.Children.Add(partsGrid);
        partsBody.Content = dp;
    }

    void SyncDialog()
    {
        var diffs = S.SyncDiffs();
        if (diffs.Count == 0) { MessageBox.Show(this, "Všechny artikly ve správě artiklů odpovídají aktuálním datům portálu.", "Synchronizace artiklů", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var d = new SyncDialog(this, diffs);
        if (d.ShowDialog() != true) return;
        int n = S.SyncParts(d.Keys); S.SaveStore(); Update(); RenderPortal(); if (TAB == "parts") RenderParts();
        Status($"Synchronizováno {n} artiklů – data ve správě artiklů nahrazena aktuálními daty portálu");
    }

    /* ================= doplňkové artikly projektu (dolní panel) ================= */
    public sealed class ExtraRow { public string Id { get; set; } = ""; public string Bmk { get; set; } = ""; public string Qty { get; set; } = ""; public string Mfr { get; set; } = ""; public string Code { get; set; } = ""; public string Ord { get; set; } = ""; public string Desc { get; set; } = ""; public string Note { get; set; } = ""; public string Price { get; set; } = ""; }
    FrameworkElement ExtraView()
    {
        var dp = new DockPanel();
        var dg = UiKit.Table(new UiKit.Col[] { new("BMK", "Bmk", 80, Mono: true), new("Množství", "Qty", 80, true), new("Výrobce", "Mfr", 110), new("Typové číslo", "Code", 160, Mono: true), new("Obj. číslo", "Ord", 105, Mono: true), new("Popis", "Desc", 320), new("Poznámka", "Note", 180), new("Cena/j. s DPH", "Price", 100, true) });
        dg.ItemsSource = S.PRJ.Extra.Select(x =>
        {
            var e = Portal.Find(S.DB, x.Key);
            return new ExtraRow { Id = x.Id, Bmk = x.Bmk, Qty = $"{J(x.Qty)} {(e?.List == "cab" ? "m" : "ks")}", Mfr = e?.Mfr ?? "—", Code = e?.Code ?? x.Key, Ord = e?.Ord ?? "", Desc = e != null ? Portal.Describe(e) : "artikl v datech portálu nenalezen", Note = x.Note, Price = e != null ? Czk(Portal.Price(S.DB, e).Vat) : "—" };
        }).ToList();
        ExtraPart? Sel() => dg.SelectedItem is ExtraRow r ? S.PRJ.Extra.FirstOrDefault(x => x.Id == r.Id) : null;
        void Edit()
        {
            var x = Sel(); if (x == null) { Status("Vyberte položku"); return; }
            var e = Portal.Find(S.DB, x.Key); if (e == null) return;
            var d = new InsertPartDialog(this, e, x.Bmk, x.Qty, x.Note); if (d.ShowDialog() != true) return;
            PushUndo(); x.Bmk = d.Bmk; x.Qty = d.Qty; x.Note = d.Note; Update(); Changed();
        }
        var b1 = new Button { Content = "Datový portál…" }; b1.Click += (_, _) => ShowTab("portal");
        var b2 = new Button { Content = "Upravit…" }; b2.Click += (_, _) => Edit();
        var b3 = new Button { Content = "Odebrat" }; b3.Click += (_, _) => { var x = Sel(); if (x == null) return; PushUndo(); S.PRJ.Extra.Remove(x); Update(); Changed(); };
        var tl = Tool(b1, b2, b3, UiKit.Txt("Doplňkové artikly vložené z datového portálu – jsou v kusovníku projektu vedle přístrojů navržených pro obvody.", 11.5, false, "KjTextDim"));
        DockPanel.SetDock(tl, Dock.Top); dp.Children.Add(tl);
        dg.MouseDoubleClick += (_, _) => Edit();
        if (S.PRJ.Extra.Count == 0) dp.Children.Add(UiKit.Empty("Projekt nemá doplňkové artikly. Vložíte je z datového portálu (Data → Datový portál) tlačítkem „Vložit do projektu“."));
        else dp.Children.Add(dg);
        return dp;
    }
}

/* ================= dialogy ================= */

/// <summary>Import artiklů do správy artiklů: typ importu a příslušenství.</summary>
public sealed class ImportPartsDialog : Window
{
    readonly RadioButton rNew = new() { Content = "Pouze přidat nová data artiklů" }, rUpd = new() { Content = "Pouze aktualizovat existující data artiklů" }, rBoth = new() { Content = "Aktualizovat existující a přidat nová", IsChecked = true };
    readonly CheckBox acc = new() { Content = "Včetně příslušenství" };
    public ImportMode Mode => rNew.IsChecked == true ? ImportMode.AddNew : rUpd.IsChecked == true ? ImportMode.UpdateExisting : ImportMode.Both;
    public bool WithAccessories => acc.IsChecked == true;
    public ImportPartsDialog(Window owner, int count, int accCount, int existing)
    {
        Owner = owner; Title = "Import artiklu"; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var sp = new StackPanel { Margin = new Thickness(16), MaxWidth = 460 };
        sp.Children.Add(new TextBlock { Text = $"Importovat {count} artiklů do správy artiklů ({existing} už ve správě artiklů je).", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        var gb = new GroupBox { Header = "Typ importu", Padding = new Thickness(8) };
        var g = new StackPanel(); foreach (var r in new[] { rNew, rUpd, rBoth }) { r.GroupName = "imp"; r.Margin = new Thickness(0, 3, 0, 3); g.Children.Add(r); } gb.Content = g; sp.Children.Add(gb);
        acc.IsEnabled = accCount > 0; acc.Content = accCount > 0 ? $"Včetně příslušenství ({accCount} artiklů)" : "Včetně příslušenství (artikly žádné nemají)"; acc.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(acc);
        var warn = new TextBlock { Text = "Aktualizace nahradí uložená data artiklů aktuálními daty portálu (poznámky zůstanou zachovány).", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), FontSize = 11.5 };
        warn.SetResourceReference(TextBlock.ForegroundProperty, "KjWarn"); sp.Children.Add(warn);
        var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 88 }; ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        b.Children.Add(ok); b.Children.Add(cancel); sp.Children.Add(b); Content = sp;
    }
}

/// <summary>Vložení artiklu do projektu: označení, množství, poznámka.</summary>
public sealed class InsertPartDialog : Window
{
    readonly TextBox bmk = new(), qty = new(), note = new() { MaxLength = 120 };
    public string Bmk => bmk.Text.Trim();
    public double Qty => double.TryParse(qty.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 1;
    public string Note => note.Text.Trim();
    public InsertPartDialog(Window owner, PortalEntry e, string defBmk, double defQty = 1, string defNote = "")
    {
        Owner = owner; Title = "Vložit artikl do projektu"; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var g = new Grid { Margin = new Thickness(16) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        void Row(string l, FrameworkElement c) { int r = g.RowDefinitions.Count; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var t = new TextBlock { Text = l, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 12, 4) }; Grid.SetRow(t, r); g.Children.Add(t); c.Margin = new Thickness(0, 4, 0, 4); Grid.SetRow(c, r); Grid.SetColumn(c, 1); g.Children.Add(c); }
        Row("Artikl", new TextBlock { Text = $"{e.Mfr} {e.Code}\n{Portal.Describe(e)}", TextWrapping = TextWrapping.Wrap });
        bmk.Text = defBmk; qty.Text = J(defQty).Replace('.', ','); note.Text = defNote;
        Row("Označení (BMK)", bmk); Row(e.List == "cab" ? "Délka [m]" : "Množství [ks]", qty); Row("Poznámka", note);
        var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 88 }; ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        b.Children.Add(ok); b.Children.Add(cancel);
        int rr = g.RowDefinitions.Count; g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Grid.SetRow(b, rr); Grid.SetColumnSpan(b, 2); g.Children.Add(b);
        Content = g; Loaded += (_, _) => { qty.Focus(); qty.SelectAll(); };
    }
}

/// <summary>Synchronizace správy artiklů s daty portálu.</summary>
public sealed class SyncDialog : Window
{
    readonly List<(CheckBox cb, string key)> checks = new();
    public List<string> Keys => checks.Where(c => c.cb.IsChecked == true).Select(c => c.key).ToList();
    public SyncDialog(Window owner, List<(LocalPart Local, PortalEntry? Current, List<string> Diffs)> diffs)
    {
        Owner = owner; Title = "Synchronizace artiklů"; Width = 640; Height = 460; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        var dp = new DockPanel { Margin = new Thickness(14) };
        var head = new TextBlock { Text = "Tyto artikly ve správě artiklů se liší od aktuálních dat portálu. Vybrané artikly se nahradí aktuálními daty (poznámky zůstanou).", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
        var b = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var ok = new Button { Content = "Aktualizovat vybrané", IsDefault = true, MinWidth = 120 }; ok.Click += (_, _) => DialogResult = true;
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        b.Children.Add(ok); b.Children.Add(cancel); DockPanel.SetDock(b, Dock.Bottom); dp.Children.Add(b);
        var sp = new StackPanel();
        foreach (var (l, cur, df) in diffs)
        {
            var cb = new CheckBox { IsChecked = cur != null, IsEnabled = cur != null, Margin = new Thickness(0, 4, 0, 4) };
            var t = new StackPanel(); t.Children.Add(new TextBlock { Text = $"{Portal.MfrOf(l.List, l.Data)} {(l.List == "cab" ? l.Data.Name : l.Data.Code)}", FontWeight = FontWeights.SemiBold });
            t.Children.Add(new TextBlock { Text = string.Join("; ", df), TextWrapping = TextWrapping.Wrap, FontSize = 11.5 });
            cb.Content = t; checks.Add((cb, l.Key)); sp.Children.Add(cb);
        }
        dp.Children.Add(new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = dp;
    }
}
