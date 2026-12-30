# Contributing to Ball-Kick

These guidelines keep *Ball-Kick* safe, fair, and easy to ship for core maintainers and public bounty contributors.

## 20-Hour Sovereign Baseline

SunShade operates on an asynchronous **20-hour weekly sovereign baseline**. We do not reward crunch or late-night ping loops. Ship small, well-tested pull requests at a sustainable pace.

## Bounty Claim Lifecycle

Work items live on `track.sunshade.icu` under project `ball-kick`.

1. Pick an unclaimed `bounty-candidate` task matching your skills.
2. Respect claim leases:
   - Micro-chores (docs, copy, minor fixtures): **4-hour lease**.
   - Standard tasks (SimCore modules, tests, tooling): **24-hour lease**.
   - Leave a short status note or release your lease early if blocked.
3. Branch off `staging`: create `feat/<TASK-REF-ID>` or `fix/<TASK-REF-ID>`. Never commit directly to `main` or `staging`.
4. Target `staging` with a **merge commit** PR and include the exact `external_ref_id` (for example, `TASK-BK-MOCK-SANDBOX`) in your commit message and PR description.

## Commit Format & DCO Sign-Off

Every commit on a PR targeting `staging` or `main` must carry a Developer Certificate of Origin (DCO) sign-off using `git commit -s`:

```bash
git commit -s -m "feat(ball-kick): [TASK-BK-EXAMPLE] concise summary"
```

Adding `-s` appends `Signed-off-by: Your Name <you@example.com>`. CI blocks unsigned commits and prints exact rebase instructions to fix them.

## Code & Data Hygiene

- **Zero fake data:** Never hardcode mock players, scores, or leaderboards outside `BALLKICK_MOCK_MODE=true`. Empty queries must render honest empty states.
- **Zero secrets:** Never commit `.env`, API keys, keystores, or service tokens. Copy `.env.example` locally.
- **Zero raw binaries:** Do not commit raw meshes, audio files, PSDs, or mobile builds. Offload media through `@digitalcanopy/assets` and Cloudflare R2.
- **Boundary respect:** Never import `UnityEngine` or UI SDKs inside `src/SimCore/` or `tests/SimCore.Tests/`.
- **Off-limits paths:** Do not modify founder-only paths listed in [ARCHITECTURE.md](./ARCHITECTURE.md#founder-only-off-limits-directories).
- **Package scope:** Always use the `@digitalcanopy/` prefix when referencing SunShade ecosystem packages.

## Pre-PR Checks

Run these checks locally before requesting review:

```bash
node scripts/check_boundaries.mjs
node scripts/seed_mock.mjs
node --test scripts/tests/*.test.mjs
```

Once Pure-C# `SimCore` projects exist in `src/` and `tests/`, also run:

```bash
dotnet test --configuration Release
```
