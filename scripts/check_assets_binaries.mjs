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

export function checkBinaryCandidates(files, rootDir = process.cwd(), allowlist = new Set(), sizeByFile = null) {
  const violations = [];
  for (const rel of files) {
    const norm = rel.replace(/\\/g, '/');
    const ext = extname(norm).toLowerCase();
    const isForbidden = ALWAYS_FORBIDDEN_EXTS.has(ext);
    const isSizeCapped = SIZE_CAPPED_EXTS.has(ext);
    if (!isForbidden && !isSizeCapped) continue;

    let bytes = 0;
    if (sizeByFile && sizeByFile.has(norm)) {
      bytes = sizeByFile.get(norm);
    } else {
      const fullPath = resolve(rootDir, norm);
      if (existsSync(fullPath)) {
        bytes = statSync(fullPath).size;
      }
    }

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

function readStagedFilesAndSizes() {
  const raw = execFileSync('git', ['ls-files', '--stage', '-z'], { encoding: 'utf8' });
  const records = raw.split('\0').filter(Boolean);
  const files = [];
  const oids = [];
  for (const rec of records) {
    const tabIdx = rec.indexOf('\t');
    if (tabIdx < 0) continue;
    const meta = rec.slice(0, tabIdx).split(/\s+/);
    const path = rec.slice(tabIdx + 1).replace(/\\/g, '/');
    const oid = meta[1];
    files.push(path);
    oids.push(oid);
  }
  const sizeByFile = new Map();
  if (oids.length > 0) {
    const out = execFileSync('git', ['cat-file', '--batch-check=%(objectsize)'], {
      input: `${oids.join('\n')}\n`,
      encoding: 'utf8',
    });
    const sizes = out.split(/\r?\n/);
    for (let i = 0; i < files.length; i++) {
      const parsed = Number.parseInt(sizes[i] ?? '0', 10);
      sizeByFile.set(files[i], Number.isFinite(parsed) ? parsed : 0);
    }
  }
  return { files, sizeByFile };
}

const isMain = process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1]);
if (isMain) {
  const { files, sizeByFile } = readStagedFilesAndSizes();
  const violations = checkBinaryCandidates(files, process.cwd(), new Set(), sizeByFile);
  if (violations.length > 0) {
    console.error(formatViolationHelp(violations));
    process.exit(1);
  }
  console.log(`[check_assets_binaries] OK (${files.length} indexed files checked, zero disallowed binaries).`);
}
