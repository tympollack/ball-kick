import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const INTEGER_CONFIG_FILES = [
  'materials.json',
  'kick_charge_and_skill_check.json',
  'dev_overlay_config.json',
  'leaderboard_config.json',
  'environment_damage.json',
];

function collectFloatViolations(value, path, violations) {
  if (typeof value === 'number') {
    if (!Number.isFinite(value) || !Number.isInteger(value)) {
      violations.push(`${path}: non-integer value ${value}`);
    }
    return;
  }
  if (Array.isArray(value)) {
    value.forEach((item, idx) => collectFloatViolations(item, `${path}[${idx}]`, violations));
    return;
  }
  if (value && typeof value === 'object') {
    for (const [k, v] of Object.entries(value)) {
      collectFloatViolations(v, path ? `${path}.${k}` : k, violations);
    }
  }
}

export function validateIntegerConfigObject(data, fileName) {
  const violations = [];
  collectFloatViolations(data, fileName, violations);
  return violations;
}

export function validateDataDirectory(dataDir) {
  const errors = [];
  const requiredKeys = {
    'materials.json': ['wallRestitutionPct', 'floorFrictionPct', 'linearDragPctPerSec', 'angularDragPctPerSec', 'restSpeedThresholdCmPerSec'],
    'kick_charge_and_skill_check.json': ['fullPowerDragViewportHeightPct', 'dragDeadzoneViewportHeightPct', 'dragPolarityInverted'],
    'dev_overlay_config.json': ['camera', 'tabs'],
    'leaderboard_config.json': ['resetUtcHour', 'allowUnlimitedDropIns', 'antiSpikeMaxDamagePerRun', 'emptyBoardParScoreInt', 'maxVisibleBalls', 'sceneHpScalePct'],
    'environment_damage.json': ['clusterRadiusCm', 'maxMarksPerRoom', 'minImpactSpeedCmPerSec', 'modifierDamagePct', 'surfaces'],
  };

  for (const fileName of INTEGER_CONFIG_FILES) {
    const fullPath = resolve(dataDir, fileName);
    const raw = readFileSync(fullPath, 'utf8');
    // Check raw JSON text for decimal literals as well (e.g. 1.0 parses as integer 1 in JS).
    const decimalMatch = raw.match(/(?<!["\w])(-?\d+\.\d+)(?!["\w])/);
    if (decimalMatch) {
      errors.push(`${fileName}: raw decimal literal detected (${decimalMatch[1]})`);
    }
    const parsed = JSON.parse(raw);
    for (const req of requiredKeys[fileName] ?? []) {
      if (!(req in parsed)) {
        errors.push(`${fileName}: missing required key "${req}"`);
      }
    }
    errors.push(...validateIntegerConfigObject(parsed, fileName));
  }

  return errors;
}

const isMain = process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1]);
if (isMain) {
  const dataDir = resolve(process.cwd(), 'data');
  const errors = validateDataDirectory(dataDir);
  if (errors.length > 0) {
    for (const err of errors) console.error(`[validate-data] ERROR: ${err}`);
    process.exit(1);
  }
  console.log(`[validate-data] OK (${INTEGER_CONFIG_FILES.length} whole-number config files validated).`);
}
