//! Local synthetic development benchmark. No input from live windows or private recordings.
use ab_glyph::{Font, FontArc, ScaleFont, point};
use analyzer_core::{
    frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
    ocr::{
        Provider,
        region::{Number, Settings, analyze},
    },
};
use analyzer_ppocr::{Device, Medium, cache, open_preferred};
use analyzer_windows_ocr::WindowsOcr;
use std::time::Instant;
use std::{env, path::PathBuf};

const WIDTH: usize = 320;
const HEIGHT: usize = 96;
fn render(font: &FontArc, text: &str, size: f32, dark: bool) -> Vec<u8> {
    let (base, ink) = if dark { (28., 218.) } else { (255., 0.) };
    let mut image = vec![base as u8; WIDTH * HEIGHT * 4];
    let scaled = font.as_scaled(size);
    let mut x = 15.;
    for ch in text.chars() {
        let mut glyph = scaled.scaled_glyph(ch);
        glyph.position = point(x, 48. + size * 0.32);
        x += scaled.h_advance(glyph.id);
        if let Some(g) = font.outline_glyph(glyph) {
            let start = g.px_bounds().min;
            g.draw(|x, y, coverage| {
                let offset =
                    ((start.y as usize + y as usize) * WIDTH + start.x as usize + x as usize) * 4;
                image[offset..offset + 3].fill((base + (ink - base) * coverage).round() as u8);
            });
        }
    }
    assert!(x < WIDTH as f32);
    for pixel in image.as_chunks_mut::<4>().0 {
        pixel[3] = 255;
    }
    image
}

fn digits(block: bool) -> Vec<u8> {
    let mut pixels = vec![255; WIDTH * HEIGHT * 4];
    let glyphs = [
        [14, 17, 1, 2, 4, 8, 31],
        [14, 17, 17, 14, 17, 17, 14],
        [31, 1, 2, 4, 8, 8, 8],
        [30, 1, 1, 14, 1, 1, 30],
        if block {
            [14, 17, 17, 15, 1, 1, 14]
        } else {
            [14, 17, 17, 15, 1, 2, 12]
        },
    ];
    for (i, glyph) in glyphs.iter().enumerate() {
        for y in 0..49 {
            for x in 0..35 {
                if glyph[y / 7] & (16 >> (x / 7)) != 0 {
                    let pos = ((24 + y) * WIDTH + 24 + i * 43 + x) * 4;
                    pixels[pos..pos + 3].fill(0);
                }
            }
        }
    }
    pixels
}

fn recognize(
    p: &mut dyn Provider,
    pixels: &[u8],
    region: Region,
    enhance: bool,
) -> (String, Option<Number>) {
    let f = FrameDescriptor {
        frame_id: 1,
        monotonic_ns: 1,
        width: WIDTH as u32,
        height: HEIGHT as u32,
        stride_bytes: (WIDTH * 4) as u32,
        format: PIXEL_FORMAT_BGRA8,
    };
    let language = p.language().to_owned();
    let settings = Settings {
        keep_text: true, // Only synthetic benchmark labels are compared verbatim.
        language: Some(&language),
        scale: if enhance { 2 } else { 1 },
        levels: if enhance { (28, 218) } else { (0, 255) },
        ..Default::default()
    };
    let r = analyze(p, &f, pixels, region, settings).expect("engine failed");
    let number = r.single_number();
    let text = r
        .rows
        .into_iter()
        .flatten()
        .map(|l| l.text.unwrap())
        .collect::<Vec<_>>()
        .join(" ");
    (text, number)
}
fn main() {
    let Some(path) = env::var_os("ANALYZER_OCR_MODELS").filter(|p| !p.is_empty()) else {
        eprintln!("Set ANALYZER_OCR_MODELS to a local model directory. No files downloaded.");
        std::process::exit(2);
    };
    let root = PathBuf::from(path);
    if env::args().any(|a| a == "--check-cache") {
        let checks = cache::inspect(&root);
        println!("manifest={}", cache::VERSION);
        for ((name, size, hash), result) in cache::FILES.iter().zip(checks.iter()) {
            println!("{name} bytes={size} expected_sha256={hash} status={result:?}");
        }
        if checks.iter().any(Result::is_err) {
            std::process::exit(1);
        }
        return;
    }
    let mut device = None;
    for flag in env::args().skip(1) {
        match flag.as_str() {
            "--cpu" if device.is_none() => device = Some(Device::Cpu),
            "--directml" if device.is_none() => device = Some(Device::DirectMlWithCpuFallback),
            "--holdout" | "--enhance" => (),
            _ => {
                eprintln!("expected [--cpu | --directml] [--holdout] [--enhance] or --check-cache");
                std::process::exit(2);
            }
        }
    }
    let fonts = PathBuf::from(env::var_os("WINDIR").unwrap()).join("Fonts");
    let mut win = device.is_none().then(|| WindowsOcr::open("en-US").unwrap());
    let start = Instant::now();
    let mut pp: Box<dyn Provider> = match device {
        Some(selected) => {
            Box::new(Medium::open(&root, selected).expect("benchmark provider unavailable"))
        }
        None => open_preferred(&root, None).unwrap().provider,
    };
    let open_ms = start.elapsed().as_secs_f64() * 1000.;
    let full = Region {
        x: 0,
        y: 0,
        width: WIDTH as i32,
        height: HEIGHT as i32,
    };
    let inset = Region {
        x: 8,
        y: 8,
        width: 240,
        height: 80,
    };
    let mut cases = vec![
        ("28739", digits(false), inset),
        ("28739", digits(true), inset),
    ];
    for file in ["segoeui.ttf", "consola.ttf"] {
        let font = FontArc::try_from_vec(std::fs::read(fonts.join(file)).unwrap()).unwrap();
        for size in [18., 36.] {
            for dark in [true, false] {
                for label in ["28739", "106508", "84.25", "Total 150"] {
                    cases.push((label, render(&font, label, size, dark), full));
                }
            }
        }
    }
    let enhance = env::args().any(|a| a == "--enhance");
    if env::args().any(|a| a == "--holdout") {
        cases.clear();
        for file in ["arial.ttf", "calibri.ttf"] {
            let font = FontArc::try_from_vec(std::fs::read(fonts.join(file)).unwrap()).unwrap();
            for size in [16., 24., 32.] {
                for dark in [true, false] {
                    for label in ["90317", "850062", "19.75", "Level 48", "0", "Coins 402"] {
                        cases.push((label, render(&font, label, size, dark), full));
                    }
                }
            }
        }
    }
    for value in [0, 255] {
        let blank = vec![value; WIDTH * HEIGHT * 4];
        assert!(
            recognize(pp.as_mut(), &blank, inset, enhance).0.is_empty(),
            "false positive on blank"
        );
    }
    // Exclude initialization, blank controls and one text warm-up from latency.
    let _ = recognize(pp.as_mut(), &cases[0].1, cases[0].2, enhance);
    let mut times = Vec::with_capacity(cases.len());
    let mut numeric = 0;
    let mut exact_numbers = 0;
    let mut false_numbers = 0;
    let mut scores = [0; 2];
    let mut same = 0;
    let mut wrong_agree = 0;
    for (i, (truth, pixels, roi)) in cases.iter().enumerate() {
        let start = Instant::now();
        let (b, value) = recognize(pp.as_mut(), pixels, *roi, enhance);
        times.push(start.elapsed().as_secs_f64() * 1000.);
        // Independent ground truth: never use the parser under test as its own oracle.
        let expected = match *truth {
            "28739" => Some((28739, 0)),
            "106508" => Some((106508, 0)),
            "84.25" => Some((8425, 2)),
            "90317" => Some((90317, 0)),
            "850062" => Some((850062, 0)),
            "19.75" => Some((1975, 2)),
            "0" => Some((0, 0)),
            "Level 48" | "Coins 402" | "Total 150" => None,
            _ => panic!("missing numeric ground truth"),
        }
        .map(|(coefficient, scale)| Number { coefficient, scale });
        numeric += usize::from(expected.is_some());
        exact_numbers += usize::from(expected.is_some() && value == expected);
        false_numbers += usize::from(value.is_some() && value != expected);
        scores[1] += usize::from(b == *truth);
        let Some(win) = win.as_mut() else { continue };
        let (a, _) = recognize(win, pixels, *roi, enhance);
        scores[0] += usize::from(a == *truth);
        if !a.is_empty() && a == b {
            same += 1;
            wrong_agree += usize::from(a != *truth);
        }
        if a != *truth || b != *truth {
            println!("case={i} expected={truth:?} windows={a:?} medium={b:?}");
        }
    }
    times.sort_by(f64::total_cmp);
    let n = times.len();
    println!(
        "requested={device:?} provider={} open_ms={open_ms:.2} n={n} p50_ms={:.3} p95_ms={:.3} exact_medium={} numbers={exact_numbers}/{numeric} false_numbers={false_numbers}",
        pp.name(),
        times[(n - 1) / 2],
        times[(95 * n - 1) / 100],
        scores[1]
    );
    if device.is_some() {
        return;
    }
    println!(
        "enhance={enhance} numbers={exact_numbers}/{numeric} false_numbers={false_numbers} cases={} exact_windows={} exact_medium={} agreed={same} wrong_agreements={wrong_agree}",
        cases.len(),
        scores[0],
        scores[1]
    );
}
