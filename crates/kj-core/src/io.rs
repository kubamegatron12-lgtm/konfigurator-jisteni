//! Soubory zakázky a projektu (.kjz, .kjp), import ceníku CSV a ukázková zakázka.

use crate::data::{Db, Dev, Price, Store};
use crate::model::{Project, Workspace};
use crate::prj::{auto_place, load_prj, load_ws, make_item, IdGen};
use serde_json::{Map, Value};

/// Obsah uloženého souboru (`JSON.stringify(…, null, 1)`).
pub fn file_json(kind: &str, saved_iso: &str, body_key: &str, body: Value) -> String {
    let mut m = Map::new();
    m.insert("app".into(), Value::String("konfigurator-jisteni".into()));
    m.insert("ver".into(), Value::String(crate::APP_VER.into()));
    m.insert("type".into(), Value::String(kind.into()));
    m.insert("saved".into(), Value::String(saved_iso.into()));
    m.insert(body_key.into(), body);
    to_json_indent1(&Value::Object(m))
}

/// `JSON.stringify(v, null, 1)` – odsazení jednou mezerou.
pub fn to_json_indent1(v: &Value) -> String {
    let mut buf = Vec::new();
    let fmt = serde_json::ser::PrettyFormatter::with_indent(b" ");
    let mut ser = serde_json::Serializer::with_formatter(&mut buf, fmt);
    serde::Serialize::serialize(v, &mut ser).expect("serializace JSON");
    String::from_utf8(buf).expect("UTF-8")
}

/// Text souboru: UTF-8, jinak CP1250 (české ceníky), bez BOM.
pub fn decode_text(bytes: &[u8]) -> String {
    let s = String::from_utf8_lossy(bytes);
    let s = if s.contains('\u{FFFD}') { encoding_rs::WINDOWS_1250.decode(bytes).0.into_owned() } else { s.into_owned() };
    s.strip_prefix('\u{feff}').map(|x| x.to_string()).unwrap_or(s)
}

/// Obsah otevřeného souboru .kjz / .kjp / .json.
pub enum Opened {
    /// celá zakázka (nahradí aktuální)
    Ws(Workspace),
    /// projekty k přidání do zakázky
    Projects(Vec<Project>),
}

/// Rozbor otevřeného souboru (`openAny`). `as_import` = přidat projekty i ze souboru zakázky.
pub fn open_file(text: &str, as_import: bool, ids: &mut dyn IdGen) -> Result<Opened, String> {
    let o: Value = serde_json::from_str(text).map_err(|e| e.to_string())?;
    let ws_projects = o.get("ws").and_then(|w| w.get("projects")).and_then(|p| p.as_array());
    if let (Some(_), false) = (ws_projects, as_import) {
        return load_ws(&o["ws"], ids).map(Opened::Ws).ok_or_else(|| "zakázka neobsahuje žádný projekt".to_string());
    }
    let list: Vec<Value> = match ws_projects {
        Some(p) => p.clone(),
        None => vec![o.get("prj").cloned().unwrap_or_else(|| o.clone())],
    };
    if !list.iter().all(|p| p.get("items").map(|i| i.is_array()).unwrap_or(false)) {
        return Err("soubor neobsahuje projekt ani zakázku konfigurátoru".into());
    }
    Ok(Opened::Projects(list.iter().map(|p| load_prj(p, ids)).collect()))
}

/// Skloňování počtu projektů.
pub fn n_proj(n: usize) -> String {
    format!(
        "{} {}",
        n,
        if n == 1 {
            "projekt"
        } else if (2..=4).contains(&n) {
            "projekty"
        } else {
            "projektů"
        }
    )
}

/// Ukázková zakázka (`demoWs`).
pub fn demo_ws(ids: &mut dyn IdGen) -> Workspace {
    let mut ws = Workspace { name: "Rodinný dům – ukázka".into(), ..Workspace::new() };
    let mut mk = |name: &str, code: &str, list: &[(&str, &str, &str)]| {
        let mut p = Project::new(ids.prj_id());
        p.name = name.into();
        p.code = code.into();
        for (k, t, n) in list {
            let mut it = make_item(&mut p, k, t, ids);
            it.name = (*n).into();
            p.items.push(it);
            let i = p.items.len() - 1;
            auto_place(&mut p, i);
        }
        p
    };
    let a = mk(
        "Hlavní rozvaděč RD",
        "+RH",
        &[
            ("ac", "light", "Osvětlení – obytné místnosti"),
            ("ac", "socket", "Zásuvky – kuchyň"),
            ("ac", "socket", "Zásuvky – pokoje"),
            ("ac", "heating", "Sporák / trouba"),
            ("dc", "dcLed", "LED pásky 24 V"),
        ],
    );
    let b = mk("Podružný rozvaděč – garáž", "+RG", &[("ac", "light", "Osvětlení garáže"), ("ac", "socket", "Zásuvky garáž / dílna"), ("ac", "ev", "Wallbox EV")]);
    ws.projects = vec![a, b];
    ws.active = 0;
    ws
}

/// Zakázka z úložiště (`wsInit`): uložená zakázka, starší uložený projekt, jinak ukázka.
pub fn ws_from_store(st: &Store, ids: &mut dyn IdGen) -> Workspace {
    if let Some(ws) = st.ws.as_ref().and_then(|w| load_ws(w, ids)) {
        return ws;
    }
    if let Some(p) = st.prj.as_ref().filter(|p| p.get("items").map(|i| i.is_array()).unwrap_or(false)) {
        let p = load_prj(p, ids);
        return Workspace { name: format!("Zakázka – {}", p.name), projects: vec![p], ..Workspace::new() };
    }
    demo_ws(ids)
}

// ---------------------------------------------------------------- import ceníku CSV

/// Rozbor CSV (oddělovač ; nebo , podle prvního řádku, uvozovky dle RFC 4180).
pub fn parse_csv(t: &str) -> Vec<Vec<String>> {
    let first = t.split('\n').next().unwrap_or("").trim_end_matches('\r');
    let d = if first.matches(';').count() >= first.matches(',').count() { ';' } else { ',' };
    let ch: Vec<char> = t.chars().collect();
    let mut rows: Vec<Vec<String>> = Vec::new();
    let (mut row, mut cur, mut q) = (Vec::new(), String::new(), false);
    let mut i = 0;
    while i < ch.len() {
        let c = ch[i];
        if q {
            if c == '"' {
                if ch.get(i + 1) == Some(&'"') {
                    cur.push('"');
                    i += 1;
                } else {
                    q = false;
                }
            } else {
                cur.push(c);
            }
        } else if c == '"' {
            q = true;
        } else if c == d {
            row.push(std::mem::take(&mut cur));
        } else if c == '\n' || c == '\r' {
            if c == '\r' && ch.get(i + 1) == Some(&'\n') {
                i += 1;
            }
            row.push(std::mem::take(&mut cur));
            rows.push(std::mem::take(&mut row));
        } else {
            cur.push(c);
        }
        i += 1;
    }
    if !cur.is_empty() || !row.is_empty() {
        row.push(cur);
        rows.push(row);
    }
    rows.into_iter().filter(|r| r.iter().any(|c| !c.trim().is_empty())).collect()
}

fn all_dev(db: &Db) -> impl Iterator<Item = &Dev> {
    db.mcb.iter().chain(db.rcd.iter()).chain(db.fuse.iter()).chain(db.fuse_holder.iter())
}

/// Návrh mapování sloupců: (sloupec s kódem, sloupec s cenou).
pub fn csv_guess(db: &Db, rows: &[Vec<String>]) -> (usize, usize) {
    let head = &rows[0];
    let mut codes: std::collections::HashSet<String> = std::collections::HashSet::new();
    for x in all_dev(db) {
        for c in [x.code.clone(), x.ord.clone(), x.ord.replace("OEZ:", "")] {
            if !c.is_empty() {
                codes.insert(c.to_uppercase());
            }
        }
    }
    let score = |j: usize| rows.iter().skip(1).take(199).filter(|r| codes.contains(&r.get(j).map(|s| s.trim().to_uppercase()).unwrap_or_default())).count();
    let mut idx: Vec<usize> = (0..head.len()).collect();
    idx.sort_by(|a, b| score(*b).cmp(&score(*a)));
    let code_col = idx.first().copied().unwrap_or(0);
    let re = regex::Regex::new(r"(?i)cen|price|kč|czk").unwrap();
    let price_col = head.iter().position(|h| re.is_match(h)).unwrap_or(if head.len() > 1 { 1 } else { 0 });
    (code_col, price_col)
}

/// Import cen ze sloupců CSV; vrací počet spárovaných cen.
pub fn csv_import(db: &Db, store: &mut Store, rows: &[Vec<String>], cc: usize, pc: usize, cur: &str, vat: bool, file: &str, date: &str) -> usize {
    let mut by_ord: std::collections::HashMap<String, String> = std::collections::HashMap::new();
    for x in all_dev(db) {
        if !x.ord.is_empty() {
            by_ord.insert(x.ord.to_uppercase(), x.code.clone());
            by_ord.insert(x.ord.replace("OEZ:", "").to_uppercase(), x.code.clone());
        }
        by_ord.insert(x.code.to_uppercase(), x.code.clone());
    }
    let mut n = 0;
    for r in rows.iter().skip(1) {
        let key = r.get(cc).map(|s| s.trim().to_uppercase()).unwrap_or_default();
        let raw: String = r.get(pc).map(|s| s.chars().filter(|c| !c.is_whitespace()).collect()).unwrap_or_default();
        let v = parse_float(&raw.replacen(',', ".", 1));
        if let (Some(code), Some(v)) = (by_ord.get(&key), v) {
            if v > 0.0 {
                store.prices.insert(code.clone(), Price { v, cur: cur.into(), vat, src: format!("Ceník {file}"), url: String::new(), date: date.into(), imp: true });
                n += 1;
            }
        }
    }
    n
}

/// `parseFloat` (číslo na začátku řetězce).
pub fn parse_float(s: &str) -> Option<f64> {
    let s = s.trim_start();
    let b = s.as_bytes();
    let mut i = 0;
    if i < b.len() && (b[i] == b'+' || b[i] == b'-') {
        i += 1;
    }
    let ds = i;
    while i < b.len() && b[i].is_ascii_digit() {
        i += 1;
    }
    if i < b.len() && b[i] == b'.' {
        i += 1;
        while i < b.len() && b[i].is_ascii_digit() {
            i += 1;
        }
    }
    if i == ds || (i == ds + 1 && b[ds] == b'.') {
        return None;
    }
    let mut e = i;
    if e < b.len() && (b[e] == b'e' || b[e] == b'E') {
        let mut k = e + 1;
        if k < b.len() && (b[k] == b'+' || b[k] == b'-') {
            k += 1;
        }
        let ks = k;
        while k < b.len() && b[k].is_ascii_digit() {
            k += 1;
        }
        if k > ks {
            e = k;
        }
    } else {
        e = i;
    }
    s[..e.max(i)].parse().ok()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::data::BaseDb;
    use crate::prj::SeqIds;

    #[test]
    fn csv() {
        let r = parse_csv("Kód;Cena Kč\r\n\"LTE-16B-1\";\"1 234,50\"\n;\nX;\"a\"\"b\"\n");
        assert_eq!(r.len(), 3);
        assert_eq!(r[1], vec!["LTE-16B-1", "1 234,50"]);
        assert_eq!(r[2][1], "a\"b");
        let r2 = parse_csv("a,b\n1,2");
        assert_eq!(r2[1], vec!["1", "2"]);
        assert_eq!(parse_float("12.5abc"), Some(12.5));
        assert_eq!(parse_float("abc"), None);
        assert_eq!(parse_float("-.5"), Some(-0.5));
    }

    #[test]
    fn import() {
        let base = BaseDb::embedded();
        let mut st = Store::default();
        let db = Db::build(&base, &st);
        let oez = db.mcb.iter().find(|x| x.m == "OEZ" && x.ord.starts_with("OEZ:")).unwrap().clone();
        let num = oez.ord.replace("OEZ:", "");
        let rows = parse_csv(&format!("Objednací číslo;Název;Cena bez DPH\n{num};x;\"1 000,5\"\nNEEXISTUJE;y;5\n"));
        let (cc, pc) = csv_guess(&db, &rows);
        assert_eq!((cc, pc), (0, 2));
        let n = csv_import(&db, &mut st, &rows, cc, pc, "CZK", false, "c.csv", "2026-12-15");
        assert_eq!(n, 1);
        let p = &st.prices[&oez.code];
        assert_eq!((p.v, p.imp, p.src.as_str()), (1000.5, true, "Ceník c.csv"));
    }

    #[test]
    fn files() {
        let mut ids = SeqIds(0);
        let ws = demo_ws(&mut ids);
        assert_eq!(ws.projects.len(), 2);
        assert_eq!(ws.projects[0].items.len(), 5);
        assert_eq!(ws.projects[0].items[4].kind, "dc");
        let txt = file_json("zakazka", "2026-12-15T10:00:00.000Z", "ws", ws.to_json());
        assert!(txt.starts_with("{\n \"app\": \"konfigurator-jisteni\",\n \"ver\": "));
        match open_file(&txt, false, &mut ids).unwrap() {
            Opened::Ws(w) => assert_eq!(w.projects[1].items.len(), 3),
            _ => panic!(),
        }
        match open_file(&txt, true, &mut ids).unwrap() {
            Opened::Projects(p) => assert_eq!(p.len(), 2),
            _ => panic!(),
        }
        assert!(open_file("{\"a\":1}", false, &mut ids).is_err());
        assert_eq!(decode_text(b"\xef\xbb\xbfab"), "ab");
        assert_eq!(decode_text(b"\x9e\xe1"), "žá");
        assert_eq!(n_proj(1), "1 projekt");
        assert_eq!(n_proj(3), "3 projekty");
        assert_eq!(n_proj(5), "5 projektů");
    }
}
