//! Representative OCR acceptance over a local, operator-authorized recording (P03.05).
//!
//! Usage: representative RECORDING_DIR [LABELS_TSV] [--split dev|holdout|all] [--scale FIELD=N]...
//! Frames and labels stay local; nothing here is written or uploaded. Scoring compares the
//! recognized text with the labeled text after removing whitespace, independent of the
//! production numeric parser. Do not tune on the holdout split.
use analyzer_core::{
    frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
    ocr::region::{Settings, analyze},
};
use analyzer_ppocr::{Device, Medium, cache};
use sha2::{Digest, Sha256};
use std::collections::{BTreeMap, BTreeSet, HashMap};
use std::{env, fs, path::PathBuf, time::Instant};

/// One labeled field. `expected` is None for a negative case that must yield no digits.
struct Label {
    frame: u64,
    field: String,
    region: Region,
    expected: Option<String>,
    condition: String,
    split: String,
}

fn parse_labels(text: &str) -> Vec<Label> {
    let mut out = Vec::new();
    for (n, line) in text.lines().enumerate() {
        if line.starts_with('#') || line.trim().is_empty() || line.starts_with("frame\t") {
            continue;
        }
        let c: Vec<&str> = line.split('\t').collect();
        assert_eq!(
            c.len(),
            9,
            "labels line {}: expected 9 tab-separated columns",
            n + 1
        );
        let int = |s: &str| -> i32 {
            s.parse()
                .unwrap_or_else(|_| panic!("labels line {}: bad integer {s}", n + 1))
        };
        let region = Region {
            x: int(c[2]),
            y: int(c[3]),
            width: int(c[4]),
            height: int(c[5]),
        };
        let expected = (c[6] != "-").then(|| c[6].to_owned());
        assert!(
            expected.is_some() == (c[7] != "displaced" && c[7] != "absent"),
            "labels line {}: only displaced/absent cases may omit the expected text",
            n + 1
        );
        assert!(
            matches!(c[8], "dev" | "holdout"),
            "labels line {}: split must be dev or holdout",
            n + 1
        );
        out.push(Label {
            frame: c[0].parse().expect("frame number"),
            field: c[1].to_owned(),
            region,
            expected,
            condition: c[7].to_owned(),
            split: c[8].to_owned(),
        });
    }
    out
}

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

#[derive(Default)]
struct Stats {
    n: usize,
    exact: usize,
    wrong: usize,
    abstain: usize,
    edits: usize,
    chars: usize,
    negatives: usize,
    false_positive: usize,
    us: Vec<u128>,
    errors: Vec<String>,
}
impl Stats {
    fn line(&mut self) -> String {
        self.us.sort_unstable();
        let k = self.us.len().max(1);
        let pct = |p: usize| {
            self.us
                .get((p * k).div_ceil(100).saturating_sub(1))
                .copied()
                .unwrap_or(0)
        };
        let mut s = format!("n={}", self.n);
        if self.chars > 0 {
            s += &format!(
                " exact={}/{} wrong={} abstain={} CER={}/{} ({:.2}%)",
                self.exact,
                self.n - self.negatives,
                self.wrong,
                self.abstain,
                self.edits,
                self.chars,
                100.0 * self.edits as f64 / self.chars as f64
            );
        }
        if self.negatives > 0 {
            s += &format!(" false_positive={}/{}", self.false_positive, self.negatives);
        }
        s + &format!(" p50_us={} p95_us={}", pct(50), pct(95))
    }
}

fn main() {
    let mut args: Vec<String> = env::args().skip(1).collect();
    let mut split = "all".to_owned();
    if let Some(i) = args.iter().position(|a| a == "--split") {
        split = args.get(i + 1).expect("--split needs a value").clone();
        assert!(
            matches!(split.as_str(), "dev" | "holdout" | "all"),
            "split must be dev, holdout or all"
        );
        args.drain(i..i + 2);
    }
    // Per-field pixel replication (Settings::scale), chosen on the dev split only.
    let mut scales: HashMap<String, u8> = HashMap::new();
    while let Some(i) = args.iter().position(|a| a == "--scale") {
        let spec = args.get(i + 1).expect("--scale needs FIELD=N").clone();
        let (field, n) = spec.split_once('=').expect("--scale needs FIELD=N");
        let n: u8 = n.parse().expect("scale 1..4");
        assert!((1..=4).contains(&n), "scale 1..4");
        scales.insert(field.to_owned(), n);
        args.drain(i..i + 2);
    }
    let dir = PathBuf::from(
        args.first()
            .expect("usage: representative RECORDING_DIR [LABELS_TSV] [--split dev|holdout|all]"),
    );
    let labels_path = args
        .get(1)
        .map(PathBuf::from)
        .unwrap_or_else(|| dir.join("labels.tsv"));
    let labels_text = fs::read_to_string(&labels_path).expect("read labels");
    let labels = parse_labels(&labels_text);
    let manifest = fs::read_to_string(dir.join("replay.tsv")).expect("read replay.tsv");
    assert_eq!(
        manifest.lines().next(),
        Some("# analyzer-replay v1"),
        "unsupported manifest"
    );
    let frames: HashMap<u64, (u64, String)> = manifest
        .lines()
        .skip(1)
        .map(|l| {
            let c: Vec<&str> = l.split('\t').collect();
            (
                c[0].parse().unwrap(),
                (c[1].parse().unwrap(), c[2].to_owned()),
            )
        })
        .collect();

    let root = PathBuf::from(
        env::var_os("ANALYZER_OCR_MODELS")
            .filter(|p| !p.is_empty())
            .expect("set ANALYZER_OCR_MODELS"),
    );
    let mut provider =
        Medium::open(&root, Device::DirectMlWithCpuFallback).expect("open PP-OCRv6 Medium");
    println!(
        "corpus=representative manifest={} requested=DirectML+CPU labels_sha256={:x} split={split} scales={:?}",
        cache::VERSION,
        Sha256::digest(labels_text.as_bytes()),
        scales.iter().collect::<BTreeMap<_, _>>()
    );

    let mut by_frame: BTreeMap<u64, Vec<&Label>> = BTreeMap::new();
    for l in labels.iter().filter(|l| split == "all" || l.split == split) {
        by_frame.entry(l.frame).or_default().push(l);
    }
    let mut groups: BTreeMap<(String, String, String), Stats> = BTreeMap::new();
    let mut totals: BTreeMap<String, Stats> = BTreeMap::new();
    let mut distinct: BTreeMap<String, BTreeSet<String>> = BTreeMap::new();
    let mut warmed = false;
    for (frame, items) in &by_frame {
        let (ns, file) = frames
            .get(frame)
            .unwrap_or_else(|| panic!("frame {frame} not in manifest"));
        let (width, height, pixels) = read_bmp(&fs::read(dir.join(file)).expect("read frame"));
        let desc = FrameDescriptor {
            frame_id: *frame,
            monotonic_ns: *ns,
            width,
            height,
            stride_bytes: width * 4,
            format: PIXEL_FORMAT_BGRA8,
        };
        for l in items {
            let settings = Settings {
                keep_text: true,
                scale: scales.get(&l.field).copied().unwrap_or(1),
                ..Default::default()
            };
            if !warmed {
                analyze(&mut provider, &desc, &pixels, l.region, settings).expect("warm-up");
                warmed = true;
            }
            let start = Instant::now();
            let analysis = analyze(&mut provider, &desc, &pixels, l.region, settings)
                .expect("provider error: incomplete measurement");
            let us = start.elapsed().as_micros();
            let actual = analysis
                .rows
                .into_iter()
                .flatten()
                .filter_map(|f| f.text)
                .collect::<Vec<_>>()
                .join(" ");
            let squash = |s: &str| s.chars().filter(|c| !c.is_whitespace()).collect::<String>();
            let has_digit = actual.chars().any(|c| c.is_ascii_digit());
            for stats in [
                groups
                    .entry((l.split.clone(), l.field.clone(), l.condition.clone()))
                    .or_default(),
                totals.entry(l.split.clone()).or_default(),
            ] {
                stats.n += 1;
                stats.us.push(us);
                match &l.expected {
                    Some(expected) => {
                        let (e, a) = (squash(expected), squash(&actual));
                        stats.edits += strsim::levenshtein(&e, &a);
                        stats.chars += e.chars().count();
                        if e == a {
                            stats.exact += 1;
                        } else if !has_digit {
                            stats.abstain += 1;
                        } else {
                            stats.wrong += 1;
                            stats.errors.push(format!(
                                "frame {frame} {}: expected {expected:?} got {actual:?}",
                                l.field
                            ));
                        }
                    }
                    None => {
                        stats.negatives += 1;
                        if has_digit {
                            stats.false_positive += 1;
                            stats.errors.push(format!(
                                "frame {frame} {}: negative case read {actual:?}",
                                l.field
                            ));
                        }
                    }
                }
            }
            if let Some(e) = &l.expected {
                distinct
                    .entry(l.field.clone())
                    .or_default()
                    .insert(e.clone());
            }
        }
    }
    for ((split, field, condition), stats) in &mut groups {
        println!("{split} {field} {condition} {}", stats.line());
    }
    for (split, stats) in &mut totals {
        println!("{split} TOTAL {}", stats.line());
        for e in &stats.errors {
            println!("  {e}");
        }
    }
    for (field, values) in &distinct {
        println!("distinct_values {field}={}", values.len());
    }
}
