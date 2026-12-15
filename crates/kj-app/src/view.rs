//! Vykreslení panelů do HTML (převod `render*` z `app.js` verze 1.6).

use crate::app::{App, BT, VIEWS};
use crate::forms::{self, Cx, Draft};
use kj_core::data::{sum_pr, Pr, St, VAT};
use kj_core::draw::{csn_fit, draw_page, no_leads, DrawOpts, Geo, PageInfo};
use kj_core::eval::{ds_links, kv, meter, msg_icon, short_msgs, src_link, tag, verdict_tag, DsOf, IC_DOC};
use kj_core::model::*;
use kj_core::prj::GRIDU;
use kj_core::summary::{bom_agg, qty, ws_agg, ws_summary_rows, Agg, PerPrj};
use kj_core::util::{czk, esc, fmt, js_num, sz};

/// Obsah všech oblastí okna.
#[derive(Clone, Default, PartialEq)]
pub struct View {
    pub tree: String,
    pub left_title: String,
    pub prj_sel: String,
    pub pal: String,
    pub doctabs: String,
    pub svg: String,
    pub view_box: String,
    pub sheet_w: f64,
    pub st_zoom: String,
    pub empty_hint: bool,
    pub verdict: String,
    pub eval_body: String,
    pub btabs: String,
    pub bbody: String,
    pub db_head: String,
    pub db_body: String,
    pub db_note: String,
    pub db_count: String,
    pub db_mfr: String,
    pub db_info: String,
    pub st_info: String,
    pub tb_prj: String,
    pub msg_badge: String,
    pub msg_badge_cls: String,
    pub imp_map: String,
    pub dlg_title: String,
    pub dlg_tabs: String,
    pub dlg_props: bool,
    pub dlg_head: String,
    pub dlg_cat: String,
    pub dlg_body: String,
    pub dlg_extra: String,
    pub dlg_info: String,
}

// ---------------------------------------------------------------- piktogramy palety

fn pic(code: &str) -> String {
    csn_fit(code, 16.0, 16.0, 26.0, 24.0, None, Some("psym"), 9.0)
}
fn pic_only(code: &str, f: &dyn Fn(&Geo) -> bool) -> String {
    csn_fit(code, 16.0, 16.0, 26.0, 24.0, Some(f), Some("psym"), 9.0)
}
fn no_text(g: &Geo) -> bool {
    !matches!(g, Geo::T { .. })
}
fn pbox(t: &str) -> String {
    pic_only("PROFEL00C6YGGA", &no_text) + &format!("<text x=\"16\" y=\"19\" text-anchor=\"middle\" class=\"psym-t\">{t}</text>")
}
/// Piktogram druhu spotřebiče (`PI`).
pub fn pi(k: &str) -> String {
    match k {
        "lamp" => pic_only("KTOBZNVR", &no_leads("KTOBZNVR")),
        "socket" => pic("PROFEL0046UDHA"),
        "heat" => pic("PROFEL00C8FB8A"),
        "hp" => pic("PROFEL00CESUOA"),
        "ev" => pbox("EV"),
        "motor" => pic("MOST3F"),
        "vfd" => pic("PROFEL00D23H8A"),
        "dc" => pbox("DC"),
        "plc" => pbox("PLC"),
        "dcm" => pic("MOSS"),
        "fan" => pic("PROFEL00CU7UAA"),
        "boiler" => pic("PROFEL00CTR61A"),
        "kotel" => pic("KOTL3F"),
        "grid" => pbox("RP"),
        "trafo" => pic("TR1FSI"),
        "psu" => pic("US1FOZ"),
        "coil" => pic("CVOBZN"),
        "pv" => "<rect x=\"4\" y=\"10\" width=\"20\" height=\"16\" class=\"psym\"/><path d=\"M4 26L24 10\" class=\"psym\"/><text x=\"6\" y=\"18\" class=\"psym-t\">PV</text><path d=\"M23 3l4 4m-2 0h2v-2M27 1l4 4m-2 0h2v-2\" class=\"psym\"/>".into(),
        _ => pic_only("PROFEL00C6YGGA", &no_text),
    }
}
pub fn pal_svg(k: &str) -> String {
    format!("<svg viewBox=\"0 0 32 32\" aria-hidden=\"true\">{}</svg>", pi(k))
}
fn ic_of(it: &Item) -> &'static str {
    match it.kind.as_str() {
        "ac" => load(&it.load_type).sym,
        "dc" => dct(&it.dc_type).sym,
        _ => "pv",
    }
}

// ---------------------------------------------------------------- ikony stromu

fn nsvg(b: &str) -> String {
    format!("<svg class=\"nav-icon\" viewBox=\"0 0 16 16\" fill=\"none\" stroke-width=\"1\" aria-hidden=\"true\">{b}</svg>")
}
const PGB: &str = "<path d=\"M2.5 1.5h7l4 4v9h-11z\" stroke=\"currentColor\"/>";
fn ic_ws() -> String {
    nsvg(
        "<path d=\"M4.5 1.5h10v10\" stroke=\"currentColor\"/><rect x=\"1.5\" y=\"4.5\" width=\"10\" height=\"10\" stroke=\"currentColor\"/><path d=\"M1.5 7.5h10M4.5 7.5v7\" stroke=\"currentColor\"/>",
    )
}
fn ic_proj() -> String {
    nsvg("<rect x=\"1.5\" y=\"1.5\" width=\"13\" height=\"13\" stroke=\"currentColor\"/><path d=\"M1.5 5.5h13M5.5 5.5v9\" stroke=\"currentColor\"/>")
}
fn ic_struct() -> String {
    nsvg("<rect x=\"1\" y=\"2\" width=\"14\" height=\"3\" fill=\"#e8b84a\"/><rect x=\"1\" y=\"6.5\" width=\"14\" height=\"3\" fill=\"#e8b84a\"/><rect x=\"1\" y=\"11\" width=\"14\" height=\"3\" fill=\"#e8b84a\"/>")
}
fn ic_loc() -> String {
    nsvg("<rect x=\"1.5\" y=\"1.5\" width=\"13\" height=\"13\" fill=\"#4f97d8\" stroke=\"#4f97d8\"/><path d=\"M5.8 1.5v13M10.2 1.5v13M1.5 5.8h13M1.5 10.2h13\" stroke=\"#1d3d5c\"/>")
}
pub fn page_ic(t: &str) -> String {
    match t {
        "AC" => nsvg(&format!("{PGB}<path d=\"M7 7v6M9.5 7v6M12 7v6\" stroke=\"#e53935\"/>")),
        "DC" => nsvg(&format!("{PGB}<path d=\"M7.5 7v6M11 7v6\" stroke=\"#e53935\"/>")),
        _ => nsvg(&format!("{PGB}<path d=\"M7 8h5M7 10h5M7 12h5\" stroke=\"#e53935\"/>")),
    }
}
const TW_O: &str = "<span class=\"tw\"><i class=\"nav-chevron is-open\"></i></span>";
const TW_C: &str = "<span class=\"tw\"><i class=\"nav-chevron\"></i></span>";
const TW_N: &str = "<span class=\"tw\"></span>";

fn view_name(t: &str) -> &'static str {
    VIEWS.iter().find(|v| v.0 == t).map(|v| v.1).unwrap_or("")
}

fn price_of_lines(ev: &kj_core::eval::Ev) -> Pr {
    if ev.bom.is_empty() {
        return Pr::none();
    }
    sum_pr(&ev.bom.iter().map(|l| l.pr.mul(l.q)).collect::<Vec<_>>())
}

fn need_sel(t: &str) -> String {
    format!("<div class=\"empty\">{}</div>", esc(t))
}

impl App {
    fn is_open(&self, k: &str, def: bool) -> bool {
        self.ui.open.get(k).copied().unwrap_or(def)
    }

    /// Vykreslí vše (`renderAll`); dialog jen tehdy, je-li `dlg_full`.
    pub fn render(&mut self, v: &mut View, dlg_full: bool) {
        self.render_page(v);
        v.pal = self.palette_html();
        v.tree = self.tree_html();
        v.left_title = match self.tab.as_str() {
            "db" => "Filtr – správa výrobků".into(),
            "upd" => "Nastavení".into(),
            _ => format!("Zakázka – {}", self.ws.name),
        };
        v.prj_sel = (0..self.ws.projects.len())
            .map(|i| format!("<option value=\"{i}\"{}>{}  {}</option>", if i == self.ws.active { " selected" } else { "" }, esc(&self.ws.pcode(i)), esc(&self.ws.projects[i].name)))
            .collect();
        v.doctabs = VIEWS
            .iter()
            .filter(|(t, _)| *t == "AC" || *t == "DC" || **t == *self.tab)
            .map(|(t, _)| format!("<button class=\"dt\" role=\"tab\" data-tab=\"{t}\" aria-selected=\"{}\">{}{}</button>", *t == self.tab, page_ic(t), esc(&self.view_label(t))))
            .collect();
        self.render_right(v);
        self.render_bottom(v);
        if self.tab == "db" {
            self.render_db(v);
        }
        v.db_info = self.db_info();
        v.db_mfr = self.db_mfr_html();
        v.imp_map = self.imp_html();
        // nástrojová lišta
        let sup = self.prj().supply_net();
        let p = self.prj();
        v.tb_prj = format!(
            "{} · {} · {}",
            sup.short.replace(" AC 50 Hz", ""),
            if p.category == "domestic" { "domovní" } else { "průmyslová" },
            if p.mfr_mode == "fixed" { p.manufacturer.clone() } else { "výrobce auto".into() }
        );
        if let Some(c) = &self.calc {
            let s = &c.sum;
            v.msg_badge = if s.err > 0 {
                s.err.to_string()
            } else if s.warn > 0 {
                s.warn.to_string()
            } else {
                String::new()
            };
            v.msg_badge_cls = if s.err > 0 { "cnt".into() } else { "cnt w".into() };
            v.st_info = format!("{} spotřebičů · {} nevyhovuje · {} chyb · {} upozornění · {}", p.items.len(), s.bad.len(), s.err, s.warn, v.db_info);
        }
        self.render_dlg(v, dlg_full);
    }

    pub fn view_label(&self, t: &str) -> String {
        if t == "AC" || t == "DC" {
            format!("={t}{}/{}", self.pcode(), view_name(t))
        } else {
            view_name(t).to_string()
        }
    }

    /// Výkres (`drawPage`).
    pub fn render_page(&mut self, v: &mut View) {
        if !self.is_page() {
            return;
        }
        let Some(calc) = &self.calc else { return };
        let date = self.date_cs();
        let multi = self.ws.projects.len() > 1;
        let info = PageInfo { ws_name: if multi { Some(&self.ws.name) } else { None }, pcode: self.pcode(), date: &date, sel: self.sel.as_deref() };
        let page = draw_page(self.prj(), calc, &self.tab, &info, DrawOpts { color: self.ui.color, grid: self.ui.grid });
        if self.ui.zoom == 0.0 {
            let ew = self.editor_w - 34.0;
            self.ui.zoom = if ew > 100.0 { (ew / (page.w * 0.5)).clamp(0.3, 3.0) } else { 1.0 };
        }
        v.view_box = page.view_box();
        v.svg = page.svg;
        v.sheet_w = (page.w * 0.5 * self.ui.zoom).round();
        v.st_zoom = format!("Zoom {} %", (self.ui.zoom * 100.0).round());
        v.empty_hint = !self.prj().items.iter().any(|x| page_of(x) == self.tab);
        let _ = GRIDU;
    }

    pub fn palette_html(&self) -> String {
        let p = self.prj();
        let sup3 = net(&p.supply).ph == 3;
        let mut groups: Vec<(&str, Vec<(String, String, String, &str)>)> = Vec::new();
        groups.push((
            "Spotřebiče AC",
            LOAD.iter()
                .filter(|v| v.cats.contains(&p.category.as_str()))
                .map(|v| {
                    let d = acdef(v.key);
                    (format!("ac:{}", v.key), v.label.to_string(), format!("{} · {} kW (výchozí)", if d.net == 3 && sup3 { "3f" } else { "1f" }, fmt(d.power, 1)), v.sym)
                })
                .collect(),
        ));
        groups.push(("Spotřebiče DC", DCT.iter().map(|v| (format!("dc:{}", v.key), v.label.to_string(), format!("{} V DC · {} W (výchozí)", js_num(v.u), js_num(v.power)), v.sym)).collect()));
        groups.push(("Zdroje", vec![("pv:pv".into(), "FV elektrárna".into(), "string, DC ochrany, střídač, AC vývod".into(), "pv")]));
        groups
            .iter()
            .map(|(g, l)| {
                format!(
                    "<div class=\"palg\"><h4>{}</h4>{}</div>",
                    esc(g),
                    l.iter()
                        .map(|(key, lab, sub, ic)| format!(
                            "<button class=\"pali\" draggable=\"true\" data-add=\"{key}\" title=\"Klepnutím vložit, tažením umístit\">{}<span>{}<small>{}</small></span></button>",
                            pal_svg(ic),
                            esc(lab),
                            esc(sub)
                        ))
                        .collect::<String>()
                )
            })
            .collect()
    }

    /// Strom zakázky (`renderTree`).
    pub fn tree_html(&self) -> String {
        let q = self.flt_val.trim().to_lowercase();
        let fk = self.flt_kind.as_str();
        let ok_f = |it: &Item| {
            let kind_ok = fk.is_empty() || if fk == "bad" { self.ev(&it.id).map(|e| !e.pass).unwrap_or(false) } else { it.kind == fk };
            kind_ok && (q.is_empty() || format!("{} {} {}", bmk_of(it), it.name, label_of(it)).to_lowercase().contains(&q))
        };
        let pad = |l: usize| format!("style=\"padding-left:{}px\"", 4 + l * 16);
        let node = |l: usize, key: &str, open: bool, ic: &str, lab: &str, attrs: &str, cls: &str, extra: &str| {
            format!(
                "<div class=\"tn{cls}\" role=\"treeitem\" aria-expanded=\"{}\" {} {attrs}>{}{ic}<span class=\"tl\">{lab}</span>{extra}</div>",
                if key.is_empty() { String::new() } else { open.to_string() },
                pad(l),
                if key.is_empty() { TW_N.to_string() } else { format!("<span class=\"twb\" data-tw=\"{key}\">{}</span>", if open { TW_O } else { TW_C }) }
            )
        };
        let row = |it: &Item, l: usize| {
            let ev = self.ev(&it.id);
            format!(
                "<div class=\"tn ti{}\" role=\"treeitem\" data-pick=\"{}\" {}>{TW_N}{}<span class=\"tl\"><span class=\"c\">{}</span> {}</span><span class=\"st {}\">{}</span></div>",
                if self.sel.as_deref() == Some(&it.id) { " on" } else { "" },
                it.id,
                pad(l),
                pal_svg(ic_of(it)),
                esc(&bmk_of(it)),
                esc(&it.name),
                if ev.map(|e| e.pass).unwrap_or(false) { "ok" } else { "bad" },
                match ev {
                    Some(e) if e.pass => "✓",
                    Some(_) => "✕",
                    None => "",
                }
            )
        };
        let ws = &self.ws;
        let mut h = node(0, "ws", self.is_open("ws", true), &ic_ws(), &format!("<b>{}</b>", esc(&ws.name)), "data-wsn=\"1\"", "", &format!("<small>{} proj.</small>", ws.projects.len()));
        if self.is_open("ws", true) {
            for (pi, p) in ws.projects.iter().enumerate() {
                let act = pi == ws.active;
                let kp = format!("p:{}", p.id);
                let op = self.is_open(&kp, act);
                let n_ac = p.items.iter().filter(|x| page_of(x) == "AC").count();
                let n_dc = p.items.len() - n_ac;
                let st = match (&self.calc, act) {
                    (Some(c), true) => format!(
                        "<span class=\"st {}\">{}</span>",
                        if c.sum.bad.is_empty() { "ok" } else { "bad" },
                        if p.items.is_empty() {
                            ""
                        } else if c.sum.bad.is_empty() {
                            "✓"
                        } else {
                            "✕"
                        }
                    ),
                    _ => String::new(),
                };
                h += &node(1, &kp, op, &ic_proj(), &format!("{}  {}", esc(&ws.pcode(pi)), esc(&p.name)), &format!("data-prj=\"{pi}\""), if act { " tpj act" } else { " tpj" }, &st);
                if !op {
                    continue;
                }
                for (t, code, lab, n) in [("AC", "=AC", "Střídavý rozvod", n_ac), ("DC", "=DC", "Stejnosměrný rozvod", n_dc)] {
                    let ks = format!("s:{}:{t}", p.id);
                    let os = self.is_open(&ks, true);
                    let kg = format!("g:{}:{t}", p.id);
                    let og = self.is_open(&kg, act);
                    h += &node(2, &ks, os, &ic_struct(), &format!("{code}  {lab}"), "", "", "");
                    if !os {
                        continue;
                    }
                    let on = act && self.tab == t;
                    h += &node(
                        3,
                        if act && n > 0 { &kg } else { "" },
                        og,
                        &page_ic(t),
                        &format!("{} <small>({n})</small>", esc(view_name(t))),
                        &format!("data-ptab=\"{pi}:{t}\""),
                        &format!(" tp{}", if on { " on" } else { "" }),
                        "",
                    );
                    if act && og {
                        for it in p.items.iter().filter(|x| page_of(x) == t && ok_f(x)) {
                            h += &row(it, 4);
                        }
                    }
                }
            }
        }
        h += &node(0, "kd", self.is_open("kd", true), &ic_loc(), "Kmenová data", "", "", "");
        if self.is_open("kd", true) {
            for t in ["db", "upd"] {
                h += &node(1, "", false, &page_ic(t), &esc(view_name(t)), &format!("data-tab=\"{t}\""), &format!(" tp{}", if self.tab == t { " on" } else { "" }), "");
            }
        }
        h
    }

    /// Pravý panel (`renderRight`).
    pub fn render_right(&self, v: &mut View) {
        let Some(calc) = &self.calc else { return };
        let s = &calc.sum;
        let p = self.prj();
        let sup = p.supply_net();
        let n = p.items.len();
        v.verdict = if n == 0 {
            String::new()
        } else if !s.bad.is_empty() {
            format!("<span class=\"tag bad\">{} nevyhovuje</span>", s.bad.len())
        } else {
            "<span class=\"tag ok\">vyhovuje</span>".into()
        };
        let phs: Vec<usize> = if sup.ph == 3 { vec![0, 1, 2] } else { vec![0] };
        let vals: Vec<f64> = phs.iter().map(|&i| s.lph[i]).collect();
        let mx = vals.iter().cloned().fold(f64::NEG_INFINITY, f64::max);
        let mn = vals.iter().cloned().fold(f64::INFINITY, f64::min);
        let asym = if mx != 0.0 { (mx - mn) / mx * 100.0 } else { 0.0 };
        let main = match s.main_in {
            Some(m) if !s.ac.is_empty() => format!("{} {} A", if sup.ph == 3 { "3P" } else { "1P" }, js_num(m)),
            _ => "—".into(),
        };
        let mut h = format!("<div class=\"pgc\">Projekt {} – souhrn</div><div class=\"pg\">", esc(&self.pcode()))
            + &kv("Spotřebiče", &format!("{} AC · {} DC · {} FV", s.ac.len(), s.dc.len(), s.pvs.len()), "", false)
            + &kv("Instalovaný příkon AC", &format!("{} kW", fmt(s.pac, 2)), &format!("β {} → {} kW", fmt(s.beta, 2), fmt(s.pac * s.beta, 2)), false)
            + &(if s.pvs.is_empty() { String::new() } else { kv("FV výkon (AC)", &format!("{} kW", fmt(s.ppv, 1)), "", false) })
            + &kv("Hlavní jistič", &main, "orientačně, bez selektivity", true)
            + &s.groups
                .iter()
                .filter(|g| !g.items.is_empty())
                .map(|g| kv(&format!("DC přípojnice {} V", js_num(g.u)), &format!("{} A", fmt(g.i, 1)), &format!("zdroj ≥ {} A", fmt(g.src, 1)), false))
                .collect::<String>()
            + &kv(
                "Cena celkem s DPH",
                &czk(s.tot.vat),
                match s.tot.st {
                    St::Verified => "ověřené ceny",
                    St::Estimate => "obsahuje odhady",
                    _ => "některá cena chybí",
                },
                true,
            )
            + "</div>";
        if !s.ac.is_empty() {
            let mi = s.main_in.unwrap_or(1.0);
            h += &format!(
                "<div class=\"meters\">{}</div>{}",
                phs.iter()
                    .map(|&i| {
                        let ph = ["L1", "L2", "L3"][i];
                        meter(
                            &format!("Fáze {ph} (Ib·β)"),
                            s.lph[i] * s.beta,
                            if s.main_in.is_some() { mi } else { 1.0 },
                            &format!("{} A{}", fmt(s.lph[i] * s.beta, 1), s.main_in.map(|m| format!(" / {} A", js_num(m))).unwrap_or_default()),
                        )
                    })
                    .collect::<String>(),
                if sup.ph == 3 { format!("<div class=\"mfr\">Nesymetrie fází {} % (z proudů Ib bez β)</div>", fmt(asym, 0)) } else { String::new() }
            );
        }
        h += "<div class=\"pgc\">Vybraný spotřebič</div>";
        match self.sel.as_deref().and_then(|id| self.item(id).zip(self.ev(id))) {
            Some((it, ev)) => {
                h += &format!(
                    "<div class=\"sel-head\">{}<span class=\"bmk\">{}</span><b>{}</b><span class=\"sp\"></span>{}<button class=\"ib\" data-act=\"props\" title=\"Vlastnosti (Enter)\">✎</button></div><div class=\"pg\">{}</div><div class=\"meters\">{}</div>{}{}{}",
                    pal_svg(ic_of(it)).replacen("<svg", "<svg width=\"20\" height=\"20\"", 1),
                    esc(&bmk_of(it)),
                    esc(&it.name),
                    verdict_tag(ev.pass),
                    ev.kpis,
                    ev.meters,
                    if ev.mfr.is_empty() { String::new() } else { format!("<div class=\"mfr\">{}</div>", ev.mfr) },
                    short_msgs(&ev.msgs),
                    ev.reco
                );
            }
            None => {
                h += &format!(
                    "<div class=\"empty\">{}</div>",
                    if n > 0 {
                        "Klepnutím na spotřebič ve výkresu, ve stromu nebo v seznamu zobrazíte jeho vyhodnocení, navržené přístroje s datasheety a ruční volbu. Dvojklikem otevřete vlastnosti."
                    } else {
                        "Projekt je prázdný – vložte spotřebiče z karty Vložit nebo z Centra vkládání."
                    }
                );
            }
        }
        v.eval_body = h;
    }

    /// Dolní panel (`renderBottom`).
    pub fn render_bottom(&self, v: &mut View) {
        let Some(calc) = &self.calc else { return };
        let s = &calc.sum;
        let p = self.prj();
        let cur = self.ui.btab.as_str();
        v.btabs = BT
            .iter()
            .map(|(id, l)| {
                let cnt = match *id {
                    "msg" => {
                        if s.err > 0 {
                            format!("<span class=\"cnt\">{}</span>", s.err)
                        } else if s.warn > 0 {
                            format!("<span class=\"cnt w\">{}</span>", s.warn)
                        } else {
                            "<span class=\"cnt o\">0</span>".into()
                        }
                    }
                    "list" => format!("<span class=\"cnt o\">{}</span>", p.items.len()),
                    _ => String::new(),
                };
                format!("<button class=\"bt\" data-bt=\"{id}\" aria-selected=\"{}\">{}{cnt}</button>", *id == cur, esc(l))
            })
            .collect::<String>()
            + "<span class=\"sp\"></span><button class=\"bt bx\" data-act=\"bclose\" title=\"Zavřít panel\" aria-label=\"Zavřít panel\">✕</button>";
        let sel = self.sel.as_deref().and_then(|id| self.ev(id));
        v.bbody = match cur {
            "msg" => {
                let mut rows: Vec<(&Item, &kj_core::eval::Msg)> = Vec::new();
                for (i, x) in p.items.iter().enumerate() {
                    for m in &calc.ev[i].msgs {
                        if !self.ui.only_bad || m.cls == "bad" || m.cls == "warn" {
                            rows.push((x, m));
                        }
                    }
                }
                let sev = |c: &str| match c {
                    "bad" => 0,
                    "warn" => 1,
                    "info" => 2,
                    _ => 3,
                };
                rows.sort_by_key(|r| sev(r.1.cls));
                let body: String = rows
                    .iter()
                    .map(|(x, m)| {
                        format!(
                            "<tr><td class=\"ic\"><span class=\"mi {}\">{}</span></td><td class=\"who\" data-pick=\"{}\">{} {}</td><td><b>{}</b></td><td>{}</td><td class=\"std\">{}</td></tr>",
                            m.cls,
                            msg_icon(m.cls),
                            x.id,
                            esc(&bmk_of(x)),
                            esc(&x.name),
                            esc(&m.t),
                            esc(&m.p),
                            esc(&m.std)
                        )
                    })
                    .collect();
                format!(
                    "<div class=\"btool\"><label class=\"rcheck\"><input type=\"checkbox\" id=\"onlyBad\"{}> Jen chyby a upozornění</label><span class=\"sp\"></span><span class=\"faint\">{} chyb · {} upozornění · {} spotřebičů</span></div>\n    <table class=\"msg\"><thead><tr><th></th><th>Spotřebič</th><th>Kontrola</th><th>Popis</th><th>Norma</th></tr></thead><tbody>{}</tbody></table>",
                    if self.ui.only_bad { " checked" } else { "" },
                    s.err,
                    s.warn,
                    p.items.len(),
                    if body.is_empty() { "<tr><td colspan=\"5\" class=\"empty\">Žádné zprávy.</td></tr>".to_string() } else { body }
                )
            }
            "list" => {
                let body: String = p
                    .items
                    .iter()
                    .enumerate()
                    .map(|(i, x)| {
                        let e = &calc.ev[i];
                        let sh = &e.short;
                        let pr = price_of_lines(e);
                        let conn = if x.kind == "dc" { format!("{} V DC", js_num(x.u)) } else { net(if x.kind == "pv" { &x.ac_net } else { &x.network }).short.to_string() };
                        let ph = if x.kind == "dc" { "L+ / L−".to_string() } else if e.phase == "L1L2L3" { "L1–L3".into() } else { esc(&e.phase) };
                        format!(
                            "<tr data-sel=\"{id}\" class=\"{}\"><td class=\"c\">{}</td><td>{}</td><td>{}</td><td>{}</td><td>{ph}</td><td class=\"r num\">{}</td><td class=\"r num\">{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{}</td><td class=\"r num\">{}</td><td>{}</td><td class=\"r num\">{}</td><td class=\"num\"><button class=\"ib\" data-iact=\"props\" data-iid=\"{id}\" title=\"Vlastnosti\">✎</button> <button class=\"ib\" data-iact=\"dup\" data-iid=\"{id}\" title=\"Duplikovat\">⧉</button> <button class=\"ib\" data-iact=\"del\" data-iid=\"{id}\" title=\"Odstranit\">✕</button></td></tr>",
                            if self.sel.as_deref() == Some(&x.id) { "on" } else { "" },
                            esc(&bmk_of(x)),
                            esc(&x.name),
                            esc(&label_of(x)),
                            esc(&conn),
                            fmt(e.p, 2),
                            fmt(e.ib, 1),
                            esc(&sh.prot),
                            esc(&sh.rcd),
                            esc(&sh.cab),
                            fmt(if x.kind == "pv" { x.ac_len } else { x.length }, 0),
                            sh.du.map(|d| format!("{} %", fmt(d, 2))).unwrap_or_else(|| "—".into()),
                            verdict_tag(e.pass),
                            czk(pr.vat),
                            id = x.id
                        )
                    })
                    .collect();
                format!(
                    "<div class=\"btool\"><button class=\"btn\" data-act=\"pal\">Komponenty</button><button class=\"btn\" data-act=\"drawing\">{}</button><span class=\"faint\">Klepnutím vyberete, dvojklikem otevřete vlastnosti. Spotřebiče lze vkládat a upravovat i se skrytým výkresem.</span></div>\n    <table class=\"grid\"><thead><tr><th>BMK</th><th>Popis</th><th>Druh</th><th>Připojení</th><th>Fáze</th><th class=\"r\">P [kW]</th><th class=\"r\">Ib [A]</th><th>Jištění</th><th>Chránič</th><th>Kabel</th><th class=\"r\">L [m]</th><th class=\"r\">ΔU</th><th>Stav</th><th class=\"r\">Cena s DPH</th><th></th></tr></thead><tbody>{}</tbody></table>",
                    if self.ui.drawing { "Skrýt výkres" } else { "Zobrazit výkres" },
                    if body.is_empty() { "<tr><td colspan=\"15\" class=\"empty\">Projekt neobsahuje žádné spotřebiče – vložte je z panelu Komponenty vlevo.</td></tr>".to_string() } else { body }
                )
            }
            "bom" => self.bom_html(),
            "norm" => match sel {
                Some(ev) => {
                    if ev.norm.is_empty() {
                        need_sel("Pro FV systém je stringový kabel H1Z2Z2-K dimenzován podle ČSN EN 50618 – viz vyhodnocení vpravo.")
                    } else {
                        ev.norm.clone()
                    }
                }
                None => need_sel("Vyberte spotřebič – zobrazí se normativní typy a průřezy vodičů pro jeho vedení."),
            },
            "dcc" => match sel {
                Some(ev) if ev.kind == "ac" => ev.dc_html.clone(),
                _ => need_sel("Vyberte AC spotřebič – zobrazí se očekávaná DC složka reziduálního proudu a požadovaný typ RCD."),
            },
            "cmp" => match sel {
                Some(ev) if ev.kind == "ac" => ev.cmp.clone(),
                _ => need_sel("Vyberte AC spotřebič – zobrazí se srovnání výrobců (cena, vypínací schopnost, vyhovění)."),
            },
            _ => String::new(),
        };
    }

    fn bom_html(&self) -> String {
        let ws = self.bom_scope_ws();
        let multi = self.ws.projects.len() > 1;
        let (a, per, wsc): (Agg, Vec<PerPrj>, Option<Workspace>) = if ws {
            let mut w = self.ws.clone();
            let r = ws_agg(&self.db, &mut w);
            (r.agg, r.per, Some(w))
        } else {
            (bom_agg(self.calc.as_ref().unwrap()), vec![], None)
        };
        let p = self.prj();
        let scope = format!(
            "<div class=\"seg\" role=\"radiogroup\" aria-label=\"Rozsah kusovníku\"><label><input type=\"radio\" name=\"bomScope\" value=\"prj\"{}> Projekt {}</label><label{}><input type=\"radio\" name=\"bomScope\" value=\"ws\"{}{}> Celá zakázka ({})</label></div>",
            if ws { "" } else { " checked" },
            esc(&self.pcode()),
            if multi { "" } else { " class=\"dis\" title=\"Zakázka obsahuje jediný projekt\"" },
            if ws { " checked" } else { "" },
            if multi { "" } else { " disabled" },
            self.ws.projects.len()
        );
        let info = if ws {
            format!("{} spotřebičů v {} projektech", per.iter().map(|x| wsc.as_ref().unwrap().projects[x.i].items.len()).sum::<usize>(), per.len())
        } else {
            format!("{} spotřebičů", p.items.len())
        };
        let mut h = format!(
            "<div class=\"btool\">{scope}<button class=\"btn pri\" data-act=\"print\">Tisk…</button><button class=\"btn\" data-act=\"pdf\">PDF…</button><button class=\"btn\" data-act=\"export\">CSV…</button><span class=\"sp\"></span><span class=\"faint\">{} položek · {info} · ceny s DPH {} %</span></div>",
            a.rows.len(),
            js_num(VAT * 100.0)
        );
        if let Some(w) = &wsc {
            let rows: String = ws_summary_rows(w, &per)
                .iter()
                .enumerate()
                .map(|(i, r)| {
                    format!(
                        "<tr data-prj=\"{i}\" class=\"{}\"><td class=\"c\">{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td class=\"c\">{}</td><td>{}</td><td class=\"r num\">{}</td><td class=\"r num\">{}{}</td></tr>",
                        if i == self.ws.active { "on" } else { "" },
                        esc(&r.code),
                        esc(&r.name),
                        r.cat,
                        esc(&r.sup),
                        r.n,
                        r.main,
                        if r.bad > 0 { format!("<span class=\"tag bad\">{}</span>", r.state) } else { format!("<span class=\"tag ok\">{}</span>", r.state) },
                        r.items,
                        czk(Some(r.price)),
                        if r.miss > 0 { format!(" <span class=\"faint\">({} bez ceny)</span>", r.miss) } else { String::new() }
                    )
                })
                .collect();
            h += &format!("<table class=\"grid ws\"><thead><tr><th>Ozn.</th><th>Projekt</th><th>Instalace</th><th>Napájení</th><th>Spotřebiče</th><th>Hl. jistič</th><th>Stav</th><th class=\"r\">Položek</th><th class=\"r\">Známé ceny s DPH</th></tr></thead><tbody>{rows}</tbody></table>");
        }
        let pcols: String = per.iter().map(|x| format!("<th class=\"r\" title=\"{}\">{}</th>", esc(&wsc.as_ref().unwrap().projects[x.i].name), esc(&x.code))).collect();
        let body: String = a
            .rows
            .iter()
            .map(|r| {
                format!(
                    "<tr><td class=\"r\">{}</td><td class=\"r num\">{}</td>{}<td>{}{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{}</td><td class=\"r num\">{}</td><td>{}</td><td class=\"c\" style=\"white-space:normal\">{}</td></tr>",
                    r.pos,
                    qty(r),
                    if ws { r.qp.iter().map(|&q| format!("<td class=\"r num\">{}</td>", if q != 0.0 { if r.unit == "m" { fmt(q, 0) } else { js_num(q) } } else { String::new() })).collect::<String>() } else { String::new() },
                    esc(&r.desc),
                    if r.ver == "klíč" {
                        " <span class=\"tag warn\">obj. klíč</span>"
                    } else if r.ver == "obecné" {
                        " <span class=\"tag\">obecná položka</span>"
                    } else {
                        ""
                    },
                    esc(&r.m),
                    esc(&r.code),
                    esc(&r.ord),
                    czk(r.pr.vat),
                    r.pr.vat.map(|v| czk(Some(v * r.q))).unwrap_or_else(|| "—".into()),
                    tag(r.pr.st),
                    esc(&r.bmks.join(", "))
                )
            })
            .collect();
        h += &format!(
            "<table class=\"grid\"><thead><tr><th class=\"r\">Poz.</th><th class=\"r\">{}</th>{pcols}<th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class=\"r\">Cena/j. s DPH</th><th class=\"r\">Celkem s DPH</th><th>Cena</th><th>Označení (BMK)</th></tr></thead><tbody>{}</tbody></table>\n    <div class=\"sum\">{}</div>",
            if ws { "Celkem" } else { "Množství" },
            if body.is_empty() { format!("<tr><td colspan=\"{}\" class=\"empty\">Kusovník je prázdný.</td></tr>", 10 + per.len()) } else { body },
            if a.missing > 0 {
                format!("<span class=\"faint\">{} položek bez ceny (obecné položky nebo chybějící ceník)</span><span>Známé položky s DPH <b>{}</b></span>", a.missing, czk(Some(a.known)))
            } else {
                format!("<span>Bez DPH <b>{}</b></span><span>S DPH <b>{}</b></span>", czk(Some(a.known / (1.0 + VAT))), czk(Some(a.known)))
            }
        );
        h
    }

    // ------------------------------------------------------------ správa výrobků
    fn db_mfr_html(&self) -> String {
        let k = self.dbf.kind.as_str();
        let list: Vec<String> = if k == "cab" {
            FAM.iter().map(|f| f.key.to_string()).chain(std::iter::once("PV".to_string())).collect()
        } else {
            let mut v: Vec<String> = Vec::new();
            for x in self.db_list(k) {
                if !v.contains(&x.m) {
                    v.push(x.m.clone());
                }
            }
            v
        };
        format!("<option value=\"\">Všichni</option>{}", list.iter().map(|m| format!("<option{}>{}</option>", if *m == self.dbf.m { " selected" } else { "" }, esc(m))).collect::<String>())
    }
    fn db_list(&self, k: &str) -> &Vec<kj_core::data::Dev> {
        match k {
            "rcd" => &self.db.rcd,
            "fuse" => &self.db.fuse,
            "holder" => &self.db.fuse_holder,
            _ => &self.db.mcb,
        }
    }
    /// Tabulka správy výrobků (`renderDb`).
    pub fn render_db(&self, v: &mut View) {
        let k = self.dbf.kind.as_str();
        let q = self.dbf.q.trim().to_lowercase();
        let pc = |code: &str, p: &Pr| {
            let cell = if self.price_edit.as_deref() == Some(code) {
                format!("<input class=\"pe\" type=\"number\" step=\"0.01\" min=\"0\" placeholder=\"Kč s DPH\" aria-label=\"Cena s DPH\" data-code=\"{}\"> <button class=\"lbtn\" data-peok=\"{}\">OK</button>", esc(code), esc(code))
            } else {
                format!("{} <button class=\"lbtn\" data-edit=\"{}\" title=\"Zadat vlastní cenu\" style=\"min-height:18px;padding:0 4px\">✎</button>", czk(p.vat), esc(code))
            };
            format!("<td class=\"r num\">{cell}</td><td>{}{}</td>", tag(p.st), if p.st != St::Estimate && p.st != St::Missing { format!(" {}", src_link(p)) } else { String::new() })
        };
        let ds = |x: DsOf| match ds_links(&x).first() {
            Some(l) => format!("<button class=\"lbtn\" data-ds=\"{}\" data-schrack=\"{}\">{IC_DOC}PDF</button>", esc(&l.u), if l.schrack { "1" } else { "" }),
            None => String::new(),
        };
        let ver = |x: &str| {
            if x == "klíč" {
                "<span class=\"tag warn\">obj. klíč</span>".to_string()
            } else if !x.is_empty() {
                format!("<span class=\"tag ok\">{}</span>", esc(x))
            } else {
                String::new()
            }
        };
        let hd: &[&str] = match k {
            "mcb" => &["Výrobce", "Řada", "Typové č.", "Obj. č.", "In", "Char.", "Póly", "Icn", "DC", "Ověření", "Datasheet", "Cena s DPH", "Zdroj"],
            "rcd" => &["Výrobce", "Řada", "Druh", "Typové č.", "Obj. č.", "In", "Póly", "Typ", "Ověření", "Datasheet", "Cena s DPH", "Zdroj"],
            "fuse" => &["Výrobce", "Systém", "Typové č.", "Obj. č.", "In", "Char.", "Velikost", "Ověření", "Datasheet", "Cena s DPH", "Zdroj"],
            "holder" => &["Výrobce", "Řada", "Typové č.", "Obj. č.", "Max. In", "Póly", "Pro vložky", "Ověření", "Datasheet", "Cena s DPH", "Zdroj"],
            _ => &["Kabel", "Řada", "Provedení", "Průřez", "Datasheet", "Cena s DPH / m", "Zdroj"],
        };
        let rcls = |h: &str| ["In", "Icn", "Max", "Průřez", "Cena"].iter().any(|p| h.starts_with(p));
        v.db_head = format!("<tr>{}</tr>", hd.iter().map(|h| format!("<th{}>{}</th>", if rcls(h) { " class=\"r\"" } else { "" }, h)).collect::<String>());
        let (tot, rows): (usize, String) = if k == "cab" {
            let list: Vec<_> = self
                .db
                .cables
                .iter()
                .filter(|x| {
                    (self.dbf.m.is_empty() || x.fam == self.dbf.m) && (self.dbf.p.is_empty() || x.price.is_some()) && (q.is_empty() || format!("{} {}", x.name, "").to_lowercase().contains(&q))
                })
                .collect();
            let n = list.len();
            (
                n,
                list.iter()
                    .take(400)
                    .map(|x| {
                        format!(
                            "<tr><td class=\"c\">{}</td><td>{}</td><td>{}</td><td class=\"r num\">{} mm²</td><td>{}</td>{}</tr>",
                            esc(&x.name),
                            esc(&x.fam),
                            esc(&x.fmt),
                            sz(x.s),
                            ds(DsOf::Fam(&x.fam)),
                            pc(&x.name, &self.db.cable_price(x))
                        )
                    })
                    .collect(),
            )
        } else {
            let srch = |x: &kj_core::data::Dev| {
                // [x.code, x.ord, x.s, x.name, x.In, x.ch, x.m, x.size].join(' ')
                format!("{} {} {}  {} {} {} {}", x.code, x.ord, x.s, js_num(x.in_), x.ch, x.m, x.size).to_lowercase()
            };
            let list: Vec<_> =
                self.db_list(k).iter().filter(|x| (self.dbf.m.is_empty() || x.m == self.dbf.m) && (self.dbf.p.is_empty() || x.price.is_some()) && (q.is_empty() || srch(x).contains(&q))).collect();
            let n = list.len();
            let ordc = |x: &kj_core::data::Dev| esc(if x.ord != x.code { &x.ord } else { "" });
            (
                n,
                list.iter()
                    .take(400)
                    .map(|x| {
                        let (cells, pr) = match k {
                            "mcb" => (
                                format!(
                                    "<td>{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{} A</td><td>{}</td><td>{}</td><td class=\"r\">{} kA</td><td>{}</td><td>{}</td><td>{}</td>",
                                    esc(&x.m),
                                    esc(&x.s),
                                    esc(&x.code),
                                    ordc(x),
                                    sz(x.in_),
                                    esc(&x.ch),
                                    esc(&x.p),
                                    js_num(x.icn),
                                    x.dc.filter(|d| *d != 0.0).map(|d| format!("{} V", js_num(d))).unwrap_or_default(),
                                    ver(&x.ver),
                                    ds(DsOf::Dev(x))
                                ),
                                self.db.mcb_price(x),
                            ),
                            "rcd" => (
                                format!(
                                    "<td>{}</td><td>{}</td><td>{}{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{} A</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td>",
                                    esc(&x.m),
                                    esc(&x.s),
                                    esc(&x.kind),
                                    if x.ch.is_empty() { String::new() } else { format!(" {}", esc(&x.ch)) },
                                    esc(&x.code),
                                    ordc(x),
                                    js_num(x.in_),
                                    esc(&x.p),
                                    esc(&x.t),
                                    ver(&x.ver),
                                    ds(DsOf::Dev(x))
                                ),
                                self.db.rcd_price(x),
                            ),
                            "fuse" => (
                                format!(
                                    "<td>{}</td><td>{} ({})</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{} A</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td>",
                                    esc(&x.m),
                                    esc(&x.s),
                                    if x.sys == "C" { "válcová" } else { "závitová" },
                                    esc(&x.code),
                                    ordc(x),
                                    js_num(x.in_),
                                    esc(&x.cls),
                                    esc(&x.size),
                                    ver(&x.ver),
                                    ds(DsOf::Dev(x))
                                ),
                                self.db.fuse_price(x),
                            ),
                            _ => (
                                format!(
                                    "<td>{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{} A</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td>",
                                    esc(&x.m),
                                    esc(&x.s),
                                    esc(&x.code),
                                    esc(&x.ord),
                                    x.max.map(js_num).unwrap_or_else(|| "undefined".into()),
                                    esc(&x.p),
                                    esc(&x.fuse),
                                    ver(&x.ver),
                                    ds(DsOf::Dev(x))
                                ),
                                self.db.holder_price(x),
                            ),
                        };
                        format!("<tr>{cells}{}</tr>", pc(&x.code, &pr))
                    })
                    .collect(),
            )
        };
        v.db_body = rows;
        v.db_note = if tot > 400 { format!("Zobrazeno 400 z {tot} položek – upřesněte filtr.") } else { format!("{tot} položek.") };
        v.db_count = format!("{} položek", self.db.mcb.len() + self.db.rcd.len() + self.db.fuse.len() + self.db.fuse_holder.len() + self.db.cables.len());
    }

    fn imp_html(&self) -> String {
        let Some(imp) = &self.imp else { return String::new() };
        let head = &imp.rows[0];
        let opts = |sel: usize| {
            head.iter()
                .enumerate()
                .map(|(j, h)| format!("<option value=\"{j}\" {}>{}</option>", if j == sel { "selected" } else { "" }, esc(&if h.is_empty() { format!("sloupec {}", j + 1) } else { h.clone() })))
                .collect::<String>()
        };
        format!(
            "<div class=\"mapgrid\"><label>Sloupec s kódem<select id=\"impCode\">{}</select></label><label>Sloupec s cenou<select id=\"impPrice\">{}</select></label><label>Měna<select id=\"impCur\"><option{}>CZK</option><option{}>EUR</option></select></label><label>Cena je<select id=\"impVat\"><option value=\"0\"{}>bez DPH</option><option value=\"1\"{}>s DPH</option></select></label></div><button class=\"btn pri\" data-act=\"impgo\">Importovat {} řádků z {}</button>",
            opts(imp.cc),
            opts(imp.pc),
            if imp.cur == "CZK" { " selected" } else { "" },
            if imp.cur == "EUR" { " selected" } else { "" },
            if imp.vat { "" } else { " selected" },
            if imp.vat { " selected" } else { "" },
            imp.rows.len() - 1,
            esc(&imp.name)
        )
    }

    // ------------------------------------------------------------ dialog vlastností
    fn render_dlg(&self, v: &mut View, full: bool) {
        let Some(d) = &self.dlg else {
            *v = View { dlg_title: String::new(), dlg_body: String::new(), dlg_extra: String::new(), ..std::mem::take(v) };
            return;
        };
        let prj = self.prj();
        let cx = Cx { db: &self.db, prj };
        v.dlg_title = match &d.draft {
            Draft::Prj(p) => format!("Vlastnosti (projekt): {} {}", self.pcode(), p.name),
            Draft::Ws(w) => format!("Vlastnosti (zakázka): {}", w.name),
            _ => format!(
                "Vlastnosti (komponenty): {}",
                match d.kind.as_str() {
                    "ac" => "Spotřebič AC",
                    "dc" => "Spotřebič DC",
                    _ => "Fotovoltaický systém",
                }
            ),
        };
        // info v zápatí
        v.dlg_info = match &d.draft {
            Draft::Prj(p) => format!("{} · {} instalace", net_for(&p.supply, &p.earth, &p.earth).short, if p.category == "domestic" { "domovní" } else { "průmyslová" }),
            Draft::Ws(_) => kj_core::io::n_proj(self.ws.projects.len()),
            Draft::Item(it) => {
                let ev = kj_core::eval::eval_item(&self.db, prj, it);
                let sh = &ev.short;
                format!(
                    "Ib {} A · {} · {}{} · {}",
                    fmt(ev.ib, 1),
                    sh.prot,
                    sh.cab,
                    sh.du.map(|x| format!(" · ΔU {} %", fmt(x, 2))).unwrap_or_default(),
                    if ev.pass { "vyhovuje" } else { "nevyhovuje" }
                )
            }
        };
        v.dlg_props = d.tab == 0;
        if d.tab != 0 {
            if let Draft::Item(it) = &d.draft {
                let ev = kj_core::eval::eval_item(&self.db, prj, it);
                v.dlg_extra = if d.tab == 1 {
                    let rows: String = ev
                        .bom
                        .iter()
                        .map(|l| {
                            format!(
                                "<tr><td class=\"c\">{}</td><td class=\"r num\">{}</td><td>{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r num\">{}</td></tr>",
                                esc(&l.bmk),
                                if l.unit == "m" { format!("{} m", fmt(l.q, 0)) } else { format!("{} ks", js_num(l.q)) },
                                esc(&l.desc),
                                esc(&l.m),
                                esc(&l.code),
                                esc(&l.ord),
                                czk(l.pr.vat)
                            )
                        })
                        .collect();
                    format!(
                        "<table class=\"grid\"><thead><tr><th>BMK</th><th class=\"r\">Množství</th><th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class=\"r\">Cena/j. s DPH</th></tr></thead><tbody>{}</tbody></table><p class=\"pnote\">Artikly odpovídají aktuálnímu návrhu (automatická nebo ruční volba přístrojů). Ruční volbu přístroje provedete v panelu Vyhodnocení vpravo.</p>",
                        if rows.is_empty() { "<tr><td colspan=\"7\" class=\"empty\">Žádné artikly.</td></tr>".to_string() } else { rows }
                    )
                } else {
                    format!("<div class=\"pg\">{}</div>{}{}", ev.kpis, if ev.meters.is_empty() { String::new() } else { format!("<div class=\"meters\">{}</div>", ev.meters) }, short_msgs(&ev.msgs))
                };
            }
        }
        if !full {
            return;
        }
        let tabs: Vec<&str> = {
            let t0 = match d.kind.as_str() {
                "ac" => "Spotřebič AC",
                "dc" => "Spotřebič DC",
                "pv" => "Fotovoltaický systém",
                "prj" => "Projekt",
                _ => "Zakázka",
            };
            let mut t = vec![t0];
            if d.draft.item().is_some() {
                t.extend(["Artikly", "Výsledky"]);
            }
            t
        };
        v.dlg_tabs = tabs
            .iter()
            .enumerate()
            .map(|(i, t)| format!("<button class=\"tab{}\" role=\"tab\" data-dtab=\"{i}\" aria-selected=\"{}\">{}</button>", if i == d.tab { " is-active" } else { "" }, i == d.tab, esc(t)))
            .collect();
        if d.tab == 0 {
            let hf = |l: &str, val: &str| format!("<div class=\"field\"><label class=\"field-label\">{}</label><input class=\"input\" type=\"text\" readonly value=\"{}\"></div>", esc(l), esc(val));
            v.dlg_head = match &d.draft {
                Draft::Ws(_) => hf("Projektů", &self.ws.projects.len().to_string()) + &hf("Spotřebičů", &self.ws.projects.iter().map(|p| p.items.len()).sum::<usize>().to_string()),
                Draft::Prj(_) => hf("Zakázka", &self.ws.name) + &hf("Pořadí v zakázce", &format!("{} / {}", self.ws.active + 1, self.ws.projects.len())),
                Draft::Item(it) => {
                    let pg = page_of(it);
                    let pc = self.pcode();
                    hf("Zobrazené BMK", &bmk_of(it))
                        + &hf("Úplné BMK", &format!("={pg}{pc}{}", bmk_of(it)))
                        + &hf("Popis funkce", &label_of(it))
                        + &hf("Strana", &if pg == "AC" { format!("={pg}{pc}/1  Hlavní rozvod AC") } else { format!("={pg}{pc}/2  Rozvod DC") })
                }
            };
            let f = forms::form(&d.kind);
            v.dlg_cat = format!(
                "<option value=\"all\">Všechny kategorie</option>{}",
                f.iter().enumerate().map(|(i, t)| format!("<option value=\"{i}\"{}>{}</option>", if i.to_string() == d.cat { " selected" } else { "" }, esc(t.t))).collect::<String>()
            );
            let all = d.cat == "all";
            v.dlg_body = "<div class=\"property-table-head\" role=\"row\"><span role=\"columnheader\">Vlastnost</span><span role=\"columnheader\">Hodnota</span></div>".to_string()
                + &self
                    .dlg_secs()
                    .iter()
                    .map(|&i| {
                        let t = &f[i];
                        (if all { format!("<div class=\"pgc\" role=\"row\">{}</div>", esc(t.t)) } else { String::new() })
                            + &t.f.iter().map(|c| forms::field_html(&d.kind, c, &d.draft, &cx)).collect::<String>()
                    })
                    .collect::<String>();
        }
    }
}
