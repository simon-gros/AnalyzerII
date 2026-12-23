//! P13.02/P13.03 fishing catch recognition from visible chat lines (pure, deterministic).
//!
//! Input is the chat region's lines, top to bottom, as read by OCR for one frame. Output is
//! the new events those lines add. Chat only grows at the bottom; old lines leave at the top
//! by scrolling or fading. A frame's lines therefore start with a run of lines already seen
//! (a suffix of the history), followed by new lines. Identity is position in that sequence,
//! never text alone, so two identical successive catches are two events.
//!
//! Precision first: when an alignment is ambiguous the tracker assumes the fewest new lines.
//! Known limit: if every line has faded and the next new line repeats the newest faded line
//! exactly, it is taken for the old line reappearing and missed.

use serde::{Deserialize, Serialize};

/// One classified chat line. Text is normalized: trimmed, single spaces, no trailing period.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum ChatLine {
    /// `You receive loot: [Item]` with an explicit `xN` quantity when shown, else 1.
    Loot { item: String, quantity: u32 },
    /// `You create: [Item]` (crafting; never a catch even though it shares the loot colour).
    Create { item: String },
    /// `Your skill in <Skill> has increased to <N>`.
    SkillUp { skill: String, level: u32 },
    /// Anything else, kept only for alignment.
    Other(String),
}

/// What a new line means for fishing.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum FishingEvent {
    /// Loot received while fishing was active (cast bar seen recently) or next to a Fishing skill-up.
    Catch {
        item: String,
        quantity: u32,
        at_ns: u64,
    },
    /// Loot without fishing evidence (mobs, chests): counted as loot, never as a catch.
    Loot {
        item: String,
        quantity: u32,
        at_ns: u64,
    },
    SkillUp {
        level: u32,
        at_ns: u64,
    },
}

fn normalize(text: &str) -> String {
    let joined = text.split_whitespace().collect::<Vec<_>>().join(" ");
    joined.trim_end_matches('.').trim_end().to_string()
}

fn bracketed(rest: &str) -> Option<(String, &str)> {
    let rest = rest.strip_prefix('[')?;
    let end = rest.find(']')?;
    let item = rest[..end].trim();
    (!item.is_empty()).then(|| (item.to_string(), rest[end + 1..].trim()))
}

/// Classify one OCR line. Malformed loot text is `Other`, never a guessed item.
pub fn classify(text: &str) -> ChatLine {
    let line = normalize(text);
    if let Some(rest) = line.strip_prefix("You receive loot:") {
        if let Some((item, tail)) = bracketed(rest.trim()) {
            let quantity = match tail {
                "" => Some(1),
                t => t
                    .strip_prefix('x')
                    .and_then(|n| n.parse::<u32>().ok())
                    .filter(|&n| n > 0),
            };
            if let Some(quantity) = quantity {
                return ChatLine::Loot { item, quantity };
            }
        }
    } else if let Some(rest) = line.strip_prefix("You create:") {
        if let Some((item, "")) = bracketed(rest.trim()) {
            return ChatLine::Create { item };
        }
    } else if let Some(rest) = line.strip_prefix("Your skill in ") {
        if let Some((skill, level)) = rest.split_once(" has increased to ") {
            if let Ok(level) = level.parse::<u32>() {
                return ChatLine::SkillUp {
                    skill: skill.to_string(),
                    level,
                };
            }
        }
    }
    ChatLine::Other(line)
}

/// Seen chat lines (bounded) and recent fishing activity for one watch. Serializable so a
/// managed caller can own the state between pure FFI steps.
#[derive(Default, Clone, Debug, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct ChatTracker {
    /// Normalized text of remembered lines, oldest first.
    history: Vec<String>,
    primed: bool,
    last_cast_ns: Option<u64>,
}

/// History kept for alignment; more than a full chat frame plus scrollback.
pub const HISTORY_LIMIT: usize = 64;
/// Loot counts as a catch when the Fishing cast bar was seen this recently.
pub const CAST_WINDOW_NS: u64 = 30_000_000_000;

impl ChatTracker {
    pub fn new() -> Self {
        Self::default()
    }

    /// Fishing cast bar visible at this time (optional corroboration from the HUD).
    pub fn observe_cast(&mut self, at_ns: u64) {
        self.last_cast_ns = Some(at_ns);
    }

    /// Forget everything (reconnect, layout change, watch restart): the next frame primes again.
    pub fn reset(&mut self) {
        *self = Self::default();
    }

    /// Lines of one frame, top to bottom. The first frame only primes history.
    pub fn observe(&mut self, at_ns: u64, lines: &[&str]) -> Vec<FishingEvent> {
        let texts: Vec<String> = lines.iter().map(|l| normalize(l)).collect();
        let lines: Vec<ChatLine> = texts.iter().map(|l| classify(l)).collect();
        if !self.primed {
            self.primed = true;
            self.remember(&texts);
            return Vec::new();
        }
        // Longest prefix of this frame that equals the end of the history.
        let max = texts.len().min(self.history.len());
        let overlap = (0..=max)
            .rev()
            .find(|&k| self.history[self.history.len() - k..] == texts[..k])
            .unwrap_or(0);
        let fresh = &lines[overlap..];
        let fishing_nearby = |i: usize| {
            let near = i.saturating_sub(1)..(i + 2).min(lines.len());
            lines[near]
                .iter()
                .any(|l| matches!(l, ChatLine::SkillUp { skill, .. } if skill == "Fishing"))
        };
        let casting = self
            .last_cast_ns
            .is_some_and(|c| at_ns >= c && at_ns - c <= CAST_WINDOW_NS);
        let mut events = Vec::new();
        for (j, line) in fresh.iter().enumerate() {
            match line {
                ChatLine::Loot { item, quantity } => {
                    let (item, quantity) = (item.clone(), *quantity);
                    events.push(if casting || fishing_nearby(overlap + j) {
                        FishingEvent::Catch {
                            item,
                            quantity,
                            at_ns,
                        }
                    } else {
                        FishingEvent::Loot {
                            item,
                            quantity,
                            at_ns,
                        }
                    });
                }
                ChatLine::SkillUp { skill, level } if skill == "Fishing" => {
                    events.push(FishingEvent::SkillUp {
                        level: *level,
                        at_ns,
                    })
                }
                _ => {}
            }
        }
        self.history.truncate(self.history.len() - overlap);
        self.remember(&texts);
        events
    }

    fn remember(&mut self, lines: &[String]) {
        self.history.extend_from_slice(lines);
        let excess = self.history.len().saturating_sub(HISTORY_LIMIT);
        self.history.drain(..excess);
    }
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct StepRequest {
    version: u32,
    #[serde(default)]
    state: Option<ChatTracker>,
    at_ns: u64,
    #[serde(default)]
    cast_seen: bool,
    lines: Vec<String>,
}

#[derive(Serialize)]
#[serde(
    rename_all = "camelCase",
    rename_all_fields = "camelCase",
    tag = "kind"
)]
enum EventOut<'a> {
    Catch {
        item: &'a str,
        quantity: u32,
        at_ns: u64,
    },
    Loot {
        item: &'a str,
        quantity: u32,
        at_ns: u64,
    },
    SkillUp {
        level: u32,
        at_ns: u64,
    },
}

/// Maximum lines per frame and characters per line accepted by `step`.
pub const MAX_LINES: usize = 32;
pub const MAX_LINE_CHARS: usize = 256;

/// Pure FFI step: `{"version":1,"state":null|{...},"atNs":n,"castSeen":bool,"lines":[...]}` to
/// `{"state":{...},"events":[{"kind":"catch","item":..,"quantity":..,"atNs":..},...]}`. The
/// caller keeps the returned state for the next frame; null state primes a new watch.
pub fn step(bytes: &[u8]) -> Option<String> {
    let request: StepRequest = serde_json::from_slice(bytes).ok()?;
    if request.version != 1
        || request.at_ns == 0
        || request.lines.len() > MAX_LINES
        || request
            .lines
            .iter()
            .any(|l| l.chars().count() > MAX_LINE_CHARS)
    {
        return None;
    }
    let mut tracker = request.state.unwrap_or_default();
    if tracker.history.len() > HISTORY_LIMIT
        || tracker.last_cast_ns.is_some_and(|c| c > request.at_ns)
    {
        return None;
    }
    if request.cast_seen {
        tracker.observe_cast(request.at_ns);
    }
    let lines: Vec<&str> = request.lines.iter().map(String::as_str).collect();
    let events = tracker.observe(request.at_ns, &lines);
    let out: Vec<EventOut> = events
        .iter()
        .map(|e| match e {
            FishingEvent::Catch {
                item,
                quantity,
                at_ns,
            } => EventOut::Catch {
                item,
                quantity: *quantity,
                at_ns: *at_ns,
            },
            FishingEvent::Loot {
                item,
                quantity,
                at_ns,
            } => EventOut::Loot {
                item,
                quantity: *quantity,
                at_ns: *at_ns,
            },
            FishingEvent::SkillUp { level, at_ns } => EventOut::SkillUp {
                level: *level,
                at_ns: *at_ns,
            },
        })
        .collect();
    serde_json::to_string(&serde_json::json!({ "state": tracker, "events": out })).ok()
}

#[cfg(test)]
mod tests {
    use super::*;

    const ROWS: &str = include_str!(concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/fishing/chat_rows.tsv"
    ));

    fn catches(events: &[FishingEvent]) -> Vec<&str> {
        events
            .iter()
            .filter_map(|e| match e {
                FishingEvent::Catch { item, .. } => Some(item.as_str()),
                _ => None,
            })
            .collect()
    }

    #[test]
    fn json_step_round_trips_state_and_rejects_bad_requests() {
        let first = step(br#"{"version":1,"state":null,"atNs":1,"castSeen":true,"lines":["You receive loot: [Raw Sagefish]"]}"#).unwrap();
        let v: serde_json::Value = serde_json::from_str(&first).unwrap();
        assert_eq!(v["events"], serde_json::json!([]), "first frame primes");
        let state = v["state"].to_string();
        let second = step(format!(
            r#"{{"version":1,"state":{state},"atNs":2,"castSeen":false,"lines":["You receive loot: [Raw Sagefish]","You receive loot: [Raw Sagefish]x2"]}}"#
        ).as_bytes()).unwrap();
        let v: serde_json::Value = serde_json::from_str(&second).unwrap();
        assert_eq!(
            v["events"],
            serde_json::json!([{"kind":"catch","item":"Raw Sagefish","quantity":2,"atNs":2}])
        );
        for bad in [
            r#"{"version":2,"atNs":1,"lines":[]}"#,
            r#"{"version":1,"atNs":0,"lines":[]}"#,
            r#"{"version":1,"atNs":1,"lines":[],"extra":1}"#,
            r#"{"version":1,"atNs":5,"state":{"history":[],"primed":true,"lastCastNs":9},"lines":[]}"#,
            "not json",
        ] {
            assert!(step(bad.as_bytes()).is_none(), "{bad}");
        }
        let many = format!(
            r#"{{"version":1,"atNs":1,"lines":[{}]}}"#,
            vec![r#""x""#; MAX_LINES + 1].join(",")
        );
        assert!(step(many.as_bytes()).is_none());
    }

    #[test]
    fn classifies_lines() {
        assert_eq!(
            classify(" You receive loot:  [Raw Longjaw Mud Snapper]. "),
            ChatLine::Loot {
                item: "Raw Longjaw Mud Snapper".into(),
                quantity: 1
            }
        );
        assert_eq!(
            classify("You receive loot: [Raw Brilliant Smallfish]x3."),
            ChatLine::Loot {
                item: "Raw Brilliant Smallfish".into(),
                quantity: 3
            }
        );
        assert_eq!(
            classify("You create: [Charred Wolf Meat]."),
            ChatLine::Create {
                item: "Charred Wolf Meat".into()
            }
        );
        assert_eq!(
            classify("Your skill in Fishing has increased to 7."),
            ChatLine::SkillUp {
                skill: "Fishing".into(),
                level: 7
            }
        );
        for malformed in [
            "You receive loot: Raw Fish",
            "You receive loot: []",
            "You receive loot: [Fish]x0",
            "You receive loot: [Fish]x?",
        ] {
            assert!(
                matches!(classify(malformed), ChatLine::Other(_)),
                "{malformed}"
            );
        }
        assert!(matches!(
            classify("[Someone] says: You receive loot: [Gold]"),
            ChatLine::Other(_)
        ));
    }

    #[test]
    fn recorded_session_counts_each_catch_once() {
        let mut tracker = ChatTracker::new();
        let mut events = Vec::new();
        for row in ROWS
            .lines()
            .filter(|l| !l.starts_with('#') && !l.starts_with("frame"))
        {
            let mut cols = row.splitn(3, '\t');
            let (_frame, ns, lines) = (
                cols.next().unwrap(),
                cols.next().unwrap(),
                cols.next().unwrap_or(""),
            );
            let lines: Vec<&str> = if lines.is_empty() {
                Vec::new()
            } else {
                lines.split(" | ").collect()
            };
            events.extend(tracker.observe(ns.parse().unwrap(), &lines));
        }
        let snapper = "Raw Longjaw Mud Snapper";
        let smallfish = "Raw Brilliant Smallfish";
        assert_eq!(
            catches(&events),
            [snapper, smallfish, snapper, snapper, snapper, smallfish]
        );
        let levels: Vec<u32> = events
            .iter()
            .filter_map(|e| match e {
                FishingEvent::SkillUp { level, .. } => Some(*level),
                _ => None,
            })
            .collect();
        assert_eq!(levels, [2, 3, 4, 5, 6, 7]);
        assert!(
            !events
                .iter()
                .any(|e| matches!(e, FishingEvent::Loot { .. })),
            "every recorded loot was fishing"
        );
    }

    #[test]
    fn identical_catches_scrolling_fading_and_priming() {
        let fish = "You receive loot: [Raw Brilliant Smallfish]";
        let mut t = ChatTracker::new();
        t.observe_cast(1);
        // Priming: visible history is not new.
        assert!(
            t.observe(1, &["You create: [Charred Wolf Meat]", fish])
                .is_empty()
        );
        // The same frame again, then the same catch twice in a row: two new catches.
        assert!(
            t.observe(2, &["You create: [Charred Wolf Meat]", fish])
                .is_empty()
        );
        assert_eq!(
            catches(&t.observe(3, &["You create: [Charred Wolf Meat]", fish, fish, fish])).len(),
            2
        );
        // Scrolling: the top line left, nothing new.
        assert!(t.observe(4, &[fish, fish, fish]).is_empty());
        // OCR adds a trailing period: still the same line.
        assert!(
            t.observe(
                5,
                &[fish, fish, "You receive loot: [Raw Brilliant Smallfish]."]
            )
            .is_empty()
        );
        // Everything faded, then reappears (mouse-over): no new events.
        assert!(t.observe(6, &[]).is_empty());
        assert!(t.observe(7, &[fish, fish]).is_empty());
        // A different catch after a fade is new.
        assert_eq!(
            catches(&t.observe(8, &["You receive loot: [Raw Longjaw Mud Snapper]"])).len(),
            1
        );
        // More new lines than fit on screen at once: all visible ones are new.
        let burst = ["You receive loot: [Raw Rockscale Cod]"; 3];
        assert_eq!(catches(&t.observe(9, &burst)).len(), 3);
    }

    #[test]
    fn loot_without_fishing_evidence_is_not_a_catch() {
        let mut t = ChatTracker::new();
        t.observe(1, &[]);
        let events = t.observe(
            2,
            &[
                "You receive loot: [Linen Cloth]x2",
                "You create: [Charred Wolf Meat]",
            ],
        );
        assert_eq!(
            events,
            [FishingEvent::Loot {
                item: "Linen Cloth".into(),
                quantity: 2,
                at_ns: 2
            }]
        );
        // Cast bar seen within 30 s makes loot a catch; older than that does not.
        t.observe_cast(10);
        assert!(matches!(
            t.observe(
                20,
                &[
                    "You create: [Charred Wolf Meat]",
                    "You receive loot: [Raw Brilliant Smallfish]"
                ]
            )[..],
            [FishingEvent::Catch { .. }]
        ));
        assert!(matches!(
            t.observe(
                10 + CAST_WINDOW_NS + 1,
                &[
                    "You receive loot: [Raw Brilliant Smallfish]",
                    "You receive loot: [Raw Sagefish]"
                ]
            )[..],
            [FishingEvent::Loot { .. }]
        ));
        // Reset (reconnect) primes again.
        t.reset();
        assert!(
            t.observe(99, &["You receive loot: [Raw Sagefish]"])
                .is_empty()
        );
    }
}
