//! Vyhodnocení spotřebičů: návrh jištění, chrániče a kabelu, kontroly podle norem, doporučení,
//! kusovník. Port `evalAc` / `evalDc` / `evalPv` z verze 1.6 včetně textů (HTML fragmenty pro panel výsledků).

use crate::data::{sum_pr, Cable, Db, Dev, Pr, St};
use crate::engine::{self as E, Cond, CondOpts, CondRow, Ph, Picked, PvCab, PvIn, PvOut};
use crate::model::*;
use crate::util::{cmp_cs, cmp_f, czk, esc, fmt, fmto, js_num, sz};

// ---------------------------------------------------------------- HTML pomocníci

/// Stav ceny jako štítek.
pub fn tag(st: St) -> &'static str {
    match st {
        St::Verified => "<span class=\"tag ok\">ověřená cena</span>",
        St::Yours => "<span class=\"tag\">vaše cena</span>",
        St::Estimate => "<span class=\"tag warn\">odhad</span>",
        St::Missing => "<span class=\"tag nil\">cena chybí</span>",
    }
}
/// Odkaz na zdroj ceny.
pub fn src_link(p: &Pr) -> String {
    match &p.src {
        Some(s) => format!(
            "<a href=\"{}\" target=\"_blank\" rel=\"noopener\">{}</a>{}",
            esc(&s.url),
            esc(&s.src),
            p.basis.as_ref().map(|b| format!(" <span class=\"faint\">(dle {})</span>", esc(b))).unwrap_or_default()
        ),
        None => "<span class=\"faint\">—</span>".into(),
    }
}

/// `encodeURIComponent`.
pub fn enc_uri(s: &str) -> String {
    let mut o = String::new();
    for b in s.bytes() {
        if b.is_ascii_alphanumeric() || b"-_.!~*'()".contains(&b) {
            o.push(b as char);
        } else {
            o.push_str(&format!("%{b:02X}"));
        }
    }
    o
}

/// Odkaz na datasheet.
#[derive(Clone, Debug, PartialEq)]
pub struct DsLink {
    pub l: String,
    pub u: String,
    pub schrack: bool,
}
/// Podklad pro odkazy na datasheety (přístroj nebo kabel).
pub enum DsOf<'a> {
    Dev(&'a Dev),
    Fam(&'a str),
}
pub fn ds_links(it: &DsOf) -> Vec<DsLink> {
    let l = |l: &str, u: String| DsLink { l: l.into(), u, schrack: false };
    match it {
        DsOf::Fam(f) => {
            if *f == "OLFLEX" {
                vec![l("LAPP ÖLFLEX CLASSIC 100", "https://www.lapp.com/cs/cz/oelflex-classic-100-450/750-v/p/0010087".into())]
            } else {
                vec![]
            }
        }
        DsOf::Dev(d) => {
            let c = enc_uri(&d.code);
            if d.m == "OEZ" && !d.doc.is_empty() {
                return vec![l(
                    if d.kind == "OPVP" {
                        "Katalog OEZ OPVP"
                    } else if !d.cls.is_empty() {
                        "Tabulky OEZ Varius"
                    } else {
                        "Katalogový list OEZ"
                    },
                    d.doc.clone(),
                )];
            }
            match d.m.as_str() {
                "Siemens" => vec![
                    l("Datasheet Siemens (PDF)", format!("https://tableeditor.cicservice.siemens.com/teddatasheet/?format=PDF&mlfbs={c}&language=cs&caller=documentservice")),
                    l("SiePortal", format!("https://sieportal.siemens.com/cs-cz/products-services/detail/{c}")),
                ],
                "Eaton" => match d.eaton.as_ref().filter(|e| !e.is_empty()) {
                    Some(e) => vec![l(&format!("Eaton {e}"), format!("https://www.eaton.com/cz/cs-cz/skuPage.{e}.html"))],
                    None => vec![l("Vyhledat na eaton.com", format!("https://www.eaton.com/cz/cs-cz/site-search.html.searchTerm${c}.tabs$all.html"))],
                },
                "Schrack Technik" => {
                    vec![DsLink { l: "Datasheet Schrack".into(), u: d.doc.clone(), schrack: true }, l("Datový list řady BM6", "https://image.schrackcdn.com/datenblaetter/h_bm61xxxx--_de.pdf".into())]
                }
                _ => vec![],
            }
        }
    }
}
pub const IC_DOC: &str = "<svg viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\"><path d=\"M14 3H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9z\"/><path d=\"M14 3v6h6M8 13h8M8 17h5\"/></svg>";
pub fn ds_html(its: &[DsOf]) -> String {
    let l: Vec<DsLink> = its.iter().flat_map(ds_links).collect();
    if l.is_empty() {
        return String::new();
    }
    let b: String = l.iter().map(|x| format!("<button class=\"lbtn\" data-ds=\"{}\" data-schrack=\"{}\">{}{}</button>", esc(&x.u), if x.schrack { "1" } else { "" }, IC_DOC, esc(&x.l))).collect();
    format!("<div class=\"links\">{b}</div>")
}

pub fn kv(k: &str, v: &str, sub: &str, hl: bool) -> String {
    format!("<div class=\"k\">{}</div><div class=\"v{}\">{}{}</div>", esc(k), if hl { " hl" } else { "" }, v, if sub.is_empty() { String::new() } else { format!(" <small>{}</small>", esc(sub)) })
}
pub fn meter(lab: &str, val: f64, max: f64, txt: &str) -> String {
    let p = (val / max).min(1.25);
    let p = if (val / max).is_nan() { f64::NAN } else { p };
    let cls = if p > 1.0 {
        "bad"
    } else if p > 0.9 {
        "warn"
    } else {
        ""
    };
    let w = if p.is_nan() { f64::NAN } else { p.min(1.0) * 100.0 };
    format!(
        "<div class=\"meter {cls}\"><div class=\"row\"><span>{}</span><b class=\"num\">{txt}</b></div><div class=\"trk\"><div class=\"fill\" style=\"width:{}%\"></div></div></div>",
        esc(lab),
        js_num(w)
    )
}

/// Hlášení kontroly.
#[derive(Clone, Debug, PartialEq)]
pub struct Msg {
    pub cls: &'static str,
    pub t: String,
    pub p: String,
    pub std: String,
}
pub fn msg(cls: &'static str, t: impl Into<String>, p: impl Into<String>, std: impl Into<String>) -> Msg {
    Msg { cls, t: t.into(), p: p.into(), std: std.into() }
}
pub fn msg_icon(cls: &str) -> &'static str {
    match cls {
        "ok" => "✓",
        "bad" => "✕",
        "warn" => "!",
        "info" => "i",
        _ => "",
    }
}
pub fn msg_rows(l: &[Msg]) -> String {
    l.iter()
        .map(|m| {
            format!("<tr><td class=\"ic\"><span class=\"mi {}\">{}</span></td><td><b>{}</b></td><td>{}</td><td class=\"std\">{}</td></tr>", m.cls, msg_icon(m.cls), esc(&m.t), esc(&m.p), esc(&m.std))
        })
        .collect()
}
pub fn verdict_tag(ok: bool) -> &'static str {
    if ok {
        "<span class=\"tag ok\">vyhovuje</span>"
    } else {
        "<span class=\"tag bad\">nevyhovuje</span>"
    }
}
/// Seznam voleb pro ruční výběr: (skupina, [(hodnota, text)]).
pub type OptGroups = Vec<(String, Vec<(String, String)>)>;
pub fn opt_list(sel: &str, groups: &OptGroups, auto_label: &str, extra: &str) -> String {
    let mut o = format!("<option value=\"\">{}</option>{}", esc(auto_label), extra);
    for (g, items) in groups {
        o += &format!("<optgroup label=\"{}\">", esc(g));
        for (v, t) in items {
            o += &format!("<option value=\"{}\"{}>{}</option>", esc(v), if v == sel { " selected" } else { "" }, esc(t));
        }
        o += "</optgroup>";
    }
    o
}
pub const AUTO_LABEL: &str = "Automaticky (doporučeno)";
pub fn group_by<T>(arr: &[T], key: impl Fn(&T) -> String, lab: impl Fn(&T) -> (String, String)) -> OptGroups {
    let mut m: OptGroups = Vec::new();
    for x in arr {
        let k = key(x);
        match m.iter_mut().find(|g| g.0 == k) {
            Some(g) => g.1.push(lab(x)),
            None => m.push((k, vec![lab(x)])),
        }
    }
    m
}
/// Ruční volba přístroje v bloku doporučení.
pub struct Ov {
    pub key: String,
    pub val: String,
    pub opts: String,
}
pub fn dev_block(bmk: &str, fn_: &str, rows: &[(String, String)], ov: Option<&Ov>, its: &[DsOf], extra: &str, pr: Option<&Pr>) -> String {
    let rows_h: String = rows.iter().map(|(k, v)| kv(k, v, "", false)).collect();
    format!(
        "<div class=\"dev\"><div class=\"dh\"><span class=\"bmk\">{}</span><span>{}</span><span class=\"sp\"></span>{}</div>\n  <div class=\"pg\">{}{}</div>\n  {}\n  {}{}</div>",
        esc(bmk),
        esc(fn_),
        pr.map(|p| tag(p.st)).unwrap_or(""),
        rows_h,
        pr.map(|p| kv("Cena s DPH", &czk(p.vat), "", false)).unwrap_or_default(),
        ov.map(|o| format!(
            "<label class=\"ov{}\"><span>{}</span><select data-ov=\"{}\" aria-label=\"Ruční volba {}\">{}</select></label>",
            if o.val.is_empty() { "" } else { " on" },
            if o.val.is_empty() { "Volba" } else { "Ruční volba" },
            o.key,
            esc(fn_),
            o.opts
        ))
        .unwrap_or_default(),
        ds_html(its),
        extra
    )
}
fn row(k: &str, v: impl Into<String>) -> (String, String) {
    (k.to_string(), v.into())
}

/// Tabulka „vodič dle norem“.
pub fn norm_table(base: &CondOpts, fuse_note: &str, fmt_str: &str, cat: &str, up_on: bool) -> String {
    let mut rows = String::new();
    for t in E::norm_types(fmt_str, cat) {
        let h05 = t.typ.starts_with("H05VV-F");
        if h05 && base.in_ > 16.0 {
            continue;
        }
        let c = E::conductor(&CondOpts { ins: t.ins.into(), mat: t.mat.into(), ..base.clone() });
        let (p, u) = (E::pick(&c, false), E::pick(&c, true));
        let Some(p) = p else {
            rows += &format!(
                "<tr><td>{}</td><td>{}/{}</td><td colspan=\"4\"><span class=\"tag bad\">nevyhovuje v rozsahu do 120 mm²</span></td><td>{}</td></tr>",
                esc(&t.typ.replacen('S', "?", 1)),
                t.mat,
                t.ins,
                esc(t.std)
            );
            continue;
        };
        if h05 && p.row.s > 2.5 {
            continue;
        }
        let up = match &u {
            Some(u) if u.up => format!("{}{} mm²{} · {} %", if up_on { "<b>" } else { "" }, sz(u.row.s), if up_on { "</b>" } else { "" }, fmt(u.row.du, 2)),
            _ => "—".into(),
        };
        rows += &format!(
            "<tr><td class=\"c\">{}</td><td>{} / {}</td><td class=\"r num\"><b>{} mm²</b></td><td class=\"r num\">{} A</td><td class=\"r num\">{} %</td><td class=\"r num\">{}</td><td>{} · <span class=\"faint\">{} · {}</span></td></tr>",
            esc(&t.typ.replacen('S', &sz(p.row.s), 1)),
            t.mat,
            t.ins,
            sz(p.row.s),
            fmt(p.row.izk, 1),
            fmt(p.row.du, 2),
            up,
            esc(t.cls),
            esc(t.std),
            esc(&t.use_)
        );
    }
    format!(
        "<table class=\"grid ntable\"><thead><tr><th>Typ vodiče</th><th>Materiál / izolace</th><th class=\"r\">Min. průřez</th><th class=\"r\">Iz,kor</th><th class=\"r\">ΔU</th><th class=\"r\">+1 stupeň</th><th>Třída vodiče · norma · použití</th></tr></thead><tbody>{rows}</tbody></table>\n  <p class=\"note\">Iz dle ČSN 33 2000-5-52 ed. 2 příl. B (IEC 60364-5-52), uložení {}, {} zatížené vodiče, kθ a kS dle tab. B.52.14–B.52.19{}. Hliník: Iz orientačně {} % hodnoty Cu, min. 16 mm² – ověřte v tab. B.52 pro Al. Třída vodičů dle ČSN EN 60228.</p>",
        esc(&base.method),
        base.loaded,
        if fuse_note.is_empty() { String::new() } else { format!("; {fuse_note}") },
        fmt(E::AL_FACTOR * 100.0, 0)
    )
}

// ---------------------------------------------------------------- nastavení AC obvodu

/// Typ RCD → pořadí (AC < A < F < B).
pub fn tr(t: &str) -> Option<i32> {
    match t {
        "AC" => Some(0),
        "A" => Some(1),
        "F" => Some(2),
        "B" => Some(3),
        _ => None,
    }
}
fn tr_ge(a: &str, b: &str) -> bool {
    matches!((tr(a), tr(b)), (Some(x), Some(y)) if x >= y)
}

/// Nastavení AC obvodu se zohledněním projektu (`acS`).
#[derive(Clone, Debug)]
pub struct AcS {
    pub i: Item,
    pub earth: String,
    pub ra: f64,
    pub category: String,
    pub mfr_mode: String,
    pub manufacturer: String,
}
impl AcS {
    pub fn of(db: &Db, p: &Project, it: &Item) -> AcS {
        AcS { i: it.clone(), earth: p.earth.clone(), ra: p.ra, category: p.category.clone(), mfr_mode: p.mfr_mode.clone(), manufacturer: db.fix_mfr(&p.manufacturer, &it.prot) }
    }
    pub fn n(&self) -> Net {
        net_for(&self.i.network, &self.earth, &self.earth)
    }
    pub fn l(&self) -> &'static LoadDef {
        load(&self.i.load_type)
    }
}

/// Pojistkový spodek / odpínač.
#[derive(Clone, Debug)]
pub struct Holder {
    pub generic: bool,
    pub d: Dev,
    pub q: f64,
    pub pr: Pr,
    pub note: String,
}
/// Nadproudová ochrana (jistič nebo pojistky).
#[derive(Clone, Debug)]
pub struct Prot {
    pub d: Dev,
    pub fuse: bool,
    pub out: bool,
    pub pr: Pr,
    pub pool: Vec<Dev>,
    pub next_in: Option<f64>,
    pub holder: Option<Holder>,
    pub q: f64,
    pub manual: bool,
    pub base_in: Option<f64>,
}
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum RcK {
    None,
    Missing,
    Rccb,
    Rcbo,
}
/// Proudový chránič (RCCB/RCBO) nebo jeho absence.
#[derive(Clone, Debug)]
pub struct Rc {
    pub kind: RcK,
    pub d: Dev,
    pub pr: Pr,
    pub replaces: bool,
    pub note: String,
    pub manual: bool,
}
impl Rc {
    fn none(note: &str) -> Rc {
        Rc { kind: RcK::None, d: Dev::default(), pr: Pr::none(), replaces: false, note: note.into(), manual: false }
    }
    fn of(d: &Dev, pr: Pr) -> Rc {
        Rc { kind: if d.kind == "RCBO" { RcK::Rcbo } else { RcK::Rccb }, d: d.clone(), pr, replaces: false, note: String::new(), manual: false }
    }
    pub fn kind_str(&self) -> &str {
        match self.kind {
            RcK::None => "none",
            RcK::Missing => "missing",
            _ => &self.d.kind,
        }
    }
}
/// Zvolený kabel.
#[derive(Clone, Debug)]
pub struct Cab {
    pub r: CondRow,
    pub up: bool,
    pub base: CondRow,
    pub manual: bool,
    pub name: String,
    pub fam: String,
    pub fmt: String,
    pub art: String,
    pub pr: Pr,
}
/// Požadavek na proudový chránič.
#[derive(Clone, Debug)]
pub struct Req {
    pub mode: String,
    pub why: Vec<String>,
    pub t: &'static str,
    pub must: bool,
    pub dk: String,
    pub forbid: bool,
    pub earth: String,
}
/// Návrh AC obvodu pro jednoho výrobce.
#[derive(Clone, Debug)]
pub struct AcR {
    pub m: String,
    pub br: Prot,
    pub rc: Rc,
    pub cab: Cab,
    pub icn: f64,
    pub d: Option<bool>,
    pub tt_ok: bool,
    pub pass: bool,
    pub total: Option<f64>,
    pub pst: St,
    pub up_b: bool,
    pub c: Cond,
    pub ground: bool,
    pub ia: f64,
    pub ia_t: f64,
    pub ia_est: bool,
    pub in_: f64,
    pub ieff: f64,
    pub has_r: bool,
    pub type_ok: bool,
    pub manual: bool,
    /// charakteristika jistícího přístroje (jistič nebo RCBO)
    pub pch: String,
}

fn holder_for(db: &Db, f: &Dev, n: &Net) -> Option<Holder> {
    if f.sys == "C" {
        let want = if n.ph == 1 {
            if n.n {
                "1N"
            } else {
                "1"
            }
        } else if n.n {
            "3N"
        } else {
            "3"
        };
        let ser = f.s.replacen("PV", "OPVP", 1);
        let alt = if n.ph == 1 { "1" } else { "3" };
        let h = db.fuse_holder.iter().find(|x| x.s == ser && x.p == want).or_else(|| db.fuse_holder.iter().find(|x| x.s == ser && x.p == alt))?;
        return Some(Holder { generic: false, d: h.clone(), q: 1.0, pr: db.holder_price(h), note: String::new() });
    }
    Some(Holder {
        generic: true,
        d: Dev { m: f.m.clone(), s: f.s.clone(), code: format!("spodek {}", f.size), ord: String::new(), p: if n.ph == 1 { "1".into() } else { "3".into() }, ..Dev::default() },
        q: n.ph as f64,
        pr: Pr::none(),
        note: "pojistkový spodek, kroužek, kalibrační vložka a hlavice".into(),
    })
}

/// Kandidáti pro ruční volbu jištění.
pub fn prot_cands(db: &Db, s: &AcS) -> Vec<Dev> {
    let n = s.n();
    let l = s.l();
    if s.i.prot == "mcb" {
        let mut v: Vec<Dev> = db.mcb.iter().filter(|x| !x.is_dc() && x.p == n.p && l.chars.contains(&x.ch.as_str())).cloned().collect();
        v.sort_by(|a, b| cmp_cs(&a.m, &b.m).then(cmp_cs(&a.ch, &b.ch)).then(cmp_f(a.in_, b.in_)).then(cmp_f(a.icn, b.icn)));
        return v;
    }
    let sys = if s.i.prot == "fuseD" { "D" } else { "C" };
    let mut v: Vec<Dev> = db.fuse.iter().filter(|x| x.sys == sys).cloned().collect();
    v.sort_by(|a, b| cmp_cs(&a.m, &b.m).then(cmp_cs(&a.s, &b.s)).then(cmp_f(a.in_, b.in_)));
    v
}
fn as_prot(db: &Db, s: &AcS, x: &Dev) -> Prot {
    let n = s.n();
    if s.i.prot == "mcb" {
        return Prot { d: x.clone(), fuse: false, out: false, pr: db.mcb_price(x), pool: vec![x.clone()], next_in: None, holder: None, q: 1.0, manual: false, base_in: None };
    }
    Prot { d: x.clone(), fuse: true, out: false, pr: db.fuse_price(x), pool: vec![x.clone()], next_in: None, holder: holder_for(db, x, &n), q: n.ph as f64, manual: false, base_in: None }
}
fn uniq_in(v: &[Dev]) -> Vec<f64> {
    let mut o: Vec<f64> = Vec::new();
    for x in v {
        if !o.contains(&x.in_) {
            o.push(x.in_);
        }
    }
    o
}
fn pick_prot(db: &Db, s: &AcS, m: &str, ib: f64) -> Option<Prot> {
    let n = s.n();
    let l = s.l();
    let ist = ist_of(l);
    if s.i.prot == "mcb" {
        let min_icn = s.i.ik.max(if s.category == "industrial" { 10.0 } else { 6.0 });
        let c: Vec<&Dev> = db.mcb.iter().filter(|x| x.m == m && !x.is_dc() && x.ch == s.i.trip_char && x.p == n.p).collect();
        if c.is_empty() {
            return None;
        }
        let mut need = ib;
        if ist != 0.0 {
            need = ib.max(ist * ib / E::maglo(&s.i.trip_char) + 1e-9);
        }
        let ok: Vec<&Dev> = c.iter().copied().filter(|x| x.icn >= min_icn).collect();
        let mut pool: Vec<&Dev> = if !ok.is_empty() {
            ok
        } else {
            let mx = c.iter().map(|y| y.icn).fold(f64::NEG_INFINITY, f64::max);
            c.iter().copied().filter(|x| x.icn == mx).collect()
        };
        let price = |x: &Dev| db.mcb_price(x).vat.unwrap_or(1e9);
        let mut sorted: Vec<&Dev> = pool.iter().copied().filter(|x| x.in_ >= need).collect();
        sorted.sort_by(|a, b| cmp_f(a.in_, b.in_).then(cmp_f(price(a), price(b))));
        if sorted.is_empty() {
            pool.sort_by(|a, b| cmp_f(b.in_, a.in_));
            let b = pool[0];
            return Some(Prot { d: b.clone(), fuse: false, out: true, pr: db.mcb_price(b), pool: vec![], next_in: None, holder: None, q: 1.0, manual: false, base_in: None });
        }
        let sorted: Vec<Dev> = sorted.into_iter().cloned().collect();
        let next_in = uniq_in(&sorted).get(1).copied();
        return Some(Prot { d: sorted[0].clone(), fuse: false, out: false, pr: db.mcb_price(&sorted[0]), next_in, pool: sorted, holder: None, q: 1.0, manual: false, base_in: None });
    }
    let sys = if s.i.prot == "fuseD" { "D" } else { "C" };
    const RANK: [&str; 7] = ["PV10", "PV14", "PV22", "NEOZED D01", "NEOZED D02", "DIAZED DII", "DIAZED DIII"];
    let rank = |x: &Dev| RANK.iter().position(|r| *r == x.s).map(|i| i as i32).unwrap_or(-1);
    let mut list: Vec<&Dev> = db.fuse.iter().filter(|x| x.m == m && x.sys == sys).collect();
    if list.is_empty() {
        return None;
    }
    let need = if ist != 0.0 { 2.0 * ib } else { ib };
    let mut sorted: Vec<&Dev> = list.iter().copied().filter(|x| x.in_ >= need && x.icn >= s.i.ik && (sys == "D" || holder_for(db, x, &n).is_some())).collect();
    sorted.sort_by(|a, b| cmp_f(a.in_, b.in_).then(rank(a).cmp(&rank(b))));
    if sorted.is_empty() {
        list.sort_by(|a, b| cmp_f(b.in_, a.in_));
        let mut p = as_prot(db, s, list[0]);
        p.out = true;
        p.pool = vec![];
        return Some(p);
    }
    let sorted: Vec<Dev> = sorted.into_iter().cloned().collect();
    let mut p = as_prot(db, s, &sorted[0]);
    p.next_in = uniq_in(&sorted).get(1).copied();
    p.pool = sorted;
    Some(p)
}
/// Vypínací proud pro samočinné odpojení: (Ia, t, odhad).
fn prot_ia(fuse: bool, ch: &str, i_n: f64) -> (f64, f64, bool) {
    if !fuse {
        return (E::mag(ch) * i_n, 0.1, false);
    }
    let t = if i_n <= 32.0 { 0.4 } else { 5.0 };
    let (ia, est) = E::fuse::ia(i_n, t);
    (ia, t, est)
}
fn prot_ieff(fuse: bool, i_n: f64) -> f64 {
    if fuse {
        i_n * E::fuse::k2(i_n) / 1.45
    } else {
        i_n
    }
}

/// Požadavek na proudový chránič (`rcdReq`).
pub fn rcd_req(s: &AcS) -> Req {
    let l = s.l();
    let mut why: Vec<String> = Vec::new();
    if l.rcd == "all" {
        why.push("zásuvky / EV do 32 A (411.3.3)".into());
    }
    if l.rcd == "dom" && s.category == "domestic" {
        why.push("svítidla v domácnosti (411.3.4)".into());
    }
    if hum(&s.i.humidity).rcd {
        why.push("zvýšená vlhkost / koupelna".into());
    }
    let n = s.n();
    let ea = n.earth.clone();
    if ea == "TT" {
        why.push("soustava TT – samočinné odpojení zajišťuje RCD (411.5)".into());
    }
    let mut mode = s.i.rcd_demand.clone();
    if !why.is_empty() && mode == "no" {
        mode = "30mA".into();
    }
    let forbid = ea == "TN-C";
    if forbid {
        mode = "no".into();
    }
    if mode == "rcbo" && s.i.prot != "mcb" {
        mode = "30mA".into();
    }
    let dk = if s.i.dc_kind == "auto" { l.dc_k.to_string() } else { s.i.dc_kind.clone() };
    let mut t = E::dc_kind(&dk).rcd;
    if t == "A+RDC-DD" {
        t = "A";
    }
    if t == "B" && n.ph == 1 && dk != "smooth" {
        t = "F";
    }
    let must = !why.is_empty();
    Req { mode, why, t, must, dk, forbid, earth: ea }
}
/// Kandidáti pro ruční volbu chrániče.
pub fn rcd_cands(db: &Db, s: &AcS) -> Vec<Dev> {
    let n = s.n();
    let mut v: Vec<Dev> =
        db.rcd.iter().filter(|x| (x.kind == "RCCB" && (x.p == n.rp || (n.rp == "2" && x.p == "4" && x.t == "B"))) || (x.kind == "RCBO" && s.i.prot == "mcb" && n.ph == 1)).cloned().collect();
    v.sort_by(|a, b| cmp_cs(&a.m, &b.m).then(cmp_cs(&a.kind, &b.kind)).then(tr(&a.t).unwrap_or(0).cmp(&tr(&b.t).unwrap_or(0))).then(cmp_f(a.in_, b.in_)));
    v
}
fn pick_rcd(db: &Db, s: &AcS, m: &str, br: &Prot, req: &Req) -> Rc {
    let n = s.n();
    if req.forbid {
        return Rc::none("V soustavě TN-C nelze použít proudový chránič (ČSN 33 2000-4-41, 411.4.5) – PEN neprochází RCD. Rozdělte PEN na PE + N (TN-C-S).");
    }
    if req.mode == "no" {
        return Rc::none("");
    }
    if req.mode == "rcbo" && n.ph == 1 && !br.fuse {
        let mut c: Vec<&Dev> = db.rcd.iter().filter(|x| x.m == m && x.kind == "RCBO" && x.ch == br.d.ch && x.in_ >= br.d.in_ && tr_ge(&x.t, req.t)).collect();
        c.sort_by(|a, b| cmp_f(a.in_, b.in_).then(tr(&a.t).unwrap_or(0).cmp(&tr(&b.t).unwrap_or(0))));
        if let Some(r) = c.first() {
            let mut rc = Rc::of(r, db.rcd_price(r));
            rc.replaces = true;
            rc.note = format!("RCBO nahrazuje jistič, Icn {} kA.", js_num(r.icn));
            return rc;
        }
    }
    let types: &[&str] = match req.t {
        "A" => &["A", "F", "B"],
        "F" => &["F", "B"],
        _ => &["B"],
    };
    let mut mlist: Vec<String> = vec![m.to_string()];
    if !(s.mfr_mode == "fixed" && s.i.prot == "mcb") {
        mlist.extend(db.rcd_mfrs.iter().filter(|x| *x != m).cloned());
    }
    let ti = |t: &str| types.iter().position(|x| *x == t).map(|i| i as i32).unwrap_or(-1);
    for mm in &mlist {
        let mut c: Vec<&Dev> = db.rcd.iter().filter(|x| &x.m == mm && x.kind == "RCCB" && x.in_ >= br.d.in_ && types.contains(&x.t.as_str()) && (x.p == n.rp || (x.t == "B" && x.p == "4"))).collect();
        let price = |x: &Dev| db.rcd_price(x).vat.unwrap_or(1e9);
        c.sort_by(|a, b| ti(&a.t).cmp(&ti(&b.t)).then(((a.p != n.rp) as i32).cmp(&((b.p != n.rp) as i32))).then(cmp_f(a.in_, b.in_)).then(cmp_f(price(a), price(b))));
        if let Some(r) = c.first() {
            let mut rc = Rc::of(r, db.rcd_price(r));
            let notes = [
                if r.t != req.t { format!("Typ {} pokrývá požadavky typu {}.", r.t, req.t) } else { String::new() },
                if r.p != n.rp { "4pólový RCCB typ B v 1f obvodu – zapojení L/N dle návodu výrobce.".into() } else { String::new() },
                if !n.n && r.p == "4" { "4pólový RCCB v síti bez N – zapojit dle návodu výrobce.".into() } else { String::new() },
                if r.ver == "klíč" { "Kód sestaven z objednacího klíče – ověřte.".into() } else { String::new() },
            ];
            rc.note = notes.iter().filter(|x| !x.is_empty()).cloned().collect::<Vec<_>>().join(" ");
            return rc;
        }
    }
    Rc { kind: RcK::Missing, note: format!("RCCB {}P typ {} ≥ {} A není v databázi – doplňte z katalogu.", n.rp, req.t, js_num(br.d.in_)), ..Rc::none("") }
}

/// Vstup dimenzování vodiče AC obvodu (`acBase`).
pub fn ac_base(s: &AcS, ib: f64, i_n: f64) -> CondOpts {
    let n = s.n();
    CondOpts {
        ins: "PVC".into(),
        mat: "Cu".into(),
        method: s.i.install_method.clone(),
        loaded: n.ld,
        temp: s.i.temp,
        grouping: s.i.grouping,
        in_: i_n,
        ib,
        l: s.i.length,
        u: n.u,
        ph: if n.ph == 3 { Ph::Three } else { Ph::One },
        cos: s.i.cosphi,
        max_drop: s.i.max_drop,
        min_s: s.l().min_s.max(if n.pen { 10.0 } else { 0.0 }),
        zs0: if n.pe && n.earth != "TT" { Some(s.i.zs0) } else { None },
        u0: n.u0,
        ia: None,
        ulim: Some(if n.earth == "IT" { (if n.n { n.u0 } else { n.u }) / 2.0 } else { n.u0 }),
    }
}

fn ac_eval(db: &Db, s: &AcS, m0: &str, ib: f64, req: &Req, ov: bool) -> Option<AcR> {
    let n = s.n();
    let fam = fam(&s.i.cable_family);
    let mut m = m0.to_string();
    let mut br: Option<Prot> = None;
    let mut up_b = false;
    if ov && !s.i.sel_br.is_empty() {
        if let Some(x) = prot_cands(db, s).iter().find(|x| x.code == s.i.sel_br) {
            let mut b = as_prot(db, s, x);
            b.manual = true;
            m = b.d.m.clone();
            br = Some(b);
        }
    }
    let br = match br {
        Some(b) => b,
        None => {
            let mut b = pick_prot(db, s, &m, ib)?;
            if s.i.up_breaker {
                if let Some(ni) = b.next_in {
                    if let Some(nb) = b.pool.iter().find(|x| x.in_ == ni).cloned() {
                        let mut nn = as_prot(db, s, &nb);
                        nn.pool = b.pool.clone();
                        nn.base_in = Some(b.d.in_);
                        b = nn;
                        up_b = true;
                    }
                }
            }
            b
        }
    };
    let rc = if req.forbid {
        pick_rcd(db, s, &m, &br, req)
    } else if ov && s.i.sel_rcd == "none" {
        Rc { manual: true, ..Rc::none("") }
    } else if ov && !s.i.sel_rcd.is_empty() {
        match rcd_cands(db, s).iter().find(|y| y.code == s.i.sel_rcd) {
            Some(x) => {
                let mut rc = Rc::of(x, db.rcd_price(x));
                rc.manual = true;
                rc.replaces = x.kind == "RCBO";
                rc
            }
            None => pick_rcd(db, s, &m, &br, req),
        }
    } else {
        pick_rcd(db, s, &m, &br, req)
    };
    let has_r = matches!(rc.kind, RcK::Rccb | RcK::Rcbo);
    // přístroj zajišťující nadproudovou ochranu (RCBO nahrazuje jistič)
    let (p_fuse, p_ch, p_in, p_icn) = if rc.replaces { (false, rc.d.ch.clone(), rc.d.in_, rc.d.icn) } else { (br.fuse, br.d.ch.clone(), br.d.in_, br.d.icn) };
    let (ia, ia_t, ia_est) = prot_ia(p_fuse, &p_ch, p_in);
    let i_n = p_in;
    let ieff = prot_ieff(p_fuse, p_in);
    let base = CondOpts { ia: if n.pe { Some(ia) } else { None }, ins: fam.ins.into(), mat: "Cu".into(), ..ac_base(s, ib, ieff) };
    let mut c = E::conductor(&base);
    if has_r && c.idx < 0 {
        c.idx = c.rows.iter().position(|r| r.ok_min && r.izk >= ieff && r.du <= s.i.max_drop).map(|i| i as i32).unwrap_or(-1);
    }
    let mut cs: Option<Picked> = None;
    if ov && !s.i.sel_cab.is_empty() {
        if let Some(row) = c.rows.iter().find(|r| js_num(r.s) == s.i.sel_cab) {
            let base_row = if c.idx >= 0 { c.rows[c.idx as usize].clone() } else { row.clone() };
            cs = Some(Picked { row: row.clone(), up: false, base: base_row, manual: true });
        }
    }
    let cs = cs.or_else(|| E::pick(&c, s.i.up_cable)).unwrap_or_else(|| {
        let last = c.rows.last().unwrap().clone();
        Picked { row: last.clone(), up: false, base: last, manual: false }
    });
    let row = db.cables.iter().find(|x| x.fam == s.i.cable_family && x.fmt == n.fmt && x.s == cs.row.s).cloned().unwrap_or_else(|| Cable {
        name: format!("{} {}{}", s.i.cable_family, n.fmt, sz(cs.row.s)),
        fam: s.i.cable_family.clone(),
        fmt: n.fmt.clone(),
        s: cs.row.s,
        ..Cable::default()
    });
    let cab = Cab {
        r: cs.row.clone(),
        up: cs.up,
        base: cs.base.clone(),
        manual: cs.manual,
        name: row.name.clone(),
        fam: row.fam.clone(),
        fmt: row.fmt.clone(),
        art: row.art.clone(),
        pr: db.cable_price(&row),
    };
    let icn = p_icn;
    let d = cs.row.disc;
    let ground = !(s.i.install_method == "D1" && !fam.ground);
    let type_ok = !has_r || tr_ge(&rc.d.t, req.t);
    let tt_ok = n.earth != "TT" || (has_r && s.ra * 0.03 <= 50.0);
    let pass = !br.out
        && ib <= i_n
        && ieff <= cab.r.izk
        && cab.r.du <= s.i.max_drop
        && icn >= s.i.ik
        && rc.kind != RcK::Missing
        && cab.r.ok_min
        && (d != Some(false) || has_r)
        && ground
        && !(req.must && !has_r)
        && type_ok
        && tt_ok;
    // ceny
    let mut b: Vec<Pr> = Vec::new();
    if !rc.replaces {
        if !br.fuse {
            b.push(br.pr.mul(1.0));
        } else {
            b.push(br.pr.mul(br.q));
            if let Some(h) = &br.holder {
                b.push(h.pr.mul(h.q));
            }
        }
    }
    if has_r {
        b.push(rc.pr.mul(1.0));
    }
    b.push(cab.pr.mul(s.i.length));
    let tp = sum_pr(&b);
    Some(AcR { m, pch: p_ch, br, rc, cab, icn, d, tt_ok, pass, total: tp.vat, pst: tp.st, up_b, c, ground, ia, ia_t, ia_est, in_: i_n, ieff, has_r, type_ok, manual: false })
}

/// Výsledek návrhu AC obvodu (`computeAc`).
#[derive(Clone, Debug)]
pub struct AcComp {
    pub ib: f64,
    pub req: Req,
    pub rows: Vec<AcR>,
    pub r: Option<AcR>,
    pub n: Net,
}
pub fn compute_ac(db: &Db, s: &AcS) -> AcComp {
    let n = s.n();
    let l = s.l();
    let ib = if s.i.current_mode == "manual" {
        s.i.ib_manual.max(0.0)
    } else {
        let p = s.i.power.max(0.0) * 1e3;
        let c = s.i.cosphi.max(0.1).min(1.0);
        let eta = if l.motor { s.i.eta.max(0.5).min(1.0) } else { 1.0 };
        if n.ph == 3 {
            p / (3f64.sqrt() * n.u * c * eta)
        } else {
            p / (n.u * c * eta)
        }
    };
    let req = rcd_req(s);
    let names: Vec<String> = if s.mfr_mode == "fixed" { vec![s.manufacturer.clone()] } else { db.mfrs_for(&s.i.prot) };
    let mut rows: Vec<AcR> = names.iter().filter_map(|m| ac_eval(db, s, m, ib, &req, false)).collect();
    rows.sort_by(|a, b| (b.pass as i32).cmp(&(a.pass as i32)).then((a.total.is_none() as i32).cmp(&(b.total.is_none() as i32))).then(cmp_f(a.total.unwrap_or(0.0), b.total.unwrap_or(0.0))));
    let mut r = rows.first().cloned();
    if !s.i.sel_br.is_empty() || !s.i.sel_rcd.is_empty() || !s.i.sel_cab.is_empty() {
        let m = rows.first().map(|x| x.m.clone()).filter(|m| !m.is_empty()).or_else(|| names.first().cloned()).unwrap_or_default();
        if let Some(mut o) = ac_eval(db, s, &m, ib, &req, true) {
            o.manual = true;
            r = Some(o);
        }
    }
    AcComp { ib, req, rows, r, n }
}

// ---------------------------------------------------------------- DC

/// Návrh DC obvodu (`computeDc`).
#[derive(Clone, Debug)]
pub struct DcR {
    pub ib: f64,
    pub poles: Option<&'static str>,
    pub all: Vec<Dev>,
    pub br: Option<Dev>,
    pub base_in: Option<f64>,
    pub up_b: bool,
    pub manual: bool,
    pub in_: f64,
    pub base: CondOpts,
    pub c: Cond,
    pub cs: Option<Picked>,
    pub ok: bool,
    pub pr: Option<Pr>,
    pub cab_name: String,
}
pub fn compute_dc(db: &Db, s: &Item) -> DcR {
    let ib = if s.current_mode == "manual" { s.ib_manual.max(0.0) } else { s.power.max(0.0) / s.u.max(1.0) };
    let poles = if s.u <= 220.0 {
        Some("1")
    } else if s.u <= 440.0 {
        Some("2")
    } else {
        None
    };
    let mut all: Vec<Dev> = match poles {
        Some(p) => db.mcb.iter().filter(|x| x.is_dc() && x.p == p).cloned().collect(),
        None => vec![],
    };
    all.sort_by(|a, b| cmp_cs(&a.ch, &b.ch).then(cmp_f(a.in_, b.in_)));
    let cand: Vec<&Dev> = all.iter().filter(|x| x.ch == s.trip_char && x.in_ >= ib).collect();
    let mut br = cand.first().map(|x| (*x).clone());
    let (mut up_b, mut manual, mut base_in) = (false, false, None);
    if !s.sel_br.is_empty() {
        if let Some(x) = all.iter().find(|y| y.code == s.sel_br) {
            br = Some(x.clone());
            manual = true;
        }
    }
    if let Some(b) = br.clone() {
        if !manual && s.up_breaker {
            if let Some(nb) = cand.iter().find(|x| x.in_ > b.in_) {
                br = Some((*nb).clone());
                base_in = Some(b.in_);
                up_b = true;
            }
        }
    }
    let i_n = br.as_ref().map(|b| b.in_).unwrap_or(ib * 1.25);
    let base = CondOpts {
        ins: s.ins.clone(),
        mat: s.mat.clone(),
        method: s.install_method.clone(),
        loaded: 2,
        temp: s.temp,
        grouping: s.grouping,
        in_: i_n,
        ib,
        l: s.length,
        u: s.u,
        ph: Ph::Dc,
        cos: f64::NAN,
        max_drop: s.max_drop,
        min_s: 0.0,
        zs0: None,
        u0: f64::NAN,
        ia: None,
        ulim: None,
    };
    let c = E::conductor(&base);
    let mut cs: Option<Picked> = None;
    if !s.sel_cab.is_empty() {
        if let Some(row) = c.rows.iter().find(|r| js_num(r.s) == s.sel_cab) {
            let base_row = if c.idx >= 0 { c.rows[c.idx as usize].clone() } else { row.clone() };
            cs = Some(Picked { row: row.clone(), up: false, base: base_row, manual: true });
        }
    }
    let cs = cs.or_else(|| E::pick(&c, s.up_cable));
    let ok = match (&br, &cs) {
        (Some(b), Some(cs)) => ib <= i_n && i_n <= cs.row.izk && cs.row.du <= s.max_drop && b.icn >= s.ik,
        _ => false,
    };
    let pr = br.as_ref().map(|b| db.mcb_price(b));
    let cab_name = match &cs {
        Some(cs) => format!(
            "{} 2×{}",
            if s.mat == "Cu" {
                if s.ins == "PVC" {
                    "CYKY-O"
                } else {
                    "1-CXKH-R-O"
                }
            } else {
                "AYKY-O"
            },
            sz(cs.row.s)
        ),
        None => "—".into(),
    };
    DcR { ib, poles, all, br, base_in, up_b, manual, in_: i_n, base, c, cs, ok, pr, cab_name }
}

// ---------------------------------------------------------------- výsledek vyhodnocení

/// Řádek kusovníku spotřebiče.
#[derive(Clone, Debug, PartialEq)]
pub struct BomLine {
    pub bmk: String,
    pub desc: String,
    pub m: String,
    pub code: String,
    pub ord: String,
    pub q: f64,
    pub unit: &'static str,
    pub pr: Pr,
    pub ver: String,
}
#[allow(clippy::too_many_arguments)]
pub fn bl(bmk: String, desc: String, m: &str, code: &str, ord: &str, q: f64, unit: &'static str, pr: Option<&Pr>, ver: &str) -> BomLine {
    BomLine {
        bmk,
        desc,
        m: if m.is_empty() { "—".into() } else { m.into() },
        code: code.into(),
        ord: if !ord.is_empty() && ord != code { ord.into() } else { String::new() },
        q,
        unit,
        pr: pr.cloned().unwrap_or_else(Pr::none),
        ver: ver.into(),
    }
}
fn cab_mfr(fam: &str) -> &'static str {
    if fam == "OLFLEX" {
        "LAPP"
    } else {
        "—"
    }
}

/// Stručný souhrn spotřebiče (strom, seznam spotřebičů).
#[derive(Clone, Debug, PartialEq, Default)]
pub struct Short {
    pub prot: String,
    pub rcd: String,
    pub cab: String,
    pub du: Option<f64>,
}

/// Údaje AC spotřebiče pro výkres.
#[derive(Clone, Debug)]
pub struct AcEv {
    pub s: AcS,
    pub comp: AcComp,
}
/// Údaje FV elektrárny pro výkres.
#[derive(Clone, Debug)]
pub struct PvEv {
    pub ac_side: AcS,
    pub ac: AcComp,
    pub r: PvOut,
    pub cab: PvCab,
    pub ci: usize,
    pub mm: Option<PvCab>,
}

/// Výsledek vyhodnocení spotřebiče.
#[derive(Clone, Debug)]
pub struct Ev {
    pub kind: String,
    pub ib: f64,
    pub p: f64,
    pub ph: u8,
    pub phase: String,
    pub pass: bool,
    pub msgs: Vec<Msg>,
    pub err: usize,
    pub warn: usize,
    pub kpis: String,
    pub meters: String,
    pub reco: String,
    pub mfr: String,
    pub norm: String,
    pub dc_html: String,
    pub cmp: String,
    pub bom: Vec<BomLine>,
    pub short: Short,
    pub total: Option<f64>,
    pub ac: Option<AcEv>,
    pub dc: Option<DcR>,
    pub pv: Option<PvEv>,
}
impl Ev {
    fn new(kind: &str) -> Ev {
        Ev {
            kind: kind.into(),
            ib: 0.0,
            p: 0.0,
            ph: 0,
            phase: String::new(),
            pass: false,
            msgs: vec![],
            err: 0,
            warn: 0,
            kpis: String::new(),
            meters: String::new(),
            reco: String::new(),
            mfr: String::new(),
            norm: String::new(),
            dc_html: String::new(),
            cmp: String::new(),
            bom: vec![],
            short: Short::default(),
            total: None,
            ac: None,
            dc: None,
            pv: None,
        }
    }
    fn set_msgs(&mut self, c: Vec<Msg>) {
        self.err = c.iter().filter(|m| m.cls == "bad").count();
        self.warn = c.iter().filter(|m| m.cls == "warn").count();
        self.msgs = c;
    }
}

/// Stručná hlášení (karta spotřebiče).
pub fn short_msgs(c: &[Msg]) -> String {
    let b: String = c
        .iter()
        .filter(|m| m.cls != "ok")
        .map(|m| format!("<div><span class=\"mi {}\">{}</span><span><b>{}</b><small>{}</small></span></div>", m.cls, msg_icon(m.cls), esc(&m.t), esc(&m.p)))
        .collect();
    format!("<div class=\"cmsg\">{}</div>", if b.is_empty() { "<div><span class=\"mi ok\">✓</span><span>Všechny kontroly vyhovují.</span></div>".to_string() } else { b })
}

fn ac_bom_lines(r: &AcR, s: &AcS, num: &str) -> Vec<BomLine> {
    let mut l = Vec::new();
    let (br, rc, cab) = (&r.br, &r.rc, &r.cab);
    if !rc.replaces {
        if !br.fuse {
            l.push(bl(
                format!("-F{num}"),
                format!("Jistič {}{} {}P, {} kA ({})", br.d.ch, js_num(br.d.in_), br.d.p, js_num(br.d.icn), br.d.s),
                &br.d.m,
                &br.d.code,
                &br.d.ord,
                1.0,
                "ks",
                Some(&br.pr),
                &br.d.ver,
            ));
        } else {
            l.push(bl(format!("-F{num}"), format!("Pojistková vložka gG {} A, {}", js_num(br.d.in_), br.d.size), &br.d.m, &br.d.code, &br.d.ord, br.q, "ks", Some(&br.pr), &br.d.ver));
            if let Some(h) = &br.holder {
                l.push(if h.generic {
                    bl(
                        format!("-F{num}"),
                        format!("Pojistkový spodek {} komplet ({})", br.d.size, h.note),
                        &br.d.m,
                        &format!("{} – spodek {}", br.d.s, br.d.size),
                        "",
                        h.q,
                        "ks",
                        Some(&h.pr),
                        "obecné",
                    )
                } else {
                    bl(format!("-F{num}"), format!("Pojistkový odpínač {} {}P", h.d.s, h.d.p), &h.d.m, &h.d.code, &h.d.ord, 1.0, "ks", Some(&h.pr), &h.d.ver)
                });
            }
        }
    }
    if r.has_r {
        let d = &rc.d;
        l.push(bl(
            if rc.replaces { format!("-F{num}") } else { format!("-Q{num}") },
            if rc.kind == RcK::Rcbo {
                format!("Chránič s nadproud. ochranou {}{}, 30 mA, typ {}", d.ch, js_num(d.in_), d.t)
            } else {
                format!("Proudový chránič {}P {} A, 30 mA, typ {}", d.p, js_num(d.in_), d.t)
            },
            &d.m,
            &d.code,
            &d.ord,
            1.0,
            "ks",
            Some(&rc.pr),
            &d.ver,
        ));
    }
    l.push(bl(format!("-W{num}"), format!("Kabel {}", cab.name), cab_mfr(&cab.fam), &cab.name, &cab.art, s.i.length, "m", Some(&cab.pr), ""));
    l
}
fn ac_short(r: Option<&AcR>) -> Short {
    let Some(r) = r else {
        return Short { prot: "—".into(), rcd: "—".into(), cab: "—".into(), du: None };
    };
    let (br, rc, cab) = (&r.br, &r.rc, &r.cab);
    Short {
        prot: if rc.replaces {
            format!("RCBO {}{}", rc.d.ch, js_num(rc.d.in_))
        } else if br.fuse {
            format!("{} A gG ×{}", js_num(br.d.in_), js_num(br.q))
        } else {
            format!("{}{} {}P", br.d.ch, js_num(br.d.in_), br.d.p)
        },
        rcd: if r.has_r {
            if rc.replaces {
                format!("RCBO typ {}", rc.d.t)
            } else {
                format!("{} A typ {}", js_num(rc.d.in_), rc.d.t)
            }
        } else {
            "—".into()
        },
        cab: cab.name.clone(),
        du: Some(cab.r.du),
    }
}

/// Vyhodnocení spotřebiče.
pub fn eval_item(db: &Db, p: &Project, it: &Item) -> Ev {
    match it.kind.as_str() {
        "ac" => eval_ac(db, p, it),
        "dc" => eval_dc(db, it),
        _ => eval_pv(db, p, it),
    }
}

pub fn eval_ac(db: &Db, p: &Project, it: &Item) -> Ev {
    let s = AcS::of(db, p, it);
    let num = js_num(it.num);
    let comp = compute_ac(db, &s);
    let (ib, n, l) = (comp.ib, comp.n.clone(), s.l());
    let req = comp.req.clone();
    let mut ev = Ev::new("ac");
    ev.ib = ib;
    ev.p = (if n.ph == 3 { 3f64.sqrt() * n.u } else { n.u }) * ib * s.i.cosphi.max(0.1).min(1.0) / 1e3;
    ev.ph = n.ph;
    let Some(r) = comp.r.clone() else {
        let m = msg(
            "bad",
            "Návrh nelze provést",
            format!("Výrobce {} nemá v databázi {}.", s.manufacturer, if s.i.prot == "mcb" { format!("jistič {}P s charakteristikou {}", n.p, s.i.trip_char) } else { "zvolený typ pojistek".into() }),
            "",
        );
        ev.kpis = kv("Proud Ib", &format!("{} A", fmt(ib, 2)), "", false);
        ev.reco = format!("<div class=\"empty\">{}</div>", esc(&m.p));
        ev.set_msgs(vec![m]);
        ev.short = ac_short(None);
        ev.ac = Some(AcEv { s, comp });
        return ev;
    };
    let (br, rc, cab, d) = (&r.br, &r.rc, &r.cab, r.d);
    let is_f = br.fuse;
    let ov = |k: &str| format!("{}:{}", it.id, k);
    let si = &s.i;
    ev.mfr = if r.manual {
        "<span class=\"tag warn\">ruční volba</span> výsledky platí pro vybrané přístroje".into()
    } else if s.mfr_mode == "fixed" {
        format!("Jen výrobce {}", esc(&r.m))
    } else {
        format!("Automaticky nejlevnější vyhovující: <b>{}</b>", esc(&r.m))
    };
    ev.kpis = kv("Proud Ib", &format!("{} A", fmt(ib, 2)), &if si.current_mode == "manual" { "zadáno".into() } else { format!("P {} kW", fmt(si.power, 1)) }, false)
        + &kv(
            "Jištění",
            &if rc.replaces {
                format!("RCBO {}{}", rc.d.ch, js_num(rc.d.in_))
            } else if is_f {
                format!("{} A gG", js_num(br.d.in_))
            } else {
                format!("{}{} {}P", br.d.ch, js_num(br.d.in_), br.d.p)
            },
            &format!("{} kA{}", js_num(r.icn), if r.up_b { " · +1" } else { "" }),
            true,
        )
        + &kv("Kabel", &format!("{} mm²", sz(cab.r.s)), &format!("{}{}", cab.name, if cab.up { " · +1" } else { "" }), true)
        + &kv("Úbytek ΔU", &format!("{} %", fmt(cab.r.du, 2)), &format!("limit {} %", fmt(si.max_drop, 1)), false)
        + &if n.pe && n.earth != "TT" { kv("Zs / Ik1", &format!("{} Ω", fmto(cab.r.zs, 3)), &format!("{} A", fmto(cab.r.ik1, 0)), false) } else { String::new() }
        + &kv(
            "Cena s DPH",
            &czk(r.total),
            match r.pst {
                St::Verified => "ověřené",
                St::Estimate => "obsahuje odhad",
                _ => "neúplná",
            },
            false,
        );
    ev.meters = meter("Vytížení jištění Ib / In", ib, r.in_, &format!("{} %", fmt(ib / r.in_ * 100.0, 0)))
        + &meter(if is_f { "Využití kabelu 1,6·In / 1,45·Iz" } else { "Využití kabelu In / Iz,kor" }, r.ieff, cab.r.izk, &format!("{} %", fmt(r.ieff / cab.r.izk * 100.0, 0)))
        + &meter("Úbytek ΔU / limit", cab.r.du, si.max_drop, &format!("{} %", fmt(cab.r.du / si.max_drop * 100.0, 0)));
    let cands = prot_cands(db, &s);
    let mcb = si.prot == "mcb";
    let sel_br_opts = opt_list(
        &si.sel_br,
        &group_by(
            &cands,
            |x| format!("{} {}", x.m, x.s),
            |x| (x.code.clone(), if mcb { format!("{} · {}{} · {} kA", x.code, x.ch, js_num(x.in_), js_num(x.icn)) } else { format!("{} · {} A · {}", x.code, js_num(x.in_), x.size) }),
        ),
        AUTO_LABEL,
        "",
    );
    let mut reco = String::new();
    if !rc.replaces {
        let up_row = if r.up_b { vec![row("Předimenzováno", format!("z {} A", js_num(br.base_in.unwrap_or(f64::NAN))))] } else { vec![] };
        if !is_f {
            let mut rows = vec![
                row("Typové číslo", esc(&br.d.code)),
                row(
                    "Obj. číslo",
                    esc(if !br.d.ord.is_empty() && br.d.ord != br.d.code {
                        &br.d.ord
                    } else if br.d.ver == "klíč" {
                        "dle obj. klíče – ověřte"
                    } else if !br.d.ord.is_empty() {
                        &br.d.ord
                    } else {
                        "—"
                    }),
                ),
                row("Parametry", format!("{}P · {} A · char. {}", br.d.p, js_num(br.d.in_), br.d.ch)),
                row("Vyp. schopnost Icn", format!("{} kA", js_num(br.d.icn))),
            ];
            rows.extend(up_row);
            rows.push(row("Zdroj ceny", src_link(&br.pr)));
            let extra = if br.d.m == "Schrack Technik" {
                format!("<div class=\"links\"><button class=\"lbtn\" data-live=\"{}\">↻ Aktuální cena z e-shopu</button></div>", esc(&br.d.code))
            } else {
                String::new()
            };
            reco += &dev_block(
                &format!("-F{num}"),
                &format!("Jistič · {} {}", br.d.m, br.d.s),
                &rows,
                Some(&Ov { key: ov("selBr"), val: si.sel_br.clone(), opts: sel_br_opts.clone() }),
                &[DsOf::Dev(&br.d)],
                &extra,
                Some(&br.pr),
            );
        } else {
            let h = br.holder.as_ref();
            let pr = sum_pr(&[br.pr.mul(br.q), h.map(|h| h.pr.mul(h.q)).unwrap_or_else(Pr::none)]);
            let mut rows = vec![
                row("Pojistková vložka", format!("{} ×{}", esc(&br.d.code), js_num(br.q))),
                row("Obj. číslo", esc(if br.d.ord.is_empty() { "dle ceníku výrobce" } else { &br.d.ord })),
                row("Velikost", esc(&br.d.size)),
                row("Charakteristika", format!("gG · I2 = {}·In", fmt(E::fuse::k2(br.d.in_), 1))),
                row(
                    if h.map(|h| !h.generic).unwrap_or(false) { "Odpínač" } else { "Spodek" },
                    match h {
                        Some(h) if h.generic => esc(&h.note),
                        Some(h) => format!("{} ({})", esc(&h.d.code), esc(&h.d.ord)),
                        None => "<span class=\"tag bad\">chybí</span>".into(),
                    },
                ),
                row("Vyp. schopnost", format!("≥ {} kA (dle datasheetu)", js_num(br.d.icn))),
            ];
            rows.extend(up_row);
            let mut its = vec![DsOf::Dev(&br.d)];
            if let Some(h) = h.filter(|h| !h.generic) {
                its.push(DsOf::Dev(&h.d));
            }
            reco += &dev_block(
                &format!("-F{num}"),
                &format!("Pojistky gG · {} {}", br.d.m, br.d.s),
                &rows,
                Some(&Ov { key: ov("selBr"), val: si.sel_br.clone(), opts: sel_br_opts.clone() }),
                &its,
                "",
                Some(&pr),
            );
        }
    }
    let rc_opts = opt_list(
        &si.sel_rcd,
        &group_by(
            &rcd_cands(db, &s),
            |x| format!("{} {}", x.m, x.s),
            |x| (x.code.clone(), format!("{} · {} {}{} A · typ {}", x.code, x.kind, if x.kind == "RCBO" { x.ch.as_str() } else { "" }, js_num(x.in_), x.t)),
        ),
        "Automaticky (dle norem)",
        &format!("<option value=\"none\"{}>Bez proudového chrániče</option>", if si.sel_rcd == "none" { " selected" } else { "" }),
    );
    let rc_ov = Ov { key: ov("selRcd"), val: si.sel_rcd.clone(), opts: rc_opts };
    if r.has_r {
        let mut rows = vec![
            row("Typové číslo", esc(&rc.d.code)),
            row("Parametry", format!("{}P · {}{} A · IΔn 30 mA", rc.d.p, if rc.kind == RcK::Rcbo { rc.d.ch.as_str() } else { "" }, js_num(rc.d.in_))),
            row("Typ", format!("{}{}", rc.d.t, if r.type_ok { String::new() } else { format!(" <span class=\"tag bad\">požadován {}</span>", req.t) })),
        ];
        if !rc.note.is_empty() {
            rows.push(row("Poznámka", format!("<small>{}</small>", esc(&rc.note))));
        }
        rows.push(row("Zdroj ceny", src_link(&rc.pr)));
        reco += &dev_block(
            &if rc.replaces { format!("-F{num}") } else { format!("-Q{num}") },
            &format!("{} · {} {}", rc.d.kind, rc.d.m, rc.d.s),
            &rows,
            Some(&rc_ov),
            &[DsOf::Dev(&rc.d)],
            "",
            Some(&rc.pr),
        );
    } else {
        let mut rows = vec![row(
            "Stav",
            if rc.kind == RcK::Missing {
                "<span class=\"tag bad\">není v databázi</span>"
            } else if req.must {
                "<span class=\"tag bad\">povinný – nezvolen</span>"
            } else {
                "<small>nepožaduje se</small>"
            },
        )];
        if !rc.note.is_empty() {
            rows.push(row("Poznámka", format!("<small>{}</small>", esc(&rc.note))));
        }
        reco += &dev_block(&format!("-Q{num}"), "Proudový chránič", &rows, Some(&rc_ov), &[], "", None);
    }
    let fl = fam(&si.cable_family).label;
    let cab_opts = opt_list(
        &si.sel_cab,
        &vec![(
            format!("{} {}", fl, n.fmt),
            r.c.rows.iter().map(|x| (js_num(x.s), format!("{} {}{} · Iz,kor {} A · ΔU {} %", si.cable_family, n.fmt, sz(x.s), fmt(x.izk, 1), fmt(x.du, 2)))).collect(),
        )],
        AUTO_LABEL,
        "",
    );
    {
        let mut rows = vec![
            row("Typ", esc(&cab.name)),
            row("Iz → Iz,kor", format!("{} → {} A", fmt(cab.r.iz, 1), fmt(cab.r.izk, 1))),
            row("Uložení", format!("<small>{}</small>", esc(E::method_label(&si.install_method)))),
            row("Délka", format!("{} m · {}/m", fmt(si.length, 0), czk(cab.pr.vat))),
        ];
        if cab.up {
            rows.push(row("Předimenzováno", format!("z {} mm²", sz(cab.base.s))));
        }
        reco += &dev_block(
            &format!("-W{num}"),
            &format!("Kabel · {fl}"),
            &rows,
            Some(&Ov { key: ov("selCab"), val: si.sel_cab.clone(), opts: cab_opts }),
            &[DsOf::Fam(&cab.fam)],
            "",
            Some(&cab.pr.mul(si.length)),
        );
    }
    ev.reco = reco;
    let fuse_note = if is_f && !rc.replaces { format!("pojistky gG: vodič dimenzován na In·{}/1,45 = {} A", fmt(E::fuse::k2(br.d.in_), 1), fmt(r.ieff, 1)) } else { String::new() };
    ev.norm = norm_table(&CondOpts { ia: if n.pe { Some(r.ia) } else { None }, ..ac_base(&s, ib, r.ieff) }, &fuse_note, &n.fmt, &s.category, si.up_cable);
    let dk = E::dc_kind(&req.dk);
    ev.dc_html = format!(
        "<table class=\"msg\"><tbody>{}</tbody></table><p class=\"note\">Typy: AC – jen sinusový; A – pulzující DC + hladký do 6 mA; F – smíšené frekvence, hladký do 10 mA; B – hladký DC (ČSN EN 61008-1, ČSN EN 62423, IEC 62955).</p>",
        msg_rows(&[
            msg(if req.t == "B" { "warn" } else { "info" }, format!("Očekávaná DC složka: {}", dk.label), dk.note, "ČSN EN 61008-1"),
            msg(
                "info",
                format!("Požadovaný typ RCD: {}", dk.rcd),
                if req.dk == "smooth" {
                    "Hladký DC reziduální proud může „zaslepit“ RCD typu A/F. Typ B nesmí být za chráničem typu A/F.".to_string()
                } else if req.dk == "ev" {
                    "Ověřte v datasheetu wallboxu, zda obsahuje RDC-DD (detekce 6 mA DC).".to_string()
                } else {
                    format!("Hladká DC složka nepřekročí mez typu {}.", req.t)
                },
                if req.dk == "ev" { "IEC 62955" } else { "ČSN EN 62423" },
            ),
        ])
    );
    // kontroly
    let mut c: Vec<Msg> = Vec::new();
    if r.manual {
        c.push(msg(
            if r.pass { "info" } else { "warn" },
            "Ruční volba přístrojů",
            if r.pass { "Vybrané přístroje splňují všechny kontroly." } else { "Vybrané přístroje nesplňují některou kontrolu – viz níže." },
            "",
        ));
    }
    c.push(msg(
        if ib <= r.in_ && !br.out { "ok" } else { "bad" },
        "Ib ≤ In",
        format!("{} A ≤ {} A{}", fmt(ib, 2), js_num(r.in_), if br.out { " – mimo rozsah řady" } else { "" }),
        "ČSN 33 2000-4-43, 433.1",
    ));
    if is_f && !rc.replaces {
        let k2 = E::fuse::k2(br.d.in_);
        c.push(msg(
            if r.ieff <= cab.r.izk { "ok" } else { "bad" },
            "I2 ≤ 1,45·Iz (pojistka gG)",
            format!("I2 = {}·{} = {} A ≤ 1,45·{} = {} A", fmt(k2, 1), js_num(br.d.in_), fmt(k2 * br.d.in_, 1), fmt(cab.r.izk, 1), fmt(1.45 * cab.r.izk, 1)),
            "ČSN EN 60269-1, tab. 2",
        ));
    } else {
        c.push(msg(
            if r.in_ <= cab.r.izk { "ok" } else { "bad" },
            "In ≤ Iz,kor",
            format!("{} A ≤ {} A (kθ {}, kS {}); I2 ≤ 1,45·Iz splněno pro MCB", js_num(r.in_), fmt(cab.r.izk, 1), fmt(r.c.kt, 2), fmt(r.c.ks, 2)),
            "ČSN 33 2000-4-43",
        ));
    }
    c.push(msg(if cab.r.du <= si.max_drop { "ok" } else { "bad" }, "Úbytek napětí", format!("{} % ≤ {} % (ρ = 0,0225 Ω·mm²/m)", fmt(cab.r.du, 2), fmt(si.max_drop, 1)), "ČSN 33 2000-5-52, 525"));
    c.push(msg(
        if r.icn >= si.ik { "ok" } else { "bad" },
        "Vypínací schopnost",
        format!("{} {} kA ≥ Ik {} kA{}", if is_f && !rc.replaces { "Pojistka" } else { "Icn" }, js_num(r.icn), fmt(si.ik, 1), if r.icn < si.ik { " – nutné předjištění (back-up)" } else { "" }),
        "ČSN 33 2000-4-43, 434.5",
    ));
    c.push(msg("info", format!("Soustava {}", n.earth), earth_label(&n.earth), "ČSN 33 2000-1 ed. 2, 312.2"));
    let zs_txt = |lim: String| format!("Zs·Ia = {}·{} = {} V ≤ {}", fmto(cab.r.zs, 3), fmt(r.ia, 0), fmt(cab.r.zs.map(|z| z * r.ia).unwrap_or(f64::NAN), 0), lim);
    let disc_cls = if d == Some(true) {
        if r.ia_est {
            "warn"
        } else {
            "ok"
        }
    } else if r.has_r {
        "warn"
    } else {
        "bad"
    };
    let by_rcd = if d != Some(true) && r.has_r { " – zajištěno RCD" } else { "" };
    if n.earth == "TT" {
        let ra = s.ra;
        c.push(msg(
            if !r.has_r {
                "bad"
            } else if r.tt_ok {
                "ok"
            } else {
                "bad"
            },
            "Samočinné odpojení (TT)",
            if r.has_r {
                format!("RA·IΔn = {}·0,03 = {} V ≤ 50 V; koncový obvod ≤ 32 A: t ≤ 0,2 s – RCD při 5·IΔn vypíná do 40 ms", fmt(ra, 0), fmt(ra * 0.03, 1))
            } else {
                "V soustavě TT musí být obvod chráněn proudovým chráničem.".into()
            },
            "ČSN 33 2000-4-41, 411.5.3, tab. 41.1",
        ));
    } else if n.earth == "IT" {
        c.push(msg("warn", "Hlídač izolace (IMD)", "První porucha se nevypíná – musí být signalizována hlídačem izolace (ČSN EN 61557-8) a odstraněna co nejdříve.", "ČSN 33 2000-4-41, 411.6.3"));
        c.push(msg(
            disc_cls,
            "Odpojení při 2. poruše (IT)",
            format!("{} (neživé části propojeny PE){}", zs_txt(format!("{} = {} V", if n.n { "U0/2" } else { "U/2" }, fmt(if n.n { n.u0 / 2.0 } else { n.u / 2.0 }, 0))), by_rcd),
            "ČSN 33 2000-4-41, 411.6.4 b)",
        ));
    } else {
        if n.pen {
            c.push(msg(
                if cab.r.s >= 10.0 { "ok" } else { "bad" },
                "Vodič PEN",
                format!("{} mm² ≥ 10 mm² Cu – PEN jen v pevném uložení, značení zelenožlutá + modrá na koncích", sz(cab.r.s)),
                "ČSN 33 2000-5-54, 543.4",
            ));
        }
        if n.earth == "TN-C" && req.must {
            c.push(msg("bad", "RCD v TN-C", "Obvod vyžaduje proudový chránič, ten ale v TN-C nelze použít – rozdělte PEN v rozvaděči (TN-C-S).", "ČSN 33 2000-4-41, 411.4.5"));
        }
        let t = if r.ia_t >= 5.0 {
            "5"
        } else if r.ia_t == 0.4 {
            "0,4"
        } else {
            "0,1"
        };
        c.push(msg(
            disc_cls,
            "Samočinné odpojení",
            format!("{} (t ≤ {} s{}){}", zs_txt(format!("U0 {} V", js_num(n.u0))), t, if r.ia_est { "; Ia gG odhadem z bran IEC 60269-1 – ověřte v charakteristice výrobce" } else { "" }, by_rcd),
            "ČSN 33 2000-4-41, tab. 41.1",
        ));
    }
    c.push(msg(if cab.r.ok_min { "ok" } else { "bad" }, "Minimální průřez", format!("{} mm² ≥ {} mm²", sz(cab.r.s), sz(l.min_s)), "ČSN 33 2130 ed. 3"));
    c.push(msg(
        if req.must && !r.has_r {
            "bad"
        } else if rc.kind == RcK::Missing {
            "bad"
        } else if !r.type_ok {
            "bad"
        } else if req.mode == "no" && !r.has_r {
            "info"
        } else {
            "ok"
        },
        format!(
            "Proudový chránič – {}",
            if req.must {
                "povinný"
            } else if req.mode == "no" {
                "nepovinný"
            } else {
                "zvolený"
            }
        ),
        if req.must && !r.has_r {
            if req.forbid {
                "Chránič je povinný, ale v TN-C jej nelze použít.".to_string()
            } else {
                "Chránič je povinný – ruční volba „bez chrániče“ nevyhovuje.".to_string()
            }
        } else if !r.type_ok {
            format!("Zvolen typ {}, požadován typ {}.", rc.d.t, req.t)
        } else if req.mode == "no" && !r.has_r {
            "Lze doplnit volitelně.".to_string()
        } else {
            format!("30 mA typ {}{}", if r.has_r { rc.d.t.as_str() } else { req.t }, if req.why.is_empty() { String::new() } else { format!(" – {}", req.why.join(", ")) })
        },
        "ČSN 33 2000-4-41, 411.3.3",
    ));
    let ist = ist_of(l);
    if ist != 0.0 {
        let nm = if l.motor { "Rozběh motoru" } else { "Záběrový proud" };
        let ex = if l.motor { "Doporučen motorový spouštěč." } else { "Ověřte záběrový proud v datasheetu výrobce." };
        if is_f && !rc.replaces {
            c.push(msg(
                "warn",
                format!("{nm} (gG)"),
                format!(
                    "Zvolena gG ≥ 2·Ib (orientační). Pro motory jsou vhodné pojistky aM nebo motorový spouštěč – ověřte v charakteristice při záběrovém proudu ~{}·Ib = {} A.",
                    js_num(ist),
                    fmt(ist * ib, 0)
                ),
                "ČSN EN 60947-4-1",
            ));
        } else {
            let ml = E::maglo(&r.pch);
            let ok = ist * ib < ml * r.in_;
            c.push(msg(
                if ok { "ok" } else { "warn" },
                nm,
                format!("{}·Ib = {} A {} {}·In = {} A (dolní mez okamžité spouště). {}", js_num(ist), fmt(ist * ib, 0), if ok { "<" } else { "≥" }, js_num(ml), js_num(ml * r.in_), ex),
                "ČSN EN 60898-1",
            ));
        }
    }
    if !r.ground {
        c.push(msg("bad", "Vhodnost kabelu", "ÖLFLEX CLASSIC 100 není určen do země – použijte CYKY nebo CXKH.", "výrobce"));
    } else {
        c.push(msg("info", "Prostředí", hum(&si.humidity).ip, "ČSN EN 60529"));
    }
    if br.d.ver == "klíč" || (rc.d.ver == "klíč" && r.has_r) {
        c.push(msg("info", "Ověření kódů", "Některý kód je sestaven z objednacího klíče výrobce – před objednáním ověřte v katalogu.", ""));
    }
    // porovnání výrobců
    let mut cmp_rows: Vec<&AcR> = Vec::new();
    if r.manual {
        cmp_rows.push(&r);
    }
    cmp_rows.extend(comp.rows.iter());
    let body: String = cmp_rows
        .iter()
        .enumerate()
        .map(|(i, x)| {
            let best = i == 0;
            format!(
                "<tr class=\"{}\"><td><b>{}</b>{}</td><td class=\"c\">{}</td><td class=\"r\">{} kA</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{}</td><td>{}</td><td>{}</td></tr>",
                if best { "best" } else { "" },
                esc(&x.m),
                if x.manual { " <span class=\"tag warn\">ruční</span>" } else { "" },
                if x.rc.replaces { "—".into() } else { esc(&x.br.d.code) },
                js_num(x.icn),
                if !x.has_r {
                    if x.rc.kind == RcK::Missing {
                        "<span class=\"tag bad\">chybí</span>".to_string()
                    } else {
                        "—".to_string()
                    }
                } else {
                    esc(&x.rc.d.code)
                },
                esc(&x.cab.name),
                czk(x.total),
                tag(x.pst),
                if x.pass { format!("<span class=\"tag ok\">{}</span>", if best { "zvoleno" } else { "vyhovuje" }) } else { "<span class=\"tag bad\">nevyhovuje</span>".to_string() }
            )
        })
        .collect();
    ev.cmp = format!("<table class=\"grid\"><thead><tr><th>Výrobce</th><th>Jištění</th><th class=\"r\">Icn</th><th>Chránič</th><th>Kabel</th><th class=\"r\">Cena s DPH</th><th>Ceny</th><th>Stav</th></tr></thead><tbody>{body}</tbody></table>");
    ev.pass = r.pass;
    ev.set_msgs(c);
    ev.bom = ac_bom_lines(&r, &s, &num);
    ev.short = ac_short(Some(&r));
    ev.total = r.total;
    ev.ac = Some(AcEv { s, comp });
    ev
}

pub fn eval_dc(db: &Db, it: &Item) -> Ev {
    let s = it;
    let num = js_num(it.num);
    let rr = compute_dc(db, s);
    let (ib, poles, br, cs, i_n) = (rr.ib, rr.poles, rr.br.as_ref(), rr.cs.as_ref(), rr.in_);
    let ov = |k: &str| format!("{}:{}", it.id, k);
    let mut ev = Ev::new("dc");
    ev.kpis = kv("Proud I", &format!("{} A", fmt(ib, 2)), &if s.current_mode == "manual" { "zadáno".into() } else { format!("P {} W / {} V", fmt(s.power, 0), js_num(s.u)) }, false)
        + &kv(
            "DC jistič",
            &br.map(|b| format!("{}{} {}P", b.ch, js_num(b.in_), b.p)).unwrap_or("—".into()),
            &br.map(|b| format!("DC {} V · {} kA{}", js_num(b.dc.unwrap_or(f64::NAN)), js_num(b.icn), if rr.up_b { " · +1" } else { "" })).unwrap_or("mimo rozsah".into()),
            true,
        )
        + &kv("Vodič", &cs.map(|c| format!("{} mm²", sz(c.row.s))).unwrap_or("—".into()), &format!("{}{}", rr.cab_name, if cs.map(|c| c.up).unwrap_or(false) { " · +1" } else { "" }), true)
        + &kv("Úbytek ΔU", &cs.map(|c| format!("{} %", fmt(c.row.du, 2))).unwrap_or("—".into()), &cs.map(|c| format!("{} V", fmt(c.row.du * s.u / 100.0, 2))).unwrap_or_default(), false)
        + &kv("Ztráty ve vedení", &cs.map(|c| format!("{} W", fmt(ib * ib * 2.0 * s.length * E::rho(&s.mat) / c.row.s, 1))).unwrap_or("—".into()), "P = I²·R", false);
    ev.meters = match cs {
        Some(c) => {
            meter("Vytížení jističe", ib, i_n, &format!("{} %", fmt(ib / i_n * 100.0, 0)))
                + &meter("Využití vodiče In / Iz,kor", i_n, c.row.izk, &format!("{} %", fmt(i_n / c.row.izk * 100.0, 0)))
                + &meter("Úbytek / limit", c.row.du, s.max_drop, &format!("{} %", fmt(c.row.du / s.max_drop * 100.0, 0)))
        }
        None => String::new(),
    };
    let br_opts = opt_list(
        &s.sel_br,
        &group_by(&rr.all, |x| format!("{} {} {}P", x.m, x.s, x.p), |x| (x.code.clone(), format!("{} · {}{} · DC {} V", x.code, x.ch, js_num(x.in_), js_num(x.dc.unwrap_or(f64::NAN))))),
        AUTO_LABEL,
        "",
    );
    let cab_opts = opt_list(
        &s.sel_cab,
        &vec![(format!("{}/{} 2 žíly", s.mat, s.ins), rr.c.rows.iter().map(|x| (js_num(x.s), format!("2×{} mm² · Iz,kor {} A · ΔU {} %", sz(x.s), fmt(x.izk, 1), fmt(x.du, 2)))).collect())],
        AUTO_LABEL,
        "",
    );
    let cab_row: Option<Cable> = cs.map(|c| {
        let fam_k = if s.ins == "PVC" { "CYKY" } else { "CXKH" };
        db.cables.iter().find(|x| x.fam == fam_k && x.fmt.starts_with('2') && x.s == c.row.s).cloned().unwrap_or_else(|| Cable {
            name: rr.cab_name.clone(),
            fam: if s.mat == "Cu" { fam_k.into() } else { "AYKY".into() },
            fmt: "2X".into(),
            s: c.row.s,
            ..Cable::default()
        })
    });
    let cab_pr = cab_row.as_ref().map(|c| db.cable_price(c)).unwrap_or_else(Pr::none);
    let mut reco = match br {
        Some(b) => {
            let mut rows = vec![
                row("Typové číslo", esc(&b.code)),
                row("Obj. číslo", esc(if b.ord.is_empty() { "—" } else { &b.ord })),
                row("Parametry", format!("{}P · {} A · char. {}", b.p, js_num(b.in_), b.ch)),
                row("DC napětí / Icn", format!("{} V DC · {} kA", js_num(b.dc.unwrap_or(f64::NAN)), js_num(b.icn))),
            ];
            if rr.up_b {
                rows.push(row("Předimenzováno", format!("z {} A", js_num(rr.base_in.unwrap_or(f64::NAN)))));
            }
            rows.push(row("Poznámka", "<small>polarizovaný přístroj – dodržte polaritu</small>"));
            dev_block(
                &format!("-F{num}"),
                &format!("DC jistič · {} {}", b.m, b.s),
                &rows,
                Some(&Ov { key: ov("selBr"), val: s.sel_br.clone(), opts: br_opts.clone() }),
                &[DsOf::Dev(b)],
                "",
                rr.pr.as_ref(),
            )
        }
        None => {
            let st = if poles.is_some() {
                format!("Pro {} A není jistič LTN-UC (max. 63 A).", fmt(ib, 2))
            } else {
                format!("{} V DC překračuje 440 V (LTN-UC 2P) – použijte DC odpojovač s pojistkami gPV/gR nebo DC jistič vyššího napětí.", js_num(s.u))
            };
            let ovv = Ov { key: ov("selBr"), val: s.sel_br.clone(), opts: br_opts.clone() };
            dev_block(&format!("-F{num}"), "DC jistič", &[row("Stav", format!("<small>{st}</small>"))], if poles.is_some() { Some(&ovv) } else { None }, &[], "", None)
        }
    };
    if let Some(c) = cs {
        let mut rows = vec![
            row("Typ", esc(&rr.cab_name)),
            row("Alternativa", "<small>2× H07V-K (třída 5) v trubce</small>"),
            row("Iz → Iz,kor", format!("{} → {} A", fmt(c.row.iz, 1), fmt(c.row.izk, 1))),
            row("Uložení", format!("<small>{}</small>", esc(E::method_label(&s.install_method)))),
        ];
        if c.up {
            rows.push(row("Předimenzováno", format!("z {} mm²", sz(c.base.s))));
        }
        reco += &dev_block(&format!("-W{num}"), "Vodič", &rows, Some(&Ov { key: ov("selCab"), val: s.sel_cab.clone(), opts: cab_opts }), &[], "", Some(&cab_pr.mul(s.length)));
    }
    ev.reco = reco;
    let mut c: Vec<Msg> = Vec::new();
    if rr.manual || cs.map(|c| c.manual).unwrap_or(false) {
        c.push(msg(if rr.ok { "info" } else { "warn" }, "Ruční volba přístrojů", if rr.ok { "Vybrané přístroje vyhovují." } else { "Vybrané přístroje nesplňují některou kontrolu." }, ""));
    }
    match br {
        Some(b) => {
            let dc = b.dc.unwrap_or(f64::NAN);
            c.push(msg(
                if dc >= s.u && b.icn >= s.ik { "ok" } else { "bad" },
                "DC napětí a vypínací schopnost",
                format!(
                    "{} {}P: DC {} V {} {} V, Icn {} kA {} {} kA",
                    b.s,
                    b.p,
                    js_num(dc),
                    if dc >= s.u { "≥" } else { "<" },
                    js_num(s.u),
                    js_num(b.icn),
                    if b.icn >= s.ik { "≥" } else { "<" },
                    fmt(s.ik, 1)
                ),
                "ČSN EN 60898-2",
            ));
            c.push(msg(if ib <= i_n { "ok" } else { "bad" }, "Ib ≤ In", format!("{} A ≤ {} A", fmt(ib, 2), js_num(i_n)), "ČSN 33 2000-4-43"));
        }
        None => c.push(msg("bad", "DC napětí a vypínací schopnost", "Není vhodný DC jistič v databázi.", "ČSN EN 60898-2")),
    }
    match cs {
        Some(cc) => {
            c.push(msg(if i_n <= cc.row.izk { "ok" } else { "bad" }, "In ≤ Iz,kor", format!("{} A ≤ {} A", fmt(i_n, 1), fmt(cc.row.izk, 1)), "ČSN 33 2000-4-43"));
            c.push(msg(
                if cc.row.du <= s.max_drop { "ok" } else { "bad" },
                "Úbytek napětí DC",
                format!("ΔU = 2·I·L·ρ/(S·U) = {} % ≤ {} %", fmt(cc.row.du, 2), fmt(s.max_drop, 1)),
                "ČSN 33 2000-5-52, 525",
            ));
        }
        None => c.push(msg("bad", "Vodič", "Žádný průřez do 120 mm² nevyhovuje.", "ČSN 33 2000-5-52")),
    }
    c.push(msg("info", "Polarita a oblouk", "DC oblouk nemá průchod nulou – jen přístroje s DC jmenovitými hodnotami; LTN-UC je polarizovaný.", "ČSN EN 60898-2"));
    if s.u <= 60.0 {
        c.push(msg("info", "SELV / PELV", "Do 60 V DC lze řešit jako SELV/PELV při bezpečném zdroji.", "ČSN 33 2000-4-41, 414"));
    }
    let mut bom = Vec::new();
    if let Some(b) = br {
        bom.push(bl(format!("-F{num}"), format!("DC jistič {}{} {}P, {} V DC", b.ch, js_num(b.in_), b.p, js_num(b.dc.unwrap_or(f64::NAN))), &b.m, &b.code, &b.ord, 1.0, "ks", rr.pr.as_ref(), &b.ver));
    }
    if cs.is_some() {
        bom.push(bl(format!("-W{num}"), format!("Kabel {}", rr.cab_name), "—", &rr.cab_name, "", s.length, "m", Some(&cab_pr), ""));
    }
    ev.ib = ib;
    ev.p = ib * s.u / 1e3;
    ev.pass = rr.ok;
    ev.set_msgs(c);
    ev.norm = norm_table(&rr.base, "", "2X", "industrial", s.up_cable);
    ev.bom = bom;
    ev.short = Short { prot: br.map(|b| format!("{}{} {}P DC", b.ch, js_num(b.in_), b.p)).unwrap_or("—".into()), rcd: "—".into(), cab: rr.cab_name.clone(), du: cs.map(|c| c.row.du) };
    ev.dc = Some(rr);
    ev
}

/// `Number(s)` z JavaScriptu pro text (prázdný = 0).
pub fn js_number(s: &str) -> f64 {
    let t = s.trim();
    if t.is_empty() {
        return 0.0;
    }
    t.parse::<f64>().ok().filter(|_| !t.contains(|c: char| c.is_alphabetic() && c != 'e' && c != 'E') || t == "Infinity" || t == "-Infinity").unwrap_or(f64::NAN)
}

/// Strana AC střídače FV elektrárny jako AC obvod (`acSide`).
pub fn pv_ac_side(db: &Db, p: &Project, s: &Item) -> AcS {
    let mut i = Item::blank("ac", "general");
    i.network = s.ac_net.clone();
    i.load_type = "general".into();
    i.current_mode = "calc".into();
    i.power = s.pac;
    i.ib_manual = 10.0;
    i.cosphi = 1.0;
    i.eta = 0.9;
    i.dc_kind = if s.inv_iso == "noiso" { "smooth" } else { "pulse" }.into();
    i.length = s.ac_len;
    i.install_method = "C".into();
    i.temp = 30.0;
    i.grouping = 1.0;
    i.humidity = "normal".into();
    i.cable_family = "CYKY".into();
    i.max_drop = 5.0;
    i.prot = "mcb".into();
    i.trip_char = "B".into();
    i.ik = if s.ik.is_nan() { p.ik } else { s.ik };
    i.zs0 = p.zs0;
    i.rcd_demand = if s.inv_iso == "none" { "no" } else { "30mA" }.into();
    i.up_cable = s.up_cable;
    i.up_breaker = false;
    AcS { i, earth: p.earth.clone(), ra: p.ra, category: p.category.clone(), mfr_mode: p.mfr_mode.clone(), manufacturer: db.fix_mfr(&p.manufacturer, "mcb") }
}

pub fn eval_pv(db: &Db, p: &Project, it: &Item) -> Ev {
    let s = it;
    let num = js_num(it.num);
    let min_s = js_number(&s.min_s);
    let r = E::pv(&PvIn {
        ns: s.ns,
        np: s.np,
        voc: s.voc,
        vmp: s.vmp,
        imp: s.imp,
        isc: s.isc,
        pmax: s.pmax,
        beta_voc: s.beta_voc,
        tmin: s.tmin,
        tcell: s.tcell,
        tamb: s.tamb,
        irm: s.irm,
        l: s.l,
        lmain: s.lmain,
        grouping: s.grouping,
        min_s,
        max_drop: s.max_drop,
    });
    let ok_voc = r.voc_max <= s.udc_max.min(s.umod).min(1500.0);
    let ok_min = r.vmp_min >= s.mppt_min;
    let ok_max = r.vmp_max <= s.mppt_max;
    let ok_i = r.i_arr <= s.idc_max;
    let mut ci = (r.ci + s.up_cable as usize).min(r.cab.len() - 1);
    let mut manual = false;
    if !s.sel_cab.is_empty() {
        if let Some(j) = r.cab.iter().position(|x| js_num(x.s) == s.sel_cab) {
            ci = j;
            manual = true;
        }
    }
    let cab = r.cab[ci].clone();
    let cab_ok = cab.izk >= r.req_i && cab.du <= s.max_drop && cab.s >= min_s;
    let dc_ok = ok_voc && ok_min && ok_max && ok_i && cab_ok && (!r.fuse_needed || r.fuse.is_some());
    let ac_side = pv_ac_side(db, p, s);
    let ac = compute_ac(db, &ac_side);
    let ar = ac.r.as_ref();
    let mut ev = Ev::new("pv");
    ev.kpis = kv("Výkon pole", &format!("{} kWp", fmt(r.pdc / 1000.0, 2)), &format!("{}×{} · DC/AC {}", js_num(s.ns), js_num(s.np), fmt(r.pdc / 1000.0 / s.pac.max(0.1), 2)), false)
        + &kv("Voc,max", &format!("{} V", fmt(r.voc_max, 0)), &format!("při {} °C", js_num(s.tmin)), true)
        + &kv("Vmp min–max", &format!("{}–{} V", fmt(r.vmp_min, 0), fmt(r.vmp_max, 0)), &format!("MPPT {}–{}", js_num(s.mppt_min), js_num(s.mppt_max)), false)
        + &kv("Proud stringu", &format!("{} A", fmt(r.isc_str, 2)), "1,25·Isc", false)
        + &kv("Stringový kabel", &format!("{} mm²", sz(cab.s)), &format!("H1Z2Z2-K{}", if ci > r.ci { " · +1" } else { "" }), true)
        + &ar.map(|a| kv("AC vývod", &format!("{}{} {}P", a.br.d.ch, js_num(a.br.d.in_), a.br.d.p), &format!("{} · Ib {} A", a.cab.name, fmt(ac.ib, 1)), true)).unwrap_or_default();
    ev.meters = meter("Voc,max / Udc,max", r.voc_max, s.udc_max, &format!("{} %", fmt(r.voc_max / s.udc_max * 100.0, 0)))
        + &meter("Proud pole / max. vstup", r.i_arr, s.idc_max, &format!("{} %", fmt(r.i_arr / s.idc_max * 100.0, 0)))
        + &meter("Úbytek DC / limit", cab.du, s.max_drop, &format!("{} %", fmt(cab.du, 2)));
    let mut c: Vec<Msg> = Vec::new();
    if manual {
        c.push(msg(if cab_ok { "info" } else { "warn" }, "Ruční volba kabelu", if cab_ok { "Zvolený průřez vyhovuje." } else { "Zvolený průřez nevyhovuje." }, ""));
    }
    c.push(msg(
        if ok_voc { "ok" } else { "bad" },
        "Maximální napětí stringu",
        format!("Voc,max = {}·{}·(1 + {}/100·({} − 25)) = {} V ≤ {} V", js_num(s.ns), fmt(s.voc, 2), fmt(s.beta_voc, 2), js_num(s.tmin), fmt(r.voc_max, 0), js_num(s.udc_max.min(s.umod))),
        "IEC 62548, 7.2",
    ));
    c.push(msg(if ok_min { "ok" } else { "warn" }, "MPPT – minimum", format!("Vmp při {} °C = {} V ≥ {} V", js_num(s.tcell), fmt(r.vmp_min, 0), js_num(s.mppt_min)), "datasheet střídače"));
    c.push(msg(if ok_max { "ok" } else { "warn" }, "MPPT – maximum", format!("Vmp při {} °C = {} V ≤ {} V", js_num(s.tmin), fmt(r.vmp_max, 0), js_num(s.mppt_max)), "datasheet střídače"));
    c.push(msg(if ok_i { "ok" } else { "bad" }, "Proud do MPPT", format!("{} × 1,25·Isc = {} A ≤ {} A", js_num(s.np), fmt(r.i_arr, 2), js_num(s.idc_max)), "datasheet střídače"));
    c.push(msg(
        if r.fuse_needed {
            if r.fuse.is_some() {
                "warn"
            } else {
                "bad"
            }
        } else {
            "ok"
        },
        "Stringové pojistky",
        if r.fuse_needed {
            match r.fuse {
                Some(f) => format!("Nutné: (Np−1)·1,25·Isc = {} A > IRM {} A → gPV {} A", fmt((s.np - 1.0) * r.isc_str, 1), js_num(s.irm), js_num(f)),
                None => "Nutné, ale žádná velikost gPV nesplní 1,5·Isc ≤ In ≤ min(2,4·Isc; IRM).".into(),
            }
        } else {
            format!("Nevyžadují se (Np = {})", js_num(s.np))
        },
        "ČSN 33 2000-7-712, IEC 62548",
    ));
    c.push(msg(
        if cab.izk >= r.req_i { "ok" } else { "bad" },
        "Zatížitelnost H1Z2Z2-K",
        format!("Iz,kor = {} A (kθ {}) ≥ {} A", fmt(cab.izk, 1), fmt(r.kta, 2), fmt(r.req_i, 1)),
        "ČSN EN 50618, tab. A.3",
    ));
    c.push(msg(if cab.du <= s.max_drop { "ok" } else { "warn" }, "Úbytek na stringu", format!("{} % ≤ {} % (Imp, 2·L)", fmt(cab.du, 2), fmt(s.max_drop, 1)), "doporučení ≤ 1 %"));
    c.push(match ar {
        Some(a) => msg(
            if a.pass { "ok" } else { "bad" },
            "AC vývod střídače",
            if a.pass {
                format!("{} · {} · ΔU {} % – jistič, RCD i kabel vyhovují.", a.br.d.code, a.cab.name, fmt(a.cab.r.du, 2))
            } else {
                "Některá kontrola AC vývodu nevyhovuje (Ib/In, Iz, ΔU, Icn nebo RCD).".into()
            },
            "ČSN 33 2000-4-43",
        ),
        None => msg("bad", "AC vývod střídače", "AC vývod nelze navrhnout.", ""),
    });
    c.push(msg(
        "info",
        "RCD a DC složka",
        match s.inv_iso.as_str() {
            "noiso" => "Střídač může dodávat hladký DC poruchový proud → RCD typ B.",
            "iso" => "Výrobce deklaruje, že střídač nedodává hladký DC → postačí typ A.",
            _ => "RCD není vyžadován – ověřte deklaraci výrobce střídače.",
        },
        "ČSN 33 2000-7-712, 712.531.3.101",
    ));
    let pv_row = |sz_: f64| db.cables.iter().find(|x| x.fam == "PV" && x.s == sz_);
    let ov = |k: &str| format!("{}:{}", it.id, k);
    let cab_opts = opt_list(
        &s.sel_cab,
        &vec![("H1Z2Z2-K 1×S".to_string(), r.cab.iter().map(|x| (js_num(x.s), format!("1×{} mm² · Iz,kor {} A · ΔU {} %", sz(x.s), fmt(x.izk, 1), fmt(x.du, 2)))).collect())],
        AUTO_LABEL,
        "",
    );
    let str_pr = pv_row(cab.s).map(|c| db.cable_price(c)).unwrap_or_else(Pr::none);
    let ul = (r.voc_max / 100.0).ceil() * 100.0;
    let ucpv = (r.voc_max / 50.0).ceil() * 50.0;
    let mut reco = {
        let mut rows = vec![
            row("Typ", format!("H1Z2Z2-K 1×{}", sz(cab.s))),
            row("Norma", "<small>ČSN EN 50618, 1,5 kV DC, 120 °C, třída 5</small>"),
            row("Iz (60 °C) → Iz,kor", format!("{} → {} A", js_num(cab.iz), fmt(cab.izk, 1))),
            row("Délka", format!("{} × 2 × {} m = {} m", js_num(s.np), js_num(s.l), fmt(2.0 * s.l * s.np, 0))),
        ];
        if ci > r.ci {
            rows.push(row("Předimenzováno", format!("z {} mm²", sz(r.cab[r.ci].s))));
        }
        let pc = pv_row(cab.s).map(|c| c.fam.clone()).unwrap_or_default();
        let its: Vec<DsOf> = if pv_row(cab.s).is_some() { vec![DsOf::Fam(&pc)] } else { vec![] };
        dev_block(&format!("-W{num}.1"), "Stringový kabel", &rows, Some(&Ov { key: ov("selCab"), val: s.sel_cab.clone(), opts: cab_opts }), &its, "", Some(&str_pr.mul(2.0 * s.l * s.np)))
    };
    let mut mm: Option<PvCab> = None;
    if let Some(main) = &r.main {
        let mi = (r.mi + s.up_cable as usize).min(main.len() - 1);
        let m = main[mi].clone();
        reco += &dev_block(
            &format!("-W{num}.2"),
            "Hlavní DC kabel",
            &[
                row("Typ", format!("H1Z2Z2-K 1×{}", sz(m.s))),
                row("I / Iz,kor", format!("{} / {} A", fmt(r.i_arr, 1), fmt(m.izk, 1))),
                row("ΔU", format!("{} %", fmt(m.du, 2))),
                row("Délka", format!("2 × {} m", js_num(s.lmain))),
            ],
            None,
            &[],
            "",
            None,
        );
        mm = Some(m);
    }
    {
        let mut rows = vec![row(
            "Volba",
            if r.fuse_needed {
                match r.fuse {
                    Some(f) => format!("gPV {} A, 10×38, ≥ {} V DC", js_num(f), js_num(ul)),
                    None => "<span class=\"tag bad\">nelze zvolit</span>".into(),
                }
            } else {
                "<small>nevyžadují se</small>".into()
            },
        )];
        if r.fuse_needed {
            rows.push(row("Počet", format!("+ i − pól, {} ks", js_num(s.np * 2.0))));
        }
        reco += &dev_block(&format!("-F{num}.1"), "Stringové pojistky gPV", &rows, None, &[], "", None);
    }
    reco += &dev_block(
        &format!("-Q{num}.1"),
        "DC odpojovač",
        &[row("Napětí / proud", format!("≥ {} V DC · ≥ {} A", js_num(ul), js_num(r.i_arr.ceil()))), row("Kategorie", "DC-PV2 (ČSN EN 60947-3)")],
        None,
        &[],
        "",
        None,
    );
    reco += &dev_block(
        &format!("-F{num}.2"),
        "Přepěťová ochrana DC",
        &[row("Typ", format!("SPD T2, Ucpv ≥ {} V", js_num(ucpv))), row("Norma", "<small>ČSN EN 61643-31; T1+T2 při hromosvodu bez dostatečné vzdálenosti (ČSN EN 62305-3)</small>")],
        None,
        &[],
        "",
        None,
    );
    if let Some(a) = ar {
        reco += &dev_block(
            &format!("-F{num}"),
            &format!("Jistič AC · {} {}", a.br.d.m, a.br.d.s),
            &[row("Typové číslo", esc(&a.br.d.code)), row("Parametry", format!("{}P · {}{} · Ib {} A", a.br.d.p, a.br.d.ch, js_num(a.br.d.in_), fmt(ac.ib, 1)))],
            None,
            &[DsOf::Dev(&a.br.d)],
            "",
            Some(&a.br.pr),
        );
        if a.has_r {
            let mut rows = vec![row("Typové číslo", esc(&a.rc.d.code)), row("Parametry", format!("{} A · 30 mA · typ {}", js_num(a.rc.d.in_), a.rc.d.t))];
            if !a.rc.note.is_empty() {
                rows.push(row("Poznámka", format!("<small>{}</small>", esc(&a.rc.note))));
            }
            reco += &dev_block(&format!("-Q{num}"), &format!("RCD · {}", a.rc.d.m), &rows, None, &[DsOf::Dev(&a.rc.d)], "", Some(&a.rc.pr));
        } else if a.rc.kind == RcK::Missing {
            reco += &dev_block(&format!("-Q{num}"), "RCD", &[row("Stav", format!("<span class=\"tag bad\">typ {} není v databázi</span>", esc(ac.req.t)))], None, &[], "", None);
        }
        reco += &dev_block(
            &format!("-W{num}"),
            "AC kabel",
            &[row("Typ", esc(&a.cab.name)), row("Iz,kor / ΔU", format!("{} A · {} %", fmt(a.cab.r.izk, 1), fmt(a.cab.r.du, 2))), row("Délka", format!("{} m", js_num(s.ac_len)))],
            None,
            &[DsOf::Fam(&a.cab.fam)],
            "",
            Some(&a.cab.pr.mul(s.ac_len)),
        );
    }
    ev.reco = reco;
    let mut bom = vec![
        bl(format!("-G{num}"), format!("FV panel {} Wp (dle zvoleného typu)", js_num(s.pmax)), "—", &format!("FV panel {} Wp", js_num(s.pmax)), "", s.ns * s.np, "ks", None, "obecné"),
        bl(format!("-W{num}.1"), format!("Solární kabel H1Z2Z2-K 1×{}", sz(cab.s)), "—", &format!("H1Z2Z2-K 1x{}", sz(cab.s)), "", 2.0 * s.l * s.np, "m", Some(&str_pr), ""),
    ];
    if let Some(m) = &mm {
        let pr = pv_row(m.s).map(|c| db.cable_price(c)).unwrap_or_else(Pr::none);
        bom.push(bl(format!("-W{num}.2"), format!("Solární kabel H1Z2Z2-K 1×{}", sz(m.s)), "—", &format!("H1Z2Z2-K 1x{}", sz(m.s)), "", 2.0 * s.lmain, "m", Some(&pr), ""));
    }
    if let (true, Some(f)) = (r.fuse_needed, r.fuse) {
        bom.push(bl(
            format!("-F{num}.1"),
            format!("Pojistková vložka gPV {} A 10×38, ≥ {} V DC (+ odpínač)", js_num(f), js_num(ul)),
            "—",
            &format!("gPV {} A 10x38", js_num(f)),
            "",
            2.0 * s.np,
            "ks",
            None,
            "obecné",
        ));
    }
    bom.push(bl(format!("-F{num}.2"), format!("Přepěťová ochrana DC T2, Ucpv ≥ {} V", js_num(ucpv)), "—", &format!("SPD T2 DC {} V", js_num(ucpv)), "", 1.0, "ks", None, "obecné"));
    bom.push(bl(
        format!("-Q{num}.1"),
        format!("DC odpojovač DC-PV2 ≥ {} V, ≥ {} A", js_num(ul), js_num(r.i_arr.ceil())),
        "—",
        &format!("DC odpojovač {} V {} A", js_num(ul), js_num(r.i_arr.ceil())),
        "",
        1.0,
        "ks",
        None,
        "obecné",
    ));
    bom.push(bl(format!("-U{num}"), format!("Střídač {} kW AC (dle zvoleného typu)", fmt(s.pac, 1)), "—", &format!("Střídač {} kW", fmt(s.pac, 1)), "", 1.0, "ks", None, "obecné"));
    if let Some(a) = ar {
        bom.extend(ac_bom_lines(a, &ac_side, &num));
    }
    ev.ib = ac.ib;
    ev.p = s.pac;
    ev.ph = net(&s.ac_net).ph;
    ev.pass = dc_ok && ar.map(|a| a.pass).unwrap_or(false);
    ev.set_msgs(c);
    ev.bom = bom;
    let sh = ar.map(|a| ac_short(Some(a)));
    ev.short = Short {
        prot: sh.as_ref().map(|x| x.prot.clone()).unwrap_or("—".into()),
        rcd: sh.as_ref().map(|x| x.rcd.clone()).unwrap_or("—".into()),
        cab: format!("H1Z2Z2-K 1×{} / {}", sz(cab.s), ar.map(|a| a.cab.name.clone()).unwrap_or("—".into())),
        du: Some(cab.du),
    };
    ev.pv = Some(PvEv { ac_side, ac, r, cab, ci, mm });
    ev
}
