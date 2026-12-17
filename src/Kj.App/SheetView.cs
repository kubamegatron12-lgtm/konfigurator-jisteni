using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Kj.Core;

namespace Kj.App;

/// <summary>Výkresový list: vykreslení scény, výběr, přesun spotřebiče, vkládání tažením z palety, zoom.</summary>
public sealed class SheetView : FrameworkElement
{
    Scene? scene;
    DrawingGroup? drawing;
    public double Zoom { get; private set; } = 1;     // 1 = A3 na šířku v polovičním měřítku jako ve verzi 1.x
    public double Scale => 0.5 * Zoom;                // px na jednotku výkresu (1 j. = 0,25 mm)
    public string? SelectedId;
    public bool Grid = true;

    public event Action<string?>? Picked;                       // klepnutí (null = volná plocha)
    public event Action<string>? Activated;                      // dvojklik
    public event Action<string, double, double>? Moving;         // přesun (id, x, y v jednotkách)
    public event Action<string>? Moved;                          // konec přesunu
    public event Action<string, double, double>? DroppedNew;     // vložení z palety (data, x, y)
    public event Action<string, string?>? DroppedPart;            // artikl z datového portálu (klíč, spotřebič pod kurzorem)
    public event Action<double, double>? Pointer;                // poloha kurzoru v jednotkách
    public event Action? ZoomChanged;

    public SheetView()
    {
        Focusable = true; AllowDrop = true; ClipToBounds = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    }

    public Scene? Scene => scene;
    public void SetScene(Scene s)
    {
        scene = s;
        var ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        drawing = SceneRenderer.Render(s, Theme.Draw, ppd, Grid);
        InvalidateMeasure(); InvalidateVisual();
    }
    public void SetZoom(double z, Point? anchor = null)
    {
        z = Math.Min(Math.Max(z, .1), 8);
        if (Math.Abs(z - Zoom) < 1e-4) return;
        Zoom = z; InvalidateMeasure(); InvalidateVisual(); ZoomChanged?.Invoke();
    }
    public double FitZoom(double viewW, double viewH)
    {
        if (scene == null || scene.W <= 0) return 1;
        double zw = (viewW - 24) / (scene.W * .5), zh = (viewH - 24) / (scene.H * .5);
        return Math.Min(Math.Max(Math.Min(zw, zh), .1), 4);
    }
    public double FitWidth(double viewW) => scene == null || scene.W <= 0 ? 1 : Math.Min(Math.Max((viewW - 34) / (scene.W * .5), .3), 3);

    protected override Size MeasureOverride(Size available) => scene == null ? new Size(0, 0) : new Size(scene.W * Scale + 24, scene.H * Scale + 24);

    const double M = 12; // okraj kolem listu
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Theme.Ui("KjWork"), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (scene == null || drawing == null) return;
        dc.PushTransform(new TranslateTransform(M, M));
        dc.PushTransform(new ScaleTransform(Scale, Scale));
        dc.DrawDrawing(drawing);
        // výběr (zvýraznění oblasti spotřebiče)
        if (SelectedId != null)
            foreach (var h in scene.Hits.Where(h => h.Id == SelectedId))
            {
                var r = new Rect(h.X, h.Y, h.W, h.H);
                dc.DrawRectangle(Theme.Draw["hit"], null, r);
                var pen = new Pen(Theme.Draw["acc"], 1.6) { DashStyle = new DashStyle(new double[] { 6 / 1.6, 4 / 1.6 }, 0) };
                dc.DrawRectangle(null, pen, r);
            }
        dc.Pop(); dc.Pop();
    }

    public Point ToUnits(Point p) => new((p.X - M) / Scale, (p.Y - M) / Scale);
    public Point ToPx(double x, double y) => new(x * Scale + M, y * Scale + M);
    HitBox? HitAt(Point u) => scene?.Hits.LastOrDefault(h => u.X >= h.X && u.X <= h.X + h.W && u.Y >= h.Y && u.Y <= h.Y + h.H);
    public Rect? BoundsOf(string id) { var h = scene?.Hits.FirstOrDefault(x => x.Id == id); return h == null ? null : new Rect(ToPx(h.X, h.Y), ToPx(h.X + h.W, h.Y + h.H)); }

    // ----- myš -----
    string? dragId; Point dragOff; bool dragMoved;
    public Func<string, Point>? ItemPos; // poloha spotřebiče (x, y) v jednotkách
    Point? panStart; double panH, panV;
    public System.Windows.Controls.ScrollViewer? Scroller;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        if (e.ChangedButton == MouseButton.Middle && Scroller != null)
        {
            panStart = e.GetPosition(Scroller); panH = Scroller.HorizontalOffset; panV = Scroller.VerticalOffset; CaptureMouse(); Cursor = Cursors.SizeAll; e.Handled = true; return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        var u = ToUnits(e.GetPosition(this)); var h = HitAt(u);
        if (h == null) { Picked?.Invoke(null); return; }
        if (e.ClickCount >= 2) { Activated?.Invoke(h.Id); e.Handled = true; return; }
        if (SelectedId != h.Id) Picked?.Invoke(h.Id);
        if (ItemPos != null) { var ip = ItemPos(h.Id); dragId = h.Id; dragOff = new Point(u.X - ip.X, u.Y - ip.Y); dragMoved = false; CaptureMouse(); }
        e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (panStart != null && Scroller != null)
        {
            var p = e.GetPosition(Scroller); Scroller.ScrollToHorizontalOffset(panH - (p.X - panStart.Value.X)); Scroller.ScrollToVerticalOffset(panV - (p.Y - panStart.Value.Y)); return;
        }
        var u = ToUnits(e.GetPosition(this)); Pointer?.Invoke(u.X, u.Y);
        if (dragId != null && e.LeftButton == MouseButtonState.Pressed)
        {
            double nx = u.X - dragOff.X, ny = u.Y - dragOff.Y;
            if (!dragMoved && ItemPos != null) { var ip = ItemPos(dragId); if (Math.Abs(nx - ip.X) < 6 && Math.Abs(ny - ip.Y) < 6) return; }
            dragMoved = true; Cursor = Cursors.SizeAll;
            Moving?.Invoke(dragId, nx, ny);
        }
        else Cursor = HitAt(u) != null ? Cursors.Hand : Cursors.Arrow;
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (panStart != null) { panStart = null; ReleaseMouseCapture(); Cursor = Cursors.Arrow; return; }
        if (dragId != null) { var id = dragId; bool mv = dragMoved; dragId = null; ReleaseMouseCapture(); Cursor = Cursors.Arrow; if (mv) Moved?.Invoke(id); }
    }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); if (dragId != null && dragMoved) { var id = dragId; dragId = null; Moved?.Invoke(id); } dragId = null; panStart = null; }

    // ----- vkládání tažením z palety -----
    public const string DragFormat = "KjComponent";
    public const string PartFormat = "KjPart";
    protected override void OnDragOver(DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DragFormat) || e.Data.GetDataPresent(PartFormat) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true;
        var u = ToUnits(e.GetPosition(this)); Pointer?.Invoke(u.X, u.Y);
    }
    protected override void OnDrop(DragEventArgs e)
    {
        if (e.Data.GetData(DragFormat) is string key) { var u = ToUnits(e.GetPosition(this)); DroppedNew?.Invoke(key, u.X, u.Y); e.Handled = true; }
        else if (e.Data.GetData(PartFormat) is string pk) { var u = ToUnits(e.GetPosition(this)); DroppedPart?.Invoke(pk, HitAt(u)?.Id); e.Handled = true; }
    }
}
