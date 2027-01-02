import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const INTEGER_CONFIG_FILES = [
  'materials.json',
  'kick_charge_and_skill_check.json',
  'dev_overlay_config.json',
  'leaderboard_config.json',
  'environment_damage.json',
  'mounts_and_avatars.json',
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

const ALLOWED_BINDING_SCOPES = new Set(['account_shared', 'account_soulbound', 'avatar_soulbound']);

export function validateMountsAvatarsSchema(cfg, fileName = 'mounts_and_avatars.json') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  for (const key of ['wheelieShoes', 'puffMount', 'onFootStepMeter', 'stepBonusFromLevels', 'multiAvatar']) {
    if (!cfg[key] || typeof cfg[key] !== 'object') errors.push(`${fileName}: missing required key "${key}"`);
  }
  if (cfg.multiAvatar && 'oneRankedEntryPerAccountPerDailyBucket' in cfg.multiAvatar) {
    errors.push(`${fileName}: forbidden ranked cap key oneRankedEntryPerAccountPerDailyBucket (casual Daily Events policy)`);
  }
  if (cfg.puffMount && cfg.puffMount.countsAsStepsUsed !== false) {
    errors.push(`${fileName}: puffMount.countsAsStepsUsed must be false`);
  }
  if (cfg.wheelieShoes && cfg.wheelieShoes.countsAsStepsUsed !== false) {
    errors.push(`${fileName}: wheelieShoes.countsAsStepsUsed must be false`);
  }
  if (cfg.onFootStepMeter && cfg.onFootStepMeter.cmPerStepConsumedInt < 1) {
    errors.push(`${fileName}: onFootStepMeter.cmPerStepConsumedInt must be >= 1`);
  }
  const tiers = cfg.stepBonusFromLevels?.levelBonusLookup;
  if (!Array.isArray(tiers) || tiers.length === 0) {
    errors.push(`${fileName}: stepBonusFromLevels.levelBonusLookup must be a non-empty array`);
  } else {
    let expectedMin = 1;
    for (const t of tiers) {
      if (t.minLevelInt !== expectedMin) {
        errors.push(`${fileName}: levelBonusLookup gap/overlap at minLevelInt=${t.minLevelInt} (expected ${expectedMin})`);
      }
      if (t.maxLevelInt < t.minLevelInt) {
        errors.push(`${fileName}: levelBonusLookup inverted range ${t.minLevelInt}..${t.maxLevelInt}`);
      }
      if (t.bonusStepsPerDayInt < 0) {
        errors.push(`${fileName}: levelBonusLookup negative bonusStepsPerDayInt at level ${t.minLevelInt}`);
      }
      expectedMin = t.maxLevelInt + 1;
    }
  }
  return errors;
}

export function validateCosmeticSchema(cfg, fileName = 'cosmetics') {
  const errors = [];
  if (!cfg || typeof cfg !== 'object') return [`${fileName}: root must be an object`];
  if (cfg.lootBoxAllowed === true) errors.push(`${fileName}: lootBoxAllowed must be false`);
  const items = Array.isArray(cfg.items) ? cfg.items : [cfg];
  for (const item of items) {
    if (!item.itemId) errors.push(`${fileName}: item missing itemId`);
    if (!ALLOWED_BINDING_SCOPES.has(item.bindingScope)) {
      errors.push(`${fileName}: "${item.itemId}" has invalid bindingScope "${item.bindingScope}"`);
    }
    if (item.lootBoxAllowed === true) {
      errors.push(`${fileName}: "${item.itemId}" lootBoxAllowed must be false`);
    }
    if (item.movementParityLocked === true && 'cruiseSpeedPctOverride' in item) {
      errors.push(`${fileName}: "${item.itemId}" is parity-locked and cannot specify cruiseSpeedPctOverride`);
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
    'mounts_and_avatars.json': ['wheelieShoes', 'puffMount', 'onFootStepMeter', 'stepBonusFromLevels', 'multiAvatar'],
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
    if (fileName === 'mounts_and_avatars.json') {
      errors.push(...validateMountsAvatarsSchema(parsed, fileName));
    }
  }

  // Validate cosmetic catalog & Purple Dragon prestige mount configs + starterCatalogIds parity.
  const catalogById = new Map();
  for (const rel of ['cosmetics/cosmetic_catalog.json', 'cosmetics/purple_dragon_mount.json']) {
    try {
      const full = resolve(dataDir, rel);
      const raw = readFileSync(full, 'utf8');
      const dec = raw.match(/(?<!["\w])(-?\d+\.\d+)(?!["\w])/);
      if (dec) errors.push(`${rel}: raw decimal literal detected (${dec[1]})`);
      const parsed = JSON.parse(raw);
      errors.push(...validateIntegerConfigObject(parsed, rel));
      errors.push(...validateCosmeticSchema(parsed, rel));
      if (rel === 'cosmetics/cosmetic_catalog.json' && Array.isArray(parsed.items)) {
        for (const item of parsed.items) catalogById.set(item.itemId, item);
      }
    } catch (err) {
      errors.push(`${rel}: ${err.message}`);
    }
  }
  try {
    const ma = JSON.parse(readFileSync(resolve(dataDir, 'mounts_and_avatars.json'), 'utf8'));
    for (const [section, expectedSlot] of [['wheelieShoes', 'wheelie_shoe'], ['puffMount', 'mount']]) {
      for (const id of ma[section]?.starterCatalogIds ?? []) {
        const entry = catalogById.get(id);
        if (!entry) {
          errors.push(`mounts_and_avatars.json: ${section}.starterCatalogIds references missing catalog item "${id}"`);
        } else if (entry.slotType !== expectedSlot) {
          errors.push(`mounts_and_avatars.json: "${id}" has slotType "${entry.slotType}" (expected "${expectedSlot}")`);
        }
      }
    }
  } catch (err) {
    errors.push(`mounts_and_avatars.json: cross-file starter validation failed (${err.message})`);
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
