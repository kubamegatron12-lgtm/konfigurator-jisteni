//! Stav aplikace a akce (převod globálního stavu a funkcí `app.js` verze 1.6).
//! Vedlejší efekty (soubory, síť, tisk, dotazy) se zařazují jako příkazy [`Cmd`] a provádí je vrstva okna.

use crate::forms::{self, Cx, Draft};
use kj_core::data::{BaseDb, Db, Price, Store};
use kj_core::io::{self, n_proj, Opened};
use kj_core::model::*;
use kj_core::prj::{auto_place, make_item, min_y, snap, IdGen, GRIDU};
use kj_core::summary::{bom_agg, bom_csv, print_prj, print_ws, recalc, safe_name, ws_agg, Calc};
use kj_core::util::fmt;
use serde::{Deserialize, Serialize};
use std::collections::BTreeMap;
use std::time::{Duration, Instant};

/// Nastavení rozhraní ukládané do `STORE.ui`.
#[derive(Clone, Debug, Serialize, Deserialize)]
#[serde(default)]
pub struct Ui {
    pub color: bool,
    pub grid: bool,
    pub drawing: bool,
    pub nav: bool,
    pub right: bool,
    pub bottom: bool,
    #[serde(skip)]
    pub zoom: f64,
    #[serde(rename = "bottomH")]
    pub bottom_h: f64,
    pub btab: String,
    #[serde(rename = "onlyBad")]
    pub only_bad: bool,
    pub open: BTreeMap<String, bool>,
    #[serde(rename = "bomScope")]
    pub bom_scope: String,
}
impl Default for Ui {
    fn default() -> Self {
        Ui {
            color: true,
            grid: true,
            drawing: true,
            nav: true,
            right: true,
            bottom: false,
            zoom: 0.0,
            bottom_h: 250.0,
            btab: "msg".into(),
            only_bad: true,
            open: BTreeMap::new(),
            bom_scope: "prj".into(),
        }
    }
}

/// Dialog vlastností.
#[derive(Clone)]
pub struct Dlg {
    /// id spotřebiče, `__prj` nebo `__ws`
    pub id: String,
    /// ac | dc | pv | prj | ws
    pub kind: String,
    pub draft: Draft,
    pub tab: usize,
    /// "all" nebo index kategorie
    pub cat: String,
    pub sig: String,
}

/// Filtr správy výrobků.
#[derive(Clone, Default)]
pub struct DbF {
    pub kind: String,
    pub q: String,
    pub m: String,
    pub p: String,
}

/// Přetahování spotřebiče ve výkresu.
#[derive(Clone)]
pub struct Drag {
    pub id: String,
    pub ox: f64,
    pub oy: f64,
    pub moved: bool,
}

/// Rozpracovaný import ceníku CSV.
#[derive(Clone)]
pub struct Imp {
    pub name: String,
    pub rows: Vec<Vec<String>>,
    pub cc: usize,
    pub pc: usize,
    pub cur: String,
    pub vat: bool,
}

/// Potvrzovaná akce.
#[derive(Clone, Debug, PartialEq)]
pub enum Confirmed {
    ClearProject,
    RemoveProject,
    NewWs,
}

/// Příkaz pro vrstvu okna.
#[derive(Clone, Debug, PartialEq)]
pub enum Cmd {
    /// uložit text do souboru (dialog Uložit jako); kind = json | csv
    SaveFile {
        name: String,
        text: String,
        kind: &'static str,
        ok: String,
    },
    /// otevřít zakázku / projekt (true = import projektu)
    OpenFile {
        import: bool,
    },
    /// vybrat ceník CSV
    OpenCsv,
    /// potvrzovací dotaz
    Confirm {
        text: String,
        then: Confirmed,
    },
    /// tisk (obsah tiskové sestavy je již připraven)
    Print,
    /// tisk do PDF
    Pdf {
        name: String,
    },
    /// JavaScript v okně (focus, posun apod.)
    Js(String),
    /// uložit úložiště (s prodlevou)
    SaveStore,
    RefreshOez,
    RefreshSchrack,
    LiveSchrack(String),
    /// otevřít datasheet (schrack = nejdřív dohledat PDF ve stránce e-shopu)
    OpenDs {
        url: String,
        schrack: bool,
    },
    /// otevřít odkaz ve výchozím prohlížeči
    External(String),
}

/// Generátor identifikátorů podle verze 1.6 (čas v soustavě 36 + náhodná přípona).
pub struct Ids {
    s: u64,
}
impl Ids {
    pub fn new() -> Ids {
        let t = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_nanos() as u64).unwrap_or(1);
        Ids { s: t | 1 }
    }
    fn rnd(&mut self, n: usize) -> String {
        let mut o = String::new();
        for _ in 0..n {
            self.s ^= self.s << 13;
            self.s ^= self.s >> 7;
            self.s ^= self.s << 17;
            o.push(std::char::from_digit((self.s % 36) as u32, 36).unwrap());
        }
        o
    }
    fn now36() -> String {
        let mut t = std::time::SystemTime::now().duration_since(std::time::UNIX_EPOCH).map(|d| d.as_millis() as u64).unwrap_or(0);
        let mut v = Vec::new();
        while t > 0 {
            v.push(std::char::from_digit((t % 36) as u32, 36).unwrap());
            t /= 36;
        }
        v.iter().rev().collect()
    }
}
impl IdGen for Ids {
    fn item_id(&mut self) -> String {
        format!("i{}{}", Ids::now36(), self.rnd(4))
    }
    fn prj_id(&mut self) -> String {
        format!("p{}{}", Ids::now36(), self.rnd(4))
    }
}

/// Stav aplikace.
pub struct App {
    pub base: BaseDb,
    pub store: Store,
    pub db: Db,
    pub ws: Workspace,
    pub calc: Option<Calc>,
    pub sel: Option<String>,
    /// AC | DC | db | upd
    pub tab: String,
    pub ui: Ui,
    pub dlg: Option<Dlg>,
    pub lastdel: Option<(Item, usize)>,
    pub dbf: DbF,
    pub price_edit: Option<String>,
    pub drag: Option<Drag>,
    pub last_pick: Option<(String, Instant)>,
    pub status: String,
    pub narrow: bool,
    pub right_show: bool,
    pub editor_w: f64,
    pub flt_kind: String,
    pub flt_val: String,
    pub cmd_search: String,
    pub upd_oez: String,
    pub upd_sch: String,
    pub imp_st: String,
    pub busy_oez: bool,
    pub busy_sch: bool,
    pub live_busy: Option<String>,
    pub ds_busy: Option<String>,
    pub imp: Option<Imp>,
    /// popis úložiště (Nastavení)
    pub store_info: String,
    pub print_html: String,
    pub ids: Ids,
    pub cmds: Vec<Cmd>,
    /// datum pro výkres a tisk (např. „15. 12. 2026“)
    pub today: fn() -> (i32, u32, u32),
    /// nastaveno při změně výběru (posun panelu Vyhodnocení na začátek)
    pub sel_changed: bool,
    /// dialog je nutné překreslit celý (pole formuláře)
    pub dlg_dirty: bool,
    /// přizpůsobit zoom šířce okna, až bude známa
    pub zoom_pending: bool,
}

fn local_today() -> (i32, u32, u32) {
    use chrono::Datelike;
    let d = chrono::Local::now().date_naive();
    (d.year(), d.month(), d.day())
}

pub const VIEWS: [(&str, &str); 4] = [("AC", "1  Hlavní rozvod AC"), ("DC", "2  Rozvod DC"), ("db", "Správa výrobků"), ("upd", "Aktualizace a ceníky")];
pub const BT: [(&str, &str); 6] = [("msg", "Správa zpráv"), ("list", "Seznam spotřebičů"), ("bom", "Kusovník"), ("norm", "Vodiče dle norem"), ("dcc", "DC složka"), ("cmp", "Srovnání výrobců")];

impl App {
    /// Start aplikace (`start` z verze 1.6) s načteným úložištěm.
    pub fn new(store: Store, desktop: bool) -> App {
        let base = BaseDb::embedded();
        let mut store = store;
        if store.theme.as_deref() != Some("dark") && store.theme.as_deref() != Some("light") {
            store.theme = Some("dark".into());
        }
        let mut ui: Ui = serde_json::from_value(store.ui.clone()).unwrap_or_default();
        ui.zoom = 0.0;
        if !BT.iter().any(|b| b.0 == ui.btab) {
            ui.btab = "msg".into();
        }
        let db = Db::build(&base, &store);
        let mut ids = Ids::new();
        let ws = io::ws_from_store(&store, &mut ids);
        let mut a = App {
            base,
            store,
            db,
            ws,
            calc: None,
            sel: None,
            tab: "AC".into(),
            ui,
            dlg: None,
            lastdel: None,
            dbf: DbF { kind: "mcb".into(), ..DbF::default() },
            price_edit: None,
            drag: None,
            last_pick: None,
            status: "Připraveno".into(),
            narrow: false,
            right_show: false,
            editor_w: 0.0,
            flt_kind: String::new(),
            flt_val: String::new(),
            cmd_search: String::new(),
            upd_oez: String::new(),
            upd_sch: String::new(),
            imp_st: String::new(),
            busy_oez: false,
            busy_sch: false,
            live_busy: None,
            ds_busy: None,
            imp: None,
            store_info: if desktop {
                "Nastavení, vaše ceny, aktualizované katalogy a rozpracovaná zakázka se ukládají do profilu aplikace (%APPDATA%).".into()
            } else {
                "Nastavení, vaše ceny a rozpracovaná zakázka se ukládají do profilu aplikace.".into()
            },
            print_html: String::new(),
            ids,
            cmds: vec![],
            today: local_today,
            sel_changed: false,
            dlg_dirty: false,
            zoom_pending: true,
        };
        if let Some(d) = a.store.log.oez.clone() {
            a.upd_oez = format!("Naposledy aktualizováno {}", cs_datetime(&d));
        }
        if let Some(d) = a.store.log.schrack.clone() {
            a.upd_sch = format!("Naposledy aktualizováno {}", cs_datetime(&d));
        }
        a.recalc();
        a.status = if a.ws.projects.len() > 1 {
            format!("Zakázka {}: {} – projekt přepnete ve stromu vlevo, souhrnný kusovník: Soubor → Kusovník celé zakázky", a.ws.name, n_proj(a.ws.projects.len()))
        } else if !a.prj().items.is_empty() {
            "Připraveno – dvojklikem na spotřebič otevřete jeho vlastnosti, tažením jej přesunete".into()
        } else {
            "Připraveno".into()
        };
        a
    }

    // ------------------------------------------------------------ přístup ke stavu
    pub fn prj(&self) -> &Project {
        &self.ws.projects[self.ws.active]
    }
    pub fn prj_mut(&mut self) -> &mut Project {
        let a = self.ws.active;
        &mut self.ws.projects[a]
    }
    pub fn pcode(&self) -> String {
        self.ws.pcode(self.ws.active)
    }
    pub fn item(&self, id: &str) -> Option<&Item> {
        self.prj().item(id)
    }
    pub fn ev(&self, id: &str) -> Option<&kj_core::eval::Ev> {
        self.calc.as_ref().and_then(|c| c.ev_of(self.prj(), id))
    }
    pub fn is_page(&self) -> bool {
        self.tab == "AC" || self.tab == "DC"
    }
    pub fn date_cs(&self) -> String {
        let (y, m, d) = (self.today)();
        kj_core::summary::cs_date(y, m, d)
    }
    fn status(&mut self, t: impl Into<String>) {
        self.status = t.into();
    }
    fn cmd(&mut self, c: Cmd) {
        self.cmds.push(c);
    }

    // ------------------------------------------------------------ úložiště a přepočet
    pub fn save_store(&mut self) {
        self.cmd(Cmd::SaveStore);
    }
    /// `syncWs`
    pub fn sync_ws(&mut self) {
        self.store.ws = Some(self.ws.to_json());
        self.store.prj = None;
        self.save_store();
    }
    pub fn save_ui(&mut self) {
        self.store.ui = serde_json::to_value(&self.ui).unwrap_or_default();
        self.save_store();
    }
    pub fn recalc_core(&mut self) {
        let a = self.ws.active;
        self.calc = Some(recalc(&self.db, &mut self.ws.projects[a]));
    }
    /// `recalc`
    pub fn recalc(&mut self) {
        self.recalc_core();
        self.sync_ws();
    }
    pub fn build_db(&mut self) {
        self.db = Db::build(&self.base, &self.store);
    }
    /// `update`
    pub fn update(&mut self) {
        self.recalc();
    }
    pub fn db_info(&self) -> String {
        let n = self.db.mcb.len() + self.db.rcd.len() + self.db.fuse.len() + self.db.fuse_holder.len();
        let d = match &self.store.oez {
            Some(o) => format!("OEZ online {}", cs_date_of(&o.date)),
            None => format!("data {}", cs_date_of(&self.base.date)),
        };
        format!("{} přístrojů · {} kabelů · {}", n, self.db.cables.len(), d)
    }

    // ------------------------------------------------------------ práce se spotřebiči
    pub fn add_item(&mut self, kind: &str, type_: &str, at: Option<(f64, f64)>) {
        let ok = match kind {
            "ac" => load_def(type_).is_some(),
            "dc" => dct_def(type_).is_some(),
            "pv" => type_ == "pv",
            _ => false,
        };
        if !ok {
            return;
        }
        let a = self.ws.active;
        let it = make_item(&mut self.ws.projects[a], kind, type_, &mut self.ids);
        let p = &mut self.ws.projects[a];
        p.items.push(it);
        let i = p.items.len() - 1;
        match at {
            Some((x, y)) => {
                let pg = page_of(&p.items[i]);
                let my = min_y(p, pg);
                p.items[i].x = snap(x).max(160.0);
                p.items[i].y = snap(y).max(my);
            }
            None => auto_place(p, i),
        }
        let it = p.items[i].clone();
        self.sel = Some(it.id.clone());
        self.sel_changed = true;
        self.recalc();
        if self.tab != page_of(&it) {
            self.show_tab(page_of(&it));
        }
        self.status(format!("Vložen {} {} – dvojklikem nebo Enter otevřete vlastnosti", bmk_of(&it), it.name));
    }
    pub fn dup_item(&mut self, id: &str) {
        let Some(src) = self.item(id).cloned() else { return };
        let nid = self.ids.item_id();
        let p = self.prj_mut();
        p.seq += 1.0;
        let it = Item { id: nid.clone(), num: p.seq, ..src };
        p.items.push(it);
        let i = p.items.len() - 1;
        auto_place(p, i);
        let b = bmk_of(&p.items[i]);
        self.sel = Some(nid);
        self.sel_changed = true;
        self.recalc();
        self.status(format!("Duplikováno jako {b}"));
    }
    pub fn remove_item(&mut self, id: &str) {
        let Some(i) = self.prj().items.iter().position(|x| x.id == id) else { return };
        let it = self.prj_mut().items.remove(i);
        let msg = format!("Odstraněn {} {} (Ctrl+Z vrátí)", bmk_of(&it), it.name);
        self.lastdel = Some((it, i));
        if self.sel.as_deref() == Some(id) {
            self.sel = None;
        }
        self.recalc();
        self.status(msg);
    }
    pub fn undo_del(&mut self) {
        let Some((it, i)) = self.lastdel.take() else { return };
        let p = self.prj_mut();
        let i = i.min(p.items.len());
        let id = it.id.clone();
        p.items.insert(i, it);
        self.sel = Some(id);
        self.sel_changed = true;
        self.recalc();
        self.status("Odstranění vráceno");
    }
    pub fn select(&mut self, id: Option<&str>, page: bool) {
        let nid = id.filter(|i| self.item(i).is_some()).map(|s| s.to_string());
        if nid != self.sel {
            self.sel_changed = true;
        }
        self.sel = nid;
        if let (Some(s), true) = (self.sel.clone(), page) {
            let pg = page_of(self.item(&s).unwrap());
            if self.tab != pg {
                self.show_tab(pg);
            }
        }
    }
    /// dvojklik = dvě klepnutí na stejný prvek do 450 ms (`isDbl`)
    pub fn is_dbl(&mut self, id: &str) -> bool {
        let now = Instant::now();
        let r = matches!(&self.last_pick, Some((p, t)) if p == id && now.duration_since(*t) < Duration::from_millis(450));
        self.last_pick = if r { None } else { Some((id.to_string(), now)) };
        r
    }

    // ------------------------------------------------------------ zobrazení
    pub fn show_tab(&mut self, t: &str) {
        if !VIEWS.iter().any(|v| v.0 == t) {
            return;
        }
        self.tab = t.to_string();
        if t == "db" {
            self.price_edit = None;
        }
    }
    pub fn to_editor(&mut self) {
        if !self.is_page() {
            self.show_tab("AC");
        }
    }
    pub fn open_bottom(&mut self, tab: &str) {
        self.to_editor();
        if self.ui.bottom && self.ui.btab == tab && self.ui.drawing {
            self.ui.bottom = false;
        } else {
            self.ui.bottom = true;
            self.ui.btab = tab.into();
        }
    }
    pub fn set_drawing(&mut self, on: bool) {
        self.ui.drawing = on;
        if !on && self.ui.btab != "bom" {
            self.ui.btab = "list".into();
        }
        self.to_editor();
        if on {
            self.ui.zoom = 0.0;
        }
    }
    pub fn zoom(&mut self, f: f64) {
        let z = if self.ui.zoom > 0.0 { self.ui.zoom } else { 1.0 };
        self.ui.zoom = (z * f).clamp(0.2, 4.0);
    }

    // ------------------------------------------------------------ zakázka a projekty
    pub fn set_active(&mut self, i: usize, tab: &str) {
        if i >= self.ws.projects.len() {
            return;
        }
        if i != self.ws.active {
            self.sync_ws();
            self.ws.active = i;
            self.sel = None;
            self.lastdel = None;
            self.ui.zoom = 0.0;
            self.recalc();
            self.status(format!("Aktivní projekt: {} {}", self.pcode(), self.prj().name));
        }
        let k = format!("p:{}", self.prj().id);
        self.ui.open.insert(k, true);
        self.show_tab(tab);
    }
    fn keep_props(&self) -> Project {
        let p = self.prj();
        let mut n = Project::new(String::new());
        n.category = p.category.clone();
        n.supply = p.supply.clone();
        n.earth = p.earth.clone();
        n.ra = p.ra;
        n.ik = p.ik;
        n.zs0 = p.zs0;
        n.beta = p.beta;
        n.mfr_mode = p.mfr_mode.clone();
        n.manufacturer = p.manufacturer.clone();
        n.prot = p.prot.clone();
        n
    }
    pub fn new_project(&mut self) {
        let n = self.ws.projects.len() + 1;
        let mut p = self.keep_props();
        p.id = self.ids.prj_id();
        p.name = format!("Projekt{n}");
        p.code = format!("+R{n}");
        self.sync_ws();
        self.ws.projects.push(p);
        let last = self.ws.projects.len() - 1;
        self.set_active(last, "AC");
        self.open_dlg("__prj");
        self.status("Nový projekt v zakázce – zadejte název a označení, pak vložte spotřebiče z panelu Komponenty vlevo");
    }
    pub fn dup_project(&mut self) {
        let mut p = self.prj().clone();
        p.id = self.ids.prj_id();
        p.name = format!("{} – kopie", self.prj().name).chars().take(80).collect();
        p.code = if p.code.is_empty() { String::new() } else { format!("{}K", p.code) };
        for it in p.items.iter_mut() {
            it.id = self.ids.item_id();
        }
        let name = p.name.clone();
        self.sync_ws();
        let a = self.ws.active;
        self.ws.projects.insert(a + 1, p);
        self.set_active(a + 1, "AC");
        self.status(format!("Projekt duplikován jako {name}"));
    }
    pub fn remove_project(&mut self) {
        if self.ws.projects.len() < 2 {
            if !self.prj().items.is_empty() {
                self.cmd(Cmd::Confirm { text: format!("Zakázka obsahuje jen tento projekt. Vyprázdnit projekt „{}“?", self.prj().name), then: Confirmed::ClearProject });
            } else {
                self.confirmed(Confirmed::ClearProject);
            }
            return;
        }
        self.cmd(Cmd::Confirm { text: format!("Odstranit projekt „{}“ ({} spotřebičů) ze zakázky?", self.prj().name, self.prj().items.len()), then: Confirmed::RemoveProject });
    }
    pub fn new_ws(&mut self) {
        self.cmd(Cmd::Confirm {
            text: "Založit novou prázdnou zakázku? Neuložené změny aktuální zakázky budou ztraceny (uložte ji nejprve tlačítkem Uložit zakázku).".into(), then: Confirmed::NewWs
        });
    }
    /// Pokračování po potvrzení dotazu.
    pub fn confirmed(&mut self, c: Confirmed) {
        match c {
            Confirmed::ClearProject => {
                let p = self.prj_mut();
                p.items.clear();
                p.seq = 0.0;
                self.sel = None;
                self.recalc();
            }
            Confirmed::RemoveProject => {
                let name = self.prj().name.clone();
                let a = self.ws.active;
                self.ws.projects.remove(a);
                self.ws.active = a.saturating_sub(1);
                self.sel = None;
                self.lastdel = None;
                self.recalc();
                self.show_tab("AC");
                self.status(format!("Projekt {name} odstraněn ze zakázky"));
            }
            Confirmed::NewWs => {
                let mut p = self.keep_props();
                p.id = self.ids.prj_id();
                p.code = "+R1".into();
                self.ws = Workspace { projects: vec![p], active: 0, ..Workspace::new() };
                self.sel = None;
                self.ui.zoom = 0.0;
                self.recalc();
                self.show_tab("AC");
                self.open_dlg("__ws");
                self.status("Nová zakázka – zadejte název, projekty přidáte tlačítkem Nový projekt");
            }
        }
    }
    pub fn move_project(&mut self, d: i32) {
        let i = self.ws.active as i32;
        let j = i + d;
        if j < 0 || j >= self.ws.projects.len() as i32 {
            return;
        }
        self.ws.projects.swap(i as usize, j as usize);
        self.ws.active = j as usize;
        self.sync_ws();
    }
    fn ws_name(&self) -> String {
        safe_name(&self.ws.name, "zakazka")
    }
    fn now_iso() -> String {
        chrono::Utc::now().format("%Y-%m-%dT%H:%M:%S%.3fZ").to_string()
    }
    pub fn save_ws(&mut self) {
        self.sync_ws();
        let txt = io::file_json("zakazka", &App::now_iso(), "ws", self.ws.to_json());
        let ok = format!("Zakázka uložena ({}): ", n_proj(self.ws.projects.len()));
        let name = format!("{}.kjz", self.ws_name());
        self.cmd(Cmd::SaveFile { name, text: txt, kind: "json", ok });
    }
    pub fn save_project(&mut self) {
        let txt = io::file_json("projekt", &App::now_iso(), "prj", self.prj().to_json());
        let name = format!("{}.kjp", safe_name(&self.prj().name, "projekt"));
        self.cmd(Cmd::SaveFile { name, text: txt, kind: "json", ok: "Projekt exportován: ".into() });
    }
    /// Obsah otevřeného souboru .kjz/.kjp (`openAny`).
    pub fn opened(&mut self, name: &str, text: &str, as_import: bool) {
        match io::open_file(text, as_import, &mut self.ids) {
            Err(e) => self.status(format!("Soubor nelze otevřít: {e}")),
            Ok(Opened::Ws(ws)) => {
                self.ws = ws;
                self.sel = None;
                self.lastdel = None;
                self.ui.zoom = 0.0;
                self.recalc();
                self.show_tab("AC");
                self.status(format!("Otevřena zakázka {} ({})", self.ws.name, n_proj(self.ws.projects.len())));
            }
            Ok(Opened::Projects(list)) => {
                self.sync_ws();
                let n = list.len();
                let mut last_name = String::new();
                for mut p in list {
                    if self.ws.projects.iter().any(|x| x.id == p.id) {
                        p.id = self.ids.prj_id();
                    }
                    last_name = p.name.clone();
                    self.ws.projects.push(p);
                }
                let last = self.ws.projects.len() - 1;
                self.set_active(last, "AC");
                self.status(if n > 1 { format!("Do zakázky přidáno {} ({name})", n_proj(n)) } else { format!("Do zakázky přidán projekt {last_name} ({name})") });
            }
        }
    }

    // ------------------------------------------------------------ kusovník, tisk, CSV
    pub fn bom_scope_ws(&self) -> bool {
        self.ui.bom_scope == "ws" && self.ws.projects.len() > 1
    }
    fn bom_empty(&self) -> bool {
        if self.bom_scope_ws() {
            !self.ws.projects.iter().any(|p| !p.items.is_empty())
        } else {
            self.prj().items.is_empty()
        }
    }
    pub fn export_bom(&mut self) {
        let (name, csv) = if self.bom_scope_ws() {
            let mut ws = self.ws.clone();
            let w = ws_agg(&self.db, &mut ws);
            if w.agg.rows.is_empty() {
                self.status("Kusovník je prázdný");
                return;
            }
            bom_csv(&ws, &ws.projects[ws.active], &w.agg, Some(&w.per))
        } else {
            let a = bom_agg(self.calc.as_ref().unwrap());
            if a.rows.is_empty() {
                self.status("Kusovník je prázdný");
                return;
            }
            bom_csv(&self.ws, self.prj(), &a, None)
        };
        self.cmd(Cmd::SaveFile { name, text: csv, kind: "csv", ok: "Kusovník uložen: ".into() });
    }
    /// `buildPrint`
    pub fn build_print(&mut self) {
        let d = self.date_cs();
        self.print_html = if self.bom_scope_ws() {
            let mut ws = self.ws.clone();
            let w = ws_agg(&self.db, &mut ws);
            print_ws(&ws, &w, &d)
        } else {
            let calc = self.calc.as_ref().unwrap();
            let a = bom_agg(calc);
            print_prj(&self.ws, self.prj(), Some(self.ws.active), calc, &a, &d)
        };
    }
    pub fn do_print(&mut self) {
        if self.calc.is_none() || self.bom_empty() {
            self.status("Kusovník je prázdný – není co tisknout");
            return;
        }
        self.build_print();
        self.cmd(Cmd::Print);
    }
    pub fn do_pdf(&mut self) {
        if self.calc.is_none() || self.bom_empty() {
            self.status("Kusovník je prázdný");
            return;
        }
        self.build_print();
        let name = if self.bom_scope_ws() { format!("kusovnik-zakazka-{}.pdf", self.ws_name()) } else { format!("kusovnik-{}.pdf", safe_name(&self.prj().name, "projekt")) };
        self.cmd(Cmd::Pdf { name });
    }

    // ------------------------------------------------------------ dialog vlastností
    pub fn open_dlg(&mut self, id: &str) {
        let (kind, draft) = match id {
            "__prj" => ("prj".to_string(), Draft::Prj(Project { items: vec![], ..self.prj().clone() })),
            "__ws" => ("ws".to_string(), Draft::Ws(Workspace { projects: vec![], ..self.ws.clone() })),
            _ => match self.item(id) {
                Some(it) => (it.kind.clone(), Draft::Item(it.clone())),
                None => return,
            },
        };
        self.dlg = Some(Dlg { id: id.into(), kind, draft, tab: 0, cat: "all".into(), sig: String::new() });
        self.refresh_sig();
        self.cmd(Cmd::Js("setTimeout(()=>{const f=document.querySelector('#dlgBody input:not([type=radio]),#dlgBody select');if(f)f.focus();},30)".into()));
    }
    pub fn dlg_secs(&self) -> Vec<usize> {
        let Some(d) = &self.dlg else { return vec![] };
        (0..forms::form(&d.kind).len()).filter(|i| d.cat == "all" || d.cat == i.to_string()).collect()
    }
    /// `shownSig`
    pub fn shown_sig(&self) -> String {
        let Some(d) = &self.dlg else { return String::new() };
        if d.tab != 0 {
            return format!("x{}", d.tab);
        }
        let cx = Cx { db: &self.db, prj: self.prj() };
        forms::shown_sig(&d.kind, &self.dlg_secs(), &d.draft, &cx)
    }
    pub fn refresh_sig(&mut self) {
        let s = self.shown_sig();
        if let Some(d) = self.dlg.as_mut() {
            d.sig = s;
        }
        self.dlg_dirty = true;
    }
    /// `dlgSet` – hodnota pole z formuláře. Vrací false, pokud hodnota není platná.
    pub fn dlg_set(&mut self, k: &str, v: &str, checked: bool) -> bool {
        let prj = self.prj().clone();
        let Some(d) = self.dlg.as_mut() else { return false };
        let Some(c) = forms::field(&d.kind, k) else { return false };
        let val = match c.t {
            forms::Ft::Chk => FieldVal::Bool(checked),
            forms::Ft::Num => {
                let x = kj_core::eval::js_number(v);
                if v.is_empty() || x.is_nan() {
                    return false;
                }
                FieldVal::Num(x)
            }
            _ if k == "grouping" => FieldVal::Num(kj_core::eval::js_number(v)),
            _ => FieldVal::Str(v.to_string()),
        };
        let prev = d.draft.s(k);
        d.draft.set(k, &val);
        let kind = d.kind.clone();
        if let Draft::Item(it) = &mut d.draft {
            if kind == "ac" {
                if k == "loadType" {
                    let l = load(&it.load_type);
                    it.trip_char = l.def.into();
                    it.max_drop = l.drop;
                    if l.motor && it.cosphi > 0.9 {
                        it.cosphi = 0.85;
                    }
                    if !l.motor && it.cosphi < 0.9 {
                        it.cosphi = 0.95;
                    }
                    if let Some(pl) = load_def(&prev) {
                        if it.name == pl.label {
                            it.name = l.label.into();
                        }
                    }
                }
                if ["network", "prot", "loadType", "tripChar"].contains(&k) {
                    it.sel_br.clear();
                    it.sel_rcd.clear();
                }
                if ["network", "cableFamily"].contains(&k) {
                    it.sel_cab.clear();
                }
                let (ya, yd) = (min_y(&prj, "AC"), min_y(&prj, "DC"));
                kj_core::prj::norm_item(&prj, it, ya, yd);
            }
            if kind == "dc" {
                if k == "U" {
                    it.sel_br.clear();
                }
                if ["mat", "ins"].contains(&k) {
                    it.sel_cab.clear();
                }
                if k == "dcType" {
                    let t = dct(&it.dc_type);
                    if let Some(pt) = dct_def(&prev) {
                        if it.name == pt.label {
                            it.name = t.label.into();
                        }
                    }
                    it.u = t.u;
                    it.power = t.power;
                    it.max_drop = t.max_drop;
                    it.sel_br.clear();
                    it.sel_cab.clear();
                }
            }
            if kind == "pv" && k == "acNet" {
                it.phase = "auto".into();
            }
        }
        true
    }
    /// `input` v poli dialogu (text, číslo): bez překreslení polí.
    pub fn dlg_input(&mut self, k: &str, v: &str) {
        self.dlg_set(k, v, false);
    }
    /// `change` v poli dialogu.
    pub fn dlg_change(&mut self, k: &str, v: &str, checked: bool, ty: &str) {
        if !self.dlg_set(k, v, checked) {
            return;
        }
        if (ty == "number" || ty == "text") && self.shown_sig() == self.dlg.as_ref().map(|d| d.sig.clone()).unwrap_or_default() {
            return;
        }
        self.refresh_sig();
    }
    pub fn dlg_tab(&mut self, t: usize) {
        if let Some(d) = self.dlg.as_mut() {
            d.tab = t;
        }
        self.refresh_sig();
    }
    pub fn dlg_cat(&mut self, c: &str) {
        if let Some(d) = self.dlg.as_mut() {
            d.cat = c.into();
        }
        self.refresh_sig();
    }
    /// `dlgApply`
    pub fn dlg_apply(&mut self) {
        let Some(d) = self.dlg.clone() else { return };
        match d.draft {
            Draft::Prj(dp) => {
                let p = self.prj_mut();
                for k in ["name", "code", "note", "category", "supply", "earth", "ra", "ik", "zs0", "beta", "prot", "mfrMode", "manufacturer"] {
                    if let Some(v) = dp.get(k) {
                        p.set(k, &v);
                    }
                }
                p.name = if p.name.is_empty() { "Projekt".into() } else { p.name.chars().take(80).collect() };
                p.code = p.code.trim().chars().take(20).collect();
            }
            Draft::Ws(dw) => {
                for k in ["name", "customer", "site", "note"] {
                    if let Some(FieldVal::Str(s)) = dw.get(k) {
                        self.ws.set(k, &FieldVal::Str(s.chars().take(120).collect()));
                    }
                }
                if self.ws.name.is_empty() {
                    self.ws.name = "Zakázka".into();
                }
            }
            Draft::Item(di) => {
                let Some(it) = self.prj_mut().item_mut(&d.id) else { return };
                let (x, y, id, num) = (it.x, it.y, it.id.clone(), it.num);
                *it = Item { x, y, id, num, ..di };
            }
        }
        self.recalc();
        self.status("Vlastnosti použity – vyhodnocení přepočteno");
    }
    pub fn close_dlg(&mut self) {
        self.dlg = None;
    }

    // ------------------------------------------------------------ ruční volba, ceny
    /// Ruční volba přístroje (`data-ov`).
    pub fn override_sel(&mut self, ov: &str, v: &str) {
        let Some((id, key)) = ov.split_once(':') else { return };
        let Some(it) = self.prj_mut().item_mut(id) else { return };
        it.set(key, &FieldVal::Str(v.to_string()));
        self.recalc();
        self.status(if v.is_empty() { "Obnovena automatická volba" } else { "Ruční volba – výsledky přepočteny pro vybraný přístroj" });
    }
    /// Uživatelská cena (správa výrobků).
    pub fn set_price(&mut self, code: &str, v: &str) {
        let x = io::parse_float(v).unwrap_or(f64::NAN);
        if x > 0.0 {
            let (y, m, d) = (self.today)();
            self.store.prices.insert(code.into(), Price { v: x, cur: "CZK".into(), vat: true, src: "Vaše cena".into(), url: String::new(), date: kj_core::util::iso_date(y, m, d), imp: false });
        }
        self.price_edit = None;
        self.save_store();
        self.build_db();
        self.update();
    }

    // ------------------------------------------------------------ import ceníku
    pub fn csv_loaded(&mut self, name: &str, text: &str) {
        let rows = io::parse_csv(text);
        if rows.len() < 2 {
            self.imp_st = "Soubor neobsahuje data.".into();
            return;
        }
        let (cc, pc) = io::csv_guess(&self.db, &rows);
        self.imp = Some(Imp { name: name.into(), rows, cc, pc, cur: "CZK".into(), vat: false });
    }
    pub fn csv_go(&mut self) {
        let Some(imp) = self.imp.take() else { return };
        let (y, m, d) = (self.today)();
        let n = io::csv_import(&self.db, &mut self.store, &imp.rows, imp.cc, imp.pc, &imp.cur, imp.vat, &imp.name, &kj_core::util::iso_date(y, m, d));
        self.save_store();
        self.build_db();
        self.update();
        self.imp_st = format!("Spárováno a importováno {n} cen ze souboru {}.", imp.name);
    }
    pub fn csv_clear(&mut self) {
        self.store.prices.retain(|_, p| !p.imp);
        self.save_store();
        self.build_db();
        self.update();
        self.imp_st = "Importované ceny smazány.".into();
    }

    // ------------------------------------------------------------ klávesnice
    pub fn key(&mut self, key: &str, ctrl: bool, shift: bool) {
        if self.dlg.is_some() {
            if key == "Escape" {
                self.close_dlg();
            } else if key == "Enter" {
                self.dlg_apply();
                self.close_dlg();
            }
            return;
        }
        let k = key.to_lowercase();
        if ctrl && k == "s" {
            return self.save_ws();
        }
        if ctrl && k == "o" {
            return self.cmd(Cmd::OpenFile { import: false });
        }
        if ctrl && k == "p" {
            return self.do_print();
        }
        if ctrl && k == "z" {
            return self.undo_del();
        }
        let Some(id) = self.sel.clone() else { return };
        if self.item(&id).is_none() {
            return;
        }
        match key {
            "Delete" => self.remove_item(&id),
            "Enter" => self.open_dlg(&id),
            "Escape" => self.select(None, false),
            _ if ctrl && k == "d" => self.dup_item(&id),
            _ if key.starts_with("Arrow") && self.is_page() => {
                let st = if shift { 4.0 * GRIDU } else { GRIDU };
                let p = self.prj().clone();
                let it = self.prj_mut().item_mut(&id).unwrap();
                match key {
                    "ArrowLeft" => it.x = (it.x - st).max(160.0),
                    "ArrowRight" => it.x += st,
                    "ArrowUp" => it.y = (it.y - st).max(min_y(&p, page_of(it))),
                    "ArrowDown" => it.y += st,
                    _ => {}
                }
                self.sync_ws();
            }
            _ => {}
        }
    }

    // ------------------------------------------------------------ výkres myší
    pub fn pdown(&mut self, id: Option<&str>, x: f64, y: f64) {
        let Some(id) = id.filter(|i| self.item(i).is_some()) else {
            if self.sel.is_some() {
                self.select(None, false);
            }
            return;
        };
        if self.is_dbl(id) {
            self.open_dlg(id);
            return;
        }
        if self.sel.as_deref() != Some(id) {
            self.select(Some(id), false);
        }
        let it = self.item(id).unwrap();
        self.drag = Some(Drag { id: id.into(), ox: x - it.x, oy: y - it.y, moved: false });
    }
    /// Pohyb myši při přetahování; vrací true, pokud se spotřebič posunul.
    pub fn pmove(&mut self, x: f64, y: f64) -> bool {
        let Some(d) = self.drag.clone() else { return false };
        let p = self.prj().clone();
        let Some(it) = self.prj_mut().item_mut(&d.id) else { return false };
        let nx = snap(x - d.ox).max(160.0);
        let ny = snap(y - d.oy).max(min_y(&p, page_of(it)));
        if nx == it.x && ny == it.y {
            return false;
        }
        it.x = nx;
        it.y = ny;
        self.drag.as_mut().unwrap().moved = true;
        self.last_pick = None;
        true
    }
    pub fn pup(&mut self) {
        let Some(d) = self.drag.take() else { return };
        if d.moved {
            self.sync_ws();
            if let Some(it) = self.item(&d.id) {
                let m = format!("{} přesunut na X {} mm, Y {} mm", bmk_of(it), fmt(it.x / 4.0, 0), fmt(it.y / 4.0, 0));
                self.status(m);
            }
        }
    }
    pub fn search(&mut self, q: &str) {
        let q = q.trim().to_lowercase();
        let found = self.prj().items.iter().find(|x| format!("{} {} {}", bmk_of(x), x.name, label_of(x)).to_lowercase().contains(&q)).map(|x| x.id.clone());
        match found {
            Some(id) => self.select(Some(&id), true),
            None => self.status("Spotřebič nenalezen"),
        }
    }

    // ------------------------------------------------------------ akce nástrojové lišty a nabídek
    pub fn act(&mut self, a: &str) {
        match a {
            "nav" => self.ui.nav = !self.ui.nav,
            "pal" => {
                self.ui.nav = true;
                self.cmd(Cmd::Js("setTimeout(()=>document.getElementById('palBody').scrollIntoView({block:'nearest'}),30)".into()));
            }
            "bclose" => self.ui.bottom = false,
            "evalpane" => {
                if self.narrow {
                    self.right_show = !self.right_show;
                } else {
                    self.ui.right = !self.ui.right;
                }
            }
            "prj" => self.open_dlg("__prj"),
            "msgs" => self.open_bottom("msg"),
            "list" | "bom" => self.open_bottom(a),
            "print" => self.do_print(),
            "pdf" => self.do_pdf(),
            "export" => self.export_bom(),
            "drawing" => self.set_drawing(!self.ui.drawing),
            "props" => match self.sel.clone() {
                Some(id) => self.open_dlg(&id),
                None => self.status("Nejprve vyberte spotřebič ve výkresu nebo v seznamu"),
            },
            "del" => match self.sel.clone() {
                Some(id) => self.remove_item(&id),
                None => self.status("Nejprve vyberte spotřebič"),
            },
            "zin" => self.zoom(1.25),
            "zout" => self.zoom(1.0 / 1.25),
            "zfit" => self.ui.zoom = 0.0,
            "theme-light" | "theme-dark" => {
                self.store.theme = Some(a[6..].to_string());
                self.save_store();
            }
            "import" => {
                self.show_tab("upd");
                self.cmd(Cmd::OpenCsv);
            }
            "impopen" => self.cmd(Cmd::OpenCsv),
            "impclear" => self.csv_clear(),
            "impgo" => self.csv_go(),
            "oez" => {
                if !self.busy_oez {
                    self.busy_oez = true;
                    self.cmd(Cmd::RefreshOez);
                }
            }
            "sch" => {
                if !self.busy_sch {
                    self.busy_sch = true;
                    self.cmd(Cmd::RefreshSchrack);
                }
            }
            "wsnew" => self.new_ws(),
            "wsopen" => self.cmd(Cmd::OpenFile { import: false }),
            "wssave" => self.save_ws(),
            "wsprops" => self.open_dlg("__ws"),
            "prjnew" => self.new_project(),
            "prjdup" => self.dup_project(),
            "prjdel" => self.remove_project(),
            "prjexp" => self.save_project(),
            "prjimp" => self.cmd(Cmd::OpenFile { import: true }),
            "prjup" => self.move_project(-1),
            "prjdown" => self.move_project(1),
            "undo" => {
                if self.lastdel.is_some() {
                    self.undo_del()
                } else {
                    self.status("Není co vrátit")
                }
            }
            "bomws" => {
                self.ui.bom_scope = if self.ws.projects.len() > 1 { "ws".into() } else { "prj".into() };
                self.ui.bottom = false;
                self.open_bottom("bom");
                if self.ws.projects.len() < 2 {
                    self.status("Zakázka obsahuje jediný projekt – souhrnný kusovník odpovídá kusovníku projektu");
                }
            }
            _ => {}
        }
        self.save_ui();
    }

    /// Klepnutí na prvek s datovým atributem (delegované události, pořadí jako ve verzi 1.6).
    pub fn click(&mut self, k: &str, v: &str, extra: &serde_json::Value) {
        let ex = |n: &str| extra.get(n).and_then(|x| x.as_str()).unwrap_or("").to_string();
        match k {
            "tw" => {
                let open = ex("exp") == "true";
                self.ui.open.insert(v.into(), !open);
                self.save_ui();
            }
            "prj" => {
                let i: usize = v.parse().unwrap_or(0);
                let dbl = self.is_dbl(&format!("prj{i}"));
                let t = if self.tab == "DC" { "DC" } else { "AC" };
                self.set_active(i, t);
                if dbl {
                    self.open_dlg("__prj");
                }
            }
            "ptab" => {
                if let Some((i, t)) = v.split_once(':') {
                    self.set_active(i.parse().unwrap_or(0), t);
                }
            }
            "wsn" => {
                if self.is_dbl("ws") {
                    self.open_dlg("__ws");
                }
            }
            "iact" => {
                let id = ex("iid");
                match v {
                    "props" => self.open_dlg(&id),
                    "dup" => self.dup_item(&id),
                    _ => self.remove_item(&id),
                }
            }
            "add" => {
                if let Some((k, t)) = v.split_once(':') {
                    self.add_item(k, t, None);
                }
            }
            "pick" | "sel" => {
                if self.is_dbl(v) {
                    self.select(Some(v), true);
                    self.open_dlg(v);
                } else {
                    self.select(Some(v), true);
                }
            }
            "tab" => self.show_tab(v),
            "bt" => {
                self.ui.btab = v.into();
                self.save_ui();
            }
            "act" => self.act(v),
            "dtab" => self.dlg_tab(v.parse().unwrap_or(0)),
            "dlg" => match v {
                "apply" => self.dlg_apply(),
                "ok" => {
                    self.dlg_apply();
                    self.close_dlg();
                }
                _ => self.close_dlg(),
            },
            "edit" => self.price_edit = Some(v.into()),
            "live" => {
                self.live_busy = Some(v.into());
                self.cmd(Cmd::LiveSchrack(v.into()));
            }
            "ds" => {
                self.ds_busy = Some(v.into());
                self.cmd(Cmd::OpenDs { url: v.into(), schrack: ex("schrack") == "1" });
            }
            "ext" => self.cmd(Cmd::External(v.into())),
            _ => {}
        }
    }

    /// Změna hodnoty ovládacího prvku mimo dialog (`change`).
    pub fn change(&mut self, id: &str, v: &serde_json::Value) {
        let s = v.as_str().unwrap_or("").to_string();
        let b = v.as_bool().unwrap_or(false);
        match id {
            "onlyBad" => {
                self.ui.only_bad = b;
                self.save_ui();
            }
            "bomScope" => {
                self.ui.bom_scope = s;
                self.save_ui();
            }
            "prjSel" => {
                let t = if self.tab == "DC" { "DC" } else { "AC" };
                self.set_active(s.parse().unwrap_or(0), t);
            }
            "optColor" => {
                self.ui.color = b;
                self.save_ui();
            }
            "optGrid" => {
                self.ui.grid = b;
                self.save_ui();
            }
            "optDrawing" => {
                if b != self.ui.drawing {
                    self.set_drawing(b);
                    self.save_ui();
                }
            }
            "fltKind" => self.flt_kind = s,
            "dbKind" => {
                self.dbf.kind = s;
                self.dbf.m.clear();
            }
            "dbMfr" => self.dbf.m = s,
            "dbPrice" => self.dbf.p = s,
            "dsMode" => {
                self.store.ds_mode = s;
                self.save_store();
            }
            "impCode" => {
                if let Some(i) = self.imp.as_mut() {
                    i.cc = s.parse().unwrap_or(0);
                }
            }
            "impPrice" => {
                if let Some(i) = self.imp.as_mut() {
                    i.pc = s.parse().unwrap_or(0);
                }
            }
            "impCur" => {
                if let Some(i) = self.imp.as_mut() {
                    i.cur = s;
                }
            }
            "impVat" => {
                if let Some(i) = self.imp.as_mut() {
                    i.vat = s == "1";
                }
            }
            _ => {}
        }
    }
    /// Vstup v textovém poli mimo dialog (`input`).
    pub fn input(&mut self, id: &str, v: &str) {
        match id {
            "fltVal" => self.flt_val = v.into(),
            "cmdSearch" => {
                self.cmd_search = v.into();
                self.flt_val = v.into();
            }
            "dbQ" => self.dbf.q = v.into(),
            "eurRate" => {
                let x = kj_core::eval::js_number(v);
                if x > 0.0 {
                    self.store.eur_rate = x;
                    self.save_store();
                    self.build_db();
                    self.update();
                }
            }
            _ => {}
        }
    }
}

/// Datum v českém formátu z ISO řetězce („2026-12-15…“ → „15. 12. 2026“), čas převeden na místní.
pub fn cs_date_of(iso: &str) -> String {
    use chrono::Datelike;
    if iso.len() == 10 {
        if let Ok(d) = chrono::NaiveDate::parse_from_str(iso, "%Y-%m-%d") {
            return kj_core::summary::cs_date(d.year(), d.month(), d.day());
        }
    }
    match chrono::DateTime::parse_from_rfc3339(iso) {
        Ok(d) => {
            let l = d.with_timezone(&chrono::Local);
            kj_core::summary::cs_date(l.year(), l.month(), l.day())
        }
        Err(_) => iso.to_string(),
    }
}
/// `new Date(iso).toLocaleString('cs-CZ')` („15. 12. 2026 14:03:05“).
pub fn cs_datetime(iso: &str) -> String {
    match chrono::DateTime::parse_from_rfc3339(iso) {
        Ok(d) => {
            let l = d.with_timezone(&chrono::Local);
            format!("{} {}", cs_date_of(iso), l.format("%-H:%M:%S"))
        }
        Err(_) => iso.to_string(),
    }
}
