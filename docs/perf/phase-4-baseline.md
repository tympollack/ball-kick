# Phase 4 Performance Baseline (`ball-kick`)

Baseline captured on **2027-01-02** from the `main` release build (`4e2020a`, merged PR #25) and headless `.NET 8` `SimCore.Tests` Release runs on Windows.

> [!NOTE]
> Hardware GPU frame-time p95, thermal throttling, and battery-drain traces on physical mid-tier phones/tablets have **not** been captured yet and are intentionally left blank below rather than estimated.

## 1. WebGL Bundle Size Budget (`Builds/WebGL-cf`)

| Asset | Size (Bytes) | Size (MB) | Cloudflare Pages 25 MiB Cap | Compression / Caching |
| --- | ---: | ---: | --- | --- |
| `WebGL.0051871c8d.loader.js` | `28,192` | `0.03` | Pass | Plain JS, edge-compressed, immutable |
| `WebGL.cfb17b299d.framework.js` | `338,489` | `0.32` | Pass | Plain JS, edge-compressed, immutable |
| `WebGL.eada6cc87d.data` | `9,498,564` | `9.06` | Pass | Plain asset, edge-compressed, immutable |
| `WebGL.f49310d002.wasm.bin` | `11,809,790` | `11.26` | Pass | Pre-gzipped client-side (`40.15 MB` raw) |
| **Total `Builds/WebGL-cf/`** | **`21,698,412`** | **`20.69`** | **Pass** | HTML `max-age=0, must-revalidate` |

## 2. Headless `SimCore` Allocation & Runtime Guardrails

- **Telemetry Ring Buffer (`KickTelemetryRingBuffer`):** Pre-allocated flat primitive arrays (`18,000` slots = 15 min @ 20 Hz). Verified in `CastReelsBroadcastTests` with **`< 1 KB`** allocated across `10,000` ticks.
- **Replay Compression (`ReplayDeltaPacker`):** Zig-zag varint + `DeflateStream` enforced strictly below `120 KB` per 60 s clip.
- **Physics Safety (`PhysicsWatchdog`):** Detects `NaN`, `Infinity`, runaway speed (`> 120 m/s`), and extreme coordinates (`|coord| > 500 m`) and resets bad balls cleanly without crashing.
- **Debris & Crowd Readability Caps:**
  - Extra live balls capped at `7` (`8` total) with pooled visuals.
  - Shared Daily Event crowd readability governed via `maxVisibleBalls` and flexible scene HP scaling.
  - Runtime procedural SFX mixer (`ProceduralAudioBackend`) uses zero raw audio binaries and enforces voice limiting.

## 3. Physical Mobile Profiling (Pending Device Pass)

| Metric | Target | Mid-Tier Android | Mid-Tier iOS |
| --- | --- | --- | --- |
| Frame time p95 (World FFA worst-case) | `<= 16.6 ms` (60 FPS) | _Pending device run_ | _Pending device run_ |
| Peak RAM (WebGL / Native) | `<= 512 MB` | _Pending device run_ | _Pending device run_ |
| Draw calls | `<= 120` | _Pending device run_ | _Pending device run_ |
| 10-min thermal / battery delta | No severe throttle | _Pending device run_ | _Pending device run_ |
