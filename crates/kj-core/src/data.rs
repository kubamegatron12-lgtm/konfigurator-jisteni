//! Databáze přístrojů a kabelů, uživatelské úložiště a výpočet cen.

use crate::util::cmp_f;
use serde::{Deserialize, Deserializer, Serialize};
use std::collections::BTreeMap;

/// Sazba DPH.
pub const VAT: f64 = 0.21;

/// Zdrojová databáze (z verze 1.6: `src/data.js`).
pub const DB_JSON: &str = include_str!("../data/db.json");

/// Cena položky.
#[derive(Clone, Debug, Serialize, Deserialize, PartialEq)]
pub struct Price {
    #[serde(deserialize_with = "de_f64")]
    pub v: f64,
    #[serde(default = "czk_cur")]
    pub cur: String,
    #[serde(default, deserialize_with = "de_bool")]
    pub vat: bool,
    #[serde(default, deserialize_with = "de_string")]
    pub src: String,
    #[serde(default, deserialize_with = "de_string")]
    pub url: String,
    #[serde(default, deserialize_with = "de_string")]
    pub date: String,
    #[serde(default, skip_serializing_if = "is_false", deserialize_with = "de_bool")]
    pub imp: bool,
}
fn czk_cur() -> String {
    "CZK".into()
}
fn is_false(b: &bool) -> bool {
    !*b
}

/// Přístroj (jistič, chránič/RCBO, pojistková vložka nebo pojistkový odpínač).
#[derive(Clone, Debug, Default, Serialize, Deserialize, PartialEq)]
pub struct Dev {
    #[serde(default, deserialize_with = "de_string")]
    pub m: String,
    #[serde(default, deserialize_with = "de_string")]
    pub s: String,
    #[serde(default, deserialize_with = "de_string")]
    pub code: String,
    #[serde(default, deserialize_with = "de_string")]
    pub ord: String,
    #[serde(rename = "In", default, deserialize_with = "de_f64")]
    pub in_: f64,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub ch: String,
    #[serde(default, deserialize_with = "de_string")]
    pub p: String,
    #[serde(default, deserialize_with = "de_f64")]
    pub icn: f64,
    #[serde(default, skip_serializing_if = "Option::is_none", deserialize_with = "de_opt_f64")]
    pub dc: Option<f64>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub eaton: Option<String>,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub kind: String,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub t: String,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub sys: String,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub size: String,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub cls: String,
    #[serde(default, skip_serializing_if = "Option::is_none", deserialize_with = "de_opt_f64")]
    pub max: Option<f64>,
    #[serde(default, skip_serializing_if = "String::is_empty", deserialize_with = "de_string")]
    pub fuse: String,
    #[serde(default, deserialize_with = "de_string")]
    pub ver: String,
    #[serde(default, deserialize_with = "de_string")]
    pub doc: String,
    #[serde(default)]
    pub price: Option<Price>,
    /// Cena zadaná uživatelem (jen za běhu).
    #[serde(skip)]
    pub user: bool,
}

impl Dev {
    pub fn is_dc(&self) -> bool {
        self.dc.map(|v| v != 0.0 && !v.is_nan()).unwrap_or(false)
    }
}

/// Kabel z databáze.
#[derive(Clone, Debug, Default, Serialize, Deserialize, PartialEq)]
pub struct Cable {
    #[serde(default, deserialize_with = "de_string")]
    pub fam: String,
    #[serde(default, deserialize_with = "de_string")]
    pub fmt: String,
    #[serde(rename = "S", default, deserialize_with = "de_f64")]
    pub s: f64,
    #[serde(default, deserialize_with = "de_string")]
    pub name: String,
    #[serde(default)]
    pub price: Option<Price>,
    #[serde(default, deserialize_with = "de_string")]
    pub art: String,
    #[serde(skip)]
    pub user: bool,
}

/// Zdrojová data databáze.
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct BaseDb {
    #[serde(default)]
    pub date: String,
    #[serde(default)]
    pub mcb: Vec<Dev>,
    #[serde(default)]
    pub rcd: Vec<Dev>,
    #[serde(default)]
    pub cables: Vec<Cable>,
    #[serde(default)]
    pub fuse: Vec<Dev>,
    #[serde(rename = "fuseHolder", default)]
    pub fuse_holder: Vec<Dev>,
}

impl BaseDb {
    pub fn embedded() -> BaseDb {
        serde_json::from_str(DB_JSON).expect("vestavěná databáze")
    }
}

/// Katalog OEZ načtený online z PDF.
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct OezData {
    #[serde(default)]
    pub mcb: Vec<Dev>,
    #[serde(default)]
    pub rcd: Vec<Dev>,
    #[serde(default)]
    pub errors: Vec<String>,
    #[serde(default)]
    pub date: String,
}

/// Záznam o poslední aktualizaci.
#[derive(Clone, Debug, Default, Serialize, Deserialize)]
pub struct StoreLog {
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub oez: Option<String>,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub schrack: Option<String>,
}

/// Uživatelské úložiště (soubor `db-user.json` v profilu aplikace, formát shodný s verzí 1.6).
#[derive(Clone, Debug, Serialize, Deserialize)]
pub struct Store {
    #[serde(default)]
    pub prices: BTreeMap<String, Price>,
    #[serde(default)]
    pub oez: Option<OezData>,
    #[serde(rename = "eurRate", default = "eur_def", deserialize_with = "de_f64")]
    pub eur_rate: f64,
    #[serde(rename = "dsMode", default = "ds_def", deserialize_with = "de_string")]
    pub ds_mode: String,
    #[serde(default)]
    pub theme: Option<String>,
    #[serde(default)]
    pub log: StoreLog,
    #[serde(default)]
    pub ui: serde_json::Value,
    #[serde(default)]
    pub prj: Option<serde_json::Value>,
    #[serde(default)]
    pub ws: Option<serde_json::Value>,
}
fn eur_def() -> f64 {
    24.3
}
fn ds_def() -> String {
    "app".into()
}
impl Default for Store {
    fn default() -> Self {
        Store { prices: BTreeMap::new(), oez: None, eur_rate: 24.3, ds_mode: "app".into(), theme: None, log: StoreLog::default(), ui: serde_json::Value::Null, prj: None, ws: None }
    }
}
impl Store {
    /// Načte úložiště z JSON; neplatné části nahradí výchozími hodnotami.
    pub fn from_json(s: &str) -> Store {
        let v: serde_json::Value = match serde_json::from_str(s) {
            Ok(v) => v,
            Err(_) => return Store::default(),
        };
        match serde_json::from_value::<Store>(v.clone()) {
            Ok(mut st) => {
                if !(st.eur_rate > 0.0) {
                    st.eur_rate = 24.3;
                }
                st
            }
            Err(_) => {
                // částečné načtení – ceny a zakázku zachovat, pokud jdou přečíst
                let mut st = Store::default();
                if let Some(p) = v.get("prices").and_then(|p| serde_json::from_value(p.clone()).ok()) {
                    st.prices = p;
                }
                st.ws = v.get("ws").cloned();
                st.prj = v.get("prj").cloned();
                st.ui = v.get("ui").cloned().unwrap_or_default();
                st
            }
        }
    }
}

/// Stav ceny.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum St {
    Verified,
    Yours,
    Estimate,
    Missing,
}
impl St {
    /// Text stavu jako ve verzi 1.6 (CSV, porovnání).
    pub fn as_str(self) -> &'static str {
        match self {
            St::Verified => "ověřeno",
            St::Yours => "vaše",
            St::Estimate => "odhad",
            St::Missing => "chybí",
        }
    }
}

/// Cena položky s DPH a její původ.
#[derive(Clone, Debug, PartialEq)]
pub struct Pr {
    pub vat: Option<f64>,
    pub st: St,
    pub src: Option<Price>,
    pub basis: Option<String>,
}
impl Pr {
    pub fn none() -> Pr {
        Pr { vat: None, st: St::Missing, src: None, basis: None }
    }
    /// `mulPr` – cena za množství.
    pub fn mul(&self, q: f64) -> Pr {
        Pr { vat: self.vat.map(|v| v * q), ..self.clone() }
    }
}

/// `sumPr` – součet cen (cena chybí, pokud chybí kterákoli).
pub fn sum_pr(ps: &[Pr]) -> Pr {
    let vat = if ps.iter().all(|p| p.vat.is_some()) { Some(ps.iter().fold(0.0, |a, p| a + p.vat.unwrap())) } else { None };
    let st = if ps.iter().any(|p| p.st == St::Missing) {
        St::Missing
    } else if ps.iter().any(|p| p.st == St::Estimate) {
        St::Estimate
    } else {
        St::Verified
    };
    Pr { vat, st, src: None, basis: None }
}

/// Počet pólů podle označení.
pub fn pcount(p: &str) -> f64 {
    match p {
        "1" => 1.0,
        "1N" | "2" => 2.0,
        "3" => 3.0,
        "3N" | "4" => 4.0,
        _ => 1.0,
    }
}

/// Databáze se započtenými uživatelskými cenami a online katalogem.
#[derive(Clone, Debug, Default)]
pub struct Db {
    pub date: String,
    pub mcb: Vec<Dev>,
    pub rcd: Vec<Dev>,
    pub fuse: Vec<Dev>,
    pub fuse_holder: Vec<Dev>,
    pub cables: Vec<Cable>,
    pub mfrs: Vec<String>,
    pub rcd_mfrs: Vec<String>,
    pub eur_rate: f64,
}

fn uniq(it: impl Iterator<Item = String>) -> Vec<String> {
    let mut v: Vec<String> = Vec::new();
    for s in it {
        if !v.contains(&s) {
            v.push(s);
        }
    }
    v
}

impl Db {
    /// `buildDb` z verze 1.6.
    pub fn build(base: &BaseDb, store: &Store) -> Db {
        let with_p = |x: &Dev| -> Dev {
            match store.prices.get(&x.code) {
                Some(u) => Dev { price: Some(u.clone()), user: true, ..x.clone() },
                None => x.clone(),
            }
        };
        let (mut mcb, mut rcd) = (base.mcb.clone(), base.rcd.clone());
        if let Some(oez) = store.oez.as_ref().filter(|o| !o.mcb.is_empty()) {
            let bp: BTreeMap<String, Price> = base.mcb.iter().chain(base.rcd.iter()).filter(|x| x.m == "OEZ" && x.price.is_some()).map(|x| (x.code.clone(), x.price.clone().unwrap())).collect();
            let fix = |x: &Dev| Dev { price: bp.get(&x.code).cloned(), ..x.clone() };
            mcb = oez.mcb.iter().map(fix).chain(base.mcb.iter().filter(|x| x.m != "OEZ").cloned()).collect();
            rcd = oez
                .rcd
                .iter()
                .map(fix)
                .chain(base.rcd.iter().filter(|x| x.m != "OEZ").cloned())
                .chain(base.rcd.iter().filter(|x| x.m == "OEZ" && !oez.rcd.iter().any(|y| y.code == x.code)).cloned())
                .collect();
        }
        let mcb: Vec<Dev> = mcb.iter().map(with_p).collect();
        let rcd: Vec<Dev> = rcd.iter().map(with_p).collect();
        let fuse: Vec<Dev> = base.fuse.iter().map(with_p).collect();
        let fuse_holder: Vec<Dev> = base.fuse_holder.iter().map(with_p).collect();
        let cables: Vec<Cable> = base
            .cables
            .iter()
            .map(|c| match store.prices.get(&c.name) {
                Some(u) => Cable { price: Some(u.clone()), user: true, ..c.clone() },
                None => c.clone(),
            })
            .collect();
        let mfrs = uniq(mcb.iter().filter(|x| !x.is_dc()).map(|x| x.m.clone()));
        let rcd_mfrs = uniq(rcd.iter().map(|x| x.m.clone()));
        Db { date: base.date.clone(), mcb, rcd, fuse, fuse_holder, cables, mfrs, rcd_mfrs, eur_rate: store.eur_rate }
    }

    pub fn device_count(&self) -> usize {
        self.mcb.len() + self.rcd.len() + self.fuse.len() + self.fuse_holder.len()
    }

    /// Výrobci pro daný druh jištění.
    pub fn mfrs_for(&self, prot: &str) -> Vec<String> {
        if prot == "mcb" {
            self.mfrs.clone()
        } else {
            let sys = if prot == "fuseD" { "D" } else { "C" };
            uniq(self.fuse.iter().filter(|x| x.sys == sys).map(|x| x.m.clone()))
        }
    }
    pub fn fix_mfr(&self, m: &str, prot: &str) -> String {
        let l = self.mfrs_for(prot);
        if l.iter().any(|x| x == m) {
            m.to_string()
        } else {
            l.first().cloned().unwrap_or_default()
        }
    }

    /// Cena s DPH v Kč.
    pub fn to_vat(&self, pr: &Price) -> f64 {
        let v = if pr.cur == "EUR" { pr.v * self.eur_rate } else { pr.v };
        if pr.vat {
            v
        } else {
            v * (1.0 + VAT)
        }
    }

    fn price_of(&self, item: &Dev, list: &[Dev], tiers: &[&dyn Fn(&Dev) -> bool]) -> Pr {
        if let Some(p) = &item.price {
            return Pr { vat: Some(self.to_vat(p)), st: if item.user { St::Yours } else { St::Verified }, src: Some(p.clone()), basis: None };
        }
        for same in tiers {
            let mut peers: Vec<&Dev> = list.iter().filter(|x| x.price.is_some() && same(x)).collect();
            if peers.is_empty() {
                continue;
            }
            let pi = pcount(&item.p);
            peers.sort_by(|a, b| cmp_f((pcount(&a.p) - pi).abs(), (pcount(&b.p) - pi).abs()).then(cmp_f((a.in_ - item.in_).abs(), (b.in_ - item.in_).abs())));
            let b = peers[0];
            let bp = b.price.as_ref().unwrap();
            return Pr {
                vat: Some(self.to_vat(bp) * (pi / pcount(&b.p)).powf(0.7)),
                st: St::Estimate,
                src: Some(bp.clone()),
                basis: Some(if b.m != item.m { format!("{} {}", b.m, b.code) } else { b.code.clone() }),
            };
        }
        Pr::none()
    }

    pub fn mcb_price(&self, x: &Dev) -> Pr {
        let pc = pcount(&x.p);
        let t1 = |y: &Dev| y.m == x.m && y.s == x.s && pcount(&y.p) == pc;
        let t2 = |y: &Dev| y.m == x.m && pcount(&y.p) == pc && y.is_dc() == x.is_dc();
        let t3 = |y: &Dev| y.m == x.m && y.s == x.s;
        self.price_of(x, &self.mcb, &[&t1, &t2, &t3])
    }
    pub fn rcd_price(&self, x: &Dev) -> Pr {
        let pc = pcount(&x.p);
        let t1 = |y: &Dev| y.m == x.m && y.kind == x.kind && y.t == x.t && pcount(&y.p) == pc;
        let t2 = |y: &Dev| y.m == x.m && y.kind == x.kind && y.t == x.t;
        let t3 = |y: &Dev| y.kind == x.kind && y.t == x.t && pcount(&y.p) == pc;
        self.price_of(x, &self.rcd, &[&t1, &t2, &t3])
    }
    pub fn fuse_price(&self, x: &Dev) -> Pr {
        let t1 = |y: &Dev| y.m == x.m && y.s == x.s;
        self.price_of(x, &self.fuse, &[&t1])
    }
    pub fn holder_price(&self, x: &Dev) -> Pr {
        let t1 = |y: &Dev| y.s == x.s;
        self.price_of(x, &self.fuse_holder, &[&t1])
    }
    pub fn cable_price(&self, c: &Cable) -> Pr {
        if let Some(p) = &c.price {
            return Pr { vat: Some(self.to_vat(p)), st: if c.user { St::Yours } else { St::Verified }, src: Some(p.clone()), basis: None };
        }
        let cu = |x: &Cable| parse_int(&x.fmt) * x.s;
        let mut peers: Vec<&Cable> = self.cables.iter().filter(|x| x.price.is_some() && x.fam == c.fam).collect();
        if peers.is_empty() {
            return Pr::none();
        }
        let cc = cu(c);
        peers.sort_by(|a, b| cmp_f((cu(a) / cc).ln().abs(), (cu(b) / cc).ln().abs()));
        let b = peers[0];
        let bp = b.price.as_ref().unwrap();
        Pr { vat: Some(self.to_vat(bp) * (cc / cu(b)).powf(0.85)), st: St::Estimate, src: Some(bp.clone()), basis: Some(b.name.clone()) }
    }
}

/// `parseInt` z JavaScriptu (úvodní číslice; jinak NaN).
pub fn parse_int(s: &str) -> f64 {
    let t = s.trim_start();
    let (neg, t) = match t.strip_prefix('-') {
        Some(r) => (true, r),
        None => (false, t.strip_prefix('+').unwrap_or(t)),
    };
    let d: String = t.chars().take_while(|c| c.is_ascii_digit()).collect();
    if d.is_empty() {
        return f64::NAN;
    }
    let v: f64 = d.parse().unwrap_or(f64::NAN);
    if neg {
        -v
    } else {
        v
    }
}

// ---------- tolerantní načítání hodnot (soubory z verze 1.6 mohou obsahovat čísla jako text) ----------

pub(crate) fn de_f64<'de, D: Deserializer<'de>>(d: D) -> Result<f64, D::Error> {
    let v = serde_json::Value::deserialize(d)?;
    Ok(val_f64(&v).unwrap_or(0.0))
}
pub(crate) fn de_opt_f64<'de, D: Deserializer<'de>>(d: D) -> Result<Option<f64>, D::Error> {
    let v = serde_json::Value::deserialize(d)?;
    Ok(val_f64(&v))
}
pub(crate) fn de_string<'de, D: Deserializer<'de>>(d: D) -> Result<String, D::Error> {
    let v = serde_json::Value::deserialize(d)?;
    Ok(val_str(&v))
}
pub(crate) fn de_bool<'de, D: Deserializer<'de>>(d: D) -> Result<bool, D::Error> {
    let v = serde_json::Value::deserialize(d)?;
    Ok(val_bool(&v))
}

/// Číslo z JSON hodnoty jako `+v` v JS (text se převede, prázdný text = 0, null = None).
pub fn val_f64(v: &serde_json::Value) -> Option<f64> {
    match v {
        serde_json::Value::Number(n) => n.as_f64(),
        serde_json::Value::String(s) => {
            let t = s.trim();
            if t.is_empty() {
                Some(0.0)
            } else {
                Some(t.parse::<f64>().unwrap_or(f64::NAN))
            }
        }
        serde_json::Value::Bool(b) => Some(if *b { 1.0 } else { 0.0 }),
        _ => None,
    }
}
/// Text z JSON hodnoty jako `String(v)` (null → prázdný).
pub fn val_str(v: &serde_json::Value) -> String {
    match v {
        serde_json::Value::String(s) => s.clone(),
        serde_json::Value::Number(n) => n.as_f64().map(crate::util::js_num).unwrap_or_default(),
        serde_json::Value::Bool(b) => b.to_string(),
        _ => String::new(),
    }
}
/// Pravdivostní hodnota jako v JS.
pub fn val_bool(v: &serde_json::Value) -> bool {
    match v {
        serde_json::Value::Bool(b) => *b,
        serde_json::Value::Number(n) => n.as_f64().map(|x| x != 0.0 && !x.is_nan()).unwrap_or(false),
        serde_json::Value::String(s) => !s.is_empty(),
        serde_json::Value::Null => false,
        _ => true,
    }
}
