using Kj.Core;
using Xunit;

namespace Kj.Tests;

/// <summary>Jednotkové testy výpočetního jádra. Referenční hodnoty z tabulek norem uvedených v Engine.cs.</summary>
public class EngineTests
{
    static void Near(double? a, double b, double tol = 1e-6) => Assert.True(a != null && Math.Abs(a.Value - b) <= tol, $"{a} ≠ {b} (±{tol})");
    static CondInput Base() => new() { Ins = "PVC", Mat = "Cu", Method = "C", Loaded = 2, Temp = 30, Grouping = 1, In = 16, Ib = 10, L = 20, U = 230, Ph = 1, Cos = 1, MaxDrop = 5, MinS = 1.5, Zs0 = null, U0 = 230, Ia = null };
    static CondInput With(Action<CondInput> f) { var b = Base(); f(b); return b; }

    [Fact(DisplayName = "Iz tab. B.52.2 – PVC, uložení C, 2 zatížené: 1,5 mm² = 19,5 A, 2,5 mm² = 27 A")]
    public void Iz2() { var c = Engine.Conductor(Base()); Near(c.Rows[0].Iz, 19.5); Near(c.Rows[1].Iz, 27); }

    [Fact(DisplayName = "Iz tab. B.52.4 – PVC, uložení C, 3 zatížené: 4 mm² = 32 A")]
    public void Iz3() => Near(Engine.Conductor(With(b => b.Loaded = 3)).Rows[2].Iz, 32);

    [Fact(DisplayName = "Korekce teploty PVC 40 °C = 0,87 a seskupení 3 obvodů = 0,7")]
    public void Korekce() { Near(Engine.KT("PVC", "C", 40), .87); Near(Engine.KS("C", 3), .7); }

    [Fact(DisplayName = "Iz,kor = Iz·kθ·kS")]
    public void Izk() { var c = Engine.Conductor(With(b => { b.Temp = 40; b.Grouping = 3; })); Near(c.Rows[1].Izk, 27 * .87 * .7, 1e-9); }

    [Fact(DisplayName = "Úbytek 1f: ΔU = 2·I·L·ρ·cosφ / (S·U)")]
    public void Du1() => Near(Engine.Conductor(Base()).Rows[0].Du, 2 * 10 * 20 * .0225 * 100 / (1.5 * 230), 1e-9);

    [Fact(DisplayName = "Úbytek 3f: ΔU = √3·I·L·ρ·cosφ / (S·U)")]
    public void Du3() => Near(Engine.Conductor(With(b => { b.Ph = 3; b.U = 400; b.Loaded = 3; })).Rows[0].Du, Math.Sqrt(3) * 10 * 20 * .0225 * 100 / (1.5 * 400), 1e-9);

    [Fact(DisplayName = "Volí nejmenší průřez splňující In ≤ Iz,kor a ΔU")]
    public void Volba()
    {
        var c = Engine.Conductor(With(b => b.In = 20)); Assert.Equal(2.5, c.Rows[c.Idx].S);
        var d = Engine.Conductor(With(b => { b.In = 10; b.Ib = 10; b.L = 120; })); Assert.True(d.Rows[d.Idx].Du <= 5 && d.Rows[d.Idx].S > 1.5);
    }

    [Fact(DisplayName = "Minimální průřez (PEN v TN-C ≥ 10 mm²) se uplatní přes minS")]
    public void MinS() { var c = Engine.Conductor(With(b => b.MinS = 10)); Assert.Equal(10, c.Rows[c.Idx].S); }

    [Fact(DisplayName = "TN: Zs = Zs0 + 2ρL/S a podmínka Zs·Ia ≤ U0")]
    public void Zs()
    {
        var c = Engine.Conductor(With(b => { b.Zs0 = .35; b.Ia = 5 * 16; }));
        Near(c.Rows[0].Zs, .35 + 2 * .0225 * 20 / 1.5, 1e-9);
        Assert.Equal(c.Rows[0].Zs * 80 <= 230, c.Rows[0].Disc);
        Near(c.Rows[0].Ik1, 230 / c.Rows[0].Zs!.Value, 1e-9);
    }

    [Fact(DisplayName = "Dlouhé vedení s C-charakteristikou vynutí větší průřez kvůli odpojení")]
    public void Odpojeni()
    {
        var c = Engine.Conductor(With(b => { b.Zs0 = .8; b.Ia = 10 * 16; b.L = 60; b.MaxDrop = 10; }));
        var r = c.Rows[c.Idx]; Assert.True(r.Disc == true && r.Zs * 160 <= 230); Assert.Contains(c.Rows.Take(c.Idx), x => x.Disc == false);
    }

    [Fact(DisplayName = "IT 2. porucha: mez Ulim = U/2 je přísnější než U0")]
    public void It()
    {
        CondInput O() => With(b => { b.Zs0 = .3; b.Ia = 160; b.L = 40; b.MaxDrop = 10; });
        var tn = Engine.Conductor(O()); var o2 = O(); o2.U = 400; o2.Ulim = 200; var it = Engine.Conductor(o2);
        Assert.True(it.Rows[it.Idx].S >= tn.Rows[tn.Idx].S);
        foreach (var r in it.Rows) Assert.Equal(r.Zs * 160 <= 200, r.Disc);
    }

    [Fact(DisplayName = "TT: bez Zs0 se podmínka odpojení nepočítá (zajišťuje RCD)")]
    public void Tt() => Assert.All(Engine.Conductor(With(b => { b.Zs0 = null; b.Ia = 80; })).Rows, r => Assert.Null(r.Disc));

    [Fact(DisplayName = "Pojistky gG: k2 dle ČSN EN 60269-1 (2,1 / 1,9 / 1,6)")]
    public void K2() { Near(Fuse.K2(4), 2.1); Near(Fuse.K2(10), 1.9); Near(Fuse.K2(16), 1.6); }

    [Fact(DisplayName = "Pojistky gG: Ia(5 s) = Imax brány 5 s (tab. 3), 0,4 s leží mezi 5 s a 0,1 s")]
    public void FuseIa() { Near(Fuse.Ia(16, 5).Ia, 65); var a = Fuse.Ia(16, .4).Ia; Assert.True(a > 65 && a < 150); }

    [Fact(DisplayName = "MCB: okamžitá spoušť B/C/D = 5/10/20·In (horní mez, ČSN EN 60898-1)")]
    public void Mag()
    {
        Assert.Equal(new Dictionary<string, double> { ["B"] = 5, ["C"] = 10, ["D"] = 20 }, Engine.MAG);
        Assert.Equal(new Dictionary<string, double> { ["B"] = 3, ["C"] = 5, ["D"] = 10 }, Engine.MAGLO);
    }

    [Fact(DisplayName = "FV: Voc,max = Ns·Voc·(1 + β·(tmin − 25)), Isc stringu 1,25·Isc")]
    public void Pv()
    {
        PvInput P() => new() { Ns = 12, Np = 1, Voc = 41.5, Vmp = 34.5, Imp = 13.05, Isc = 13.9, Pmax = 450, BetaVoc = -.27, Tmin = -20, Tcell = 70, Tamb = 60, Irm = 25, L = 30, Lmain = 10, Grouping = 1, MinS = 4, MaxDrop = 1 };
        var r = Engine.Pv(P());
        Near(r.VocMax, 12 * 41.5 * (1 + -.0027 * -45), 1e-9); Near(r.IscStr, 1.25 * 13.9, 1e-9); Assert.False(r.FuseNeeded);
        var p3 = P(); p3.Np = 3; var r3 = Engine.Pv(p3); Assert.True(r3.FuseNeeded); Assert.True(r3.Fuse >= 1.5 * 13.9 && r3.Fuse <= 25);
    }

    [Fact(DisplayName = "Normativní typy vodičů pro 3G a 5G existují")]
    public void Norm() { Assert.NotEmpty(Engine.NormTypes("3G", "domestic")); Assert.NotEmpty(Engine.NormTypes("5G", "industrial")); }
}
