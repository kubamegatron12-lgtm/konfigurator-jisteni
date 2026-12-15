//! Výpočetní jádro – čisté funkce bez UI.
//! Zdroje tabulek: ČSN 33 2000-5-52 ed. 2 (IEC 60364-5-52) příl. B, ČSN 33 2000-4-41 ed. 3, ČSN 33 2000-4-43,
//! ČSN 33 2000-7-712 ed. 2 (IEC 60364-7-712), IEC 62548, ČSN EN 50618 (H1Z2Z2-K), ČSN 33 2130 ed. 3.

/// Jmenovité průřezy [mm²].
pub const SIZES: [f64; 12] = [1.5, 2.5, 4.0, 6.0, 10.0, 16.0, 25.0, 35.0, 50.0, 70.0, 95.0, 120.0];

type Row = [f64; 12];
/// Iz [A] Cu – tab. B.52.2 (PVC, 2 zatížené), B.52.4 (PVC, 3 zatížené), B.52.3 a B.52.5 (XLPE/EPR).
fn iz_table(ins: &str, method: &str, loaded: u8) -> &'static Row {
    const PVC_A2: [Row; 2] = [[14.0, 18.5, 25.0, 32.0, 43.0, 57.0, 75.0, 92.0, 110.0, 139.0, 167.0, 192.0], [13.0, 17.5, 23.0, 29.0, 39.0, 52.0, 68.0, 83.0, 99.0, 125.0, 150.0, 172.0]];
    const PVC_B2: [Row; 2] = [[16.5, 23.0, 30.0, 38.0, 52.0, 69.0, 90.0, 111.0, 133.0, 168.0, 201.0, 232.0], [15.0, 20.0, 27.0, 34.0, 46.0, 62.0, 80.0, 99.0, 118.0, 149.0, 179.0, 206.0]];
    const PVC_C: [Row; 2] = [[19.5, 27.0, 36.0, 46.0, 63.0, 85.0, 112.0, 138.0, 168.0, 213.0, 258.0, 299.0], [17.5, 24.0, 32.0, 41.0, 57.0, 76.0, 96.0, 119.0, 144.0, 184.0, 223.0, 259.0]];
    const PVC_E: [Row; 2] = [[22.0, 30.0, 40.0, 51.0, 70.0, 94.0, 119.0, 148.0, 180.0, 232.0, 282.0, 328.0], [18.5, 25.0, 34.0, 43.0, 60.0, 80.0, 101.0, 126.0, 153.0, 196.0, 238.0, 276.0]];
    const PVC_D1: [Row; 2] = [[22.0, 29.0, 37.0, 46.0, 60.0, 78.0, 99.0, 119.0, 140.0, 173.0, 204.0, 231.0], [18.0, 24.0, 30.0, 38.0, 50.0, 64.0, 82.0, 98.0, 116.0, 143.0, 169.0, 192.0]];
    const X_A2: [Row; 2] = [[18.5, 25.0, 33.0, 42.0, 57.0, 76.0, 99.0, 121.0, 145.0, 183.0, 220.0, 253.0], [16.5, 22.0, 30.0, 38.0, 51.0, 68.0, 89.0, 109.0, 130.0, 164.0, 197.0, 227.0]];
    const X_B2: [Row; 2] = [[22.0, 30.0, 40.0, 51.0, 69.0, 91.0, 119.0, 146.0, 175.0, 221.0, 265.0, 305.0], [19.5, 26.0, 35.0, 44.0, 60.0, 80.0, 105.0, 128.0, 154.0, 194.0, 233.0, 268.0]];
    const X_C: [Row; 2] = [[24.0, 33.0, 45.0, 58.0, 80.0, 107.0, 138.0, 171.0, 209.0, 269.0, 328.0, 382.0], [22.0, 30.0, 40.0, 52.0, 71.0, 96.0, 119.0, 147.0, 179.0, 229.0, 278.0, 322.0]];
    const X_E: [Row; 2] = [[26.0, 36.0, 49.0, 63.0, 86.0, 115.0, 149.0, 185.0, 225.0, 289.0, 352.0, 410.0], [23.0, 32.0, 42.0, 54.0, 75.0, 100.0, 127.0, 158.0, 192.0, 246.0, 298.0, 346.0]];
    const X_D1: [Row; 2] = [[25.0, 33.0, 43.0, 53.0, 71.0, 91.0, 116.0, 139.0, 164.0, 203.0, 239.0, 271.0], [21.0, 28.0, 36.0, 44.0, 58.0, 75.0, 96.0, 115.0, 135.0, 167.0, 197.0, 223.0]];
    let t: &'static [Row; 2] = match (ins, method) {
        ("XLPE", "A2") => &X_A2,
        ("XLPE", "B2") => &X_B2,
        ("XLPE", "E") => &X_E,
        ("XLPE", "D1") => &X_D1,
        ("XLPE", _) => &X_C,
        (_, "A2") => &PVC_A2,
        (_, "B2") => &PVC_B2,
        (_, "E") => &PVC_E,
        (_, "D1") => &PVC_D1,
        _ => &PVC_C,
    };
    &t[if loaded == 3 { 1 } else { 0 }]
}

/// Hodnota Iz z tabulky (pro testy a přehledy).
pub fn iz(ins: &str, method: &str, loaded: u8, i: usize) -> f64 {
    iz_table(ins, method, loaded)[i]
}

/// Způsoby uložení (klíč, popis).
pub const METHODS: [(&str, &str); 5] = [
    ("C", "C – na zdi / pod omítkou bez trubky"),
    ("B2", "B2 – v trubce nebo liště na zdi"),
    ("A2", "A2 – v trubce v tepelně izolační stěně"),
    ("E", "E – volně ve vzduchu / perforovaný žlab"),
    ("D1", "D1 – v chráničce v zemi"),
];
pub fn method_label(k: &str) -> &'static str {
    METHODS.iter().find(|(m, _)| *m == k).map(|x| x.1).unwrap_or("")
}

const T_PVC_AIR: [(f64, f64); 11] = [(10.0, 1.22), (15.0, 1.17), (20.0, 1.12), (25.0, 1.06), (30.0, 1.0), (35.0, 0.94), (40.0, 0.87), (45.0, 0.79), (50.0, 0.71), (55.0, 0.61), (60.0, 0.5)];
const T_PVC_GND: [(f64, f64); 9] = [(10.0, 1.1), (15.0, 1.05), (20.0, 1.0), (25.0, 0.95), (30.0, 0.89), (35.0, 0.84), (40.0, 0.77), (45.0, 0.71), (50.0, 0.63)];
const T_X_AIR: [(f64, f64); 13] =
    [(10.0, 1.15), (15.0, 1.12), (20.0, 1.08), (25.0, 1.04), (30.0, 1.0), (35.0, 0.96), (40.0, 0.91), (45.0, 0.87), (50.0, 0.82), (55.0, 0.76), (60.0, 0.71), (65.0, 0.65), (70.0, 0.58)];
const T_X_GND: [(f64, f64); 11] = [(10.0, 1.07), (15.0, 1.04), (20.0, 1.0), (25.0, 0.96), (30.0, 0.93), (35.0, 0.89), (40.0, 0.85), (45.0, 0.8), (50.0, 0.76), (55.0, 0.71), (60.0, 0.65)];
const G_BUNCHED: [f64; 9] = [1.0, 0.8, 0.7, 0.65, 0.6, 0.57, 0.54, 0.52, 0.5];
const G_TRAY: [f64; 9] = [1.0, 0.88, 0.82, 0.77, 0.75, 0.73, 0.73, 0.72, 0.72];
const G_GROUND: [f64; 9] = [1.0, 0.85, 0.75, 0.7, 0.65, 0.6, 0.57, 0.55, 0.53];

/// Měrný odpor pro výpočet úbytku (1,25 × ρ20, příl. G) [Ω·mm²/m].
pub fn rho(mat: &str) -> f64 {
    if mat == "Al" {
        0.036
    } else {
        0.0225
    }
}
/// Orientační poměr Iz Al/Cu – ověřte v tab. B.52 pro Al.
pub const AL_FACTOR: f64 = 0.78;
/// Minimální průřez pevného silového vedení (tab. 52.2).
pub fn min_s(mat: &str) -> f64 {
    if mat == "Al" {
        16.0
    } else {
        1.5
    }
}
/// H1Z2Z2-K dle ČSN EN 50618 tab. A.3: jeden kabel volně ve vzduchu, okolí 60 °C, vodič 120 °C.
pub const PV_SIZES: [f64; 8] = [1.5, 2.5, 4.0, 6.0, 10.0, 16.0, 25.0, 35.0];
pub const PV_IZ: [f64; 8] = [30.0, 41.0, 55.0, 70.0, 98.0, 132.0, 176.0, 218.0];
pub const GPV: [f64; 14] = [1.0, 2.0, 3.0, 4.0, 6.0, 8.0, 10.0, 12.0, 15.0, 16.0, 20.0, 25.0, 30.0, 32.0];

/// Horní mez okamžité spouště jističe (násobek In).
pub fn mag(ch: &str) -> f64 {
    match ch {
        "B" => 5.0,
        "D" => 20.0,
        _ => 10.0,
    }
}
/// Dolní mez okamžité spouště jističe (násobek In).
pub fn maglo(ch: &str) -> f64 {
    match ch {
        "B" => 3.0,
        "D" => 10.0,
        _ => 5.0,
    }
}

fn factor(tbl: &[(f64, f64)], t: f64) -> f64 {
    tbl.iter().find(|(x, _)| *x >= t).map(|r| r.1).unwrap_or(0.0)
}

/// Korekční součinitel teploty kθ.
pub fn k_t(ins: &str, method: &str, t: f64) -> f64 {
    let gnd = method == "D1";
    match (ins == "XLPE", gnd) {
        (true, true) => factor(&T_X_GND, t),
        (true, false) => factor(&T_X_AIR, t),
        (false, true) => factor(&T_PVC_GND, t),
        (false, false) => factor(&T_PVC_AIR, t),
    }
}

/// Korekční součinitel seskupení kS.
pub fn k_s(method: &str, n: f64) -> f64 {
    let t = if method == "E" {
        &G_TRAY
    } else if method == "D1" {
        &G_GROUND
    } else {
        &G_BUNCHED
    };
    let i = n.clamp(1.0, 9.0);
    if i.fract() != 0.0 || i.is_nan() {
        return f64::NAN;
    }
    t[i as usize - 1]
}

/// Počet fází pro výpočet úbytku.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Ph {
    One,
    Three,
    Dc,
}

/// Vstup dimenzování vodiče.
#[derive(Clone, Debug)]
pub struct CondOpts {
    pub ins: String,
    pub mat: String,
    pub method: String,
    pub loaded: u8,
    pub temp: f64,
    pub grouping: f64,
    pub in_: f64,
    pub ib: f64,
    pub l: f64,
    pub u: f64,
    pub ph: Ph,
    pub cos: f64,
    pub max_drop: f64,
    pub min_s: f64,
    pub zs0: Option<f64>,
    pub u0: f64,
    pub ia: Option<f64>,
    /// mez Zs·Ia (TN: U0; IT 2. porucha: U/2 bez N, U0/2 s N – ČSN 33 2000-4-41, 411.6.4)
    pub ulim: Option<f64>,
}

/// Řádek dimenzování pro jeden průřez.
#[derive(Clone, Debug, PartialEq)]
pub struct CondRow {
    pub s: f64,
    pub iz: f64,
    pub izk: f64,
    pub du: f64,
    pub zs: Option<f64>,
    pub disc: Option<bool>,
    pub ok_min: bool,
    pub ok: bool,
    pub ik1: Option<f64>,
}

/// Výsledek dimenzování: všechny průřezy a index minimálního vyhovujícího (nebo -1).
#[derive(Clone, Debug)]
pub struct Cond {
    pub rows: Vec<CondRow>,
    pub idx: i32,
    pub kt: f64,
    pub ks: f64,
}

/// Dimenzování vodiče: vrací všechny průřezy s parametry a index minimálního vyhovujícího.
pub fn conductor(o: &CondOpts) -> Cond {
    let ins = if o.ins.is_empty() { "PVC" } else { o.ins.as_str() };
    let mat = if o.mat.is_empty() { "Cu" } else { o.mat.as_str() };
    let kt = k_t(ins, &o.method, o.temp);
    let ks = k_s(&o.method, o.grouping);
    let tbl = iz_table(ins, &o.method, o.loaded);
    let rh = rho(mat);
    let rows: Vec<CondRow> = SIZES
        .iter()
        .enumerate()
        .map(|(i, &s)| {
            let iz = tbl[i] * if mat == "Al" { AL_FACTOR } else { 1.0 };
            let izk = iz * kt * ks;
            let cos = if o.ph == Ph::Dc {
                1.0
            } else {
                let c = if o.cos == 0.0 || o.cos.is_nan() { 1.0 } else { o.cos };
                c.max(0.1).min(1.0)
            };
            let k = if o.ph == Ph::Three { 3f64.sqrt() } else { 2.0 };
            let du = k * o.ib * o.l * rh * cos * 100.0 / (s * o.u);
            let zs = o.zs0.map(|z| z + 2.0 * rh * o.l / s);
            let disc = match (zs, o.ia) {
                (Some(z), Some(ia)) if ia != 0.0 && !ia.is_nan() => Some(z * ia <= o.ulim.unwrap_or(o.u0)),
                _ => None,
            };
            let ok_min = s >= o.min_s.max(0.0).max(min_s(mat));
            let ok = ok_min && izk >= o.in_ && du <= o.max_drop && disc != Some(false);
            let ik1 = zs.filter(|z| *z != 0.0 && !z.is_nan()).map(|z| o.u0 / z);
            CondRow { s, iz, izk, du, zs, disc, ok_min, ok, ik1 }
        })
        .collect();
    let mut idx = rows.iter().position(|r| r.ok).map(|i| i as i32).unwrap_or(-1);
    if idx < 0 {
        idx = rows.iter().position(|r| r.ok_min && r.izk >= o.in_ && r.du <= o.max_drop).map(|i| i as i32).unwrap_or(-1);
    }
    Cond { rows, idx, kt, ks }
}

/// Zvolený průřez (případně o stupeň výš).
#[derive(Clone, Debug)]
pub struct Picked {
    pub row: CondRow,
    pub up: bool,
    pub base: CondRow,
    pub manual: bool,
}

pub fn pick(c: &Cond, up: bool) -> Option<Picked> {
    if c.idx < 0 {
        return None;
    }
    let base = c.idx as usize;
    let i = (base + if up { 1 } else { 0 }).min(c.rows.len() - 1);
    Some(Picked { row: c.rows[i].clone(), up: up && i > base, base: c.rows[base].clone(), manual: false })
}

/// Doporučený typ vodiče dle norem.
#[derive(Clone, Debug)]
pub struct NormType {
    pub mat: &'static str,
    pub ins: &'static str,
    pub typ: String,
    pub cls: &'static str,
    pub std: &'static str,
    pub use_: String,
}

/// Doporučené typy vodičů dle norem pro daný průřez a provedení.
pub fn norm_types(fmt: &str, cat: &str) -> Vec<NormType> {
    let j = fmt.contains('G');
    let n: String = {
        // fmt.replace(/[GX]/i, '') – první výskyt
        let mut done = false;
        fmt.chars()
            .filter(|c| {
                if !done && matches!(c, 'G' | 'g' | 'X' | 'x') {
                    done = true;
                    false
                } else {
                    true
                }
            })
            .collect()
    };
    let jo = if j { "J" } else { "O" };
    vec![
        NormType {
            mat: "Cu",
            ins: "PVC",
            typ: format!("CYKY-{jo} {n}×S"),
            cls: "třída 1 (plný) do 16 mm², nad třída 2",
            std: "ČSN 34 7659-3 / HD 603",
            use_: "pevné uložení v budovách, pod omítku, do země".into(),
        },
        NormType {
            mat: "Cu",
            ins: "XLPE",
            typ: format!("1-CXKH-R-{jo} {n}×S"),
            cls: "třída 1 / 2",
            std: "ČSN EN 50575, B2ca-s1,d1,a1 (dle provedení)",
            use_: "únikové cesty, veřejné budovy (bezhalogenový, 90 °C)".into(),
        },
        NormType {
            mat: "Cu", ins: "PVC", typ: format!("H05VV-F {n}×S"), cls: "třída 5 (jemně lanovaný)", std: "ČSN EN 50525-2-11", use_: "pohyblivé přívody spotřebičů (do 2,5 mm²)".into()
        },
        NormType {
            mat: "Al",
            ins: "PVC",
            typ: format!("AYKY-{jo} {n}×S"),
            cls: "třída 2 (lanovaný sektorový)",
            std: "ČSN 34 7659-3",
            use_: format!("napájecí vedení od 16 mm² ({})", if cat == "domestic" { "v bytech nevhodné" } else { "průmysl, rozvody" }),
        },
    ]
}

/// DC složka reziduálního proudu → typ RCD (ČSN EN 61008/61009, IEC 62423, IEC 62955).
pub struct DcKind {
    pub key: &'static str,
    pub label: &'static str,
    pub rcd: &'static str,
    pub note: &'static str,
}
pub const DC_KIND: [DcKind; 5] = [
    DcKind { key: "none", label: "Bez DC složky (odporová zátěž, žárovky)", rcd: "A", note: "Typ AC se pro nové instalace nedoporučuje; typ A je minimální volba." },
    DcKind { key: "pulse", label: "Pulzující DC (1f usměrňovač, spínaný zdroj, LED)", rcd: "A", note: "Typ A zachytí pulzující DC a hladkou složku do 6 mA." },
    DcKind { key: "mixed", label: "Smíšené frekvence (1f frekvenční měnič, TČ, pračka)", rcd: "F", note: "Typ F – smíšené frekvence, hladká DC složka do 10 mA." },
    DcKind {
        key: "smooth",
        label: "Hladký DC > 6 mA (3f měnič, 3f usměrňovač, FV střídač bez oddělení)",
        rcd: "B",
        note: "Typ B (IEC 62423) – hladké DC reziduální proudy; před ním nesmí být typ A/F.",
    },
    DcKind { key: "ev", label: "Nabíjecí stanice EV (IEC 61851)", rcd: "A+RDC-DD", note: "Typ A + detekce DC 6 mA (RDC-DD, IEC 62955) v wallboxu, jinak typ B." },
];
pub fn dc_kind(k: &str) -> &'static DcKind {
    DC_KIND.iter().find(|d| d.key == k).unwrap_or(&DC_KIND[0])
}

/// Vstup výpočtu FV stringu.
#[derive(Clone, Debug)]
pub struct PvIn {
    pub ns: f64,
    pub np: f64,
    pub voc: f64,
    pub vmp: f64,
    pub imp: f64,
    pub isc: f64,
    pub pmax: f64,
    pub beta_voc: f64,
    pub tmin: f64,
    pub tcell: f64,
    pub tamb: f64,
    pub irm: f64,
    pub l: f64,
    pub lmain: f64,
    pub grouping: f64,
    pub min_s: f64,
    pub max_drop: f64,
}

#[derive(Clone, Debug)]
pub struct PvCab {
    pub s: f64,
    pub iz: f64,
    pub izk: f64,
    pub du: f64,
    pub ok: bool,
}

#[derive(Clone, Debug)]
pub struct PvOut {
    pub voc_max: f64,
    pub vmp_min: f64,
    pub vmp_max: f64,
    pub isc_str: f64,
    pub i_arr: f64,
    pub pdc: f64,
    pub fuse_needed: bool,
    pub fuse: Option<f64>,
    pub fuse_min: f64,
    pub fuse_max: f64,
    pub req_i: f64,
    pub kta: f64,
    pub cab: Vec<PvCab>,
    pub ci: usize,
    pub main: Option<Vec<PvCab>>,
    pub mi: usize,
}

/// Fotovoltaický string (IEC 62548, ČSN 33 2000-7-712 ed. 2).
pub fn pv(p: &PvIn) -> PvOut {
    let b = p.beta_voc / 100.0;
    let bv = p.beta_voc / 100.0;
    let voc_max = p.ns * p.voc * (1.0 + b * (p.tmin - 25.0));
    let vmp_min = p.ns * p.vmp * (1.0 + bv * (p.tcell - 25.0));
    let vmp_max = p.ns * p.vmp * (1.0 + bv * (p.tmin - 25.0));
    let isc_str = 1.25 * p.isc;
    let i_arr = p.np * isc_str;
    let pdc = p.ns * p.np * p.pmax;
    let fuse_needed = p.np >= 3.0 && (p.np - 1.0) * isc_str > p.irm;
    let fuse_min = 1.5 * p.isc;
    let irm = if p.irm != 0.0 && !p.irm.is_nan() { p.irm } else { 1e9 };
    let fuse_max = (2.4 * p.isc).min(irm);
    let fuse = if fuse_needed { GPV.iter().copied().find(|&i| i >= fuse_min && i <= fuse_max) } else { None };
    let ta = p.tamb;
    let kta = if ta <= 60.0 { 1.0 } else { ((120.0 - ta).max(0.0) / 60.0).sqrt() };
    let req_i = if fuse_needed {
        fuse.unwrap_or(fuse_max)
    } else if p.np <= 2.0 {
        isc_str
    } else {
        (p.np - 1.0) * isc_str
    };
    let r = rho("Cu");
    let cab: Vec<PvCab> = PV_SIZES
        .iter()
        .enumerate()
        .map(|(i, &s)| {
            let izk = PV_IZ[i] * kta * if p.grouping > 1.0 { k_s("E", p.grouping) } else { 1.0 };
            let du = 2.0 * p.l * p.imp * r * 100.0 / (s * p.ns * p.vmp);
            PvCab { s, iz: PV_IZ[i], izk, du, ok: s >= p.min_s && izk >= req_i && du <= p.max_drop }
        })
        .collect();
    let ci = cab.iter().position(|r| r.ok).unwrap_or(cab.len() - 1);
    let main: Option<Vec<PvCab>> = if p.np > 1.0 {
        Some(
            PV_SIZES
                .iter()
                .enumerate()
                .map(|(i, &s)| {
                    let izk = PV_IZ[i] * kta;
                    let du = 2.0 * p.lmain * p.np * p.imp * r * 100.0 / (s * p.ns * p.vmp);
                    PvCab { s, iz: PV_IZ[i], izk, du, ok: izk >= i_arr && du <= p.max_drop }
                })
                .collect(),
        )
    } else {
        None
    };
    let mi = main.as_ref().map(|m| m.iter().position(|r| r.ok).unwrap_or(m.len() - 1)).unwrap_or(0);
    PvOut { voc_max, vmp_min, vmp_max, isc_str, i_arr, pdc, fuse_needed, fuse, fuse_min, fuse_max, req_i, kta, cab, ci, main, mi }
}

/// Pojistky gG (IEC 60269-1 / ČSN EN 60269-1).
pub mod fuse {
    /// Brány tab. 3: [Imin(10 s), Imax(5 s), Imin(0,1 s), Imax(0,1 s)] pro In ≥ 16 A.
    pub const GATE: [(f64, [f64; 4]); 11] = [
        (16.0, [33.0, 65.0, 85.0, 150.0]),
        (20.0, [42.0, 85.0, 110.0, 200.0]),
        (25.0, [52.0, 110.0, 150.0, 260.0]),
        (32.0, [75.0, 150.0, 200.0, 350.0]),
        (35.0, [87.0, 173.0, 230.0, 400.0]),
        (40.0, [95.0, 190.0, 260.0, 450.0]),
        (50.0, [125.0, 250.0, 350.0, 610.0]),
        (63.0, [160.0, 320.0, 450.0, 820.0]),
        (80.0, [215.0, 425.0, 610.0, 1100.0]),
        (100.0, [290.0, 580.0, 820.0, 1450.0]),
        (125.0, [355.0, 715.0, 1100.0, 1910.0]),
    ];
    /// Smluvní tavný proud I2 = k·In: k = 2,1 (In ≤ 4 A), 1,9 (4 < In < 16 A), 1,6 (In ≥ 16 A).
    pub fn k2(i_n: f64) -> f64 {
        if i_n <= 4.0 {
            2.1
        } else if i_n < 16.0 {
            1.9
        } else {
            1.6
        }
    }
    fn gate(i_n: f64) -> ([f64; 4], bool) {
        match GATE.iter().find(|(k, _)| *k == i_n) {
            Some((_, g)) => (*g, i_n == 35.0),
            None => ([2.1 * i_n, 4.6 * i_n, 5.5 * i_n, 10.0 * i_n], true),
        }
    }
    /// Ia pro požadovaný čas odpojení: 5 s = Imax(5 s); 0,4 s = log-log interpolace mezi Imax(5 s) a Imax(0,1 s).
    pub fn ia(i_n: f64, t: f64) -> (f64, bool) {
        let (g, est) = gate(i_n);
        let v = if t >= 5.0 { g[1] } else { g[1] * (g[3] / g[1]).powf((5.0 / t).ln() / 50f64.ln()) };
        (v, est || t < 5.0)
    }
}
