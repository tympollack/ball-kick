# Ball-Kick Architecture

This document defines how *Ball-Kick* separates deterministic gameplay simulation from Unity presentation, isolates database access, and connects to SunShade Systems.

## Pure-Sim vs. Engine-Scene Split

```mermaid
flowchart LR
    Input["Input & Sensor Adapters<br/>(Touch, Pad, CMPedometer, Health Connect)"] --> Cmd["Immutable KickCommand<br/>& DailyStepSnapshot"]
    Cmd --> Sim["Pure-C# SimCore<br/>(1/60s fixed step, seeded PRNG)"]
    Fixtures["fixtures/mock/*.json<br/>(BALLKICK_MOCK_MODE=true)"] -.-> Repo["Repository Interfaces<br/>(IPropCatalog, IStepCounter, IHubClient)"]
    Live["Staging/Prod APIs<br/>(ballkick schema, Hub, R2)"] -.-> Repo
    Repo --> Sim
    Sim --> Snap["Immutable World Snapshot<br/>& Event Stream"]
    Snap --> Unity["Thin Unity Client<br/>(Scenes, VFX, Audio, Haptics)"]
    Snap --> Cast["@digitalcanopy/dramacast<br/>& @digitalcanopy/reels-engine"]
```

- **`src/SimCore/`** owns physics rules, scoring, charge curves, destruction ledgers, and replay logic. It never imports `UnityEngine`, `UnityEditor`, or platform UI SDKs.
- **`unity/`** renders state snapshots, plays hitstop/particle feedback, and adapts native mobile sensors to `SimCore` interfaces.
- **`fixtures/mock/`** stores deterministic JSON payloads for offline tests and previews.
- **`scripts/`** runs zero-dependency Node.js checks for engine boundaries, mock fixture integrity, and unit tests.

## Database & Identity Boundaries

- **Isolated Schema:** *Ball-Kick* persists live state inside the `ballkick` PostgreSQL schema on the shared SunShade Supabase project.
- **Migration Law:** All SQL migrations, RPCs, and RLS policies live exclusively in `sunshade-db-platform/supabase/migrations/`. Never create `.sql` migration files in this repository.
- **Hub SSO & PKCE:** Players sign in through SunShade Hub (`hub-stag.sunshade.icu` for staging and local tests, `hub.sunshade.icu` for production) using the `ballkick://auth?code=<one_time_code>` PKCE deep-link flow.
- **Offline Mock Mode:** When `BALLKICK_MOCK_MODE=true`, repository routers bind strictly to in-memory providers loaded from `fixtures/mock/*.json` with zero network calls.

## Daily Events & Shared Event Room

- **No Ranked Ladder:** *Ball-Kick* is built for casual chaos and big shared scenes—there are no ranked ladders, ranked normalization toggles, or per-account ranked entry caps. Wild ball skins, Magic 8-Ball quirks, and bank chains stay active during Daily Events (calm Backyard Toy Mode gates chaos separately via `chaosEnabled`).
- **One Shared Multiplayer Room:** Everyone currently logged in joins the single active shared room per daily event window rather than splitting across `minPlayers`/`maxPlayers` room tiers. Scenes (`den`, `yard`, `culdesac`, `park`, `plaza`) act strictly as rotating or selectable event stages/seeds.
- **Crowd Readability Levers:** `maxVisibleBalls` and flexible scene HP scaling keep sudden crowds readable without props vaporizing instantly.
- **Dev-Tuning Guard (`isTuningDirty`):** Keeps accidental `DevOverlay` slider tweaks from polluting a shared Daily Event room or emitting bogus event receipts by switching the run badge from `Daily Event` to `Sandbox / Tuned`.

## `@digitalcanopy/*` Companion-Web Bridge

Unity communicates with the TypeScript monorepo packages through versioned JSON/HTTPS contracts:

- **`@digitalcanopy/assets`:** Defines R2 CDN manifests so raw 3D models, audio, and textures never bloat git.
- **`@digitalcanopy/achievements`:** Shares unlock IDs and attestation schemas with SunShade Hub.
- **`@digitalcanopy/dramacast` & `@digitalcanopy/reels-engine`:** Consume chain telemetry traces to render highlight reels and live audience events.
- **`@digitalcanopy/ui`:** Powers companion web views (daily events, prestige edition auctions).

## Asset & Binary Policy

Raw unapproved binaries (`*.fbx`, `*.blend`, `*.psd`, `*.wav`, `*.mp4`, `*.unitypackage`, `*.apk`, `*.aab`, `*.ipa`) are blocked by `.gitignore`. Heavy assets deploy to Cloudflare R2 and load via manifest hash checks in `STORY-BK-ASSETS-R2-PIPELINE`.

## Founder-Only Off-Limits Directories

External bounty contributors must not edit these paths without explicit founder approval:

- `.github/workflows/**` — CI, DCO enforcement, security scanning, and docs dispatch.
- `supabase/migrations/**` (and all migrations in `sunshade-db-platform/supabase/migrations/`).
- `unity/Assets/Plugins/**` — Native health sensor and PKCE deep-link bridges.
- `src/SimCore/Auth/**` and any live Supabase/Hub client adapters (when added in later stories).
- `unity/Assets/Scenes/**` and `unity/ProjectSettings/**` — Guarded Unity serialization files.
