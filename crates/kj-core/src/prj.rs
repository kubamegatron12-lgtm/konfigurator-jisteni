//! Operace nad projektem: výchozí parametry spotřebičů, normalizace, rozmístění ve výkresu, načtení ze souboru.

use crate::data::{val_f64, val_str};
use crate::model::*;
use serde_json::{Map, Value};

// Výkres: 1 jednotka = 0,25 mm; rastr 20 jednotek = 5 mm; list A3 na šířku (420 × 297 mm).
pub const K: f64 = 4.0;
pub const GRIDU: f64 = 20.0;
pub const PAGE_W: f64 = 1680.0;
pub const PAGE_H: f64 = 1188.0;
pub const D: f64 = 20.0;
pub const BUS_Y0: f64 = 80.0;
pub const BUS_DY: f64 = 20.0;
pub const DC_DY: f64 = 60.0;
pub const DC_PAIR: f64 = 20.0;
pub const LEFTW: f64 = 118.0;
pub const LBLW: f64 = 300.0;
/// Rezerva vlevo pro přívod (rozdělení PEN, zemnič, hlídač izolace).
pub const SUPW: f64 = 180.0;

pub fn snap(v: f64) -> f64 {
    crate::util::js_round(v / GRIDU) * GRIDU
}

/// Generátor identifikátorů (aplikace dodá čas a náhodu, testy deterministický čítač).
pub trait IdGen {
    fn item_id(&mut self) -> String;
    fn prj_id(&mut self) -> String;
}
/// Jednoduchý generátor pro testy.
pub struct SeqIds(pub u64);
impl IdGen for SeqIds {
    fn item_id(&mut self) -> String {
        self.0 += 1;
        format!("i{}", self.0)
    }
    fn prj_id(&mut self) -> String {
        self.0 += 1;
        format!("p{}", self.0)
    }
}

/// Vodiče AC soustavy (`condsAc`).
pub fn conds_ac(net_key: &str, earth: &str, prj_earth: &str) -> Vec<&'static str> {
    let n = net_for(net_key, earth, prj_earth);
    let mut c = vec!["L1"];
    if n.ph == 3 {
        c.extend(["L2", "L3"]);
    }
    if n.earth == "TN-C" {
        c.push("PEN");
        return c;
    }
    if n.n {
        c.push("N");
    }
    if n.pe {
        c.push("PE");
    }
    c
}

/// Skupiny DC spotřebičů podle napětí (vzestupně; prázdný projekt = 24 V).
pub fn dc_groups(p: &Project) -> Vec<(f64, Vec<usize>)> {
    let mut m: Vec<(f64, Vec<usize>)> = Vec::new();
    for (i, x) in p.items.iter().enumerate().filter(|(_, x)| x.kind == "dc") {
        match m.iter_mut().find(|g| g.0 == x.u) {
            Some(g) => g.1.push(i),
            None => m.push((x.u, vec![i])),
        }
    }
    if m.is_empty() {
        m.push((24.0, vec![]));
    }
    m.sort_by(|a, b| crate::util::cmp_f(a.0, b.0));
    m
}

pub fn bus_bottom(p: &Project, page: &str) -> f64 {
    if page == "AC" {
        BUS_Y0 + (conds_ac(&p.supply, "", &p.earth).len() as f64 - 1.0) * BUS_DY
    } else {
        BUS_Y0 + (dc_groups(p).len() as f64 - 1.0) * DC_DY + DC_PAIR
    }
}
pub fn min_y(p: &Project, page: &str) -> f64 {
    ((bus_bottom(p, page) + 40.0) / GRIDU).ceil() * GRIDU
}

/// Počet vodičů větve (pro šířku ve výkresu).
pub fn n_cond(p: &Project, it: &Item) -> usize {
    if it.kind == "dc" {
        return 2;
    }
    let n = p.net_for(if it.kind == "pv" { &it.ac_net } else { &it.network });
    let c = (if n.ph == 3 { 3 } else { 1 }) + if n.pen { 1 } else { n.n as usize + n.pe as usize };
    if it.kind == "pv" {
        c.max(3)
    } else {
        c
    }
}
/// Vodorovný rozsah větve ve výkresu.
pub fn fp(p: &Project, it: &Item) -> (f64, f64) {
    let half = (n_cond(p, it) as f64 - 1.0) * D / 2.0;
    (it.x - half - LEFTW, it.x + half + LBLW)
}
/// Automatické umístění spotřebiče vpravo od ostatních na stejné stránce.
pub fn auto_place(p: &mut Project, idx: usize) {
    let pg = page_of(&p.items[idx]);
    let mut right = if pg == "AC" { SUPW } else { 24.0 };
    for (i, o) in p.items.iter().enumerate() {
        if i != idx && page_of(o) == pg {
            right = right.max(fp(p, o).1);
        }
    }
    let half = (n_cond(p, &p.items[idx]) as f64 - 1.0) * D / 2.0;
    let my = min_y(p, pg);
    let it = &mut p.items[idx];
    it.x = ((right + 24.0 + LEFTW + half) / GRIDU).ceil() * GRIDU;
    it.y = my + 2.0 * GRIDU;
}

/// Výběr připojení z napájecí soustavy projektu (`pickNet`).
pub fn pick_net(supply: &str, want: u8, no_n: bool) -> String {
    let al = supply_allowed(supply);
    if want == 1 && al.contains(&"1f230") {
        return "1f230".into();
    }
    if want == 3 {
        let t = (if no_n { al.iter().find(|k| net(k).ph == 3 && !net(k).n) } else { None })
            .or_else(|| al.iter().find(|k| net(k).ph == 3 && net(k).n))
            .or_else(|| al.iter().find(|k| net(k).ph == 3));
        if let Some(t) = t {
            return t.to_string();
        }
    }
    al[0].to_string()
}

/// Výchozí parametry nového spotřebiče (`itemDefaults`).
pub fn item_defaults(p: &Project, kind: &str, type_: &str) -> Item {
    let mut it = Item::blank(kind, type_);
    match kind {
        "ac" => {
            let ind = p.category == "industrial";
            let t = acdef(type_);
            let l = load(type_);
            let network = pick_net(&p.supply, t.net, t.no_n);
            let mut power = t.power;
            if net(&network).ph == 1 && t.net == 3 {
                power = power.min(3.7);
            }
            it.network = network;
            it.load_type = type_.into();
            it.current_mode = "calc".into();
            it.power = power;
            it.ib_manual = if ind { 16.0 } else { 10.0 };
            it.cosphi = t.cosphi;
            it.eta = t.eta.unwrap_or(0.9);
            it.dc_kind = "auto".into();
            it.length = t.length;
            it.install_method = if ind { "E" } else { "C" }.into();
            it.temp = 30.0;
            it.grouping = if ind { 3.0 } else { 1.0 };
            it.humidity = "normal".into();
            it.cable_family = "CYKY".into();
            it.max_drop = l.drop;
            it.prot = p.prot.clone();
            it.trip_char = l.def.into();
            it.ik = p.ik;
            it.zs0 = p.zs0;
            it.rcd_demand = "no".into();
            it.phase = "auto".into();
        }
        "dc" => {
            let t = dct(type_);
            it.dc_type = type_.into();
            it.u = t.u;
            it.current_mode = "calc".into();
            it.power = t.power;
            it.ib_manual = 10.0;
            it.ik = 1.0;
            it.trip_char = "C".into();
            it.length = 10.0;
            it.install_method = "C".into();
            it.temp = 30.0;
            it.grouping = 1.0;
            it.ins = "PVC".into();
            it.mat = "Cu".into();
            it.max_drop = t.max_drop;
        }
        _ => {
            let al = supply_allowed(&p.supply);
            it.pmax = 450.0;
            it.voc = 41.5;
            it.isc = 13.9;
            it.vmp = 34.5;
            it.imp = 13.05;
            it.beta_voc = -0.27;
            it.irm = 25.0;
            it.umod = 1500.0;
            it.ns = 12.0;
            it.np = 1.0;
            it.tmin = -20.0;
            it.tcell = 70.0;
            it.tamb = 60.0;
            it.l = 30.0;
            it.lmain = 10.0;
            it.grouping = 2.0;
            it.max_drop = 1.0;
            it.min_s = "4".into();
            it.udc_max = 1000.0;
            it.mppt_min = 200.0;
            it.mppt_max = 850.0;
            it.idc_max = 20.0;
            it.pac = 5.0;
            it.ac_net = if al.contains(&"3f400NPE") {
                "3f400NPE".into()
            } else if al.contains(&"1f230") {
                "1f230".into()
            } else {
                al[0].into()
            };
            it.ac_len = 15.0;
            it.inv_iso = "iso".into();
            it.phase = "auto".into();
            it.ik = p.ik;
        }
    }
    it
}

/// Nový spotřebič s pořadovým číslem projektu (`makeItem`).
pub fn make_item(p: &mut Project, kind: &str, type_: &str, ids: &mut dyn IdGen) -> Item {
    p.seq += 1.0;
    let mut it = item_defaults(p, kind, type_);
    it.id = ids.item_id();
    it.num = p.seq;
    it.name = label_of(&it);
    it
}

/// Normalizace parametrů po změně projektu (napájení, kategorie, výrobce) – `normItem`.
pub fn norm_item(p: &Project, it: &mut Item, min_y_ac: f64, min_y_dc: f64) {
    let al = supply_allowed(&p.supply);
    if it.kind == "ac" {
        if load_def(&it.load_type).is_none() {
            it.load_type = "general".into();
        }
        if !al.contains(&it.network.as_str()) {
            let ph = net_def(&it.network).map(|n| n.ph).unwrap_or(1);
            it.network = pick_net(&p.supply, ph, false);
            it.sel_br.clear();
            it.sel_rcd.clear();
            it.sel_cab.clear();
        }
        let l = load(&it.load_type);
        if !l.chars.contains(&it.trip_char.as_str()) {
            it.trip_char = l.def.into();
        }
        if it.rcd_demand == "rcbo" && !(it.prot == "mcb" && net(&it.network).ph == 1) {
            it.rcd_demand = "30mA".into();
        }
    }
    if it.kind == "pv" && !al.contains(&it.ac_net.as_str()) {
        let ph = net_def(&it.ac_net).map(|n| n.ph).unwrap_or(3);
        it.ac_net = pick_net(&p.supply, ph, false);
    }
    let sup_ph = net(&p.supply).ph;
    if ((it.kind == "ac" && net(&it.network).ph != 1) || (it.kind == "pv" && net(&it.ac_net).ph != 1) || sup_ph != 3) && !it.phase.is_empty() && it.phase != "auto" && sup_ph != 3 {
        it.phase = "auto".into();
    }
    let my = if page_of(it) == "DC" { min_y_dc } else { min_y_ac };
    if it.y < my {
        it.y = my;
    }
}

/// Normalizace všech spotřebičů projektu.
pub fn norm_all(p: &mut Project) {
    let ya = min_y(p, "AC");
    let yd = min_y(p, "DC");
    let snapshot = p.clone();
    for it in p.items.iter_mut() {
        norm_item(&snapshot, it, ya, yd);
    }
}

fn str_slice(s: &str, n: usize) -> String {
    s.chars().take(n).collect()
}

/// Načtení projektu ze souboru nebo úložiště (`loadPrj`) včetně migrace starších verzí.
pub fn load_prj(v: &Value, ids: &mut dyn IdGen) -> Project {
    let empty = Map::new();
    let o = v.as_object().unwrap_or(&empty);
    let mut p = Project::new(String::new());
    let base = Project::new(String::new());
    let gs = |k: &str| o.get(k).filter(|x| !x.is_null());
    if let Some(x) = gs("v") {
        p.v = val_f64(x).unwrap_or(1.0);
    }
    p.id = gs("id").and_then(|x| x.as_str()).filter(|s| !s.is_empty()).map(String::from).unwrap_or_else(|| ids.prj_id());
    p.code = str_slice(&gs("code").map(val_str).unwrap_or_default(), 20);
    p.note = str_slice(&gs("note").map(val_str).unwrap_or_default(), 200);
    for k in ["category", "supply", "earth", "mfrMode", "manufacturer", "prot"] {
        if let Some(x) = gs(k) {
            p.set(k, &FieldVal::Str(val_str(x)));
        }
    }
    for k in ["ik", "zs0", "beta", "seq"] {
        if let Some(x) = gs(k) {
            let n = val_f64(x).unwrap_or(f64::NAN);
            if k == "seq" {
                p.seq = n;
            } else {
                p.set(k, &FieldVal::Num(n));
            }
        }
    }
    // v1.5 a starší: síť IT byla napájecí soustavou „3f230“ (bez PE)
    if p.supply == "3f230" {
        p.supply = "3f230PE".into();
        if gs("earth").map(|e| !val_str(e).is_empty()) != Some(true) {
            p.earth = "IT".into();
        }
    }
    if net_def(&p.supply).is_none() {
        p.supply = base.supply.clone();
    }
    if !earth_valid(&p.earth) {
        p.earth = base.earth.clone();
    }
    p.ra = match gs("ra").and_then(val_f64) {
        Some(r) if r.is_finite() && r >= 0.0 => r,
        _ => base.ra,
    };
    if p.category != "domestic" && p.category != "industrial" {
        p.category = base.category.clone();
    }
    let nm = gs("name").map(val_str).unwrap_or_default();
    p.name = str_slice(if nm.is_empty() { &base.name } else { &nm }, 80);
    if let Some(Value::Array(items)) = o.get("items") {
        for x in items {
            let Some(xo) = x.as_object() else { continue };
            let kind = xo.get("kind").and_then(|k| k.as_str()).unwrap_or("");
            if !["ac", "dc", "pv"].contains(&kind) {
                continue;
            }
            let type_ = match kind {
                "ac" => {
                    let t = xo.get("loadType").map(val_str).unwrap_or_default();
                    if load_def(&t).is_some() {
                        t
                    } else {
                        "general".into()
                    }
                }
                "dc" => {
                    let t = xo.get("dcType").map(val_str).unwrap_or_default();
                    if dct_def(&t).is_some() {
                        t
                    } else {
                        "dcGeneric".into()
                    }
                }
                _ => "pv".into(),
            };
            let mut it = item_defaults(&p, kind, &type_);
            it.apply_json(xo);
            it.type_ = type_.clone();
            it.name = str_slice(&xo.get("name").map(val_str).unwrap_or_default(), 80);
            if kind == "ac" {
                it.load_type = type_.clone();
            }
            if kind == "dc" {
                it.dc_type = type_.clone();
            }
            if it.id.is_empty() {
                it.id = ids.item_id();
            }
            if !it.x.is_finite() {
                it.x = 0.0;
            }
            if !it.y.is_finite() {
                it.y = 0.0;
            }
            p.items.push(it);
        }
    }
    let seq0 = if p.seq.is_finite() { p.seq } else { 0.0 };
    p.seq = p.items.iter().map(|x| if x.num.is_finite() { x.num } else { 0.0 }).fold(seq0, f64::max);
    for i in 0..p.items.len() {
        if !(p.items[i].num != 0.0 && p.items[i].num.is_finite()) {
            p.seq += 1.0;
            p.items[i].num = p.seq;
        }
        if p.items[i].name.is_empty() {
            p.items[i].name = label_of(&p.items[i]);
        }
        if p.items[i].x == 0.0 {
            auto_place(&mut p, i);
        }
    }
    p
}

/// Načtení zakázky (`wsInit` pro data z úložiště nebo souboru .kjz). Vrací None, pokud neobsahuje projekty.
pub fn load_ws(v: &Value, ids: &mut dyn IdGen) -> Option<Workspace> {
    let o = v.as_object()?;
    let projects = o.get("projects")?.as_array()?;
    let mut ws = Workspace::new();
    for k in ["name", "customer", "site", "note"] {
        if let Some(x) = o.get(k) {
            ws.set(k, &FieldVal::Str(val_str(x)));
        }
    }
    if let Some(x) = o.get("v") {
        ws.v = val_f64(x).unwrap_or(1.0);
    }
    for p in projects {
        if p.get("items").map(|i| i.is_array()).unwrap_or(false) {
            ws.projects.push(load_prj(p, ids));
        }
    }
    if ws.projects.is_empty() {
        return None;
    }
    let a = o.get("active").and_then(val_f64).unwrap_or(0.0);
    let a = if a.is_finite() { a.trunc() } else { 0.0 };
    ws.active = (a.max(0.0) as usize).min(ws.projects.len() - 1);
    Some(ws)
}
