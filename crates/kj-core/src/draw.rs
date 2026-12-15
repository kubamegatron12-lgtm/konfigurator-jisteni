//! Vícepólové schéma (SVG) – port kreslení z verze 1.6. Jistící, spínací a ochranné přístroje,
//! svorky a motory se kreslí celými bloky výkresu značek (csn.json, rastr 5 mm); 1 mm = K jednotek výkresu.

use crate::eval::{AcR, Ev, RcK};
use crate::model::*;
use crate::prj::*;
use crate::summary::Calc;
use crate::util::{esc, fmt, js_num as n, r2, sz};
use serde::Deserialize;
use std::collections::HashMap;
use std::sync::OnceLock;

// ---------------------------------------------------------------- bloky značek

#[derive(Deserialize)]
struct RawPrim {
    k: String,
    p: serde_json::Value,
    #[serde(default)]
    c: Option<serde_json::Value>,
    #[serde(default)]
    f: Option<serde_json::Value>,
    #[serde(default)]
    t: Option<String>,
    #[serde(default)]
    a: Option<String>,
}
#[derive(Deserialize)]
struct RawBlock {
    #[serde(default)]
    n: String,
    g: Vec<RawPrim>,
    #[serde(default)]
    t: Vec<f64>,
    #[serde(default)]
    b: Vec<f64>,
    #[serde(default)]
    yb: f64,
}

/// Grafický prvek bloku (souřadnice v mm, osa Y nahoru).
#[derive(Clone, Debug)]
pub enum Geo {
    L([f64; 4]),
    C { c: [f64; 3], fill: bool },
    P { pts: Vec<(f64, f64)>, closed: bool, fill: bool },
    A([f64; 5]),
    T { p: [f64; 3], t: String, mid: bool },
}
/// Blok výkresu značek.
#[derive(Clone, Debug)]
pub struct Block {
    pub n: String,
    pub g: Vec<Geo>,
    pub t: Vec<f64>,
    pub b: Vec<f64>,
    pub yb: f64,
}

fn truthy(v: &Option<serde_json::Value>) -> bool {
    match v {
        None | Some(serde_json::Value::Null) => false,
        Some(serde_json::Value::Bool(b)) => *b,
        Some(serde_json::Value::Number(x)) => x.as_f64().map(|f| f != 0.0).unwrap_or(false),
        Some(serde_json::Value::String(s)) => !s.is_empty(),
        _ => true,
    }
}
fn nums(v: &serde_json::Value) -> Vec<f64> {
    v.as_array().map(|a| a.iter().map(|x| x.as_f64().unwrap_or(f64::NAN)).collect()).unwrap_or_default()
}

static CSN: OnceLock<HashMap<String, Block>> = OnceLock::new();
/// Všechny bloky značek.
pub fn csn() -> &'static HashMap<String, Block> {
    CSN.get_or_init(|| {
        let raw: HashMap<String, RawBlock> = serde_json::from_str(include_str!("../data/csn.json")).expect("csn.json");
        raw.into_iter()
            .map(|(k, b)| {
                let g =
                    b.g.into_iter()
                        .map(|p| match p.k.as_str() {
                            "l" => {
                                let v = nums(&p.p);
                                Geo::L([v[0], v[1], v[2], v[3]])
                            }
                            "c" => {
                                let v = nums(&p.p);
                                Geo::C { c: [v[0], v[1], v[2]], fill: truthy(&p.f) }
                            }
                            "p" => Geo::P {
                                pts: p
                                    .p
                                    .as_array()
                                    .map(|a| {
                                        a.iter()
                                            .map(|q| {
                                                let v = nums(q);
                                                (v[0], v[1])
                                            })
                                            .collect()
                                    })
                                    .unwrap_or_default(),
                                closed: truthy(&p.c),
                                fill: truthy(&p.f),
                            },
                            "a" => {
                                let v = nums(&p.p);
                                Geo::A([v[0], v[1], v[2], v[3], v[4]])
                            }
                            _ => {
                                let v = nums(&p.p);
                                Geo::T { p: [v[0], v[1], v[2]], t: p.t.unwrap_or_default(), mid: p.a.as_deref() == Some("m") }
                            }
                        })
                        .collect();
                (k, Block { n: b.n, g, t: b.t, b: b.b, yb: b.yb })
            })
            .collect()
    })
}
fn blk(code: &str) -> &'static Block {
    csn().get(code).unwrap_or_else(|| panic!("blok {code}"))
}

/// Výběr prvků bloku.
pub type Only<'a> = Option<&'a dyn Fn(&Geo) -> bool>;

/// Kresba bloku: (x0, y0) = základní bod bloku ve výkresu, k = měřítko (j./mm).
pub fn csn_svg(code: &str, x0: f64, y0: f64, k: Option<f64>, only: Only, cls: Option<&str>) -> String {
    let Some(d) = csn().get(code) else { return String::new() };
    let k = match k {
        Some(v) if v != 0.0 && !v.is_nan() => v,
        _ => K,
    };
    let x = |v: f64| n(r2(x0 + v * k));
    let y = |v: f64| n(r2(y0 - v * k));
    let cls = cls.unwrap_or("s-sym");
    let mut o = String::new();
    for g in &d.g {
        if let Some(f) = only {
            if !f(g) {
                continue;
            }
        }
        match g {
            Geo::L(p) => o += &format!("<line x1=\"{}\" y1=\"{}\" x2=\"{}\" y2=\"{}\" class=\"{cls}\"/>", x(p[0]), y(p[1]), x(p[2]), y(p[3])),
            Geo::C { c, fill } => o += &format!("<circle cx=\"{}\" cy=\"{}\" r=\"{}\" class=\"{}\"/>", x(c[0]), y(c[1]), n(r2(c[2] * k)), if *fill { "s-solid" } else { cls }),
            Geo::P { pts, closed, fill } => {
                o += &format!(
                    "<{} points=\"{}\" class=\"{}\"/>",
                    if *closed { "polygon" } else { "polyline" },
                    pts.iter().map(|q| format!("{},{}", x(q.0), y(q.1))).collect::<Vec<_>>().join(" "),
                    if *fill { "s-solid" } else { cls }
                )
            }
            Geo::A([cx, cy, r, a, b]) => {
                let rad = |v: f64| v * std::f64::consts::PI / 180.0;
                let sw = (((b - a) % 360.0) + 360.0) % 360.0;
                o += &format!(
                    "<path d=\"M{} {}A{} {} 0 {} 0 {} {}\" class=\"{cls}\"/>",
                    x(cx + r * rad(*a).cos()),
                    y(cy + r * rad(*a).sin()),
                    n(r2(r * k)),
                    n(r2(r * k)),
                    if sw > 180.0 { 1 } else { 0 },
                    x(cx + r * rad(*b).cos()),
                    y(cy + r * rad(*b).sin())
                )
            }
            Geo::T { p, t, mid } => {
                o += &format!(
                    "<text x=\"{}\" y=\"{}\" class=\"s-txt\" font-size=\"{}\"{}>{}</text>",
                    x(p[0]),
                    y(p[1] - p[2] / 2.0),
                    n(r2(p[2] * k * 1.4)),
                    if *mid { " text-anchor=\"middle\"" } else { "" },
                    esc(t)
                )
            }
        }
    }
    o
}
/// Obalový obdélník bloku v mm (osa Y nahoru): [x1, y1, x2, y2].
pub fn csn_box(code: &str, only: Only) -> [f64; 4] {
    let d = blk(code);
    let mut b: [f64; 4] = [1e9, 1e9, -1e9, -1e9];
    let mut add = |x: f64, y: f64| {
        b[0] = b[0].min(x);
        b[1] = b[1].min(y);
        b[2] = b[2].max(x);
        b[3] = b[3].max(y);
    };
    for g in &d.g {
        if let Some(f) = only {
            if !f(g) {
                continue;
            }
        }
        match g {
            Geo::L(p) => {
                add(p[0], p[1]);
                add(p[2], p[3]);
            }
            Geo::P { pts, .. } => pts.iter().for_each(|q| add(q.0, q.1)),
            Geo::C { c, .. } => {
                add(c[0] - c[2], c[1] - c[2]);
                add(c[0] + c[2], c[1] + c[2]);
            }
            Geo::A(p) => {
                add(p[0] - p[2], p[1] - p[2]);
                add(p[0] + p[2], p[1] + p[2]);
            }
            Geo::T { p, t, mid } => {
                let w = p[2] * 0.8 * t.encode_utf16().count() as f64;
                let x = if *mid { p[0] - w / 2.0 } else { p[0] };
                add(x, p[1] - p[2]);
                add(x + w, p[1]);
            }
        }
    }
    b
}
/// Piktogram vepsaný do obdélníku se středem (cx, cy) a rozměry w × h.
pub fn csn_fit(code: &str, cx: f64, cy: f64, w: f64, h: f64, only: Only, cls: Option<&str>, kmax: f64) -> String {
    let b = csn_box(code, only);
    let bw = (b[2] - b[0]).max(0.1);
    let bh = (b[3] - b[1]).max(0.1);
    let k = kmax.min(w / bw).min(h / bh);
    let mx = (b[0] + b[2]) / 2.0;
    let my = (b[1] + b[3]) / 2.0;
    csn_svg(code, cx - mx * k, cy + my * k, Some(k), only, cls)
}
/// Prvky bloku bez svislých přívodů k přípojům.
pub fn no_leads(code: &'static str) -> impl Fn(&Geo) -> bool {
    move |e: &Geo| {
        let d = blk(code);
        let on = |x: f64, y: f64| (y.abs() < 1e-6 && d.t.contains(&x)) || ((y - d.yb).abs() < 1e-6 && d.b.contains(&x));
        match e {
            Geo::L(p) => !(p[0] == p[2] && (on(p[0], p[1]) || on(p[2], p[3]))),
            _ => true,
        }
    }
}

// ---------------------------------------------------------------- základní prvky

/// Volby kreslení.
#[derive(Clone, Copy, Debug)]
pub struct DrawOpts {
    pub color: bool,
    pub grid: bool,
}
impl Default for DrawOpts {
    fn default() -> Self {
        DrawOpts { color: true, grid: true }
    }
}

/// Volby textu.
#[derive(Clone, Copy)]
pub struct To<'a> {
    pub c: &'a str,
    pub s: f64,
    pub a: &'a str,
    pub w: f64,
    pub r: Option<f64>,
}
impl Default for To<'_> {
    fn default() -> Self {
        To { c: "s-txt", s: 11.0, a: "start", w: 0.0, r: None }
    }
}
pub fn t(x: f64, y: f64, txt: &str, o: To) -> String {
    format!(
        "<text x=\"{}\" y=\"{}\" class=\"{}\" font-size=\"{}\" text-anchor=\"{}\"{}{}>{}</text>",
        n(x),
        n(y),
        o.c,
        n(if o.s == 0.0 { 11.0 } else { o.s }),
        o.a,
        if o.w != 0.0 { format!(" font-weight=\"{}\"", n(o.w)) } else { String::new() },
        o.r.map(|r| format!(" transform=\"rotate({} {} {})\"", n(r), n(x), n(y))).unwrap_or_default(),
        esc(txt)
    )
}
fn color_of(c: &str) -> &'static str {
    match c {
        "L1" => "var(--L1)",
        "L2" => "var(--L2)",
        "L3" => "var(--L3)",
        "N" => "var(--N)",
        "L+" => "var(--LP)",
        "L−" => "var(--LM)",
        _ => "var(--pen)",
    }
}
/// Barevné značení žil (IEC 60445).
pub fn code_of(c: &str) -> &'static str {
    match c {
        "L1" => "BN",
        "L2" => "BK",
        "L3" => "GY",
        "N" => "BU",
        "PE" | "PEN" => "GNYE",
        "L+" => "RD",
        "L−" => "BK",
        _ => "",
    }
}

struct Ctx {
    o: DrawOpts,
}
impl Ctx {
    fn wire(&self, x: f64, y1: f64, y2: f64, c: &str) -> String {
        if y2 <= y1 {
            return String::new();
        }
        let (x, y1s, y2s) = (n(x), n(y1), n(y2));
        if !self.o.color {
            return format!("<line x1=\"{x}\" y1=\"{y1s}\" x2=\"{x}\" y2=\"{y2s}\" class=\"s-w\"/>");
        }
        if c == "PE" || c == "PEN" {
            return format!(
                "<line x1=\"{x}\" y1=\"{y1s}\" x2=\"{x}\" y2=\"{y2s}\" stroke=\"var(--PE1)\" stroke-width=\"1.8\"/><line x1=\"{x}\" y1=\"{y1s}\" x2=\"{x}\" y2=\"{y2s}\" stroke=\"var(--PE2)\" stroke-width=\"1.8\" stroke-dasharray=\"5 5\"/>{}",
                if c == "PEN" { format!("<line x1=\"{x}\" y1=\"{y1s}\" x2=\"{x}\" y2=\"{y2s}\" stroke=\"var(--N)\" stroke-width=\".7\"/>") } else { String::new() }
            );
        }
        format!("<line x1=\"{x}\" y1=\"{y1s}\" x2=\"{x}\" y2=\"{y2s}\" stroke=\"{}\" stroke-width=\"1.5\"/>", color_of(c))
    }
    fn hwire(&self, x1: f64, x2: f64, y: f64, c: &str) -> String {
        let (x1, x2) = if x1 > x2 { (x2, x1) } else { (x1, x2) };
        if x2 - x1 < 0.01 {
            return String::new();
        }
        let (a, b, y) = (n(x1), n(x2), n(y));
        if !self.o.color {
            return format!("<line x1=\"{a}\" y1=\"{y}\" x2=\"{b}\" y2=\"{y}\" class=\"s-w\"/>");
        }
        if c == "PE" || c == "PEN" {
            return format!(
                "<line x1=\"{a}\" y1=\"{y}\" x2=\"{b}\" y2=\"{y}\" stroke=\"var(--PE1)\" stroke-width=\"1.8\"/><line x1=\"{a}\" y1=\"{y}\" x2=\"{b}\" y2=\"{y}\" stroke=\"var(--PE2)\" stroke-width=\"1.8\" stroke-dasharray=\"5 5\"/>{}",
                if c == "PEN" { format!("<line x1=\"{a}\" y1=\"{y}\" x2=\"{b}\" y2=\"{y}\" stroke=\"var(--N)\" stroke-width=\".7\"/>") } else { String::new() }
            );
        }
        format!("<line x1=\"{a}\" y1=\"{y}\" x2=\"{b}\" y2=\"{y}\" stroke=\"{}\" stroke-width=\"1.5\"/>", color_of(c))
    }
}
fn dot(x: f64, y: f64) -> String {
    format!("<circle cx=\"{}\" cy=\"{}\" r=\"2.6\" class=\"s-dot\"/>", n(x), n(y))
}
fn symf_dot(x: f64, y: f64) -> String {
    format!("<circle cx=\"{}\" cy=\"{}\" r=\"2.6\" class=\"s-symf\"/>", n(x), n(y))
}

// ---------------------------------------------------------------- stupně větve

/// Stupeň (přístroj, svorky, kabel, spotřebič) svislé větve.
#[derive(Clone, Debug, Default)]
pub struct Stage {
    pub t: &'static str,
    pub bmk: String,
    pub poles: Vec<String>,
    pub lines: Vec<String>,
    pub hl: bool,
    pub codes: Option<Vec<(String, &'static str)>>,
    pub sym: String,
    pub motor: bool,
    pub one: bool,
    pub dc: bool,
    pub min_w: f64,
    pub uses: Option<Vec<String>>,
}

fn stage_code(st: &Stage, np: usize) -> Option<String> {
    let c = |lo: usize, hi: usize| np.clamp(lo, hi);
    Some(match st.t {
        "mcb" => format!("JS{}P", c(1, 4)),
        "rcd" => if np <= 2 { "PRCH2P" } else { "PRCH4P" }.into(),
        "rcbo" => if np <= 2 { "PRCH2PTO" } else { "PRCH4PTO" }.into(),
        "fuse" => format!("PO{}P", c(1, 3)),
        "fsd" => format!("OD{}P", c(1, 3)),
        "sw" => format!("SIVP{}P", c(1, 4)),
        "spd" => format!("BJ{}P", c(1, 3)),
        _ => return None,
    })
}
type Px = Vec<(f64, String)>;
struct At {
    d: &'static Block,
    bx: f64,
    top: Vec<f64>,
    bot: Vec<f64>,
}
fn block_at(code: &str, px: &Px) -> At {
    let d = blk(code);
    let bx = px[0].0 - d.t[0] * K;
    At { d, bx, top: d.t.iter().map(|x| r2(bx + x * K)).collect(), bot: d.b.iter().map(|x| r2(bx + x * K)).collect() }
}
const JOG: f64 = 8.0;
fn need_jog(px: &Px, pos: &[f64]) -> bool {
    px.iter().enumerate().any(|(i, (x, _))| pos.get(i).map(|p| (p - x).abs() > 0.01).unwrap_or(false))
}
fn stage_h(st: &Stage, px: &Px) -> f64 {
    let code = stage_code(st, px.len());
    match code {
        Some(code) if st.t != "spd" => {
            let b = block_at(&code, px);
            12.0 + (-b.d.yb) * K + if need_jog(px, &b.top) { JOG } else { 0.0 } + if need_jog(px, &b.bot) { JOG } else { 0.0 }
        }
        _ => match st.t {
            "term" => 44.0,
            "cable" => 74.0,
            "spd" => 100.0,
            _ => 72.0,
        },
    }
}
struct SymOut {
    g: String,
    l: Option<f64>,
    r: Option<f64>,
}
impl Ctx {
    fn block_stage(&self, code: &str, px: &Px, y: f64, h: f64) -> SymOut {
        let b = block_at(code, px);
        let (jt, jb) = (need_jog(px, &b.top), need_jog(px, &b.bot));
        let y0 = y + 6.0 + if jt { JOG } else { 0.0 };
        let y1 = y0 + (-b.d.yb) * K;
        let mut g = csn_svg(code, b.bx, y0, None, None, None);
        for (i, (x, c)) in px.iter().enumerate() {
            let tt = b.top.get(i).copied().unwrap_or(*x);
            let u = b.bot.get(i).copied().unwrap_or(tt);
            if jt {
                g += &(self.wire(*x, y, y + 4.0, c) + &self.hwire(*x, tt, y + 4.0, c) + &self.wire(tt, y + 4.0, y0, c));
            } else {
                g += &self.wire(*x, y, y0, c);
            }
            if jb {
                g += &(self.wire(u, y1, y + h - 4.0, c) + &self.hwire(u, *x, y + h - 4.0, c) + &self.wire(*x, y + h - 4.0, y + h, c));
            } else {
                g += &self.wire(*x, y1, y + h, c);
            }
        }
        let bb = csn_box(code, None);
        SymOut { g, l: Some(b.bx + bb[0] * K), r: Some(b.bx + bb[2] * K) }
    }
    fn sym(&self, st: &Stage, y: f64, h: f64, px: &Px, xl: f64, xr: f64, xof: &dyn Fn(&str) -> Option<f64>) -> SymOut {
        match st.t {
            "mcb" | "rcd" | "rcbo" | "fuse" | "fsd" | "sw" => self.block_stage(&stage_code(st, px.len()).unwrap(), px, y, h),
            "term" => {
                let mut g = String::new();
                let y0 = y + 14.0;
                let y1 = y0 - blk("SVVR30").yb * K;
                for (i, (x, c)) in px.iter().enumerate() {
                    g += &(self.wire(*x, y, y0, c)
                        + &csn_svg("SVVR30", *x, y0, None, None, None)
                        + &self.wire(*x, y1, y + h, c)
                        + &t(x + 8.0, y0 + 12.0, &if c == "PE" { "PE".to_string() } else { (i + 1).to_string() }, To { s: 9.0, c: "s-mono", ..Default::default() }));
                }
                SymOut { g, l: None, r: None }
            }
            "cable" => {
                let mut g = String::new();
                for (x, c) in px {
                    let code = match &st.codes {
                        Some(m) => m.iter().find(|(k, _)| k == c).map(|(_, v)| *v).unwrap_or(""),
                        None => code_of(c),
                    };
                    g += &(self.wire(*x, y, y + h, c) + &t(x + 4.0, y + h - 6.0, code, To { s: 8.5, c: "s-mono", r: Some(-90.0), ..Default::default() }));
                }
                g += &format!(
                    "<path d=\"M{} {}C{} {} {} {} {} {}\" class=\"s-sym\"/>",
                    n(xl - 14.0),
                    n(y + h / 2.0 - 2.0),
                    n(xl - 5.0),
                    n(y + h / 2.0 - 14.0),
                    n(xr + 5.0),
                    n(y + h / 2.0 - 14.0),
                    n(xr + 14.0),
                    n(y + h / 2.0 - 2.0)
                );
                SymOut { g, l: None, r: None }
            }
            "spd" => {
                let code = stage_code(st, px.len()).unwrap();
                let d = blk(&code);
                let bx0 = xr + 30.0;
                let bx = bx0 - d.t[0] * K;
                let yt = y + 30.0;
                let yb = yt - d.yb * K + 8.0;
                let mut g = csn_svg(&code, bx, yt, None, None, None);
                let tops: Vec<f64> = d.t.iter().map(|x| bx + x * K).collect();
                let bots: Vec<f64> = d.b.iter().map(|x| bx + x * K).collect();
                for (i, (x, c)) in px.iter().enumerate() {
                    let yy = y + 8.0 + i as f64 * 6.0;
                    let tx = tops.get(i).copied().unwrap_or(f64::NAN);
                    g += &(self.wire(*x, y, y + h, c)
                        + &dot(*x, yy)
                        + &self.hwire(*x, tx, yy, c)
                        + &self.wire(tx, yy, yt, c)
                        + &self.wire(bots.get(i).copied().unwrap_or(f64::NAN), yt - d.yb * K, yb, "PE"));
                }
                let (bl, br) = (bots[0], bots.get(px.len() - 1).copied().unwrap_or(f64::NAN));
                match xof("PE") {
                    Some(pe) => g += &(self.hwire(pe, br, yb, "PE") + &dot(pe, yb)),
                    None => g += &(self.hwire(bl, br, yb, "PE") + &csn_svg("PROFEL00C44W7A", br, yb, Some(2.4), None, None)),
                }
                let bb = csn_box(&code, None);
                SymOut { g, l: None, r: Some(bx + bb[2] * K + 8.0) }
            }
            _ => SymOut { g: String::new(), l: None, r: None },
        }
    }
}

/// Celý blok spotřebiče: (blok, mapa horních přípojů, mapa dolních přípojů).
type Blk = (&'static str, Vec<(&'static str, usize)>, Vec<(&'static str, usize)>);
fn blk_of(st: &Stage) -> Option<Blk> {
    let m = |v: &[(&'static str, usize)]| v.to_vec();
    match st.sym.as_str() {
        "motor" => Some(if st.dc {
            ("MOSS", m(&[("L+", 0), ("L−", 1)]), vec![])
        } else if st.one {
            ("MOST1F", m(&[("L", 0), ("N", 1), ("PE", 4)]), vec![])
        } else {
            ("MOST3F", m(&[("L1", 0), ("L2", 1), ("L3", 2), ("PE", 3)]), vec![])
        }),
        "fan" if !st.dc => Some(if st.one { ("VEST1F", m(&[("L", 0), ("N", 1), ("PE", 2)]), vec![]) } else { ("VEST3F", m(&[("L1", 0), ("L2", 1), ("L3", 2), ("PE", 3)]), vec![]) }),
        "kotel" if !st.one => Some(("KOTL3F", m(&[("L1", 0), ("L2", 1), ("L3", 2)]), vec![])),
        "trafo" | "psu" => Some((if st.sym == "trafo" { "TR1FSI" } else { "US1FOZ" }, if st.one { m(&[("L", 0), ("N", 1)]) } else { m(&[("L1", 0), ("L2", 1)]) }, vec![])),
        "coil" if st.dc => Some(("CVOBZN", m(&[("L+", 0)]), m(&[("L−", 0)]))),
        _ => None,
    }
}
fn load_pict(sym: &str) -> Option<&'static str> {
    Some(match sym {
        "lamp" => "KTOBZNVR",
        "socket" => "PROFEL0046UDHA",
        "heat" => "PROFEL00C8FB8A",
        "hp" => "PROFEL00CESUOA",
        "vfd" => "PROFEL00D23H8A",
        "inv" => "PROFEL00D539VA",
        "boiler" => "PROFEL00CTR61A",
        "kotel" => "PROFEL00C8FB8A",
        "fan" => "PROFEL00CU7UAA",
        "trafo" => "TR1FSI",
        "psu" => "US1FOZ",
        "coil" => "CVOBZN",
        _ => return None,
    })
}
fn is_lphase(c: &str) -> bool {
    c.len() == 2 && c.starts_with('L') && c.as_bytes()[1].is_ascii_digit()
}
fn mapget(m: &[(&'static str, usize)], k: &str) -> Option<usize> {
    m.iter().find(|(a, _)| *a == k).map(|x| x.1)
}
fn minf(v: impl Iterator<Item = f64>) -> f64 {
    v.fold(f64::INFINITY, f64::min)
}
fn maxf(v: impl Iterator<Item = f64>) -> f64 {
    v.fold(f64::NEG_INFINITY, f64::max)
}

struct Col<'a> {
    cx: f64,
    y0: f64,
    d: f64,
    conds: Vec<String>,
    stages: &'a [Stage],
}

impl Ctx {
    fn sym_load(&self, st: &Stage, y: f64, _h: f64, xs: &[f64], col: &Col, alive: &mut Vec<String>) -> String {
        let all: Vec<String> = col.conds.clone();
        let uses = st.uses.as_ref().unwrap_or(&all);
        let used: Px = col.conds.iter().enumerate().filter(|(_, c)| alive.contains(c) && uses.contains(c)).map(|(i, c)| (xs[i], c.clone())).collect();
        let mut g = String::new();
        let lines = |g: &mut String, x: f64, y0: f64| {
            for (i, l) in st.lines.iter().enumerate() {
                *g += &t(x, y0 + i as f64 * 13.0, l, To { s: 11.0, c: if i == 0 { "s-mono" } else { "s-txt" }, w: if i == 0 { 700.0 } else { 0.0 }, ..Default::default() });
            }
        };
        if st.t == "gen" {
            let a = minf(xs.iter().copied()) - 22.0;
            let b = maxf(xs.iter().copied()) + 22.0;
            let top = y + 18.0;
            for (i, c) in col.conds.iter().enumerate() {
                if alive.contains(c) {
                    g += &(self.wire(xs[i], y, top, c) + &symf_dot(xs[i], top));
                }
            }
            g += &(format!(
                "<rect x=\"{}\" y=\"{}\" width=\"{}\" height=\"46\" class=\"s-symf\"/><line x1=\"{}\" y1=\"{}\" x2=\"{}\" y2=\"{}\" class=\"s-sym\"/>",
                n(a),
                n(top),
                n(b - a),
                n(a),
                n(top + 46.0),
                n(b),
                n(top)
            ) + &t(a + 6.0, top + 16.0, "PV", To { s: 11.0, w: 700.0, ..Default::default() })
                + &format!("<path d=\"M{} {}h12M{} {}h12\" class=\"s-sym\"/>", n(b - 18.0), n(top + 34.0), n(b - 18.0), n(top + 38.0)));
            g += &format!("<path d=\"M{} {}l14 12m-6 0h6v-6M{} {}l14 12m-6 0h6v-6\" class=\"s-sym\"/>", n(b + 8.0), n(top - 14.0), n(b + 20.0), n(top - 20.0));
            g += &t(a - 10.0, top + 28.0, &st.bmk, To { a: "end", c: "s-bmk", s: 12.0, ..Default::default() });
            lines(&mut g, b + 16.0, top + 22.0);
            return g;
        }
        // konce nepoužitých vodičů
        for (i, c) in col.conds.iter().enumerate() {
            if alive.contains(c) && !used.iter().any(|u| &u.1 == c) {
                g += &format!("<path d=\"M{} {}h10\" class=\"s-sym\"/>", n(xs[i] - 5.0), n(y));
                alive.retain(|x| x != c);
            }
        }
        let mut a = minf(used.iter().map(|u| u.0)) - 18.0;
        let mut b = maxf(used.iter().map(|u| u.0)) + 18.0;
        if st.min_w != 0.0 {
            a = a.min(col.cx - st.min_w / 2.0);
            b = b.max(col.cx + st.min_w / 2.0);
        }
        let top = y + 18.0;
        let cx = (a + b) / 2.0;
        let lbl = |c: &str| -> String {
            if is_lphase(c) && st.one {
                return "L".into();
            }
            c.replacen("L1", if st.motor { "U1" } else { "L1" }, 1).replacen("L2", if st.motor { "V1" } else { "L2" }, 1).replacen("L3", if st.motor { "W1" } else { "L3" }, 1)
        };
        if let Some((code, map, bmap)) = blk_of(st) {
            let d = blk(code);
            let key = |c: &str| -> String {
                if st.one && is_lphase(c) {
                    return "L".into();
                }
                if c == "PEN" {
                    return if mapget(&map, "N").is_some() || mapget(&bmap, "N").is_some() { "N".into() } else { "PE".into() };
                }
                c.to_string()
            };
            let conn: Px = used.iter().filter(|u| mapget(&map, &key(&u.1)).is_some()).cloned().collect();
            let bot: Px = used.iter().filter(|u| mapget(&bmap, &key(&u.1)).is_some()).cloned().collect();
            let first = conn.iter().find(|u| mapget(&map, &key(&u.1)) == Some(0)).or(conn.first()).or(used.first()).cloned().unwrap_or((0.0, String::new()));
            let bx = first.0 - d.t[0] * K;
            let y0 = top + 8.0;
            for (x, c) in &used {
                if mapget(&map, &key(c)).is_none() && mapget(&bmap, &key(c)).is_none() {
                    g += &format!("<path d=\"M{} {}h10\" class=\"s-sym\"/>", n(x - 5.0), n(y));
                }
            }
            for (x, c) in &conn {
                let tx = r2(bx + d.t[mapget(&map, &key(c)).unwrap()] * K);
                g += &(self.wire(*x, y, top, c)
                    + &symf_dot(*x, top)
                    + &t(x + 4.0, top - 4.0, &lbl(c), To { s: 8.5, c: "s-mono", ..Default::default() })
                    + &self.hwire(*x, tx, top, c)
                    + &self.wire(tx, top, y0, c));
            }
            g += &csn_svg(code, bx, y0, None, None, None);
            let bb = csn_box(code, None);
            let yb = r2(y0 - d.yb * K);
            let xo = r2(bx + bb[2] * K + 14.0);
            for (x, c) in &bot {
                let bxb = r2(bx + d.b[mapget(&bmap, &key(c)).unwrap()] * K);
                g += &(self.wire(*x, y, top, c)
                    + &symf_dot(*x, top)
                    + &t(x + 4.0, top - 4.0, &lbl(c), To { s: 8.5, c: "s-mono", ..Default::default() })
                    + &self.hwire(*x, xo, top, c)
                    + &self.wire(xo, top, yb + 14.0, c)
                    + &self.hwire(xo, bxb, yb + 14.0, c)
                    + &self.wire(bxb, yb, yb + 14.0, c));
            }
            g += &t(bx + bb[0] * K - 10.0, y0 + 30.0, &st.bmk, To { a: "end", c: "s-bmk", s: 12.0, ..Default::default() });
            lines(&mut g, b.max(bx + bb[2] * K) + 16.0, top + 14.0);
            return g;
        }
        for (x, c) in &used {
            g += &(self.wire(*x, y, top, c) + &symf_dot(*x, top) + &t(x + 4.0, top - 4.0, &lbl(c), To { s: 8.5, c: "s-mono", ..Default::default() }));
        }
        g += &format!("<rect x=\"{}\" y=\"{}\" width=\"{}\" height=\"56\" class=\"s-symf\"/>", n(a), n(top), n(b - a));
        let (sx, sy) = (cx, top + 28.0);
        match load_pict(&st.sym) {
            Some(code) => {
                let nl = no_leads("KTOBZNVR");
                let only: Only = if st.sym == "lamp" { Some(&nl) } else { None };
                g += &csn_fit(code, sx, sy, (b - a - 12.0).min(22.0 * K), 44.0, only, None, K);
            }
            None => {
                let mid = |y: f64, s: &str, sz: f64, w: f64| t(sx, y, s, To { a: "middle", s: sz, w, ..Default::default() });
                g += &match st.sym.as_str() {
                    "box" => mid(sy + 4.0, "spotřebič", 10.5, 0.0),
                    "ev" => mid(sy - 2.0, "EV", 13.0, 700.0) + &mid(sy + 13.0, "wallbox", 9.5, 0.0),
                    "dc" => mid(sy + 4.0, "DC zátěž", 10.5, 0.0),
                    "plc" => mid(sy - 1.0, "PLC", 13.0, 700.0) + &mid(sy + 13.0, "24 V DC", 9.0, 0.0),
                    "grid" => mid(sy - 2.0, "rozvaděč", 10.5, 0.0) + &mid(sy + 12.0, "přípojnice", 9.5, 0.0),
                    _ => String::new(),
                };
            }
        }
        g += &t(a - 10.0, top + 30.0, &st.bmk, To { a: "end", c: "s-bmk", s: 12.0, ..Default::default() });
        lines(&mut g, b + 16.0, top + 14.0);
        g
    }

    fn draw_col(&self, col: &Col) -> (String, f64) {
        let d = col.d;
        let nc = col.conds.len();
        let xs: Vec<f64> = (0..nc).map(|i| col.cx - (nc as f64 - 1.0) * d / 2.0 + i as f64 * d).collect();
        let xof = |nm: &str| col.conds.iter().position(|c| c == nm).map(|i| xs[i]);
        let (xl, xr) = (xs[0], xs[nc - 1]);
        let mut g = String::new();
        let mut y = col.y0;
        let mut alive: Vec<String> = col.conds.clone();
        for st in col.stages {
            if st.t == "load" || st.t == "src" || st.t == "gen" {
                let bk = if st.t == "load" { blk_of(st) } else { None };
                let h = match &bk {
                    Some((code, _, bmap)) => 92f64.max(26.0 + crate::util::js_round(-blk(code).yb * K) + if !bmap.is_empty() { 40.0 } else { 18.0 }),
                    None => match st.t {
                        "load" => 92.0,
                        "src" => 58.0,
                        _ => 74.0,
                    },
                };
                g += &self.sym_load(st, y, h, &xs, col, &mut alive);
                y += h;
                continue;
            }
            let pset: Vec<String> = if st.t == "term" || st.t == "cable" { alive.clone() } else { st.poles.clone() };
            let px: Px = col.conds.iter().enumerate().filter(|(_, c)| pset.contains(c)).map(|(i, c)| (xs[i], c.clone())).collect();
            let h = stage_h(st, &px);
            let s = self.sym(st, y, h, &px, xl, xr, &xof);
            // procházející vodiče, které by protínaly kresbu bloku, se vedou vpravo kolem něj
            let mut k = 0.0;
            let mut far = s.r.unwrap_or(xr);
            for (i, c) in col.conds.iter().enumerate() {
                if !alive.contains(c) || pset.contains(c) {
                    continue;
                }
                let x = xs[i];
                match (s.l, s.r) {
                    (Some(l), Some(r)) if x > l - 4.0 && x < r + 4.0 => {
                        let xd = r + 12.0 + k * 10.0;
                        let ya = y + 2.0 + k * 3.0;
                        let yb = y + h - 2.0 - k * 3.0;
                        k += 1.0;
                        far = far.max(xd);
                        g += &(self.wire(x, y, ya, c) + &self.hwire(x, xd, ya, c) + &self.wire(xd, ya, yb, c) + &self.hwire(xd, x, yb, c) + &self.wire(x, yb, y + h, c));
                    }
                    _ => g += &self.wire(x, y, y + h, c),
                }
            }
            g += &s.g;
            let left = (xl - 52.0).min(s.l.unwrap_or(xl) - 10.0);
            let right = (xr + 30.0).max(far + 14.0);
            g += &t(left, y + h / 2.0 + 4.0, &st.bmk, To { a: "end", c: "s-bmk", s: 12.0, ..Default::default() });
            let nl = st.lines.len() as f64;
            for (i, l) in st.lines.iter().enumerate() {
                g += &t(
                    right,
                    y + h / 2.0 - ((nl - 1.0) * 13.0) / 2.0 + 4.0 + i as f64 * 13.0,
                    l,
                    To { s: 11.0, c: if i == 0 { "s-mono" } else { "s-txt" }, w: if i == 0 { 700.0 } else { 0.0 }, ..Default::default() },
                );
            }
            if st.hl {
                g += &format!("<rect x=\"{}\" y=\"{}\" width=\"{}\" height=\"{}\" class=\"s-hl\"/>", n(left - 30.0), n(y + 3.0), n(right - left + 60.0), n(h - 6.0));
            }
            y += h;
        }
        (g, y)
    }
}

// ---------------------------------------------------------------- větve spotřebičů

/// Vodiče větve (`branchConds`).
pub fn branch_conds(p: &Project, it: &Item, ev: Option<&Ev>) -> Vec<String> {
    if it.kind == "dc" {
        return vec!["L+".into(), "L−".into()];
    }
    let net = p.net_for(if it.kind == "pv" { &it.ac_net } else { &it.network });
    let ph = ev.map(|e| e.phase.as_str()).filter(|x| is_lphase(x)).unwrap_or("L1");
    let mut c: Vec<String> = if net.ph == 3 { vec!["L1".into(), "L2".into(), "L3".into()] } else { vec![ph.into()] };
    if net.pen {
        c.push("PEN".into());
        return c;
    }
    if net.n {
        c.push("N".into());
    }
    if net.pe {
        c.push("PE".into());
    }
    c
}

fn ac_stages_b(s: &crate::eval::AcS, r: &AcR, conds: &[String], num: &str) -> Vec<Stage> {
    let n = s.n();
    let (br, rc, cab) = (&r.br, &r.rc, &r.cab);
    let ph: Vec<String> = conds.iter().filter(|c| is_lphase(c)).cloned().collect();
    let one = n.ph == 1;
    let mut st = Vec::new();
    if !rc.replaces {
        if !br.fuse {
            st.push(Stage {
                t: "mcb",
                bmk: format!("-F{num}"),
                poles: ph.clone(),
                lines: vec![br.d.code.clone(), format!("{} {}", br.d.m, br.d.s), format!("{}{} · {}P · {} kA", br.d.ch, n_(br.d.in_), br.d.p, n_(br.d.icn))],
                hl: br.manual,
                ..Default::default()
            });
        } else {
            st.push(Stage {
                t: if br.d.sys == "C" { "fsd" } else { "fuse" },
                bmk: format!("-F{num}"),
                poles: ph.clone(),
                lines: vec![
                    format!("{}{}", br.d.code, if br.q > 1.0 { format!(" ×{}", n_(br.q)) } else { String::new() }),
                    match &br.holder {
                        Some(h) if h.generic => format!("spodek {}", br.d.size),
                        Some(h) => h.d.code.clone(),
                        None => String::new(),
                    },
                    format!("gG {} A · {}", n_(br.d.in_), br.d.size),
                ],
                hl: br.manual,
                ..Default::default()
            });
        }
    }
    if rc.kind == RcK::Rcbo {
        st.push(Stage {
            t: "rcbo",
            bmk: format!("-F{num}"),
            poles: vec![ph.first().cloned().unwrap_or_default(), "N".into()],
            lines: vec![rc.d.code.clone(), format!("{} · {}{}", rc.d.m, rc.d.ch, n_(rc.d.in_)), format!("30 mA · typ {}", rc.d.t)],
            hl: rc.manual,
            ..Default::default()
        });
    } else if rc.kind == RcK::Rccb {
        let mut poles = ph.clone();
        if n.n {
            poles.push("N".into());
        }
        st.push(Stage {
            t: "rcd",
            bmk: format!("-Q{num}"),
            poles,
            lines: vec![rc.d.code.clone(), format!("{} · {}P · {} A", rc.d.m, rc.d.p, n_(rc.d.in_)), format!("IΔn 30 mA · typ {}", rc.d.t)],
            hl: rc.manual,
            ..Default::default()
        });
    }
    st.push(Stage { t: "term", bmk: "-X1".into(), lines: vec!["svorky rozvaděče".into()], ..Default::default() });
    let codes: Option<Vec<(String, &'static str)>> =
        if one { Some(vec![(ph.first().cloned().unwrap_or_default(), "BN"), ("N".into(), "BU"), ("PE".into(), "GNYE"), ("PEN".into(), "GNYE")]) } else { None };
    st.push(Stage {
        t: "cable",
        bmk: format!("-W{num}"),
        codes,
        lines: vec![cab.name.clone(), format!("{} m · ΔU {} %", fmt(s.i.length, 0), fmt(cab.r.du, 2)), format!("Iz,kor {} A{}", fmt(cab.r.izk, 1), if cab.up { " · +1" } else { "" })],
        hl: cab.manual,
        ..Default::default()
    });
    st
}
fn n_(v: f64) -> String {
    n(v)
}

/// Obdélník větve ve výkresu (pro výběr myší).
#[derive(Clone, Debug, PartialEq)]
pub struct Hit {
    pub id: String,
    pub x1: f64,
    pub y1: f64,
    pub x2: f64,
    pub y2: f64,
}

impl Ctx {
    fn draw_branch(&self, p: &Project, it: &Item, ev: Option<&Ev>, bus: &Bus, sel: Option<&str>) -> (String, f64, f64, Hit) {
        let conds = branch_conds(p, it, ev);
        let nc = conds.len();
        let xs: Vec<f64> = (0..nc).map(|i| it.x - (nc as f64 - 1.0) * D / 2.0 + i as f64 * D).collect();
        let mut g = String::new();
        let body: String;
        let mut y_end = it.y + 70.0;
        for (i, c) in conds.iter().enumerate() {
            let by = if it.kind == "dc" { bus.dc.iter().find(|(u, _, _)| *u == it.u).map(|(_, a, b)| if c == "L+" { *a } else { *b }) } else { bus.ac.iter().find(|(k, _)| k == c).map(|x| x.1) };
            if let Some(by) = by {
                g += &(self.wire(xs[i], by, it.y, c) + &dot(xs[i], by));
            }
        }
        let num = n(it.num);
        let acr = ev.and_then(|e| e.ac.as_ref()).and_then(|a| a.comp.r.as_ref().map(|r| (a, r)));
        if it.kind == "ac" && acr.is_some() {
            let (a, r) = acr.unwrap();
            let e = ev.unwrap();
            let l = a.s.l();
            let np = a.comp.n.clone();
            let motor = l.sym == "motor";
            let uses: Vec<String> = if motor && np.ph == 3 {
                let mut u: Vec<String> = conds.iter().filter(|c| c.starts_with('L')).cloned().collect();
                if conds.iter().any(|c| c == "PEN") {
                    u.push("PEN".into());
                } else if np.pe {
                    u.push("PE".into());
                }
                u
            } else {
                conds.clone()
            };
            let mut stages = ac_stages_b(&a.s, r, &conds, &num);
            stages.push(Stage {
                t: "load",
                sym: l.sym.into(),
                motor,
                one: np.ph == 1,
                bmk: bmk_of(it),
                uses: Some(uses),
                lines: vec![
                    it.name.clone(),
                    format!("Ib {} A · {} kW", fmt(e.ib, 1), fmt(e.p, 2)),
                    format!("cos φ {}{}", fmt(a.s.i.cosphi, 2), if np.ph == 1 { format!(" · fáze {}", if e.phase.is_empty() { "L1" } else { &e.phase }) } else { String::new() }),
                ],
                ..Default::default()
            });
            let (gg, yy) = self.draw_col(&Col { cx: it.x, y0: it.y, d: D, conds: conds.clone(), stages: &stages });
            body = gg;
            y_end = yy;
        } else if it.kind == "dc" && ev.and_then(|e| e.dc.as_ref()).is_some() {
            let e = ev.unwrap();
            let rr = e.dc.as_ref().unwrap();
            let tdef = dct(&it.dc_type);
            let mut st = Vec::new();
            if let Some(b) = &rr.br {
                st.push(Stage {
                    t: "mcb",
                    bmk: format!("-F{num}"),
                    poles: if b.p == "2" { vec!["L+".into(), "L−".into()] } else { vec!["L+".into()] },
                    lines: vec![b.code.clone(), format!("{} {}", b.m, b.s), format!("{}{} · {}P · DC {} V", b.ch, n(b.in_), b.p, n(b.dc.unwrap_or(f64::NAN)))],
                    hl: rr.manual,
                    ..Default::default()
                });
            }
            st.push(Stage { t: "term", bmk: "-X2".into(), lines: vec!["svorky DC rozvodu".into()], ..Default::default() });
            if let Some(cs) = &rr.cs {
                st.push(Stage {
                    t: "cable",
                    bmk: format!("-W{num}"),
                    codes: Some(vec![("L+".into(), "RD"), ("L−".into(), "BK")]),
                    lines: vec![rr.cab_name.clone(), format!("{} m · ΔU {} %", fmt(it.length, 0), fmt(cs.row.du, 2)), format!("Iz,kor {} A", fmt(cs.row.izk, 1))],
                    hl: cs.manual,
                    ..Default::default()
                });
            }
            st.push(Stage {
                t: "load",
                sym: if tdef.sym == "dcm" { "motor".into() } else { tdef.sym.into() },
                motor: tdef.sym == "dcm",
                dc: true,
                min_w: 84.0,
                bmk: bmk_of(it),
                lines: vec![it.name.clone(), format!("I {} A · {} V DC", fmt(e.ib, 1), n(it.u)), format!("P {} W", fmt(e.ib * it.u, 0))],
                ..Default::default()
            });
            let (gg, yy) = self.draw_col(&Col { cx: it.x, y0: it.y, d: D, conds: vec!["L+".into(), "L−".into()], stages: &st });
            body = gg;
            y_end = yy;
        } else if it.kind == "pv" && ev.and_then(|e| e.pv.as_ref()).is_some() {
            let pe = ev.unwrap().pv.as_ref().unwrap();
            let (pr, cab, s) = (&pe.r, &pe.cab, it);
            let ul = (pr.voc_max / 100.0).ceil() * 100.0;
            let mut ac_st = match &pe.ac.r {
                Some(ar) => ac_stages_b(&pe.ac_side, ar, &conds, &num),
                None => vec![],
            };
            ac_st.push(Stage {
                t: "load",
                sym: "inv".into(),
                min_w: 150.0,
                bmk: format!("-U{num}"),
                uses: Some(conds.clone()),
                lines: vec![it.name.clone(), format!("střídač {} kW AC", fmt(s.pac, 1)), format!("MPPT {}–{} V", n(s.mppt_min), n(s.mppt_max))],
                ..Default::default()
            });
            let (g1, y1) = self.draw_col(&Col { cx: it.x, y0: it.y, d: D, conds: conds.clone(), stages: &ac_st });
            let lp = |v: &[&str]| v.iter().map(|x| x.to_string()).collect::<Vec<_>>();
            let mut dc_st = vec![
                Stage {
                    t: "sw",
                    bmk: format!("-Q{num}.1"),
                    poles: lp(&["L+", "L−"]),
                    lines: vec!["DC odpojovač".into(), format!("≥ {} V DC · {} A", n(ul), n(pr.i_arr.ceil())), "DC-PV2".into()],
                    ..Default::default()
                },
                Stage {
                    t: "spd",
                    bmk: format!("-F{num}.2"),
                    poles: lp(&["L+", "L−"]),
                    lines: vec!["SPD T2 DC".into(), format!("Ucpv ≥ {} V", n((pr.voc_max / 50.0).ceil() * 50.0))],
                    ..Default::default()
                },
            ];
            if pr.fuse_needed {
                dc_st.push(Stage {
                    t: "fuse",
                    bmk: format!("-F{num}.1"),
                    poles: lp(&["L+", "L−"]),
                    lines: vec![format!("gPV {} A", pr.fuse.map(n).unwrap_or("?".into())), "10×38".into()],
                    ..Default::default()
                });
            }
            dc_st.push(Stage {
                t: "cable",
                bmk: format!("-W{num}.1"),
                codes: Some(vec![("L+".into(), "RD"), ("L−".into(), "BK"), ("PE".into(), "GNYE")]),
                lines: vec![format!("H1Z2Z2-K 1×{}", sz(cab.s)), format!("{} m · ΔU {} %", n(s.l), fmt(cab.du, 2)), format!("Iz,kor {} A", fmt(cab.izk, 1))],
                hl: !s.sel_cab.is_empty(),
                ..Default::default()
            });
            dc_st.push(Stage {
                t: "gen",
                bmk: format!("-G{num}"),
                lines: vec![format!("FV pole {} × {}", n(s.ns), n(s.np)), format!("{} kWp", fmt(pr.pdc / 1000.0, 2)), format!("Voc,max {} V", fmt(pr.voc_max, 0))],
                ..Default::default()
            });
            let (g2, y2) = self.draw_col(&Col { cx: it.x, y0: y1 - 18.0, d: D, conds: lp(&["L+", "L−", "PE"]), stages: &dc_st });
            body = g1 + &g2;
            y_end = y2;
        } else {
            body = t(it.x, it.y + 30.0, &format!("{} – návrh nelze provést", bmk_of(it)), To { a: "middle", c: "s-bad", s: 12.0, ..Default::default() });
        }
        let (fx1, fx2) = fp(p, it);
        let y1 = it.y - 12.0;
        let y2 = y_end + 8.0;
        let pass = ev.map(|e| e.pass).unwrap_or(false);
        let mark = t(fx1 + 6.0, y1 + 17.0, if pass { "✓" } else { "✕" }, To { c: if pass { "s-ok" } else { "s-bad" }, s: 15.0, ..Default::default() });
        let rect = |cls: &str| format!("<rect class=\"{cls}\" x=\"{}\" y=\"{}\" width=\"{}\" height=\"{}\"/>", n(fx1), n(y1), n(fx2 - fx1), n(y2 - y1));
        let gs = format!("<g class=\"br{}\" data-id=\"{}\">{}{}{}{}{}</g>", if sel == Some(it.id.as_str()) { " on" } else { "" }, it.id, rect("s-hit"), g, body, mark, rect("s-sel"));
        (gs, fx2, y2, Hit { id: it.id.clone(), x1: fx1, y1, x2: fx2, y2 })
    }
}

/// Přípojnice stránky: AC [(vodič, y)], DC [(U, y L+, y L−)].
pub struct Bus {
    pub ac: Vec<(String, f64)>,
    pub dc: Vec<(f64, f64, f64)>,
}
pub fn bus_map(p: &Project, page: &str) -> Bus {
    if page == "AC" {
        let mut m: Vec<(String, f64)> = conds_ac(&p.supply, "", &p.earth).iter().enumerate().map(|(i, c)| (c.to_string(), BUS_Y0 + i as f64 * BUS_DY)).collect();
        if let Some(pen) = m.iter().find(|x| x.0 == "PEN").map(|x| x.1) {
            m.push(("PE".into(), pen));
        }
        return Bus { ac: m, dc: vec![] };
    }
    Bus { ac: vec![], dc: dc_groups(p).iter().enumerate().map(|(k, g)| (g.0, BUS_Y0 + k as f64 * DC_DY, BUS_Y0 + DC_PAIR + k as f64 * DC_DY)).collect() }
}

/// Údaje rohového razítka.
pub struct Tb<'a> {
    pub prj: String,
    pub title: &'a str,
    pub state: String,
    pub eq: String,
    pub page: &'a str,
    pub date: &'a str,
}
fn page_frame(w: f64, h: f64, tb: &Tb, o: DrawOpts) -> String {
    let yt = h - 70.0;
    let tx = |x: f64, y: f64, s: &str, o: To| t(x, y, s, To { c: "s-tb", ..o });
    let gu = n(GRIDU);
    let mut g = format!(
        "<defs><pattern id=\"gp\" width=\"{gu}\" height=\"{gu}\" patternUnits=\"userSpaceOnUse\"><circle cx=\"0\" cy=\"0\" r=\"1\" class=\"s-grid\"/><circle cx=\"{gu}\" cy=\"0\" r=\"1\" class=\"s-grid\"/><circle cx=\"0\" cy=\"{gu}\" r=\"1\" class=\"s-grid\"/><circle cx=\"{gu}\" cy=\"{gu}\" r=\"1\" class=\"s-grid\"/></pattern></defs><rect width=\"{}\" height=\"{}\" fill=\"var(--paper)\"/>",
        n(w),
        n(h)
    );
    if o.grid {
        g += &format!("<rect x=\"12\" y=\"24\" width=\"{}\" height=\"{}\" fill=\"url(#gp)\"/>", n(w - 24.0), n(yt - 26.0));
    }
    g += &format!("<rect x=\"10\" y=\"10\" width=\"{}\" height=\"{}\" class=\"s-frame\"/><line x1=\"10\" y1=\"22\" x2=\"{}\" y2=\"22\" class=\"s-thin\"/>", n(w - 20.0), n(h - 20.0), n(w - 10.0));
    let nc = 10f64.max(crate::util::js_round((w - 20.0) / 168.0));
    let cw = (w - 20.0) / nc;
    for i in 0..nc as usize {
        let x = 10.0 + i as f64 * cw;
        if i > 0 {
            g += &format!("<line x1=\"{}\" y1=\"10\" x2=\"{}\" y2=\"22\" class=\"s-thin\"/>", n(x), n(x));
        }
        g += &tx(x + cw / 2.0, 20.0, &i.to_string(), To { a: "middle", s: 9.0, ..Default::default() });
    }
    let wd = w - 20.0;
    let c = [10.0, 140.0, 140.0 + wd * 0.36, 140.0 + wd * 0.58, 140.0 + wd * 0.72, w - 10.0];
    g += &format!("<rect x=\"10\" y=\"{}\" width=\"{}\" height=\"60\" class=\"s-frame\"/>", n(yt), n(wd));
    for x in &c[1..c.len() - 1] {
        g += &format!("<line x1=\"{}\" y1=\"{}\" x2=\"{}\" y2=\"{}\" class=\"s-thin\"/>", n(*x), n(yt), n(*x), n(h - 10.0));
    }
    g += &format!("<line x1=\"140\" y1=\"{}\" x2=\"{}\" y2=\"{}\" class=\"s-thin\"/>", n(yt + 30.0), n(w - 10.0), n(yt + 30.0));
    g += &(tx(75.0, yt + 28.0, "KJ", To { a: "middle", s: 22.0, w: 800.0, ..Default::default() }) + &tx(75.0, yt + 46.0, "Konfigurátor", To { a: "middle", s: 9.5, ..Default::default() }));
    let cell = |i: usize, a: &str, va: &str, b: &str, vb: &str| {
        tx(c[i] + 6.0, yt + 11.0, a, To { s: 8.0, ..Default::default() })
            + &tx(c[i] + 6.0, yt + 25.0, va, To { s: 12.0, w: 700.0, ..Default::default() })
            + &tx(c[i] + 6.0, yt + 41.0, b, To { s: 8.0, ..Default::default() })
            + &tx(c[i] + 6.0, yt + 54.0, vb, To { s: 10.5, ..Default::default() })
    };
    g += &(cell(1, "Projekt", &tb.prj, "Strana", tb.title)
        + &cell(2, "Normy", "ČSN EN 60617 · ČSN EN 61082-1", "Zpracoval", "Konfigurátor jištění a kabeláže")
        + &cell(3, "Datum", tb.date, "Stav", &tb.state)
        + &cell(4, "Označení", &tb.eq, "List", tb.page));
    g
}

impl Ctx {
    /// Přívodní část podle soustavy uzemnění.
    fn earth_g(&self, p: &Project, sup: &Net, m: &[(String, f64)]) -> String {
        let get = |k: &str| m.iter().find(|x| x.0 == k).map(|x| x.1);
        let yb = maxf(m.iter().map(|x| x.1));
        let ye = yb + 46.0;
        let note = |x: f64, y: f64, s: &str| t(x, y, s, To { s: 9.0, c: "s-note", ..Default::default() });
        let gnd = |x: f64, y0: f64, lab: &str| self.wire(x, y0, ye, "PE") + &dot(x, y0) + &csn_svg("PROFEL00C44W7A", x, ye, Some(2.4), None, None) + &note(x + 12.0, ye + 4.0, lab);
        let mut g = String::new();
        let ra = sz(p.ra);
        if sup.earth == "TN-C-S" && get("N").is_some() && get("PE").is_some() {
            let (yn, ype) = (get("N").unwrap(), get("PE").unwrap());
            g += &(self.wire(56.0, yn, ype, "N") + &dot(56.0, yn) + &dot(56.0, ype) + &note(60.0, yn - 4.0, "PEN → PE + N"));
            g += &gnd(100.0, ype, "HOP – uzemnění PEN");
        } else if sup.earth == "TN-C" && get("PEN").is_some() {
            g += &gnd(100.0, get("PEN").unwrap(), "uzemnění PEN");
        } else if sup.earth == "TN-S" && get("PE").is_some() {
            g += &(note(48.0, yb + 18.0, "PE a N samostatně od zdroje") + &gnd(100.0, get("PE").unwrap(), "HOP"));
        } else if sup.earth == "TT" && get("PE").is_some() {
            g += &(gnd(100.0, get("PE").unwrap(), &format!("zemnič RA {ra} Ω")) + &note(48.0, yb + 18.0, "N není spojen s PE"));
        } else if sup.earth == "IT" && get("PE").is_some() {
            let (x, yt, w, h) = (64.0, yb + 16.0, 32.0, 22.0);
            let yl = get("L1").unwrap_or(f64::NAN);
            g += &(self.wire(x, yl, yt, "L1")
                + &dot(x, yl)
                + &format!("<rect x=\"{}\" y=\"{}\" width=\"{}\" height=\"{}\" class=\"s-sym\"/>", n(x - w / 2.0), n(yt), n(w), n(h))
                + &t(x, yt + 15.0, "R<", To { a: "middle", s: 10.0, c: "s-mono", w: 700.0, ..Default::default() }));
            g += &(self.hwire(x + w / 2.0, 100.0, yt + h / 2.0, "PE")
                + &t(x - w / 2.0, yt + h + 11.0, "-P0 IMD", To { s: 8.5, c: "s-mono", w: 700.0, ..Default::default() })
                + &gnd(100.0, get("PE").unwrap(), "uzemnění neživých částí"));
        }
        g
    }
}

/// Vykreslená stránka.
pub struct Page {
    pub w: f64,
    pub h: f64,
    pub svg: String,
    pub hits: Vec<Hit>,
}
impl Page {
    pub fn view_box(&self) -> String {
        format!("0 0 {} {}", n(self.w), n(self.h))
    }
}

/// Kontext projektu pro razítko.
pub struct PageInfo<'a> {
    /// název zakázky, má-li zakázka více projektů
    pub ws_name: Option<&'a str>,
    pub pcode: String,
    pub date: &'a str,
    pub sel: Option<&'a str>,
}

/// Stránka výkresu „AC“ nebo „DC“ (`drawPage`).
pub fn draw_page(p: &Project, calc: &Calc, page: &str, info: &PageInfo, o: DrawOpts) -> Page {
    let cx = Ctx { o };
    let bus = bus_map(p, page);
    let mut w = PAGE_W;
    let mut h = PAGE_H;
    let mut body = String::new();
    let mut hits = Vec::new();
    let mut n_items = 0usize;
    let mut bad = 0usize;
    for (i, it) in p.items.iter().enumerate() {
        if page_of(it) != page {
            continue;
        }
        n_items += 1;
        let ev = calc.ev.get(i);
        if ev.map(|e| !e.pass).unwrap_or(false) {
            bad += 1;
        }
        let (g, x2, y2, hit) = cx.draw_branch(p, it, ev, &bus, info.sel);
        body += &g;
        w = w.max(x2 + 80.0);
        h = h.max(y2 + 110.0);
        hits.push(hit);
    }
    w = (w / GRIDU).ceil() * GRIDU;
    h = (h / GRIDU).ceil() * GRIDU;
    let mut bus_g = String::new();
    let mono = To { s: 10.0, c: "s-mono", w: 700.0, ..Default::default() };
    if page == "AC" {
        let sup = p.supply_net();
        for c in conds_ac(&p.supply, "", &p.earth) {
            let y = bus.ac.iter().find(|x| x.0 == c).unwrap().1;
            bus_g += &(cx.hwire(40.0, w - 40.0, y, c) + &t(34.0, y + 4.0, c, To { a: "end", ..mono }) + &t(w - 34.0, y + 4.0, c, mono));
        }
        bus_g += &cx.earth_g(p, &sup, &bus.ac);
        bus_g += &t(
            40.0,
            BUS_Y0 - 22.0,
            &format!(
                "Přívod: {} · Ik {} kA{}",
                sup.short,
                sz(p.ik),
                if sup.earth == "TT" {
                    format!(" · RA {} Ω", sz(p.ra))
                } else if sup.pe {
                    format!(" · Zs₀ {} Ω", sz(p.zs0))
                } else {
                    String::new()
                }
            ),
            To { s: 11.0, c: "s-note", ..Default::default() },
        );
        if let Some(mi) = calc.sum.main_in {
            if !calc.sum.ac.is_empty() {
                bus_g += &t(
                    w - 40.0,
                    BUS_Y0 - 22.0,
                    &format!("Hlavní jistič orientačně {} {} A (Imax·β = {} A)", if sup.ph == 3 { "3P" } else { "1P" }, n(mi), fmt(calc.sum.imax, 1)),
                    To { a: "end", s: 11.0, c: "s-note", ..Default::default() },
                );
            }
        }
    } else {
        for (u, yp, ym) in &bus.dc {
            let sg = calc.sum.groups.iter().find(|x| x.u == *u);
            for (c, y) in [("L+", *yp), ("L−", *ym)] {
                bus_g += &(cx.hwire(40.0, w - 40.0, y, c) + &t(34.0, y + 4.0, c, To { a: "end", ..mono }) + &t(w - 34.0, y + 4.0, c, mono));
            }
            bus_g += &t(
                w - 40.0,
                yp - 6.0,
                &format!("DC {} V · ΣI {} A · zdroj ≥ {} A (doporučení, rezerva 25 %)", n(*u), fmt(sg.map(|g| g.i).unwrap_or(0.0), 1), fmt(sg.map(|g| g.src).unwrap_or(0.0), 1)),
                To { a: "end", s: 10.5, c: "s-note", ..Default::default() },
            );
        }
    }
    let tb = Tb {
        prj: match info.ws_name {
            Some(ws) => format!("{ws} – {}", p.name),
            None => p.name.clone(),
        },
        title: if page == "AC" { "=AC  Hlavní rozvod AC" } else { "=DC  Rozvod DC" },
        state: if n_items > 0 {
            if bad > 0 {
                format!("{bad} nevyhovuje")
            } else {
                "vyhovuje".into()
            }
        } else {
            "prázdná".into()
        },
        eq: format!("={page}{}", info.pcode),
        page: if page == "AC" { "1 / 2" } else { "2 / 2" },
        date: info.date,
    };
    let svg = page_frame(w, h, &tb, o) + &bus_g + &body;
    Page { w, h, svg, hits }
}
