import assert from 'node:assert/strict';
import test from 'node:test';
import { validatePropCatalog } from '../validate_prop_catalog.mjs';

test('prop_catalog.json passes schema validation with 40+ unique props across 3 themes', () => {
  const result = validatePropCatalog();
  assert.ok(result.total >= 40, `Expected >= 40 props, got ${result.total}`);
  assert.ok(result.byTheme.living_room >= 10);
  assert.ok(result.byTheme.backyard >= 10);
  assert.ok(result.byTheme.garage >= 10);
});
