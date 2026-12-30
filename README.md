# Ball-Kick

*Ball-Kick* is a single-verb physics destruction game where you charge a kick, ricochet through rooms, and shatter props into score chains. It runs on a pure-C# `SimCore` simulation paired with a thin Unity mobile client inside the SunShade Systems ecosystem.

## Architecture Snapshot

- **Pure-C# `SimCore` (`src/SimCore/`):** Owns the `1/60s` fixed-timestep clock, deterministic seeded PRNG, immutable `KickCommand` inputs, and replay rules with zero Unity imports.
- **Thin Unity Client (`unity/`):** Handles scenes, VFX, haptics, audio, and native mobile pedometer plugins (`Health Connect` on Android, `CoreMotion` / `HealthKit` on iOS).
- **Offline Fixtures (`fixtures/mock/`):** Holds deterministic zero-secret JSON datasets shared by CLI validators and future C# tests.
- **Zero Raw Binaries in Git:** Heavy textures, meshes, audio, and builds stream from Cloudflare R2 through `@digitalcanopy/assets` manifests.
- **Engine Decision:** Read [ADR 0001: Game Engine Selection](./docs/adr/0001-game-engine.md).

## Quickstart (Offline Mock Mode)

Run these commands from the repository root with zero live secrets and Node.js 22+:

```bash
cp .env.example .env
node scripts/check_boundaries.mjs
node scripts/seed_mock.mjs
node --test scripts/tests/*.test.mjs
```

`.env.example` defaults to `BALLKICK_MOCK_MODE=true`. Mock mode routes repository lookups to deterministic in-memory fixtures in `fixtures/mock/` and makes zero external network calls.

Set `BALLKICK_MOCK_MODE=false` and supply staging `SUPABASE_URL`, `SUPABASE_ANON_KEY`, `HUB_BASE_URL`, and `R2_ASSET_BASE_URL` values only when connecting to a live SunShade `-stag` environment.

> **Note:** Full Unity/C# `SimCore` builds begin in `STORY-BK-CORE-PHYSICS` (`TASK-BK-SIM-BOUNDARY`). When `.sln`/`.csproj` files are present, CI automatically runs `dotnet test --configuration Release`.

## Ecosystem Packages (`@digitalcanopy/*`)

*Ball-Kick* connects to the SunShade monorepo through typed JSON/HTTPS contracts under the `@digitalcanopy/` scope:

- `@digitalcanopy/assets` — Versioned R2 asset manifests and offline cache metadata.
- `@digitalcanopy/achievements` — Shared milestone IDs and reward schemas.
- `@digitalcanopy/dramacast` — Cartridge manifests and audience chaos drop events.
- `@digitalcanopy/reels-engine` — Highlight replay hooks from 15-second explosive kick chains.
- `@digitalcanopy/ui` — Shared components for companion web routes (leaderboards, auctions).
- `@digitalcanopy/analytics` & `@digitalcanopy/health` — Telemetry and release health endpoints.

## Documentation Portal

Register or verify this repository in `sunshade-docs` with:

```bash
npm run docs:add -- --repo https://github.com/tympollack/ball-kick.git --slug ball-kick
```

The central docs portal (`docs.sunshade.icu`) also tracks registered repos in `repos.json` and pulls narrative docs from `docs/`.

## Further Reading

- [ARCHITECTURE.md](./ARCHITECTURE.md) — System boundaries, schema ownership, and founder-only off-limits paths.
- [CONTRIBUTING.md](./CONTRIBUTING.md) — Branching, DCO sign-off, 4h/24h claim leases, and 20-hour sovereign baseline.
- [AGENTS.md](./AGENTS.md) — Guardrails for AI coding agents working in this repository.
- [docs/index.mdx](./docs/index.mdx) — Portal overview and setup guide.
