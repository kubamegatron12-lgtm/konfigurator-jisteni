//! Konfigurátor jištění a kabeláže – desktopová aplikace (Dioxus, WebView2).
#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]

mod app;
mod bridge;
mod forms;
mod icons;
mod platform;
#[cfg(test)]
mod tests;
mod view;

use app::{App, Cmd};
use dioxus::desktop::{Config, LogicalSize, WindowBuilder};
use dioxus::prelude::*;
use serde_json::Value;
use std::sync::atomic::{AtomicU64, Ordering};
use view::View;

const CSS: &str = include_str!("../assets/styles.css");
const ICON: &[u8] = include_bytes!("../assets/icon-64.rgba");

fn index_html() -> String {
    format!(
        "<!DOCTYPE html>\n<html lang=\"cs\" data-theme=\"dark\">\n<head>\n<meta charset=\"UTF-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">\n<title>{}</title>\n<style>{CSS}\n#main{{height:100%}}\n.dsw{{display:grid;grid-template-rows:auto 1fr;height:100vh}}.dsw iframe{{border:0;width:100%;height:100%;background:#fff}}.dsbar{{display:flex;gap:8px;align-items:center;padding:4px 8px;font:12px var(--f)}}</style>\n</head>\n<body>\n<div id=\"main\"></div>\n</body>\n</html>\n",
        platform::PRODUCT
    )
}

fn icon() -> dioxus::desktop::tao::window::Icon {
    dioxus::desktop::tao::window::Icon::from_rgba(ICON.to_vec(), 64, 64).expect("ikona")
}

/// Chyba při běhu bez konzole (Windows, release): zobrazit ji uživateli místo tichého ukončení.
fn panic_hook() {
    if cfg!(debug_assertions) {
        return;
    }
    let prev = std::panic::take_hook();
    std::panic::set_hook(Box::new(move |info| {
        prev(info);
        if platform::QUIET_PANIC.with(|q| q.get()) {
            return;
        }
        let msg = info.payload().downcast_ref::<String>().cloned().or_else(|| info.payload().downcast_ref::<&str>().map(|s| s.to_string())).unwrap_or_default();
        let hint = if msg.to_lowercase().contains("webview") {
            "\n\nAplikace potřebuje Microsoft Edge WebView2 Runtime. Nainstalujte jej ze stránky https://developer.microsoft.com/microsoft-edge/webview2/ a spusťte aplikaci znovu."
        } else {
            ""
        };
        let loc = info.location().map(|l| format!(" ({}:{})", l.file(), l.line())).unwrap_or_default();
        let _ = rfd::MessageDialog::new()
            .set_level(rfd::MessageLevel::Error)
            .set_title(platform::PRODUCT)
            .set_description(format!("Neočekávaná chyba aplikace{loc}:\n{msg}{hint}"))
            .set_buttons(rfd::MessageButtons::Ok)
            .show();
    }));
}

fn main() {
    panic_hook();
    let win = WindowBuilder::new().with_title(platform::PRODUCT).with_inner_size(LogicalSize::new(1480.0, 960.0)).with_min_inner_size(LogicalSize::new(980.0, 640.0)).with_window_icon(Some(icon()));
    let cfg = Config::new()
        .with_window(win)
        .with_menu(None)
        .with_custom_index(index_html())
        .with_data_directory(platform::webview_dir())
        .with_disable_drag_drop_handler(true)
        .with_disable_context_menu(!cfg!(debug_assertions) && std::env::var("KJ_DEVTOOLS").is_err())
        .with_background_color((30, 30, 30, 255))
        .with_icon(icon());
    dioxus::LaunchBuilder::desktop().with_cfg(cfg).launch(Root);
}

// ---------------------------------------------------------------- zpracování zpráv

static SAVE_GEN: AtomicU64 = AtomicU64::new(0);

fn sf(m: &Value, k: &str) -> String {
    m.get(k).and_then(|v| v.as_str()).unwrap_or("").to_string()
}
fn nf(m: &Value, k: &str) -> f64 {
    m.get(k).and_then(|v| v.as_f64()).unwrap_or(0.0)
}

/// Zpráva ze stránky → akce → překreslení → příkazy.
fn dispatch(mut app: Signal<App>, view: Signal<View>, m: Value) {
    if std::env::var_os("KJ_DEBUG").is_some() {
        eprintln!("kj> {m}");
    }
    let t = sf(&m, "t");
    let mut page_only = false;
    {
        let mut a = app.write();
        match t.as_str() {
            "click" => {
                let ex = m.get("x").cloned().unwrap_or(Value::Null);
                a.click(&sf(&m, "k"), &sf(&m, "v"), &ex)
            }
            "chg" => a.change(&sf(&m, "id"), m.get("v").unwrap_or(&Value::Null)),
            "inp" => a.input(&sf(&m, "id"), &sf(&m, "v")),
            "ov" => a.override_sel(&sf(&m, "ov"), &sf(&m, "v")),
            "dinput" => a.dlg_input(&sf(&m, "k"), &sf(&m, "v")),
            "dchange" => a.dlg_change(&sf(&m, "k"), &sf(&m, "v"), m.get("c").and_then(|v| v.as_bool()).unwrap_or(false), &sf(&m, "ty")),
            "dlgcat" => a.dlg_cat(&sf(&m, "v")),
            "key" => a.key(&sf(&m, "key"), m.get("ctrl").and_then(|v| v.as_bool()).unwrap_or(false), m.get("shift").and_then(|v| v.as_bool()).unwrap_or(false)),
            "search" => a.search(&sf(&m, "v")),
            "price" => {
                let code = sf(&m, "code");
                if code.is_empty() {
                    a.price_edit = None;
                } else {
                    a.set_price(&code, &sf(&m, "v"));
                }
            }
            "pdown" => a.pdown(m.get("id").and_then(|v| v.as_str()), nf(&m, "x"), nf(&m, "y")),
            "pmove" => {
                if !a.pmove(nf(&m, "x"), nf(&m, "y")) {
                    return;
                }
                page_only = true;
            }
            "pup" => a.pup(),
            "drop" => {
                let add = sf(&m, "add");
                if let Some((k, ty)) = add.split_once(':') {
                    let same = (k == "dc") == (a.tab == "DC");
                    a.add_item(k, ty, if same { Some((nf(&m, "x"), nf(&m, "y"))) } else { None });
                }
            }
            "wheel" => {
                let up = m.get("up").and_then(|v| v.as_bool()).unwrap_or(false);
                a.zoom(if up { 1.1 } else { 1.0 / 1.1 });
            }
            "splitH" => {
                a.ui.bottom_h = nf(&m, "h");
                a.save_ui();
            }
            "size" => {
                a.narrow = m.get("narrow").and_then(|v| v.as_bool()).unwrap_or(false);
                if !a.narrow {
                    a.right_show = false;
                }
                let ew = nf(&m, "ew");
                if ew > 0.0 {
                    a.editor_w = ew;
                    if a.zoom_pending && ew > 100.0 {
                        a.zoom_pending = false;
                        a.ui.zoom = 0.0;
                    }
                }
            }
            _ => {}
        }
    }
    render(app, view, page_only);
}

fn render(mut app: Signal<App>, mut view: Signal<View>, page_only: bool) {
    let mut v = view.peek().clone();
    let cmds = {
        let mut a = app.write();
        if page_only {
            a.render_page(&mut v);
        } else {
            let full = std::mem::take(&mut a.dlg_dirty);
            a.render(&mut v, full);
        }
        if std::mem::take(&mut a.sel_changed) {
            a.cmds.push(Cmd::Js("const b=document.getElementById('evalBody');if(b)b.scrollTop=0".into()));
        }
        std::mem::take(&mut a.cmds)
    };
    if v != *view.peek() {
        view.set(v);
    }
    for c in cmds {
        run(app, view, c);
    }
}

/// Provedení příkazu (soubory, dotazy, síť, tisk).
fn run(mut app: Signal<App>, view: Signal<View>, c: Cmd) {
    match c {
        Cmd::Js(js) => {
            document::eval(&js);
        }
        Cmd::SaveStore => {
            let g = SAVE_GEN.fetch_add(1, Ordering::SeqCst) + 1;
            spawn(async move {
                tokio::time::sleep(std::time::Duration::from_millis(300)).await;
                if SAVE_GEN.load(Ordering::SeqCst) == g {
                    let st = app.peek().store.clone();
                    if let Err(e) = platform::save_store(&st) {
                        app.write().status = format!("Nastavení nelze uložit: {e}");
                    }
                }
            });
        }
        Cmd::SaveFile { name, text, kind, ok } => {
            spawn(async move {
                let r = platform::save_file(&name, &text, kind).await;
                match r {
                    Ok(Some(p)) => app.write().status = format!("{ok}{p}"),
                    Ok(None) => {}
                    Err(e) => app.write().status = format!("Soubor nelze uložit: {e}"),
                }
            });
        }
        Cmd::OpenFile { import } => {
            spawn(async move {
                match platform::open_file(true).await {
                    Ok(Some((name, text))) => {
                        app.write().opened(&name, &text, import);
                        render(app, view, false);
                    }
                    Ok(None) => {}
                    Err(e) => app.write().status = format!("Soubor nelze otevřít: {e}"),
                }
            });
        }
        Cmd::OpenCsv => {
            spawn(async move {
                if let Ok(Some((name, text))) = platform::open_file(false).await {
                    app.write().csv_loaded(&name, &text);
                    render(app, view, false);
                }
            });
        }
        Cmd::Confirm { text, then } => {
            spawn(async move {
                if platform::confirm(&text).await {
                    app.write().confirmed(then);
                    render(app, view, false);
                }
            });
        }
        Cmd::Print => {
            spawn(async move {
                tokio::time::sleep(std::time::Duration::from_millis(80)).await;
                document::eval("window.print()");
                app.write().status = "Otevřen tiskový dialog".into();
            });
        }
        Cmd::Pdf { name } => {
            spawn(async move {
                if !cfg!(windows) {
                    document::eval("window.print()");
                    return;
                }
                if let Ok(Some(p)) = platform::save_file(&name, "", "pdf").await {
                    tokio::time::sleep(std::time::Duration::from_millis(80)).await;
                    let (tx, rx) = tokio::sync::oneshot::channel();
                    platform::print_to_pdf(
                        &p,
                        Box::new(move |r| {
                            let _ = tx.send(r);
                        }),
                    );
                    app.write().status = match rx.await {
                        Ok(Ok(())) => format!("Kusovník do PDF: {p}"),
                        Ok(Err(e)) => format!("PDF nelze uložit: {e}"),
                        Err(_) => "PDF nelze uložit".into(),
                    };
                }
            });
        }
        Cmd::External(url) => platform::open_external(&url),
        Cmd::OpenDs { url, schrack } => {
            let in_app = app.peek().store.ds_mode != "ext";
            spawn(async move {
                let mut u = url.clone();
                if schrack {
                    let uu = url.clone();
                    if let Ok(Ok(l)) = tokio::task::spawn_blocking(move || platform::schrack_datasheets(&uu)).await {
                        if let Some(f) = l.first() {
                            u = f.clone();
                        }
                    }
                }
                if !kj_core::oez::allowed(&u) {
                    app.write().status = "Datasheet nedostupný – Nepovolený server".into();
                    return;
                }
                let pdf = u.to_lowercase().contains(".pdf") || u.contains("format=PDF");
                if in_app && pdf {
                    open_ds_window(u.clone());
                } else {
                    platform::open_external(&u);
                }
                let mut a = app.write();
                a.ds_busy = None;
                a.status = format!("Otevřen datasheet: {u}");
            });
        }
        Cmd::LiveSchrack(code) => {
            spawn(async move {
                let it = app.peek().db.mcb.iter().find(|x| x.code == code).cloned();
                let Some(it) = it else { return };
                let r = tokio::task::spawn_blocking(move || platform::schrack_item(&it)).await.unwrap_or_else(|e| Err(e.to_string()));
                {
                    let mut a = app.write();
                    a.live_busy = None;
                    match r {
                        Ok(p) => {
                            a.store.prices.insert(code.clone(), p);
                            a.save_store();
                            a.build_db();
                            a.update();
                            a.status = "Cena Schrack aktualizována".into();
                        }
                        Err(e) => a.status = format!("Cenu Schrack nelze načíst: {e}"),
                    }
                }
                render(app, view, false);
            });
        }
        Cmd::RefreshOez => {
            spawn(async move {
                let (tx, mut rx) = tokio::sync::mpsc::unbounded_channel::<String>();
                let job = tokio::task::spawn_blocking(move || {
                    platform::refresh_oez(&|m| {
                        let _ = tx.send(m);
                    })
                });
                while let Some(m) = rx.recv().await {
                    app.write().upd_oez = m;
                }
                let r = job.await;
                {
                    let mut a = app.write();
                    a.busy_oez = false;
                    match r {
                        Ok(r) => {
                            let msg = format!(
                                "Načteno {} jističů a {} chráničů/RCBO z {}.{}",
                                r.mcb.len(),
                                r.rcd.len(),
                                app::cs_datetime(&r.date),
                                if r.errors.is_empty() { String::new() } else { format!(" Chyby: {}", r.errors.join("; ")) }
                            );
                            if !r.mcb.is_empty() {
                                a.store.log.oez = Some(r.date.clone());
                                a.store.oez = Some(r);
                                a.save_store();
                                a.build_db();
                                a.update();
                            }
                            a.upd_oez = msg;
                        }
                        Err(e) => a.upd_oez = format!("Chyba: {e}"),
                    }
                }
                render(app, view, false);
            });
        }
        Cmd::RefreshSchrack => {
            spawn(async move {
                let items: Vec<_> = app.peek().db.mcb.iter().filter(|x| x.m == "Schrack Technik").cloned().collect();
                let (mut ok, mut bad) = (0, 0);
                let n = items.len();
                for (i, it) in items.into_iter().enumerate() {
                    app.write().upd_sch = format!("Načítám {} / {n}: {}…", i + 1, it.code);
                    let code = it.code.clone();
                    match tokio::task::spawn_blocking(move || platform::schrack_item(&it)).await {
                        Ok(Ok(p)) => {
                            app.write().store.prices.insert(code, p);
                            ok += 1;
                        }
                        _ => bad += 1,
                    }
                    tokio::time::sleep(std::time::Duration::from_millis(400)).await;
                }
                {
                    let mut a = app.write();
                    let now = chrono::Utc::now().format("%Y-%m-%dT%H:%M:%S%.3fZ").to_string();
                    a.store.log.schrack = Some(now.clone());
                    a.save_store();
                    a.build_db();
                    a.update();
                    a.busy_sch = false;
                    a.upd_sch = format!("Aktualizováno {ok} cen, {bad} chyb · {}", app::cs_datetime(&now));
                }
                render(app, view, false);
            });
        }
    }
}

/// Datasheet v samostatném okně aplikace.
fn open_ds_window(url: String) {
    let dom = VirtualDom::new_with_props(DsWin, DsWinProps { url });
    let cfg = Config::new()
        .with_window(WindowBuilder::new().with_title("Datasheet").with_inner_size(LogicalSize::new(1000.0, 1100.0)).with_window_icon(Some(icon())))
        .with_menu(None)
        .with_custom_index(index_html())
        .with_data_directory(platform::webview_dir())
        .with_icon(icon());
    dioxus::desktop::window().new_window(dom, cfg);
}

#[component]
fn DsWin(url: String) -> Element {
    let u2 = url.clone();
    rsx! {
        div { class: "dsw",
            div { class: "dsbar",
                button { class: "btn", onclick: move |_| platform::open_external(&u2), "Otevřít ve výchozím prohlížeči" }
                span { class: "faint", "{url}" }
            }
            iframe { src: "{url}" }
        }
    }
}

// ---------------------------------------------------------------- okno

#[component]
fn Ic(k: &'static str) -> Element {
    rsx! { span { class: "icw ", dangerous_inner_html: icons::icon_inner(k) } }
}

#[component]
fn Root() -> Element {
    let mut app = use_signal(|| App::new(platform::load_store(), true));
    let mut view = use_signal(View::default);
    use_hook(move || {
        let mut v = View::default();
        app.write().render(&mut v, true);
        view.set(v);
    });
    // most událostí
    use_future(move || async move {
        let mut ev = document::eval(bridge::JS);
        let mut first = true;
        loop {
            match ev.recv::<Value>().await {
                Ok(m) => {
                    if first && m.get("t").and_then(|t| t.as_str()) == Some("ready") {
                        first = false;
                        if let Ok(p) = std::env::var("KJ_SELFTEST") {
                            selftest(p);
                        }
                    }
                    dispatch(app, view, m)
                }
                Err(_) => break,
            }
        }
    });
    // téma prostředí
    let theme = app.read().store.theme.clone().unwrap_or_else(|| "dark".into());
    use_effect(use_reactive!(|theme| {
        document::eval(&format!("document.documentElement.setAttribute('data-theme','{theme}')"));
    }));

    let a = app.read();
    let v = view.read();
    let ui = &a.ui;
    let pg = a.is_page();
    let tab = a.tab.clone();
    let vis = |x: &str| if pg { x == "pg" } else { x == tab };
    let on = |b: bool, base: &str| if b { format!("{base} on") } else { base.to_string() };
    let bt_on = |t: &str| ui.bottom && ui.btab == t;
    let ev_on = if a.narrow { a.right_show } else { ui.right };
    let theme = a.store.theme.clone().unwrap_or_default();
    let dlg = a.dlg.is_some();
    let ew_cls = format!("editor-wrap{}{}", if !ui.drawing { " nodraw" } else { "" }, if !ui.bottom && ui.drawing { " nobottom" } else { "" });
    let right_cls = format!("dock right{}{}", if !ui.right { " off" } else { "" }, if a.narrow && a.right_show { " show" } else { "" });

    rsx! {
        div { class: "app", id: "app", "data-hassel": if a.sel.is_some() { "1" } else { "" }, "data-haspg": if pg { "1" } else { "" },
            header { class: "tbar", role: "toolbar", "aria-label": "Nástroje",
                span { class: "tb-brand", title: "Konfigurátor jištění a kabeláže", "KJ" }
                div { class: "mw",
                    button { class: "tb-m", "data-menu": "file", "aria-haspopup": "true", "Soubor" }
                    div { class: "menu", id: "menu-file", hidden: true, role: "menu",
                        button { class: "mi-b", "data-act": "wsnew", Ic { k: "wsnew" } span { "Nová zakázka" } }
                        button { class: "mi-b", "data-act": "wsopen", Ic { k: "wsopen" } span { "Otevřít…" } kbd { "Ctrl+O" } }
                        button { class: "mi-b", "data-act": "wssave", Ic { k: "wssave" } span { "Uložit zakázku" } kbd { "Ctrl+S" } }
                        button { class: "mi-b", "data-act": "wsprops", Ic { k: "wsprops" } span { "Vlastnosti zakázky…" } }
                        hr {}
                        button { class: "mi-b", "data-act": "prjnew", Ic { k: "prjnew" } span { "Nový projekt" } }
                        button { class: "mi-b", "data-act": "prjdup", Ic { k: "prjdup" } span { "Duplikovat projekt" } }
                        button { class: "mi-b", "data-act": "prjdel", Ic { k: "prjdel" } span { "Odstranit projekt" } }
                        button { class: "mi-b", "data-act": "prjup", Ic { k: "up" } span { "Projekt nahoru" } }
                        button { class: "mi-b", "data-act": "prjdown", Ic { k: "down" } span { "Projekt dolů" } }
                        hr {}
                        button { class: "mi-b", "data-act": "prjimp", Ic { k: "prjimp" } span { "Importovat projekt (.kjp)…" } }
                        button { class: "mi-b", "data-act": "prjexp", Ic { k: "prjexp" } span { "Exportovat projekt (.kjp)…" } }
                        hr {}
                        button { class: "mi-b", "data-act": "print", Ic { k: "print" } span { "Tisk kusovníku…" } kbd { "Ctrl+P" } }
                        button { class: "mi-b", "data-act": "pdf", Ic { k: "pdf" } span { "Kusovník do PDF…" } }
                        button { class: "mi-b", "data-act": "export", Ic { k: "csv" } span { "Kusovník do CSV…" } }
                        button { class: "mi-b", "data-act": "bomws", Ic { k: "bomws" } span { "Kusovník celé zakázky" } }
                    }
                }
                div { class: "mw",
                    button { class: "tb-m", "data-menu": "view", "aria-haspopup": "true", "Zobrazení" }
                    div { class: "menu", id: "menu-view", hidden: true, role: "menu",
                        label { class: "mi-c", input { r#type: "checkbox", id: "optColor", checked: ui.color } " Barvy vodičů (ČSN EN 60445)" }
                        label { class: "mi-c", input { r#type: "checkbox", id: "optGrid", checked: ui.grid } " Rastr 5 mm" }
                        label { class: "mi-c", input { r#type: "checkbox", id: "optDrawing", checked: ui.drawing } " Výkres (vypnout = jen tabulky)" }
                        hr {}
                        button { class: "mi-b", "data-act": "nav", Ic { k: "nav" } span { "Levý panel (strom a komponenty)" } }
                        button { class: "mi-b", "data-act": "evalpane", Ic { k: "props" } span { "Pravý panel (vyhodnocení)" } }
                        hr {}
                        button { class: on(theme == "dark", "mi-b"), "data-act": "theme-dark", Ic { k: "dark" } span { "Tmavé prostředí" } }
                        button { class: on(theme == "light", "mi-b"), "data-act": "theme-light", Ic { k: "light" } span { "Světlé prostředí" } }
                    }
                }
                div { class: "mw",
                    button { class: "tb-m", "data-menu": "data", "aria-haspopup": "true", "Data" }
                    div { class: "menu", id: "menu-data", hidden: true, role: "menu",
                        button { class: "mi-b", "data-tab": "db", Ic { k: "db" } span { "Správa výrobků a cen" } }
                        button { class: "mi-b", "data-tab": "upd", Ic { k: "upd" } span { "Aktualizace katalogů a ceníky" } }
                        button { class: "mi-b", "data-act": "import", Ic { k: "import" } span { "Import ceníku CSV…" } }
                    }
                }
                span { class: "tb-sep" }
                select { id: "prjSel", class: "tb-sel", "aria-label": "Aktivní projekt", title: "Aktivní projekt zakázky", dangerous_inner_html: "{v.prj_sel}" }
                button { class: "tb-t", "data-act": "prj", title: "Soustava, uzemnění, kategorie, výrobce", Ic { k: "prjprops" } span { id: "tbPrj", "{v.tb_prj}" } }
                span { class: "tb-sep" }
                button { class: "tb-i", "data-act": "props", title: "Vlastnosti spotřebiče (Enter)", "aria-label": "Vlastnosti spotřebiče (Enter)", Ic { k: "props" } }
                button { class: "tb-i", "data-act": "del", title: "Odstranit (Delete)", "aria-label": "Odstranit (Delete)", Ic { k: "del" } }
                button { class: "tb-i", "data-act": "undo", title: "Zpět (Ctrl+Z)", "aria-label": "Zpět (Ctrl+Z)", Ic { k: "undo" } }
                span { class: "tb-sep" }
                button { class: "tb-i", "data-act": "zout", title: "Zmenšit", "aria-label": "Zmenšit", Ic { k: "zout" } }
                button { class: "tb-i", "data-act": "zfit", title: "Celá stránka", "aria-label": "Celá stránka", Ic { k: "zfit" } }
                button { class: "tb-i", "data-act": "zin", title: "Zvětšit", "aria-label": "Zvětšit", Ic { k: "zin" } }
                span { class: "tb-sep" }
                button { class: on(bt_on("msg"), "tb-t"), "data-act": "msgs", id: "tbMsgs", title: "Zprávy kontrol", Ic { k: "msgs" } span { "Zprávy" }
                    b { class: "{v.msg_badge_cls}", id: "msgBadge", hidden: v.msg_badge.is_empty(), "{v.msg_badge}" }
                }
                button { class: on(bt_on("list"), "tb-t"), "data-act": "list", title: "Tabulka spotřebičů", Ic { k: "list" } span { "Seznam" } }
                button { class: on(bt_on("bom"), "tb-t"), "data-act": "bom", title: "Kusovník projektu", Ic { k: "bom" } span { "Kusovník" } }
                button { class: on(ev_on, "tb-t tb-ev"), "data-act": "evalpane", title: "Vyhodnocení", Ic { k: "props" } span { "Vyhodnocení" } }
                span { class: "sp" }
                div { class: "rsearch",
                    svg { view_box: "0 0 16 16", circle { cx: "7", cy: "7", r: "4.5", class: "i-line" } path { d: "M10.5 10.5l3.5 3.5", class: "i-line" } }
                    input { id: "cmdSearch", r#type: "search", placeholder: "Hledat spotřebič", "aria-label": "Hledat spotřebič", value: "{a.cmd_search}" }
                }
                span { class: "rinfo", id: "dbInfo", "{v.db_info}" }
            }

            div { class: "main", id: "main",
                aside { class: "dock left", id: "left", hidden: !ui.nav,
                    section { class: "pane tpane",
                        div { class: "ph", span { id: "leftTitle", "{v.left_title}" } span { class: "phb", button { "data-act": "nav", title: "Skrýt levý panel", "✕" } } }
                        div { class: "pbody",
                            div { "data-v": "pg", class: "filt", hidden: !vis("pg"),
                                label { r#for: "fltKind", "Filtr:" }
                                select { id: "fltKind", value: "{a.flt_kind}",
                                    option { value: "", "- Neaktivováno -" }
                                    option { value: "ac", "Spotřebiče AC" }
                                    option { value: "dc", "Spotřebiče DC" }
                                    option { value: "pv", "Fotovoltaika" }
                                    option { value: "bad", "Nevyhovující" }
                                }
                                label { r#for: "fltVal", "Hodnota:" }
                                input { id: "fltVal", r#type: "search", value: "{a.flt_val}" }
                            }
                            div { "data-v": "pg", class: "tree", id: "tree", role: "tree", hidden: !vis("pg"), dangerous_inner_html: "{v.tree}" }
                            div { "data-v": "db", hidden: !vis("db"),
                                div { class: "pg-form",
                                    div { class: "pgc", "Filtr" }
                                    div { class: "pgr", label { r#for: "dbQ", "Hledat" } input { id: "dbQ", r#type: "search", placeholder: "kód, řada, proud…", value: "{a.dbf.q}" } }
                                    div { class: "pgr", label { r#for: "dbKind", "Skupina" }
                                        select { id: "dbKind", value: "{a.dbf.kind}",
                                            option { value: "mcb", "Jističe" }
                                            option { value: "rcd", "Chrániče / RCBO" }
                                            option { value: "fuse", "Pojistky gG" }
                                            option { value: "holder", "Pojistkové odpínače" }
                                            option { value: "cab", "Kabely" }
                                        }
                                    }
                                    div { class: "pgr", label { r#for: "dbMfr", "Výrobce" } select { id: "dbMfr", dangerous_inner_html: "{v.db_mfr}" } }
                                    div { class: "pgr", label { r#for: "dbPrice", "Ceny" }
                                        select { id: "dbPrice", value: "{a.dbf.p}", option { value: "", "Všechny" } option { value: "v", "Jen ověřené / zadané" } }
                                    }
                                }
                                p { class: "pnote", "Cenu lze zadat ručně tlačítkem ✎ (uloží se jako vaše cena)." }
                            }
                            div { "data-v": "upd", hidden: !vis("upd"),
                                div { class: "pg-form",
                                    div { class: "pgc", "Nastavení" }
                                    div { class: "pgr", label { r#for: "eurRate", "Kurz EUR/CZK" } input { id: "eurRate", r#type: "number", step: "0.01", min: "1", value: "{kj_core::util::js_num(a.store.eur_rate)}" } }
                                    div { class: "pgr", label { r#for: "dsMode", "Datasheety" }
                                        select { id: "dsMode", value: "{a.store.ds_mode}", option { value: "app", "V okně aplikace" } option { value: "ext", "Ve výchozím prohlížeči" } }
                                    }
                                }
                                p { class: "pnote", id: "storeInfo", "{a.store_info}" }
                            }
                        }
                    }
                    section { class: "pane ppane", "data-v": "pg", hidden: !vis("pg"),
                        div { class: "ph", span { "Komponenty" } span { class: "phb faint", "klepnout / přetáhnout" } }
                        div { class: "pbody", id: "palBody", dangerous_inner_html: "{v.pal}" }
                    }
                }

                section { class: "center",
                    div { class: "doctabs", id: "doctabs", dangerous_inner_html: "{v.doctabs}" }
                    div { class: "{ew_cls}", "data-v": "pg", hidden: !vis("pg"),
                        div { class: "editor", id: "editor",
                            div { class: "sheet", id: "sheet", style: "width:{v.sheet_w}px",
                                svg { id: "sch", role: "img", "aria-label": "Výkres – vícepólové schéma", view_box: "{v.view_box}", dangerous_inner_html: "{v.svg}" }
                            }
                            div { class: "empty-hint", id: "emptyHint", hidden: !v.empty_hint,
                                "Projekt je prázdný. Klepněte na komponentu v panelu " b { "Komponenty" } " vlevo, nebo ji přetáhněte do výkresu."
                            }
                        }
                        div { class: "splitter", id: "split", title: "Táhnutím změníte výšku" }
                        div { class: "bottom", id: "bottom", style: "height:{ui.bottom_h}px",
                            div { class: "btabs", id: "btabs", dangerous_inner_html: "{v.btabs}" }
                            div { class: "bbody", id: "bbody", dangerous_inner_html: "{v.bbody}" }
                        }
                    }
                    div { class: "docfull", "data-v": "db", hidden: !vis("db"),
                        div { class: "dtitle", "Správa výrobků " span { class: "tag", id: "dbCount", "{v.db_count}" } }
                        div { class: "scroll", table { class: "grid", thead { id: "dbHead", dangerous_inner_html: "{v.db_head}" } tbody { id: "dbBody", dangerous_inner_html: "{v.db_body}" } } }
                        p { class: "pnote", id: "dbNote", "{v.db_note}" }
                        p { class: "pnote", "Zdroje: OEZ – oficiální katalogové listy (Minia, Varius, OPVP); Schrack – e-shop výrobce; Siemens a Eaton – objednací klíč výrobce (ověřte v katalogu)." }
                    }
                    div { class: "docfull", "data-v": "upd", hidden: !vis("upd"),
                        div { class: "dtitle", "Aktualizace dat a ceníky" }
                        div { class: "upd",
                            fieldset { class: "gbox", legend { "Katalog OEZ online" }
                                p { "Stáhne aktuální oficiální katalogové listy OEZ Minia (PDF z oez.cz) a znovu z nich načte typová a objednací čísla jističů, DC jističů LTN-UC, chráničů a RCBO." }
                                button { class: "btn pri", id: "updOez", "data-act": "oez", disabled: a.busy_oez, "Aktualizovat katalog OEZ" }
                                p { class: "status-line", id: "updOezSt", "{a.upd_oez}" }
                            }
                            fieldset { class: "gbox", legend { "Ceny Schrack online" }
                                p { "Načte aktuální ceníkové ceny jističů Schrack BM6 přímo z e-shopu výrobce (schrack.com) a odkazy na jejich datasheety." }
                                button { class: "btn pri", id: "updSch", "data-act": "sch", disabled: a.busy_sch, "Aktualizovat ceny Schrack" }
                                p { class: "status-line", id: "updSchSt", "{a.upd_sch}" }
                            }
                            fieldset { class: "gbox full", legend { "Import ceníku (CSV)" }
                                p { "Ceník z velkoobchodu nebo portálu výrobce (např. OEZ Modrá planeta – CSV oddělené středníky). Ceny se spárují podle typového nebo objednacího čísla a přepíší odhady." }
                                button { class: "btn pri", id: "impOpen", "data-act": "impopen", "Vybrat soubor…" }
                                " "
                                button { class: "btn", id: "impClear", "data-act": "impclear", "Smazat importované ceny" }
                                div { id: "impMap", dangerous_inner_html: "{v.imp_map}" }
                                p { class: "status-line", id: "impSt", "{a.imp_st}" }
                            }
                        }
                    }
                }

                aside { class: "{right_cls}", id: "right",
                    section { class: "pane",
                        div { class: "ph", span { "Vlastnosti a vyhodnocení" } span { id: "verdict", dangerous_inner_html: "{v.verdict}" } }
                        div { class: "pbody", id: "evalBody", dangerous_inner_html: "{v.eval_body}" }
                    }
                }
            }

            footer { class: "status",
                span { id: "stXY", "X: 0,00 mm  Y: 0,00 mm" }
                span { id: "stMsg", "{a.status}" }
                span { class: "sp" }
                span { id: "stInfo", "{v.st_info}" }
                span { "Rastr 5 mm" }
                span { id: "stZoom", "{v.st_zoom}" }
            }
        }

        div { class: "modal dialog-overlay", id: "dlg", hidden: !dlg, role: "dialog", "aria-modal": "true", "aria-labelledby": "dlgTitle",
            div { class: "win dialog properties-dialog",
                div { class: "dialog-title",
                    span { class: "dialog-title-text", id: "dlgTitle", "{v.dlg_title}" }
                    button { class: "dialog-close", "data-dlg": "cancel", "aria-label": "Zavřít", title: "Zavřít",
                        svg { view_box: "0 0 24 24", "aria-hidden": "true", path { d: "M18 6 6 18M6 6l12 12" } }
                    }
                }
                div { class: "dialog-body",
                    div { class: "tabs", id: "dlgTabs", role: "tablist", dangerous_inner_html: "{v.dlg_tabs}" }
                    div { class: "tab-panel", id: "dlgPanel",
                        div { class: "field-grid", id: "dlgHead", hidden: !v.dlg_props, dangerous_inner_html: "{v.dlg_head}" }
                        fieldset { class: "fieldset function-property-table", id: "dlgProps", hidden: !v.dlg_props,
                            legend { "Vlastnosti" }
                            div { class: "info-table-tools",
                                label { class: "property-category-label", r#for: "dlgCat", "Kategorie:" }
                                select { id: "dlgCat", "aria-label": "Kategorie vlastností", dangerous_inner_html: "{v.dlg_cat}" }
                            }
                            div { class: "property-table", id: "dlgBody", role: "table", dangerous_inner_html: "{v.dlg_body}" }
                        }
                        div { class: "dlg-extra", id: "dlgExtra", hidden: v.dlg_props, dangerous_inner_html: "{v.dlg_extra}" }
                    }
                }
                div { class: "dialog-footer",
                    div { class: "dialog-footer-start", span { class: "faint", id: "dlgInfo", "{v.dlg_info}" } }
                    button { class: "button button-primary", "data-dlg": "ok", "OK" }
                    button { class: "button", "data-dlg": "cancel", "Storno" }
                    button { class: "button", "data-dlg": "apply", "Převzít" }
                }
            }
        }

        div { id: "printArea", "aria-hidden": "true", dangerous_inner_html: "{a.print_html}" }
    }
}

/// Automatický test v reálném okně: spustí skript ze souboru, výsledek zapíše do KJ_SELFTEST_OUT a ukončí aplikaci.
fn selftest(path: String) {
    let js = std::fs::read_to_string(&path).unwrap_or_default();
    spawn(async move {
        let r = document::eval(&js).await;
        let out = std::env::var("KJ_SELFTEST_OUT").unwrap_or_else(|_| "selftest-out.json".into());
        let txt = match r {
            Ok(v) => serde_json::to_string_pretty(&v).unwrap_or_default(),
            Err(e) => format!("{{\"error\": \"{e:?}\"}}"),
        };
        let _ = std::fs::write(out, txt);
        std::process::exit(0);
    });
}
