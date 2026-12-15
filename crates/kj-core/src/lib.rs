//! Jádro Konfigurátoru jištění a kabeláže: výpočty podle ČSN/IEC, databáze přístrojů,
//! model zakázky, vyhodnocení, kusovník a vícepólové schéma (SVG).

pub mod data;
pub mod draw;
pub mod engine;
pub mod eval;
pub mod io;
pub mod model;
pub mod oez;
pub mod prj;
pub mod summary;
pub mod util;

/// Verze aplikace.
pub const APP_VER: &str = env!("CARGO_PKG_VERSION");
