import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import {
  checkBinaryCandidates,
  formatViolationHelp,
  MAX_PLACEHOLDER_BYTES,
} from '../check_assets_binaries.mjs';

test('check_assets_binaries catches forbidden and oversized binaries and prints R2 instructions', () => {
  const dir = mkdtempSync(join(tmpdir(), 'bk-bin-guard-'));
  try {
    writeFileSync(join(dir, 'hero.wav'), Buffer.alloc(64));
    writeFileSync(join(dir, 'big.png'), Buffer.alloc(MAX_PLACEHOLDER_BYTES + 10));
    writeFileSync(join(dir, 'tiny.png'), Buffer.alloc(128));
    writeFileSync(join(dir, 'notes.md'), 'hello');

    const violations = checkBinaryCandidates(['hero.wav', 'big.png', 'tiny.png', 'notes.md'], dir);
    assert.equal(violations.length, 2);
    assert.equal(violations[0].file, 'hero.wav');
    assert.equal(violations[1].file, 'big.png');

    const msg = formatViolationHelp(violations);
    assert.match(msg, /sync-assets-r2\.sh/);
    assert.match(msg, /asset-taxonomy\.md/);

    // Indexed blob size overrides smaller working tree copy, and absent forbidden file still caught.
    const stagedSizes = new Map([['tiny.png', MAX_PLACEHOLDER_BYTES + 1]]);
    const stagedViolations = checkBinaryCandidates(['missing.wav', 'tiny.png'], dir, new Set(), stagedSizes);
    assert.equal(stagedViolations.length, 2);
    assert.equal(stagedViolations[0].file, 'missing.wav');
    assert.equal(stagedViolations[1].file, 'tiny.png');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
