# External reference data and live contextual intelligence

Status: partial (P33). Offline curated packs and builder are present; managed runtime lookup/enrichment is planned. AnalyzerII's OCR measurements are the source of truth for observed activity. External reference data enriches that activity with item metadata, acquisition context and statistical estimates. It must not change observed counts, EXP, gold or measured rates.

Implementation checkpoint (2026-12-14): curated Hunter and starting-region packs, SQLite schema and offline builder/query tooling are committed; runtime tests, compatible managed reader and live enrichment remain pending. No provider adapter, OCR entity trigger, edition-safe cache, request path or contextual detail view is implemented. P32 sample rates and manual numeric OCR snapshots are not item identities or reference enrichment.

## 1. Preferred provider and on-demand lookup scope

Wowhead is the preferred reference provider for the target edition. Configure edition, locale and source URL templates locally. Never silently substitute another edition.

The runtime service resolves compatible local reference packs first, then permitted cache, then a targeted external request only on a missing or stale field. It reacts to newly qualified OCR-observed entities during actual gameplay (or an operator request for an already observed entity): items, NPCs, spells, abilities, quests, recipes, objects and other types supported by the edition and permitted access. Resolve canonical identity, then populate a reusable contextual sheet with available metadata. No broad crawling or enumeration. A directly relevant relationship may be shown when returned by the permitted source; do not recursively fetch unrelated records. Unrecognized or ambiguous observations stay unresolved. No request on every frame.

Provider documentation: https://www.wowhead.com/tooltips and https://www.wowhead.com/faq. Implement the lookup adapter against available supported or permitted entity-level access methods, including item pages and tooltips where permitted. An unrestricted database API has not been established, and the limited lookup scope does not itself establish permission for automated access. Respect applicable access terms and rate limits; do not bypass blocks or access controls. If a field is unavailable through the usable access method, retain the OCR observation and provide a direct entity-page link or permitted import/manual lookup. Lack of a bulk dataset must not delay development of the on-demand adapter, cache, matching, UI, or synthetic tests. No bulk replication or copied guide/comment corpus.

## 2. Data contracts and identity resolution

ReferenceKey: provider, edition, locale, entity_kind, stable provider identifier, optional version/build and variant key.
ReferenceRecord: canonical name, item quality, item/required level, category, binding, stack limit, known stats, vendor value (exact currency denomination), permitted icon/link, quest/recipe relevance, acquisition sources, retrieved_at, data_as_of (if provided), source URL, license/access mode, freshness, match confidence and unavailable-field reasons.
DropSource: entity/source ID, kind (creature, encounter, container, gathering, quest, vendor, crafting or other), location/zone, conditions, difficulty, source-specific probability if reported, sample size/success count if available, quantity range if available, data version, source URL and freshness.

Use stable identifiers scoped to edition and variant; resolve OCR using exact normalized name, locale aliases and contextual evidence such as tooltip, observed source and quality when readable. Keep candidate list and confidence; require explicit selection for ambiguity. Do not merge items with different random suffixes or materially different variants without verified identity. Keep raw observed identity intact and attach enrichment separately so a corrected mapping never duplicates loot. Unknown item metadata remains unknown.

### Entity-specific sheets

All sheets carry entity kind, canonical provider ID, edition/build context, locale, name, variant/rank, source URL, retrieved time, freshness, identity evidence and unavailable-field reasons. Store typed extensions rather than forcing every entity into an item schema.

| Type | Contextual fields when available |
| --- | --- |
| Item | Quality, stats, requirements, binding, vendor value, uses, acquisition and source-specific drop chance |
| NPC | Type, documented level range, zones, role, quest/vendor relationships and known drop sources |
| Spell or ability | Rank, class/requirements, documented effect, resource cost, duration, range and base cooldown |
| Quest | Requirements, objectives, documented NPCs, rewards and prerequisites |
| Recipe/profession | Skill requirements, materials, output and acquisition |
| Object/other supported entity | Type-specific documented interactions, requirements and associated context |

Reference facts must remain distinct from live evidence: documented NPC zones are not current tracked locations, base spell cooldown is not current readiness, and item source probability is not the measured drop frequency. An observed action may link to its recognized spell/ability/entity; the action's actual timing or outcome remains an observation, not a database fact.

Resolve using kind, edition, locale, name, rank/variant and visible contextual cues. Same-name ambiguity requires evidence or operator confirmation. A spell/ability may share a provider identifier only if verified. No automatic external game action follows from a reference match.

## 3. Dashboard integration

Earnings & Drops: per-item rows and graph tooltips include observed quantity/rate, reference quality tier, source-specific drop chance (not overall rarity), source context, sample size, freshness and reference link. Selecting a row opens a detail pane with known item stats, requirements, binding, vendor value, acquisition sources and tips. Preserve independent chart colors for item identity; use quality color and text badge in the ledger rather than forcing multiple same-quality series to share a color.

Additional views: inventory (item purpose, quest/recipe relevance and vendor value), fishing and professions (possible acquisition sources and known material uses), quests (requirements and source links), equipment (known stats and requirements), and Overview (recent rare drops/watchlist). Enable user-selected notifications for confirmed rare-quality or low-probability loot only when identity and relevant reference source are reliably matched; show why an alert fired. Provide source-linked contextual tips and original guide links. Do not label community tips as confirmed game rules; no copied full guide or comment corpus. If reference data is missing, show the observation and a manual lookup link.

### Live contextual feedback

Show recognized entities and pending/resolved/ambiguous/unavailable sheet status during play. Populate relevant panes asynchronously without blocking OCR or interrupting the player. Contextual recommendations and opt-in notifications may combine qualified current observations and sourced facts; explain the rule and confidence. Reference enrichment may annotate observed events but never generate fictitious events or act as current game state. Provide a source link and user-assisted lookup if automatic access is unavailable.

## 4. Statistical interpretation

Item quality and drop probability are distinct; a high-quality item can be common from a particular source and a low-quality quest item can be uncommon. A probability belongs to a defined acquisition source and condition, not the item globally. Multiple reported rates should be shown as separate rows rather than averaged arbitrarily. Reference probabilities may change with patches, samples and conditional mechanics. A missing record is not a zero chance.

When local observed eligible attempts and matched drops are reliable, compare the fraction of attempts with at least one drop to the reference probability, and separately report units/attempt. Do not infer attempts from unrelated kills or assume each observed item corresponds to a separate successful attempt. Display sample count, interval (Wilson 95% for binary trials where applicable), matching conditions and incomplete coverage. If an independent fixed probability p applies, expected attempts to first success = 1/p, probability of at least one success in n attempts = 1-(1-p)^n. Show assumptions, not a guarantee; with p=0, unknown, conditional quest mechanics, pity or changing probabilities, omit unsupported calculations. Fixture: p=.02 implies 50 expected attempts and about 63.58% chance in 50 independent attempts; neither predicts the next drop.

Vendor-value estimate = sum of observed units times verified reference vendor price, kept separate from observed cash receipts, market price, realized proceeds and net Gold/hour. No invented market value or assumed sale.

## 5. Architecture and operational constraints

C# manages IReferenceProvider, asynchronous requests, opt-in settings, reference links and allowed local cache; Rust provides typed identity resolution and pure statistical analysis; C++ capture pipeline is unchanged. Use versioned normalized records; no network calls in OCR/frame loop. Cache keys include provider, edition, entity, locale and variant, with per-provider permitted TTL/retention, timestamp and stale indication. Coalesce lookups, bound queue, handle cancellation, offline, timeout, malformed responses, HTTP 429 and server errors with documented limits/backoff. Do not evade blocks, rotate identities or bypass access controls. Check the compatible edition/build-scoped curated reference pack first, then the permitted local cache. On a missing or stale field, enqueue a single entity-specific lookup for the recognized identity; coalesce duplicate requests and store available normalized fields for reuse subject to applicable retention rules. Refresh only observed or explicitly requested entities when stale and needed. No speculative runtime requests for unrelated entities; no requests per captured frame. Provide a manual browser link or permitted import when lookup is unavailable. Do not expose credentials; send minimal entity lookup data only, no screenshots, chat, user identities or telemetry. Keep reference history/export within applicable license and user privacy settings.

Replay and demo use deterministic synthetic fixtures with networking disabled. Tests include same name across editions, suffix variants, undiscovered/unknown fields, no source probabilities, conflicting providers, stale caches, provider errors, cancellation, privacy and allowed offline access, identity correction without double counting, rare alert deduplication and probability calculations. Use mock responses to verify the complete OCR → lookup → enrichment flow independently of live network access. Validate real item-level access and edition support when available; link-only/manual lookup remains functional if a requested field or access method is unavailable. Test that ten repeated OCR observations of the same item generate at most one coalesced lookup per cache refresh, and that unrelated item IDs are never enumerated.

## 6. Live acceptance

Start with a genuine OCR-observed item in an authorized running game; show automatic lookup, matched canonical identity, populated sheet and subsequent cache hit. Repeat for an observed NPC and spell/ability where edition support permits; extend to quests, recipes and objects as evidence becomes available. Validate provider access and returned fields on the actual edition. Capture sanitized local diagnostic evidence and measure lookup and UI latency separately from OCR. Test name collisions, wrong entity kind, rank/variant mismatches, edition mismatch, unavailable fields, offline and cancellation. Synthetic fixtures remain regression evidence; a real lookup must not be claimed when only a mock or direct browser link works.

## Ontology mapping and edition coverage

The designated edition has a publicly accessible, separately scoped Wowhead database and tools (see S12 in GAME_ONTOLOGY.md). That establishes reference categories, not a supported programmatic API. Extend typed definitions as needed for trainer ranks, weapon skills, talents/perks, factions/reputation requirements, currencies, supply contracts, travel nodes, collection eligibility and event periods. Use only permitted, on-demand runtime lookup for observed or user-selected context; independent curated pack authoring follows GAME_DATABASE.md; preserve source/date and build compatibility. Never treat a reference record as observed ownership, unlocked travel, current NPC availability, actual currency or a completed objective.

## Prepopulated Game Database (P33.07–P33.09)

Owner direction: add curated versioned offline reference knowledge, without requiring the game or OCR to populate stable class/spell facts. This is distinct from runtime observation-triggered enrichment. See [Game Database](GAME_DATABASE.md) and [initial Hunter pack](../game-data/README.md). Resolve compatible local seed first, then permitted cache, then targeted provider lookup. Use authorized/licensed data exports or curated factual research, retaining source/build/date and access rights; no bulk Wowhead mirroring. Reference-only minimum level does not establish trainer eligibility or actual learned state. The earlier on-demand-only constraint applies to runtime provider requests, not independent vetted seed-pack authoring.
