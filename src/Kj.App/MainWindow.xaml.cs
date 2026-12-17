using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Kj.Core;
using Microsoft.Win32;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.App;

public partial class MainWindow : Window
{
    public Session S { get; private set; }
    public Forms Forms { get; }
    UiState UI => S.Store.Ui;
    string TAB = "AC";              // AC / DC / db / upd
    string? SELID;
    double zoom;                    // 0 = přizpůsobit šířce
    readonly SheetView sheet = new();
    readonly ScrollViewer sheetScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    readonly Grid editor = new();
    readonly Border bottomHost = new() { BorderThickness = new Thickness(0, 1, 0, 0) };
    readonly GridSplitter bottomSplit = new() { Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows };
    readonly TextBlock emptyHint = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24), MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    readonly List<string> undo = new(), redo = new();
    bool dragUndo;

    public MainWindow(string[] args)
    {
        InitializeComponent();
        S = new Session(App.StorePath);
        Forms = new Forms(() => S);
        try { S.LoadStore(); }
        catch (Exception e) { App.Log(e); S = new Session(App.StorePath); S.BuildDb(); S.DemoWs(); }
        App.ApplyTheme(S.Store.Theme != "light");
        Theme.Changed += () => { DrawPage(); RenderPalette(); RenderTree(); RenderRight(); };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); S.SaveStore(); };
        try { Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/icon.png")); } catch { }

        // okno podle posledního použití
        Width = Math.Max(MinWidth, Math.Min(UI.WinW > 0 ? UI.WinW : 1480, SystemParameters.WorkArea.Width));
        Height = Math.Max(MinHeight, Math.Min(UI.WinH > 0 ? UI.WinH : 960, SystemParameters.WorkArea.Height));
        if (UI.WinMax) WindowState = WindowState.Maximized;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        BuildMenu(); BuildToolbar(); BuildEditor(); BuildDocTabs(); BuildFilters();
        NavClose.Click += (_, _) => { UI.Nav = false; ApplyLayout(); SaveUi(); };
        RightClose.Click += (_, _) => { UI.Right = false; ApplyLayout(); SaveUi(); };
        SearchBox.TextChanged += (_, _) => { FltVal.Text = SearchBox.Text; };
        SearchBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { FindItem(SearchBox.Text); e.Handled = true; } };
        Palette.PreviewMouseLeftButtonDown += PaletteDown; Palette.PreviewMouseMove += PaletteMove; Palette.PreviewMouseLeftButtonUp += PaletteUp;
        Tree.MouseDoubleClick += TreeDoubleClick;
        PreviewKeyDown += OnKey;
        Closing += OnClosing;
        SizeChanged += (_, _) => { if (zoom == 0) DrawPage(); };
        LeftCol.Width = new GridLength(Math.Clamp(UI.LeftW, 180, 600)); RightCol.Width = new GridLength(Math.Clamp(UI.RightW, 260, 700));

        S.Recalc();
        ApplyLayout(); RenderPalette(); ShowTab("AC"); RenderAll();
        Status(S.WS.Projects.Count > 1 ? $"Zakázka {S.WS.Name}: {Session.NProj(S.WS.Projects.Count)} – projekt přepnete v navigátoru vlevo, souhrnný kusovník: Soubor → Kusovník celé zakázky"
            : S.PRJ.Items.Count > 0 ? "Připraveno – dvojklikem na spotřebič otevřete jeho vlastnosti, tažením jej přesunete" : "Připraveno");
        // automatický test rozhraní
        int st = Array.IndexOf(args, "--selftest");
        if (st >= 0) { var dir = st + 1 < args.Length ? args[st + 1] : Path.Combine(Path.GetTempPath(), "kj-selftest"); Loaded += async (_, _) => await RunSelfTest(dir); return; }
        // soubor předaný při spuštění (dvojklik na .kjz / .kjp)
        var file = args.FirstOrDefault(a => File.Exists(a));
        if (file != null) Dispatcher.BeginInvoke(new Action(() => OpenPath(file, !file.EndsWith(".kjz", StringComparison.OrdinalIgnoreCase))), DispatcherPriority.ApplicationIdle);
    }

    /* ================= stav, přepočet, ukládání ================= */
    public void Status(string t) => StMsg.Text = t;
    void SaveUi() => saveTimer.Start();
    void Changed() { S.Dirty = true; S.SyncWs(); saveTimer.Stop(); saveTimer.Start(); UpdateTitle(); }
    void UpdateTitle() => Title = $"{(S.Dirty ? "• " : "")}{S.WS.Name}{(S.FilePath != null ? " – " + Path.GetFileName(S.FilePath) : "")} – {APP_NAME} {APP_VER}";

    /// <summary>Uloží stav zakázky pro Zpět (Ctrl+Z).</summary>
    void PushUndo()
    {
        undo.Add(Json.Write(new UndoState { Ws = S.WS, Sel = SELID }));
        if (undo.Count > 60) undo.RemoveAt(0);
        redo.Clear();
    }
    sealed class UndoState { public Workspace Ws { get; set; } = new(); public string? Sel { get; set; } }
    void Undo(bool back)
    {
        var from = back ? undo : redo; var to = back ? redo : undo;
        if (from.Count == 0) { Status(back ? "Není co vrátit" : "Není co obnovit"); return; }
        to.Add(Json.Write(new UndoState { Ws = S.WS, Sel = SELID }));
        var st = Json.Read<UndoState>(from[^1])!; from.RemoveAt(from.Count - 1);
        S.WS = st.Ws; S.WS.Active = Math.Clamp(S.WS.Active, 0, Math.Max(0, S.WS.Projects.Count - 1));
        if (S.WS.Projects.Count == 0) S.DemoWs();
        SELID = st.Sel != null && S.PRJ.Items.Any(x => x.Id == st.Sel) ? st.Sel : null;
        Update(); Changed(); RenderPalette();
        Status(back ? "Vráceno zpět" : "Obnoveno");
    }

    public void Update() { S.Recalc(); RenderAll(); }
    void RenderAll()
    {
        if (TAB is "AC" or "DC") DrawPage();
        RenderRight(); RenderBottom(); RenderTree(); RenderDocTabs(); SyncToolbar(); UpdateTitle();
        StInfo.Text = $"{S.PRJ.Items.Count} spotřebičů · {S.SUM.Bad.Count} nevyhovuje · {S.SUM.Err} chyb · {S.SUM.Warn} upozornění · {S.DB.Info()}";
    }

    Item? ById(string? id) => id == null ? null : S.PRJ.Items.FirstOrDefault(x => x.Id == id);

    /* ================= výkres ================= */
    void BuildEditor()
    {
        editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 80 });
        editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Clamp(UI.BottomH, 80, 900)) });
        var sheetHost = new Grid();
        sheetScroll.Content = sheet; sheet.Scroller = sheetScroll;
        sheetHost.Children.Add(sheetScroll); sheetHost.Children.Add(emptyHint);
        emptyHint.SetResourceReference(TextBlock.ForegroundProperty, "KjTextDim");
        emptyHint.Text = "Projekt je prázdný. Klepněte na komponentu v panelu Komponenty vlevo, nebo ji přetáhněte do výkresu (případně Vložit v nabídce).";
        editor.Children.Add(sheetHost);
        bottomSplit.SetResourceReference(Control.BackgroundProperty, "KjBorder");
        Grid.SetRow(bottomSplit, 1); editor.Children.Add(bottomSplit);
        bottomSplit.DragCompleted += (_, _) => { UI.BottomH = editor.RowDefinitions[2].ActualHeight; SaveUi(); };
        bottomHost.SetResourceReference(Border.BackgroundProperty, "KjPaneBg"); bottomHost.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        Grid.SetRow(bottomHost, 2); editor.Children.Add(bottomHost);

        sheet.ItemPos = id => { var it = ById(id); return it == null ? new Point() : new Point(it.X, it.Y); };
        sheet.Picked += id => Select(id);
        sheet.Activated += id => { Select(id); OpenProps(id); };
        sheet.Pointer += (x, y) => StXY.Text = $"X: {F(x / 4)} mm  Y: {F(y / 4)} mm";
        sheet.Moving += (id, x, y) =>
        {
            var it = ById(id); if (it == null) return;
            double nx = Math.Max(Layout.Snap(x), 160), ny = Math.Max(Layout.Snap(y), Layout.MinY(S.C, Calc.PageOf(it)));
            if (nx == it.X && ny == it.Y) return;
            if (!dragUndo) { PushUndo(); dragUndo = true; }
            it.X = nx; it.Y = ny; ScheduleDraw();
        };
        sheet.Moved += id => { dragUndo = false; var it = ById(id); DrawPage(); Changed(); if (it != null) Status($"{Calc.BmkOf(it)} přesunut na X {F(it.X / 4, 0)} mm, Y {F(it.Y / 4, 0)} mm"); };
        sheet.DroppedPart += (key, id) => { if (id != null) AssignPartTo(id, key); else InsertPart(key); };
        sheet.DroppedNew += (key, x, y) => { var p = key.Split(':'); if (p.Length == 2) AddItem(p[0], p[1], (p[0] == "dc") == (TAB == "DC") ? new Point(x, y) : null); };
        sheet.ZoomChanged += () => StZoom.Text = $"Zoom {Math.Round(sheet.Zoom * 100)} %";
        sheetScroll.PreviewMouseWheel += (_, e) =>
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
            e.Handled = true;
            var mouse = e.GetPosition(sheetScroll); var u = sheet.ToUnits(e.GetPosition(sheet));
            zoom = Math.Clamp(sheet.Zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), .2, 6); sheet.SetZoom(zoom); sheet.UpdateLayout();
            var np = sheet.ToPx(u.X, u.Y);
            sheetScroll.ScrollToHorizontalOffset(np.X - mouse.X); sheetScroll.ScrollToVerticalOffset(np.Y - mouse.Y);
        };
    }
    bool drawQueued;
    void ScheduleDraw()
    {
        if (drawQueued) return; drawQueued = true;
        Dispatcher.BeginInvoke(new Action(() => { drawQueued = false; DrawPage(); }), DispatcherPriority.Render);
    }
    void DrawPage()
    {
        if (TAB is not ("AC" or "DC")) return;
        try
        {
            var sc = Schematic.Page(S.C, TAB, S.EV, S.SUM, S.WS.Name, S.WS.Projects.Count, S.Pcode(S.PRJ), UI.Color, UI.Grid);
            sheet.Grid = UI.Grid; sheet.SelectedId = SELID; sheet.SetScene(sc);
            double vw = sheetScroll.ActualWidth > 0 ? sheetScroll.ActualWidth : Math.Max(ActualWidth - 700, 600);
            sheet.SetZoom(zoom > 0 ? zoom : sheet.FitWidth(vw));
            StZoom.Text = $"Zoom {Math.Round(sheet.Zoom * 100)} %";
            emptyHint.Visibility = S.PRJ.Items.Any(x => Calc.PageOf(x) == TAB) ? Visibility.Collapsed : Visibility.Visible;
        }
        catch (Exception e) { App.Log(e); Status("Výkres nelze vykreslit: " + e.Message); }
    }
    void ZoomBy(double f) { zoom = Math.Clamp((zoom > 0 ? zoom : sheet.Zoom) * f, .2, 6); DrawPage(); }
    void ZoomFit() { zoom = sheet.FitZoom(sheetScroll.ActualWidth, sheetScroll.ActualHeight); DrawPage(); }
    void ZoomWidth() { zoom = 0; DrawPage(); }
    void ScrollToSelected()
    {
        if (SELID == null) return; var r = sheet.BoundsOf(SELID); if (r == null) return;
        var v = r.Value;
        if (v.Left < sheetScroll.HorizontalOffset || v.Right > sheetScroll.HorizontalOffset + sheetScroll.ViewportWidth) sheetScroll.ScrollToHorizontalOffset(Math.Max(0, v.Left - 40));
        if (v.Top < sheetScroll.VerticalOffset || v.Bottom > sheetScroll.VerticalOffset + sheetScroll.ViewportHeight) sheetScroll.ScrollToVerticalOffset(Math.Max(0, v.Top - 40));
    }

    /* ================= práce se spotřebiči ================= */
    public void AddItem(string kind, string type, Point? at = null)
    {
        if (kind == "ac" && !LOAD.ContainsKey(type) || kind == "dc" && !DCT.ContainsKey(type) || kind is not ("ac" or "dc" or "pv")) return;
        PushUndo();
        var c = S.C; var it = c.MakeItem(kind, type); S.PRJ.Items.Add(it);
        if (at != null) { it.X = Math.Max(Layout.Snap(at.Value.X), 160); it.Y = Math.Max(Layout.Snap(at.Value.Y), Layout.MinY(c, Calc.PageOf(it))); }
        else Layout.AutoPlace(c, it, S.EV);
        SELID = it.Id; S.Recalc();
        if (TAB != Calc.PageOf(it)) ShowTab(Calc.PageOf(it));
        RenderAll(); Changed(); Dispatcher.BeginInvoke(new Action(ScrollToSelected), DispatcherPriority.Loaded);
        Status($"Vložen {Calc.BmkOf(it)} {it.Name} – dvojklikem nebo Enter otevřete vlastnosti");
    }
    void DupItem(string id)
    {
        var src = ById(id); if (src == null) return;
        PushUndo();
        var it = Json.DeepClone(src); it.Id = Ids.NewIid(); it.Num = ++S.PRJ.Seq;
        S.PRJ.Items.Add(it); Layout.AutoPlace(S.C, it, S.EV); SELID = it.Id; Update(); Changed();
        Status($"Duplikováno jako {Calc.BmkOf(it)}");
    }
    void RemoveItem(string id)
    {
        var it = ById(id); if (it == null) return;
        PushUndo(); S.PRJ.Items.Remove(it); if (SELID == id) SELID = null; Update(); Changed();
        Status($"Odstraněn {Calc.BmkOf(it)} {it.Name} (Ctrl+Z vrátí)");
    }
    void Select(string? id, bool page = false)
    {
        SELID = id != null && ById(id) != null ? id : null;
        if (SELID != null && page && TAB != Calc.PageOf(ById(SELID)!)) ShowTab(Calc.PageOf(ById(SELID)!));
        sheet.SelectedId = SELID; sheet.InvalidateVisual();
        RenderRight(); RenderBottom(); RenderTree();
        if (page) Dispatcher.BeginInvoke(new Action(ScrollToSelected), DispatcherPriority.Loaded);
    }
    void FindItem(string q)
    {
        q = q.Trim().ToLowerInvariant(); if (q == "") return;
        var it = S.PRJ.Items.FirstOrDefault(x => $"{Calc.BmkOf(x)} {x.Name} {Calc.LabelOf(x)}".ToLowerInvariant().Contains(q));
        if (it != null) Select(it.Id, true); else Status("Spotřebič nenalezen");
    }
    void Override(string id, string key, string value)
    {
        var it = ById(id); if (it == null) return;
        PushUndo(); Props.Set(it, key, value); Update(); Changed();
        Status(value != "" ? "Ruční volba – výsledky přepočteny pro vybraný přístroj" : "Obnovena automatická volba");
    }

    /* ================= dialog vlastností ================= */
    public void OpenProps(string? id)
    {
        if (id == null) { Status("Nejprve vyberte spotřebič ve výkresu nebo v seznamu"); return; }
        var it = ById(id); if (it == null) return;
        new PropertiesDialog(this, it.Kind, id).ShowDialog();
    }
    void OpenPrjProps() => new PropertiesDialog(this, "prj", null).ShowDialog();
    void OpenWsProps() => new PropertiesDialog(this, "ws", null).ShowDialog();

    /// <summary>Převzetí vlastností z dialogu.</summary>
    public void ApplyProperties(string kind, string? id, object draft)
    {
        PushUndo();
        if (draft is Project d)
        {
            var p = S.PRJ;
            p.Name = string.IsNullOrWhiteSpace(d.Name) ? "Projekt" : (d.Name.Length > 80 ? d.Name[..80] : d.Name);
            p.Code = (d.Code ?? "").Trim(); if (p.Code.Length > 20) p.Code = p.Code[..20];
            p.Note = d.Note ?? ""; p.Category = d.Category; p.Supply = d.Supply; p.Earth = d.Earth; p.Ra = d.Ra; p.Ik = d.Ik; p.Zs0 = d.Zs0; p.Beta = d.Beta;
            p.Prot = d.Prot; p.MfrMode = d.MfrMode; p.Manufacturer = d.Manufacturer; p.Terminals = d.Terminals; p.Psu = d.Psu; p.Spd = d.Spd;
            RenderPalette();
        }
        else if (draft is Workspace w)
        {
            string Cut(string s) => (s ?? "").Length > 120 ? s![..120] : s ?? "";
            S.WS.Name = string.IsNullOrWhiteSpace(w.Name) ? "Zakázka" : Cut(w.Name); S.WS.Customer = Cut(w.Customer); S.WS.Site = Cut(w.Site); S.WS.Note = Cut(w.Note);
        }
        else if (draft is Item src)
        {
            var it = ById(id); if (it == null) return;
            var (x, y, iid, num) = (it.X, it.Y, it.Id, it.Num);
            foreach (var pi in typeof(Item).GetProperties()) if (pi.CanWrite && pi.CanRead) pi.SetValue(it, pi.GetValue(src));
            it.X = x; it.Y = y; it.Id = iid; it.Num = num;
        }
        Update(); Changed();
        Status("Vlastnosti použity – vyhodnocení přepočteno");
    }

    /* ================= projekty a zakázka ================= */
    void SetActive(int i, string tab = "AC")
    {
        if (i < 0 || i >= S.WS.Projects.Count) return;
        if (i != S.WS.Active) { S.WS.Active = i; SELID = null; zoom = 0; S.Recalc(); RenderPalette(); Status($"Aktivní projekt: {S.Pcode(S.PRJ)} {S.PRJ.Name}"); Changed(); }
        UI.Open["p:" + S.PRJ.Id] = true;
        ShowTab(tab); RenderAll();
    }
    void NewProject() { PushUndo(); S.NewProject(); SELID = null; zoom = 0; S.Recalc(); RenderPalette(); ShowTab("AC"); RenderAll(); Changed(); OpenPrjProps(); Status("Nový projekt v zakázce – zadejte název a označení, pak vložte spotřebiče z panelu Komponenty vlevo"); }
    void DupProject() { PushUndo(); S.DupProject(); SELID = null; S.Recalc(); ShowTab("AC"); RenderAll(); Changed(); Status($"Projekt duplikován jako {S.PRJ.Name}"); }
    void RemoveProject()
    {
        if (S.WS.Projects.Count < 2)
        {
            if (S.PRJ.Items.Count > 0 && Ask($"Zakázka obsahuje jen tento projekt. Vyprázdnit projekt „{S.PRJ.Name}“?") != MessageBoxResult.Yes) return;
        }
        else if (Ask($"Odstranit projekt „{S.PRJ.Name}“ ({S.PRJ.Items.Count} spotřebičů) ze zakázky?") != MessageBoxResult.Yes) return;
        var name = S.PRJ.Name; PushUndo(); S.RemoveProject(); SELID = null; S.Recalc(); RenderPalette(); ShowTab("AC"); RenderAll(); Changed();
        Status($"Projekt {name} odstraněn (Ctrl+Z vrátí)");
    }
    void MoveProject(int d) { PushUndo(); S.MoveProject(d); RenderAll(); Changed(); }
    MessageBoxResult Ask(string q, MessageBoxButton b = MessageBoxButton.YesNo) => MessageBox.Show(this, q, APP_NAME, b, MessageBoxImage.Question);
    bool ConfirmDiscard()
    {
        if (!S.Dirty) return true;
        var r = Ask($"Zakázka „{S.WS.Name}“ obsahuje neuložené změny. Uložit je do souboru?", MessageBoxButton.YesNoCancel);
        if (r == MessageBoxResult.Cancel) return false;
        if (r == MessageBoxResult.Yes) return SaveWs(false);
        return true;
    }
    void NewWs()
    {
        if (!ConfirmDiscard()) return;
        PushUndo(); S.NewWs(); SELID = null; zoom = 0; S.Recalc(); RenderPalette(); ShowTab("AC"); RenderAll(); S.SyncWs(); S.SaveStore(); UpdateTitle();
        OpenWsProps(); Status("Nová zakázka – zadejte název, projekty přidáte příkazem Nový projekt");
    }
    void OpenDialog(bool asImport)
    {
        if (!asImport && !ConfirmDiscard()) return;
        var dlg = new OpenFileDialog { Filter = "Zakázka nebo projekt konfigurátoru (*.kjz;*.kjp;*.json)|*.kjz;*.kjp;*.json|Všechny soubory (*.*)|*.*", Title = asImport ? "Importovat projekt" : "Otevřít zakázku" };
        if (dlg.ShowDialog(this) == true) OpenPath(dlg.FileName, asImport);
    }
    void OpenPath(string path, bool asImport)
    {
        try
        {
            PushUndo();
            var msg = S.OpenFile(path, asImport);
            SELID = null; zoom = 0; S.Recalc(); RenderPalette(); ShowTab("AC"); RenderAll(); S.SyncWs(); S.SaveStore(); UpdateTitle(); BuildMenu();
            Status(msg);
        }
        catch (Exception e) { undo.RemoveAt(undo.Count - 1); App.Log(e); MessageBox.Show(this, "Soubor nelze otevřít: " + e.Message, APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    bool SaveWs(bool saveAs)
    {
        var path = S.FilePath;
        if (saveAs || path == null || !path.EndsWith(".kjz", StringComparison.OrdinalIgnoreCase))
        {
            var dlg = new SaveFileDialog { Filter = "Zakázka konfigurátoru (*.kjz)|*.kjz", FileName = Session.SafeName(S.WS.Name, "zakazka") + ".kjz", Title = "Uložit zakázku" };
            if (dlg.ShowDialog(this) != true) return false;
            path = dlg.FileName;
        }
        try { S.SaveWsTo(path); S.SaveStore(); UpdateTitle(); BuildMenu(); Status($"Zakázka uložena ({Session.NProj(S.WS.Projects.Count)}): {path}"); return true; }
        catch (Exception e) { App.Log(e); MessageBox.Show(this, "Zakázku nelze uložit: " + e.Message, APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
    }
    void ExportProject()
    {
        var dlg = new SaveFileDialog { Filter = "Projekt konfigurátoru (*.kjp)|*.kjp", FileName = Session.SafeName(S.PRJ.Name, "projekt") + ".kjp", Title = "Exportovat projekt" };
        if (dlg.ShowDialog(this) != true) return;
        try { File.WriteAllText(dlg.FileName, S.PrjJson(), new System.Text.UTF8Encoding(false)); Status("Projekt exportován: " + dlg.FileName); }
        catch (Exception e) { MessageBox.Show(this, "Projekt nelze uložit: " + e.Message, APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    void OnClosing(object? sender, CancelEventArgs e)
    {
        UI.WinMax = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal) { UI.WinW = ActualWidth; UI.WinH = ActualHeight; }
        if (UI.Nav) UI.LeftW = LeftCol.ActualWidth; if (UI.Right) UI.RightW = RightCol.ActualWidth;
        S.SaveStore();
    }

    /* ================= klávesnice ================= */
    void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var focus = Keyboard.FocusedElement;
        bool inField = focus is TextBox || focus is ComboBox || focus is ComboBoxItem || focus is PasswordBox;
        if (ctrl && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && e.Key == Key.D) { ShowTab("portal"); e.Handled = true; return; }
        if (ctrl && e.Key == Key.S) { SaveWs(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled = true; return; }
        if (ctrl && e.Key == Key.O) { OpenDialog(false); e.Handled = true; return; }
        if (ctrl && e.Key == Key.N) { NewWs(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.P) { PrintBom(false); e.Handled = true; return; }
        if (ctrl && e.Key == Key.F) { SearchBox.Focus(); SearchBox.SelectAll(); e.Handled = true; return; }
        if (inField) return;
        if (ctrl && e.Key == Key.Z) { Undo(true); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Y) { Undo(false); e.Handled = true; return; }
        if (ctrl && (e.Key == Key.OemPlus || e.Key == Key.Add)) { ZoomBy(1.25); e.Handled = true; return; }
        if (ctrl && (e.Key == Key.OemMinus || e.Key == Key.Subtract)) { ZoomBy(1 / 1.25); e.Handled = true; return; }
        if (ctrl && e.Key == Key.D0) { ZoomFit(); e.Handled = true; return; }
        var it = ById(SELID); if (it == null) return;
        if (e.Key == Key.Delete) { RemoveItem(it.Id); e.Handled = true; }
        else if (e.Key == Key.Enter) { OpenProps(it.Id); e.Handled = true; }
        else if (e.Key == Key.Escape) { Select(null); e.Handled = true; }
        else if (ctrl && e.Key == Key.D) { DupItem(it.Id); e.Handled = true; }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && TAB is "AC" or "DC" && (focus == null || focus == sheet || focus is Window || focus == sheetScroll))
        {
            double st = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 4 * Layout.GRIDU : Layout.GRIDU;
            PushUndo();
            if (e.Key == Key.Left) it.X = Math.Max(it.X - st, 160); if (e.Key == Key.Right) it.X += st;
            if (e.Key == Key.Up) it.Y = Math.Max(it.Y - st, Layout.MinY(S.C, Calc.PageOf(it))); if (e.Key == Key.Down) it.Y += st;
            DrawPage(); Changed(); e.Handled = true;
        }
    }

    /* ================= rozvržení ================= */
    void ApplyLayout()
    {
        LeftDock.Visibility = LeftSplit.Visibility = UI.Nav ? Visibility.Visible : Visibility.Collapsed;
        LeftCol.Width = UI.Nav ? new GridLength(Math.Clamp(UI.LeftW, 180, 600)) : new GridLength(0); LeftSplitCol.Width = UI.Nav ? new GridLength(5) : new GridLength(0);
        RightDock.Visibility = RightSplit.Visibility = UI.Right ? Visibility.Visible : Visibility.Collapsed;
        RightCol.Width = UI.Right ? new GridLength(Math.Clamp(UI.RightW, 260, 700)) : new GridLength(0); RightSplitCol.Width = UI.Right ? new GridLength(5) : new GridLength(0);
        bool bottom = UI.Bottom || !UI.Drawing;
        editor.RowDefinitions[0].Height = UI.Drawing ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        editor.RowDefinitions[0].MinHeight = UI.Drawing ? 80 : 0;
        editor.RowDefinitions[2].Height = !bottom ? new GridLength(0) : UI.Drawing ? new GridLength(Math.Clamp(UI.BottomH, 80, 900)) : new GridLength(1, GridUnitType.Star);
        bottomSplit.Visibility = bottom && UI.Drawing ? Visibility.Visible : Visibility.Collapsed;
        bottomHost.Visibility = bottom ? Visibility.Visible : Visibility.Collapsed;
        SyncToolbar();
    }
    void OpenBottom(string tab)
    {
        ToEditor();
        if (UI.Bottom && UI.Btab == tab && UI.Drawing) UI.Bottom = false; else { UI.Bottom = true; UI.Btab = tab; }
        ApplyLayout(); RenderBottom(); SaveUi();
    }
    void SetDrawing(bool on)
    {
        UI.Drawing = on; if (!on && UI.Btab != "bom") UI.Btab = "list";
        ToEditor(); ApplyLayout(); RenderBottom(); if (on) { zoom = 0; DrawPage(); }
        SaveUi(); BuildMenu();
    }
    void ToEditor() { if (TAB is not ("AC" or "DC")) ShowTab("AC"); }
    void SetTheme(bool dark) { S.Store.Theme = dark ? "dark" : "light"; App.ApplyTheme(dark); SaveUi(); BuildMenu(); RenderAll(); }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception e) { App.Log(e); }
    }
}
