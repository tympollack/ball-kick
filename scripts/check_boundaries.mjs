#!/usr/bin/env node
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
const ROOT_DIR = resolve(__dirname, '..');

const PURE_DIRS = ['src/SimCore', 'tests/SimCore.Tests'];
const FORBIDDEN_PATTERNS = [
  { label: 'UnityEngine import', regex: /\busing\s+UnityEngine\b/ },
  { label: 'UnityEditor import', regex: /\busing\s+UnityEditor\b/ },
  { label: 'UnityEngine namespace usage', regex: /\bUnityEngine\./ },
  { label: 'UnityEditor namespace usage', regex: /\bUnityEditor\./ },
  { label: 'TMPro UI import', regex: /\busing\s+TMPro\b/ },
];

function walkCsFiles(dirPath, results = []) {
  for (const entry of readdirSync(dirPath)) {
    const full = join(dirPath, entry);
    const st = statSync(full);
    if (st.isDirectory()) {
      if (entry === 'bin' || entry === 'obj') continue;
      walkCsFiles(full, results);
    } else if (entry.endsWith('.cs')) {
      results.push(full);
    }
  }
  return results;
}

export function checkBoundaries(rootDir = ROOT_DIR) {
  const violations = [];
  let scannedFiles = 0;

  for (const relDir of PURE_DIRS) {
    const fullDir = resolve(rootDir, relDir);
    if (!existsSync(fullDir)) continue;

    for (const file of walkCsFiles(fullDir)) {
      scannedFiles += 1;
      const lines = readFileSync(file, 'utf8').split(/\r?\n/);
      lines.forEach((line, index) => {
        const trimmed = line.trim();
        if (trimmed.startsWith('//') || trimmed.startsWith('*')) return;
        for (const rule of FORBIDDEN_PATTERNS) {
          if (rule.regex.test(line)) {
            violations.push({
              file: relative(rootDir, file).replace(/\\/g, '/'),
              line: index + 1,
              rule: rule.label,
              snippet: trimmed,
            });
          }
        }
      });
    }
  }

  return { scannedFiles, violations };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const result = checkBoundaries();
  if (result.violations.length > 0) {
    console.error('[check_boundaries] FAILED: forbidden engine imports in pure SimCore:');
    for (const v of result.violations) {
      console.error(`  - ${v.file}:${v.line} [${v.rule}] ${v.snippet}`);
    }
    process.exit(1);
  }
  console.log(
    `[check_boundaries] OK (${result.scannedFiles} C# files scanned in pure SimCore directories).`
  );
}
