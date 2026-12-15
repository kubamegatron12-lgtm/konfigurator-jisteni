//! Online katalogy výrobců: rozbor textu katalogových listů OEZ Minia (PDF) a stránek e-shopu Schrack.
//! Stahování a převod PDF na text zajišťuje aplikace; zde jsou jen čisté funkce (testovatelné bez sítě).

use crate::data::{Dev, OezData, Price};
use crate::eval::js_number;
use regex::Regex;

/// Řada OEZ: zkratka, URL oficiálního katalogového listu, vypínací schopnost Icn [kA].
pub struct Series {
    pub ser: &'static str,
    pub url: &'static str,
    pub icn: f64,
}

/// Katalogové listy OEZ (verze 1.6 – `oez-parse.js`).
pub const SERIES: [Series; 6] = [
    Series { ser: "LTE", url: "https://www.oez.cz/zbozi-prilohy/150926_LTE-MI01-2024-CZ.pdf", icn: 6.0 },
    Series { ser: "LTN", url: "https://www.oez.cz/zbozi-prilohy/151349_LTN-MI01-2024-CZ.pdf", icn: 10.0 },
    Series { ser: "LTP", url: "https://www.oez.cz/zbozi-prilohy/150928_LTP-MI01-2024-CZ.pdf", icn: 6.0 },
    Series { ser: "LFE", url: "https://www.oez.cz/zbozi-prilohy/150923_LFE-MI01-2024-CZ.pdf", icn: 6.0 },
    Series { ser: "OLE", url: "https://www.oez.cz/zbozi-prilohy/141059_OLE_MI01-2022-CZ.pdf", icn: 6.0 },
    Series { ser: "OLI", url: "https://www.oez.cz/zbozi-prilohy/150968_OLI-MI01-2024-CZ.pdf", icn: 10.0 },
];

/// Sloučí bílé znaky do jedné mezery (jako `text.replace(/\s+/g, ' ')`).
pub fn collapse_ws(s: &str) -> String {
    let mut o = String::with_capacity(s.len());
    let mut sp = false;
    for c in s.chars() {
        if c.is_whitespace() {
            if !sp {
                o.push(' ');
            }
            sp = true;
        } else {
            o.push(c);
            sp = false;
        }
    }
    o
}

/// Rozbor textu katalogového listu řady `ser`: hledá dvojice „typové označení  OEZ:číslo“.
pub fn parse_text(ser: &Series, text: &str) -> (Vec<Dev>, Vec<Dev>) {
    let (icn, doc) = (ser.icn, ser.url.to_string());
    let mut mcb = Vec::new();
    let mut rcd = Vec::new();
    let mut seen: Vec<String> = Vec::new();
    let re = Regex::new(&format!(r"\b({}-[0-9A-Z,-]+?)\s+OEZ:\s?(\d{{5}})", ser.ser)).unwrap();
    let re_uc = Regex::new(r"^LTN-UC-([0-9,]+)([BCZ])-(1|2)$").unwrap();
    let re_mcb = Regex::new(&format!(r"^{}-([0-9,]+)([BCDKZ])-(1|1N|3|3N)$", ser.ser)).unwrap();
    let re_lfe = Regex::new(r"^LFE-(\d+)-(2|4)-030(A|AC|F|B)$").unwrap();
    let re_rcbo = Regex::new(r"^(OLE|OLI)-(\d+)([BC])-1N-030(A|AC|F)(-K)?$").unwrap();
    let num = |s: &str| js_number(&s.replacen(',', ".", 1));
    let base = |t: &str, ord: &str| Dev { m: "OEZ".into(), code: t.into(), ord: ord.into(), ver: "katalog".into(), doc: doc.clone(), price: None, ..Dev::default() };
    for m in re.captures_iter(text) {
        let t = m[1].to_string();
        let ord = format!("OEZ:{}", &m[2]);
        if seen.contains(&t) {
            continue;
        }
        seen.push(t.clone());
        if let Some(x) = re_uc.captures(&t) {
            let p = x[3].to_string();
            mcb.push(Dev { s: "LTN-UC".into(), in_: num(&x[1]), ch: x[2].into(), icn: 10.0, dc: Some(if p == "1" { 220.0 } else { 440.0 }), p, ..base(&t, &ord) });
        } else if let Some(x) = re_mcb.captures(&t) {
            mcb.push(Dev { s: ser.ser.into(), in_: num(&x[1]), ch: x[2].into(), p: x[3].into(), icn, ..base(&t, &ord) });
        } else if let Some(x) = re_lfe.captures(&t) {
            rcd.push(Dev { s: "LFE".into(), kind: "RCCB".into(), in_: num(&x[1]), p: x[2].into(), t: x[3].into(), icn: 6.0, ..base(&t, &ord) });
        } else if let Some(x) = re_rcbo.captures(&t) {
            rcd.push(Dev { s: x[1].into(), kind: "RCBO".into(), in_: num(&x[2]), ch: x[3].into(), p: "1N".into(), t: x[4].into(), icn, ..base(&t, &ord) });
        }
    }
    (mcb, rcd)
}

/// Výsledek aktualizace katalogu OEZ ze všech řad (chyby jednotlivých řad se zaznamenají).
pub fn merge(results: Vec<(&Series, Result<String, String>)>, date: String) -> OezData {
    let mut out = OezData { date, ..OezData::default() };
    for (s, r) in results {
        match r {
            Ok(text) => {
                let (m, r) = parse_text(s, &collapse_ws(&text));
                out.mcb.extend(m);
                out.rcd.extend(r);
            }
            Err(e) => out.errors.push(format!("{}: {}", s.ser, e)),
        }
    }
    out
}

/// Weby výrobců, ke kterým smí aplikace přistupovat online.
pub const ALLOWED: [&str; 11] = ["oez.cz", "oez.com", "schrack.com", "schrackcdn.com", "schrack.cz", "siemens.com", "cicservice.siemens.com", "eaton.com", "lapp.com", "lappkabel.cz", "hornbach.cz"];
/// Identifikace klienta v HTTP požadavcích.
pub const UA: &str = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KonfiguratorJisteni/1.0";

/// Hostitel z URL (jen schémata http/https).
pub fn host_of(url: &str) -> Option<String> {
    let rest = url.strip_prefix("https://").or_else(|| url.strip_prefix("http://"))?;
    let end = rest.find(['/', '?', '#']).unwrap_or(rest.len());
    let auth = &rest[..end];
    let auth = auth.rsplit('@').next().unwrap_or(auth);
    let host = auth.split(':').next().unwrap_or("").to_ascii_lowercase();
    if host.is_empty() {
        None
    } else {
        Some(host)
    }
}
/// Je URL na povoleném webu výrobce?
pub fn allowed(url: &str) -> bool {
    match host_of(url) {
        Some(h) => ALLOWED.iter().any(|d| h == *d || h.ends_with(&format!(".{d}"))),
        None => false,
    }
}

/// URL produktu Schrack v e-shopu (jistič BM6).
pub fn schrack_url(it: &Dev) -> String {
    if it.doc.contains("schrack.com/shop") {
        return it.doc.clone();
    }
    format!("https://www.schrack.com/shop/miniature-circuit-breaker-mcb-{}-{}a-{}-pole-6ka-{}.html", it.ch.to_lowercase(), crate::util::js_num(it.in_), it.p, it.code.to_lowercase())
}

/// Odkazy na datasheety Schrack (PDF na CDN) ve stránce e-shopu.
pub fn schrack_datasheets(html: &str) -> Vec<String> {
    let re = Regex::new(r#"https://image\.schrackcdn\.com/datenblaetter/[^"']+\.pdf"#).unwrap();
    let mut v: Vec<String> = Vec::new();
    for m in re.find_iter(html) {
        let s = m.as_str().to_string();
        if !v.contains(&s) {
            v.push(s);
        }
    }
    v
}

/// Ceníková cena produktu Schrack ze stránky e-shopu (EUR bez DPH).
pub fn schrack_price(html: &str, it: &Dev, url: &str, date: &str) -> Result<Price, String> {
    let re = Regex::new(r#""id":"([A-Z0-9]+)--","brand":"[^"]*","category":"[^"]*","price":([0-9.]+)"#).unwrap();
    let m = re.captures(html).ok_or_else(|| format!("Produkt nenalezen: {}", it.code))?;
    if m[1] != it.code.to_uppercase() {
        return Err(format!("Produkt nenalezen: {}", it.code));
    }
    let v = js_number(&m[2]);
    Ok(Price { v: crate::util::js_round(v * 100.0) / 100.0, cur: "EUR".into(), vat: false, src: "Schrack e-shop (ceník)".into(), url: url.into(), date: date.into(), imp: false })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parse_oez() {
        let t = "Typ LTE-16B-1 OEZ:41611 x LTE-16B-1 OEZ:41611 LTE-0,5C-3N OEZ: 41700 LTN-UC-10C-2 OEZ:44001 LTN-25B-1N OEZ:12345";
        let (m, r) = parse_text(&SERIES[0], t);
        assert_eq!(m.len(), 2);
        assert_eq!(m[0].code, "LTE-16B-1");
        assert_eq!(m[0].ord, "OEZ:41611");
        assert_eq!(m[1].in_, 0.5);
        assert_eq!(m[1].p, "3N");
        assert!(r.is_empty());
        let (m, _) = parse_text(&SERIES[1], t);
        assert_eq!(m.len(), 2);
        assert_eq!(m[0].s, "LTN-UC");
        assert_eq!(m[0].dc, Some(440.0));
        let (_, r) = parse_text(&SERIES[4], "OLE-16B-1N-030A OEZ:41790 OLE-10C-1N-030AC-K OEZ:41791");
        assert_eq!(r.len(), 2);
        assert_eq!(r[1].t, "AC");
        assert_eq!(r[1].kind, "RCBO");
        let (_, r) = parse_text(&SERIES[3], "LFE-40-4-030A OEZ:43210");
        assert_eq!((r[0].in_, r[0].p.as_str(), r[0].t.as_str()), (40.0, "4", "A"));
    }

    #[test]
    fn hosts() {
        assert!(allowed("https://www.oez.cz/zbozi-prilohy/x.pdf"));
        assert!(allowed("https://image.schrackcdn.com/datenblaetter/a.pdf"));
        assert!(!allowed("https://evil-oez.cz/"));
        assert!(!allowed("https://oez.cz.evil.com/"));
        assert!(!allowed("file:///c:/x"));
        assert_eq!(host_of("https://user@Www.Eaton.com:443/a"), Some("www.eaton.com".into()));
    }

    #[test]
    fn schrack() {
        let it = Dev { code: "BM617116".into(), ch: "B".into(), in_: 16.0, p: "1".into(), ..Dev::default() };
        assert_eq!(schrack_url(&it), "https://www.schrack.com/shop/miniature-circuit-breaker-mcb-b-16a-1-pole-6ka-bm617116.html");
        let html = r#"x "id":"BM617116--","brand":"Schrack","category":"MCB","price":4.567 y 'https://image.schrackcdn.com/datenblaetter/h_bm617116--_de.pdf' "https://image.schrackcdn.com/datenblaetter/h_bm617116--_de.pdf""#;
        let p = schrack_price(html, &it, "u", "2026-12-15").unwrap();
        assert_eq!(p.v, 4.57);
        assert_eq!(schrack_datasheets(html).len(), 1);
        let other = Dev { code: "BM617120".into(), ..it };
        assert!(schrack_price(html, &other, "u", "d").is_err());
    }
}
