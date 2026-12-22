//! Floating award evaluation over a local, operator-authorized recording (P32.01).
//!
//! Usage: award_scan RECORDING_DIR X Y WIDTH HEIGHT GLYPH_HEIGHT R G B TOLERANCE
//! Prints one row per frame: line boxes in frame pixels and, for complete lines, the
//! PP-OCRv6 Medium reading of the digit box. Frames stay local; nothing is written.
use analyzer_core::{
    award::{TextColor, find_lines},
    frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
    ocr::region::{Settings, analyze},
};
use analyzer_ppocr::{Device, Medium};
use std::{env, fs, path::PathBuf, time::Instant};
/// Decodes the BMP V4 written by analyzer-capture (32-bit BGRA bitfields), either row order.
fn read_bmp(bytes: &[u8]) -> (u32, u32, Vec<u8>) {
    let u32_at = |o: usize| u32::from_le_bytes(bytes[o..o + 4].try_into().unwrap());
    let i32_at = |o: usize| i32::from_le_bytes(bytes[o..o + 4].try_into().unwrap());
    assert!(bytes.len() > 122 && &bytes[..2] == b"BM", "not a BMP");
    let offset = u32_at(10) as usize;
    assert!(u32_at(14) >= 108, "expected BMP V4 header");
    let (width, height) = (i32_at(18), i32_at(22));
    assert!(width > 0 && height != 0, "bad dimensions");
    assert_eq!(
        u16::from_le_bytes([bytes[28], bytes[29]]),
        32,
        "expected 32-bit pixels"
    );
    assert_eq!(u32_at(30), 3, "expected BI_BITFIELDS");
    assert_eq!(
        [u32_at(54), u32_at(58), u32_at(62)],
        [0x00ff_0000, 0x0000_ff00, 0x0000_00ff],
        "expected BGRA masks"
    );
    let (w, h) = (width as usize, height.unsigned_abs() as usize);
    let stride = w * 4;
    let data = &bytes[offset..offset + stride * h];
    let pixels = if height < 0 {
        data.to_vec()
    } else {
        data.chunks_exact(stride).rev().flatten().copied().collect()
    };
    (w as u32, h as u32, pixels)
}

fn main() {
    let a: Vec<String> = env::args().skip(1).collect();
    assert_eq!(a.len(), 10, "usage: award_scan DIR X Y W H GLYPH R G B TOL");
    let n = |i: usize| a[i].parse::<u32>().expect("integer argument");
    let dir = PathBuf::from(&a[0]);
    let (rx, ry, rw, rh, glyph) = (n(1), n(2), n(3), n(4), n(5));
    let color = TextColor {
        rgb: [n(6) as u8, n(7) as u8, n(8) as u8],
        tolerance: n(9) as u8,
    };
    let manifest = fs::read_to_string(dir.join("replay.tsv")).expect("replay.tsv");
    let root = PathBuf::from(env::var_os("ANALYZER_OCR_MODELS").expect("set ANALYZER_OCR_MODELS"));
    let mut provider = Medium::open(&root, Device::DirectMlWithCpuFallback).expect("open Medium");
    for line in manifest.lines().skip(1) {
        let c: Vec<&str> = line.split('\t').collect();
        let (frame, ns, file): (u64, u64, &str) =
            (c[0].parse().unwrap(), c[1].parse().unwrap(), c[2]);
        let (width, height, pixels) = read_bmp(&fs::read(dir.join(file)).expect("read frame"));
        let stride = width * 4;
        let offset = (ry * stride + rx * 4) as usize;
        let start = Instant::now();
        let lines =
            find_lines(&pixels[offset..], rw, rh, stride, color, glyph).expect("find_lines");
        let find_us = start.elapsed().as_micros();
        let desc = FrameDescriptor {
            frame_id: frame,
            monotonic_ns: ns,
            width,
            height,
            stride_bytes: stride,
            format: PIXEL_FORMAT_BGRA8,
        };
        let mut row = format!("{frame}\t{ns}\tfind={find_us}us\tlines={}", lines.len());
        for l in &lines {
            row += &format!(
                "\t[{},{} {}x{} complete={}",
                l.line.x + rx,
                l.line.y + ry,
                l.line.width,
                l.line.height,
                l.complete
            );
            if l.complete == 1 {
                let region = Region {
                    x: (l.digits.x + rx) as i32,
                    y: (l.digits.y + ry) as i32,
                    width: l.digits.width as i32,
                    height: l.digits.height as i32,
                };
                let t = Instant::now();
                let analysis = analyze(
                    &mut provider,
                    &desc,
                    &pixels,
                    region,
                    Settings {
                        keep_text: true,
                        ..Default::default()
                    },
                )
                .expect("ocr");
                let text = analysis
                    .rows
                    .into_iter()
                    .flatten()
                    .filter_map(|f| f.text)
                    .collect::<Vec<_>>()
                    .join(" ");
                row += &format!(
                    " digits={} ocr='{}' {}us",
                    l.digit_count,
                    text,
                    t.elapsed().as_micros()
                );
            }
            row += "]";
        }
        println!("{row}");
    }
}
