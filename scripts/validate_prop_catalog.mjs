#!/usr/bin/env node
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
const DEFAULT_CATALOG_PATH = resolve(__dirname, '../data/prop_catalog.json');

const REQUIRED_FIELDS = [
  'propId',
  'label',
  'theme',
  'baseCostUsd',
  'breakImpulse',
  'massKg',
  'material',
  'shardProfile',
  'sfxKey',
  'category',
];

const VALID_THEMES = new Set(['living_room', 'backyard', 'garage']);
const VALID_MATERIALS = new Set([
  'glass',
  'ceramic',
  'porcelain',
  'electronics',
  'drywall',
  'wood',
  'brick',
  'chain_link',
  'turf',
  'asphalt',
  'fabric',
  'metal',
  'plastic',
]);

export function validatePropCatalog(catalogPath = DEFAULT_CATALOG_PATH) {
  const data = JSON.parse(readFileSync(catalogPath, 'utf8'));
  if (!Array.isArray(data.props) || data.props.length < 40) {
    throw new Error(`Expected at least 40 props in catalog, found ${data.props?.length ?? 0}`);
  }

  const seenIds = new Set();
  const byTheme = { living_room: 0, backyard: 0, garage: 0 };

  for (const prop of data.props) {
    for (const field of REQUIRED_FIELDS) {
      if (prop[field] === undefined || prop[field] === null || prop[field] === '') {
        throw new Error(`Prop ${prop.propId ?? '<unknown>'} missing required field "${field}"`);
      }
    }
    if (seenIds.has(prop.propId)) {
      throw new Error(`Duplicate propId detected: ${prop.propId}`);
    }
    seenIds.add(prop.propId);

    if (!VALID_THEMES.has(prop.theme)) {
      throw new Error(`Prop ${prop.propId} has invalid theme "${prop.theme}"`);
    }
    byTheme[prop.theme] += 1;

    if (!VALID_MATERIALS.has(prop.material)) {
      throw new Error(`Prop ${prop.propId} has invalid material "${prop.material}"`);
    }
    if (typeof prop.baseCostUsd !== 'number' || prop.baseCostUsd <= 0) {
      throw new Error(`Prop ${prop.propId} must have positive baseCostUsd`);
    }
    if (typeof prop.massKg !== 'number' || prop.massKg <= 0) {
      throw new Error(`Prop ${prop.propId} must have positive massKg`);
    }
    if (typeof prop.breakImpulse !== 'number' || prop.breakImpulse <= 0) {
      throw new Error(`Prop ${prop.propId} must have positive breakImpulse`);
    }
  }

  for (const [theme, count] of Object.entries(byTheme)) {
    if (count < 10) {
      throw new Error(`Theme "${theme}" has only ${count} props (expected >= 10)`);
    }
  }

  return { total: seenIds.size, byTheme };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const result = validatePropCatalog();
  console.log('[validate_prop_catalog] OK:', JSON.stringify(result));
}
