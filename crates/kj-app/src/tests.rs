//! Testy stavu aplikace bez okna (akce → stav → vykreslené HTML).

use crate::app::{App, Cmd, BT};
use crate::view::View;
use kj_core::data::Store;

fn app() -> App {
    App::new(Store::default(), true)
}
fn saved(a: &mut App) -> (String, String, &'static str) {
    let c = a.cmds.drain(..).find_map(|c| match c {
        Cmd::SaveFile { name, text, kind, .. } => Some((name, text, kind)),
        _ => None,
    });
    c.expect("očekáván příkaz SaveFile")
}

#[test]
fn ukazka_a_vlozeni() {
    let mut a = app();
    assert_eq!(a.ws.projects.len(), 2, "ukázková zakázka má 2 projekty");
    let n = a.prj().items.len();
    a.click("add", "ac:socket", &serde_json::Value::Null);
    assert_eq!(a.prj().items.len(), n + 1);
    let id = a.sel.clone().expect("nový spotřebič je vybraný");
    assert!(a.status.starts_with("Vložen"));
    // dvojklik → dialog, změna příkonu, OK
    a.click("pick", &id, &serde_json::Value::Null);
    a.click("pick", &id, &serde_json::Value::Null);
    assert!(a.dlg.is_some(), "dvojklik otevře vlastnosti");
    a.dlg_input("power", "3,5");
    a.dlg_change("power", "3.5", false, "number");
    a.dlg_change("name", "Zásuvky dílna", false, "text");
    a.click("dlg", "ok", &serde_json::Value::Null);
    assert!(a.dlg.is_none());
    let it = a.item(&id).unwrap();
    assert_eq!(it.power, 3.5);
    assert_eq!(it.name, "Zásuvky dílna");
    // storno nic nemění
    a.open_dlg(&id);
    a.dlg_change("power", "9", false, "number");
    a.click("dlg", "cancel", &serde_json::Value::Null);
    assert_eq!(a.item(&id).unwrap().power, 3.5);
}

#[test]
fn odstraneni_a_zpet() {
    let mut a = app();
    let id = a.prj().items[0].id.clone();
    let n = a.prj().items.len();
    a.select(Some(&id), true);
    a.key("Delete", false, false);
    assert_eq!(a.prj().items.len(), n - 1);
    assert!(a.sel.is_none());
    a.key("z", true, false);
    assert_eq!(a.prj().items.len(), n);
    assert_eq!(a.prj().items[0].id, id, "vrácen na původní pozici");
}

#[test]
fn ulozeni_a_otevreni_zakazky() {
    let mut a = app();
    a.click("add", "ac:light", &serde_json::Value::Null);
    a.save_ws();
    let (name, text, kind) = saved(&mut a);
    assert!(name.ends_with(".kjz"));
    assert_eq!(kind, "json");
    let before = a.ws.to_json();
    let mut b = app();
    b.opened(&name, &text, false);
    assert!(b.status.starts_with("Otevřena zakázka"), "{}", b.status);
    assert_eq!(b.ws.to_json(), before);
    // import projektu přidá projekt do zakázky
    a.save_project();
    let (pn, pt, _) = saved(&mut a);
    assert!(pn.ends_with(".kjp"));
    let k = b.ws.projects.len();
    b.opened(&pn, &pt, true);
    assert_eq!(b.ws.projects.len(), k + 1);
    assert_eq!(b.ws.active, k);
    assert_ne!(b.ws.projects[k].id, b.ws.projects[0].id, "kolize ID projektu vyřešena");
}

#[test]
fn kusovnik_csv() {
    let mut a = app();
    a.export_bom();
    let (name, text, kind) = saved(&mut a);
    assert!(name.ends_with(".csv"));
    assert_eq!(kind, "csv");
    assert!(text.lines().count() > 3);
    assert!(text.lines().next().unwrap().contains(';'));
    a.act("bomws");
    a.export_bom();
    let (wn, _, _) = saved(&mut a);
    assert!(wn.ends_with(".csv"));
}

#[test]
fn vykresleni_vsech_pohledu() {
    let mut a = app();
    let mut v = View::default();
    a.render(&mut v, true);
    assert!(v.svg.contains("data-id=") && v.svg.len() > 10_000, "výkres");
    assert!(v.tree.contains("data-pick"));
    for t in ["AC", "DC", "db", "upd"] {
        a.show_tab(t);
        a.render(&mut v, true);
    }
    a.show_tab("AC");
    for (b, _) in BT {
        a.open_bottom(b);
        a.render(&mut v, true);
        assert!(!v.bbody.is_empty(), "spodní panel {b}");
    }
    for d in ["__prj", "__ws"] {
        a.open_dlg(d);
        a.render(&mut v, true);
        assert!(!v.dlg_body.is_empty() || !v.dlg_extra.is_empty(), "dialog {d}");
        a.close_dlg();
    }
    for kind in ["ac:light", "ac:motorDol", "ac:motorVfd", "dc:dcLed", "dc:dcMotor", "pv:pv"] {
        a.click("add", kind, &serde_json::Value::Null);
        let id = a.sel.clone().unwrap_or_else(|| panic!("vložení {kind}"));
        a.open_dlg(&id);
        for t in 0..3 {
            a.dlg_tab(t);
            a.render(&mut v, true);
        }
        a.close_dlg();
    }
    a.act("theme-light");
    assert_eq!(a.store.theme.as_deref(), Some("light"));
}

/// Síťový test (spouští se ručně: `cargo test -p kj-app -- --ignored`).
#[test]
#[ignore]
fn schrack_online() {
    let a = app();
    let it = a.db.mcb.iter().find(|x| x.m == "Schrack Technik").expect("Schrack v databázi").clone();
    let p = crate::platform::schrack_item(&it).expect("cena Schrack");
    eprintln!("{} → {:?}", it.code, p);
    let ds = crate::platform::schrack_datasheets(&kj_core::oez::schrack_url(&it)).expect("datasheety");
    eprintln!("datasheety: {ds:?}");
}
