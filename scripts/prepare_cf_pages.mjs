#!/usr/bin/env node
/**
 * Prepares a Cloudflare Pages-compatible WebGL bundle in Builds/WebGL-cf/ from
 * Builds/WebGL/:
 *   - Content-hashes WebGL.wasm / WebGL.data / WebGL.framework.js / WebGL.loader.js
 *     so immutable caching never serves mixed or stale builds across redeploys.
 *   - Keeps loader.js, framework.js (0.32 MB), and data (8.91 MB) uncompressed so
 *     Cloudflare Pages never double-gzips them (Cloudflare compresses at the edge).
 *   - Gzip-compresses WebGL.wasm (39.86 MB -> ~11 MB < 25 MiB limit) into a
 *     .wasm.bin blob WITHOUT a Content-Encoding header, and injects a tiny
 *     DecompressionStream('gzip') loader in index.html that passes a clean
 *     application/wasm Blob URL to Unity's createUnityInstance.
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

// Hash plain assets (Cloudflare Pages handles edge compression automatically).
for (const [name, suffix] of [
  ['WebGL.loader.js', 'loader.js'],
  ['WebGL.framework.js', 'framework.js'],
  ['WebGL.data', 'data'],
]) {
  const srcPath = join(buildDir, name);
  if (!existsSync(srcPath)) continue;
  const raw = readFileSync(srcPath);
  const hash = shortHash(raw);
  const outName = `WebGL.${hash}.${suffix}`;
  writeFileSync(join(buildDir, outName), raw);
  rmSync(srcPath);
  hashedMap[name] = outName;
  const rawMb = (raw.length / (1024 * 1024)).toFixed(2);
  console.log(`[prepare_cf_pages] ${name} -> ${outName} (${rawMb} MB)`);
}

// Gzip-compress WebGL.wasm client-side (avoids Cloudflare double-gzip & 25 MiB cap).
const wasmPath = join(buildDir, 'WebGL.wasm');
let wasmBinName = '';
if (existsSync(wasmPath)) {
  const raw = readFileSync(wasmPath);
  const gz = gzipSync(raw, { level: 9 });
  const hash = shortHash(gz);
  wasmBinName = `WebGL.${hash}.wasm.bin`;
  writeFileSync(join(buildDir, wasmBinName), gz);
  rmSync(wasmPath);
  hashedMap['WebGL.wasm'] = wasmBinName;
  const rawMb = (raw.length / (1024 * 1024)).toFixed(2);
  const gzMb = (gz.length / (1024 * 1024)).toFixed(2);
  console.log(`[prepare_cf_pages] WebGL.wasm -> ${wasmBinName} (${rawMb} MB -> ${gzMb} MB gzipped)`);
}

// Rewrite index.html with versioned URLs, mobile viewport, and client-side wasm decompression.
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

// Inject client-side gzip decompression for WebGL.<hash>.wasm.bin right before createUnityInstance.
const targetSnippet = `        createUnityInstance(canvas, config, (progress) => {`;
const replacementSnippet = `        (async () => {
          loadingContainer.style.display = "block";
          progressBarFull.style.width = "10%";
          const wasmResp = await fetch(config.codeUrl);
          if (!wasmResp.ok) throw new Error("Failed to fetch game engine (" + wasmResp.status + ")");
          let wasmBuf = new Uint8Array(await wasmResp.arrayBuffer());
          progressBarFull.style.width = "35%";
          // Decompress only if still gzip-wrapped (handles any proxy that already decoded it).
          if (wasmBuf.length >= 2 && wasmBuf[0] === 0x1f && wasmBuf[1] === 0x8b) {
            if (typeof DecompressionStream === "undefined") {
              throw new Error("Browser does not support DecompressionStream (update Chrome/Safari)");
            }
            const ds = new DecompressionStream("gzip");
            const stream = new Blob([wasmBuf]).stream().pipeThrough(ds);
            wasmBuf = new Uint8Array(await new Response(stream).arrayBuffer());
          }
          progressBarFull.style.width = "50%";
          const blobUrl = URL.createObjectURL(new Blob([wasmBuf], { type: "application/wasm" }));
          config.codeUrl = blobUrl;
          const unityInstance = await createUnityInstance(canvas, config, (progress) => {
            if (progress < 1) {
              loadingContainer.style.display = "block";
              progressBarFull.style.width = (50 + 50 * progress) + "%";
            } else {
              loadingContainer.style.display = "none";
            }
          });
          URL.revokeObjectURL(blobUrl);
          return unityInstance;
        })().then((unityInstance) => {
                document.querySelector("#unity-fullscreen-button").onclick = () => {
                  unityInstance.SetFullscreen(1);
                };
              }).catch((message) => {
                unityShowBanner(String(message), "error");
              });
        return;
        createUnityInstance(canvas, config, (progress) => {`;

if (!html.includes(targetSnippet)) {
  console.error('[prepare_cf_pages] ERROR: Could not locate createUnityInstance call in index.html');
  process.exit(1);
}
html = html.replace(targetSnippet, replacementSnippet);
writeFileSync(indexPath, html, 'utf8');

// Write Cloudflare Pages _headers: always revalidate HTML, cache hashed assets forever.
// IMPORTANT: Never set Content-Encoding: gzip here — Cloudflare Pages handles HTTP encoding itself.
const headers = `/
  Cache-Control: public, max-age=0, must-revalidate
  X-Content-Type-Options: nosniff
  Referrer-Policy: strict-origin-when-cross-origin

/index.html
  Cache-Control: public, max-age=0, must-revalidate
  X-Content-Type-Options: nosniff
  Referrer-Policy: strict-origin-when-cross-origin

/Build/*.loader.js
  Content-Type: application/javascript
  Cache-Control: public, max-age=31536000, immutable

/Build/*.framework.js
  Content-Type: application/javascript
  Cache-Control: public, max-age=31536000, immutable

/Build/*.data
  Content-Type: application/octet-stream
  Cache-Control: public, max-age=31536000, immutable

/Build/*.wasm.bin
  Content-Type: application/octet-stream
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
console.log('[prepare_cf_pages] OK! Builds/WebGL-cf ready for Cloudflare Pages (no double-gzip, all files < 25 MiB).');
