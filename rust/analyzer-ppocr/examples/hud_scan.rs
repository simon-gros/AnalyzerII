//! HUD evaluation over a local, operator-authorized recording (unit frames, floating numbers).
//!
//! Usage: hud_scan PROFILE.json RECORDING_DIR [--no-ocr]
//! One tab-separated row per frame: detector readings from the profile's HUD plan on the unit
//! frame crop, floating numbers (white, yellow) in the centre crop and on the player portrait,
//! with PP-OCRv6 Medium readings of digits, levels and the target name. Frames stay local;
//! nothing is written. Crops and colours below are the measured 3840x2036 calibration.
use analyzer_core::{
    award::{NumberLine, TextColor, find_numbers},
    frame::{FrameDescriptor, PIXEL_FORMAT_BGRA8, Region},
    ocr::region::{Settings, analyze},
    profile::{HudValue, Profile, Target},
};
use analyzer_ppocr::{Device, Medium};
use std::{env, fs, path::PathBuf, time::Instant};

const UNIT: (u32, u32, u32, u32) = (1000, 1440, 1860, 160);
const CENTRE: (u32, u32, u32, u32) = (960, 80, 1920, 1000);
const FEEDBACK: (u32, u32, u32, u32) = (1028, 1476, 114, 56);
const DETECTORS: [&str; 8] = [
    "player.health",
    "player.mana",
    "player.combat",
    "target.present",
    "target.health",
    "target.reaction",
    "target.combat",
    "target.dead",
];
const WHITE: TextColor = TextColor {
    rgb: [250, 250, 250],
    tolerance: 50,
};
const YELLOW: TextColor = TextColor {
    rgb: [252, 214, 0],
    tolerance: 45,
};

/// Decodes the BMP V4 written by analyzer-capture (32-bit BGRA bitfields), either row order.
fn read_bmp(bytes: &[u8]) -> (u32, u32, Vec<u8>) {
    let u32_at = |o: usize| u32::from_le_bytes(bytes[o..o + 4].try_into().unwrap());
    let i32_at = |o: usize| i32::from_le_bytes(bytes[o..o + 4].try_into().unwrap());
    assert!(bytes.len() > 122 && &bytes[..2] == b"BM", "not a BMP");
    let offset = u32_at(10) as usize;
    let (width, height) = (i32_at(18), i32_at(22));
    assert_eq!(u16::from_le_bytes([bytes[28], bytes[29]]), 32, "32-bit");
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

fn crop(pixels: &[u8], width: u32, (x, y, w, h): (u32, u32, u32, u32)) -> Vec<u8> {
    let stride = (width * 4) as usize;
    (y..y + h)
        .flat_map(|row| {
            let start = row as usize * stride + x as usize * 4;
            pixels[start..start + w as usize * 4].iter().copied()
        })
        .collect()
}

fn text(
    provider: &mut Medium,
    desc: &FrameDescriptor,
    pixels: &[u8],
    r: Region,
    scale: u8,
) -> (String, f32) {
    let a = analyze(
        provider,
        desc,
        pixels,
        r,
        Settings {
            scale,
            keep_text: true,
            ..Default::default()
        },
    )
    .expect("ocr");
    let frags: Vec<_> = a.rows.into_iter().flatten().collect();
    let conf = frags
        .iter()
        .filter_map(|f| f.confidence)
        .fold(1.0f32, f32::min);
    let s = frags
        .into_iter()
        .filter_map(|f| f.text)
        .collect::<Vec<_>>()
        .join(" ");
    (s, conf)
}

fn main() {
    let a: Vec<String> = env::args().skip(1).collect();
    assert!(
        a.len() >= 2,
        "usage: hud_scan PROFILE.json RECORDING_DIR [--no-ocr]"
    );
    let ocr_on = !a.iter().any(|s| s == "--no-ocr");
    let profile = Profile::parse(&fs::read(&a[0]).expect("profile")).expect("valid profile");
    let dir = PathBuf::from(&a[1]);
    let manifest = fs::read_to_string(dir.join("replay.tsv")).expect("replay.tsv");
    let target = Target {
        width: 3840,
        height: 2036,
        ui_scale_percent: 100,
    };
    let plan = profile
        .prepare_hud(
            &DETECTORS,
            target,
            (UNIT.0 as i32, UNIT.1 as i32),
            (UNIT.2, UNIT.3),
        )
        .expect("HUD plan for the unit crop");
    let region_of = |id: &str| {
        profile
            .regions
            .iter()
            .find(|r| r.id == id)
            .map(|r| r.rect())
            .expect(id)
    };
    let (player_level, target_level, target_name) = (
        region_of("player.level"),
        region_of("target.level"),
        region_of("target.name"),
    );
    let mut provider = ocr_on.then(|| {
        let root = PathBuf::from(env::var_os("ANALYZER_OCR_MODELS").expect("ANALYZER_OCR_MODELS"));
        Medium::open(&root, Device::DirectMlWithCpuFallback).expect("open Medium")
    });
    println!(
        "frame\tns\tp.hp\tp.mana\tp.combat\tt.present\tt.hp\tt.reaction\tt.combat\tt.dead\tp.level\tt.level\tt.name\tdealt\ttaken\ttiming"
    );
    for line in manifest.lines().skip(1) {
        let c: Vec<&str> = line.split('\t').collect();
        let (frame, ns, file): (u64, u64, &str) =
            (c[0].parse().unwrap(), c[1].parse().unwrap(), c[2]);
        let (width, height, pixels) = read_bmp(&fs::read(dir.join(file)).expect("read frame"));
        if (width, height) != (3840, 2036) {
            // Another client size: this calibration does not apply, so every field is unknown.
            println!("{frame}\t{ns}\tresized {width}x{height}");
            continue;
        }
        let desc = FrameDescriptor {
            frame_id: frame,
            monotonic_ns: ns,
            width,
            height,
            stride_bytes: width * 4,
            format: PIXEL_FORMAT_BGRA8,
        };
        // 1. Unit frames: one plan call.
        let unit = crop(&pixels, width, UNIT);
        let t = Instant::now();
        let readings = plan
            .sample(
                FrameDescriptor {
                    width: UNIT.2,
                    height: UNIT.3,
                    stride_bytes: UNIT.2 * 4,
                    ..desc
                },
                &unit,
            )
            .expect("sample");
        let hud_us = t.elapsed().as_micros();
        let cells: Vec<String> = readings
            .iter()
            .map(|r| match r.value {
                HudValue::Unknown => "?".into(),
                HudValue::Fill(Some(bp)) => bp.to_string(),
                HudValue::Fill(None) => "empty".into(),
                HudValue::State(Some(i)) => format!("s{i}"),
                HudValue::State(None) => "none".into(),
            })
            .collect();
        // 2. Floating numbers.
        let t = Instant::now();
        let stride = width * 4;
        let at = |(x, y, _, _): (u32, u32, u32, u32)| (y * stride + x * 4) as usize;
        let dealt: Vec<(char, NumberLine)> = [('w', WHITE), ('y', YELLOW)]
            .into_iter()
            .flat_map(|(tag, color)| {
                find_numbers(&pixels[at(CENTRE)..], CENTRE.2, CENTRE.3, stride, color, 56)
                    .unwrap_or_default()
                    .into_iter()
                    .map(move |n| (tag, n))
            })
            .collect();
        let taken = find_numbers(
            &pixels[at(FEEDBACK)..],
            FEEDBACK.2,
            FEEDBACK.3,
            stride,
            WHITE,
            36,
        )
        .unwrap_or_default();
        let find_us = t.elapsed().as_micros();
        // 3. OCR: digits of every number, levels and the target name when a target is shown.
        let t = Instant::now();
        let mut read = |origin: (u32, u32), n: &NumberLine| -> String {
            match provider.as_mut() {
                None => String::from("-"),
                Some(p) => {
                    let r = Region {
                        x: (n.digits.x + origin.0) as i32,
                        y: (n.digits.y + origin.1) as i32,
                        width: n.digits.width as i32,
                        height: n.digits.height as i32,
                    };
                    // Small glyphs (portrait feedback, pop-in) need pixel replication, as the level badge does.
                    let (s, conf) = text(
                        p,
                        &desc,
                        &pixels,
                        r,
                        if n.glyph_height < 48 { 3 } else { 1 },
                    );
                    format!("{s}@{:.2}", conf)
                }
            }
        };
        let dealt_cells: Vec<String> = dealt
            .iter()
            .map(|(tag, n)| {
                format!(
                    "{tag}:{},{}:h{}:{}",
                    n.line.x + CENTRE.0,
                    n.line.y + CENTRE.1,
                    n.glyph_height,
                    read((CENTRE.0, CENTRE.1), n)
                )
            })
            .collect();
        let taken_cells: Vec<String> = taken
            .iter()
            .map(|n| {
                format!(
                    "{},{}:h{}:{}",
                    n.line.x + FEEDBACK.0,
                    n.line.y + FEEDBACK.1,
                    n.glyph_height,
                    read((FEEDBACK.0, FEEDBACK.1), n)
                )
            })
            .collect();
        let present = matches!(readings[3].value, HudValue::State(Some(0)));
        let player_visible = !matches!(readings[0].value, HudValue::Unknown);
        let (pl, tl, tn) = match provider.as_mut() {
            Some(p) => (
                if player_visible {
                    text(p, &desc, &pixels, player_level, 3).0
                } else {
                    "?".into()
                },
                if present {
                    text(p, &desc, &pixels, target_level, 3).0
                } else {
                    "-".into()
                },
                if present {
                    text(p, &desc, &pixels, target_name, 2).0
                } else {
                    "-".into()
                },
            ),
            None => ("-".into(), "-".into(), "-".into()),
        };
        let ocr_us = t.elapsed().as_micros();
        println!(
            "{frame}\t{ns}\t{}\t{pl}\t{tl}\t{tn}\t{}\t{}\thud={hud_us}us find={find_us}us ocr={ocr_us}us",
            cells.join("\t"),
            if dealt_cells.is_empty() {
                "-".into()
            } else {
                dealt_cells.join(" ")
            },
            if taken_cells.is_empty() {
                "-".into()
            } else {
                taken_cells.join(" ")
            },
        );
    }
}
