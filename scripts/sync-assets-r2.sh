#!/usr/bin/env bash
# Uploads curated Ball-Kick asset packs to Cloudflare R2 under assets/ball-kick/
# with immutable edge caching and wildcard CORS for WebGL/mobile clients.
#
# Usage:
#   bash scripts/sync-assets-r2.sh <local-pack-dir> [--dry-run]
#
# Environment:
#   R2_BUCKET (default: sunshade-assets)
#   CLOUDFLARE_API_TOKEN (required when not running --dry-run)

set -euo pipefail

PACK_DIR="${1:-}"
DRY_RUN="${2:-}"
R2_BUCKET="${R2_BUCKET:-sunshade-assets}"
R2_PREFIX="assets/ball-kick"

if [ -z "$PACK_DIR" ] || [ ! -d "$PACK_DIR" ]; then
  echo "Usage: bash scripts/sync-assets-r2.sh <local-pack-dir> [--dry-run]" >&2
  exit 1
fi

COUNT=0
while IFS= read -r -d '' file; do
  rel="${file#"${PACK_DIR%/}/"}"
  rel="${rel#./}"
  key="${R2_PREFIX}/${rel}"
  COUNT=$((COUNT + 1))

  if [ "$DRY_RUN" = "--dry-run" ]; then
    echo "[dry-run] r2://${R2_BUCKET}/${key} (Cache-Control: public, max-age=31536000, immutable; CORS: *)"
  else
    npx wrangler r2 object put "${R2_BUCKET}/${key}" \
      --remote --file "$file" \
      --cache-control "public, max-age=31536000, immutable" \
      --content-disposition "inline"
    echo "[uploaded] https://cdn.sunshade.icu/${key}"
  fi
done < <(find "$PACK_DIR" -type f -print0 | sort -z)

echo "[sync-assets-r2] Done (${COUNT} file(s), dry_run=$([ "$DRY_RUN" = "--dry-run" ] && echo true || echo false))."
