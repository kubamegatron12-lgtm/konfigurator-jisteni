//! Platformní služby: uživatelské úložiště, soubory, online katalogy výrobců a tisk do PDF.

use kj_core::data::{Dev, OezData, Price, Store};
use kj_core::oez::{self, SERIES};
use std::path::PathBuf;
use std::time::Duration;

/// Název složky profilu (shodný s verzí 1.6 pro Electron, aby se převzala data uživatele).
pub const PRODUCT: &str = "Konfigurátor jištění a kabeláže";

/// Soubor úložiště `db-user.json` v profilu aplikace (%APPDATA%).
pub fn store_file() -> PathBuf {
    if let Ok(p) = std::env::var("KJ_STORE") {
        return PathBuf::from(p);
    }
    dirs::config_dir().unwrap_or_else(|| PathBuf::from(".")).join(PRODUCT).join("db-user.json")
}
/// Složka dat WebView2 (mezipaměť prohlížeče) – v %LOCALAPPDATA%, ne vedle programu.
pub fn webview_dir() -> PathBuf {
    dirs::data_local_dir().unwrap_or_else(std::env::temp_dir).join("KonfiguratorJisteni").join("WebView2")
}
pub fn load_store() -> Store {
    match std::fs::read_to_string(store_file()) {
        Ok(s) => Store::from_json(&s),
        Err(_) => Store::default(),
    }
}
pub fn save_store(st: &Store) -> std::io::Result<()> {
    let f = store_file();
    if let Some(d) = f.parent() {
        std::fs::create_dir_all(d)?;
    }
    let tmp = f.with_extension("json.tmp");
    std::fs::write(&tmp, serde_json::to_string(st).unwrap_or_default())?;
    std::fs::rename(&tmp, &f)
}

// ---------------------------------------------------------------- soubory

/// Dialog Uložit jako; vrací cestu, nebo None při zrušení.
pub async fn save_file(name: &str, text: &str, kind: &str) -> Result<Option<String>, String> {
    let kjz = name.to_lowercase().ends_with(".kjz");
    let d = rfd::AsyncFileDialog::new().set_file_name(name);
    let d = if kind == "json" {
        if kjz {
            d.add_filter("Zakázka konfigurátoru", &["kjz"])
        } else {
            d.add_filter("Projekt konfigurátoru", &["kjp", "json"])
        }
    } else if kind == "pdf" {
        d.add_filter("PDF", &["pdf"])
    } else {
        d.add_filter("CSV", &["csv"])
    };
    let Some(h) = d.save_file().await else { return Ok(None) };
    let path = h.path().to_path_buf();
    if kind != "pdf" {
        let body = if kind == "json" { text.to_string() } else { format!("\u{feff}{text}") };
        std::fs::write(&path, body).map_err(|e| e.to_string())?;
    }
    Ok(Some(path.display().to_string()))
}

/// Dialog Otevřít; vrací (název, text).
pub async fn open_file(json: bool) -> Result<Option<(String, String)>, String> {
    let d = rfd::AsyncFileDialog::new();
    let d = if json { d.add_filter("Zakázka nebo projekt konfigurátoru", &["kjz", "kjp", "json"]) } else { d.add_filter("Ceník CSV", &["csv", "txt"]) };
    let Some(h) = d.pick_file().await else { return Ok(None) };
    let bytes = std::fs::read(h.path()).map_err(|e| e.to_string())?;
    Ok(Some((h.file_name(), kj_core::io::decode_text(&bytes))))
}

/// Potvrzovací dotaz (Ano/Ne).
pub async fn confirm(text: &str) -> bool {
    let r = rfd::AsyncMessageDialog::new().set_title(PRODUCT).set_description(text).set_level(rfd::MessageLevel::Warning).set_buttons(rfd::MessageButtons::OkCancel).show().await;
    matches!(r, rfd::MessageDialogResult::Ok | rfd::MessageDialogResult::Yes)
}

// ---------------------------------------------------------------- online

fn agent() -> ureq::Agent {
    let tls = ureq::tls::TlsConfig::builder().root_certs(ureq::tls::RootCerts::PlatformVerifier).build();
    ureq::Agent::config_builder().timeout_global(Some(Duration::from_secs(90))).tls_config(tls).proxy(ureq::Proxy::try_from_env()).build().into()
}

/// HTTP GET jen na povolené weby výrobců; při chybě spojení (ne HTTP stavu) až 2 opakování.
pub fn get(url: &str) -> Result<Vec<u8>, String> {
    if !oez::allowed(url) {
        return Err(format!("Nepovolený server: {url}"));
    }
    let ag = agent();
    let mut last = String::new();
    for pokus in 0..3 {
        if pokus > 0 {
            std::thread::sleep(Duration::from_millis(800 * pokus));
        }
        let r = ag.get(url).header("User-Agent", oez::UA).header("Accept-Language", "cs-CZ,cs;q=0.9,en;q=0.8").call();
        match r {
            Ok(mut r) => match r.body_mut().with_config().limit(64 * 1024 * 1024).read_to_vec() {
                Ok(b) => return Ok(b),
                Err(e) => last = e.to_string(),
            },
            Err(ureq::Error::StatusCode(c)) => return Err(format!("HTTP {c} – {url}")),
            Err(e) => last = e.to_string(),
        }
    }
    Err(last)
}
pub fn get_text(url: &str) -> Result<String, String> {
    get(url).map(|b| String::from_utf8_lossy(&b).into_owned())
}

/// Text PDF (všechny stránky).
pub fn pdf_text(bytes: &[u8]) -> Result<String, String> {
    QUIET_PANIC.with(|q| q.set(true));
    let r = std::panic::catch_unwind(|| pdf_extract::extract_text_from_mem(bytes));
    QUIET_PANIC.with(|q| q.set(false));
    r.map_err(|_| "PDF nelze přečíst".to_string())?.map_err(|e| e.to_string())
}

thread_local! {
    /// Panika je očekávaná a zachycená (`catch_unwind`) – nezobrazovat chybové okno.
    pub static QUIET_PANIC: std::cell::Cell<bool> = const { std::cell::Cell::new(false) };
}

/// Aktualizace katalogu OEZ z oficiálních PDF; `progress` hlásí průběh.
pub fn refresh_oez(progress: &dyn Fn(String)) -> OezData {
    let date = chrono::Utc::now().format("%Y-%m-%dT%H:%M:%S%.3fZ").to_string();
    let mut res = Vec::new();
    for s in SERIES.iter() {
        progress(format!("Stahuji katalog OEZ {}…", s.ser));
        let r = get(s.url).and_then(|buf| {
            progress(format!("Zpracovávám katalog OEZ {} ({} MB)…", s.ser, kj_core::util::to_fixed(buf.len() as f64 / 1e6, 1)));
            pdf_text(&buf)
        });
        res.push((s, r));
    }
    oez::merge(res, date)
}

/// Aktuální ceníková cena jističe Schrack z e-shopu výrobce.
pub fn schrack_item(it: &Dev) -> Result<Price, String> {
    let url = oez::schrack_url(it);
    let html = get_text(&url)?;
    let date = chrono::Local::now().format("%Y-%m-%d").to_string();
    oez::schrack_price(&html, it, &url, &date)
}
/// Odkazy na datasheety ve stránce produktu Schrack.
pub fn schrack_datasheets(url: &str) -> Result<Vec<String>, String> {
    Ok(oez::schrack_datasheets(&get_text(url)?))
}

/// Otevřít odkaz ve výchozím prohlížeči.
pub fn open_external(url: &str) {
    if url.starts_with("http://") || url.starts_with("https://") {
        let _ = webbrowser::open(url);
    }
}

// ---------------------------------------------------------------- tisk do PDF (WebView2)

/// Uloží aktuální stránku (tisková sestava – CSS @media print) do PDF.
#[cfg(windows)]
pub fn print_to_pdf(path: &str, done: Box<dyn FnOnce(Result<(), String>)>) {
    use dioxus::desktop::wry::WebViewExtWindows;
    use webview2_com::Microsoft::Web::WebView2::Win32::ICoreWebView2_7;
    use webview2_com::PrintToPdfCompletedHandler;
    use windows::core::{Interface, HSTRING};
    let ctx = dioxus::desktop::window();
    let r: windows::core::Result<()> = (|| unsafe {
        let core = ctx.webview.controller().CoreWebView2()?;
        let core7: ICoreWebView2_7 = core.cast()?;
        let mut done = Some(done);
        let h = PrintToPdfCompletedHandler::create(Box::new(move |hr, ok| {
            if let Some(d) = done.take() {
                d(match hr {
                    Ok(()) if ok => Ok(()),
                    Ok(()) => Err("tisk do PDF se nezdařil".into()),
                    Err(e) => Err(e.message().to_string()),
                });
            }
            Ok(())
        }));
        core7.PrintToPdf(&HSTRING::from(path), None, &h)
    })();
    if let Err(e) = r {
        eprintln!("PrintToPdf: {e}");
    }
}
#[cfg(not(windows))]
pub fn print_to_pdf(_path: &str, done: Box<dyn FnOnce(Result<(), String>)>) {
    done(Err("tisk do PDF je dostupný jen ve Windows – použijte Tisk a tiskárnu PDF".into()));
}
