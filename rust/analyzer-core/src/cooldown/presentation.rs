//! Offline presentation v1. Export only derived state; no frames or OCR text.
use super::{
    Freshness, State,
    recognition::{Cast, Reading},
};
use serde::Serialize;

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Tile {
    id: String,
    state: &'static str,
    observed_ms: Option<u32>,
    estimate_ms: Option<u32>,
    status: &'static str,
    ready: bool,
}
impl<'a> From<&Reading<'a>> for Tile {
    fn from(r: &Reading<'a>) -> Self {
        let local = &r.local;
        let state = match local.current {
            State::Ready => "Ready",
            State::Active => "Active",
            State::Cooldown => "Cooldown",
            State::Unavailable => "Unavailable",
            State::Unknown => "Unknown",
        };
        let status = match local.freshness {
            Freshness::Missing => "No observation",
            Freshness::Stale => "Stale",
            Freshness::Fresh if local.current == State::Unknown => "Unconfirmed",
            _ if r.context.shared_cooldown == Some(true) => "Shared cooldown",
            _ if r.context.resources_available == Some(false) => "Insufficient resources",
            _ if r.context.cast == Some(Cast::Casting) => "Casting",
            _ if r.context.cast == Some(Cast::Channeling) => "Channeling",
            _ if r.ready_now() => "Ready now",
            _ if local.current == State::Ready => "Context unconfirmed",
            _ => "Observed",
        };
        Self {
            id: local.ability_id.to_owned(),
            state,
            status,
            ready: r.ready_now() && local.freshness == Freshness::Fresh,
            observed_ms: local.last.and_then(|s| s.observed.remaining_ms),
            estimate_ms: local.estimated_remaining_ms,
        }
    }
}

/// One display tick. The producer supplies the same ordered set of IDs every tick.
#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Tick {
    pub manual: Option<bool>,
    pub tiles: Vec<Tile>,
}

pub fn replay_json(ticks: &[Tick]) -> serde_json::Result<String> {
    #[derive(Serialize)]
    struct Replay<'a> {
        version: u32,
        ticks: &'a [Tick],
    }
    serde_json::to_string(&Replay { version: 1, ticks })
}
