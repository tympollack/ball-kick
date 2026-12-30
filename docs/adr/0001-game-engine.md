# ADR 0001: Game Engine Selection — Unity (Pure-C# `SimCore` + Thin Unity Scenes)

- **Status:** Accepted
- **Date:** 2026-12-30
- **Task Reference:** `TASK-BK-ADR-ENGINE-SPIKE`
- **Story Reference:** `STORY-BK-ENGINE-REPO`
- **Owner:** Tymz (SunShade Systems)

## Context

*Ball-Kick* is a single-verb, charge-kick-shatter physics destruction game with:

1. Tactile rigid-body destruction chains (explosive ricochets, glass/ceramic shatters, progressive damage).
2. Deterministic, replayable seeded landscapes (`whole-number` config invariants, ghost runs, daily boards).
3. Mobile-first phygital step-budget gameplay reading real pedometer and health sensors (`Health Connect` on Android, `CoreMotion` / `HealthKit` on iOS).
4. Cross-repo ecosystem integration with SunShade Hub (`hub.sunshade.icu` / `hub-stag.sunshade.icu`), the isolated `ballkick` PostgreSQL schema in `sunshade-db-platform`, and `@digitalcanopy/*` companion-web/media packages (`assets`, `achievements`, `dramacast`, `reels-engine`, `ui`, `logging`).
5. AI-agent-friendly development where autonomous agents can author, refactor, and test gameplay rules without wrestling opaque binary scene graphs.

We evaluated three candidate engines in a time-boxed architecture spike:

- **Option A — Unity (Pure-C# `SimCore` + thin Unity scenes)**
- **Option B — Web 3D (Three.js + Rapier WASM)**
- **Option C — Godot 4 (C# + GDScript)**

## Evaluation Matrix

| Criterion | Unity (Pure-C# `SimCore` + Thin Scenes) | Web 3D (Three.js + Rapier WASM) | Godot 4 (C# / `.tscn`) |
| :--- | :--- | :--- | :--- |
| **Charge-kick-shatter physics feel** | Strong. Mature 3D rigid-body tuning, joints, hitstop, particle bursts, and mobile GPU profiling. | Good for lightweight prototypes; complex multi-debris chains throttle mobile Safari/WebView GC. | Good for 2D/mid-3D; Jolt/GodotPhysics mobile destruction profiling is less battle-tested. |
| **Mobile build size & store path** | Acceptable (~35–60 MB stripped IL2CPP AAB/IPA with R2 asset streaming). First-class App Store & Play Store tooling. | Smallest initial load; requires Capacitor/WebView wrapper for stores, haptics, and background step sync. | Small (~25–45 MB); iOS C# AOT exports still carry tighter edge-case constraints than Unity IL2CPP. |
| **AI-agent diff readability** | High *inside `src/SimCore/`* (pure C# `.cs` + NUnit/xUnit tests + JSON configs). Guarded in `unity/Assets/Scenes/`. | Highest overall (pure TypeScript + JSON), though shaders/asset graphs still add friction. | High for scripts and `.tscn` text scenes, but fewer turnkey C# headless CI examples. |
| **Deterministic replay feasibility** | High when `SimCore` owns the `1/60s` fixed-timestep accumulator, seeded PRNG, and integer/whole-number rules. | Moderate; floating-point divergence across browser JS/WASM engines makes long ghost replays fragile. | High with a pure-C# core, identical boundary pattern to Unity. |
| **Mobile pedometer & health plugins** | Mature native plugins and C# bridges for Android Health Connect, `Sensor.TYPE_STEP_COUNTER`, iOS `CMPedometer`, and HealthKit. | Requires custom native bridge plugins in Capacitor/TWA; poor background reliability in pure browser tabs. | Fewer maintained, store-audited Health Connect / HealthKit plugins; requires custom native GDExtensions. |
| **Ecosystem / `@digitalcanopy/*` bridge** | Clean HTTPS/JSON contract with Hub PKCE deep links (`ballkick://auth`), R2 asset manifests, and companion web UI. | Native npm consumption of `@digitalcanopy/*` packages, at the cost of native mobile sensor ergonomics. | Clean HTTPS/JSON contract, equivalent to Unity for backend/R2 integration. |
| **Downstream roadmap alignment** | Matches every downstream `ball-kick` task specification (Pure-C# `SimCore`, Unity client stubs, DevOverlay). | Would require rewriting all client presentation and physics specs across Phases 1–4. | Would require rewriting client presentation and plugin specs across Phases 1–4. |

## Decision

**Lock Option A: Unity with a strict Pure-C# `SimCore` assembly and thin Unity presentation scenes.**

No raw game binaries (`.fbx`, `.blend`, `.psd`, `.wav`, `.mp4`, `.unitypackage`, builds) live in git. All heavy media ships through `@digitalcanopy/assets` manifests and Cloudflare R2 streaming (configured in `STORY-BK-ASSETS-R2-PIPELINE`).

## Architecture Boundaries & Folder Rules

```text
ball-kick/
├── src/
│   └── SimCore/                  # Pure C# simulation core. ZERO UnityEngine references.
│       ├── Clock/                # 1/60s fixed-timestep accumulator
│       ├── Random/               # Deterministic seeded PRNG interfaces
│       ├── Commands/             # Immutable KickCommand & input event structs
│       ├── Config/               # Whole-number hot-reloadable ConfigRegistry
│       ├── Fixtures/             # Loaders targeting fixtures/mock/*.json
│       └── Interfaces/           # IStepCounterProvider, IPropCatalog, IHubClient
├── tests/
│   └── SimCore.Tests/            # Headless CLI tests (`dotnet test`), zero engine UI
├── unity/                        # Thin Unity client (scenes, VFX, audio, haptics, input)
│   └── Assets/
│       ├── Scenes/               # Minimal bootstrap & presentation scenes (guarded)
│       ├── Scripts/              # Thin adapters translating SimCore snapshots to visuals
│       └── Plugins/              # Native Android/iOS pedometer & PKCE deep-link bridges
├── fixtures/
│   └── mock/                     # Zero-secret deterministic JSON fixtures (shared by CLI + C#)
├── scripts/                      # Zero-dependency Node.js CI validators, seed_mock, boundary checks
└── docs/                         # Narrative guides, ADRs, setup docs
```

**Hard Boundary Invariant:** No file under `src/SimCore/` or `tests/SimCore.Tests/` may import `UnityEngine`, `UnityEditor`, or platform UI SDKs. CI enforces this automatically via `scripts/check_boundaries.mjs`.

## Binary Scene & Merge Strategy

1. **Force Text Serialization:** Unity Editor must stay locked to `Asset Serialization = Force Text` and `Version Control = Visible Meta Files`.
2. **Smart Merge Attributes:** `.gitattributes` registers `merge=unityyamlmerge` for `*.unity`, `*.prefab`, `*.mat`, `*.asset`, `*.meta`, `*.controller`, and `*.anim`.
3. **Data Over Scene State:** Tuning values, prop catalogs, room layouts, skins, and drop tables live in human-readable JSON/config files—never buried inside inspector overrides on `.unity` scenes.
4. **Thin Scenes:** Scenes contain only bootstrap containers, camera rigs, lighting hooks, and UI roots. All gameplay state is instantiated at runtime from `SimCore` snapshots.

## AI-Agent Workflow Boundaries

- **Agent-Safe Paths:** `src/SimCore/**`, `tests/**`, `fixtures/**`, `scripts/**`, `docs/**`, and root markdown files.
- **Human-Reviewed Paths:** `unity/Assets/Scenes/**`, `unity/Assets/Prefabs/**`, `unity/ProjectSettings/**`, `unity/Packages/manifest.json`.
- **Founder-Only Off-Limits Paths:** `.github/workflows/**`, auth/PKCE handlers, Supabase repository clients, and all database migrations (which live exclusively in `sunshade-db-platform/supabase/migrations/`).

## Deterministic Fixed-Timestep Plan

- `SimCore` runs a strict `1/60s` (`16.6667 ms`) fixed-timestep accumulator decoupled from display frame rate.
- All randomness routes through an injected deterministic PRNG seeded per run/landscape (whole-number seeds).
- Gameplay configuration parameters use explicit whole-number representations where replay parity matters, preventing float-formatting drift across platforms and JSON serialization.
- `KickCommand` inputs are immutable value records timestamped by tick index, enabling deterministic replay, ghost runs, and server-side sanity checks.

## Mobile Pedometer & Health Plugin Path

`SimCore` depends only on `IStepCounterProvider` returning normalized daily integer step counts (`0`, `1200`, `5400`, `12000`, etc.). Platform adapters live under `unity/Assets/Plugins/`:

- **Android:** `Sensor.TYPE_STEP_COUNTER` (foreground live delta) backed by **Health Connect** for daily rollups.
- **iOS:** **CoreMotion (`CMPedometer`)** backed by **HealthKit** for daily rollups.
- **Offline / Mock Mode:** When `BALLKICK_MOCK_MODE=true`, the adapter binds to `fixtures/mock/step_budget_feeds.json` with zero OS sensor or network calls.

## `@digitalcanopy/*` Companion-Web Bridge

Unity does not execute npm packages directly. *Ball-Kick* consumes the SunShade ecosystem through thin, typed JSON/HTTPS contracts:

- **`@digitalcanopy/assets`:** Publishes versioned R2 asset manifests consumed by Unity at boot and runtime hot-swap.
- **`@digitalcanopy/achievements`:** Shares milestone IDs and unlock payload schemas with the `ballkick` schema and Hub attestations.
- **`@digitalcanopy/dramacast` & `@digitalcanopy/reels-engine`:** Receives match/chain telemetry events (e.g., 15-second explosive ricochet traces) for highlight generation and audience chaos drops.
- **`@digitalcanopy/ui` & `@digitalcanopy/analytics`:** Power the companion web routes (leaderboards, prestige edition auctions, Hub launch pages).
- **Hub PKCE Auth:** Mobile clients authenticate via `ballkick://auth?code=<one_time_code>` against `hub-stag.sunshade.icu` (staging) or `hub.sunshade.icu` (production).

## Consequences

### Positive

- Gameplay rules stay fast, readable, deterministic, and testable on headless CI runners without a Unity Editor license for unit test jobs.
- Contributors and AI agents can work safely inside `src/SimCore/`, `fixtures/`, and `docs/` without breaking scenes or requiring large downloads.
- Mobile health sensors, haptics, and store builds use Unity's mature native ecosystem.

### Negative / Trade-offs

- Two toolchains are involved in full-client builds (`.NET` / `dotnet test` for `SimCore`, Unity Editor for client builds).
- Scene edits remain more merge-sensitive than pure code, mitigated by thin scenes and data-driven configs.

## Rollback Triggers

Revisit this ADR and re-evaluate **Godot 4** or **Web 3D** if any of the following occur during Phase 0–1:

1. **Unacceptable mobile binary footprint:** Stripped Android AAB or iOS IPA exceeds `100 MB` with heavy assets already offloaded to R2.
2. **Physics determinism break:** Fixed-timestep replay of the 15-second explosive kick chain (`fixtures/mock/kick_chain_15s.json`) fails to match target prop-shatter outcomes across iOS ARM64, Android ARM64, and Windows/Linux CI.
3. **CI / licensing blocker:** Headless build automation or licensing terms block automated PR verification or public bounty contributor participation.
4. **Sensor integration block:** Health Connect or HealthKit compliance review blocks shipping native pedometer adapters inside Unity within the Phase 3 schedule.
