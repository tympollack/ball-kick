# ADR 0002: World FFA Multiplayer — Async Ghost Friends vs. Live Realtime Rooms

- **Status:** Accepted
- **Date:** 2026-12-31
- **Story / Task:** `STORY-BK-WORLD-FFA-SANDBOX` / `TASK-BK-FFA-GHOST-COOP-SPEC`

## Context

Ball-Kick's World FFA Neighborhood lets casual players stroll seed-generated suburban blocks (`16 m` chunks, `3x3` active ring) using daily step budgets from `StepBudgetLedger`, smash props persisted sparsely in `ballkick.world_deltas`, and dodge the comedic 5-tier Neighborhood Grumble Meter.

Per `AGENTS.md` Rule #11, **all multiplayer players currently logged in share one active casual event room** — there are no ranked ladders and no `minPlayers`/`maxPlayers` room splitting. We need to choose how friends and crowd presence are synchronized in World FFA without ballooning egress, physics hosting cost, or anti-cheat complexity.

## Options Considered

| Dimension | Option A: Async Ghost Friends + Shared Block Totals | Option B: Authoritative Live 2–4 Player Realtime Rooms |
| --- | --- | --- |
| **Network Cost / Bandwidth** | Very low (`~1.2 KB` checkpoint blob per run, fetched lazily on chunk load) | Moderate–high (`20–30 Hz` snapshots × player count; continuous WebSocket/relay egress) |
| **Server Compute** | Zero persistent physics server (writes flow via idempotent `ballkick.submit_trial_run` / `record_world_delta`) | Requires dedicated authoritative sim host or trusted relay to prevent ball desync & teleport cheats |
| **Offline / Mobile Resilience** | Seamless — plays locally at 60 FPS, syncs when back online | Sensitive to Wi-Fi/cellular jitter and backgrounding on iOS Safari / Android Chrome |
| **Anti-Cheat Surface** | Simple integer bounds (`HubSubmissionValidator`, `max damage`, `is_tuning_dirty` guard) | Harder — requires server-side kick validation, lag compensation, and rate limiting |
| **Crowd Readability** | Clean (`maxVisibleBalls` + ghost playback fade) | Gets noisy quickly without aggressive visual culling |

## Decision

1. **Default for World FFA Phase 3 (Locked Now):** Ship **Async Ghost Friends + Shared Block Totals**.
   - Every completed run produces a compact delta-encoded ghost payload strictly capped at **`<= 64 KB` JSONB** (`ballkick.trial_runs.ghost_checkpoints`), with target nominal size **`<= 4 KB` per 60 s run** (~1 Hz sampled position/kick vectors + event markers).
   - Sparse world deltas (`ballkick.world_deltas`) keep unvisited/intact chunks at **`0` rows** and use lazy timestamp evaluation (`now - broken_at >= repair_duration_sec`) for municipal repairs.
   - Shared Daily Event room presence continues using the existing single-room `RoomPresenceBridge` (`maxVisibleBalls` cap for readability).
2. **Deferred to Later Phase (Optional Co-Op Wrecking):** Live authoritative 2–4 player Realtime ball-physics co-op is explicitly deferred until after Phase 4 mobile profiling and server-relay cost benchmarks validate steady-state concurrency.
   - When introduced, keep it strictly opt-in alongside the single shared casual event room — never splitting rooms by player-count tiers or ranked ladders.

## Consequences

- **Positive:** Near-zero idle hosting cost, rock-solid 60 FPS mobile/WebGL play, simple anti-cheat verification through `HubSubmissionValidator` + `service_role` RPCs, and trivial offline retry queuing.
- **Trade-off:** True ball-to-ball mid-air collisions between two live remote players wait for the optional Phase 4+ relay milestone; players still share the same live room, structure HP bar, Daily Event highlights, and ghost replays today.
