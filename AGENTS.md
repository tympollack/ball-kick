# Ball-Kick Agent Guidelines

You are working in `ball-kick`, a single-verb physics destruction game built with Unity and a pure-C# `SimCore` simulation layer for SunShade Systems.

## Non-Negotiable Ecosystem Guardrails

1. **Windows PowerShell Syntax:** Never chain shell commands with `&&`. Use `;` or separate lines.
2. **Portable Paths:** Never commit hardcoded local paths (`C:\Users\...`). Use repository-relative POSIX paths only.
3. **Database Migration Law:** Never create `supabase/migrations/*.sql` files in this repository. All `ballkick.*` migrations, RPCs, and RLS policies live exclusively in `sunshade-db-platform/supabase/migrations/`.
4. **Staging Hostnames:** Always use `-stag` subdomains (`hub-stag.sunshade.icu`, `docs-stag.sunshade.icu`), never `-staging`.
5. **Pure-Sim Boundary:** Never import `UnityEngine`, `UnityEditor`, or platform UI SDKs inside `src/SimCore/` or `tests/SimCore.Tests/`.
6. **Zero Fake Data & Zero Secrets:** Gate all sample props, traces, step feeds, and Hub profiles strictly behind `BALLKICK_MOCK_MODE=true`. Never commit `.env` or live keys.
7. **Zero Raw Binaries:** Do not commit `.fbx`, `.blend`, `.psd`, `.wav`, `.mp4`, `.unitypackage`, `.apk`, `.aab`, or `.ipa` files. Ship assets through `@digitalcanopy/assets` and Cloudflare R2.
8. **Git & DCO Hygiene:** Branch off `staging` as `feat/<REF-ID>` or `fix/<REF-ID>`. Always commit with `git commit -s` and tag commits with `[<TASK-REF-ID>]`. Never push directly to `main` or `staging`.
9. **Package Naming:** Use the `@digitalcanopy/` prefix for all SunShade ecosystem packages.
10. **Founder-Only Off-Limits Paths:** Do not edit `.github/workflows/**`, `unity/Assets/Plugins/**`, `unity/Assets/Scenes/**`, `unity/ProjectSettings/**`, auth/PKCE handlers, or live Supabase clients without explicit founder instruction.
11. **Casual Daily Events & Single Shared Event Room:** Never add ranked ladders, ranked normalization toggles, `oneRankedEntryPerAccountPerDailyBucket` caps, or `minPlayers`/`maxPlayers` room tier splitting. Wild ball skins and quirks stay active in Daily Events (calm Backyard Toy Mode gates chaos via `chaosEnabled`). All currently logged-in multiplayer players share one active room per daily event window; treat scenes (den, yard, cul-de-sac, park, plaza) as rotating/selectable stages and seeds, using `maxVisibleBalls` and flexible scene HP scaling for crowd readability. Keep `isTuningDirty` strictly as a dev-tuning guard (`Daily Event` vs. `Sandbox / Tuned`).

## Common Commands

```bash
# Prepare zero-secret offline environment
cp .env.example .env

# Verify pure-sim import boundaries
node scripts/check_boundaries.mjs

# Validate deterministic mock fixtures (zero network)
node scripts/seed_mock.mjs

# Run offline sandbox unit tests
node --test scripts/tests/*.test.mjs
```

When `SimCore` `.csproj` files are present:

```bash
dotnet test --configuration Release
```

## Key References

- [ADR 0001: Game Engine Selection](./docs/adr/0001-game-engine.md)
- [README.md](./README.md)
- [ARCHITECTURE.md](./ARCHITECTURE.md)
- [CONTRIBUTING.md](./CONTRIBUTING.md)
