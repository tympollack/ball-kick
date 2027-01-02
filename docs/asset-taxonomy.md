# Ball-Kick Asset Key Taxonomy & Zero-Binary Rules

All curated visual and audio assets for **Ball-Kick** live in **Cloudflare R2** under `https://cdn.sunshade.icu/assets/ball-kick/` and are indexed via typed manifests in `@digitalcanopy/assets`.

Raw production binaries (`.fbx`, `.blend`, `.psd`, `.wav`, `.ogg`, `.mp4`, `.unitypackage`, `.apk`, `.aab`, `.ipa`, and large `.png`/`.glb` files) are **never** committed to this repository.

## Canonical Key Format

```text
ball-kick/<category>/<key>
```

| Category | Key Pattern | Examples |
| --- | --- | --- |
| `balls` | `ball_<name>` | `ball_standard`, `ball_ballistic`, `ball_armored`, `ball_explosive`, `ball_magic_eight` |
| `props` | `<room>_<object>_<material>` | `lr_coffee_table_glass`, `lr_tv_flatscreen`, `lr_vase_heirloom` |
| `hazards` | `hazard_<entity>` | `hazard_fence_bird`, `hazard_angry_dog`, `hazard_zombie`, `hazard_authority_coach` |
| `vfx` | `vfx_<effect>` | `vfx_puff_violet`, `vfx_wheelie_spark`, `vfx_glass_shard`, `vfx_scorch_decal` |
| `audio` | `sfx_<event>` | `sfx_kick_thump`, `sfx_glass_shatter`, `sfx_mount_dragon_flap`, `sfx_wheelie_squeak` |
| `cosmetics` | `<slot>_<name>` | `mount_kick_scooter`, `mount_purple_dragon`, `wheelie_classic_red`, `badge_founder_kicker` |

## Uploading Curated Packs to Cloudflare R2

```bash
# Preview uploads without touching R2
bash scripts/sync-assets-r2.sh ./path/to/curated-pack --dry-run

# Upload immutable assets (requires Wrangler auth / CLOUDFLARE_API_TOKEN)
bash scripts/sync-assets-r2.sh ./path/to/curated-pack
```

All objects are uploaded with:
- `Cache-Control: public, max-age=31536000, immutable`
- `Access-Control-Allow-Origin: *`

## Offline & Greybox Fallback Policy

`RemoteAssetCache` always checks local disk cache first, then fetches from `https://cdn.sunshade.icu/assets/ball-kick/...`, and falls back cleanly to untextured greybox primitives when offline. Runtime swaps are driven by `catalog.assets` (`app_scope = 'ball-kick'`) via `AssetHotSwapResolver`, which invalidates cached entries whenever an entry's content hash changes.

## Local Guard Check

```bash
node scripts/check_assets_binaries.mjs
```
