//! Out-of-process OCR preview (docs/OCR.md, "Preview service"). Opens PP-OCRv6 Medium from
//! ANALYZER_OCR_MODELS (DirectML requested, CPU recovery), writes one ready line, then answers
//! one JSON request per stdin line until EOF. A startup failure writes one JSON error line and
//! exits 1. Nothing is logged, recorded or downloaded.
use analyzer_core::ocr::service::{handle_line, ready_line};
use std::io::{self, BufRead, Write};
use std::path::PathBuf;

fn main() {
    let mut out = io::stdout().lock();
    let Some(root) = std::env::var_os("ANALYZER_OCR_MODELS").filter(|p| !p.is_empty()) else {
        let _ = writeln!(
            out,
            r#"{{"ready":false,"error":"set ANALYZER_OCR_MODELS"}}"#
        );
        std::process::exit(1);
    };
    let mut selection = match analyzer_ppocr::open_preferred(&PathBuf::from(root), None) {
        Ok(s) => s,
        Err(e) => {
            let _ = writeln!(
                out,
                "{}",
                serde_json::json!({"ready": false, "error": format!("{e:?}")})
            );
            std::process::exit(1);
        }
    };
    let fallback = selection.fallback_reason.map(|r| format!("{r:?}"));
    if writeln!(
        out,
        "{}",
        ready_line(selection.provider.as_ref(), fallback.as_deref())
    )
    .is_err()
        || out.flush().is_err()
    {
        return;
    }
    for line in io::stdin().lock().lines() {
        let Ok(line) = line else { break };
        if line.trim().is_empty() {
            continue;
        }
        let response = handle_line(selection.provider.as_mut(), &line);
        if writeln!(out, "{response}").is_err() || out.flush().is_err() {
            break;
        }
    }
}
