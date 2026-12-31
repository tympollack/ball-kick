#!/usr/bin/env node
/**
 * Prepares a Cloudflare Pages-compatible WebGL bundle in Builds/WebGL-cf/ from
 * Builds/WebGL/:
 *   - Gzip-compresses WebGL.wasm / WebGL.data / WebGL.framework.js (keeps every
 *     file strictly under Cloudflare Pages' 25 MiB single-file limit).
 *   - Writes _headers with Content-Encoding: gzip + correct MIME types.
 *   - Updates index.html URLs to .gz, sets mobile viewport, and titles the page
 *     "Ball-Kick".
 */
import { cpSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { gzipSync } from 'node:zlib';

const MAX_CF_FILE_BYTES = 25 * 1024 * 1024;
const SRC_DIR = resolve(process.cwd(), 'Builds/WebGL');
const OUT_DIR = resolve(process.cwd(), 'Builds/WebGL-cf');

if (!existsSync(SRC_DIR)) {
  console.error(`[prepare_cf_pages] Missing ${SRC_DIR}. Run scripts/build_webgl.ps1 first.`);
  process.exit(1);
}

rmSync(OUT_DIR, { recursive: true, force: true });
mkdirSync(OUT_DIR, { recursive: true });
cpSync(SRC_DIR, OUT_DIR, { recursive: true });

const buildDir = join(OUT_DIR, 'Build');
const targets = ['WebGL.wasm', 'WebGL.data', 'WebGL.framework.js'];
for (const name of targets) {
  const srcPath = join(buildDir, name);
  if (!existsSync(srcPath)) continue;
  const raw = readFileSync(srcPath);
  const gz = gzipSync(raw, { level: 9 });
  const gzPath = `${srcPath}.gz`;
  writeFileSync(gzPath, gz);
  rmSync(srcPath);
  const rawMb = (raw.length / (1024 * 1024)).toFixed(2);
  const gzMb = (gz.length / (1024 * 1024)).toFixed(2);
  console.log(`[prepare_cf_pages] ${name}: ${rawMb} MB -> ${gzMb} MB (.gz)`);
}

// Rewrite index.html for .gz URLs and mobile-friendly viewport / title.
const indexPath = join(OUT_DIR, 'index.html');
let html = readFileSync(indexPath, 'utf8');
html = html
  .replace(/<title>.*?<\/title>/, '<title>Ball-Kick</title>')
  .replace('buildUrl + "/WebGL.data"', 'buildUrl + "/WebGL.data.gz"')
  .replace('buildUrl + "/WebGL.framework.js"', 'buildUrl + "/WebGL.framework.js.gz"')
  .replace('buildUrl + "/WebGL.wasm"', 'buildUrl + "/WebGL.wasm.gz"')
  .replace('productName: "unity"', 'productName: "Ball-Kick"')
  .replace('companyName: "DefaultCompany"', 'companyName: "SunShade Systems"');

if (!html.includes('name="viewport"')) {
  html = html.replace(
    '<meta charset="utf-8">',
    '<meta charset="utf-8">\n    <meta name="viewport" content="width=device-width, height=device-height, initial-scale=1.0, user-scalable=no, shrink-to-fit=yes">',
  );
}
writeFileSync(indexPath, html, 'utf8');

// Write Cloudflare Pages _headers for proper pre-compressed asset delivery.
const headers = `/Build/*.wasm.gz
  Content-Encoding: gzip
  Content-Type: application/wasm
  Cache-Control: public, max-age=31536000, immutable

/Build/*.framework.js.gz
  Content-Encoding: gzip
  Content-Type: application/javascript
  Cache-Control: public, max-age=31536000, immutable

/Build/*.data.gz
  Content-Encoding: gzip
  Content-Type: application/octet-stream
  Cache-Control: public, max-age=31536000, immutable

/Build/*.loader.js
  Content-Type: application/javascript
  Cache-Control: public, max-age=3600

/*
  X-Content-Type-Options: nosniff
  Referrer-Policy: strict-origin-when-cross-origin
`;
writeFileSync(join(OUT_DIR, '_headers'), headers, 'utf8');

// Verify every file is strictly under Cloudflare Pages' 25 MiB limit.
function checkDir(dir) {
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    const st = statSync(full);
    if (st.isDirectory()) {
      checkDir(full);
    } else if (st.size >= MAX_CF_FILE_BYTES) {
      console.error(`[prepare_cf_pages] ERROR: ${full} is ${(st.size / (1024 * 1024)).toFixed(2)} MB (>= 25 MiB Cloudflare Pages limit)`);
      process.exit(1);
    }
  }
}
checkDir(OUT_DIR);
console.log('[prepare_cf_pages] OK! Builds/WebGL-cf ready for Cloudflare Pages (all files < 25 MiB).');
