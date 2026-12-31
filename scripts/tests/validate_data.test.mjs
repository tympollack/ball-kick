import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { validateAchievementsSchema, validateDataDirectory, validateIntegerConfigObject, validateKickChargeSchema, validateLandscapeSchema, validateSkinSchema } from '../validate-data.mjs';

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

test('validateKickChargeSchema rejects inverted power, sweet spots, non-ascending tiers, and unknown payload', () => {
  const errors = validateKickChargeSchema({
    stationaryCharge: { quickTapMaxMs: 100, minPowerPct: 80, maxPowerPct: 50, fullChargeMs: 900 },
    liveBallGate: { minAirHeightCm: 20, minGroundSpeedCmPerSec: 100, recentBounceWindowMs: 400 },
    skillCheck: {
      tiers: [
        { tierId: 2, ringCycleMs: 800, sweetSpotStartPct: 90, sweetSpotEndPct: 60, hitstopTicks: 3, damageMultiplierInt: 1, heatSpikeInt: 5, releasePayload: 'invalid_payload' },
        { tierId: 1, ringCycleMs: 800, sweetSpotStartPct: 60, sweetSpotEndPct: 90, hitstopTicks: 3, damageMultiplierInt: 1, heatSpikeInt: 5, releasePayload: 'none' },
      ],
    },
  });
  assert.ok(errors.some((e) => e.includes('minPowerPct')));
  assert.ok(errors.some((e) => e.includes('sweetSpot')));
  assert.ok(errors.some((e) => e.includes('ascending')));
  assert.ok(errors.some((e) => e.includes('invalid_payload')));
});

test('validateSkinSchema rejects bad fortune weights and forbidden do-over keys', () => {
  const errors = validateSkinSchema({
    skillKickFakeout: { allowDoOverBounce: true, grantDoOverBounceWindowMs: 500, clearSkillMultiplier: false, suppressChaosPayload: true },
    fortunes: [{ fortuneId: 'a', weightInt: 40 }, { fortuneId: 'b', weightInt: 40 }],
  });
  assert.ok(errors.some((e) => e.includes('allowDoOverBounce')));
  assert.ok(errors.some((e) => e.includes('clearSkillMultiplier')));
  assert.ok(errors.some((e) => e.includes('100')));
});

test('validateLandscapeSchema rejects minPlayers/maxPlayers splitting and unknown authorityProfileId', () => {
  const errors = validateLandscapeSchema(
    { stages: [{ stageId: 'tiny', minPlayers: 1, maxPlayers: 4, openWindowSeconds: 60, maxVisibleBalls: 12, structureMaxHp: 500, sceneHpScalePct: 100, authorityProfileId: 'unknown_npc' }] },
    new Set(['mom_den']),
  );
  assert.ok(errors.some((e) => e.includes('minPlayers')));
  assert.ok(errors.some((e) => e.includes('unknown_npc')));
});

test('validateAchievementsSchema rejects malformed ids, duplicates, and negative points', () => {
  const errors = validateAchievementsSchema({
    appId: 'ballkick',
    achievements: [
      { id: 'bad_id', points: -5, category: 'unknown', rarity: 'mythic', criteria: { type: 'threshold', operator: 'gte', targetValue: 1 } },
      { id: 'ballkick:ok_one', points: 50, category: 'milestone', rarity: 'common', criteria: { type: 'cumulative', operator: 'gte', targetValue: 1 } },
      { id: 'ballkick:ok_one', points: 50, category: 'milestone', rarity: 'common', criteria: { type: 'cumulative', operator: 'gte', targetValue: 1 } },
    ],
  });
  assert.ok(errors.some((e) => e.includes('invalid achievement id')));
  assert.ok(errors.some((e) => e.includes('points')));
  assert.ok(errors.some((e) => e.includes('duplicate')));
});
