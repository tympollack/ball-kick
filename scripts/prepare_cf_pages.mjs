#!/usr/bin/env node
/**
 * Prepares a Cloudflare Pages-compatible WebGL bundle in Builds/WebGL-cf/ from
 * Builds/WebGL/:
 *   - Content-hashes WebGL.wasm / WebGL.data / WebGL.framework.js / WebGL.loader.js
 *     so immutable caching never serves mixed or stale builds across redeploys.
 *   - Gzip-compresses wasm/data/framework (keeps every file strictly < 25 MiB).
 *   - Writes _headers with Content-Encoding: gzip, proper MIME types, immutable
 *     caching for hashed assets, and revalidation for index.html.
 *   - Updates index.html URLs, sets mobile viewport, and titles page "Ball-Kick".
 */
import { createHash } from 'node:crypto';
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

function shortHash(buf) {
  return createHash('sha256').update(buf).digest('hex').slice(0, 10);
}

const buildDir = join(OUT_DIR, 'Build');
const hashedMap = {};

// Hash + gzip heavy build artifacts.
const gzTargets = [
  ['WebGL.wasm', 'wasm'],
  ['WebGL.data', 'data'],
  ['WebGL.framework.js', 'framework.js'],
];
for (const [name, suffix] of gzTargets) {
  const srcPath = join(buildDir, name);
  if (!existsSync(srcPath)) continue;
  const raw = readFileSync(srcPath);
  const gz = gzipSync(raw, { level: 9 });
  const hash = shortHash(gz);
  const outName = `WebGL.${hash}.${suffix}.gz`;
  writeFileSync(join(buildDir, outName), gz);
  rmSync(srcPath);
  hashedMap[name] = outName;
  const rawMb = (raw.length / (1024 * 1024)).toFixed(2);
  const gzMb = (gz.length / (1024 * 1024)).toFixed(2);
  console.log(`[prepare_cf_pages] ${name} -> ${outName} (${rawMb} MB -> ${gzMb} MB)`);
}

// Hash loader.js alongside the other build files so all 4 version together.
const loaderPath = join(buildDir, 'WebGL.loader.js');
if (existsSync(loaderPath)) {
  const loaderRaw = readFileSync(loaderPath);
  const hash = shortHash(loaderRaw);
  const outName = `WebGL.${hash}.loader.js`;
  writeFileSync(join(buildDir, outName), loaderRaw);
  rmSync(loaderPath);
  hashedMap['WebGL.loader.js'] = outName;
  console.log(`[prepare_cf_pages] WebGL.loader.js -> ${outName}`);
}

// Rewrite index.html with versioned URLs, mobile viewport, and product metadata.
const indexPath = join(OUT_DIR, 'index.html');
let html = readFileSync(indexPath, 'utf8');
html = html
  .replace(/<title>.*?<\/title>/, '<title>Ball-Kick</title>')
  .replace('productName: "unity"', 'productName: "Ball-Kick"')
  .replace('companyName: "DefaultCompany"', 'companyName: "SunShade Systems"');

for (const [origName, hashedName] of Object.entries(hashedMap)) {
  html = html.replace(`buildUrl + "/${origName}"`, `buildUrl + "/${hashedName}"`);
}

if (!html.includes('name="viewport"')) {
  html = html.replace(
    '<meta charset="utf-8">',
    '<meta charset="utf-8">\n    <meta name="viewport" content="width=device-width, height=device-height, initial-scale=1.0, user-scalable=no, shrink-to-fit=yes">',
  );
}
writeFileSync(indexPath, html, 'utf8');

// Write Cloudflare Pages _headers: always revalidate HTML, cache hashed assets forever.
const headers = `/
  Cache-Control: public, max-age=0, must-revalidate
  X-Content-Type-Options: nosniff
  Referrer-Policy: strict-origin-when-cross-origin

/index.html
  Cache-Control: public, max-age=0, must-revalidate
  X-Content-Type-Options: nosniff
  Referrer-Policy: strict-origin-when-cross-origin

/Build/*.wasm.gz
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
  Cache-Control: public, max-age=31536000, immutable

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
console.log('[prepare_cf_pages] OK! Builds/WebGL-cf ready for Cloudflare Pages (content-hashed, all files < 25 MiB).');
