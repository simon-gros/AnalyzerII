/* C ABI of the Rust analysis core (P01.04). Contract: docs/ABI.md.
 * Implemented by rust/analyzer-ffi; plain C so any language can bind to it. */
#ifndef ANALYZER_CORE_H
#define ANALYZER_CORE_H

#include <stddef.h>
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define ANALYZER_ABI_VERSION 1u

typedef int32_t analyzer_status;
#define ANALYZER_OK 0
#define ANALYZER_NO_EVENT 1
#define ANALYZER_ERR_NULL_ARGUMENT (-1)
#define ANALYZER_ERR_INVALID_ARGUMENT (-2)
#define ANALYZER_ERR_VERSION_MISMATCH (-3)
#define ANALYZER_ERR_INVALID_FRAME (-4)
#define ANALYZER_ERR_OUT_OF_ORDER (-5)
#define ANALYZER_ERR_BUFFER_TOO_SMALL (-6)
#define ANALYZER_ERR_QUEUE_FULL (-7)
#define ANALYZER_ERR_INVALID_STATE (-8)
#define ANALYZER_ERR_PANIC (-9)

/* Session modes (event field "mode"). */
#define ANALYZER_MODE_LIVE 0u
#define ANALYZER_MODE_REPLAY 1u
#define ANALYZER_MODE_SYNTHETIC 2u

/* End reasons (event field "reason"). */
#define ANALYZER_END_STOPPED 0u
#define ANALYZER_END_OF_STREAM 1u
#define ANALYZER_END_SOURCE_LOST 2u
#define ANALYZER_END_ERROR 3u

/* Frame descriptor, see docs/FRAME_CONTRACT.md. Set struct_size to sizeof(analyzer_frame_desc)
 * and reserved to 0. 40 bytes, no padding. */
typedef struct analyzer_frame_desc {
    uint32_t struct_size;
    uint32_t format; /* 1 = BGRA8 */
    uint64_t frame_id;
    uint64_t monotonic_ns;
    uint32_t width;
    uint32_t height;
    uint32_t stride_bytes;
    uint32_t reserved;
} analyzer_frame_desc;

/* Opaque session handle. One thread at a time per session. */
typedef struct analyzer_session analyzer_session;

uint32_t analyzer_abi_version(void);

/* Static NUL-terminated name of a status, for diagnostics. Never NULL; do not free. */
const char* analyzer_status_name(analyzer_status status);

/* Creates a session and queues its session.started event. Pass ANALYZER_ABI_VERSION.
 * Strings are UTF-8 with explicit lengths (no NUL needed). On failure *out_session is NULL. */
analyzer_status analyzer_session_create(uint32_t abi_version, const char* session_id, size_t session_id_len,
                                        const char* profile_id, size_t profile_id_len, uint32_t mode,
                                        uint64_t start_monotonic_ns, analyzer_session** out_session);

/* Frees the session and unread events. NULL is ignored. Do not use the handle afterwards. */
void analyzer_session_destroy(analyzer_session* session);

/* Validates the frame and queues its observations. Pixels are only read during the call;
 * the caller keeps ownership. ANALYZER_ERR_QUEUE_FULL: read events, then submit again. */
analyzer_status analyzer_session_submit_frame(analyzer_session* session, const analyzer_frame_desc* desc,
                                              const uint8_t* pixels, size_t pixels_len);

/* Queues session.ended; the session then accepts no more frames. */
analyzer_status analyzer_session_finish(analyzer_session* session, uint32_t reason, uint64_t monotonic_ns);

/* Copies the next event (one NDJSON line, no newline, no NUL) into buffer and removes it.
 * If buffer_len is too small: nothing is removed, *out_len = required size,
 * ANALYZER_ERR_BUFFER_TOO_SMALL. If no event is queued: *out_len = 0, ANALYZER_NO_EVENT. */
analyzer_status analyzer_session_next_event(analyzer_session* session, char* buffer, size_t buffer_len,
                                            size_t* out_len);

/* Profile resolution (P04.03, additive in ABI version 1): request is UTF-8 JSON (<= 16 MiB,
 * see docs/ABI.md). Writes a UTF-8 JSON result without NUL. Profile and layout problems are
 * reported inside the result with ANALYZER_OK; a malformed request returns
 * ANALYZER_ERR_INVALID_ARGUMENT with *out_len = 0. If buffer_len is too small: nothing is
 * written, *out_len = required size, ANALYZER_ERR_BUFFER_TOO_SMALL. Pure; no session needed. */
analyzer_status analyzer_profile_resolve(uint32_t abi_version, const char* request, size_t request_len,
                                         char* buffer, size_t buffer_len, size_t* out_len);

/* Anchored live strip, tightly packed BGRA8. Only OK writes out_bp; NO_EVENT means unknown. */
analyzer_status analyzer_bar_measure(uint32_t abi_version, const uint8_t* request, size_t request_len,
    uint64_t frame_id, uint64_t monotonic_ns, const uint8_t* pixels, size_t pixels_len, uint16_t* out_bp);

/* Same inputs, disjoint outputs. Mode on OK: 0 generic, 1 rested XP, 2 normal XP. */
analyzer_status analyzer_bar_sample(uint32_t abi_version, const uint8_t* request, size_t request_len,
    uint64_t frame_id, uint64_t monotonic_ns, const uint8_t* pixels, size_t pixels_len, uint16_t* out_bp, uint8_t* out_mode);

/* One immutable calibration per strip. Only OK transfers ownership; release after the last read. */
typedef struct analyzer_bar_plan analyzer_bar_plan;
analyzer_status analyzer_bar_prepare(uint32_t abi_version, const uint8_t* request, size_t request_len,
    analyzer_bar_plan** out_plan);
analyzer_status analyzer_bar_read(const analyzer_bar_plan* plan, uint64_t frame_id, uint64_t monotonic_ns,
    const uint8_t* pixels, size_t pixels_len, uint16_t* out_bp, uint8_t* out_mode);
analyzer_status analyzer_bar_release(analyzer_bar_plan* plan);

typedef struct analyzer_xp_position {
    uint64_t frame, capture_ns;
    uint32_t bp, mode;
} analyzer_xp_position;
/* Four ordered samples from one uninterrupted watch. OK only on a confirmed geometric rise. */
analyzer_status analyzer_xp_bar_rise(uint32_t abi_version, const analyzer_xp_position points[4], uint64_t lifetime_ns);
/* Additive v1: basis points of the current level per active hour and seconds to level; NaN when unavailable. */
analyzer_status analyzer_xp_bar_pace(uint32_t abi_version, uint32_t gained_bp, uint64_t active_ns, uint32_t current_bp,
                                     uint64_t warmup_ns, double *rate_bp_per_hour, double *eta_seconds);

/* P17.01 ledger (additive v1). Pure reconcile; the caller owns the bounded entry list. */
#define ANALYZER_LEDGER_GAIN 1u
#define ANALYZER_LEDGER_GAP 2u
#define ANALYZER_LEDGER_BASELINE 3u
typedef struct analyzer_ledger_entry {
    uint64_t source, sequence, capture_ns;
    int64_t amount;
    uint32_t signal, kind;
} analyzer_ledger_entry;
typedef struct analyzer_ledger_summary {
    uint64_t events, duplicates, rejected, gaps, baselines;
    int64_t total, since_baseline;
} analyzer_ledger_summary;
analyzer_status analyzer_ledger_reconcile(uint32_t abi_version, const analyzer_ledger_entry* entries, size_t len,
    uint32_t signal, uint64_t source, analyzer_ledger_summary* out_summary);

/* P16.03 rolling rate (additive v1). Spans are covered [start, end) time; gains are credited amounts. */
typedef struct analyzer_covered_span { uint64_t start_ns, end_ns; } analyzer_covered_span;
typedef struct analyzer_timed_gain { uint64_t at_ns, amount; } analyzer_timed_gain;
typedef struct analyzer_rolling_rate_result {
    double active_per_hour, elapsed_per_hour;
    uint64_t gained, covered_ns, elapsed_ns;
} analyzer_rolling_rate_result;
analyzer_status analyzer_rolling_rate(uint32_t abi_version, const analyzer_covered_span* spans, size_t span_count,
    const analyzer_timed_gain* gains, size_t gain_count, uint64_t now_ns, uint64_t window_ns, uint64_t warmup_ns,
    uint64_t since_ns, analyzer_rolling_rate_result* out);

/* P32.01/.02 floating award text (additive v1). rgb is 0xRRGGBB; tracks are exactly 8 caller-owned slots. */
typedef struct analyzer_text_box { uint32_t x, y, width, height; } analyzer_text_box;
typedef struct analyzer_award_line {
    analyzer_text_box line, digits;
    uint32_t digit_count, complete;
} analyzer_award_line;
typedef struct analyzer_award_track {
    uint64_t first_frame, first_ns, last_frame, last_ns;
    uint32_t x, y, value, agree, conflicts, emitted;
} analyzer_award_track;
typedef struct analyzer_award_sighting { analyzer_text_box line; uint32_t value, has_value; } analyzer_award_sighting;
typedef struct analyzer_award_event { uint64_t first_frame, first_ns; uint32_t value, readable; } analyzer_award_event;
analyzer_status analyzer_award_lines(uint32_t abi_version, const uint8_t* pixels, size_t len, uint32_t width, uint32_t height,
    uint32_t stride, uint32_t rgb, uint32_t tolerance, uint32_t glyph_height, analyzer_award_line* lines, size_t capacity,
    size_t* count);
analyzer_status analyzer_award_advance(uint32_t abi_version, analyzer_award_track tracks[8], uint64_t frame, uint64_t now_ns,
    const analyzer_award_sighting* sightings, size_t sighting_count, uint32_t glyph_height, uint64_t max_life_ns,
    uint32_t confirm_reads, analyzer_award_event* events, size_t capacity, size_t* count);
analyzer_status analyzer_award_finish(uint32_t abi_version, analyzer_award_track tracks[8], analyzer_award_event* events,
    size_t capacity, size_t* count);

/* Floating numbers such as damage (additive v1): digits-only lines; value-gated tracks reuse award tracks and events. */
typedef struct analyzer_number_line {
    analyzer_text_box line, digits;
    uint32_t digit_count, glyph_height;
} analyzer_number_line;
analyzer_status analyzer_number_lines(uint32_t abi_version, const uint8_t* pixels, size_t len, uint32_t width, uint32_t height,
    uint32_t stride, uint32_t rgb, uint32_t tolerance, uint32_t glyph_height, analyzer_number_line* lines, size_t capacity,
    size_t* count);
analyzer_status analyzer_number_advance(uint32_t abi_version, analyzer_award_track tracks[8], uint64_t frame, uint64_t now_ns,
    const analyzer_award_sighting* sightings, size_t sighting_count, uint32_t glyph_height, uint64_t max_life_ns,
    uint32_t confirm_reads, analyzer_award_event* events, size_t capacity, size_t* count);

/* Combat HUD plan (additive v1): named colorCoverage and colorState detectors read together from one crop.
 * kind: 0 unknown, 1 fill (value = basis points), 2 no fill, 3 state (value = state index), 4 no state. */
typedef struct analyzer_hud_plan analyzer_hud_plan;
typedef struct analyzer_hud_reading { uint32_t kind, value, coverage_bp; } analyzer_hud_reading;
analyzer_status analyzer_hud_prepare(uint32_t abi_version, const uint8_t* request, size_t request_len,
    analyzer_hud_plan** out_plan);
analyzer_status analyzer_hud_read(const analyzer_hud_plan* plan, uint64_t frame_id, uint64_t monotonic_ns,
    const uint8_t* pixels, size_t pixels_len, analyzer_hud_reading* readings, size_t capacity, size_t* count);
analyzer_status analyzer_hud_release(analyzer_hud_plan* plan);

/* Pure offline health replay v1 (<= 4 MiB); same buffer contract as profile resolution. */
analyzer_status analyzer_health_replay(uint32_t abi_version, const char* request, size_t request_len,
                                        char* buffer, size_t buffer_len, size_t* out_len);

/* Pure fishing chat step v1: tracker state and one frame's chat lines in, new state and events
   out (docs/FISHING.md). Same buffer contract as profile resolution. */
analyzer_status analyzer_fishing_step(uint32_t abi_version, const char* request, size_t request_len,
                                       char* buffer, size_t buffer_len, size_t* out_len);

/* Pure offline threat replay v1 (<= 4 MiB); same buffer contract as profile resolution. */
analyzer_status analyzer_threat_replay(uint32_t abi_version, const char* request, size_t request_len,
                                        char* buffer, size_t buffer_len, size_t* out_len);

/* Test hook: panics inside the library to prove containment. Returns ANALYZER_ERR_PANIC and
 * poisons session (if not NULL): later calls on it return ANALYZER_ERR_INVALID_STATE. */
analyzer_status analyzer_debug_panic(analyzer_session* session);

#ifdef __cplusplus
}
#endif

#endif /* ANALYZER_CORE_H */