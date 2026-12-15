//! Souhrn projektu (vyvážení fází, hlavní jistič, skupiny DC), kusovník projektu a zakázky,
//! export kusovníku do CSV a tisková sestava.

use crate::data::{sum_pr, Db, Pr, St, VAT};
use crate::eval::{bl, eval_item, BomLine, Ev};
use crate::model::*;
use crate::prj::{dc_groups, norm_all};
use crate::util::{cmp_cs, czk, esc, fmt, js_num, js_round, to_fixed};

/// Jmenovité proudy hlavního jističe (orientační volba).
pub const MAIN_IN: [f64; 15] = [16.0, 20.0, 25.0, 32.0, 40.0, 50.0, 63.0, 80.0, 100.0, 125.0, 160.0, 200.0, 250.0, 315.0, 400.0];
pub const PHASES: [&str; 3] = ["L1", "L2", "L3"];

/// Skupina DC spotřebičů se stejným napětím.
#[derive(Clone, Debug)]
pub struct DcGroup {
    pub u: f64,
    pub items: Vec<usize>,
    pub i: f64,
    pub p: f64,
    pub src: f64,
}

/// Souhrn projektu.
#[derive(Clone, Debug)]
pub struct Sum {
    pub lph: [f64; 3],
    pub pv: [f64; 3],
    pub beta: f64,
    pub imax: f64,
    pub main_in: Option<f64>,
    pub ac: Vec<usize>,
    pub dc: Vec<usize>,
    pub pvs: Vec<usize>,
    pub groups: Vec<DcGroup>,
    pub pac: f64,
    pub ppv: f64,
    pub tot: Pr,
    pub bad: Vec<usize>,
    pub err: usize,
    pub warn: usize,
}

/// Vyhodnocený projekt: výsledky spotřebičů (ve stejném pořadí jako `items`) a souhrn.
#[derive(Clone, Debug)]
pub struct Calc {
    pub ev: Vec<Ev>,
    pub sum: Sum,
}
impl Calc {
    pub fn ev_of(&self, p: &Project, id: &str) -> Option<&Ev> {
        p.items.iter().position(|x| x.id == id).map(|i| &self.ev[i])
    }
}

/// Přepočet projektu (`recalcCore`): normalizace spotřebičů, vyhodnocení, přiřazení fází a souhrn.
pub fn recalc(db: &Db, p: &mut Project) -> Calc {
    norm_all(p);
    let mut ev: Vec<Ev> = p.items.iter().map(|it| eval_item(db, p, it)).collect();
    // přiřazení fází – jednofázové spotřebiče na nejméně zatíženou fázi (orientační vyvážení)
    let sup = p.supply_net();
    let mut lph = [0.0f64; 3];
    let mut pv = [0.0f64; 3];
    let mut order: Vec<usize> = (0..p.items.len()).collect();
    order.sort_by_key(|&i| (p.items[i].phase == "auto") as i32);
    for i in order {
        let it = &p.items[i];
        if it.kind == "dc" {
            continue;
        }
        let e = &mut ev[i];
        let cur = if e.ib.is_nan() { 0.0 } else { e.ib };
        let is_pv = it.kind == "pv";
        if e.ph == 3 {
            for k in 0..3 {
                if is_pv {
                    pv[k] += cur;
                } else {
                    lph[k] += cur;
                }
            }
            e.phase = "L1L2L3".into();
            continue;
        }
        let mut ph = "L1".to_string();
        if sup.ph == 3 {
            ph = if !it.phase.is_empty() && it.phase != "auto" {
                it.phase.clone()
            } else {
                let mut o = PHASES.to_vec();
                o.sort_by(|a, b| crate::util::cmp_f(lph[pidx(a)], lph[pidx(b)]).then(cmp_cs(a, b)));
                o[0].to_string()
            };
        }
        if let Some(k) = PHASES.iter().position(|x| *x == ph) {
            if is_pv {
                pv[k] += cur;
            } else {
                lph[k] += cur;
            }
        }
        e.phase = ph;
    }
    let beta = {
        let b = if p.beta == 0.0 || p.beta.is_nan() { 1.0 } else { p.beta };
        b.max(0.1).min(1.0)
    };
    let imax = (if sup.ph == 3 { lph.iter().copied().fold(f64::NEG_INFINITY, f64::max) } else { lph[0] }) * beta;
    let main_in = MAIN_IN.iter().copied().find(|&x| x >= imax);
    let idx = |k: &str| -> Vec<usize> { (0..p.items.len()).filter(|&i| p.items[i].kind == k).collect() };
    let (ac, dc, pvs) = (idx("ac"), idx("dc"), idx("pv"));
    let groups: Vec<DcGroup> = dc_groups(p)
        .into_iter()
        .map(|(u, items)| {
            let i = items.iter().fold(0.0, |a, &x| a + ev[x].ib);
            DcGroup { u, items, i, p: i * u, src: if i != 0.0 && !i.is_nan() { 1.25 * i } else { 0.0 } }
        })
        .collect();
    let all: Vec<Pr> = ev.iter().flat_map(|e| e.bom.iter().map(|l| l.pr.mul(l.q))).collect();
    let tot = if all.is_empty() { Pr { vat: Some(0.0), st: St::Verified, src: None, basis: None } } else { sum_pr(&all) };
    let bad: Vec<usize> = (0..p.items.len()).filter(|&i| !ev[i].pass).collect();
    let sum = Sum {
        lph,
        pv,
        beta,
        imax,
        main_in,
        pac: ac.iter().fold(0.0, |a, &i| a + ev[i].p),
        ppv: pvs.iter().fold(0.0, |a, &i| a + p.items[i].pac),
        ac,
        dc,
        pvs,
        groups,
        tot,
        bad,
        err: ev.iter().map(|e| e.err).sum(),
        warn: ev.iter().map(|e| e.warn).sum(),
    };
    Calc { ev, sum }
}
fn pidx(p: &str) -> usize {
    PHASES.iter().position(|x| *x == p).unwrap_or(0)
}

/// Řádek souhrnného kusovníku.
#[derive(Clone, Debug, PartialEq)]
pub struct AggRow {
    pub pos: usize,
    pub bmk: String,
    pub desc: String,
    pub m: String,
    pub code: String,
    pub ord: String,
    pub q: f64,
    /// množství po projektech (jen kusovník zakázky)
    pub qp: Vec<f64>,
    pub unit: &'static str,
    pub pr: Pr,
    pub ver: String,
    pub bmks: Vec<String>,
}
/// Kusovník (projektu nebo zakázky).
#[derive(Clone, Debug)]
pub struct Agg {
    pub rows: Vec<AggRow>,
    pub known: f64,
    pub missing: usize,
    pub est: bool,
}

fn finish_rows(mut rows: Vec<AggRow>) -> Agg {
    rows.sort_by(|a, b| ((a.unit == "m") as i32).cmp(&((b.unit == "m") as i32)).then(((a.ver == "obecné") as i32).cmp(&((b.ver == "obecné") as i32))).then(cmp_cs(&a.desc, &b.desc)));
    for (i, r) in rows.iter_mut().enumerate() {
        r.pos = i + 1;
        if r.unit == "m" {
            r.q = js_round(r.q * 10.0) / 10.0;
            for v in r.qp.iter_mut() {
                *v = js_round(*v * 10.0) / 10.0;
            }
        }
    }
    let known = rows.iter().fold(0.0, |s, r| s + r.pr.vat.map(|v| v * r.q).unwrap_or(0.0));
    let missing = rows.iter().filter(|r| r.pr.vat.is_none()).count();
    let est = rows.iter().any(|r| r.pr.st == St::Estimate);
    Agg { rows, known, missing, est }
}

/// Řádky zdrojů DC skupin (doporučení ΣI + 25 %).
pub fn psu_lines(sum: &Sum) -> Vec<BomLine> {
    sum.groups
        .iter()
        .enumerate()
        .filter(|(_, g)| !g.items.is_empty())
        .map(|(k, g)| {
            bl(
                format!("-G0.{}", k + 1),
                format!("Napájecí zdroj {} V DC, výstup ≥ {} A (doporučení ΣI + 25 %)", js_num(g.u), fmt(g.src, 1)),
                "—",
                &format!("zdroj {} V DC ≥ {} A", js_num(g.u), js_num(g.src.ceil())),
                "",
                1.0,
                "ks",
                None,
                "obecné",
            )
        })
        .collect()
}

/// Kusovník projektu (`bomAgg`).
pub fn bom_agg(calc: &Calc) -> Agg {
    let mut lines: Vec<BomLine> = calc.ev.iter().flat_map(|e| e.bom.iter().cloned()).collect();
    lines.extend(psu_lines(&calc.sum));
    let mut m: Vec<AggRow> = Vec::new();
    for l in lines {
        let pos = m.iter().position(|a| a.m == l.m && a.code == l.code && a.unit == l.unit);
        let a = match pos {
            Some(i) => &mut m[i],
            None => {
                m.push(AggRow {
                    pos: 0,
                    bmk: l.bmk.clone(),
                    desc: l.desc.clone(),
                    m: l.m.clone(),
                    code: l.code.clone(),
                    ord: l.ord.clone(),
                    q: 0.0,
                    qp: vec![],
                    unit: l.unit,
                    pr: l.pr.clone(),
                    ver: l.ver.clone(),
                    bmks: vec![],
                });
                m.last_mut().unwrap()
            }
        };
        a.q += l.q;
        if !a.bmks.contains(&l.bmk) {
            a.bmks.push(l.bmk.clone());
        }
    }
    finish_rows(m)
}

/// Vyhodnocený projekt zakázky.
#[derive(Clone, Debug)]
pub struct PerPrj {
    pub i: usize,
    pub code: String,
    pub calc: Calc,
    pub a: Agg,
}
/// Souhrnný kusovník zakázky.
#[derive(Clone, Debug)]
pub struct WsAgg {
    pub agg: Agg,
    pub per: Vec<PerPrj>,
}
/// Kusovník celé zakázky (`wsAgg`). Projekty se přepočítají (včetně normalizace).
pub fn ws_agg(db: &Db, ws: &mut Workspace) -> WsAgg {
    let mut per: Vec<PerPrj> = Vec::new();
    for i in 0..ws.projects.len() {
        let code = ws.pcode(i);
        let calc = recalc(db, &mut ws.projects[i]);
        let a = bom_agg(&calc);
        per.push(PerPrj { i, code, calc, a });
    }
    let n = per.len();
    let mut m: Vec<AggRow> = Vec::new();
    for (pi, pp) in per.iter().enumerate() {
        for r in &pp.a.rows {
            let pos = m.iter().position(|a| a.m == r.m && a.code == r.code && a.unit == r.unit);
            let a = match pos {
                Some(i) => &mut m[i],
                None => {
                    m.push(AggRow { q: 0.0, qp: vec![0.0; n], bmks: vec![], ..r.clone() });
                    m.last_mut().unwrap()
                }
            };
            a.q += r.q;
            a.qp[pi] += r.q;
            for b in &r.bmks {
                a.bmks.push(format!("{}{}", pp.code, b));
            }
        }
    }
    WsAgg { agg: finish_rows(m), per }
}

// ---------------------------------------------------------------- CSV a tisk

pub fn safe_name(s: &str, def: &str) -> String {
    let s = if s.is_empty() { def } else { s };
    let mut o = String::new();
    let mut in_bad = false;
    for c in s.chars() {
        if "\\/:*?\"<>|".contains(c) {
            if !in_bad {
                o.push('_');
            }
            in_bad = true;
        } else {
            o.push(c);
            in_bad = false;
        }
    }
    o
}
fn csv_num(v: f64) -> String {
    js_num(v).replacen('.', ",", 1)
}

/// Export kusovníku do CSV (oddělovač středník, desetinná čárka). Vrací (název souboru, obsah bez BOM).
pub fn bom_csv(ws: &Workspace, prj: &Project, a: &Agg, per: Option<&[PerPrj]>) -> (String, String) {
    let pc: Vec<String> = per.map(|p| p.iter().map(|x| x.code.clone()).collect()).unwrap_or_default();
    let mut head: Vec<String> = vec!["Poz.".into(), "Množství celkem".into(), "Jednotka".into()];
    head.extend(pc.iter().cloned());
    head.extend(["Popis", "Výrobce", "Typové číslo", "Objednací číslo", "Cena/j. s DPH [Kč]", "Celkem s DPH [Kč]", "Stav ceny", "BMK", "Zdroj ceny"].iter().map(|s| s.to_string()));
    let mut lines: Vec<Vec<String>> = Vec::new();
    if let Some(per) = per {
        lines.push(vec![format!("Zakázka: {}", ws.name)]);
        lines.push(vec![format!("Projekty: {}", per.iter().map(|x| format!("{} = {}", x.code, ws.projects[x.i].name)).collect::<Vec<_>>().join("; "))]);
        lines.push(vec![]);
    }
    lines.push(head);
    for r in &a.rows {
        let mut l: Vec<String> = vec![r.pos.to_string(), csv_num(r.q), r.unit.to_string()];
        if per.is_some() {
            l.extend(r.qp.iter().map(|&v| if v != 0.0 && !v.is_nan() { csv_num(v) } else { String::new() }));
        }
        l.extend([
            r.desc.clone(),
            r.m.clone(),
            r.code.clone(),
            r.ord.clone(),
            r.pr.vat.map(|v| to_fixed(v, 2).replacen('.', ",", 1)).unwrap_or_default(),
            r.pr.vat.map(|v| to_fixed(v * r.q, 2).replacen('.', ",", 1)).unwrap_or_default(),
            r.pr.st.as_str().to_string(),
            r.bmks.join(", "),
            r.pr.src.as_ref().map(|s| if !s.url.is_empty() { s.url.clone() } else { s.src.clone() }).unwrap_or_default(),
        ]);
        lines.push(l);
    }
    let csv = lines.iter().map(|l| l.iter().map(|v| format!("\"{}\"", v.replace('"', "\"\""))).collect::<Vec<_>>().join(";")).collect::<Vec<_>>().join("\r\n");
    let name = if per.is_some() { format!("kusovnik-zakazka-{}.csv", safe_name(&ws.name, "zakazka")) } else { format!("kusovnik-{}.csv", safe_name(&prj.name, "projekt")) };
    (name, csv)
}

pub fn print_note() -> String {
    format!("Ceny jsou veřejné maloobchodní s DPH {} %; * = cena odhadnuta z podobného výrobku stejného výrobce – ověřte v aktuálním ceníku. „Obecná položka“ = parametry dle výpočtu, výrobce a typ doplňte. Kódy označené v aplikaci jako „obj. klíč“ jsou sestaveny z objednacího klíče výrobce a je nutné je před objednáním ověřit. Hlavní jistič je orientační (Ib·β, bez posouzení selektivity). Výpočty: ČSN 33 2000-4-41, -4-43, -5-52, ČSN 33 2000-7-712, IEC 62548, ČSN EN 50618. Vytvořeno aplikací Konfigurátor jištění a kabeláže.", js_num(VAT * 100.0))
}
/// Množství s jednotkou.
pub fn qty(a: &AggRow) -> String {
    if a.unit == "m" {
        format!("{} m", fmt(a.q, 0))
    } else {
        format!("{} ks", js_num(a.q))
    }
}
pub fn pr_cell(a: &AggRow) -> String {
    match a.pr.vat {
        Some(v) => format!("{}{}", czk(Some(v)), if a.pr.st == St::Estimate { " *" } else { "" }),
        None => "—".into(),
    }
}
pub fn tot_line(a: &Agg) -> String {
    if a.missing > 0 {
        format!("Známé položky celkem s DPH: <b>{}</b> ({} položek bez ceny)", czk(Some(a.known)), a.missing)
    } else {
        format!("Celkem bez DPH: <b>{}</b> · s DPH: <b>{}</b>", czk(Some(a.known / (1.0 + VAT))), czk(Some(a.known)))
    }
}
/// Stav návrhu projektu.
pub fn prj_state(s: Option<&Sum>) -> String {
    match s {
        None => "—".into(),
        Some(s) if !s.bad.is_empty() => format!("{} nevyhovuje", s.bad.len()),
        Some(s) if !s.ac.is_empty() || !s.dc.is_empty() || !s.pvs.is_empty() => "vyhovuje".into(),
        _ => "prázdný".into(),
    }
}
/// Hlavní jistič (orientačně).
pub fn main_txt(p: &Project, s: Option<&Sum>) -> String {
    match s {
        Some(s) if s.main_in.is_some() && !s.ac.is_empty() => format!("{} {} A", if net(&p.supply).ph == 3 { "3P" } else { "1P" }, js_num(s.main_in.unwrap())),
        _ => "—".into(),
    }
}
/// Datum ve tvaru „15. 12. 2026“ (`toLocaleDateString('cs-CZ')`).
pub fn cs_date(y: i32, m: u32, d: u32) -> String {
    format!("{d}. {m}. {y}")
}

/// Souhrnný řádek projektu zakázky.
pub struct WsRow {
    pub code: String,
    pub name: String,
    pub cat: &'static str,
    pub sup: String,
    pub n: String,
    pub main: String,
    pub state: String,
    pub bad: usize,
    pub price: f64,
    pub miss: usize,
    pub items: usize,
}
pub fn ws_summary_rows(ws: &Workspace, per: &[PerPrj]) -> Vec<WsRow> {
    per.iter()
        .map(|x| {
            let p = &ws.projects[x.i];
            let s = &x.calc.sum;
            WsRow {
                code: x.code.clone(),
                name: p.name.clone(),
                cat: if p.category == "domestic" { "domovní" } else { "průmyslová" },
                sup: p.supply_net().short,
                n: format!("{} AC · {} DC · {} FV", s.ac.len(), s.dc.len(), s.pvs.len()),
                main: main_txt(p, Some(s)),
                state: prj_state(Some(s)),
                bad: s.bad.len(),
                price: x.a.known,
                miss: x.a.missing,
                items: x.a.rows.len(),
            }
        })
        .collect()
}

/// Tisková sestava kusovníku projektu (obsah `#printArea`).
pub fn print_prj(ws: &Workspace, prj: &Project, pidx: Option<usize>, calc: &Calc, a: &Agg, date: &str) -> String {
    let sup = net(&prj.supply);
    let s = &calc.sum;
    let rows: String = a
        .rows
        .iter()
        .map(|r| {
            format!(
                "<tr><td class=\"r\">{}</td><td class=\"r\">{}</td><td>{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r\">{}</td><td class=\"r\">{}</td><td>{}</td></tr>",
                r.pos,
                qty(r),
                esc(&r.desc),
                esc(&r.m),
                esc(&r.code),
                esc(&r.ord),
                pr_cell(r),
                r.pr.vat.map(|v| czk(Some(v * r.q))).unwrap_or("—".into()),
                esc(&r.bmks.join(", "))
            )
        })
        .collect();
    format!(
        "<h1>Kusovník – {}</h1>\n    <div class=\"meta\"><div>Zakázka: <b>{}</b></div><div>Datum: <b>{}</b></div><div>Označení: <b>{}</b></div><div>Instalace: <b>{}</b></div><div>Napájení: <b>{}</b></div><div>Spotřebičů: <b>{} AC · {} DC · {} FV</b></div><div>Hlavní jistič (orient.): <b>{}</b></div><div>Stav návrhu: <b>{}</b></div></div>\n    <table><thead><tr><th class=\"r\">Poz.</th><th class=\"r\">Množství</th><th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class=\"r\">Cena/j. s DPH</th><th class=\"r\">Celkem s DPH</th><th>BMK</th></tr></thead><tbody>{}</tbody></table>\n    <div class=\"tot\">{}</div><p class=\"pn\">{}</p>",
        esc(&prj.name),
        esc(&ws.name),
        date,
        esc(&pcode_of(prj, pidx)),
        if prj.category == "domestic" { "domovní" } else { "průmyslová" },
        esc(sup.short),
        s.ac.len(),
        s.dc.len(),
        s.pvs.len(),
        main_txt(prj, Some(s)),
        if s.bad.is_empty() { "vše vyhovuje".to_string() } else { format!("{} spotřebičů nevyhovuje", s.bad.len()) },
        rows,
        tot_line(a),
        print_note()
    )
}

/// Tisková sestava souhrnného kusovníku zakázky.
pub fn print_ws(ws: &Workspace, w: &WsAgg, date: &str) -> String {
    let a = &w.agg;
    let s = ws_summary_rows(ws, &w.per);
    let cols = w.per.len() <= 6;
    let bad: usize = s.iter().map(|x| x.bad).sum();
    let srows: String = s
        .iter()
        .map(|x| {
            format!(
                "<tr><td class=\"c\">{}</td><td>{}</td><td>{}</td><td>{}</td><td>{}</td><td class=\"nw\">{}</td><td class=\"nw\">{}</td><td class=\"r\">{}{}</td></tr>",
                esc(&x.code),
                esc(&x.name),
                x.cat,
                esc(&x.sup),
                x.n,
                x.main,
                x.state,
                czk(Some(x.price)),
                if x.miss > 0 { format!(" ({} bez ceny)", x.miss) } else { String::new() }
            )
        })
        .collect();
    let rows: String = a
        .rows
        .iter()
        .map(|r| {
            format!(
                "<tr><td class=\"r\">{}</td><td class=\"r\">{}</td>{}<td>{}</td><td>{}</td><td class=\"c\">{}</td><td class=\"c\">{}</td><td class=\"r\">{}</td><td class=\"r\">{}</td></tr>",
                r.pos,
                qty(r),
                if cols {
                    r.qp.iter()
                        .map(|&v| {
                            format!(
                                "<td class=\"r\">{}</td>",
                                if v != 0.0 && !v.is_nan() {
                                    if r.unit == "m" {
                                        fmt(v, 0)
                                    } else {
                                        js_num(v)
                                    }
                                } else {
                                    String::new()
                                }
                            )
                        })
                        .collect::<String>()
                } else {
                    String::new()
                },
                esc(&r.desc),
                esc(&r.m),
                esc(&r.code),
                esc(&r.ord),
                pr_cell(r),
                r.pr.vat.map(|v| czk(Some(v * r.q))).unwrap_or("—".into())
            )
        })
        .collect();
    format!(
        "<h1>Souhrnný kusovník zakázky – {}</h1>\n  <div class=\"meta\"><div>Datum: <b>{}</b></div>{}{}<div>Projektů: <b>{}</b></div><div>Položek: <b>{}</b></div><div>Stav návrhu: <b>{}</b></div></div>\n  <h2>Projekty zakázky</h2>\n  <table class=\"sm\"><thead><tr><th>Ozn.</th><th>Projekt</th><th>Instalace</th><th>Napájení</th><th>Spotřebiče</th><th>Hl. jistič</th><th>Stav</th><th class=\"r\">Známé ceny s DPH</th></tr></thead><tbody>{}</tbody></table>\n  <h2>Souhrnný kusovník</h2>\n  <table><thead><tr><th class=\"r\">Poz.</th><th class=\"r\">Celkem</th>{}<th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class=\"r\">Cena/j.</th><th class=\"r\">Celkem s DPH</th></tr></thead><tbody>{}</tbody></table>\n  <div class=\"tot\">{}</div><p class=\"pn\">Sloupce {} udávají množství v jednotlivých projektech{}. {}</p>",
        esc(&ws.name),
        date,
        if ws.customer.is_empty() { String::new() } else { format!("<div>Zákazník: <b>{}</b></div>", esc(&ws.customer)) },
        if ws.site.is_empty() { String::new() } else { format!("<div>Místo: <b>{}</b></div>", esc(&ws.site)) },
        w.per.len(),
        a.rows.len(),
        if bad > 0 { format!("{bad} spotřebičů nevyhovuje") } else { "vše vyhovuje".into() },
        srows,
        if cols { w.per.iter().map(|x| format!("<th class=\"r\">{}</th>", esc(&x.code))).collect::<String>() } else { String::new() },
        rows,
        tot_line(a),
        w.per.iter().map(|x| format!("<b>{}</b> = {}", esc(&x.code), esc(&ws.projects[x.i].name))).collect::<Vec<_>>().join(", "),
        if cols { "" } else { " (při více než 6 projektech jsou rozpisy v exportu CSV)" },
        print_note()
    )
}
