//! Regenerate the explicitly synthetic desktop preview with real tracker snapshots.
use analyzer_core::{
    cooldown::{
        Observation, State, Tracker,
        presentation::{Tick, Tile, replay_json},
        recognition::{Cast, Context, Reading},
    },
    frame::FrameDescriptor,
};
fn main() {
    let mut trackers = ["pulse", "echo", "beacon"].map(|id| Tracker::new(id, 9000, 1500).unwrap());
    // Keep each tracker snapshot alive only until its tick is serialized.
    let mut frames = Vec::new();
    for i in 0..=32u64 {
        let now = i * 250_000_000;
        let frame = FrameDescriptor {
            frame_id: i + 1,
            monotonic_ns: now,
            ..Default::default()
        };
        for (slot, t) in trackers.iter_mut().enumerate() {
            if i % 4 != 0 || (slot == 2 && (12..24).contains(&i)) {
                continue;
            }
            let (state, remaining_ms) = match slot {
                0 if i < 12 => (State::Cooldown, Some(3000 - i as u32 * 250)),
                0 if i >= 24 => (State::Active, Some(3000 - (i as u32 - 24) * 250)),
                2 if i < 24 => (State::Unavailable, None),
                _ => (State::Ready, None),
            };
            t.observe(
                &frame,
                Observation {
                    state,
                    remaining_ms,
                    confidence_bp: Some(9800),
                },
            )
            .unwrap();
        }
        let tiles = trackers
            .iter()
            .enumerate()
            .map(|(slot, t)| {
                Tile::from(&Reading {
                    local: t.snapshot(now).unwrap(),
                    context: Context {
                        shared_cooldown: Some((8..12).contains(&i)),
                        resources_available: Some(slot != 1 || i >= 4),
                        cast: Some(if (20..24).contains(&i) {
                            Cast::Channeling
                        } else {
                            Cast::Idle
                        }),
                    },
                })
            })
            .collect();
        let tick = Tick {
            manual: Some((16..20).contains(&i)),
            tiles,
        };
        frames.push(tick);
    }
    let json = replay_json(&frames).unwrap();
    let path = concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../tests/fixtures/abilities/demo.json"
    );
    let content = format!("{json}\n");
    if std::env::args().any(|a| a == "--write") {
        std::fs::write(path, content).unwrap();
    } else {
        assert_eq!(
            std::fs::read_to_string(path).unwrap().trim(),
            content.trim()
        );
    }
}
