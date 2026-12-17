using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kj.Core;
using static Kj.Core.Defs;

namespace Kj.App;

/// <summary>Automatický test rozhraní (spuštění s parametrem --selftest &lt;složka&gt;): projde hlavní funkce,
/// uloží snímky oken a protokol report.txt. Používá dočasné úložiště, data uživatele nemění.</summary>
public partial class MainWindow
{
    readonly List<string> report = new();
    int fails;

    async Task Idle() { await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); await Task.Delay(120); await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }

    void Snap(Visual v, string dir, string name)
    {
        try
        {
            if (v is FrameworkElement fe) fe.UpdateLayout();
            var dpi = VisualTreeHelper.GetDpi(v);
            var size = v is Window w ? new Size(w.ActualWidth, w.ActualHeight) : v is FrameworkElement f ? new Size(f.ActualWidth, f.ActualHeight) : new Size(800, 600);
            int pw = Math.Max(1, (int)Math.Ceiling(size.Width * dpi.DpiScaleX)), ph = Math.Max(1, (int)Math.Ceiling(size.Height * dpi.DpiScaleY));
            var rtb = new RenderTargetBitmap(pw, ph, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            // podklad (okno bez rámečku má průhledné okraje)
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawRectangle(Theme.Ui("KjChromeBg"), null, new Rect(0, 0, size.Width, size.Height));
            rtb.Render(dv); rtb.Render(v);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            using var fs = File.Create(Path.Combine(dir, name + ".png")); enc.Save(fs);
        }
        catch (Exception e) { Fail("snímek " + name, e); }
    }
    void Ok(string step, string info = "") => report.Add($"OK   {step}{(info != "" ? " – " + info : "")}");
    void Fail(string step, Exception e) { fails++; report.Add($"FAIL {step} – {e.GetType().Name}: {e.Message}"); App.Log(e); }
    void Check(string step, bool cond, string info) { if (cond) Ok(step, info); else { fails++; report.Add($"FAIL {step} – {info}"); } }

    async Task Step(string name, Func<Task> act)
    {
        try { await act(); await Idle(); Ok(name); } catch (Exception e) { Fail(name, e); }
    }

    public async Task RunSelfTest(string dir)
    {
        Directory.CreateDirectory(dir);
        report.Add($"{APP_NAME} {APP_VER} – autotest rozhraní, .NET {Environment.Version}, {Environment.OSVersion}");
        await Idle();
        await Step("spuštění a ukázková zakázka", async () => { Check("ukázková zakázka", S.WS.Projects.Count == 2, $"{S.WS.Projects.Count} projekty, {S.PRJ.Items.Count} spotřebičů"); Snap(this, dir, "01-start"); await Task.CompletedTask; });
        await Step("vložení všech druhů spotřebičů", async () =>
        {
            foreach (var cat in new[] { "domestic", "industrial" })
            {
                if (cat == "industrial") { S.NewProject(); S.PRJ.Category = "industrial"; S.Recalc(); }
                foreach (var kv in LOAD.Where(kv => kv.Value.Cats.Contains(S.PRJ.Category))) AddItem("ac", kv.Key);
                foreach (var k in DCT.Keys) AddItem("dc", k);
                AddItem("pv", "pv");
                // elektronický jistič Weidmüller maxGUARD u řídicího systému 24 V DC
                var plc = S.PRJ.Items.LastOrDefault(x => x.Kind == "dc" && x.DcType == "dcCtrl"); if (plc != null) { plc.DcProt = "elm"; Update(); }
                await Idle();
                var errs = S.PRJ.Items.Where(x => S.EV.TryGetValue(x.Id, out var e) && e.Error != null).Select(x => Calc.BmkOf(x)).ToList();
                Check($"vyhodnocení bez chyb výpočtu ({cat})", errs.Count == 0, $"{S.PRJ.Items.Count} spotřebičů, nevyhovuje {S.SUM.Bad.Count}{(errs.Count > 0 ? ", chyby: " + string.Join(", ", errs) : "")}");
            }
        });
        await Step("výkres AC", async () => { ShowTab("AC"); ZoomWidth(); await Idle(); Check("scéna AC", sheet.Scene != null && sheet.Scene.Hits.Count > 0, $"{sheet.Scene?.P.Count} prvků, {sheet.Scene?.Hits.Count} spotřebičů"); Snap(this, dir, "02-vykres-ac"); });
        await Step("výkres AC – celá stránka", async () => { ZoomFit(); await Idle(); Snap(this, dir, "03-vykres-ac-cela"); });
        await Step("výkres DC", async () => { ShowTab("DC"); await Idle(); Snap(this, dir, "04-vykres-dc"); ShowTab("AC"); });
        await Step("výběr spotřebiče a panel vyhodnocení", async () =>
        {
            var it = S.PRJ.Items.First(x => x.Kind == "ac"); Select(it.Id, true); await Idle();
            Check("vybraný spotřebič", SELID == it.Id && EvalBody.Children.Count > 5, $"{Calc.BmkOf(it)}, prvků panelu {EvalBody.Children.Count}");
            Snap(this, dir, "05-vyber");
        });
        int n = 6;
        foreach (var (id, label) in BT)
        {
            var tab = id; var nn = n++;
            await Step($"dolní panel: {label}", async () => { UI.Bottom = true; UI.Btab = tab; ApplyLayout(); RenderBottom(); await Idle(); Snap(this, dir, $"{nn:00}-panel-{tab}"); });
        }
        await Step("kusovník celé zakázky", async () => { BomWs(); await Idle(); Snap(this, dir, $"{n++:00}-kusovnik-zakazka"); UI.BomScope = "prj"; });
        foreach (var kind in new[] { "ac", "dc", "pv", "prj", "ws" })
        {
            var k = kind; var nn = n++;
            await Step($"dialog vlastností: {k}", async () =>
            {
                var id = k is "ac" or "dc" or "pv" ? S.PRJ.Items.First(x => x.Kind == k).Id : null;
                var dlg = new PropertiesDialog(this, k, id); dlg.Show(); await Idle();
                Snap(dlg, dir, $"{nn:00}-dialog-{k}");
                if (id != null)
                {
                    dlg.SelectTab(1); await Idle(); Snap(dlg, dir, $"{nn:00}-dialog-{k}-artikly");
                    dlg.SelectTab(2); await Idle(); Snap(dlg, dir, $"{nn:00}-dialog-{k}-vysledky");
                    dlg.SelectTab(0); await Idle();
                }
                dlg.TestEdit(); await Idle();
                dlg.TestApply(); await Idle();
                dlg.Close();
            });
        }
        await Step("datový portál: výrobci", async () => { ShowTab("portal"); portalView = "mfr"; RenderPortal(); await Idle(); Snap(this, dir, $"{n++:00}-portal-vyrobci"); });
        await Step("datový portál: artikly, detail a seznam stahování", async () =>
        {
            portalView = "list"; portalQ.Text = "A2C 2.5"; await Idle();
            var rows = (portalGrid.ItemsSource as IEnumerable<PortalRow>)?.ToList() ?? new();
            Check("vyhledání v portálu", rows.Count > 0, $"{rows.Count} artiklů pro „A2C 2.5“");
            if (rows.Count > 0) { portalGrid.SelectedItem = rows[0]; await Idle(); }
            Snap(this, dir, $"{n++:00}-portal-artikly");
            if (portalSel != null) { AddToDownloads(new() { portalSel }); var (a, u, sk) = S.ImportParts(new[] { portalSel }, ImportMode.Both, true); Check("import do správy artiklů", a >= 1, $"přidáno {a}, aktualizováno {u}"); }
            portalView = "dl"; RenderPortal(); await Idle(); Snap(this, dir, $"{n++:00}-portal-stahovani");
            var mcb = Portal.All(S.DB).First(e => e.List == "mcb" && e.D.Dc == null && e.D.P == "1" && e.D.Ch == "B" && e.D.In == 16);
            var it = S.PRJ.Items.FirstOrDefault(x => x.Kind == "ac" && NetOf(x.Network).Ph == 1 && LOAD[x.LoadType].Chars.Contains("B"));
            if (it != null) { AssignPartTo(it.Id, mcb.Key); await Idle(); Check("přiřazení artiklu spotřebiči", it.SelBr == mcb.Code, $"{Calc.BmkOf(it)} ← {mcb.Code}"); }
            int ex = S.PRJ.Extra.Count; PushUndo(); S.AddExtra(mcb, 2); Update(); await Idle();
            Check("doplňkový artikl v kusovníku", S.PRJ.Extra.Count == ex + 1 && S.BomPrj().Rows.Any(r => r.Code == mcb.Code), mcb.Code);
            UI.Bottom = true; UI.Btab = "extra"; ApplyLayout(); RenderBottom(); ShowTab("AC"); await Idle(); Snap(this, dir, $"{n++:00}-doplnkove-artikly");
        });
        await Step("správa artiklů", async () => { ShowTab("parts"); await Idle(); Snap(this, dir, $"{n++:00}-sprava-artiklu"); });
        await Step("aktualizace a ceníky", async () => { ShowTab("upd"); await Idle(); Snap(this, dir, $"{n++:00}-aktualizace"); ShowTab("AC"); });
        await Step("světlé prostředí", async () => { SetTheme(false); await Idle(); UI.Bottom = false; ApplyLayout(); Snap(this, dir, $"{n++:00}-svetle"); SetTheme(true); });
        await Step("zpět a znovu", async () =>
        {
            int before = S.PRJ.Items.Count; var id = S.PRJ.Items[0].Id; Select(id); RemoveItem(id); await Idle();
            Check("odstranění", S.PRJ.Items.Count == before - 1, $"{before} → {S.PRJ.Items.Count}");
            Undo(true); await Idle(); Check("zpět", S.PRJ.Items.Count == before, $"{S.PRJ.Items.Count}");
            Undo(false); await Idle(); Check("znovu", S.PRJ.Items.Count == before - 1, $"{S.PRJ.Items.Count}");
            Undo(true);
        });
        await Step("uložení a otevření zakázky", async () =>
        {
            var f = Path.Combine(dir, "test.kjz"); int cnt = S.WS.Projects.Sum(p => p.Items.Count);
            S.SaveWsTo(f); OpenPath(f, false); await Idle();
            Check("zakázka po otevření", S.WS.Projects.Sum(p => p.Items.Count) == cnt, $"{cnt} spotřebičů");
        });
        await Step("kusovník CSV a tisková sestava", async () =>
        {
            foreach (var scope in new[] { "prj", "ws" })
            {
                UI.BomScope = scope; bool ws = S.BomScope() == "ws"; var A = ws ? S.WsAgg() : S.BomPrj();
                File.WriteAllText(Path.Combine(dir, $"kusovnik-{scope}.csv"), S.BomCsv(A, ws));
                var doc = BomDocument(793.7, 1122.5); var pg = ((IDocumentPaginatorSource)doc).DocumentPaginator; pg.ComputePageCount();
                Check($"tisková sestava ({scope})", pg.PageCount > 0, $"{pg.PageCount} stran, {A.Rows.Count} položek");
                if (scope == "prj") Snap(pg.GetPage(0).Visual, dir, $"{n++:00}-tisk-kusovniku");
            }
            UI.BomScope = "prj";
            await Task.CompletedTask;
        });
        report.Add(fails == 0 ? "VÝSLEDEK: vše prošlo" : $"VÝSLEDEK: {fails} chyb");
        File.WriteAllLines(Path.Combine(dir, "report.txt"), report);
        Application.Current.Shutdown(fails == 0 ? 0 : 1);
    }
}
