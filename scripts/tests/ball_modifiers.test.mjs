import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
const MODIFIERS_PATH = resolve(__dirname, '../../data/ball_modifiers.json');

test('ball_modifiers.json defines integer modifier configs and unlocks cleanly', () => {
  const data = JSON.parse(readFileSync(MODIFIERS_PATH, 'utf8'));
  const ids = data.modifiers.map((m) => m.modifierId);
  assert.deepEqual(ids, ['ballistic_drive', 'armored_heavy', 'explosive_release']);

  for (const mod of data.modifiers) {
    assert.ok(Number.isInteger(mod.speedMultiplierPct));
    assert.ok(Number.isInteger(mod.dragMultiplierPct));
    assert.ok(Number.isInteger(mod.massMultiplierPct));
    assert.ok(Number.isInteger(mod.knockbackMultiplierPct));
    assert.ok(Number.isInteger(mod.pierceCount));
    assert.ok(Number.isInteger(mod.explosiveRadiusCm));
    assert.ok(Number.isInteger(mod.maxChainDepth));
  }
  assert.ok(data.unlocks.length >= 4);
});
