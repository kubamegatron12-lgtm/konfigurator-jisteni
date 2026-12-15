//! Pomocné funkce: formátování čísel podle české lokalizace, převod čísel na text jako v JavaScriptu
//! (kvůli shodě textů a výkresu s verzí 1.6), české řazení a escapování HTML.

use std::cmp::Ordering;
use std::sync::OnceLock;

/// Nezlomitelná mezera (oddělovač tisíců a mezera před „Kč“).
pub const NBSP: char = '\u{a0}';

/// Převod čísla na text stejně jako `String(number)` v JavaScriptu.
pub fn js_num(v: f64) -> String {
    if v.is_nan() {
        return "NaN".into();
    }
    if v.is_infinite() {
        return if v > 0.0 { "Infinity".into() } else { "-Infinity".into() };
    }
    if v == 0.0 {
        return "0".into();
    }
    let a = v.abs();
    if !(1e-6..1e21).contains(&a) {
        // exponenciální tvar: JS píše „1e+21“ a „1.5e-7“
        let s = format!("{:e}", v);
        if let Some((m, e)) = s.split_once('e') {
            return if e.starts_with('-') { format!("{m}e{e}") } else { format!("{m}e+{e}") };
        }
        return s;
    }
    format!("{}", v)
}

/// `Math.round` z JavaScriptu (polovina se zaokrouhluje nahoru, i u záporných čísel).
pub fn js_round(x: f64) -> f64 {
    if !x.is_finite() {
        return x;
    }
    let f = x.floor();
    if x - f >= 0.5 {
        f + 1.0
    } else {
        f
    }
}

/// Zaokrouhlení na setiny (pomocná funkce výkresu).
pub fn r2(v: f64) -> f64 {
    js_round(v * 100.0) / 100.0
}

/// Desetinný rozklad nezáporného čísla: číslice a pozice desetinné čárky (počet číslic před ní).
fn decimal_digits(s: &str) -> (Vec<u8>, i32) {
    // s je ve tvaru „123.456“ nebo „1.23e-5“ / „1.23e5“ (bez znaménka)
    let (mant, exp) = match s.split_once(['e', 'E']) {
        Some((m, e)) => (m, e.parse::<i32>().unwrap_or(0)),
        None => (s, 0),
    };
    let (ip, fp) = mant.split_once('.').unwrap_or((mant, ""));
    let mut digits: Vec<u8> = ip.bytes().chain(fp.bytes()).map(|b| b - b'0').collect();
    let mut point = ip.len() as i32 + exp;
    // odstranit úvodní nuly
    while digits.len() > 1 && digits[0] == 0 {
        digits.remove(0);
        point -= 1;
    }
    (digits, point)
}

/// Zaokrouhlí desetinný rozklad na `d` desetinných míst (polovina od nuly) a vrátí (celá část, desetinná část).
fn round_digits(digits: &[u8], point: i32, d: usize) -> (String, String) {
    // čísla menší než 1: doplnit nuly za desetinnou čárkou, aby číslice odpovídaly řádům
    let mut padded: Vec<u8>;
    let (digits, point) = if point < 0 {
        padded = vec![0; (-point) as usize];
        padded.extend_from_slice(digits);
        (&padded[..], 0)
    } else {
        (digits, point)
    };
    // pozice poslední ponechané číslice = point + d
    let keep = point + d as i32;
    let mut kept: Vec<u8> = Vec::new();
    if keep > 0 {
        for i in 0..keep as usize {
            kept.push(*digits.get(i).unwrap_or(&0));
        }
    }
    let next = if keep >= 0 { digits.get(keep as usize).copied().unwrap_or(0) } else { 0 };
    let mut round_up = next >= 5;
    if keep < 0 {
        round_up = false;
    }
    // počet číslic celé části v `kept`
    let mut int_len = point.max(0) as usize;
    if keep <= 0 {
        kept.clear();
        int_len = 0;
    }
    if round_up {
        let mut i = kept.len();
        loop {
            if i == 0 {
                kept.insert(0, 1);
                int_len += 1;
                break;
            }
            i -= 1;
            if kept[i] == 9 {
                kept[i] = 0;
            } else {
                kept[i] += 1;
                break;
            }
        }
    }
    // doplnit na celou + desetinnou část
    let total = int_len + d;
    while kept.len() < total {
        kept.push(0);
    }
    let int_part: String = if int_len == 0 { "0".into() } else { kept[..int_len].iter().map(|c| (b'0' + c) as char).collect() };
    let frac: String = kept[int_len..int_len + d].iter().map(|c| (b'0' + c) as char).collect();
    // odstranit nadbytečné úvodní nuly celé části
    let int_part = {
        let t = int_part.trim_start_matches('0');
        if t.is_empty() {
            "0".to_string()
        } else {
            t.to_string()
        }
    };
    (int_part, frac)
}

fn group_thousands(int_part: &str) -> String {
    let b = int_part.as_bytes();
    let mut out = String::new();
    for (i, c) in b.iter().enumerate() {
        if i > 0 && (b.len() - i) % 3 == 0 {
            out.push(NBSP);
        }
        out.push(*c as char);
    }
    out
}

/// Formátování jako `Intl.NumberFormat('cs-CZ', {min/maxFractionDigits: d})`: zaokrouhlení nejkratšího
/// desetinného zápisu čísla polovinou od nuly, oddělovač tisíců nezlomitelná mezera, desetinná čárka.
pub fn intl(v: f64, d: usize) -> String {
    if v.is_nan() {
        return "NaN".into();
    }
    if v.is_infinite() {
        return if v > 0.0 { "∞".into() } else { "-∞".into() };
    }
    let neg = v.is_sign_negative();
    let a = v.abs();
    let s = if a == 0.0 { "0".to_string() } else { format!("{:e}", a) };
    let (digits, point) = decimal_digits(&s);
    let (ip, fp) = round_digits(&digits, point, d);
    let mut out = String::new();
    if neg {
        out.push('-');
    }
    out.push_str(&group_thousands(&ip));
    if d > 0 {
        out.push(',');
        out.push_str(&fp);
    }
    out
}

/// `fmt(v, d)` z verze 1.6: prázdná hodnota nebo NaN = „—“.
pub fn fmt(v: f64, d: usize) -> String {
    if v.is_nan() {
        "—".into()
    } else {
        intl(v, d)
    }
}

/// `fmt` pro volitelnou hodnotu.
pub fn fmto(v: Option<f64>, d: usize) -> String {
    match v {
        Some(x) => fmt(x, d),
        None => "—".into(),
    }
}

/// Cena v Kč bez desetinných míst (`Intl` měna CZK).
pub fn czk(v: Option<f64>) -> String {
    match v {
        None => "—".into(),
        Some(x) => format!("{}{}Kč", intl(x, 0), NBSP),
    }
}

/// Průřez nebo číslo s desetinnou čárkou (`String(s).replace('.', ',')`).
pub fn sz(v: f64) -> String {
    js_num(v).replacen('.', ",", 1)
}

/// Textová hodnota s desetinnou čárkou (pro hodnoty uložené jako text).
pub fn sz_str(s: &str) -> String {
    s.replacen('.', ",", 1)
}

/// `Number.prototype.toFixed(d)` z JavaScriptu (přesná hodnota čísla, polovina nahoru).
pub fn to_fixed(v: f64, d: usize) -> String {
    if !v.is_finite() || v.abs() >= 1e21 {
        return js_num(v);
    }
    let neg = v < 0.0;
    let a = v.abs();
    // přesný desetinný zápis čísla (dvojitá přesnost má konečný desetinný rozvoj)
    let s = format!("{:.1100}", a);
    let s = s.trim_end_matches('0');
    let (digits, point) = decimal_digits(if s.ends_with('.') { &s[..s.len() - 1] } else { s });
    let (ip, fp) = round_digits(&digits, point, d);
    let mut out = String::new();
    if neg && (ip != "0" || fp.bytes().any(|c| c != b'0')) {
        out.push('-');
    } else if neg {
        out.push('-');
    }
    out.push_str(&ip);
    if d > 0 {
        out.push('.');
        out.push_str(&fp);
    }
    out
}

/// Escapování textu pro HTML/SVG.
pub fn esc(s: &str) -> String {
    let mut o = String::with_capacity(s.len());
    for c in s.chars() {
        match c {
            '&' => o.push_str("&amp;"),
            '<' => o.push_str("&lt;"),
            '>' => o.push_str("&gt;"),
            '"' => o.push_str("&quot;"),
            '\'' => o.push_str("&#39;"),
            _ => o.push(c),
        }
    }
    o
}

static COLLATOR: OnceLock<icu_collator::CollatorBorrowed<'static>> = OnceLock::new();

/// Porovnání řetězců podle českých pravidel řazení (`localeCompare` s lokalizací cs).
pub fn cmp_cs(a: &str, b: &str) -> Ordering {
    let c = COLLATOR.get_or_init(|| {
        let loc: icu_locale_core::Locale = "cs".parse().expect("locale");
        icu_collator::Collator::try_new(loc.into(), icu_collator::options::CollatorOptions::default()).expect("collator")
    });
    c.compare(a, b)
}

/// Číselné porovnání `a - b` (pro řazení), NaN se bere jako rovnost.
pub fn cmp_f(a: f64, b: f64) -> Ordering {
    a.partial_cmp(&b).unwrap_or(Ordering::Equal)
}

/// Pravdivost čísla v JS (0 a NaN jsou nepravda).
pub fn truthy(v: f64) -> bool {
    v != 0.0 && !v.is_nan()
}

/// Dnešní datum ve tvaru JJJJ-MM-DD (UTC není potřeba přesně – stačí místní datum, které dodá aplikace).
pub fn iso_date(y: i32, m: u32, d: u32) -> String {
    format!("{y:04}-{m:02}-{d:02}")
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn intl_matches_js() {
        assert_eq!(intl(0.0, 2), "0,00");
        assert_eq!(intl(-0.0, 2), "-0,00");
        assert_eq!(intl(0.5, 0), "1");
        assert_eq!(intl(1.005, 2), "1,01");
        assert_eq!(intl(2.675, 2), "2,68");
        assert_eq!(intl(1234.5, 2), "1\u{a0}234,50");
        assert_eq!(intl(12345.678, 1), "12\u{a0}345,7");
        assert_eq!(intl(-3.14159, 2), "-3,14");
        assert_eq!(intl(1e6, 0), "1\u{a0}000\u{a0}000");
        assert_eq!(intl(-0.001, 2), "-0,00");
        assert_eq!(intl(0.045, 2), "0,05");
        assert_eq!(intl(999.995, 2), "1\u{a0}000,00");
        assert_eq!(intl(1e-7, 2), "0,00");
        assert_eq!(czk(Some(1234.5)), "1\u{a0}235\u{a0}Kč");
    }
    #[test]
    fn js_number_strings() {
        assert_eq!(js_num(0.1 + 0.2), "0.30000000000000004");
        assert_eq!(js_num(80.0), "80");
        assert_eq!(js_num(-0.0), "0");
        assert_eq!(js_num(1e21), "1e+21");
        assert_eq!(js_num(1.5e-7), "1.5e-7");
        assert_eq!(js_num(123.456), "123.456");
        assert_eq!(js_round(0.49999999999999994), 0.0);
        assert_eq!(js_round(-2.5), -2.0);
    }
    #[test]
    fn to_fixed_matches_js() {
        assert_eq!(to_fixed(1.005, 2), "1.00");
        assert_eq!(to_fixed(0.125, 2), "0.13");
        assert_eq!(to_fixed(2.5, 0), "3");
        assert_eq!(to_fixed(1234.5678, 2), "1234.57");
        assert_eq!(to_fixed(0.0, 2), "0.00");
    }
    #[test]
    fn czech_collation() {
        assert_eq!(cmp_cs("Chránič", "Hrnec"), Ordering::Greater);
        assert_eq!(cmp_cs("Čep", "Dub"), Ordering::Less);
        assert_eq!(cmp_cs("Cena", "Čep"), Ordering::Less);
    }
}

#[cfg(test)]
mod tests_small {
    use super::*;
    #[test]
    fn small_numbers() {
        assert_eq!(intl(0.07, 2), "0,07");
        assert_eq!(intl(0.0699, 2), "0,07");
        assert_eq!(intl(0.004, 2), "0,00");
        assert_eq!(intl(0.005, 2), "0,01");
        assert_eq!(to_fixed(0.07, 2), "0.07");
        assert_eq!(to_fixed(0.005, 2), "0.01");
        assert_eq!(intl(1234.5, 0), "1\u{a0}235");
    }
}
