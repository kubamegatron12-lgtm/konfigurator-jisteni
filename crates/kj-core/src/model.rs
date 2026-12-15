//! Model zakázky, projektu a spotřebičů, definice soustav a druhů spotřebičů.

use crate::data::{val_bool, val_f64, val_str};
use serde_json::{Map, Value};

/// Napěťová soustava.
#[derive(Clone, Debug)]
pub struct NetDef {
    pub key: &'static str,
    pub label: &'static str,
    pub short: &'static str,
    pub u: f64,
    pub u0: f64,
    pub ph: u8,
    pub ld: u8,
    pub p: &'static str,
    pub rp: &'static str,
    pub fmt: &'static str,
    pub pe: bool,
    pub n: bool,
}
pub const NET: [NetDef; 4] = [
    NetDef { key: "1f230", label: "1f 230 V AC (L + N + PE)", short: "1/N/PE AC 50 Hz 230 V", u: 230.0, u0: 230.0, ph: 1, ld: 2, p: "1", rp: "2", fmt: "3G", pe: true, n: true },
    NetDef { key: "3f400NPE", label: "3f 3×400/230 V AC + N + PE", short: "3/N/PE AC 50 Hz 400/230 V", u: 400.0, u0: 230.0, ph: 3, ld: 3, p: "3", rp: "4", fmt: "5G", pe: true, n: true },
    NetDef { key: "3f400PE", label: "3f 3×400 V AC + PE (bez N)", short: "3/PE AC 50 Hz 400 V", u: 400.0, u0: 230.0, ph: 3, ld: 3, p: "3", rp: "4", fmt: "4G", pe: true, n: false },
    NetDef { key: "3f230PE", label: "3f 3×230 V AC + PE (bez N)", short: "3/PE AC 50 Hz 230 V", u: 230.0, u0: 133.0, ph: 3, ld: 3, p: "3", rp: "4", fmt: "4G", pe: true, n: false },
];
pub fn net_def(k: &str) -> Option<&'static NetDef> {
    NET.iter().find(|n| n.key == k)
}
/// Síť podle klíče, neznámý klíč = 1f 230 V.
pub fn net(k: &str) -> &'static NetDef {
    net_def(k).unwrap_or(&NET[0])
}

/// Soustava uzemnění – ČSN 33 2000-1 ed. 2, čl. 312.2 (IEC 60364-1).
pub struct EarthDef {
    pub key: &'static str,
    pub label: &'static str,
}
pub const EARTH: [EarthDef; 5] = [
    EarthDef { key: "TN-C-S", label: "TN-C-S – PEN rozdělen v rozvaděči na PE + N" },
    EarthDef { key: "TN-S", label: "TN-S – samostatný PE a N od zdroje" },
    EarthDef { key: "TN-C", label: "TN-C – společný vodič PEN (min. 10 mm² Cu)" },
    EarthDef { key: "TT", label: "TT – neživé části na místním zemniči (RA)" },
    EarthDef { key: "IT", label: "IT – izolovaná soustava, hlídač izolace" },
];
pub fn earth_valid(k: &str) -> bool {
    EARTH.iter().any(|e| e.key == k)
}
pub fn earth_label(k: &str) -> &'static str {
    EARTH.iter().find(|e| e.key == k).map(|e| e.label).unwrap_or("")
}

/// Síť větve se zohledněním soustavy uzemnění (TN-C: N a PE sloučeny do PEN).
#[derive(Clone, Debug)]
pub struct Net {
    pub key: String,
    pub label: &'static str,
    pub short: String,
    pub u: f64,
    pub u0: f64,
    pub ph: u8,
    pub ld: u8,
    pub p: &'static str,
    pub rp: &'static str,
    pub fmt: String,
    pub pe: bool,
    pub n: bool,
    pub earth: String,
    pub pen: bool,
}

/// `netFor(key, earth)`; `prj_earth` = soustava projektu pro případ neplatné hodnoty.
pub fn net_for(key: &str, earth: &str, prj_earth: &str) -> Net {
    let e = if earth_valid(earth) {
        earth
    } else if earth_valid(prj_earth) {
        prj_earth
    } else {
        "TN-C-S"
    };
    let n = net(key);
    let pen = e == "TN-C" && n.n;
    let short = format!("{} · {}", if pen { n.short.replacen("N/PE", "PEN", 1) } else { n.short.to_string() }, e);
    Net {
        key: key.to_string(),
        label: n.label,
        short,
        u: n.u,
        u0: n.u0,
        ph: n.ph,
        ld: n.ld,
        p: n.p,
        rp: n.rp,
        fmt: if pen {
            if n.ph == 3 {
                "4G".into()
            } else {
                "2G".into()
            }
        } else {
            n.fmt.into()
        },
        pe: n.pe,
        n: n.n,
        earth: e.to_string(),
        pen,
    }
}

/// Druh AC spotřebiče.
#[derive(Debug)]
pub struct LoadDef {
    pub key: &'static str,
    pub label: &'static str,
    pub cats: &'static [&'static str],
    pub chars: &'static [&'static str],
    pub def: &'static str,
    pub min_s: f64,
    pub rcd: &'static str,
    pub dc_k: &'static str,
    pub drop: f64,
    pub motor: bool,
    pub inv: bool,
    pub ist: Option<f64>,
    pub sym: &'static str,
    pub bmk: &'static str,
}
const BOTH: &[&str] = &["domestic", "industrial"];
macro_rules! ld {
    ($k:expr, $l:expr, $cats:expr, $ch:expr, $def:expr, $mins:expr, $rcd:expr, $dck:expr, $drop:expr, $motor:expr, $inv:expr, $ist:expr, $sym:expr, $bmk:expr) => {
        LoadDef { key: $k, label: $l, cats: $cats, chars: $ch, def: $def, min_s: $mins, rcd: $rcd, dc_k: $dck, drop: $drop, motor: $motor, inv: $inv, ist: $ist, sym: $sym, bmk: $bmk }
    };
}
pub const LOAD: [LoadDef; 18] = [
    ld!("light", "Osvětlení", BOTH, &["B", "C"], "B", 1.5, "dom", "pulse", 3.0, false, false, None, "lamp", "-E1"),
    ld!("socket", "Zásuvkový okruh", &["domestic"], &["B"], "B", 2.5, "all", "pulse", 5.0, false, false, None, "socket", "-XD1"),
    ld!("socketInd", "Zásuvky / průmyslové vývodky", &["industrial"], &["B", "C"], "C", 2.5, "all", "pulse", 5.0, false, false, None, "socket", "-XD1"),
    ld!("heating", "Pec / sporák / topení", BOTH, &["B", "C"], "B", 1.5, "no", "none", 5.0, false, false, None, "heat", "-E1"),
    ld!("general", "Obecný spotřebič", BOTH, &["B", "C"], "B", 1.5, "no", "pulse", 5.0, false, false, None, "box", "-E1"),
    ld!("heatpump", "Tepelné čerpadlo / klimatizace", BOTH, &["C"], "C", 1.5, "no", "mixed", 5.0, true, true, None, "hp", "-E1"),
    ld!("ev", "Nabíjecí stanice EV (wallbox)", BOTH, &["B", "C"], "B", 2.5, "all", "ev", 5.0, false, false, None, "ev", "-E1"),
    ld!("motorDol", "Motor 3f – přímý rozběh (DOL)", BOTH, &["C", "D"], "D", 1.5, "no", "none", 5.0, true, false, Some(7.0), "motor", "-M1"),
    ld!("motor1f", "Motor 1f (kompresor, pila, vrata)", BOTH, &["C", "D"], "C", 1.5, "no", "none", 5.0, true, false, Some(6.0), "motor", "-M1"),
    ld!("motorVfd", "Motor s frekvenčním měničem", BOTH, &["B", "C"], "C", 1.5, "no", "smooth", 5.0, true, true, None, "vfd", "-T1"),
    ld!("pump", "Čerpadlo (oběhové, ponorné, studna)", BOTH, &["C", "D"], "C", 1.5, "no", "none", 5.0, true, false, Some(6.0), "motor", "-M1"),
    ld!("fan", "Ventilátor / vzduchotechnika", BOTH, &["B", "C"], "C", 1.5, "no", "pulse", 5.0, true, false, Some(5.0), "fan", "-M1"),
    ld!("boiler", "Ohřívač vody (bojler)", BOTH, &["B", "C"], "B", 1.5, "no", "none", 5.0, false, false, None, "boiler", "-E1"),
    ld!("ekotel", "Elektrokotel / průtokový ohřívač", BOTH, &["B", "C"], "B", 1.5, "no", "none", 5.0, false, false, None, "kotel", "-E1"),
    ld!("socket3", "Zásuvka 400 V CEE (dílna, garáž)", &["domestic"], &["B", "C"], "C", 2.5, "all", "pulse", 5.0, false, false, None, "socket", "-XD1"),
    ld!("subdist", "Podružný rozvaděč", BOTH, &["B", "C"], "C", 2.5, "no", "pulse", 3.0, false, false, None, "grid", "-RP1"),
    ld!("trafo", "Řídicí transformátor 230/24 V AC", BOTH, &["C", "D"], "C", 1.5, "no", "none", 5.0, false, false, Some(12.0), "trafo", "-T1"),
    ld!("psu", "Napájecí zdroj 24 V DC", BOTH, &["B", "C"], "C", 1.5, "no", "pulse", 5.0, false, false, None, "psu", "-T1"),
];
pub fn load_def(k: &str) -> Option<&'static LoadDef> {
    LOAD.iter().find(|l| l.key == k)
}
/// Druh spotřebiče, neznámý = obecný.
pub fn load(k: &str) -> &'static LoadDef {
    load_def(k).unwrap_or(&LOAD[4])
}
/// Násobek záběrového proudu (motor DOL ≈ 6–8·In dle IEC 60034-12; transformátor – předpoklad).
pub fn ist_of(l: &LoadDef) -> f64 {
    l.ist.unwrap_or(if l.motor && !l.inv { 7.0 } else { 0.0 })
}

/// Vlhkost prostředí.
pub struct HumDef {
    pub key: &'static str,
    pub label: &'static str,
    pub ip: &'static str,
    pub rcd: bool,
}
pub const HUM: [HumDef; 3] = [
    HumDef { key: "normal", label: "Normální (do 75 %)", ip: "min. IP20 podle prostoru", rcd: false },
    HumDef { key: "elevated", label: "Zvýšená (koupelna, sklep, venku)", ip: "doporučeno min. IP44; koupelna – RCD 30 mA (ČSN 33 2000-7-701)", rcd: true },
    HumDef { key: "wet", label: "Mokré prostředí", ip: "doporučeno IPX4 až IPX5 podle zóny", rcd: true },
];
pub fn hum(k: &str) -> &'static HumDef {
    HUM.iter().find(|h| h.key == k).unwrap_or(&HUM[0])
}

/// Řada kabelů.
pub struct FamDef {
    pub key: &'static str,
    pub label: &'static str,
    pub ins: &'static str,
    pub ground: bool,
}
pub const FAM: [FamDef; 3] = [
    FamDef { key: "CYKY", label: "CYKY (Cu/PVC, pevné)", ins: "PVC", ground: true },
    FamDef { key: "CXKH", label: "1-CXKH-R (Cu/XLPE, bezhalogenový)", ins: "XLPE", ground: true },
    FamDef { key: "OLFLEX", label: "LAPP ÖLFLEX CLASSIC 100", ins: "PVC", ground: false },
];
pub fn fam(k: &str) -> &'static FamDef {
    FAM.iter().find(|f| f.key == k).unwrap_or(&FAM[0])
}

/// Druhy jištění.
pub const PROT: [(&str, &str); 3] = [("mcb", "Jistič (MCB)"), ("fuseD", "Pojistka závitová (D, D0)"), ("fuseC", "Pojistka válcová (odpínač)")];

/// Které připojení spotřebiče lze odebrat z dané napájecí soustavy.
pub fn supply_allowed(sup: &str) -> &'static [&'static str] {
    match sup {
        "3f400NPE" => &["1f230", "3f400NPE", "3f400PE"],
        "3f400PE" => &["3f400PE"],
        "3f230PE" => &["3f230PE"],
        "1f230" => &["1f230"],
        _ => &["1f230"],
    }
}

/// Druh DC spotřebiče.
pub struct DcDef {
    pub key: &'static str,
    pub label: &'static str,
    pub u: f64,
    pub power: f64,
    pub sym: &'static str,
    pub bmk: &'static str,
    pub max_drop: f64,
}
pub const DCT: [DcDef; 6] = [
    DcDef { key: "dcGeneric", label: "Obecná DC zátěž", u: 24.0, power: 240.0, sym: "dc", bmk: "-E", max_drop: 3.0 },
    DcDef { key: "dcLed", label: "LED osvětlení DC", u: 24.0, power: 100.0, sym: "lamp", bmk: "-E", max_drop: 3.0 },
    DcDef { key: "dcCtrl", label: "Řídicí systém / PLC 24 V DC", u: 24.0, power: 60.0, sym: "plc", bmk: "-A", max_drop: 3.0 },
    DcDef { key: "dcMotor", label: "DC motor / pohon", u: 48.0, power: 500.0, sym: "dcm", bmk: "-M", max_drop: 5.0 },
    DcDef { key: "dcFan", label: "Ventilátor DC", u: 24.0, power: 40.0, sym: "fan", bmk: "-M", max_drop: 5.0 },
    DcDef { key: "dcCoil", label: "Cívka relé / elektromagnetický ventil", u: 24.0, power: 8.0, sym: "coil", bmk: "-Y", max_drop: 5.0 },
];
pub fn dct_def(k: &str) -> Option<&'static DcDef> {
    DCT.iter().find(|d| d.key == k)
}
pub fn dct(k: &str) -> &'static DcDef {
    dct_def(k).unwrap_or(&DCT[0])
}
pub const PV_LABEL: &str = "FV elektrárna (string + střídač)";

/// Výchozí štítkové hodnoty druhů AC spotřebičů (net, noN, power, cosphi, eta, length).
pub struct AcDefault {
    pub net: u8,
    pub no_n: bool,
    pub power: f64,
    pub cosphi: f64,
    pub eta: Option<f64>,
    pub length: f64,
}
pub fn acdef(k: &str) -> AcDefault {
    let d = |net, power, cosphi, length| AcDefault { net, no_n: false, power, cosphi, eta: None, length };
    let m = |net, no_n, power, cosphi, eta, length| AcDefault { net, no_n, power, cosphi, eta: Some(eta), length };
    match k {
        "light" => d(1, 0.5, 0.95, 25.0),
        "socket" => d(1, 2.3, 0.95, 20.0),
        "socketInd" => d(3, 6.0, 0.9, 25.0),
        "heating" => d(3, 7.0, 1.0, 15.0),
        "heatpump" => d(3, 4.0, 0.9, 15.0),
        "ev" => d(3, 11.0, 1.0, 20.0),
        "motorDol" => m(3, true, 7.5, 0.85, 0.9, 30.0),
        "motorVfd" => m(3, true, 5.5, 0.95, 0.95, 30.0),
        "motor1f" => m(1, false, 1.5, 0.8, 0.75, 20.0),
        "pump" => m(1, false, 0.75, 0.8, 0.7, 25.0),
        "fan" => m(1, false, 0.37, 0.8, 0.7, 20.0),
        "boiler" => d(1, 2.0, 1.0, 15.0),
        "ekotel" => d(3, 9.0, 1.0, 10.0),
        "socket3" => d(3, 11.0, 0.9, 20.0),
        "subdist" => d(3, 15.0, 0.9, 25.0),
        "trafo" => d(1, 0.25, 0.9, 5.0),
        "psu" => d(1, 0.24, 0.95, 5.0),
        _ => d(1, 2.0, 0.95, 15.0), // general
    }
}

/// Spotřebič (AC, DC nebo FV). Pole odpovídají souborům .kjz/.kjp verze 1.6.
#[derive(Clone, Debug, PartialEq)]
pub struct Item {
    pub id: String,
    pub num: f64,
    pub kind: String,
    pub type_: String,
    pub x: f64,
    pub y: f64,
    pub name: String,
    // společné / AC
    pub network: String,
    pub load_type: String,
    pub current_mode: String,
    pub power: f64,
    pub ib_manual: f64,
    pub cosphi: f64,
    pub eta: f64,
    pub dc_kind: String,
    pub length: f64,
    pub install_method: String,
    pub temp: f64,
    pub grouping: f64,
    pub humidity: String,
    pub cable_family: String,
    pub max_drop: f64,
    pub prot: String,
    pub trip_char: String,
    pub ik: f64,
    pub zs0: f64,
    pub rcd_demand: String,
    pub up_cable: bool,
    pub up_breaker: bool,
    pub sel_br: String,
    pub sel_rcd: String,
    pub sel_cab: String,
    /// "" = nezadáno (DC spotřebiče)
    pub phase: String,
    // DC
    pub dc_type: String,
    pub u: f64,
    pub ins: String,
    pub mat: String,
    // FV
    pub pmax: f64,
    pub voc: f64,
    pub isc: f64,
    pub vmp: f64,
    pub imp: f64,
    pub beta_voc: f64,
    pub irm: f64,
    pub umod: f64,
    pub ns: f64,
    pub np: f64,
    pub tmin: f64,
    pub tcell: f64,
    pub tamb: f64,
    pub l: f64,
    pub lmain: f64,
    pub min_s: String,
    pub udc_max: f64,
    pub mppt_min: f64,
    pub mppt_max: f64,
    pub idc_max: f64,
    pub pac: f64,
    pub ac_net: String,
    pub ac_len: f64,
    pub inv_iso: String,
}

#[derive(Clone, Copy, PartialEq)]
enum FK {
    Num,
    Str,
    Bool,
}
/// Pole spotřebiče: (klíč v JSON, druh hodnoty, použití: a = AC, d = DC, p = FV).
const FIELDS: &[(&str, FK, &str)] = &[
    ("network", FK::Str, "a"),
    ("loadType", FK::Str, "a"),
    ("currentMode", FK::Str, "ad"),
    ("power", FK::Num, "ad"),
    ("ibManual", FK::Num, "ad"),
    ("cosphi", FK::Num, "a"),
    ("eta", FK::Num, "a"),
    ("dcKind", FK::Str, "a"),
    ("length", FK::Num, "ad"),
    ("installMethod", FK::Str, "ad"),
    ("temp", FK::Num, "ad"),
    ("grouping", FK::Num, "adp"),
    ("humidity", FK::Str, "a"),
    ("cableFamily", FK::Str, "a"),
    ("maxDrop", FK::Num, "adp"),
    ("prot", FK::Str, "a"),
    ("tripChar", FK::Str, "ad"),
    ("ik", FK::Num, "adp"),
    ("zs0", FK::Num, "a"),
    ("rcdDemand", FK::Str, "a"),
    ("upCable", FK::Bool, "adp"),
    ("upBreaker", FK::Bool, "ad"),
    ("selBr", FK::Str, "ad"),
    ("selRcd", FK::Str, "a"),
    ("selCab", FK::Str, "adp"),
    ("phase", FK::Str, "ap"),
    ("dcType", FK::Str, "d"),
    ("U", FK::Num, "d"),
    ("ins", FK::Str, "d"),
    ("mat", FK::Str, "d"),
    ("pmax", FK::Num, "p"),
    ("voc", FK::Num, "p"),
    ("isc", FK::Num, "p"),
    ("vmp", FK::Num, "p"),
    ("imp", FK::Num, "p"),
    ("betaVoc", FK::Num, "p"),
    ("irm", FK::Num, "p"),
    ("umod", FK::Num, "p"),
    ("ns", FK::Num, "p"),
    ("np", FK::Num, "p"),
    ("tmin", FK::Num, "p"),
    ("tcell", FK::Num, "p"),
    ("tamb", FK::Num, "p"),
    ("L", FK::Num, "p"),
    ("Lmain", FK::Num, "p"),
    ("minS", FK::Str, "p"),
    ("udcMax", FK::Num, "p"),
    ("mpptMin", FK::Num, "p"),
    ("mpptMax", FK::Num, "p"),
    ("idcMax", FK::Num, "p"),
    ("pac", FK::Num, "p"),
    ("acNet", FK::Str, "p"),
    ("acLen", FK::Num, "p"),
    ("invIso", FK::Str, "p"),
];

/// Hodnota pole spotřebiče (pro dialog vlastností a serializaci).
#[derive(Clone, Debug, PartialEq)]
pub enum FieldVal {
    Num(f64),
    Str(String),
    Bool(bool),
}

impl Item {
    pub fn blank(kind: &str, type_: &str) -> Item {
        Item {
            id: String::new(),
            num: 0.0,
            kind: kind.into(),
            type_: type_.into(),
            x: 0.0,
            y: 0.0,
            name: String::new(),
            network: String::new(),
            load_type: String::new(),
            current_mode: String::new(),
            power: 0.0,
            ib_manual: 0.0,
            cosphi: 0.0,
            eta: 0.0,
            dc_kind: String::new(),
            length: 0.0,
            install_method: String::new(),
            temp: 0.0,
            grouping: 0.0,
            humidity: String::new(),
            cable_family: String::new(),
            max_drop: 0.0,
            prot: String::new(),
            trip_char: String::new(),
            ik: 0.0,
            zs0: 0.0,
            rcd_demand: String::new(),
            up_cable: false,
            up_breaker: false,
            sel_br: String::new(),
            sel_rcd: String::new(),
            sel_cab: String::new(),
            phase: String::new(),
            dc_type: String::new(),
            u: 0.0,
            ins: String::new(),
            mat: String::new(),
            pmax: 0.0,
            voc: 0.0,
            isc: 0.0,
            vmp: 0.0,
            imp: 0.0,
            beta_voc: 0.0,
            irm: 0.0,
            umod: 0.0,
            ns: 0.0,
            np: 0.0,
            tmin: 0.0,
            tcell: 0.0,
            tamb: 0.0,
            l: 0.0,
            lmain: 0.0,
            min_s: String::new(),
            udc_max: 0.0,
            mppt_min: 0.0,
            mppt_max: 0.0,
            idc_max: 0.0,
            pac: 0.0,
            ac_net: String::new(),
            ac_len: 0.0,
            inv_iso: String::new(),
        }
    }

    pub fn is_ac(&self) -> bool {
        self.kind == "ac"
    }
    pub fn is_dc(&self) -> bool {
        self.kind == "dc"
    }
    pub fn is_pv(&self) -> bool {
        self.kind == "pv"
    }

    /// Hodnota pole podle klíče JSON.
    pub fn get(&self, k: &str) -> Option<FieldVal> {
        use FieldVal::*;
        Some(match k {
            "id" => Str(self.id.clone()),
            "num" => Num(self.num),
            "kind" => Str(self.kind.clone()),
            "type" => Str(self.type_.clone()),
            "x" => Num(self.x),
            "y" => Num(self.y),
            "name" => Str(self.name.clone()),
            "network" => Str(self.network.clone()),
            "loadType" => Str(self.load_type.clone()),
            "currentMode" => Str(self.current_mode.clone()),
            "power" => Num(self.power),
            "ibManual" => Num(self.ib_manual),
            "cosphi" => Num(self.cosphi),
            "eta" => Num(self.eta),
            "dcKind" => Str(self.dc_kind.clone()),
            "length" => Num(self.length),
            "installMethod" => Str(self.install_method.clone()),
            "temp" => Num(self.temp),
            "grouping" => Num(self.grouping),
            "humidity" => Str(self.humidity.clone()),
            "cableFamily" => Str(self.cable_family.clone()),
            "maxDrop" => Num(self.max_drop),
            "prot" => Str(self.prot.clone()),
            "tripChar" => Str(self.trip_char.clone()),
            "ik" => Num(self.ik),
            "zs0" => Num(self.zs0),
            "rcdDemand" => Str(self.rcd_demand.clone()),
            "upCable" => Bool(self.up_cable),
            "upBreaker" => Bool(self.up_breaker),
            "selBr" => Str(self.sel_br.clone()),
            "selRcd" => Str(self.sel_rcd.clone()),
            "selCab" => Str(self.sel_cab.clone()),
            "phase" => Str(self.phase.clone()),
            "dcType" => Str(self.dc_type.clone()),
            "U" => Num(self.u),
            "ins" => Str(self.ins.clone()),
            "mat" => Str(self.mat.clone()),
            "pmax" => Num(self.pmax),
            "voc" => Num(self.voc),
            "isc" => Num(self.isc),
            "vmp" => Num(self.vmp),
            "imp" => Num(self.imp),
            "betaVoc" => Num(self.beta_voc),
            "irm" => Num(self.irm),
            "umod" => Num(self.umod),
            "ns" => Num(self.ns),
            "np" => Num(self.np),
            "tmin" => Num(self.tmin),
            "tcell" => Num(self.tcell),
            "tamb" => Num(self.tamb),
            "L" => Num(self.l),
            "Lmain" => Num(self.lmain),
            "minS" => Str(self.min_s.clone()),
            "udcMax" => Num(self.udc_max),
            "mpptMin" => Num(self.mppt_min),
            "mpptMax" => Num(self.mppt_max),
            "idcMax" => Num(self.idc_max),
            "pac" => Num(self.pac),
            "acNet" => Str(self.ac_net.clone()),
            "acLen" => Num(self.ac_len),
            "invIso" => Str(self.inv_iso.clone()),
            _ => return None,
        })
    }

    /// Nastaví pole podle klíče JSON (hodnota se převede na typ pole).
    pub fn set(&mut self, k: &str, v: &FieldVal) -> bool {
        let num = || match v {
            FieldVal::Num(x) => *x,
            FieldVal::Str(s) => s.trim().parse().unwrap_or(f64::NAN),
            FieldVal::Bool(b) => *b as i32 as f64,
        };
        let st = || match v {
            FieldVal::Str(s) => s.clone(),
            FieldVal::Num(x) => crate::util::js_num(*x),
            FieldVal::Bool(b) => b.to_string(),
        };
        let bo = || match v {
            FieldVal::Bool(b) => *b,
            FieldVal::Num(x) => *x != 0.0,
            FieldVal::Str(s) => !s.is_empty(),
        };
        match k {
            "id" => self.id = st(),
            "num" => self.num = num(),
            "kind" => self.kind = st(),
            "type" => self.type_ = st(),
            "x" => self.x = num(),
            "y" => self.y = num(),
            "name" => self.name = st(),
            "network" => self.network = st(),
            "loadType" => self.load_type = st(),
            "currentMode" => self.current_mode = st(),
            "power" => self.power = num(),
            "ibManual" => self.ib_manual = num(),
            "cosphi" => self.cosphi = num(),
            "eta" => self.eta = num(),
            "dcKind" => self.dc_kind = st(),
            "length" => self.length = num(),
            "installMethod" => self.install_method = st(),
            "temp" => self.temp = num(),
            "grouping" => self.grouping = num(),
            "humidity" => self.humidity = st(),
            "cableFamily" => self.cable_family = st(),
            "maxDrop" => self.max_drop = num(),
            "prot" => self.prot = st(),
            "tripChar" => self.trip_char = st(),
            "ik" => self.ik = num(),
            "zs0" => self.zs0 = num(),
            "rcdDemand" => self.rcd_demand = st(),
            "upCable" => self.up_cable = bo(),
            "upBreaker" => self.up_breaker = bo(),
            "selBr" => self.sel_br = st(),
            "selRcd" => self.sel_rcd = st(),
            "selCab" => self.sel_cab = st(),
            "phase" => self.phase = st(),
            "dcType" => self.dc_type = st(),
            "U" => self.u = num(),
            "ins" => self.ins = st(),
            "mat" => self.mat = st(),
            "pmax" => self.pmax = num(),
            "voc" => self.voc = num(),
            "isc" => self.isc = num(),
            "vmp" => self.vmp = num(),
            "imp" => self.imp = num(),
            "betaVoc" => self.beta_voc = num(),
            "irm" => self.irm = num(),
            "umod" => self.umod = num(),
            "ns" => self.ns = num(),
            "np" => self.np = num(),
            "tmin" => self.tmin = num(),
            "tcell" => self.tcell = num(),
            "tamb" => self.tamb = num(),
            "L" => self.l = num(),
            "Lmain" => self.lmain = num(),
            "minS" => self.min_s = st(),
            "udcMax" => self.udc_max = num(),
            "mpptMin" => self.mppt_min = num(),
            "mpptMax" => self.mppt_max = num(),
            "idcMax" => self.idc_max = num(),
            "pac" => self.pac = num(),
            "acNet" => self.ac_net = st(),
            "acLen" => self.ac_len = num(),
            "invIso" => self.inv_iso = st(),
            _ => return false,
        }
        true
    }

    fn uses(&self, scope: &str) -> bool {
        let c = match self.kind.as_str() {
            "ac" => 'a',
            "dc" => 'd',
            _ => 'p',
        };
        scope.contains(c)
    }

    /// Pole, která spotřebič daného druhu ukládá.
    pub fn field_keys(&self) -> Vec<&'static str> {
        let mut v: Vec<&'static str> = FIELDS.iter().filter(|(k, _, sc)| self.uses(sc) && !(*k == "phase" && self.phase.is_empty())).map(|f| f.0).collect();
        v.extend(["id", "num", "kind", "type", "x", "y", "name"]);
        v
    }

    /// JSON objekt spotřebiče (formát souborů verze 1.6).
    pub fn to_json(&self) -> Value {
        let mut m = Map::new();
        for k in self.field_keys() {
            let v = match self.get(k).unwrap() {
                FieldVal::Num(x) => num_val(x),
                FieldVal::Str(s) => Value::String(s),
                FieldVal::Bool(b) => Value::Bool(b),
            };
            m.insert(k.to_string(), v);
        }
        Value::Object(m)
    }

    /// Převezme hodnoty z JSON objektu (jen známá pole; typy se převedou).
    pub fn apply_json(&mut self, o: &Map<String, Value>) {
        for (k, v) in o {
            let kind = FIELDS.iter().find(|f| f.0 == k).map(|f| f.1).or(match k.as_str() {
                "num" | "x" | "y" => Some(FK::Num),
                "id" | "kind" | "type" | "name" => Some(FK::Str),
                _ => None,
            });
            match kind {
                Some(FK::Num) => {
                    let x = val_f64(v).unwrap_or(f64::NAN);
                    self.set(k, &FieldVal::Num(x));
                }
                Some(FK::Str) => {
                    self.set(k, &FieldVal::Str(val_str(v)));
                }
                Some(FK::Bool) => {
                    self.set(k, &FieldVal::Bool(val_bool(v)));
                }
                None => {}
            }
        }
    }
}

/// Číslo do JSON (celá čísla jako celá, NaN jako null).
pub fn num_val(x: f64) -> Value {
    if !x.is_finite() {
        return Value::Null;
    }
    if x.fract() == 0.0 && x.abs() < 9e15 {
        Value::from(x as i64)
    } else {
        serde_json::Number::from_f64(x).map(Value::Number).unwrap_or(Value::Null)
    }
}

/// Projekt (rozvaděč) zakázky.
#[derive(Clone, Debug, PartialEq)]
pub struct Project {
    pub v: f64,
    pub id: String,
    pub code: String,
    pub note: String,
    pub name: String,
    pub category: String,
    pub supply: String,
    pub earth: String,
    pub ra: f64,
    pub ik: f64,
    pub zs0: f64,
    pub beta: f64,
    pub mfr_mode: String,
    pub manufacturer: String,
    pub prot: String,
    pub seq: f64,
    pub items: Vec<Item>,
}

impl Project {
    pub fn new(id: String) -> Project {
        Project {
            v: 1.0,
            id,
            code: String::new(),
            note: String::new(),
            name: "Projekt1".into(),
            category: "domestic".into(),
            supply: "3f400NPE".into(),
            earth: "TN-C-S".into(),
            ra: 30.0,
            ik: 6.0,
            zs0: 0.35,
            beta: 0.7,
            mfr_mode: "auto".into(),
            manufacturer: "OEZ".into(),
            prot: "mcb".into(),
            seq: 0.0,
            items: vec![],
        }
    }
    pub fn item(&self, id: &str) -> Option<&Item> {
        self.items.iter().find(|x| x.id == id)
    }
    pub fn item_mut(&mut self, id: &str) -> Option<&mut Item> {
        self.items.iter_mut().find(|x| x.id == id)
    }
    pub fn supply_net(&self) -> Net {
        net_for(&self.supply, &self.earth, &self.earth)
    }
    /// Síť spotřebiče se soustavou uzemnění projektu.
    pub fn net_for(&self, key: &str) -> Net {
        net_for(key, &self.earth, &self.earth)
    }

    /// JSON projektu (formát verze 1.6).
    pub fn to_json(&self) -> Value {
        let mut m = Map::new();
        m.insert("v".into(), num_val(self.v));
        m.insert("id".into(), Value::String(self.id.clone()));
        m.insert("code".into(), Value::String(self.code.clone()));
        m.insert("note".into(), Value::String(self.note.clone()));
        m.insert("name".into(), Value::String(self.name.clone()));
        m.insert("category".into(), Value::String(self.category.clone()));
        m.insert("supply".into(), Value::String(self.supply.clone()));
        m.insert("earth".into(), Value::String(self.earth.clone()));
        m.insert("ra".into(), num_val(self.ra));
        m.insert("ik".into(), num_val(self.ik));
        m.insert("zs0".into(), num_val(self.zs0));
        m.insert("beta".into(), num_val(self.beta));
        m.insert("mfrMode".into(), Value::String(self.mfr_mode.clone()));
        m.insert("manufacturer".into(), Value::String(self.manufacturer.clone()));
        m.insert("prot".into(), Value::String(self.prot.clone()));
        m.insert("seq".into(), num_val(self.seq));
        m.insert("items".into(), Value::Array(self.items.iter().map(|i| i.to_json()).collect()));
        Value::Object(m)
    }

    /// Hodnota vlastnosti projektu (dialog).
    pub fn get(&self, k: &str) -> Option<FieldVal> {
        use FieldVal::*;
        Some(match k {
            "name" => Str(self.name.clone()),
            "code" => Str(self.code.clone()),
            "note" => Str(self.note.clone()),
            "category" => Str(self.category.clone()),
            "supply" => Str(self.supply.clone()),
            "earth" => Str(self.earth.clone()),
            "ra" => Num(self.ra),
            "ik" => Num(self.ik),
            "zs0" => Num(self.zs0),
            "beta" => Num(self.beta),
            "mfrMode" => Str(self.mfr_mode.clone()),
            "manufacturer" => Str(self.manufacturer.clone()),
            "prot" => Str(self.prot.clone()),
            _ => return None,
        })
    }
    pub fn set(&mut self, k: &str, v: &FieldVal) -> bool {
        let num = || match v {
            FieldVal::Num(x) => *x,
            FieldVal::Str(s) => s.trim().parse().unwrap_or(f64::NAN),
            FieldVal::Bool(b) => *b as i32 as f64,
        };
        let st = || match v {
            FieldVal::Str(s) => s.clone(),
            FieldVal::Num(x) => crate::util::js_num(*x),
            FieldVal::Bool(b) => b.to_string(),
        };
        match k {
            "name" => self.name = st(),
            "code" => self.code = st(),
            "note" => self.note = st(),
            "category" => self.category = st(),
            "supply" => self.supply = st(),
            "earth" => self.earth = st(),
            "ra" => self.ra = num(),
            "ik" => self.ik = num(),
            "zs0" => self.zs0 = num(),
            "beta" => self.beta = num(),
            "mfrMode" => self.mfr_mode = st(),
            "manufacturer" => self.manufacturer = st(),
            "prot" => self.prot = st(),
            _ => return false,
        }
        true
    }
}

/// Zakázka = více projektů.
#[derive(Clone, Debug, PartialEq)]
pub struct Workspace {
    pub v: f64,
    pub name: String,
    pub customer: String,
    pub site: String,
    pub note: String,
    pub active: usize,
    pub projects: Vec<Project>,
}

impl Workspace {
    pub fn new() -> Workspace {
        Workspace { v: 1.0, name: "Zakázka1".into(), customer: String::new(), site: String::new(), note: String::new(), active: 0, projects: vec![] }
    }
    pub fn to_json(&self) -> Value {
        let mut m = Map::new();
        m.insert("v".into(), num_val(self.v));
        m.insert("name".into(), Value::String(self.name.clone()));
        m.insert("customer".into(), Value::String(self.customer.clone()));
        m.insert("site".into(), Value::String(self.site.clone()));
        m.insert("note".into(), Value::String(self.note.clone()));
        m.insert("active".into(), Value::from(self.active as u64));
        m.insert("projects".into(), Value::Array(self.projects.iter().map(|p| p.to_json()).collect()));
        Value::Object(m)
    }
    /// Označení projektu (`pcode`): kód, jinak +P<pořadí>.
    pub fn pcode(&self, i: usize) -> String {
        pcode_of(&self.projects[i], Some(i))
    }
    pub fn get(&self, k: &str) -> Option<FieldVal> {
        Some(FieldVal::Str(match k {
            "name" => self.name.clone(),
            "customer" => self.customer.clone(),
            "site" => self.site.clone(),
            "note" => self.note.clone(),
            _ => return None,
        }))
    }
    pub fn set(&mut self, k: &str, v: &FieldVal) -> bool {
        let s = match v {
            FieldVal::Str(s) => s.clone(),
            FieldVal::Num(x) => crate::util::js_num(*x),
            FieldVal::Bool(b) => b.to_string(),
        };
        match k {
            "name" => self.name = s,
            "customer" => self.customer = s,
            "site" => self.site = s,
            "note" => self.note = s,
            _ => return false,
        }
        true
    }
}

impl Default for Workspace {
    fn default() -> Self {
        Workspace::new()
    }
}

/// Označení projektu: kód nebo +P<pořadí> (index None = projekt není v zakázce → +P0).
pub fn pcode_of(p: &Project, idx: Option<usize>) -> String {
    let c = p.code.trim();
    if !c.is_empty() {
        c.to_string()
    } else {
        format!("+P{}", idx.map(|i| i as i64 + 1).unwrap_or(0))
    }
}

/// Stránka výkresu spotřebiče.
pub fn page_of(it: &Item) -> &'static str {
    if it.kind == "dc" {
        "DC"
    } else {
        "AC"
    }
}
/// Popis druhu spotřebiče.
pub fn label_of(it: &Item) -> String {
    match it.kind.as_str() {
        "ac" => load_def(&it.load_type).map(|l| l.label.to_string()).unwrap_or_default(),
        "dc" => dct_def(&it.dc_type).map(|l| l.label.to_string()).unwrap_or_default(),
        _ => PV_LABEL.to_string(),
    }
}
/// Označení (BMK) spotřebiče.
pub fn bmk_of(it: &Item) -> String {
    let n = crate::util::js_num(it.num);
    match it.kind.as_str() {
        "ac" => {
            let b = load(&it.load_type).bmk;
            format!("{}{}", b.trim_end_matches(|c: char| c.is_ascii_digit()), n)
        }
        "dc" => format!("{}{}", dct(&it.dc_type).bmk, n),
        _ => format!("-G{n}"),
    }
}
