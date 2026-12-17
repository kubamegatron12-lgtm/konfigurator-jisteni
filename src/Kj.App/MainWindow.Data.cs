using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Kj.Core;
using Microsoft.Win32;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.App;

public partial class MainWindow
{
    /* ================= kusovník ================= */
    bool BomEmpty() => S.BomScope() == "ws" ? !S.WS.Projects.Any(p => p.Items.Count > 0) : S.PRJ.Items.Count == 0;

    FrameworkElement BomView()
    {
        bool ws = S.BomScope() == "ws", multi = S.WS.Projects.Count > 1;
        var A = ws ? S.WsAgg() : S.BomPrj();
        var dp = new DockPanel();
        var rPrj = new RadioButton { Content = $"Projekt {S.Pcode(S.PRJ)}", IsChecked = !ws, GroupName = "bomScope" };
        var rWs = new RadioButton { Content = $"Celá zakázka ({S.WS.Projects.Count})", IsChecked = ws, GroupName = "bomScope", IsEnabled = multi, ToolTip = multi ? null : "Zakázka obsahuje jediný projekt" };
        rPrj.Checked += (_, _) => { UI.BomScope = "prj"; RenderBottom(); SaveUi(); };
        rWs.Checked += (_, _) => { UI.BomScope = "ws"; RenderBottom(); SaveUi(); };
        var bPrint = new Button { Content = "Tisk…" }; bPrint.Click += (_, _) => PrintBom(false);
        var bPdf = new Button { Content = "PDF…" }; bPdf.Click += (_, _) => PrintBom(true);
        var bCsv = new Button { Content = "CSV…" }; bCsv.Click += (_, _) => ExportBomCsv();
        var info = UiKit.Txt($"{A.Rows.Count} položek · {(ws ? A.Per.Sum(x => x.P.Items.Count) + " spotřebičů v " + A.Per.Count + " projektech" : S.PRJ.Items.Count + " spotřebičů")} · ceny s DPH 21 %", 11.5, false, "KjTextDim");
        var tl = Tool(rPrj, rWs, bPrint, bPdf, bCsv, info); DockPanel.SetDock(tl, Dock.Top); dp.Children.Add(tl);
        // součet
        var sum = new WrapPanel { Margin = new Thickness(10, 6, 10, 6), HorizontalAlignment = HorizontalAlignment.Right };
        if (A.Missing > 0) { sum.Children.Add(UiKit.Txt($"{A.Missing} položek bez ceny (obecné položky nebo chybějící ceník)   ", 11.5, false, "KjTextDim")); sum.Children.Add(UiKit.Txt($"Známé položky s DPH {Czk(A.Known)}", 13, true, "KjText")); }
        else { sum.Children.Add(UiKit.Txt($"Bez DPH {Czk(A.Known / (1 + Db.VAT))}    ", 13, false, "KjText")); sum.Children.Add(UiKit.Txt($"S DPH {Czk(A.Known)}", 13, true, "KjText")); }
        DockPanel.SetDock(sum, Dock.Bottom); dp.Children.Add(sum);
        var grid = new Grid();
        if (ws)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MaxHeight = 160 });
            var pg = UiKit.Table(new UiKit.Col[] { new("Ozn.", "Code", 70, Mono: true), new("Projekt", "Name", 200), new("Instalace", "Cat", 90), new("Napájení", "Sup", 200), new("Spotřebiče", "N", 130), new("Hl. jistič", "Main", 90), new("Stav", "State", 110, ColorPath: "StateColor"), new("Položek", "Items", 70, true), new("Známé ceny s DPH", "Price", -1, true) });
            pg.ItemsSource = A.Per.Select(p => new
            {
                p.Code, Name = p.P.Name, Cat = p.P.Category == "domestic" ? "domovní" : "průmyslová", Sup = NetFor(p.P.Supply, p.P.Earth).Short, N = $"{p.SUM.Ac.Count} AC · {p.SUM.Dc.Count} DC · {p.SUM.Pvs.Count} FV",
                Main = Session.MainTxt(p.P, p.SUM), State = Session.PrjState(p.SUM), StateColor = Theme.Status(p.SUM.Bad.Count > 0 ? "bad" : "ok"), Items = A.Rows.Count(r => r.Qp![p.I] != 0).ToString(), Price = Czk(p.A.Known) + (p.A.Missing > 0 ? $" ({p.A.Missing} bez ceny)" : ""),
            }).ToList();
            pg.Margin = new Thickness(0, 0, 0, 6); grid.Children.Add(pg);
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var cols = new List<UiKit.Col> { new("Poz.", "Pos", 44, true), new(ws ? "Celkem" : "Množství", "Qty", 80, true) };
        if (ws) for (int i = 0; i < A.Per.Count; i++) cols.Add(new(A.Per[i].Code, $"Q[{i}]", 60, true));
        cols.AddRange(new UiKit.Col[] { new("Popis", "Desc", 300, Wrap: true), new("Výrobce", "M", 110), new("Typové číslo", "Code", 140, Mono: true), new("Obj. číslo", "Ord", 110, Mono: true), new("Cena/j. s DPH", "Unit", 100, true), new("Celkem s DPH", "Total", 100, true), new("Cena", "St", 100, ColorPath: "StColor"), new("Označení (BMK)", "Bmk", -1, Wrap: true) });
        var dg = UiKit.Table(cols);
        dg.ItemsSource = A.Rows.Select(a => new BomRow
        {
            Pos = a.Pos.ToString(), Qty = Session.Qty(a), Q = a.Qp?.Select(v => v != 0 ? (a.Unit == "m" ? F(v, 0) : J(v)) : "").ToArray() ?? Array.Empty<string>(),
            Desc = a.Desc + (a.Ver == "klíč" ? "  [obj. klíč]" : a.Ver == "obecné" ? "  [obecná položka]" : ""), M = a.M, Code = a.Code, Ord = a.Ord, Unit = Czk(a.Pr.Vat), Total = a.Pr.Vat != null ? Czk(a.Pr.Vat * a.Q) : "—",
            St = a.Pr.St switch { "ověřeno" => "ověřená cena", "vaše" => "vaše cena", "odhad" => "odhad", _ => "cena chybí" }, StColor = Theme.Status(a.Pr.St switch { "ověřeno" => "ok", "vaše" => "info", "odhad" => "warn", _ => "bad" }),
            Bmk = string.Join(", ", a.Bmks),
        }).ToList();
        if (A.Rows.Count == 0) { var e = UiKit.Empty("Kusovník je prázdný."); Grid.SetRow(e, ws ? 1 : 0); grid.Children.Add(e); }
        else { Grid.SetRow(dg, ws ? 1 : 0); grid.Children.Add(dg); }
        dp.Children.Add(grid);
        return dp;
    }
    sealed class BomRow { public string Pos { get; set; } = ""; public string Qty { get; set; } = ""; public string[] Q { get; set; } = Array.Empty<string>(); public string Desc { get; set; } = ""; public string M { get; set; } = ""; public string Code { get; set; } = ""; public string Ord { get; set; } = ""; public string Unit { get; set; } = ""; public string Total { get; set; } = ""; public string St { get; set; } = ""; public Brush? StColor { get; set; } public string Bmk { get; set; } = ""; }

    void ExportBomCsv()
    {
        bool ws = S.BomScope() == "ws"; var A = ws ? S.WsAgg() : S.BomPrj();
        if (A.Rows.Count == 0) { Status("Kusovník je prázdný"); return; }
        var dlg = new SaveFileDialog { Filter = "CSV – středníkem oddělené (*.csv)|*.csv", FileName = ws ? $"kusovnik-zakazka-{Session.SafeName(S.WS.Name, "zakazka")}.csv" : $"kusovnik-{Session.SafeName(S.PRJ.Name, "projekt")}.csv", Title = "Kusovník do CSV" };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllText(dlg.FileName, S.BomCsv(A, ws), new System.Text.UTF8Encoding(false)); Status("Kusovník uložen: " + dlg.FileName); }
        catch (Exception e) { MessageBox.Show(this, "Kusovník nelze uložit: " + e.Message, APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>Tisková sestava kusovníku (projekt nebo celá zakázka).</summary>
    FlowDocument BomDocument(double pageW, double pageH)
    {
        bool ws = S.BomScope() == "ws"; string d = DateCz(DateTime.Now);
        var doc = new FlowDocument { PageWidth = pageW, PageHeight = pageH, PagePadding = new Thickness(48, 44, 48, 44), ColumnWidth = pageW, FontFamily = new FontFamily("Segoe UI"), FontSize = 9.5, Foreground = Brushes.Black, Background = Brushes.White };
        Paragraph H(string t, double s) => new(new Bold(new Run(t))) { FontSize = s, Margin = new Thickness(0, s > 14 ? 0 : 10, 0, 6) };
        Paragraph Meta(IEnumerable<(string, string)> m)
        {
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8) };
            foreach (var (k, v) in m) { p.Inlines.Add(new Run(k + ": ")); p.Inlines.Add(new Bold(new Run(v))); p.Inlines.Add(new Run("     ")); }
            return p;
        }
        Table Tbl(string[] head, IEnumerable<string[]> rows, Func<int, bool> right, double[]? widths = null)
        {
            var t = new Table { CellSpacing = 0, BorderBrush = Brushes.Gray, BorderThickness = new Thickness(0, 0, 0, .5) };
            for (int i = 0; i < head.Length; i++) t.Columns.Add(new TableColumn { Width = widths != null && i < widths.Length ? new GridLength(widths[i], GridUnitType.Star) : new GridLength(1, GridUnitType.Star) });
            var g = new TableRowGroup(); t.RowGroups.Add(g);
            TableCell C(string s, int i, bool h) => new(new Paragraph(h ? new Bold(new Run(s)) : new Run(s)) { TextAlignment = right(i) ? TextAlignment.Right : TextAlignment.Left, Margin = new Thickness(0) })
            { Padding = new Thickness(3, 2, 3, 2), BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(0, 0, 0, .5), Background = h ? new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)) : null };
            var hr = new TableRow(); for (int i = 0; i < head.Length; i++) hr.Cells.Add(C(head[i], i, true)); g.Rows.Add(hr);
            foreach (var r in rows) { var tr = new TableRow(); for (int i = 0; i < r.Length; i++) tr.Cells.Add(C(r[i], i, false)); g.Rows.Add(tr); }
            return t;
        }
        string PrCell(BomLine a) => a.Pr.Vat != null ? Czk(a.Pr.Vat) + (a.Pr.St == "odhad" ? " *" : "") : "—";
        string Tot(BomAgg A) => A.Missing > 0 ? $"Známé položky celkem s DPH: {Czk(A.Known)} ({A.Missing} položek bez ceny)" : $"Celkem bez DPH: {Czk(A.Known / (1 + Db.VAT))} · s DPH: {Czk(A.Known)}";
        if (!ws)
        {
            var A = S.BomPrj(); var SUM = S.SUM;
            doc.Blocks.Add(H($"Kusovník – {S.PRJ.Name}", 16));
            doc.Blocks.Add(Meta(new[] { ("Zakázka", S.WS.Name), ("Datum", d), ("Označení", S.Pcode(S.PRJ)), ("Instalace", S.PRJ.Category == "domestic" ? "domovní" : "průmyslová"), ("Napájení", NET[S.PRJ.Supply].Short),
                ("Spotřebičů", $"{SUM.Ac.Count} AC · {SUM.Dc.Count} DC · {SUM.Pvs.Count} FV"), ("Hlavní jistič (orient.)", Session.MainTxt(S.PRJ, SUM)), ("Stav návrhu", SUM.Bad.Count > 0 ? SUM.Bad.Count + " spotřebičů nevyhovuje" : "vše vyhovuje") }));
            doc.Blocks.Add(Tbl(new[] { "Poz.", "Množství", "Popis", "Výrobce", "Typové číslo", "Obj. číslo", "Cena/j. s DPH", "Celkem s DPH", "BMK" },
                A.Rows.Select(a => new[] { a.Pos.ToString(), Session.Qty(a), a.Desc, a.M, a.Code, a.Ord, PrCell(a), a.Pr.Vat != null ? Czk(a.Pr.Vat * a.Q) : "—", string.Join(", ", a.Bmks) }),
                i => i is 0 or 1 or 6 or 7, new double[] { .45, .8, 3.2, 1, 1.4, 1, 1, 1, 1.2 }));
            doc.Blocks.Add(new Paragraph(new Bold(new Run(Tot(A)))) { TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 8, 0, 8) });
        }
        else
        {
            var A = S.WsAgg(); bool cols = A.Per.Count <= 6;
            doc.Blocks.Add(H($"Souhrnný kusovník zakázky – {S.WS.Name}", 16));
            var meta = new List<(string, string)> { ("Datum", d) };
            if (S.WS.Customer != "") meta.Add(("Zákazník", S.WS.Customer)); if (S.WS.Site != "") meta.Add(("Místo", S.WS.Site));
            meta.Add(("Projektů", A.Per.Count.ToString())); meta.Add(("Položek", A.Rows.Count.ToString()));
            int bad = A.Per.Sum(p => p.SUM.Bad.Count); meta.Add(("Stav návrhu", bad > 0 ? bad + " spotřebičů nevyhovuje" : "vše vyhovuje"));
            doc.Blocks.Add(Meta(meta));
            doc.Blocks.Add(H("Projekty zakázky", 12));
            doc.Blocks.Add(Tbl(new[] { "Ozn.", "Projekt", "Instalace", "Napájení", "Spotřebiče", "Hl. jistič", "Stav", "Známé ceny s DPH" },
                A.Per.Select(p => new[] { p.Code, p.P.Name, p.P.Category == "domestic" ? "domovní" : "průmyslová", NetFor(p.P.Supply, p.P.Earth).Short, $"{p.SUM.Ac.Count} AC · {p.SUM.Dc.Count} DC · {p.SUM.Pvs.Count} FV", Session.MainTxt(p.P, p.SUM), Session.PrjState(p.SUM), Czk(p.A.Known) + (p.A.Missing > 0 ? $" ({p.A.Missing} bez ceny)" : "") }),
                i => i == 7, new double[] { .6, 2, .9, 2, 1.4, .9, 1, 1.3 }));
            doc.Blocks.Add(H("Souhrnný kusovník", 12));
            var head = new List<string> { "Poz.", "Celkem" }; if (cols) head.AddRange(A.Per.Select(x => x.Code)); head.AddRange(new[] { "Popis", "Výrobce", "Typové číslo", "Obj. číslo", "Cena/j.", "Celkem s DPH" });
            var widths = new List<double> { .45, .8 }; if (cols) widths.AddRange(A.Per.Select(_ => .55)); widths.AddRange(new[] { 3.0, 1, 1.4, 1, 1, 1 });
            int nq = cols ? A.Per.Count : 0;
            doc.Blocks.Add(Tbl(head.ToArray(), A.Rows.Select(a =>
            {
                var r = new List<string> { a.Pos.ToString(), Session.Qty(a) };
                if (cols) r.AddRange(a.Qp!.Select(v => v != 0 ? (a.Unit == "m" ? F(v, 0) : J(v)) : ""));
                r.AddRange(new[] { a.Desc, a.M, a.Code, a.Ord, PrCell(a), a.Pr.Vat != null ? Czk(a.Pr.Vat * a.Q) : "—" });
                return r.ToArray();
            }), i => i < 2 + nq || i >= head.Count - 2, widths.ToArray()));
            doc.Blocks.Add(new Paragraph(new Bold(new Run(Tot(A)))) { TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 8, 0, 8) });
            doc.Blocks.Add(new Paragraph(new Run("Sloupce " + string.Join(", ", A.Per.Select(x => $"{x.Code} = {x.P.Name}")) + " udávají množství v jednotlivých projektech" + (cols ? "" : " (při více než 6 projektech jsou rozpisy v exportu CSV)") + ".")) { FontSize = 8.5 });
        }
        doc.Blocks.Add(new Paragraph(new Run(Session.PRINT_NOTE)) { FontSize = 8, Foreground = Brushes.DimGray });
        return doc;
    }

    /// <summary>Tisk kusovníku; pdf = tisk na tiskárnu „Microsoft Print to PDF“ (součást Windows).</summary>
    void PrintBom(bool pdf)
    {
        if (BomEmpty()) { Status("Kusovník je prázdný – není co tisknout"); return; }
        try
        {
            var pd = new PrintDialog { UserPageRangeEnabled = false };
            if (pdf)
            {
                PrintQueue? q = null;
                try { q = new LocalPrintServer().GetPrintQueues().FirstOrDefault(x => x.Name.Contains("PDF", StringComparison.OrdinalIgnoreCase)); } catch (Exception e) { App.Log(e); }
                if (q == null) { MessageBox.Show(this, "Tiskárna „Microsoft Print to PDF“ nebyla nalezena. Zapněte ji v Nastavení Windows (Tiskárny a skenery) nebo použijte Tisk a zvolte jinou PDF tiskárnu.", APP_NAME, MessageBoxButton.OK, MessageBoxImage.Information); return; }
                pd.PrintQueue = q;
                try { var t = q.DefaultPrintTicket; t.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4); pd.PrintTicket = t; } catch { }
            }
            else if (pd.ShowDialog() != true) { Status("Tisk zrušen"); return; }
            double w = pd.PrintableAreaWidth > 100 ? pd.PrintableAreaWidth : 793.7, h = pd.PrintableAreaHeight > 100 ? pd.PrintableAreaHeight : 1122.5;
            var doc = BomDocument(w, h);
            var title = S.BomScope() == "ws" ? $"kusovnik-zakazka-{Session.SafeName(S.WS.Name, "zakazka")}" : $"kusovnik-{Session.SafeName(S.PRJ.Name, "projekt")}";
            pd.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, title);
            Status(pdf ? "Kusovník odeslán na tiskárnu PDF – zvolte umístění souboru v dialogu Windows" : "Kusovník odeslán na tiskárnu");
        }
        catch (Exception e) { App.Log(e); MessageBox.Show(this, "Tisk se nezdařil: " + e.Message, APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /* ================= správa výrobků a cen ================= */
    readonly TextBox dbQ = new() { Width = 220 };
    readonly ComboBox dbKind = new() { Width = 170 }, dbMfr = new() { Width = 170 }, dbPrice = new() { Width = 170 };
    readonly DataGrid dbGrid = UiKit.Table(Array.Empty<UiKit.Col>());
    readonly TextBlock dbNote = new() { Margin = new Thickness(8, 4, 8, 4) };
    sealed class DbRow { public Dev D { get; set; } = new(); public string Key { get; set; } = ""; public string M { get; set; } = ""; public string Ser { get; set; } = ""; public string Kind { get; set; } = ""; public string Code { get; set; } = ""; public string Ord { get; set; } = ""; public string In { get; set; } = ""; public string Ch { get; set; } = ""; public string P { get; set; } = ""; public string Icn { get; set; } = ""; public string Dc { get; set; } = ""; public string T { get; set; } = ""; public string Size { get; set; } = ""; public string Ver { get; set; } = ""; public string Price { get; set; } = ""; public string St { get; set; } = ""; public Brush? StColor { get; set; } public string Src { get; set; } = ""; public string Url { get; set; } = ""; }
    FrameworkElement BuildDbView()
    {
        var dp = new DockPanel { Margin = new Thickness(0) };
        dp.SetResourceReference(Panel.BackgroundProperty, "KjPaneBg");
        var title = UiKit.Txt("Správa výrobků a cen", 15, true, "KjText"); title.Margin = new Thickness(10, 8, 10, 4); DockPanel.SetDock(title, Dock.Top); dp.Children.Add(title);
        foreach (var (v, t) in new[] { ("mcb", "Jističe"), ("rcd", "Chrániče / RCBO"), ("fuse", "Pojistky gG"), ("holder", "Pojistkové odpínače"), ("cab", "Kabely"), ("terminal", "Řadové svorky"), ("psu", "Napájecí zdroje"), ("spd", "Přepěťové ochrany"), ("elm", "Elektronické jističe") }) dbKind.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        foreach (var (v, t) in new[] { ("", "Všechny ceny"), ("v", "Jen ověřené / zadané") }) dbPrice.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        dbKind.SelectedIndex = 0; dbPrice.SelectedIndex = 0;
        dbKind.SelectionChanged += (_, _) => { FillDbMfr(); RenderDb(); };
        dbMfr.SelectionChanged += (_, _) => RenderDb(); dbPrice.SelectionChanged += (_, _) => RenderDb();
        dbQ.TextChanged += (_, _) => RenderDb();
        var bPrice = new Button { Content = "Zadat vlastní cenu…" }; bPrice.Click += (_, _) => EditPrice();
        var bClear = new Button { Content = "Smazat vlastní cenu" }; bClear.Click += (_, _) => { if (dbGrid.SelectedItem is DbRow r && S.Store.Prices.Remove(r.Key)) { S.BuildDb(); S.SaveStore(); Update(); RenderDb(); } };
        var bDs = new Button { Content = "Datasheet" }; bDs.Click += (_, _) => { if (dbGrid.SelectedItem is DbRow r) { var l = Db.DsLinks(r.D).FirstOrDefault(); if (l != null) OpenDatasheet(l); else Status("Pro položku není odkaz na datasheet"); } };
        var tl = Tool(new TextBlock { Text = "Hledat:" }, dbQ, new TextBlock { Text = "Skupina:" }, dbKind, new TextBlock { Text = "Výrobce:" }, dbMfr, dbPrice, bPrice, bClear, bDs);
        DockPanel.SetDock(tl, Dock.Top); dp.Children.Add(tl);
        var note = UiKit.Txt("Zdroje: OEZ – oficiální katalogové listy (Minia, Varius, OPVP); Schrack – e-shop výrobce; Siemens a Eaton – objednací klíč výrobce (ověřte v katalogu); Weidmüller – e-shop a datové listy výrobce (12/2026, bez cen). Vlastní cenu zadáte dvojklikem na řádek.", 11.5, false, "KjTextDim", true);
        note.Margin = new Thickness(8, 2, 8, 8); DockPanel.SetDock(note, Dock.Bottom); dp.Children.Add(note);
        dbNote.SetResourceReference(TextBlock.ForegroundProperty, "KjTextDim"); DockPanel.SetDock(dbNote, Dock.Bottom); dp.Children.Add(dbNote);
        dbGrid.MouseDoubleClick += (_, _) => EditPrice();
        dp.Children.Add(dbGrid);
        FillDbMfr();
        return dp;
    }
    string DbKind => (dbKind.SelectedItem as ComboBoxItem)?.Tag as string ?? "mcb";
    List<Dev> DbList(string k) => k switch { "mcb" => S.DB.Mcb, "rcd" => S.DB.Rcd, "fuse" => S.DB.Fuse, "holder" => S.DB.FuseHolder, "terminal" => S.DB.Terminal, "psu" => S.DB.Psu, "spd" => S.DB.Spd, "elm" => S.DB.Elm, _ => S.DB.Cables };
    void FillDbMfr()
    {
        var k = DbKind; dbMfr.Items.Clear(); dbMfr.Items.Add(new ComboBoxItem { Content = "Všichni výrobci", Tag = "" });
        foreach (var m in k == "cab" ? FAM.Keys.Append("PV") : DbList(k).Select(x => x.M).Distinct()) dbMfr.Items.Add(new ComboBoxItem { Content = m, Tag = m });
        dbMfr.SelectedIndex = 0;
    }
    void RenderDb()
    {
        if (S?.DB == null) return;
        var k = DbKind; var q = (dbQ.Text ?? "").Trim().ToLowerInvariant(); var m = (dbMfr.SelectedItem as ComboBoxItem)?.Tag as string ?? ""; var onlyP = ((dbPrice.SelectedItem as ComboBoxItem)?.Tag as string ?? "") != "";
        Func<Dev, Pr> pf = k switch { "mcb" => S.DB.McbPrice, "rcd" => S.DB.RcdPrice, "fuse" => S.DB.FusePrice, "holder" => S.DB.HolderPrice, "cab" => S.DB.CablePrice, _ => S.DB.PlainPrice };
        var list = DbList(k).Where(x => (m == "" || x.M == m || (k == "cab" && x.Fam == m)) && (!onlyP || x.Price != null) && (q == "" || string.Join(" ", x.Code, x.Ord, x.Ser, x.Name, Inv(x.In), x.Ch, x.M, x.Size).ToLowerInvariant().Contains(q))).ToList();
        dbGrid.Columns.Clear();
        UiKit.Col[] cols = k switch
        {
            "mcb" => new UiKit.Col[] { new("Výrobce", "M", 110), new("Řada", "Ser", 80), new("Typové č.", "Code", 140, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("In", "In", 60, true), new("Char.", "Ch", 50), new("Póly", "P", 50), new("Icn", "Icn", 60, true), new("DC", "Dc", 60), new("Ověření", "Ver", 80) },
            "rcd" => new UiKit.Col[] { new("Výrobce", "M", 110), new("Řada", "Ser", 80), new("Druh", "Kind", 80), new("Typové č.", "Code", 150, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("In", "In", 60, true), new("Póly", "P", 50), new("Typ", "T", 50), new("Ověření", "Ver", 80) },
            "fuse" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Systém", "Ser", 160), new("Typové č.", "Code", 140, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("In", "In", 60, true), new("Char.", "Ch", 50), new("Velikost", "Size", 80), new("Ověření", "Ver", 80) },
            "holder" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Řada", "Ser", 90), new("Typové č.", "Code", 140, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("Max. In", "In", 70, true), new("Póly", "P", 50), new("Pro vložky", "Size", 120), new("Ověření", "Ver", 80) },
            "terminal" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Řada", "Ser", 80), new("Typ", "Code", 140, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("Druh", "Kind", 150), new("Průřez", "In", 80, true), new("Ověření", "Ver", 80) },
            "psu" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Řada", "Ser", 80), new("Typ", "Code", 200, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("Výstup", "In", 80, true), new("Napětí", "Dc", 70), new("Ověření", "Ver", 80) },
            "spd" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Řada", "Ser", 90), new("Typ", "Code", 170, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("Ucpv", "Dc", 80), new("Ověření", "Ver", 80) },
            "elm" => new UiKit.Col[] { new("Výrobce", "M", 100), new("Řada", "Ser", 90), new("Typ", "Code", 150, Mono: true), new("Obj. č.", "Ord", 110, Mono: true), new("In", "In", 60, true), new("Napětí", "Dc", 70), new("Ověření", "Ver", 80) },
            _ => new UiKit.Col[] { new("Kabel", "Code", 200, Mono: true), new("Řada", "Ser", 90), new("Provedení", "Kind", 90), new("Průřez", "In", 80, true) },
        };
        var tmp = UiKit.Table(cols.Concat(new UiKit.Col[] { new("Cena s DPH", "Price", 100, true), new("Cena", "St", 100, ColorPath: "StColor"), new("Zdroj", "Src", -1) }));
        foreach (var c in tmp.Columns.ToList()) { tmp.Columns.Remove(c); dbGrid.Columns.Add(c); }
        dbGrid.ItemsSource = list.Select(x =>
        {
            var p = pf(x);
            return new DbRow
            {
                D = x, Key = string.IsNullOrEmpty(x.Code) ? x.Name : x.Code, M = x.M, Ser = k == "cab" ? x.Fam : k == "fuse" ? $"{x.Ser} ({(x.Sys == "C" ? "válcová" : "závitová")})" : x.Ser, Kind = k == "cab" ? x.Fmt : k == "terminal" ? x.Kind switch { "FT" => "průchozí", "PE" => "ochranná PE", "BL" => "průchozí modrá (N)", "EP" => "koncová deska", "EB" => "koncový držák", _ => x.Kind } : x.Kind + (x.Ch != "" && k == "rcd" ? " " + x.Ch : ""),
                Code = k == "cab" ? x.Name : x.Code, Ord = x.Ord != x.Code ? x.Ord : "", In = k == "cab" || (k == "terminal" && x.S > 0) ? Sz(x.S) + " mm²" : k == "terminal" ? "" : k == "holder" ? J(x.Max) + " A" : k == "spd" || (k == "elm" && x.In == 0) ? "" : Sz(x.In) + " A", Ch = k == "fuse" ? x.Cls : x.Ch, P = x.P, Icn = x.Icn > 0 ? J(x.Icn) + " kA" : "",
                Dc = x.Dc != null ? J(x.Dc) + " V" + (k is "mcb" or "spd" ? "" : " DC") : "", T = x.T, Size = k == "holder" ? x.Fuse : x.Size, Ver = x.Ver == "klíč" ? "obj. klíč" : x.Ver == "e-shop" ? "e-shop výrobce" : x.Ver, Price = Czk(p.Vat),
                St = p.St switch { "ověřeno" => "ověřená cena", "vaše" => "vaše cena", "odhad" => "odhad", _ => "cena chybí" }, StColor = Theme.Status(p.St switch { "ověřeno" => "ok", "vaše" => "info", "odhad" => "warn", _ => "bad" }),
                Src = p.St is "ověřeno" or "vaše" && p.Src != null ? p.Src.Src : p.Basis != null ? $"dle {p.Basis}" : "", Url = p.Src?.Url ?? "",
            };
        }).ToList();
        dbNote.Text = $"{list.Count} položek · v databázi celkem {S.DB.DeviceCount + S.DB.Cables.Count} položek · {S.DB.Info()}";
    }
    void EditPrice()
    {
        if (dbGrid.SelectedItem is not DbRow r) { Status("Vyberte položku v tabulce"); return; }
        var v = InputBox.Ask(this, "Vlastní cena", $"Cena s DPH v Kč pro {r.Key}:", S.Store.Prices.TryGetValue(r.Key, out var cur) && cur.Cur == "CZK" && cur.Vat ? Inv(cur.V).Replace('.', ',') : "");
        if (v == null) return;
        if (double.TryParse(v.Replace(" ", "").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0)
        { S.SetUserPrice(r.Key, d); S.SaveStore(); Update(); RenderDb(); Status($"Cena {r.Key} uložena jako vaše cena"); }
        else Status("Neplatná cena");
    }

    /* ================= aktualizace a ceníky ================= */
    readonly TextBlock updOezSt = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }, updSchSt = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }, impSt = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    readonly Button updOez = new() { Content = "Aktualizovat katalog OEZ" }, updSch = new() { Content = "Aktualizovat ceny Schrack" };
    readonly TextBox eurRate = new() { Width = 90 };
    readonly TextBlock storeInfo = new() { TextWrapping = TextWrapping.Wrap };
    FrameworkElement BuildUpdView()
    {
        var sp = new StackPanel { Margin = new Thickness(12), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left };
        var title = UiKit.Txt("Aktualizace dat a ceníky", 15, true, "KjText"); title.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(title);
        GroupBox Box(string h, params UIElement[] els) { var s = new StackPanel(); foreach (var e in els) s.Children.Add(e); return new GroupBox { Header = h, Content = s, Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(8) }; }
        TextBlock P(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        updOez.HorizontalAlignment = HorizontalAlignment.Left; updOez.Click += async (_, _) => await RefreshOez();
        updSch.HorizontalAlignment = HorizontalAlignment.Left; updSch.Click += async (_, _) => await RefreshSchrack();
        sp.Children.Add(Box("Katalog OEZ online", P("Stáhne aktuální oficiální katalogové listy OEZ Minia (PDF z oez.cz) a znovu z nich načte typová a objednací čísla jističů, DC jističů LTN-UC, chráničů a RCBO."), updOez, updOezSt));
        sp.Children.Add(Box("Ceny Schrack online", P("Načte aktuální ceníkové ceny jističů Schrack BM6 přímo z e-shopu výrobce (schrack.com) a odkazy na jejich datasheety."), updSch, updSchSt));
        var bImp = new Button { Content = "Vybrat soubor…" }; bImp.Click += (_, _) => ImportCsv();
        var bImpClr = new Button { Content = "Smazat importované ceny", Margin = new Thickness(8, 0, 0, 0) };
        bImpClr.Click += (_, _) => { S.ClearImported(); S.SaveStore(); Update(); impSt.Text = "Importované ceny smazány."; };
        var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(bImp); row.Children.Add(bImpClr);
        sp.Children.Add(Box("Import ceníku (CSV)", P("Ceník z velkoobchodu nebo portálu výrobce (např. OEZ Modrá planeta – CSV oddělené středníky). Ceny se spárují podle typového nebo objednacího čísla a přepíší odhady."), row, impSt));
        var er = new StackPanel { Orientation = Orientation.Horizontal }; er.Children.Add(new TextBlock { Text = "Kurz EUR/CZK:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); er.Children.Add(eurRate);
        eurRate.LostKeyboardFocus += (_, _) =>
        {
            if (double.TryParse(eurRate.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 && v != S.Store.EurRate)
            { S.Store.EurRate = v; S.BuildDb(); S.SaveStore(); Update(); Status($"Kurz EUR/CZK nastaven na {F(v)}"); }
            else eurRate.Text = F(S.Store.EurRate);
        };
        var bFolder = new Button { Content = "Otevřít složku s daty", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        bFolder.Click += (_, _) => { Directory.CreateDirectory(Path.GetDirectoryName(S.StorePath)!); OpenUrl(Path.GetDirectoryName(S.StorePath)!); };
        sp.Children.Add(Box("Nastavení", er, storeInfo, bFolder));
        return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    void RenderUpd()
    {
        eurRate.Text = F(S.Store.EurRate);
        storeInfo.Text = $"Nastavení, vaše ceny, aktualizované katalogy a rozpracovaná zakázka se ukládají {(App.Portable ? "do složky vedle přenosné aplikace" : "do profilu uživatele")}:\n{S.StorePath}\nDatasheety se otevírají ve výchozím prohlížeči PDF / webovém prohlížeči.";
        if (S.Store.Log.TryGetValue("oez", out var o) && updOezSt.Text == "") updOezSt.Text = "Naposledy aktualizováno " + LocalDate(o);
        if (S.Store.Log.TryGetValue("schrack", out var s) && updSchSt.Text == "") updSchSt.Text = "Naposledy aktualizováno " + LocalDate(s);
    }
    static string LocalDate(string iso) => DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d.ToLocalTime().ToString("d. M. yyyy H:mm") : iso;

    async Task RefreshOez()
    {
        updOez.IsEnabled = false;
        try
        {
            var r = await Online.RefreshOez(new Progress<string>(m => updOezSt.Text = m));
            if (r.Mcb.Count > 0) { S.Store.Oez = r; S.Store.Log["oez"] = r.Date; S.BuildDb(); S.SaveStore(); Update(); }
            updOezSt.Text = $"Načteno {r.Mcb.Count} jističů a {r.Rcd.Count} chráničů/RCBO z {LocalDate(r.Date)}.{(r.Errors.Count > 0 ? " Chyby: " + string.Join("; ", r.Errors) : "")}";
        }
        catch (Exception e) { App.Log(e); updOezSt.Text = "Chyba: " + e.Message; }
        updOez.IsEnabled = true;
    }
    async Task<bool> LiveOne(Dev it)
    {
        var (price, _) = await Online.SchrackItem(it);
        S.Store.Prices[it.Code] = price; return true;
    }
    async Task RefreshSchrack()
    {
        updSch.IsEnabled = false; int ok = 0, bad = 0;
        var items = S.DB.Mcb.Where(x => x.M == "Schrack Technik").ToList();
        for (int i = 0; i < items.Count; i++)
        {
            updSchSt.Text = $"Načítám {i + 1} / {items.Count}: {items[i].Code}…";
            try { await LiveOne(items[i]); ok++; } catch { bad++; }
            await Task.Delay(400);
        }
        S.Store.Log["schrack"] = DateTime.UtcNow.ToString("o"); S.BuildDb(); S.SaveStore(); Update();
        updSchSt.Text = $"Aktualizováno {ok} cen, {bad} chyb · {DateTime.Now:d. M. yyyy H:mm}"; updSch.IsEnabled = true;
    }
    async void LiveSchrack(string code)
    {
        var it = S.DB.Mcb.FirstOrDefault(x => x.Code == code); if (it == null) return;
        Status("Načítám aktuální cenu z e-shopu Schrack…");
        try { await LiveOne(it); S.BuildDb(); S.SaveStore(); Update(); Status("Cena Schrack aktualizována"); }
        catch (Exception e) { Status("Cenu nelze načíst: " + e.Message); }
    }
    async void OpenDatasheet(Db.DsLink l)
    {
        try
        {
            var url = l.Url;
            if (l.Schrack) { try { var ds = await Online.SchrackDatasheets(url); if (ds.Count > 0) url = ds[0]; } catch { } }
            if (!Online.Allowed(url)) { Status("Nepovolený server: " + url); return; }
            OpenUrl(url); Status("Otevřen datasheet: " + url);
        }
        catch (Exception e) { Status("Datasheet nedostupný – " + e.Message); }
    }

    void ImportCsv()
    {
        var dlg = new OpenFileDialog { Filter = "Ceník CSV (*.csv;*.txt)|*.csv;*.txt|Všechny soubory (*.*)|*.*", Title = "Import ceníku CSV" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var rows = Session.ParseCsv(Session.ReadText(dlg.FileName));
            if (rows.Count < 2) { impSt.Text = "Soubor neobsahuje data."; return; }
            var (cc, pc) = S.GuessCsvCols(rows);
            var map = new CsvMapDialog(this, rows[0], cc, pc, rows.Count - 1, Path.GetFileName(dlg.FileName));
            if (map.ShowDialog() != true) return;
            int n = S.ImportPrices(rows, map.CodeCol, map.PriceCol, map.Currency, map.WithVat, Path.GetFileName(dlg.FileName));
            S.SaveStore(); Update(); impSt.Text = $"Spárováno a importováno {n} cen ze souboru {Path.GetFileName(dlg.FileName)}."; Status(impSt.Text);
        }
        catch (Exception e) { App.Log(e); impSt.Text = "Soubor nelze načíst: " + e.Message; }
    }
}
