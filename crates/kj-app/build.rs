fn main() {
    // ikona a údaje o programu v .exe (Windows)
    if std::env::var("CARGO_CFG_TARGET_OS").as_deref() == Ok("windows") {
        let mut r = winresource::WindowsResource::new();
        r.set_icon("assets/icon.ico");
        r.set("ProductName", "Konfigurátor jištění a kabeláže");
        r.set("FileDescription", "Konfigurátor jištění a kabeláže");
        r.set("CompanyName", "Konfigurátor");
        r.set("LegalCopyright", "© Konfigurátor");
        r.set_language(0x0405);
        if let Err(e) = r.compile() {
            println!("cargo:warning=ikonu nelze vložit: {e}");
        }
    }
    println!("cargo:rerun-if-changed=assets/icon.ico");
}
