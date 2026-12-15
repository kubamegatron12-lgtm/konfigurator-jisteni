//! Porovnání jádra v Rustu s referenčními výstupy verze 1.6.0 (JavaScript), viz tools/golden/gen-golden.js.

use flate2::read::GzDecoder;
use kj_core::data::{BaseDb, Db, Pr, Store};
use kj_core::draw::{draw_page, DrawOpts, PageInfo};
use kj_core::eval::Ev;
use kj_core::model::*;
use kj_core::prj::{auto_place, load_prj, load_ws, make_item, SeqIds};
use kj_core::summary::*;
use serde_json::{json, Value};
use sha2::{Digest, Sha256};
use std::collections::BTreeMap;
use std::io::Read;

const DATE: &str = "15. 12. 2026";

fn golden() -> Value {
    let f = std::fs::File::open(concat!(env!("CARGO_MANIFEST_DIR"), "/tests/fixtures/golden.json.gz")).unwrap();
    let mut s = String::new();
    GzDecoder::new(f).read_to_string(&mut s).unwrap();
    serde_json::from_str(&s).unwrap()
}

/// Rozdíly podle kategorie.
#[derive(Default)]
struct Diff {
    n: BTreeMap<String, usize>,
    ex: Vec<String>,
}
impl Diff {
    fn add(&mut self, cat: &str, msg: String) {
        *self.n.entry(cat.to_string()).or_default() += 1;
        if self.n[cat] <= 3 && self.ex.len() < 60 {
            self.ex.push(format!("[{cat}] {msg}"));
        }
    }
}

fn num_eq(a: f64, b: f64) -> bool {
    (a.is_nan() && b.is_nan()) || (a - b).abs() <= 2e-6 + 1e-9 * b.abs().max(a.abs())
}
/// Porovnání JSON hodnot (čísla s tolerancí, chybějící klíč = null).
fn jeq(a: &Value, b: &Value) -> bool {
    match (a, b) {
        (Value::Number(x), Value::Number(y)) => num_eq(x.as_f64().unwrap(), y.as_f64().unwrap()),
        (Value::Array(x), Value::Array(y)) => x.len() == y.len() && x.iter().zip(y).all(|(p, q)| jeq(p, q)),
        (Value::Object(x), Value::Object(y)) => {
            let keys: std::collections::BTreeSet<&String> = x.keys().chain(y.keys()).collect();
            keys.iter().all(|k| jeq(x.get(*k).unwrap_or(&Value::Null), y.get(*k).unwrap_or(&Value::Null)))
        }
        _ => a == b,
    }
}
fn num(v: f64) -> Value {
    if v.is_finite() {
        json!(v)
    } else {
        Value::Null
    }
}
fn onum(v: Option<f64>) -> Value {
    v.map(num).unwrap_or(Value::Null)
}
fn pr_l(p: &Pr) -> [Value; 2] {
    [onum(p.vat), json!(p.st.as_str())]
}

/// textContent HTML fragmentu bez bílých znaků.
fn text_of(h: &str) -> String {
    let mut o = String::new();
    let mut in_tag = false;
    for c in h.chars() {
        match c {
            '<' => in_tag = true,
            '>' if in_tag => in_tag = false,
            _ if !in_tag => o.push(c),
            _ => {}
        }
    }
    let o = o.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", "\"").replace("&#39;", "'").replace("&nbsp;", "\u{a0}").replace("&amp;", "&");
    o.chars().filter(|c| !c.is_whitespace()).collect()
}
fn ws_strip(s: &str) -> String {
    s.chars().filter(|c| !c.is_whitespace()).collect()
}
fn unesc(s: &str) -> String {
    s.replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", "\"").replace("&#39;", "'").replace("&nbsp;", "\u{a0}").replace("&amp;", "&")
}
/// Převod značek na tvar, jaký vrací `innerHTML` prohlížeče (SVG prvky s koncovou značkou, entity).
fn serialize_like_browser(s: &str) -> String {
    let mut o = String::new();
    let mut rest = s;
    while let Some(i) = rest.find('<') {
        let txt = unesc(&rest[..i]);
        o += &txt.replace('&', "&amp;").replace('\u{a0}', "&nbsp;").replace('<', "&lt;").replace('>', "&gt;");
        let j = rest[i..].find('>').unwrap() + i;
        let tag = &rest[i + 1..j];
        rest = &rest[j + 1..];
        if tag.starts_with('/') {
            o += &format!("<{tag}>");
            continue;
        }
        let selfc = tag.ends_with('/');
        let tag = tag.trim_end_matches('/');
        let (name, attrs) = tag.split_once(' ').unwrap_or((tag, ""));
        o.push('<');
        o += name;
        // atributy name="value"
        let mut a = attrs;
        while let Some(eq) = a.find("=\"") {
            let an = a[..eq].trim();
            let vs = eq + 2;
            let ve = a[vs..].find('"').unwrap() + vs;
            let v = unesc(&a[vs..ve]);
            o += &format!(" {}=\"{}\"", an, v.replace('&', "&amp;").replace('\u{a0}', "&nbsp;").replace('"', "&quot;"));
            a = &a[ve + 1..];
        }
        o.push('>');
        if selfc {
            o += &format!("</{name}>");
        }
    }
    o += &unesc(rest).replace('&', "&amp;").replace('\u{a0}', "&nbsp;").replace('<', "&lt;").replace('>', "&gt;");
    o
}
fn sha(s: &str) -> String {
    let mut h = Sha256::new();
    h.update(s.as_bytes());
    h.finalize().iter().map(|b| format!("{b:02x}")).collect()
}

fn db() -> Db {
    Db::build(&BaseDb::embedded(), &Store::default())
}

fn short_json(e: &Ev) -> Value {
    let mut m = serde_json::Map::new();
    m.insert("prot".into(), json!(e.short.prot));
    m.insert("rcd".into(), json!(e.short.rcd));
    m.insert("cab".into(), json!(e.short.cab));
    if let Some(d) = e.short.du {
        m.insert("du".into(), num(d));
    }
    Value::Object(m)
}

fn check_case(d: &mut Diff, db: &Db, c: &Value) {
    let name = c["name"].as_str().unwrap().to_string();
    let mut ids = SeqIds(1000);
    let mut p = load_prj(&c["prj"], &mut ids);
    let pj = p.to_json();
    if !jeq(&pj, &c["prj"]) {
        d.add("loadPrj", format!("{name}: {} ≠ {}", pj, c["prj"]));
    }
    let calc = recalc(db, &mut p);
    let items = c["items"].as_array().unwrap();
    if items.len() != p.items.len() {
        d.add("items.len", name.clone());
        return;
    }
    for (k, gi) in items.iter().enumerate() {
        let it = &p.items[k];
        let e = &calc.ev[k];
        let tag = format!("{name} {} ({} {})", it.id, it.kind, it.type_);
        if !jeq(&it.to_json(), &gi["item"]) {
            d.add("item", format!("{tag}: {} ≠ {}", it.to_json(), gi["item"]));
        }
        for (f, mine) in [("ib", num(e.ib)), ("P", num(e.p))] {
            if !jeq(&mine, &gi[f]) {
                d.add(f, format!("{tag}: {mine} ≠ {}", gi[f]));
            }
        }
        if json!(e.pass) != gi["pass"] {
            d.add("pass", format!("{tag}: {} ≠ {}", e.pass, gi["pass"]));
        }
        if json!(e.err) != gi["err"] || json!(e.warn) != gi["warn"] {
            d.add("err/warn", format!("{tag}: {}/{} ≠ {}/{}", e.err, e.warn, gi["err"], gi["warn"]));
        }
        let ph = if e.phase.is_empty() { Value::Null } else { json!(e.phase) };
        if !jeq(&ph, &gi["phase"]) {
            d.add("phase", format!("{tag}: {ph} ≠ {}", gi["phase"]));
        }
        if !jeq(&short_json(e), &gi["short"]) {
            d.add("short", format!("{tag}: {} ≠ {}", short_json(e), gi["short"]));
        }
        if !jeq(&onum(e.total), &gi["total"]) {
            d.add("total", format!("{tag}: {:?} ≠ {}", e.total, gi["total"]));
        }
        let msgs: Vec<Value> = e.msgs.iter().map(|m| json!([m.cls, m.t, m.p, m.std])).collect();
        let gm = gi["msgs"].as_array().unwrap();
        if msgs.len() != gm.len() {
            d.add("msgs.len", format!("{tag}: {:?} ≠ {:?}", msgs.iter().map(|m| m[1].clone()).collect::<Vec<_>>(), gm.iter().map(|m| m[1].clone()).collect::<Vec<_>>()));
        } else {
            for (a, b) in msgs.iter().zip(gm) {
                if !jeq(a, b) {
                    d.add("msgs", format!("{tag}: {a} ≠ {b}"));
                }
            }
        }
        let bom: Vec<Value> = e
            .bom
            .iter()
            .map(|l| {
                let [v, s] = pr_l(&l.pr);
                json!([l.bmk, l.desc, l.m, l.code, l.ord, num(l.q), l.unit, v, s, l.ver])
            })
            .collect();
        if !jeq(&Value::Array(bom.clone()), &gi["bom"]) {
            d.add("bom", format!("{tag}: {} ≠ {}", Value::Array(bom), gi["bom"]));
        }
        let t = &gi["txt"];
        for (f, mine) in [("kpis", &e.kpis), ("meters", &e.meters), ("reco", &e.reco), ("mfr", &e.mfr), ("norm", &e.norm), ("dc", &e.dc_html), ("cmp", &e.cmp)] {
            let a = text_of(mine);
            let b = ws_strip(t[f].as_str().unwrap_or(""));
            if a != b {
                let i = a.chars().zip(b.chars()).take_while(|(x, y)| x == y).count();
                let ctx = |s: &str| s.chars().skip(i.saturating_sub(40)).take(120).collect::<String>();
                d.add(&format!("txt.{f}"), format!("{tag}:\n   rust: …{}\n   js:   …{}", ctx(&a), ctx(&b)));
            }
        }
    }
    // souhrn
    let s = &calc.sum;
    let g = &c["sum"];
    let ph = |a: &[f64; 3]| json!({"L1": a[0], "L2": a[1], "L3": a[2]});
    let groups: Vec<Value> = s.groups.iter().map(|x| json!([x.u, x.items.iter().map(|&i| p.items[i].id.clone()).collect::<Vec<_>>(), num(x.i), num(x.src)])).collect();
    let mine = json!({
        "Lph": ph(&s.lph), "pv": ph(&s.pv), "beta": s.beta, "Imax": num(s.imax), "mainIn": onum(s.main_in), "Pac": num(s.pac), "Ppv": num(s.ppv),
        "tot": pr_l(&s.tot), "bad": s.bad.iter().map(|&i| p.items[i].id.clone()).collect::<Vec<_>>(), "err": s.err, "warn": s.warn, "groups": groups
    });
    if !jeq(&mine, g) {
        d.add("sum", format!("{name}: {mine} ≠ {g}"));
    }
    // kusovník
    let a = bom_agg(&calc);
    let rows: Vec<Value> = a
        .rows
        .iter()
        .map(|r| {
            let [v, st] = pr_l(&r.pr);
            json!([r.pos, r.bmk, r.desc, r.m, r.code, r.ord, num(r.q), r.unit, v, st, r.ver, r.bmks])
        })
        .collect();
    let mine = json!({"rows": rows, "known": num(a.known), "missing": a.missing});
    if !jeq(&mine, &c["bom"]) {
        d.add("bomAgg", format!("{name}: {mine} ≠ {}", c["bom"]));
    }
    // výkres
    let mut ws = Workspace::new();
    ws.name = "Golden".into();
    ws.projects.push(p.clone());
    for (pg, key) in [("AC", "svgAC"), ("DC", "svgDC")] {
        let page = draw_page(&p, &calc, pg, &PageInfo { ws_name: None, pcode: ws.pcode(0), date: DATE, sel: None }, DrawOpts::default());
        let full = format!("{}|{}", page.view_box(), serialize_like_browser(&page.svg));
        let gold = c[key].as_str().unwrap();
        let ok = if gold.len() == 64 { sha(&full) == gold } else { full == gold };
        if !ok {
            let msg = if gold.len() == 64 {
                format!("{name} {pg}: hash")
            } else {
                let i = full.chars().zip(gold.chars()).take_while(|(x, y)| x == y).count();
                let ctx = |s: &str| s.chars().skip(i.saturating_sub(80)).take(240).collect::<String>();
                format!("{name} {pg}:\n   rust: …{}\n   js:   …{}", ctx(&full), ctx(gold))
            };
            d.add(&format!("svg{pg}"), msg);
        }
    }
    // CSV a tisk
    if let Some(csv) = c["csv"].as_array() {
        let (nm, txt) = bom_csv(&ws, &p, &a, None);
        if nm != csv[0].as_str().unwrap() || txt != csv[1].as_str().unwrap() {
            d.add("csv", format!("{name}: {nm}\n{txt}\n≠\n{}\n{}", csv[0], csv[1].as_str().unwrap()));
        }
    }
    if let Some(pr) = c["print"].as_str() {
        let mine = serialize_like_browser(&print_prj(&ws, &p, Some(0), &calc, &a, DATE));
        if mine != pr {
            let i = mine.chars().zip(pr.chars()).take_while(|(x, y)| x == y).count();
            let ctx = |s: &str| s.chars().skip(i.saturating_sub(60)).take(200).collect::<String>();
            d.add("print", format!("{name}:\n   rust: …{}\n   js:   …{}", ctx(&mine), ctx(pr)));
        }
    }
    // nové spotřebiče (makeItem + autoPlace)
    if let Some(made) = c["made"].as_array() {
        let pr = &c["prj"];
        let mut q = load_prj(&json!({"name": "T", "supply": pr["supply"], "earth": pr["earth"], "category": pr["category"], "prot": pr["prot"], "ra": 30, "items": []}), &mut ids);
        for m in made {
            let it = make_item(&mut q, m["kind"].as_str().unwrap(), m["type"].as_str().unwrap(), &mut ids);
            q.items.push(it);
            let i = q.items.len() - 1;
            auto_place(&mut q, i);
        }
        for (it, m) in q.items.iter().zip(made) {
            let mut a = it.to_json();
            let mut b = m["item"].clone();
            a.as_object_mut().unwrap().remove("id");
            b.as_object_mut().unwrap().remove("id");
            if !jeq(&a, &b) {
                d.add("makeItem", format!("{name}: {a} ≠ {b}"));
            }
        }
    }
}

#[test]
fn golden_parity() {
    let g = golden();
    let db = db();
    let mut d = Diff::default();
    for c in g["cases"].as_array().unwrap() {
        check_case(&mut d, &db, c);
    }
    // zakázka
    let w = &g["ws"];
    let mut ids = SeqIds(5000);
    let mut ws = load_ws(&w["json"], &mut ids).expect("zakázka");
    let wa = ws_agg(&db, &mut ws);
    let rows: Vec<Value> = wa.agg.rows.iter().map(|r| json!([r.pos, r.desc, r.m, r.code, num(r.q), r.qp.iter().map(|&v| num(v)).collect::<Vec<_>>(), r.unit, r.bmks])).collect();
    let mine = json!({"rows": rows, "known": num(wa.agg.known), "missing": wa.agg.missing});
    if !jeq(&mine, &w["agg"]) {
        d.add("wsAgg", format!("{mine} ≠ {}", w["agg"]));
    }
    let (nm, txt) = bom_csv(&ws, &ws.projects[0], &wa.agg, Some(&wa.per));
    if nm != w["csv"][0].as_str().unwrap() || txt != w["csv"][1].as_str().unwrap() {
        d.add("wsCsv", format!("{nm}\n{txt}\n≠\n{}\n{}", w["csv"][0], w["csv"][1].as_str().unwrap()));
    }
    let pr = serialize_like_browser(&print_ws(&ws, &wa, DATE));
    let gp = w["print"].as_str().unwrap();
    if pr != gp {
        let i = pr.chars().zip(gp.chars()).take_while(|(x, y)| x == y).count();
        let ctx = |s: &str| s.chars().skip(i.saturating_sub(60)).take(200).collect::<String>();
        d.add("wsPrint", format!("\n   rust: …{}\n   js:   …{}", ctx(&pr), ctx(gp)));
    }
    if !d.n.is_empty() {
        for e in &d.ex {
            eprintln!("{e}");
        }
        eprintln!("ROZDÍLY: {:?}", d.n);
        panic!("výstupy se liší od verze 1.6");
    }
}
