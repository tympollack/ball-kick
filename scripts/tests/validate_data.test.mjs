import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { validateDataDirectory, validateIntegerConfigObject } from '../validate-data.mjs';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
const DATA_DIR = resolve(__dirname, '../../data');

test('validate-data passes on all repository whole-number config files', () => {
  const errors = validateDataDirectory(DATA_DIR);
  assert.deepEqual(errors, []);
});

test('validate-data rejects injected decimal values', () => {
  const violations = validateIntegerConfigObject(
    { wallRestitutionPct: 72.5, floorFrictionPct: 22, nested: { camFovDeg: 58.2 } },
    'materials.json',
  );
  assert.equal(violations.length, 2);
  assert.match(violations[0], /wallRestitutionPct/);
  assert.match(violations[1], /camFovDeg/);
});
