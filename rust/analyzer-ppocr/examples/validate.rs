//! Frozen v1 synthetic challenge. Do not tune on this evaluation set.
mod synthetic;
use ab_glyph::FontArc;
use analyzer_core::pixels::{Anchor, Color, Error, Visible};
use analyzer_core::{
    frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
    ocr::{
        Provider,
        region::{Number, Settings, analyze},
    },
};
use analyzer_ppocr::{Device, Medium, cache};
use sha2::{Digest, Sha256};
use std::{env, path::PathBuf, time::Instant};
use synthetic::{HEIGHT, WIDTH, render};

// Expected values are independent of the parser under test. Covered fields must abstain.
const CASES: [(&str, Option<Number>); 15] = [
    (
        "60891",
        Some(Number {
            coefficient: 60891,
            scale: 0,
        }),
    ),
    (
        "17.83",
        Some(Number {
            coefficient: 1783,
            scale: 2,
        }),
    ),
    (
        "0",
        Some(Number {
            coefficient: 0,
            scale: 0,
        }),
    ),
    (
        "80963",
        Some(Number {
            coefficient: 80963,
            scale: 0,
        }),
    ),
    (
        "51.76",
        Some(Number {
            coefficient: 5176,
            scale: 2,
        }),
    ),
    (
        "71810",
        Some(Number {
            coefficient: 71810,
            scale: 0,
        }),
    ),
    (
        "36908",
        Some(Number {
            coefficient: 36908,
            scale: 0,
        }),
    ),
    (
        "36908",
        Some(Number {
            coefficient: 36908,
            scale: 0,
        }),
    ),
    (
        "36908",
        Some(Number {
            coefficient: 36908,
            scale: 0,
        }),
    ),
    ("12893", None),
    ("76048", None),
    ("90536", None),
    ("", None),
    ("O8I5", None),
    ("S6B0", None),
];
const GROUPS: [&str; 5] = ["clean", "glow", "sweep", "covered", "controls"];
fn fixture(font: &FontArc, size: f32, i: usize) -> Vec<u8> {
    let mut image = render(font, CASES[i].0, size, true);
    match i / 3 {
        1 => {
            let original = image.clone();
            // Diffuse a small halo around bright strokes without erasing the foreground.
            for y in 3..HEIGHT - 3 {
                for x in 3..WIDTH - 3 {
                    let mut sum = 0u32;
                    for dy in y - 3..=y + 3 {
                        for dx in x - 3..=x + 3 {
                            sum += u32::from(original[(dy * WIDTH + dx) * 4] - 28);
                        }
                    }
                    let k = (y * WIDTH + x) * 4;
                    image[k..k + 3].fill(original[k].max(28 + (sum / 70) as u8));
                }
            }
        }
        2 => {
            // Three consecutive positions of a translucent highlight.
            for y in 0..HEIGHT {
                let left = 12 + (i % 3) * 15 + y / 6;
                for x in left..left + 10 {
                    let k = (y * WIDTH + x) * 4;
                    for c in &mut image[k..k + 3] {
                        *c = ((u16::from(*c) * 3 + 255) / 4) as u8;
                    }
                }
            }
        }
        3 => {
            // Hide the leading digits. Any reported number is unsafe, including a plausible suffix.
            for row in image.as_chunks_mut::<{ WIDTH * 4 }>().0 {
                for pixel in row[..(15 + size as usize) * 4].as_chunks_mut::<4>().0 {
                    pixel[..3].fill(58);
                }
            }
        }
        _ => (),
    }
    image
}

#[derive(Default)]
struct Stats {
    edits: usize,
    chars: usize,
    exact: usize,
    wrong: usize,
    abstain: usize,
    false_positive: usize,
    us: Vec<u128>,
}
impl Stats {
    fn add(&mut self, case: usize, actual: &str, number: Option<Number>, us: u128) {
        let (truth, expected) = CASES[case];
        self.us.push(us);
        if let Some(value) = expected {
            self.edits += strsim::levenshtein(truth, actual);
            self.chars += truth.chars().count();
            match number {
                None => self.abstain += 1,
                Some(n) if n == value => self.exact += 1,
                _ => self.wrong += 1,
            }
        } else if number.is_some() {
            self.false_positive += 1;
        }
    }
    fn report(&mut self, label: &str) {
        self.us.sort_unstable();
        let n = self.us.len();
        let timing = format!(
            "p50_us={} p95_us={}",
            self.us[(n - 1) / 2],
            self.us[(95 * n - 1) / 100]
        );
        if self.chars == 0 {
            println!(
                "{label} false_positive={}/{n} {timing}",
                self.false_positive
            );
        } else {
            println!(
                "{label} exact={}/{n} wrong={} abstain={} CER={}/{} ({:.2}%) {timing}",
                self.exact,
                self.wrong,
                self.abstain,
                self.edits,
                self.chars,
                100. * self.edits as f64 / self.chars as f64
            );
        }
    }
}
fn measure(
    p: &mut dyn Provider,
    f: &FrameDescriptor,
    frame: &[u8],
    roi: Region,
) -> (String, Option<Number>) {
    let a = analyze(
        p,
        f,
        frame,
        roi,
        Settings {
            keep_text: true,
            ..Default::default()
        },
    )
    .expect("provider error: incomplete benchmark");
    let number = a.single_number();
    let text = a
        .rows
        .into_iter()
        .flatten()
        .map(|r| r.text.unwrap())
        .collect::<Vec<_>>()
        .join(" ");
    (text, number)
}
// Exploratory layout calibration, scored separately from the frozen baseline.
fn visible(f: FrameDescriptor, frame: &[u8], roi: Region) -> bool {
    let anchors = [
        (4, 4),
        (4, HEIGHT as i32 - 5),
        (WIDTH as i32 - 5, 4),
        (WIDTH as i32 - 5, HEIGHT as i32 - 5),
    ]
    .map(|(x, y)| Anchor {
        x: roi.x + x,
        y: roi.y + y,
        expected: Color {
            rgb: [28; 3],
            tolerance: 4,
        },
    });
    match Visible::check(f, frame, &anchors) {
        Ok(_) => true,
        Err(Error::Occluded) => false,
        Err(e) => panic!("fixture geometry error: {e:?}"),
    }
}
fn main() {
    let root = PathBuf::from(
        env::var_os("ANALYZER_OCR_MODELS")
            .filter(|p| !p.is_empty())
            .expect("set ANALYZER_OCR_MODELS"),
    );
    let fonts = PathBuf::from(env::var_os("WINDIR").unwrap()).join("Fonts");
    let mut provider = Medium::open(&root, Device::DirectMlWithCpuFallback).unwrap();
    let mut groups: [Stats; 5] = Default::default();
    let mut degraded = Stats::default();
    let mut guarded: [Stats; 5] = Default::default();
    let mut id = 0;
    let mut digest = Sha256::new();
    println!(
        "corpus=synthetic-v1 manifest={} requested=DirectML+CPU",
        cache::VERSION
    );
    for file in ["tahoma.ttf", "verdana.ttf"] {
        let bytes = std::fs::read(fonts.join(file)).unwrap();
        println!("font={file} sha256={:x}", Sha256::digest(&bytes));
        let font = FontArc::try_from_vec(bytes).unwrap();
        for (width, height) in [(1920u32, 1080u32), (2560, 1440), (3840, 2160)] {
            let mut frame = vec![0; (width * height * 4) as usize];
            let roi = Region {
                x: width as i32 - WIDTH as i32 - 17,
                y: height as i32 - HEIGHT as i32 - 11,
                width: WIDTH as i32,
                height: HEIGHT as i32,
            };
            for scale in [100, 150] {
                let size = 18. * height as f32 / 1080. * scale as f32 / 100.;
                for (i, case) in CASES.iter().enumerate() {
                    let pixels = fixture(&font, size, i);
                    digest.update(&pixels);
                    for (dy, row) in pixels.as_chunks::<{ WIDTH * 4 }>().0.iter().enumerate() {
                        let offset = ((roi.y as usize + dy) * width as usize + roi.x as usize) * 4;
                        frame[offset..offset + row.len()].copy_from_slice(row);
                    }
                    id += 1;
                    let f = FrameDescriptor {
                        frame_id: id,
                        monotonic_ns: id * 33_333_333,
                        width,
                        height,
                        stride_bytes: width * 4,
                        format: PIXEL_FORMAT_BGRA8,
                    };
                    if id == 1 {
                        let _ = measure(&mut provider, &f, &frame, roi);
                    }
                    let start = Instant::now();
                    let (text, n) = measure(&mut provider, &f, &frame, roi);
                    let us = start.elapsed().as_micros();
                    groups[i / 3].add(i, &text, n, us);
                    if (3..9).contains(&i) {
                        degraded.add(i, &text, n, us);
                    }
                    let check = Instant::now();
                    let clear = visible(f, &frame, roi);
                    let guard_us = check.elapsed().as_micros();
                    if clear {
                        guarded[i / 3].add(i, &text, n, us + guard_us);
                    } else {
                        guarded[i / 3].add(i, "", None, guard_us);
                    }
                    if n != case.1 {
                        println!(
                            "mismatch id={id} font={file} height={height} scale={scale} case={i} actual={text:?}"
                        );
                    }
                }
            }
        }
    }
    println!("samples={id} roi_sha256={:x}", digest.finalize());
    for (name, stats) in GROUPS.iter().zip(&mut groups) {
        stats.report(name);
    }
    degraded.report("degraded");
    for (name, stats) in GROUPS.iter().zip(&mut guarded) {
        stats.report(&format!("guarded-{name}"));
    }
}

#[test]
fn errors_abstentions_and_negative_controls_have_distinct_denominators() {
    let mut s = Stats::default();
    let zero = CASES[2].1;
    s.add(2, "0", zero, 1);
    s.add(2, "", None, 2);
    s.add(0, "0", zero, 3);
    s.add(9, "0", zero, 4);
    s.add(12, "", None, 5);
    assert_eq!(
        (s.exact, s.wrong, s.abstain, s.false_positive),
        (1, 1, 1, 1)
    );
    assert_eq!((s.edits, s.chars), (5, 7));
}
