using System.IO;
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
    // glyfy písma Segoe Fluent Icons / Segoe MDL2 Assets (součást Windows)
    const string G_NEW = "", G_OPEN = "", G_SAVE = "", G_SAVEAS = "", G_PRINT = "", G_PDF = "", G_CSV = "", G_DEL = "", G_UNDO = "", G_REDO = "",
        G_PROPS = "", G_ZIN = "", G_ZOUT = "", G_FIT = "", G_WARN = "", G_LIST = "", G_TABLE = "", G_EVAL = "", G_PRJ = "",
        G_DB = "", G_UPD = "", G_IMPORT = "", G_EXPORT = "", G_COPY = "", G_UP = "", G_DOWN = "", G_ADD = "", G_INFO = "", G_FOLDER = "",
        G_DARK = "", G_LIGHT = "", G_NAV = "", G_PAGE = "", G_EXIT = "";

    readonly ComboBox prjSel = new() { MinWidth = 220, MaxWidth = 320, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Aktivní projekt zakázky" };
    readonly TextBlock prjSummary = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    readonly TextBlock msgBadge = new() { FontWeight = FontWeights.Bold, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly ToggleButton tbMsgs = new(), tbList = new(), tbBom = new(), tbEval = new();
    bool syncing;

    static object Ic(string g) => new TextBlock { Text = g, FontFamily = UiKit.IconFont, FontSize = 14 };
    MenuItem Mi(string header, string? glyph, Action act, string? gesture = null, bool? check = null, bool enabled = true)
    {
        var m = new MenuItem { Header = header, InputGestureText = gesture ?? "", IsEnabled = enabled };
        if (check != null) { m.IsCheckable = true; m.IsChecked = check.Value; } else if (glyph != null) m.Icon = Ic(glyph);
        m.Click += (_, _) => { try { act(); } catch (Exception e) { App.Log(e); Status("Chyba: " + e.Message); } };
        return m;
    }

    void BuildMenu()
    {
        MainMenu.Items.Clear();
        var file = new MenuItem { Header = "_Soubor" };
        file.Items.Add(Mi("Nová zakázka", G_NEW, NewWs, "Ctrl+N"));
        file.Items.Add(Mi("Otevřít…", G_OPEN, () => OpenDialog(false), "Ctrl+O"));
        var recent = new MenuItem { Header = "Naposledy otevřené", IsEnabled = S.Store.Recent.Count > 0 };
        foreach (var r in S.Store.Recent) { var path = r; recent.Items.Add(Mi(path, null, () => { if (!File.Exists(path)) { Status("Soubor již neexistuje: " + path); return; } if (ConfirmDiscard()) OpenPath(path, false); })); }
        file.Items.Add(recent);
        file.Items.Add(Mi("Uložit zakázku", G_SAVE, () => SaveWs(false), "Ctrl+S"));
        file.Items.Add(Mi("Uložit zakázku jako…", G_SAVEAS, () => SaveWs(true), "Ctrl+Shift+S"));
        file.Items.Add(Mi("Vlastnosti zakázky…", G_PROPS, OpenWsProps));
        file.Items.Add(new Separator());
        file.Items.Add(Mi("Nový projekt", G_ADD, NewProject));
        file.Items.Add(Mi("Duplikovat projekt", G_COPY, DupProject));
        file.Items.Add(Mi("Odstranit projekt", G_DEL, RemoveProject));
        file.Items.Add(Mi("Projekt nahoru", G_UP, () => MoveProject(-1)));
        file.Items.Add(Mi("Projekt dolů", G_DOWN, () => MoveProject(1)));
        file.Items.Add(new Separator());
        file.Items.Add(Mi("Importovat projekt (.kjp)…", G_IMPORT, () => OpenDialog(true)));
        file.Items.Add(Mi("Exportovat projekt (.kjp)…", G_EXPORT, ExportProject));
        file.Items.Add(new Separator());
        file.Items.Add(Mi("Tisk kusovníku…", G_PRINT, () => PrintBom(false), "Ctrl+P"));
        file.Items.Add(Mi("Kusovník do PDF…", G_PDF, () => PrintBom(true)));
        file.Items.Add(Mi("Kusovník do CSV…", G_CSV, ExportBomCsv));
        file.Items.Add(Mi("Kusovník celé zakázky", G_TABLE, BomWs));
        file.Items.Add(new Separator());
        file.Items.Add(Mi("Konec", G_EXIT, Close, "Alt+F4"));
        MainMenu.Items.Add(file);

        var edit = new MenuItem { Header = "Ú_pravy" };
        edit.Items.Add(Mi("Zpět", G_UNDO, () => Undo(true), "Ctrl+Z"));
        edit.Items.Add(Mi("Znovu", G_REDO, () => Undo(false), "Ctrl+Y"));
        edit.Items.Add(new Separator());
        edit.Items.Add(Mi("Vlastnosti spotřebiče…", G_PROPS, () => OpenProps(SELID), "Enter"));
        edit.Items.Add(Mi("Duplikovat spotřebič", G_COPY, () => { if (SELID != null) DupItem(SELID); else Status("Nejprve vyberte spotřebič"); }, "Ctrl+D"));
        edit.Items.Add(Mi("Odstranit spotřebič", G_DEL, () => { if (SELID != null) RemoveItem(SELID); else Status("Nejprve vyberte spotřebič"); }, "Delete"));
        edit.Items.Add(new Separator());
        edit.Items.Add(Mi("Vlastnosti projektu…", G_PRJ, OpenPrjProps));
        edit.Items.Add(Mi("Hledat spotřebič", null, () => { SearchBox.Focus(); SearchBox.SelectAll(); }, "Ctrl+F"));
        MainMenu.Items.Add(edit);

        var view = new MenuItem { Header = "_Zobrazení" };
        view.Items.Add(Mi("Barvy vodičů (ČSN EN 60445)", null, () => { UI.Color = !UI.Color; DrawPage(); SaveUi(); BuildMenu(); }, null, UI.Color));
        view.Items.Add(Mi("Rastr 5 mm", null, () => { UI.Grid = !UI.Grid; DrawPage(); SaveUi(); BuildMenu(); }, null, UI.Grid));
        view.Items.Add(Mi("Výkres (vypnout = jen tabulky)", null, () => SetDrawing(!UI.Drawing), null, UI.Drawing));
        view.Items.Add(new Separator());
        view.Items.Add(Mi("Navigátor a komponenty", null, () => { UI.Nav = !UI.Nav; ApplyLayout(); SaveUi(); BuildMenu(); }, null, UI.Nav));
        view.Items.Add(Mi("Vlastnosti a vyhodnocení", null, () => { UI.Right = !UI.Right; ApplyLayout(); SaveUi(); BuildMenu(); }, null, UI.Right));
        view.Items.Add(Mi("Panel zpráv a tabulek", null, () => { UI.Bottom = !UI.Bottom; ApplyLayout(); RenderBottom(); SaveUi(); BuildMenu(); }, null, UI.Bottom));
        view.Items.Add(new Separator());
        view.Items.Add(Mi("Zvětšit", G_ZIN, () => ZoomBy(1.25), "Ctrl++"));
        view.Items.Add(Mi("Zmenšit", G_ZOUT, () => ZoomBy(1 / 1.25), "Ctrl+-"));
        view.Items.Add(Mi("Celá stránka", G_FIT, ZoomFit, "Ctrl+0"));
        view.Items.Add(Mi("Na šířku okna", null, ZoomWidth));
        view.Items.Add(new Separator());
        view.Items.Add(Mi("Tmavé prostředí", null, () => SetTheme(true), null, Theme.Dark));
        view.Items.Add(Mi("Světlé prostředí", null, () => SetTheme(false), null, !Theme.Dark));
        MainMenu.Items.Add(view);

        var ins = new MenuItem { Header = "_Vložit" };
        foreach (var (g, list) in PaletteGroups())
        {
            var sub = new MenuItem { Header = g };
            foreach (var p in list) { var key = p.Key; sub.Items.Add(new MenuItem { Header = p.Label, Icon = new Image { Source = SceneRenderer.Icon(p.Icon), Width = 18, Height = 18 } }); ((MenuItem)sub.Items[^1]).Click += (_, _) => { var k = key.Split(':'); AddItem(k[0], k[1]); }; }
            ins.Items.Add(sub);
        }
        MainMenu.Items.Add(ins);

        var data = new MenuItem { Header = "_Data" };
        data.Items.Add(Mi("Datový portál", G_DB, () => ShowTab("portal"), "Ctrl+Shift+D"));
        data.Items.Add(Mi("Datový portál v samostatném okně", "\uE8A7", () => { ShowTab("portal"); UndockPortal(); }));
        data.Items.Add(Mi("Správa artiklů", "\uE8F1", () => ShowTab("parts")));
        data.Items.Add(Mi("Doplňkové artikly projektu", "\uE8FD", () => OpenBottom("extra")));
        data.Items.Add(new Separator());
        data.Items.Add(Mi("Aktualizace katalogů a ceníky", G_UPD, () => ShowTab("upd")));
        data.Items.Add(Mi("Import ceníku CSV…", G_IMPORT, () => { ShowTab("upd"); ImportCsv(); }));
        MainMenu.Items.Add(data);

        var help = new MenuItem { Header = "_Nápověda" };
        help.Items.Add(Mi("Složka s daty uživatele", G_FOLDER, () => { Directory.CreateDirectory(Path.GetDirectoryName(S.StorePath)!); OpenUrl(Path.GetDirectoryName(S.StorePath)!); }));
        help.Items.Add(Mi("O aplikaci…", G_INFO, About));
        MainMenu.Items.Add(help);
    }

    void About()
    {
        MessageBox.Show(this,
            $"{APP_NAME} {APP_VER}\n\nNávrh jištění, proudových chráničů a kabelů koncových obvodů nízkého napětí podle ČSN / IEC " +
            "(ČSN 33 2000-4-41, -4-43, -5-52, -5-54, -7-712, IEC 62548, ČSN EN 50618).\n\n" +
            "Výsledky jsou orientační návrh, který musí projektant ověřit podle platných norem a katalogů výrobců. " +
            "Ceny pocházejí z veřejných katalogů a e-shopů výrobců; kódy sestavené z objednacího klíče je nutné před objednáním ověřit.\n\n" +
            $"Nativní aplikace Windows (WPF, .NET {Environment.Version}).\nData uživatele: {S.StorePath}",
            "O aplikaci", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    ToggleButton Toggle(ToggleButton b, string glyph, string text, string tip, Action act, TextBlock? extra = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(UiKit.Glyph(glyph, 15));
        sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        if (extra != null) sp.Children.Add(extra);
        b.Content = sp; b.ToolTip = tip; b.SetResourceReference(StyleProperty, "KjToolToggle");
        b.Click += (_, _) => { if (!syncing) act(); };
        return b;
    }
    Border Sep() { var b = new Border(); b.SetResourceReference(StyleProperty, "KjSep"); return b; }
    Button Tb(string glyph, string? text, string tip, Action act) { var b = UiKit.IconButton(glyph, text, tip); b.Click += (_, _) => { try { act(); } catch (Exception e) { App.Log(e); Status("Chyba: " + e.Message); } }; return b; }

    void BuildToolbar()
    {
        var t = ToolLeft; t.Children.Clear();
        t.Children.Add(Tb(G_NEW, null, "Nová zakázka (Ctrl+N)", NewWs));
        t.Children.Add(Tb(G_OPEN, null, "Otevřít zakázku nebo projekt (Ctrl+O)", () => OpenDialog(false)));
        t.Children.Add(Tb(G_SAVE, null, "Uložit zakázku (Ctrl+S)", () => SaveWs(false)));
        t.Children.Add(Sep());
        prjSel.SelectionChanged += (_, _) => { if (!syncing && prjSel.SelectedIndex >= 0 && prjSel.SelectedIndex != S.WS.Active) SetActive(prjSel.SelectedIndex, TAB == "DC" ? "DC" : "AC"); };
        t.Children.Add(prjSel);
        var pb = new Button { ToolTip = "Vlastnosti projektu: napájení, soustava uzemnění, kategorie, výrobce" };
        var psp = new StackPanel { Orientation = Orientation.Horizontal }; psp.Children.Add(UiKit.Glyph(G_PRJ, 15)); psp.Children.Add(prjSummary); pb.Content = psp;
        pb.SetResourceReference(StyleProperty, "KjToolButton"); pb.Margin = new Thickness(4, 0, 0, 0); pb.Click += (_, _) => OpenPrjProps();
        t.Children.Add(pb);
        t.Children.Add(Sep());
        t.Children.Add(Tb(G_PROPS, null, "Vlastnosti spotřebiče (Enter)", () => OpenProps(SELID)));
        t.Children.Add(Tb(G_DEL, null, "Odstranit spotřebič (Delete)", () => { if (SELID != null) RemoveItem(SELID); else Status("Nejprve vyberte spotřebič"); }));
        t.Children.Add(Tb(G_UNDO, null, "Zpět (Ctrl+Z)", () => Undo(true)));
        t.Children.Add(Tb(G_REDO, null, "Znovu (Ctrl+Y)", () => Undo(false)));
        t.Children.Add(Sep());
        t.Children.Add(Tb(G_ZOUT, null, "Zmenšit (Ctrl+-)", () => ZoomBy(1 / 1.25)));
        t.Children.Add(Tb(G_FIT, null, "Celá stránka (Ctrl+0)", ZoomFit));
        t.Children.Add(Tb(G_ZIN, null, "Zvětšit (Ctrl++)", () => ZoomBy(1.25)));
        t.Children.Add(Sep());
        t.Children.Add(Tb(G_DB, "Portál", "Datový portál – artikly výrobců (Ctrl+Shift+D)", () => ShowTab("portal")));
        t.Children.Add(Sep());
        t.Children.Add(Toggle(tbMsgs, G_WARN, "Zprávy", "Správa zpráv – chyby a upozornění kontrol", () => OpenBottom("msg"), msgBadge));
        t.Children.Add(Toggle(tbList, G_LIST, "Seznam", "Tabulka spotřebičů", () => OpenBottom("list")));
        t.Children.Add(Toggle(tbBom, G_TABLE, "Kusovník", "Kusovník projektu", () => OpenBottom("bom")));
        t.Children.Add(Toggle(tbEval, G_EVAL, "Vyhodnocení", "Pravý panel – vlastnosti a vyhodnocení", () => { UI.Right = !UI.Right; ApplyLayout(); SaveUi(); BuildMenu(); }));
    }

    void SyncToolbar()
    {
        syncing = true;
        try
        {
            prjSel.Items.Clear();
            for (int i = 0; i < S.WS.Projects.Count; i++) prjSel.Items.Add($"{S.Pcode(S.WS.Projects[i], i)}  {S.WS.Projects[i].Name}");
            prjSel.SelectedIndex = S.WS.Active;
            var sup = S.C.SupNet();
            prjSummary.Text = $"{sup.Short.Replace(" AC 50 Hz", "")} · {(S.PRJ.Category == "domestic" ? "domovní" : "průmyslová")} · {(S.PRJ.MfrMode == "fixed" ? S.PRJ.Manufacturer : "výrobce auto")}";
            msgBadge.Text = S.SUM.Err > 0 ? S.SUM.Err.ToString() : S.SUM.Warn > 0 ? S.SUM.Warn.ToString() : "";
            msgBadge.SetResourceReference(TextBlock.ForegroundProperty, S.SUM.Err > 0 ? "KjBad" : "KjWarn");
            bool bottom = UI.Bottom || !UI.Drawing;
            tbMsgs.IsChecked = bottom && UI.Btab == "msg"; tbList.IsChecked = bottom && UI.Btab == "list"; tbBom.IsChecked = bottom && UI.Btab == "bom"; tbEval.IsChecked = UI.Right;
        }
        finally { syncing = false; }
    }

    /* ================= záložky dokumentů ================= */
    readonly TabItem tabAc = new(), tabDc = new(), tabPortal = new(), tabParts = new(), tabUpd = new();
    void BuildDocTabs()
    {
        foreach (var t in new[] { tabAc, tabDc, tabPortal, tabParts, tabUpd }) DocTabs.Items.Add(t);
        DocTabs.SizeChanged += (_, e) => { if ((e.PreviousSize.Width > 560) != (e.NewSize.Width > 560)) RenderDocTabs(); };
        tabPortal.Content = BuildPortalView(); tabParts.Content = BuildPartsView(); tabUpd.Content = BuildUpdView();
        DocTabs.SelectionChanged += (_, e) =>
        {
            if (e.Source != DocTabs || syncing) return;
            var t = DocTabs.SelectedItem == tabDc ? "DC" : DocTabs.SelectedItem == tabPortal ? "portal" : DocTabs.SelectedItem == tabParts ? "parts" : DocTabs.SelectedItem == tabUpd ? "upd" : "AC";
            if (t != TAB) ShowTab(t);
        };
    }
    static object TabHeader(string glyph, string text, Action? close)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, ToolTip = text };
        sp.Children.Add(UiKit.Glyph(glyph, 13, "KjBad"));
        sp.Children.Add(new TextBlock { Text = text, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        if (close != null)
        {
            var b = new Button { Content = new TextBlock { Text = "", FontFamily = UiKit.IconFont, FontSize = 9 }, Padding = new Thickness(3), Margin = new Thickness(6, 0, 0, 0), MinWidth = 0, MinHeight = 0, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Focusable = false, ToolTip = "Zavřít" };
            b.Click += (_, e) => { close(); e.Handled = true; }; sp.Children.Add(b);
        }
        return sp;
    }
    void RenderDocTabs()
    {
        syncing = true;
        try
        {
            var pc = S.Pcode(S.PRJ);
            bool wide = DocTabs.ActualWidth == 0 || DocTabs.ActualWidth > 560;
            tabAc.Header = TabHeader(G_PAGE, wide ? $"=AC{pc}/1  Hlavní rozvod AC" : $"=AC{pc}/1", null);
            tabDc.Header = TabHeader(G_PAGE, wide ? $"=DC{pc}/2  Rozvod DC" : $"=DC{pc}/2", null);
            tabPortal.Header = TabHeader(G_DB, "Datový portál", () => ShowTab("AC"));
            tabParts.Header = TabHeader("\uE8F1", "Správa artiklů", () => ShowTab("AC"));
            tabUpd.Header = TabHeader(G_UPD, "Aktualizace a ceníky", () => ShowTab("AC"));
            tabPortal.Visibility = TAB == "portal" ? Visibility.Visible : Visibility.Collapsed;
            tabParts.Visibility = TAB == "parts" ? Visibility.Visible : Visibility.Collapsed;
            tabUpd.Visibility = TAB == "upd" ? Visibility.Visible : Visibility.Collapsed;
            var want = TAB switch { "DC" => tabDc, "portal" => tabPortal, "parts" => tabParts, "upd" => tabUpd, _ => tabAc };
            if (TAB is "AC" or "DC") { (TAB == "AC" ? tabDc : tabAc).Content = null; want.Content = editor; }
            if (DocTabs.SelectedItem != want) DocTabs.SelectedItem = want;
        }
        finally { syncing = false; }
    }
    void ShowTab(string t)
    {
        if (t == "db") t = "portal";
        if (t is not ("AC" or "DC" or "portal" or "parts" or "upd")) return;
        bool pageChanged = t != TAB && (t is "AC" or "DC"); TAB = t;
        if (pageChanged) zoom = 0;
        RenderDocTabs();
        if (t == "portal" && portalWin != null) { portalWin.Activate(); RenderPortal(); if (TAB == "portal") { TAB = "AC"; RenderDocTabs(); DrawPage(); } return; }
        if (t == "portal") RenderPortal();
        if (t == "parts") RenderParts();
        if (t == "upd") RenderUpd();
        if (t is "AC" or "DC") DrawPage();
        RenderTree();
    }

    /* ================= filtr navigátoru ================= */
    void BuildFilters()
    {
        foreach (var (v, t) in new[] { ("", "- Neaktivováno -"), ("ac", "Spotřebiče AC"), ("dc", "Spotřebiče DC"), ("pv", "Fotovoltaika"), ("bad", "Nevyhovující") })
            FltKind.Items.Add(new ComboBoxItem { Content = t, Tag = v });
        FltKind.SelectedIndex = 0;
        FltKind.SelectionChanged += (_, _) => RenderTree();
        FltVal.TextChanged += (_, _) => RenderTree();
    }
}
