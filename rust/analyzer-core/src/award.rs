//! P32.01 floating award text, layout only. Finds lines shaped like `XP: <digits>` in one
//! calibrated colour inside a BGRA region. Reading the digits belongs to the OCR worker;
//! identity across frames belongs to the caller. Deterministic and allocation-bounded.

/// Text colour with a per-channel tolerance. Calibrated per profile, never guessed.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct TextColor {
    pub rgb: [u8; 3],
    pub tolerance: u8,
}

/// Box in region pixels.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct TextBox {
    pub x: u32,
    pub y: u32,
    pub width: u32,
    pub height: u32,
}

impl TextBox {
    fn right(self) -> u32 {
        self.x + self.width
    }
    fn bottom(self) -> u32 {
        self.y + self.height
    }
}

/// One award line. `complete`: two prefix glyphs, a colon and 1..=7 digit glyphs, so `digits`
/// can be read. Otherwise only presence is known (occluded, fading or cut off) and `digits` is zero.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct AwardLine {
    pub line: TextBox,
    pub digits: TextBox,
    pub digit_count: u32,
    pub complete: u32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Error {
    InvalidView,
    InvalidGlyphHeight,
    WorkLimit,
}

/// Region limit: 4096 x 2160 BGRA pixels.
pub const MAX_PIXELS: usize = 4096 * 2160;
/// At most this many lines per region; more means the colour is not specific enough.
pub const MAX_LINES: usize = 16;
const MAX_BLOBS: usize = 512;

/// Find award lines. `glyph_height` is the calibrated height of a digit at this scale
/// (about 56 px at 3840 x 2036, 100% UI scale). Lines are ordered top to bottom, then left to right.
pub fn find_lines(
    data: &[u8],
    width: u32,
    height: u32,
    stride: u32,
    color: TextColor,
    glyph_height: u32,
) -> Result<Vec<AwardLine>, Error> {
    let (w, h, s) = (width as usize, height as usize, stride as usize);
    if w == 0 || h == 0 || s < w * 4 || w * h > MAX_PIXELS || data.len() < s * (h - 1) + w * 4 {
        return Err(Error::InvalidView);
    }
    if !(8..=512).contains(&glyph_height) {
        return Err(Error::InvalidGlyphHeight);
    }
    let matches = |p: &[u8]| {
        color
            .rgb
            .iter()
            .zip(p[..3].iter().rev())
            .all(|(&a, &b)| a.abs_diff(b) <= color.tolerance)
    };
    let mut mask = vec![false; w * h];
    for y in 0..h {
        for (x, p) in data[y * s..][..w * 4].chunks_exact(4).enumerate() {
            mask[y * w + x] = matches(p);
        }
    }
    let gh = glyph_height;
    // A colon dot is about a fifth of the glyph height on each side.
    let min_pixels = (gh * gh / 64).max(4) as usize;
    let mut blobs: Vec<TextBox> = Vec::new();
    let mut stack = Vec::new();
    for start in 0..w * h {
        if !mask[start] {
            continue;
        }
        mask[start] = false;
        stack.push(start);
        let (mut x0, mut y0, mut x1, mut y1, mut n) = (w, h, 0, 0, 0usize);
        while let Some(p) = stack.pop() {
            let (px, py) = (p % w, p / w);
            n += 1;
            (x0, y0, x1, y1) = (x0.min(px), y0.min(py), x1.max(px), y1.max(py));
            let mut visit = |q: usize| {
                if mask[q] {
                    mask[q] = false;
                    stack.push(q);
                }
            };
            if px > 0 {
                visit(p - 1);
            }
            if px + 1 < w {
                visit(p + 1);
            }
            if py > 0 {
                visit(p - w);
            }
            if py + 1 < h {
                visit(p + w);
            }
        }
        if n >= min_pixels {
            if blobs.len() == MAX_BLOBS {
                return Err(Error::WorkLimit);
            }
            blobs.push(TextBox {
                x: x0 as u32,
                y: y0 as u32,
                width: (x1 - x0 + 1) as u32,
                height: (y1 - y0 + 1) as u32,
            });
        }
    }
    let tall =
        |b: &&TextBox| b.height * 10 >= gh * 6 && b.height * 10 <= gh * 13 && b.width <= gh * 2;
    let size = gh / 10..=gh * 3 / 10;
    let dot = |b: &&TextBox| size.contains(&b.height) && size.contains(&b.width);
    let mut glyphs: Vec<TextBox> = blobs.iter().filter(tall).copied().collect();
    let dots: Vec<TextBox> = blobs.iter().filter(dot).copied().collect();
    glyphs.sort_by_key(|b| (b.x, b.y));
    // Group tall glyphs into lines: aligned tops and a gap under 1.2 glyph heights.
    let mut lines: Vec<Vec<TextBox>> = Vec::new();
    for g in glyphs {
        let joined = lines.iter_mut().find(|line| {
            let last = line[line.len() - 1];
            last.y.abs_diff(g.y) * 4 <= gh && g.x >= last.x && g.x <= last.right() + gh * 6 / 5
        });
        match joined {
            Some(line) => line.push(g),
            None => lines.push(vec![g]),
        }
    }
    // An occluder (tooltip, loot window) can split one text into pieces on one baseline.
    // Rejoin pieces less than 3 glyph heights apart, so one award is never two lines.
    lines.sort_by_key(|l| (l[0].x, l[0].y));
    let mut joined: Vec<Vec<TextBox>> = Vec::new();
    for line in lines {
        let near = joined.iter_mut().find(|j| {
            let last = j[j.len() - 1];
            last.y.abs_diff(line[0].y) * 4 <= gh
                && line[0].x >= last.x
                && line[0].x <= last.right() + gh * 3
        });
        match near {
            Some(j) => j.extend(line),
            None => joined.push(line),
        }
    }
    let mut out = Vec::new();
    for line in joined.into_iter().filter(|l| l.len() >= 2) {
        if out.len() == MAX_LINES {
            return Err(Error::WorkLimit);
        }
        let x0 = line[0].x;
        let y0 = line.iter().map(|b| b.y).min().unwrap_or(0);
        let x1 = line.iter().map(|b| b.right()).max().unwrap_or(x0);
        let y1 = line.iter().map(|b| b.bottom()).max().unwrap_or(y0);
        let bounds = TextBox {
            x: x0,
            y: y0,
            width: x1 - x0,
            height: y1 - y0,
        };
        let mut award = AwardLine {
            line: bounds,
            ..AwardLine::default()
        };
        // Colon: two dots between the second and third glyph, one in each half of the line.
        if (3..=9).contains(&line.len()) {
            let (left, right) = (line[1].right(), line[2].x);
            let mid = y0 + (y1 - y0) / 2;
            let between: Vec<&TextBox> = dots
                .iter()
                .filter(|d| d.x >= left && d.right() <= right && d.y >= y0 && d.bottom() <= y1)
                .collect();
            // Classify by centre: glyph boxes are inclusive, so an edge test is off by one pixel.
            let upper = between.iter().filter(|d| d.y + d.height / 2 < mid).count();
            let lower = between.iter().filter(|d| d.y + d.height / 2 >= mid).count();
            if between.len() == 2 && upper == 1 && lower == 1 {
                let digits = &line[2..];
                let pad = gh / 6;
                let dx0 = digits[0].x.saturating_sub(pad);
                let dy0 = digits
                    .iter()
                    .map(|b| b.y)
                    .min()
                    .unwrap_or(y0)
                    .saturating_sub(pad);
                let dx1 = (digits.iter().map(|b| b.right()).max().unwrap_or(x1) + pad).min(width);
                let dy1 = (digits.iter().map(|b| b.bottom()).max().unwrap_or(y1) + pad).min(height);
                award.digits = TextBox {
                    x: dx0,
                    y: dy0,
                    width: dx1 - dx0,
                    height: dy1 - dy0,
                };
                award.digit_count = digits.len() as u32;
                award.complete = 1;
            }
        }
        out.push(award);
    }
    out.sort_by_key(|a| (a.line.y, a.line.x));
    Ok(out)
}

/// Tracks per caller. More simultaneous award lines than this is a work-limit error.
pub const MAX_TRACKS: usize = 8;

/// One floating text followed across frames. `first_frame == 0` marks a free slot. Caller-owned;
/// layout matches analyzer_award_track. `value`/`agree`/`conflicts` hold the running majority read.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct AwardTrack {
    pub first_frame: u64,
    pub first_ns: u64,
    pub last_frame: u64,
    pub last_ns: u64,
    pub x: u32,
    pub y: u32,
    pub value: u32,
    pub agree: u32,
    pub conflicts: u32,
    pub emitted: u32,
}

/// One line in this frame, in region pixels, with an optional digit reading.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct AwardSighting {
    pub line: TextBox,
    pub value: u32,
    pub has_value: u32,
}

/// One award, emitted once per track. Identity is the frame where it first appeared.
/// `readable == 0`: an award was on screen but never read consistently; its amount is unknown.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
#[repr(C)]
pub struct AwardEvent {
    pub first_frame: u64,
    pub first_ns: u64,
    pub value: u32,
    pub readable: u32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct TrackRules {
    /// Calibrated glyph height; a line may move 3 heights sideways and 6 up or down.
    pub glyph_height: u32,
    /// Longest on-screen life of one text, from its first sighting. Within it a nearby line
    /// continues the award even after occlusion; after it the award ends and a line is new.
    pub max_life_ns: u64,
    /// Matching reads needed before the value is published; each disagreeing read adds one.
    pub confirm_reads: u32,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum TrackError {
    /// Frame ids and times must increase across calls.
    OutOfOrder,
    InvalidRules,
    TooManyTracks,
}

fn end(t: &mut AwardTrack, events: &mut Vec<AwardEvent>) {
    if t.first_frame != 0 && t.emitted == 0 {
        events.push(AwardEvent {
            first_frame: t.first_frame,
            first_ns: t.first_ns,
            value: 0,
            readable: 0,
        });
    }
    *t = AwardTrack::default();
}

/// Advance all tracks by one analysed frame. A frame without lines still ages tracks, so call it
/// for every analysed frame. Known limit: two equal awards at one spot whose texts never share a
/// frame and start less than `max_life_ns` apart count once. Events are appended to `events`. On error the tracks are unchanged.
pub fn advance(
    tracks: &mut [AwardTrack; MAX_TRACKS],
    frame: u64,
    now_ns: u64,
    seen: &[AwardSighting],
    rules: TrackRules,
    events: &mut Vec<AwardEvent>,
) -> Result<(), TrackError> {
    let TrackRules {
        glyph_height: gh,
        max_life_ns,
        confirm_reads,
    } = rules;
    if gh == 0 || max_life_ns == 0 || confirm_reads == 0 {
        return Err(TrackError::InvalidRules);
    }
    if frame == 0
        || now_ns == 0
        || tracks
            .iter()
            .any(|t| t.first_frame != 0 && (frame <= t.last_frame || now_ns <= t.last_ns))
    {
        return Err(TrackError::OutOfOrder);
    }
    let mut next = *tracks;
    let start = events.len();
    for t in next.iter_mut() {
        if t.first_frame != 0 && now_ns - t.first_ns > max_life_ns {
            end(t, events);
        }
    }
    let mut used = [false; MAX_TRACKS];
    let mut slots: Vec<Option<usize>> = vec![None; seen.len()];
    // 1. Nearby: a text drifts a little between frames.
    for (k, s) in seen.iter().enumerate() {
        slots[k] = next
            .iter()
            .enumerate()
            .filter(|(i, t)| {
                t.first_frame != 0
                    && !used[*i]
                    && t.x.abs_diff(s.line.x) <= gh * 3
                    && t.y.abs_diff(s.line.y) <= gh * 6
            })
            .min_by_key(|(_, t)| t.x.abs_diff(s.line.x) + t.y.abs_diff(s.line.y))
            .map(|(i, _)| i);
        if let Some(i) = slots[k] {
            used[i] = true;
        }
    }
    // 2. Hand-off: a camera turn moves a text far in one frame. A mid-life text that vanished
    // from its spot within the last quarter life continues at the unmatched line. A new kill
    // appears while the old text is still visible or after it is past 70% of its life.
    for (k, s) in seen.iter().enumerate() {
        if slots[k].is_some() {
            continue;
        }
        let handoff = next
            .iter()
            .enumerate()
            .filter(|(i, t)| {
                t.first_frame != 0
                    && !used[*i]
                    && now_ns - t.last_ns <= max_life_ns / 4
                    && now_ns - t.first_ns <= max_life_ns / 10 * 7
            })
            .min_by_key(|(_, t)| {
                (
                    now_ns - t.last_ns,
                    t.x.abs_diff(s.line.x) + t.y.abs_diff(s.line.y),
                )
            })
            .map(|(i, _)| i);
        if let Some(i) = handoff {
            used[i] = true;
            slots[k] = Some(i);
        }
    }
    // 3. Otherwise a new award.
    for slot in slots.iter_mut().filter(|slot| slot.is_none()) {
        match next.iter().position(|t| t.first_frame == 0) {
            Some(i) => {
                next[i] = AwardTrack {
                    first_frame: frame,
                    first_ns: now_ns,
                    ..AwardTrack::default()
                };
                *slot = Some(i);
            }
            None => {
                events.truncate(start);
                return Err(TrackError::TooManyTracks);
            }
        }
    }
    for (s, slot) in seen.iter().zip(slots) {
        let t = &mut next[slot.unwrap_or_default()];
        (t.last_frame, t.last_ns, t.x, t.y) = (frame, now_ns, s.line.x, s.line.y);
        if s.has_value != 0 {
            if t.agree == 0 {
                (t.value, t.agree) = (s.value, 1);
            } else if t.value == s.value {
                t.agree += 1;
            } else {
                t.conflicts += 1;
                if t.conflicts > t.agree {
                    t.value = s.value;
                    (t.agree, t.conflicts) = (t.conflicts, t.agree);
                }
            }
        }
        if t.emitted == 0 && t.agree >= confirm_reads.saturating_add(t.conflicts) {
            t.emitted = 1;
            events.push(AwardEvent {
                first_frame: t.first_frame,
                first_ns: t.first_ns,
                value: t.value,
                readable: 1,
            });
        }
    }
    *tracks = next;
    Ok(())
}

/// End every track (watch stopped or continuity broken). Unconfirmed tracks become unreadable events.
pub fn finish(tracks: &mut [AwardTrack; MAX_TRACKS], events: &mut Vec<AwardEvent>) {
    for t in tracks.iter_mut() {
        end(t, events);
    }
}
#[cfg(test)]
mod tests {
    use super::*;

    const INK: [u8; 4] = [112, 0, 128, 255]; // BGRA of rgb(128, 0, 112)
    const COLOR: TextColor = TextColor {
        rgb: [128, 0, 112],
        tolerance: 24,
    };

    struct Canvas {
        w: u32,
        h: u32,
        px: Vec<u8>,
    }
    impl Canvas {
        fn new(w: u32, h: u32) -> Self {
            let mut px = Vec::new();
            for i in 0..w * h {
                // Grass-like background with scattered near-miss purples (green too high).
                px.extend_from_slice(if i % 97 == 0 {
                    &[120, 70, 130, 255]
                } else {
                    &[30, 90, 40, 255]
                });
            }
            Self { w, h, px }
        }
        fn rect(&mut self, x: u32, y: u32, w: u32, h: u32) {
            for yy in y..y + h {
                for xx in x..x + w {
                    let i = ((yy * self.w + xx) * 4) as usize;
                    self.px[i..i + 4].copy_from_slice(&INK);
                }
            }
        }
        /// Solid stand-ins with the measured 4K glyph boxes: X 56x57, P 40x56, dots 11x11, digits 45x59.
        fn award(&mut self, x: u32, y: u32, digits: u32) {
            self.rect(x, y, 56, 57);
            self.rect(x + 62, y, 40, 56);
            self.rect(x + 109, y + 18, 11, 11);
            self.rect(x + 109, y + 46, 11, 11);
            for d in 0..digits {
                self.rect(x + 150 + d * 51, y, 45, 59);
            }
        }
        fn find(&self) -> Vec<AwardLine> {
            find_lines(&self.px, self.w, self.h, self.w * 4, COLOR, 56).unwrap()
        }
    }

    #[test]
    fn finds_complete_award_and_digit_box() {
        let mut c = Canvas::new(600, 300);
        c.award(100, 80, 2);
        let lines = c.find();
        assert_eq!(lines.len(), 1);
        let a = lines[0];
        assert_eq!((a.complete, a.digit_count), (1, 2));
        assert_eq!(
            a.line,
            TextBox {
                x: 100,
                y: 80,
                width: 246,
                height: 59
            }
        );
        // Digits span 250..346; padded by 9 px.
        assert_eq!(
            a.digits,
            TextBox {
                x: 241,
                y: 71,
                width: 114,
                height: 77
            }
        );
    }

    #[test]
    fn partial_lines_are_present_but_unreadable() {
        let mut c = Canvas::new(600, 400);
        // Digits hidden by a window: only "XP" remains.
        c.rect(100, 80, 56, 57);
        c.rect(162, 80, 40, 56);
        // Both dots in the upper half: not a colon.
        c.rect(100, 250, 56, 57);
        c.rect(162, 250, 40, 56);
        c.rect(209, 255, 11, 11);
        c.rect(209, 268, 11, 11);
        c.rect(250, 250, 45, 59);
        let lines = c.find();
        assert_eq!(lines.len(), 2);
        assert!(
            lines
                .iter()
                .all(|l| l.complete == 0 && l.digits == TextBox::default())
        );
    }

    #[test]
    fn an_occluder_splitting_one_award_leaves_one_partial_line() {
        let mut c = Canvas::new(700, 300);
        c.award(100, 80, 2);
        // A window covers the colon and the gap around it: "XP" and "60" become separate pieces.
        for y in 70..150 {
            for x in 200..252 {
                let i = ((y * c.w + x) * 4) as usize;
                c.px[i..i + 4].copy_from_slice(&[40, 40, 40, 255]);
            }
        }
        let lines = c.find();
        assert_eq!(lines.len(), 1);
        assert_eq!(
            (lines[0].complete, lines[0].line.x, lines[0].line.width),
            (0, 100, 246)
        );
    }

    #[test]
    fn two_awards_on_screen_are_two_lines() {
        let mut c = Canvas::new(800, 400);
        c.award(50, 40, 2);
        c.award(300, 250, 3);
        let lines = c.find();
        assert_eq!(
            lines
                .iter()
                .map(|l| (l.line.y, l.digit_count, l.complete))
                .collect::<Vec<_>>(),
            [(40, 2, 1), (250, 3, 1)]
        );
    }

    #[test]
    fn ignores_background_single_glyphs_and_other_colours() {
        let mut c = Canvas::new(600, 300);
        assert!(c.find().is_empty());
        c.rect(100, 80, 45, 59);
        assert!(c.find().is_empty(), "one glyph is not a line");
        let mut other = Canvas::new(600, 300);
        other.award(100, 80, 2);
        let gold = TextColor {
            rgb: [255, 220, 0],
            tolerance: 30,
        };
        assert!(
            find_lines(&other.px, 600, 300, 2400, gold, 56)
                .unwrap()
                .is_empty()
        );
    }

    #[test]
    fn rejects_bad_views_and_excess_work() {
        let c = Canvas::new(10, 10);
        assert_eq!(
            find_lines(&c.px, 10, 10, 39, COLOR, 56),
            Err(Error::InvalidView)
        );
        assert_eq!(
            find_lines(&c.px[..399], 10, 10, 40, COLOR, 56),
            Err(Error::InvalidView)
        );
        assert_eq!(
            find_lines(&c.px, 0, 10, 40, COLOR, 56),
            Err(Error::InvalidView)
        );
        assert_eq!(
            find_lines(&c.px, 10, 10, 40, COLOR, 7),
            Err(Error::InvalidGlyphHeight)
        );
        let all = TextColor {
            rgb: [0, 0, 0],
            tolerance: 255,
        };
        assert!(
            find_lines(&c.px, 10, 10, 40, all, 8).unwrap().is_empty(),
            "one blob is no line"
        );
        let mut many = Canvas::new(1200, 1200);
        for i in 0..520u32 {
            many.rect(4 + (i % 40) * 30, 4 + (i / 40) * 30, 8, 8);
        }
        assert_eq!(
            find_lines(&many.px, 1200, 1200, 4800, COLOR, 32),
            Err(Error::WorkLimit)
        );
    }
}

#[cfg(test)]
mod tracker_tests {
    use super::*;

    const RULES: TrackRules = TrackRules {
        glyph_height: 56,
        max_life_ns: 5_000_000_000,
        confirm_reads: 2,
    };
    const S: u64 = 1_000_000_000;

    /// Every analysed frame of two live recordings at about 2 Hz: frame, capture ns, measured line
    /// origin ((0, 0) = no line) and digit reading. Four kills: 60, 60 | 60, 42, with occluded,
    /// fading and camera-moved frames. The second recording is offset by 1000 frames.
    const LIVE: &[(u64, u64, u32, u32, Option<u32>)] = &include!("award_live_rows.txt");

    fn at(x: u32, y: u32, value: Option<u32>) -> AwardSighting {
        AwardSighting {
            line: TextBox {
                x,
                y,
                width: 246,
                height: 59,
            },
            value: value.unwrap_or(0),
            has_value: value.is_some() as u32,
        }
    }

    fn step(
        tracks: &mut [AwardTrack; MAX_TRACKS],
        frame: u64,
        ns: u64,
        seen: &[AwardSighting],
        ev: &mut Vec<AwardEvent>,
    ) {
        advance(tracks, frame, ns, seen, RULES, ev).unwrap();
    }

    #[test]
    fn live_recordings_count_four_awards_once_each() {
        assert_eq!(LIVE.len(), 128);
        let mut tracks = [AwardTrack::default(); MAX_TRACKS];
        let mut events = Vec::new();
        for &(frame, ns, x, y, value) in LIVE {
            let seen = if x == 0 {
                vec![]
            } else {
                vec![at(x, y, value)]
            };
            step(&mut tracks, frame, ns, &seen, &mut events);
        }
        finish(&mut tracks, &mut events);
        let got: Vec<(u64, u32, u32)> = events
            .iter()
            .map(|e| (e.first_frame, e.value, e.readable))
            .collect();
        assert_eq!(
            got,
            [(27, 60, 1), (115, 60, 1), (1033, 60, 1), (1089, 42, 1)]
        );
        assert!(tracks.iter().all(|t| *t == AwardTrack::default()));
    }

    /// Second live run, frames 494-500 (crop pixels): one 67 XP text, then a camera turn moves
    /// it 250 px in one frame and keeps it moving.
    #[test]
    fn camera_turn_hands_off_one_award() {
        let rows = [
            (494, 255_000, 515, 335, Some(67)),
            (495, 255_500, 515, 320, Some(67)),
            (496, 256_000, 515, 313, None),
            (497, 256_500, 515, 309, Some(67)),
            (498, 257_100, 766, 484, Some(67)),
            (499, 257_600, 860, 633, Some(67)),
            (500, 258_100, 860, 653, Some(67)),
        ];
        let mut tracks = [AwardTrack::default(); MAX_TRACKS];
        let mut ev = Vec::new();
        for (f, ms, x, y, v) in rows {
            step(&mut tracks, f, ms * 1_000_000, &[at(x, y, v)], &mut ev);
        }
        finish(&mut tracks, &mut ev);
        assert_eq!(
            ev.iter()
                .map(|e| (e.first_frame, e.value, e.readable))
                .collect::<Vec<_>>(),
            [(494, 67, 1)]
        );
        // A far line while the old text is still visible is a second award.
        let mut ev = Vec::new();
        step(
            &mut tracks,
            600,
            300 * S,
            &[at(515, 335, Some(67))],
            &mut ev,
        );
        step(
            &mut tracks,
            601,
            300 * S + S / 2,
            &[at(515, 320, Some(67)), at(900, 640, Some(67))],
            &mut ev,
        );
        step(
            &mut tracks,
            602,
            301 * S,
            &[at(515, 310, Some(67)), at(900, 630, Some(67))],
            &mut ev,
        );
        assert_eq!(ev.len(), 2);
        // A far line after the old text passed 70% of its life is a new award.
        let mut ev = Vec::new();
        finish(&mut tracks, &mut ev);
        ev.clear();
        step(
            &mut tracks,
            700,
            400 * S,
            &[at(515, 335, Some(67))],
            &mut ev,
        );
        step(
            &mut tracks,
            701,
            400 * S + S / 2,
            &[at(515, 320, Some(67))],
            &mut ev,
        );
        step(
            &mut tracks,
            702,
            403 * S + S / 5 * 3,
            &[at(515, 320, None)],
            &mut ev,
        );
        step(
            &mut tracks,
            703,
            403 * S + S / 5 * 4,
            &[at(900, 640, Some(67))],
            &mut ev,
        );
        step(
            &mut tracks,
            704,
            404 * S + S / 5 * 2,
            &[at(900, 630, Some(67))],
            &mut ev,
        );
        assert_eq!(
            ev.iter().map(|e| e.first_frame).collect::<Vec<_>>(),
            [700, 703]
        );
    }

    #[test]
    fn equal_awards_on_screen_together_count_twice() {
        let mut tracks = [AwardTrack::default(); MAX_TRACKS];
        let mut ev = Vec::new();
        let both = [at(1800, 900, Some(60)), at(1800, 1040, Some(60))];
        for i in 1..=3 {
            step(&mut tracks, i, i * S / 2, &both, &mut ev);
        }
        assert_eq!(
            ev.iter().map(|e| (e.value, e.readable)).collect::<Vec<_>>(),
            [(60, 1), (60, 1)]
        );
    }

    #[test]
    fn unread_and_disputed_awards_are_unknown_not_zero() {
        let mut tracks = [AwardTrack::default(); MAX_TRACKS];
        let mut ev = Vec::new();
        step(&mut tracks, 1, S, &[at(1800, 900, None)], &mut ev);
        step(&mut tracks, 2, 2 * S, &[at(1800, 890, Some(60))], &mut ev);
        step(&mut tracks, 3, 7 * S, &[], &mut ev);
        assert_eq!(
            ev,
            [AwardEvent {
                first_frame: 1,
                first_ns: S,
                value: 0,
                readable: 0
            }]
        );
        ev.clear();
        for (i, v) in [60, 66, 66].into_iter().enumerate() {
            step(
                &mut tracks,
                10 + i as u64,
                (10 + i as u64) * S,
                &[at(1800, 900, Some(v))],
                &mut ev,
            );
        }
        assert!(
            ev.is_empty(),
            "one disagreement demands a third matching read"
        );
        step(&mut tracks, 13, 13 * S, &[at(1800, 900, Some(66))], &mut ev);
        assert_eq!(
            ev.iter()
                .map(|e| (e.first_frame, e.value))
                .collect::<Vec<_>>(),
            [(10, 66)]
        );
    }

    #[test]
    fn life_occlusion_distance_and_order_rules() {
        let mut tracks = [AwardTrack::default(); MAX_TRACKS];
        let mut ev = Vec::new();
        // Seen continuously for 9 s: longer than any text lives, so a second award at 7 s.
        for i in 1..=9 {
            step(&mut tracks, i, i * S, &[at(1800, 900, Some(42))], &mut ev);
        }
        assert_eq!(ev.iter().map(|e| e.first_frame).collect::<Vec<_>>(), [1, 7]);
        finish(&mut tracks, &mut ev);
        // Occluded for 3.5 s inside its life: the same award, not a new unreadable one.
        ev.clear();
        step(&mut tracks, 30, 30 * S, &[at(1800, 900, Some(42))], &mut ev);
        step(
            &mut tracks,
            31,
            30 * S + S / 2,
            &[at(1800, 890, Some(42))],
            &mut ev,
        );
        step(&mut tracks, 32, 34 * S, &[at(1800, 940, None)], &mut ev);
        step(&mut tracks, 33, 36 * S, &[], &mut ev);
        assert_eq!(
            ev.iter()
                .map(|e| (e.first_frame, e.readable))
                .collect::<Vec<_>>(),
            [(30, 1)]
        );
        // Far apart in one frame: two awards.
        step(
            &mut tracks,
            40,
            40 * S,
            &[at(1000, 900, None), at(1800, 900, None)],
            &mut ev,
        );
        assert_eq!(tracks.iter().filter(|t| t.first_frame != 0).count(), 2);
        // Order, rules and capacity errors leave tracks and events unchanged.
        let (before, n) = (tracks, ev.len());
        assert_eq!(
            advance(&mut tracks, 40, 41 * S, &[], RULES, &mut ev),
            Err(TrackError::OutOfOrder)
        );
        assert_eq!(
            advance(&mut tracks, 41, 40 * S, &[], RULES, &mut ev),
            Err(TrackError::OutOfOrder)
        );
        let bad = TrackRules {
            confirm_reads: 0,
            ..RULES
        };
        assert_eq!(
            advance(&mut tracks, 41, 41 * S, &[], bad, &mut ev),
            Err(TrackError::InvalidRules)
        );
        let crowd: Vec<AwardSighting> = (0..9).map(|i| at(100 + i * 400, 100, Some(1))).collect();
        assert_eq!(
            advance(&mut tracks, 41, 41 * S, &crowd, RULES, &mut ev),
            Err(TrackError::TooManyTracks)
        );
        assert_eq!((tracks, ev.len()), (before, n));
    }
}
