using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kj.Core;
using static Kj.Core.Defs;
using static Kj.Core.Fmt;

namespace Kj.App;

/// <summary>Dialog vlastností: karta s vlastnostmi (záhlaví s označením, tabulka Vlastnost / Hodnota s filtrem kategorií),
/// u spotřebiče navíc karty Artikly a Výsledky; tlačítka OK, Storno a Převzít.</summary>
public sealed class PropertiesDialog : Window
{
    readonly MainWindow main;
    readonly string kind;          // ac / dc / pv / prj / ws
    readonly string? itemId;
    readonly object draft;
    readonly List<Section> secs;
    int cat = -1;                  // -1 = všechny kategorie
    string sig = "";

    readonly TabControl tabs = new();
    readonly StackPanel headPanel = new();
    readonly ComboBox catBox = new() { MinWidth = 220 };
    readonly Grid table = new();
    readonly ScrollViewer tableScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly ContentControl artikly = new(), vysledky = new();
    readonly TextBlock info = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    static readonly Dictionary<string, string> TAB0 = new() { ["ac"] = "Spotřebič AC", ["dc"] = "Spotřebič DC", ["pv"] = "Fotovoltaický systém", ["prj"] = "Projekt", ["ws"] = "Zakázka" };

    Session S => main.S;
    bool IsItem => kind is "ac" or "dc" or "pv";

    public PropertiesDialog(MainWindow owner, string kind, string? itemId)
    {
        main = owner; this.kind = kind; this.itemId = itemId; Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; ResizeMode = ResizeMode.CanResizeWithGrip;
        Width = Math.Min(760, SystemParameters.WorkArea.Width - 40); Height = Math.Min(kind == "ws" ? 460 : 780, SystemParameters.WorkArea.Height - 40); MinWidth = 520; MinHeight = 360;
        Icon = owner.Icon;
        secs = main.Forms.For(kind);
        draft = kind switch
        {
            "prj" => S.PRJ.CloneShallowSettings(),
            "ws" => new Workspace { Name = S.WS.Name, Customer = S.WS.Customer, Site = S.WS.Site, Note = S.WS.Note },
            _ => S.PRJ.Items.First(x => x.Id == itemId).Clone(),
        };
        if (kind == "prj") { var p = (Project)draft; p.Items = new(); }
        Build();
        Render();
        Loaded += (_, _) => FocusFirst();
    }

    string TitleText() => kind switch
    {
        "prj" => $"Vlastnosti (projekt): {S.Pcode(S.PRJ)} {((Project)draft).Name}",
        "ws" => $"Vlastnosti (zakázka): {((Workspace)draft).Name}",
        _ => $"Vlastnosti (komponenty): {TAB0[kind]}",
    };

    void Build()
    {
        Title = TitleText();
        var root = new Grid { Margin = new Thickness(10, 10, 10, 8) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // karta vlastností
        var p0 = new Grid { Margin = new Thickness(8) };
        p0.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        p0.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        p0.Children.Add(headPanel);
        var gb = new GroupBox { Header = "Vlastnosti", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(6) };
        Grid.SetRow(gb, 1); p0.Children.Add(gb);
        var gbGrid = new Grid();
        gbGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        gbGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        gbGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        tools.Children.Add(new TextBlock { Text = "Kategorie:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        catBox.Items.Add("Všechny kategorie"); foreach (var s in secs) catBox.Items.Add(s.T);
        catBox.SelectedIndex = 0;
        catBox.SelectionChanged += (_, _) => { cat = catBox.SelectedIndex - 1; RenderTable(); };
        tools.Children.Add(catBox); gbGrid.Children.Add(tools);
        // záhlaví tabulky Vlastnost / Hodnota
        var th = new Grid(); th.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) }); th.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
        var h1 = HeadCell("Vlastnost"); var h2 = HeadCell("Hodnota"); Grid.SetColumn(h2, 1); th.Children.Add(h1); th.Children.Add(h2);
        Grid.SetRow(th, 1); gbGrid.Children.Add(th);
        var tableBorder = new Border { BorderThickness = new Thickness(1, 0, 1, 1), Child = tableScroll };
        tableBorder.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        tableScroll.Content = table;
        Grid.SetRow(tableBorder, 2); gbGrid.Children.Add(tableBorder);
        gb.Content = gbGrid;
        tabs.Items.Add(new TabItem { Header = TAB0[kind], Content = p0 });
        if (IsItem)
        {
            tabs.Items.Add(new TabItem { Header = "Artikly", Content = new ScrollViewer { Content = artikly, Margin = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            tabs.Items.Add(new TabItem { Header = "Výsledky", Content = new ScrollViewer { Content = vysledky, Margin = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
            tabs.SelectionChanged += (_, e) => { if (e.Source == tabs) RenderExtra(); };
        }
        root.Children.Add(tabs);

        // tlačítka
        var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var btns = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(btns, Dock.Right);
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        var cancel = new Button { Content = "Storno", IsCancel = true, MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        var apply = new Button { Content = "Převzít", MinWidth = 88, Margin = new Thickness(6, 0, 0, 0) };
        ok.Click += (_, _) => { CommitFocused(); Apply(); DialogResult = true; };
        apply.Click += (_, _) => { CommitFocused(); Apply(); };
        btns.Children.Add(ok); btns.Children.Add(cancel); btns.Children.Add(apply);
        foot.Children.Add(btns);
        info.SetResourceReference(TextBlock.ForegroundProperty, "KjTextDim");
        foot.Children.Add(info);
        Grid.SetRow(foot, 1); root.Children.Add(foot);
        Content = root;
    }
    static Border HeadCell(string t)
    {
        var b = new Border { Padding = new Thickness(8, 4, 8, 4), BorderThickness = new Thickness(1, 1, 0, 1) };
        b.SetResourceReference(Border.BackgroundProperty, "KjPaneHeaderBg"); b.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
        b.Child = UiKit.Txt(t, 12, true, "KjText"); return b;
    }

    void Render()
    {
        Title = TitleText();
        // záhlaví karty: pole s popiskem nad polem ve dvou sloupcích
        headPanel.Children.Clear();
        var ug = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var (l, v) in HeadFields())
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 10, 6) };
            sp.Children.Add(new TextBlock { Text = l, Margin = new Thickness(0, 0, 0, 2) });
            sp.Children.Add(new TextBox { Text = v, IsReadOnly = true, IsTabStop = false });
            ug.Children.Add(sp);
        }
        headPanel.Children.Add(ug);
        RenderTable();
        UpdateInfo();
    }

    List<(string, string)> HeadFields()
    {
        if (kind == "ws") return new() { ("Projektů", S.WS.Projects.Count.ToString()), ("Spotřebičů", S.WS.Projects.Sum(p => p.Items.Count).ToString()) };
        if (kind == "prj") return new() { ("Zakázka", S.WS.Name), ("Pořadí v zakázce", $"{S.WS.Active + 1} / {S.WS.Projects.Count}") };
        var d = (Item)draft; var pg = Calc.PageOf(d); var pc = S.Pcode(S.PRJ);
        return new() { ("Zobrazené BMK", Calc.BmkOf(d)), ("Úplné BMK", $"={pg}{pc}{Calc.BmkOf(d)}"), ("Popis funkce", Calc.LabelOf(d)), ("Strana", pg == "AC" ? $"={pg}{pc}/1  Hlavní rozvod AC" : $"={pg}{pc}/2  Rozvod DC") };
    }

    IEnumerable<(Section s, int i)> Secs() => secs.Select((s, i) => (s, i)).Where(x => cat < 0 || x.i == cat);
    string Sig() => string.Join("|", Secs().Select(x => string.Join(",", x.s.F.Where(f => f.Show == null || f.Show(draft)).Select(f => f.K))));

    void RenderTable()
    {
        double off = tableScroll.VerticalOffset;
        table.Children.Clear(); table.RowDefinitions.Clear(); table.ColumnDefinitions.Clear();
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
        int r = 0;
        foreach (var (s, _) in Secs())
        {
            if (cat < 0)
            {
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var c = UiKit.Category(s.T); c.Margin = new Thickness(0); Grid.SetRow(c, r); Grid.SetColumnSpan(c, 2); table.Children.Add(c); r++;
            }
            foreach (var f in s.F)
            {
                if (f.Show != null && !f.Show(draft)) continue;
                table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool dis = f.Dis != null && f.Dis(draft);
                var lab = new Border { Padding = new Thickness(8, 5, 8, 5), BorderThickness = new Thickness(0, 0, 1, 1) };
                lab.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
                var lt = new TextBlock { Text = f.L, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Opacity = dis ? .55 : 1 };
                lab.Child = lt; Grid.SetRow(lab, r); table.Children.Add(lab);
                var cell = new Border { Padding = new Thickness(6, 3, 6, 3), BorderThickness = new Thickness(0, 0, 0, 1) };
                cell.SetResourceReference(Border.BorderBrushProperty, "KjBorder");
                var sp = new StackPanel();
                sp.Children.Add(Editor(f, dis));
                var help = f.Hf != null ? SafeHelp(f) : f.H;
                if (!string.IsNullOrEmpty(help)) { var h = UiKit.Txt(help, 11, false, "KjTextDim", true); h.Margin = new Thickness(2, 2, 0, 0); sp.Children.Add(h); }
                cell.Child = sp; Grid.SetRow(cell, r); Grid.SetColumn(cell, 1); table.Children.Add(cell);
                r++;
            }
        }
        sig = Sig();
        tableScroll.UpdateLayout(); tableScroll.ScrollToVerticalOffset(off);
    }
    string SafeHelp(Field f) { try { return f.Hf!(draft); } catch { return ""; } }

    static string NumText(object? v) => v switch { double d => d.ToString("0.############", CultureInfo.InvariantCulture).Replace('.', ','), int i => i.ToString(), _ => v?.ToString() ?? "" };
    static bool TryNum(string s, out double v) => double.TryParse((s ?? "").Trim().Replace(" ", "").Replace(' ', ' ').Replace(" ", "").Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);

    FrameworkElement Editor(Field f, bool dis)
    {
        switch (f.T)
        {
            case "chk":
                {
                    var cb = new CheckBox { IsChecked = Props.Get(draft, f.K) is true, IsEnabled = !dis, VerticalAlignment = VerticalAlignment.Center, Content = "Ano" };
                    cb.Click += (_, _) => { if (Set(f, cb.IsChecked == true)) RenderTable(); UpdateInfo(); };
                    return cb;
                }
            case "sel":
            case "rad":
                {
                    var opts = f.O!(draft); var cur = Props.Str(draft, f.K);
                    var box = new ComboBox { IsEnabled = !dis, HorizontalAlignment = HorizontalAlignment.Stretch };
                    int sel = -1;
                    foreach (var (v, t) in opts) { box.Items.Add(new ComboBoxItem { Content = t, Tag = v }); if (v == cur) sel = box.Items.Count - 1; }
                    box.SelectedIndex = sel;
                    box.SelectionChanged += (_, _) =>
                    {
                        if (box.SelectedItem is not ComboBoxItem ci || ci.Tag is not string v || v == Props.Str(draft, f.K)) return;
                        object val = f.K == "grouping" ? double.Parse(v, CultureInfo.InvariantCulture) : v;
                        if (Set(f, val)) Dispatcher.BeginInvoke(new Action(() => { Render(); }));
                    };
                    return box;
                }
            case "num":
                {
                    var tb = new TextBox { Text = NumText(Props.Get(draft, f.K)), IsEnabled = !dis, Tag = f };
                    var tip = new List<string>(); if (f.Min != null) tip.Add($"min. {NumText(f.Min)}"); if (f.Max != null) tip.Add($"max. {NumText(f.Max)}");
                    if (tip.Count > 0) tb.ToolTip = string.Join(", ", tip);
                    tb.TextChanged += (_, _) =>
                    {
                        if (TryNum(tb.Text, out var v)) { tb.ClearValue(Control.BorderBrushProperty); if (Set(f, v)) UpdateInfo(); }
                        else tb.SetResourceReference(Control.BorderBrushProperty, "KjBad");
                    };
                    tb.LostKeyboardFocus += (_, _) => NumCommitted();
                    tb.PreviewKeyDown += (_, e) =>
                    {
                        if (e.Key is Key.Up or Key.Down && f.Step != null && TryNum(tb.Text, out var v))
                        {
                            v += (e.Key == Key.Up ? 1 : -1) * f.Step.Value * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
                            if (f.Min != null) v = Math.Max(v, f.Min.Value); if (f.Max != null) v = Math.Min(v, f.Max.Value);
                            v = Math.Round(v, 6); tb.Text = NumText(v); tb.CaretIndex = tb.Text.Length; e.Handled = true;
                        }
                    };
                    return tb;
                }
            default:
                {
                    var tb = new TextBox { Text = Props.Str(draft, f.K), MaxLength = kind == "ws" ? 120 : 80, IsEnabled = !dis, Tag = f };
                    tb.TextChanged += (_, _) => { Set(f, tb.Text); if (f.K == "name") Title = TitleText(); UpdateInfo(); };
                    return tb;
                }
        }
    }
    /// <summary>Po dokončení zápisu čísla: změní-li se zobrazené vlastnosti (např. Lmain při Np > 1), tabulka se překreslí.</summary>
    void NumCommitted() { if (Sig() != sig) Dispatcher.BeginInvoke(new Action(RenderTable)); }

    /// <summary>Zápis hodnoty do konceptu včetně navazujících úprav (jako ve verzi 1.x).</summary>
    bool Set(Field f, object v)
    {
        var k = f.K;
        if (draft is Item d)
        {
            var prev = Props.Str(d, k);
            if (!Props.Set(d, k, v)) return false;
            var c = new Calc(S.DB, S.PRJ);
            if (kind == "ac")
            {
                if (k == "loadType" && LOAD.TryGetValue(d.LoadType, out var L))
                {
                    d.TripChar = L.Def; d.MaxDrop = L.Drop;
                    if (L.Motor && d.Cosphi > .9) d.Cosphi = .85; if (!L.Motor && d.Cosphi < .9) d.Cosphi = .95;
                    if (LOAD.TryGetValue(prev, out var pl) && d.Name == pl.Label) d.Name = L.Label;
                }
                if (k is "network" or "prot" or "loadType" or "tripChar") { d.SelBr = ""; d.SelRcd = ""; }
                if (k is "network" or "cableFamily") d.SelCab = "";
                c.NormItem(d);
            }
            if (kind == "dc")
            {
                if (k is "U" or "dcProt") d.SelBr = "";
                if (k is "mat" or "ins") d.SelCab = "";
                if (k == "dcType" && DCT.TryGetValue(d.DcType, out var t))
                {
                    if (DCT.TryGetValue(prev, out var pt) && d.Name == pt.Label) d.Name = t.Label;
                    d.U = t.U; d.Power = t.Power; d.MaxDrop = t.MaxDrop; d.SelBr = ""; d.SelCab = "";
                }
            }
            if (kind == "pv" && k == "acNet") d.Phase = "auto";
            return true;
        }
        return Props.Set(draft, k, v);
    }

    EvalResult? Eval()
    {
        if (draft is not Item d) return null;
        try { return new Calc(S.DB, S.PRJ).EvalItem(d.Clone()); } catch { return null; }
    }

    void UpdateInfo()
    {
        if (draft is Project p) { info.Text = $"{NetFor(p.Supply, p.Earth).Short} · {(p.Category == "domestic" ? "domovní" : "průmyslová")} instalace"; return; }
        if (draft is Workspace) { info.Text = Session.NProj(S.WS.Projects.Count); return; }
        var ev = Eval(); if (ev == null) { info.Text = ""; return; }
        var sh = ev.Short;
        info.Text = $"Ib {F(ev.Ib, 1)} A · {sh.Prot} · {sh.Cab}{(sh.Du != null ? " · ΔU " + F(sh.Du) + " %" : "")} · {(ev.Pass ? "vyhovuje" : "nevyhovuje")}";
        info.SetResourceReference(TextBlock.ForegroundProperty, ev.Pass ? "KjOk" : "KjBad");
    }

    void RenderExtra()
    {
        if (!IsItem) return;
        var ev = Eval();
        if (tabs.SelectedIndex == 1)
        {
            var sp = new StackPanel();
            var dg = UiKit.Table(new UiKit.Col[] { new("BMK", "Bmk", 70, Mono: true), new("Množství", "Qty", 80, true), new("Popis", "Desc", -3, Wrap: true), new("Výrobce", "M", 90), new("Typové číslo", "Code", 130, Mono: true), new("Obj. číslo", "Ord", 100, Mono: true), new("Cena/j. s DPH", "Price", 100, true) });
            dg.ItemsSource = (ev?.Bom ?? new()).Select(l => new { l.Bmk, Qty = l.Unit == "m" ? $"{F(l.Q, 0)} m" : $"{J(l.Q)} ks", l.Desc, l.M, l.Code, l.Ord, Price = Czk(l.Pr.Vat) }).ToList();
            dg.MinHeight = 120; sp.Children.Add(dg);
            sp.Children.Add(UiKit.Txt("Artikly odpovídají aktuálnímu návrhu (automatická nebo ruční volba přístrojů). Ruční volbu přístroje provedete v panelu Vyhodnocení vpravo.", 11.5, false, "KjTextDim", true));
            artikly.Content = sp;
        }
        else if (tabs.SelectedIndex == 2)
        {
            var sp = new StackPanel();
            if (ev == null) sp.Children.Add(UiKit.Empty("Výpočet selhal."));
            else
            {
                sp.Children.Add(UiKit.KvGrid(ev.Kpis));
                foreach (var m in ev.Meters) sp.Children.Add(UiKit.Meter(m));
                sp.Children.Add(UiKit.ShortMsgs(ev.Msgs));
            }
            vysledky.Content = sp;
        }
    }

    void CommitFocused()
    {
        // hodnota rozepsaného pole se zapisuje průběžně; zde jen přesun fokusu, aby proběhla validace
        if (Keyboard.FocusedElement is TextBox tb && tb.Tag is Field) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    void Apply()
    {
        try { main.ApplyProperties(kind, itemId, draft); }
        catch (Exception e) { App.Log(e); MessageBox.Show(this, "Vlastnosti nelze použít: " + e.Message, Defs.APP_NAME, MessageBoxButton.OK, MessageBoxImage.Warning); }
        if (IsItem) { var it = S.PRJ.Items.FirstOrDefault(x => x.Id == itemId); if (it != null) { /* koncept zůstává pro další úpravy */ } }
        Render(); RenderExtra();
    }

    /* ----- pro autotest rozhraní ----- */
    internal void SelectTab(int i) { if (i < tabs.Items.Count) tabs.SelectedIndex = i; }
    internal void TestEdit()
    {
        var tb = table.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SelectMany(sp => sp.Children.OfType<TextBox>()).FirstOrDefault(t => t.Tag is Field f && f.T == "num");
        if (tb != null && TryNum(tb.Text, out var v)) { tb.Text = NumText(Math.Round(v * 1.1 + 1, 2)); NumCommitted(); }
        var cb = table.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().SelectMany(sp => sp.Children.OfType<ComboBox>()).FirstOrDefault(c => c.IsEnabled && c.Items.Count > 1);
        if (cb != null) cb.SelectedIndex = (cb.SelectedIndex + 1) % cb.Items.Count;
    }
    internal void TestApply() { CommitFocused(); Apply(); }

    void FocusFirst()
    {
        var first = table.Children.OfType<Border>().Select(b => b.Child).OfType<StackPanel>().Select(sp => sp.Children.OfType<Control>().FirstOrDefault()).FirstOrDefault(c => c != null && c.IsEnabled);
        if (first is TextBox tb) { tb.Focus(); tb.SelectAll(); } else first?.Focus();
    }
}
