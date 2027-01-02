#!/usr/bin/env node
/**
 * Zero-binary repository guardrail for ball-kick.
 * Rejects accidental raw/large binary commits outside explicitly whitelisted tiny placeholders
 * and prints Cloudflare R2 upload instructions.
 */
import { execFileSync } from 'node:child_process';
import { existsSync, statSync } from 'node:fs';
import { extname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export const ALWAYS_FORBIDDEN_EXTS = new Set([
  '.fbx',
  '.blend',
  '.psd',
  '.wav',
  '.ogg',
  '.mp4',
  '.unitypackage',
  '.apk',
  '.aab',
  '.ipa',
]);

export const SIZE_CAPPED_EXTS = new Set(['.png', '.glb']);
export const MAX_PLACEHOLDER_BYTES = 64 * 1024; // 64 KiB max for whitelisted tiny placeholders

export function checkBinaryCandidates(files, rootDir = process.cwd(), allowlist = new Set()) {
  const violations = [];
  for (const rel of files) {
    const norm = rel.replace(/\\/g, '/');
    const ext = extname(norm).toLowerCase();
    const isForbidden = ALWAYS_FORBIDDEN_EXTS.has(ext);
    const isSizeCapped = SIZE_CAPPED_EXTS.has(ext);
    if (!isForbidden && !isSizeCapped) continue;

    const fullPath = resolve(rootDir, norm);
    if (!existsSync(fullPath)) continue;
    const bytes = statSync(fullPath).size;

    if (isForbidden) {
      violations.push({
        file: norm,
        bytes,
        reason: `forbidden binary extension "${ext}" (ship via @digitalcanopy/assets + Cloudflare R2)`,
      });
    } else if (isSizeCapped && !allowlist.has(norm) && bytes > MAX_PLACEHOLDER_BYTES) {
      violations.push({
        file: norm,
        bytes,
        reason: `binary "${ext}" exceeds ${MAX_PLACEHOLDER_BYTES} bytes (${bytes} bytes); upload to R2 instead`,
      });
    }
  }
  return violations;
}

export function formatViolationHelp(violations) {
  const lines = violations.map((v) => `[check_assets_binaries] ERROR: ${v.file} — ${v.reason}`);
  lines.push(
    '[check_assets_binaries] Upload assets to Cloudflare R2 instead:',
    '  bash scripts/sync-assets-r2.sh <local-pack-dir>',
    '  See docs/asset-taxonomy.md for canonical asset keys.'
  );
  return lines.join('\n');
}

const isMain = process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1]);
if (isMain) {
  const tracked = execFileSync('git', ['ls-files'], { encoding: 'utf8' })
    .split(/\r?\n/)
    .filter(Boolean);
  const violations = checkBinaryCandidates(tracked, process.cwd());
  if (violations.length > 0) {
    console.error(formatViolationHelp(violations));
    process.exit(1);
  }
  console.log(`[check_assets_binaries] OK (${tracked.length} tracked files checked, zero disallowed binaries).`);
}
