//! Formuláře dialogu vlastností (záložky a pole) – převod `FORMS` z verze 1.6.

use kj_core::data::Db;
use kj_core::engine::{dc_kind, k_s, k_t, DC_KIND, METHODS};
use kj_core::eval::{rcd_req, AcS};
use kj_core::model::*;
use kj_core::util::{esc, fmt, js_num};

/// Druh pole.
#[derive(Clone, Copy, PartialEq)]
pub enum Ft {
    Txt,
    Num,
    Sel,
    Rad,
    Chk,
}

/// Definice pole formuláře.
pub struct Fd {
    pub k: &'static str,
    pub l: &'static str,
    pub t: Ft,
    pub step: Option<f64>,
    pub min: Option<f64>,
    pub max: Option<f64>,
    pub col: bool,
    pub h: Option<&'static str>,
}
const fn f(k: &'static str, l: &'static str, t: Ft) -> Fd {
    Fd { k, l, t, step: None, min: None, max: None, col: false, h: None }
}
const fn num(k: &'static str, l: &'static str, step: f64, min: Option<f64>, max: Option<f64>) -> Fd {
    Fd { k, l, t: Ft::Num, step: Some(step), min, max, col: false, h: None }
}
const fn hh(mut d: Fd, h: &'static str) -> Fd {
    d.h = Some(h);
    d
}
const fn col(mut d: Fd) -> Fd {
    d.col = true;
    d
}

/// Záložka (kategorie) formuláře.
pub struct Sec {
    pub t: &'static str,
    pub f: &'static [Fd],
}

use Ft::*;

pub const AC: [Sec; 3] = [
    Sec {
        t: "Spotřebič",
        f: &[
            f("name", "Popis spotřebiče", Txt),
            f("loadType", "Druh spotřebiče", Sel),
            f("network", "Připojení", Sel),
            hh(f("phase", "Fáze", Sel), "automaticky = na nejméně zatíženou fázi"),
            f("currentMode", "Určení proudu", Rad),
            num("power", "Příkon P [kW]", 0.1, Some(0.0), None),
            num("ibManual", "Proud Ib [A]", 0.1, Some(0.0), None),
            num("cosphi", "Účiník cos φ", 0.01, Some(0.1), Some(1.0)),
            hh(num("eta", "Účinnost η", 0.01, Some(0.5), Some(1.0)), "P = výkon na hřídeli"),
            f("dcKind", "DC složka reziduálního proudu", Sel),
        ],
    },
    Sec {
        t: "Vedení a prostředí",
        f: &[
            num("length", "Délka vedení L [m]", 1.0, Some(0.0), None),
            f("installMethod", "Způsob uložení", Sel),
            num("temp", "Teplota okolí [°C]", 1.0, None, None),
            f("grouping", "Obvodů vedle sebe", Sel),
            f("humidity", "Vlhkost prostředí", Sel),
            f("cableFamily", "Kabel", Sel),
            num("maxDrop", "Max. úbytek ΔU [%]", 0.1, Some(0.5), None),
            hh(f("upCable", "Kabel o jeden stupeň výš", Chk), "nižší úbytek a oteplení, rezerva pro budoucí zatížení"),
        ],
    },
    Sec {
        t: "Jištění a ochrana",
        f: &[
            col(f("prot", "Jištění vedení", Rad)),
            f("tripChar", "Charakteristika", Sel),
            num("ik", "Zkratový proud Ik [kA]", 0.1, Some(0.0), None),
            hh(num("zs0", "Impedance Zs₀ [Ω]", 0.01, Some(0.0), None), "naměřená na začátku vedení (v rozvaděči)"),
            f("rcdDemand", "Proudový chránič", Sel),
            hh(f("upBreaker", "Jištění o jeden stupeň výš", Chk), "jen pokud stále platí In ≤ Iz,kor (kabel se případně zvětší)"),
        ],
    },
];

pub const DC: [Sec; 3] = [
    Sec {
        t: "Spotřebič",
        f: &[
            f("name", "Popis spotřebiče", Txt),
            f("dcType", "Druh spotřebiče", Sel),
            hh(num("U", "Napětí U [V DC]", 1.0, Some(1.0), None), "spotřebiče se stejným napětím sdílí DC přípojnici"),
            f("currentMode", "Určení proudu", Rad),
            num("power", "Výkon P [W]", 10.0, Some(0.0), None),
            num("ibManual", "Proud I [A]", 0.1, Some(0.0), None),
        ],
    },
    Sec {
        t: "Vedení",
        f: &[
            hh(num("length", "Délka L [m]", 1.0, Some(0.0), None), "jedna cesta (úbytek se počítá pro 2·L)"),
            f("installMethod", "Způsob uložení", Sel),
            num("temp", "Teplota okolí [°C]", 1.0, None, None),
            f("grouping", "Obvodů vedle sebe", Sel),
            f("ins", "Izolace", Rad),
            f("mat", "Materiál", Rad),
            num("maxDrop", "Max. úbytek ΔU [%]", 0.1, Some(0.5), None),
            f("upCable", "Vodič o jeden stupeň výš", Chk),
        ],
    },
    Sec {
        t: "Jištění",
        f: &[
            hh(num("ik", "Zkratový proud [kA]", 0.1, Some(0.0), None), "u baterií i několik kA – viz datasheet zdroje / baterie"),
            f("tripChar", "Charakteristika", Rad),
            hh(f("upBreaker", "Jistič o jeden stupeň výš", Chk), "jen pokud stále platí In ≤ Iz,kor"),
        ],
    },
];

pub const PV: [Sec; 3] = [
    Sec {
        t: "FV panel",
        f: &[
            f("name", "Popis", Txt),
            num("pmax", "Pmax [Wp]", 5.0, Some(1.0), None),
            num("voc", "Voc [V]", 0.01, Some(1.0), None),
            num("isc", "Isc [A]", 0.01, Some(0.1), None),
            num("vmp", "Vmp [V]", 0.01, Some(1.0), None),
            num("imp", "Imp [A]", 0.01, Some(0.1), None),
            num("betaVoc", "Teplotní koef. Voc [%/K]", 0.01, None, Some(0.0)),
            hh(num("irm", "Max. jištění IRM [A]", 1.0, Some(1.0), None), "Maximum series fuse rating z datasheetu"),
            num("umod", "Max. systémové napětí [V]", 50.0, Some(100.0), None),
        ],
    },
    Sec {
        t: "Pole a kabely",
        f: &[
            num("ns", "Panelů ve stringu", 1.0, Some(1.0), None),
            num("np", "Stringů na MPPT", 1.0, Some(1.0), None),
            hh(num("tmin", "Min. teplota [°C]", 1.0, None, None), "ČR obvykle −20 °C"),
            num("tcell", "Max. teplota článku [°C]", 1.0, None, None),
            hh(num("tamb", "Okolí kabelu [°C]", 1.0, None, None), "pod panely až 60–70 °C"),
            hh(num("L", "Stringový kabel [m]", 1.0, Some(0.0), None), "jedna cesta"),
            num("Lmain", "Hlavní DC kabel [m]", 1.0, Some(0.0), None),
            f("grouping", "Souběžných kabelů", Sel),
            num("maxDrop", "Max. úbytek DC [%]", 0.1, Some(0.2), None),
            f("minS", "Min. průřez [mm²]", Rad),
            f("upCable", "Kabely o jeden stupeň výš", Chk),
        ],
    },
    Sec {
        t: "Střídač a AC vývod",
        f: &[
            num("udcMax", "Max. napětí DC [V]", 10.0, None, None),
            num("mpptMin", "MPPT min [V]", 10.0, None, None),
            num("mpptMax", "MPPT max [V]", 10.0, None, None),
            num("idcMax", "Max. proud vstupu [A]", 0.5, None, None),
            num("pac", "AC výkon [kW]", 0.1, None, None),
            f("acNet", "AC připojení", Sel),
            f("phase", "Fáze", Sel),
            num("acLen", "Délka AC kabelu [m]", 1.0, None, None),
            num("ik", "Ik v místě připojení [kA]", 0.1, Some(0.0), None),
            col(f("invIso", "DC svod střídače", Rad)),
        ],
    },
];

pub const PRJ: [Sec; 2] = [
    Sec {
        t: "Projekt",
        f: &[
            f("name", "Název projektu", Txt),
            hh(f("code", "Označení umístění", Txt), "např. +RH, +RG – v souhrnném kusovníku zakázky se předřadí BMK (+RH-F1)"),
            f("note", "Popis", Txt),
            f("category", "Kategorie instalace", Rad),
            f("supply", "Napájecí soustava", Sel),
            f("earth", "Soustava uzemnění", Sel),
            hh(num("ra", "Odpor zemniče RA [Ω]", 1.0, Some(0.0), None), "součet odporu zemniče a ochranného vodiče k neživým částem"),
            hh(num("ik", "Ik v rozvaděči [kA]", 0.1, Some(0.0), None), "výchozí hodnota pro nově vložené spotřebiče"),
            hh(num("zs0", "Zs₀ v rozvaděči [Ω]", 0.01, Some(0.0), None), "výchozí hodnota pro nově vložené spotřebiče"),
            hh(num("beta", "Soudobost β [–]", 0.05, Some(0.1), Some(1.0)), "orientační; pro bytové domy viz ČSN 33 2130 ed. 3"),
        ],
    },
    Sec { t: "Výrobci a jištění", f: &[col(f("prot", "Výchozí jištění", Rad)), f("mfrMode", "Volba výrobce", Rad), f("manufacturer", "Výrobce", Sel)] },
];

pub const WS: [Sec; 1] = [Sec { t: "Zakázka", f: &[f("name", "Název zakázky", Txt), f("customer", "Zákazník / investor", Txt), f("site", "Místo instalace", Txt), f("note", "Poznámka", Txt)] }];

/// Formulář podle druhu dialogu.
pub fn form(kind: &str) -> &'static [Sec] {
    match kind {
        "ac" => &AC,
        "dc" => &DC,
        "pv" => &PV,
        "prj" => &PRJ,
        _ => &WS,
    }
}
pub fn field(kind: &str, k: &str) -> Option<&'static Fd> {
    form(kind).iter().flat_map(|s| s.f.iter()).find(|c| c.k == k)
}

/// Upravovaná data dialogu.
#[derive(Clone)]
pub enum Draft {
    Item(Item),
    Prj(Project),
    Ws(Workspace),
}
impl Draft {
    pub fn get(&self, k: &str) -> Option<FieldVal> {
        match self {
            Draft::Item(i) => i.get(k),
            Draft::Prj(p) => p.get(k),
            Draft::Ws(w) => w.get(k),
        }
    }
    pub fn set(&mut self, k: &str, v: &FieldVal) -> bool {
        match self {
            Draft::Item(i) => i.set(k, v),
            Draft::Prj(p) => p.set(k, v),
            Draft::Ws(w) => w.set(k, v),
        }
    }
    /// `String(s[k])`
    pub fn s(&self, k: &str) -> String {
        match self.get(k) {
            Some(FieldVal::Str(s)) => s,
            Some(FieldVal::Num(x)) => js_num(x),
            Some(FieldVal::Bool(b)) => b.to_string(),
            None => String::new(),
        }
    }
    pub fn n(&self, k: &str) -> f64 {
        match self.get(k) {
            Some(FieldVal::Num(x)) => x,
            _ => f64::NAN,
        }
    }
    pub fn b(&self, k: &str) -> bool {
        matches!(self.get(k), Some(FieldVal::Bool(true)))
    }
    pub fn item(&self) -> Option<&Item> {
        match self {
            Draft::Item(i) => Some(i),
            _ => None,
        }
    }
}

/// Kontext formuláře: databáze a aktivní projekt.
pub struct Cx<'a> {
    pub db: &'a Db,
    pub prj: &'a Project,
}

type Opts = Vec<(String, String)>;
fn o(v: &[(&str, &str)]) -> Opts {
    v.iter().map(|(a, b)| (a.to_string(), b.to_string())).collect()
}
fn ph_opts() -> Opts {
    o(&[("auto", "Automaticky (vyvážení fází)"), ("L1", "L1"), ("L2", "L2"), ("L3", "L3")])
}
fn nets_allowed(cx: &Cx) -> Opts {
    supply_allowed(&cx.prj.supply).iter().map(|k| (k.to_string(), net(k).label.to_string())).collect()
}
fn grp() -> Opts {
    (1..=9).map(|n| (n.to_string(), n.to_string())).collect()
}
fn meth() -> Opts {
    o(&METHODS)
}

/// Volby pole (`c.o(s)`).
pub fn opts(kind: &str, k: &str, s: &Draft, cx: &Cx) -> Opts {
    match (kind, k) {
        ("ac", "loadType") => LOAD.iter().filter(|v| v.cats.contains(&cx.prj.category.as_str()) || v.key == s.s("loadType")).map(|v| (v.key.to_string(), v.label.to_string())).collect(),
        ("ac", "network") | ("pv", "acNet") => nets_allowed(cx),
        ("ac", "phase") | ("pv", "phase") => ph_opts(),
        ("ac", "currentMode") => o(&[("calc", "Z příkonu"), ("manual", "Ručně Ib")]),
        ("dc", "currentMode") => o(&[("calc", "Z výkonu"), ("manual", "Ručně I")]),
        ("ac", "dcKind") => {
            let mut v = o(&[("auto", "Automaticky podle druhu")]);
            v.extend(DC_KIND.iter().map(|d| (d.key.to_string(), d.label.to_string())));
            v
        }
        (_, "installMethod") => meth(),
        (_, "grouping") => grp(),
        ("ac", "humidity") => HUM.iter().map(|h| (h.key.to_string(), h.label.to_string())).collect(),
        ("ac", "cableFamily") => FAM.iter().map(|h| (h.key.to_string(), h.label.to_string())).collect(),
        (_, "prot") => o(&PROT),
        ("ac", "tripChar") => load(&s.s("loadType")).chars.iter().map(|c| (c.to_string(), c.to_string())).collect(),
        ("ac", "rcdDemand") => {
            if cx.prj.earth == "TN-C" {
                o(&[("no", "Dle norem (v TN-C nelze RCD)")])
            } else {
                let mut v = o(&[("no", "Dle norem"), ("30mA", "RCD 30 mA")]);
                if s.s("prot") == "mcb" && net(&s.s("network")).ph == 1 {
                    v.push(("rcbo".into(), "RCBO".into()));
                }
                v
            }
        }
        ("dc", "dcType") => DCT.iter().map(|d| (d.key.to_string(), d.label.to_string())).collect(),
        ("dc", "ins") => o(&[("PVC", "PVC 70 °C"), ("XLPE", "XLPE 90 °C")]),
        ("dc", "mat") => o(&[("Cu", "Cu"), ("Al", "Al")]),
        ("dc", "tripChar") => o(&[("C", "C"), ("B", "B")]),
        ("pv", "minS") => o(&[("2.5", "2,5"), ("4", "4"), ("6", "6")]),
        ("pv", "invIso") => o(&[("iso", "Nedodává hladký DC → RCD typ A"), ("noiso", "Může dodávat hladký DC → RCD typ B"), ("none", "RCD nevyžadován (dle výrobce)")]),
        ("prj", "category") => o(&[("domestic", "Domovní"), ("industrial", "Průmyslová")]),
        ("prj", "supply") => NET.iter().map(|n| (n.key.to_string(), n.label.to_string())).collect(),
        ("prj", "earth") => EARTH.iter().map(|n| (n.key.to_string(), n.label.to_string())).collect(),
        ("prj", "mfrMode") => o(&[("auto", "Automaticky (nejlevnější vyhovující)"), ("fixed", "Jen zvolený")]),
        ("prj", "manufacturer") => {
            let mut v: Vec<String> = Vec::new();
            for m in cx.db.mfrs.iter().cloned().chain(cx.db.mfrs_for("fuseD")).chain(cx.db.mfrs_for("fuseC")) {
                if !v.contains(&m) {
                    v.push(m);
                }
            }
            v.into_iter().map(|m| (m.clone(), m)).collect()
        }
        _ => vec![],
    }
}

/// Zobrazit pole? (`c.show(s)`)
pub fn show(kind: &str, k: &str, s: &Draft, cx: &Cx) -> bool {
    let sup3 = net(&cx.prj.supply).ph == 3;
    match (kind, k) {
        ("ac", "phase") => net(&s.s("network")).ph == 1 && sup3,
        ("pv", "phase") => net(&s.s("acNet")).ph == 1 && sup3,
        ("ac" | "dc", "power") => s.s("currentMode") == "calc",
        ("ac" | "dc", "ibManual") => s.s("currentMode") == "manual",
        ("ac", "eta") => load(&s.s("loadType")).motor && s.s("currentMode") == "calc",
        ("ac", "tripChar") => s.s("prot") == "mcb",
        ("ac", "zs0") => net(&s.s("network")).pe && cx.prj.earth != "TT",
        ("pv", "Lmain") => s.n("np") > 1.0,
        ("prj", "ra") => s.s("earth") == "TT",
        ("prj", "zs0") => s.s("earth") != "TT",
        _ => true,
    }
}

/// Pole zakázáno? (`c.dis(s)`)
pub fn dis(kind: &str, k: &str, s: &Draft) -> bool {
    kind == "prj" && k == "manufacturer" && s.s("mfrMode") != "fixed"
}

/// Nápověda pole (`c.hf(s)` nebo `c.h`).
pub fn help(kind: &str, c: &Fd, s: &Draft, cx: &Cx) -> Option<String> {
    let dyn_h = match (kind, c.k) {
        ("ac", "installMethod") => Some(format!("{} zatížené vodiče", net(&s.s("network")).ld)),
        ("ac", "temp") => {
            let m = s.s("installMethod");
            Some(format!("kθ = {} ({})", fmt(k_t(fam(&s.s("cableFamily")).ins, &m, s.n("temp")), 2), if m == "D1" { "zemina, ref. 20 °C" } else { "vzduch, ref. 30 °C" }))
        }
        ("ac", "grouping") => Some(format!("kS = {}", fmt(k_s(&s.s("installMethod"), s.n("grouping")), 2))),
        ("ac", "humidity") => Some(hum(&s.s("humidity")).ip.to_string()),
        ("ac", "rcdDemand") => {
            let it = s.item()?;
            let r = rcd_req(&AcS::of(cx.db, cx.prj, it));
            Some(if r.must { format!("Vynuceno: {} → typ {}", r.why.join(", "), r.t) } else { format!("Typ při použití: {}", r.t) })
        }
        ("prj", "category") => Some(
            if s.s("category") == "domestic" { "RCD 30 mA pro zásuvky a svítidla (411.3.3, 411.3.4), jističe min. 6 kA." } else { "Motory, charakteristika D, vypínací schopnost min. 10 kA." }
                .to_string(),
        ),
        ("prj", "earth") => Some(
            match s.s("earth").as_str() {
                "TN-C-S" => "Nejčastější v ČR: PEN z distribuční sítě rozdělen v hlavním rozvaděči, za ním TN-S.",
                "TN-S" => "Samostatný PE i N od zdroje (vlastní trafostanice).",
                "TN-C" => "PEN jen pevně uložený a min. 10 mm² Cu (ČSN 33 2000-5-54, 543.4); RCD nelze použít (411.4.5).",
                "TT" => "Odpojení zajišťují RCD: RA·IΔn ≤ 50 V (411.5.3).",
                "IT" => "Hlídač izolace povinný (411.6.3); při 2. poruše Zs ≤ U/(2·Ia), resp. U0/(2·Ia) s N (411.6.4).",
                _ => "",
            }
            .to_string(),
        ),
        _ => None,
    };
    let _ = dc_kind;
    dyn_h.or_else(|| c.h.map(|h| h.to_string())).filter(|h| !h.is_empty())
}

/// HTML jednoho pole (`fieldHtml`).
pub fn field_html(kind: &str, c: &Fd, s: &Draft, cx: &Cx) -> String {
    if !show(kind, c.k, s, cx) {
        return String::new();
    }
    let id = format!("d_{}", c.k);
    let help = help(kind, c, s, cx);
    let dis = if dis(kind, c.k, s) { " disabled" } else { "" };
    let small = |h: &Option<String>| h.as_ref().map(|h| format!("<small>{}</small>", esc(h))).unwrap_or_default();
    if c.t == Chk {
        return format!(
            "<div class=\"pgr w\"><label class=\"chkr\"><input type=\"checkbox\" data-k=\"{}\"{}><span>{}{}</span></label></div>",
            c.k,
            if s.b(c.k) { " checked" } else { "" },
            esc(c.l),
            small(&help)
        );
    }
    let cur = s.s(c.k);
    let el = match c.t {
        Rad => format!(
            "<div class=\"rad\" role=\"radiogroup\" aria-label=\"{}\"{}>{}</div>",
            esc(c.l),
            if c.col { " style=\"flex-direction:column;padding:3px 8px\"" } else { "" },
            opts(kind, c.k, s, cx)
                .iter()
                .map(|(v, t)| format!("<label><input type=\"radio\" name=\"{id}\" data-k=\"{}\" value=\"{}\"{}>{}</label>", c.k, esc(v), if *v == cur { " checked" } else { "" }, esc(t)))
                .collect::<String>()
        ),
        Sel => format!(
            "<select id=\"{id}\" data-k=\"{}\"{dis}>{}</select>",
            c.k,
            opts(kind, c.k, s, cx).iter().map(|(v, t)| format!("<option value=\"{}\"{}>{}</option>", esc(v), if *v == cur { " selected" } else { "" }, esc(t))).collect::<String>()
        ),
        Txt => format!("<input type=\"text\" id=\"{id}\" data-k=\"{}\" maxlength=\"80\" value=\"{}\">", c.k, esc(&cur)),
        _ => {
            let a = |n: &str, v: Option<f64>| v.map(|v| format!(" {n}=\"{}\"", js_num(v))).unwrap_or_default();
            format!("<input type=\"number\" inputmode=\"decimal\" id=\"{id}\" data-k=\"{}\" value=\"{}\"{}{}{}{dis}>", c.k, esc(&cur), a("step", c.step), a("min", c.min), a("max", c.max))
        }
    };
    let lab = if c.t == Rad { format!("<span class=\"lab\">{}</span>", esc(c.l)) } else { format!("<label for=\"{id}\">{}</label>", esc(c.l)) };
    format!("<div class=\"pgr{}{}\">{lab}{el}{}</div>", if c.col { " w" } else { "" }, if dis.is_empty() { "" } else { " dis" }, small(&help))
}

/// Podpis zobrazených polí (rozhoduje, zda je nutné dialog překreslit).
pub fn shown_sig(kind: &str, secs: &[usize], s: &Draft, cx: &Cx) -> String {
    secs.iter().map(|&i| form(kind)[i].f.iter().filter(|c| show(kind, c.k, s, cx)).map(|c| c.k).collect::<Vec<_>>().join(",")).collect::<Vec<_>>().join("|")
}
