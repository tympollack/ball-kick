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

const ALLOWED_RELEASE_PAYLOADS = new Set(['none', 'ballistic_drive', 'armored_heavy', 'explosive_release']);

export function validateKickChargeSchema(cfg, fileName = 'kick_charge_and_skill_check.json') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  const sc = cfg.stationaryCharge;
  if (!sc) {
    errors.push(`${fileName}: missing stationaryCharge`);
  } else {
    if (sc.minPowerPct > sc.maxPowerPct) errors.push(`${fileName}: minPowerPct > maxPowerPct`);
    if (sc.quickTapMaxMs < 0 || sc.fullChargeMs < 1) errors.push(`${fileName}: invalid stationary charge durations`);
  }
  const gate = cfg.liveBallGate;
  if (!gate) {
    errors.push(`${fileName}: missing liveBallGate`);
  } else if (gate.minAirHeightCm < 0 || gate.minGroundSpeedCmPerSec < 0 || gate.recentBounceWindowMs < 0) {
    errors.push(`${fileName}: negative liveBallGate thresholds`);
  }
  const sk = cfg.skillCheck;
  if (!sk || !Array.isArray(sk.tiers) || sk.tiers.length === 0) {
    errors.push(`${fileName}: skillCheck.tiers must be a non-empty array`);
  } else {
    let prevTier = 0;
    for (const tier of sk.tiers) {
      if (tier.tierId <= prevTier) {
        errors.push(`${fileName}: tierId ${tier.tierId} must be strictly ascending`);
      }
      prevTier = tier.tierId;
      if (!(tier.sweetSpotStartPct >= 0 && tier.sweetSpotStartPct < tier.sweetSpotEndPct && tier.sweetSpotEndPct <= 100)) {
        errors.push(`${fileName}: tier ${tier.tierId} has invalid sweetSpot bounds (${tier.sweetSpotStartPct}..${tier.sweetSpotEndPct})`);
      }
      if (tier.ringCycleMs <= 0 || tier.hitstopTicks < 0 || tier.damageMultiplierInt < 1 || tier.heatSpikeInt < 0) {
        errors.push(`${fileName}: tier ${tier.tierId} has invalid numeric bounds`);
      }
      if (!ALLOWED_RELEASE_PAYLOADS.has(tier.releasePayload)) {
        errors.push(`${fileName}: tier ${tier.tierId} has unknown releasePayload "${tier.releasePayload}"`);
      }
    }
  }
  return errors;
}

export function validateLandscapeSchema(cfg, validAuthorityIds, fileName = 'landscape_tiers.json') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  if (!Array.isArray(cfg.stages) || cfg.stages.length === 0) {
    errors.push(`${fileName}: stages must be a non-empty array`);
    return errors;
  }
  for (const s of cfg.stages) {
    if ('minPlayers' in s || 'maxPlayers' in s) {
      errors.push(`${fileName}: stage "${s.stageId}" must not define minPlayers/maxPlayers (single shared event room policy)`);
    }
    if (s.openWindowSeconds <= 0 || s.maxVisibleBalls <= 0 || s.structureMaxHp <= 0 || s.sceneHpScalePct <= 0) {
      errors.push(`${fileName}: stage "${s.stageId}" has invalid positive bounds`);
    }
    if (validAuthorityIds && !validAuthorityIds.has(s.authorityProfileId)) {
      errors.push(`${fileName}: stage "${s.stageId}" references unknown authorityProfileId "${s.authorityProfileId}"`);
    }
  }
  return errors;
}

export function validateSkinSchema(cfg, fileName = 'skin_magic_eight_ball.json') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  if ('grantDoOverBounceWindowMs' in cfg || 'allowDoOverBounceWindowMs' in cfg) {
    errors.push(`${fileName}: forbidden do-over bounce key detected`);
  }
  const fk = cfg.skillKickFakeout;
  if (fk) {
    if ('grantDoOverBounceWindowMs' in fk || fk.allowDoOverBounce !== false) {
      errors.push(`${fileName}: skillKickFakeout must enforce allowDoOverBounce: false with no do-over window`);
    }
    if (fk.clearSkillMultiplier !== true || fk.suppressChaosPayload !== true) {
      errors.push(`${fileName}: skillKickFakeout must set clearSkillMultiplier: true and suppressChaosPayload: true`);
    }
  } else {
    errors.push(`${fileName}: missing skillKickFakeout`);
  }
  if (!Array.isArray(cfg.fortunes) || cfg.fortunes.length === 0) {
    errors.push(`${fileName}: fortunes must be a non-empty array`);
  } else {
    const sum = cfg.fortunes.reduce((acc, f) => acc + (f.weightInt ?? 0), 0);
    if (sum !== 100) {
      errors.push(`${fileName}: sum(fortunes[].weightInt) must equal 100 (got ${sum})`);
    }
  }
  return errors;
}

const ALLOWED_ACH_CATEGORIES = new Set(['speed', 'mastery', 'survival', 'secret', 'civic', 'exploration', 'community', 'milestone']);
const ALLOWED_ACH_RARITIES = new Set(['common', 'uncommon', 'rare', 'epic', 'legendary']);
const ALLOWED_ACH_OPS = new Set(['eq', 'gte', 'lte']);
const ACH_ID_PATTERN = /^ballkick:[a-z0-9_]+$/;

export function validateAchievementsSchema(cfg, fileName = 'achievements.json') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  if (cfg.appId !== 'ballkick') errors.push(`${fileName}: appId must be "ballkick"`);
  if (!Array.isArray(cfg.achievements) || cfg.achievements.length === 0) {
    errors.push(`${fileName}: achievements must be a non-empty array`);
    return errors;
  }
  const seen = new Set();
  for (const a of cfg.achievements) {
    if (!ACH_ID_PATTERN.test(a.id ?? '')) errors.push(`${fileName}: invalid achievement id "${a.id}"`);
    if (seen.has(a.id)) errors.push(`${fileName}: duplicate achievement id "${a.id}"`);
    seen.add(a.id);
    if (!Number.isInteger(a.points) || a.points < 0) errors.push(`${fileName}: ${a.id} points must be a non-negative integer`);
    if (!ALLOWED_ACH_CATEGORIES.has(a.category)) errors.push(`${fileName}: ${a.id} unknown category "${a.category}"`);
    if (!ALLOWED_ACH_RARITIES.has(a.rarity)) errors.push(`${fileName}: ${a.id} unknown rarity "${a.rarity}"`);
    if (!a.criteria || !['threshold', 'cumulative'].includes(a.criteria.type)) {
      errors.push(`${fileName}: ${a.id} criteria.type must be threshold or cumulative`);
    } else {
      if (!ALLOWED_ACH_OPS.has(a.criteria.operator)) errors.push(`${fileName}: ${a.id} invalid criteria.operator "${a.criteria.operator}"`);
      if (!Number.isInteger(a.criteria.targetValue) || a.criteria.targetValue < 0) {
        errors.push(`${fileName}: ${a.id} criteria.targetValue must be a non-negative integer`);
      }
    }
  }
  return errors;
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
    if (fileName === 'kick_charge_and_skill_check.json') {
      errors.push(...validateKickChargeSchema(parsed, fileName));
    }
  }

  // Validate Magic 8-Ball skin config when present.
  try {
    const skinPath = resolve(dataDir, 'skins/skin_magic_eight_ball.json');
    const skinRaw = readFileSync(skinPath, 'utf8');
    const skinDecimal = skinRaw.match(/(?<!["\w])(-?\d+\.\d+)(?!["\w])/);
    if (skinDecimal) errors.push(`skins/skin_magic_eight_ball.json: raw decimal literal detected (${skinDecimal[1]})`);
    const skinParsed = JSON.parse(skinRaw);
    errors.push(...validateIntegerConfigObject(skinParsed, 'skins/skin_magic_eight_ball.json'));
    errors.push(...validateSkinSchema(skinParsed, 'skins/skin_magic_eight_ball.json'));
  } catch (err) {
    errors.push(`skins/skin_magic_eight_ball.json: ${err.message}`);
  }

  // Validate landscape_tiers.json + cross-file authorityProfileId references.
  try {
    const rosterRaw = readFileSync(resolve(dataDir, 'authority_roster.json'), 'utf8');
    const roster = JSON.parse(rosterRaw);
    const validAuthIds = new Set((roster.profiles ?? []).map((p) => p.authorityId));

    const landPath = resolve(dataDir, 'landscape_tiers.json');
    const landRaw = readFileSync(landPath, 'utf8');
    const landDecimal = landRaw.match(/(?<!["\w])(-?\d+\.\d+)(?!["\w])/);
    if (landDecimal) errors.push(`landscape_tiers.json: raw decimal literal detected (${landDecimal[1]})`);
    const landParsed = JSON.parse(landRaw);
    errors.push(...validateIntegerConfigObject(landParsed, 'landscape_tiers.json'));
    errors.push(...validateLandscapeSchema(landParsed, validAuthIds, 'landscape_tiers.json'));
  } catch (err) {
    errors.push(`landscape_tiers.json: ${err.message}`);
  }

  // Validate achievements.json aligned with @digitalcanopy/achievements.
  try {
    const achPath = resolve(dataDir, 'achievements.json');
    const achRaw = readFileSync(achPath, 'utf8');
    const achDecimal = achRaw.match(/(?<!["\w])(-?\d+\.\d+)(?!["\w])/);
    if (achDecimal) errors.push(`achievements.json: raw decimal literal detected (${achDecimal[1]})`);
    const achParsed = JSON.parse(achRaw);
    errors.push(...validateIntegerConfigObject(achParsed, 'achievements.json'));
    errors.push(...validateAchievementsSchema(achParsed, 'achievements.json'));
  } catch (err) {
    errors.push(`achievements.json: ${err.message}`);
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
