#!/usr/bin/env node
import { existsSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createRepositories } from './lib/repository_router.mjs';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
const ROOT_DIR = resolve(__dirname, '..');
const EXPECTED_STEP_TIERS = [0, 1200, 5400, 12000];
const SECRET_PATTERNS = [
  /sk-[a-zA-Z0-9]{20,}/,
  /ghp_[a-zA-Z0-9]{20,}/,
  /eyJhbGciOi[a-zA-Z0-9_-]{20,}/,
  /AKIA[0-9A-Z]{16}/,
];

function parseEnvFile(path) {
  if (!existsSync(path)) {
    return {};
  }
  const text = readFileSync(path, 'utf8');
  const vars = {};
  for (const line of text.split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith('#')) continue;
    const eqIdx = trimmed.indexOf('=');
    if (eqIdx === -1) continue;
    const key = trimmed.slice(0, eqIdx).trim();
    const value = trimmed.slice(eqIdx + 1).trim();
    vars[key] = value;
  }
  return vars;
}

function parseEnvExample(path) {
  if (!existsSync(path)) {
    throw new Error(`Missing .env.example at ${path}`);
  }
  return parseEnvFile(path);
}

function assert(condition, message) {
  if (!condition) {
    throw new Error(`Mock seed validation failed: ${message}`);
  }
}

export function validateMockSandbox(rootDir = ROOT_DIR, envOverrides = process.env) {
  const envExamplePath = resolve(rootDir, '.env.example');
  const envVars = parseEnvExample(envExamplePath);

  assert(
    envVars.BALLKICK_MOCK_MODE === 'true',
    '.env.example must default BALLKICK_MOCK_MODE=true'
  );
  assert(
    !envVars.SUPABASE_ANON_KEY,
    '.env.example must leave SUPABASE_ANON_KEY empty'
  );

  for (const [key, val] of Object.entries(envVars)) {
    for (const pattern of SECRET_PATTERNS) {
      assert(!pattern.test(val), `.env.example key ${key} looks like a live secret`);
    }
  }

  const localEnv = parseEnvFile(resolve(rootDir, '.env'));
  const effectiveEnv = { ...localEnv, ...envOverrides };
  const repos = createRepositories({
    env: effectiveEnv,
    fixturesDir: resolve(rootDir, 'fixtures/mock'),
  });

  const rooms = repos.propCatalog.listRooms();
  assert(rooms.length >= 2, 'Expected at least Living Room and Backyard rooms');

  const propIds = new Set();
  for (const room of rooms) {
    assert(Number.isInteger(room.seed), `Room ${room.room_id} seed must be an integer`);
    assert(Array.isArray(room.props) && room.props.length > 0, `Room ${room.room_id} must contain props`);
    for (const prop of room.props) {
      assert(!propIds.has(prop.prop_id), `Duplicate prop_id ${prop.prop_id}`);
      propIds.add(prop.prop_id);
      assert(prop.replacement_cost_cents >= 0, `Negative cost on ${prop.prop_id}`);
      assert(prop.shatter_impulse_ns > 0, `Non-positive shatter impulse on ${prop.prop_id}`);
    }
  }

  const chain = repos.telemetryTrace.getSampleKickChain();
  assert(chain.tick_rate_hz === 60, 'Kick chain tick_rate_hz must be 60');
  assert(chain.duration_seconds === 15, 'Kick chain duration_seconds must be 15');
  assert(chain.duration_ticks === 900, 'Kick chain duration_ticks must be 900');
  assert(Number.isInteger(chain.seed), 'Kick chain seed must be an integer');

  let prevTick = -1;
  let totalCost = 0;
  let shatterCount = 0;
  for (const event of chain.events) {
    assert(event.tick >= prevTick, `Kick chain events out of order at tick ${event.tick}`);
    assert(event.tick <= chain.duration_ticks, `Event tick ${event.tick} exceeds 900`);
    if (event.prop_id !== null) {
      assert(propIds.has(event.prop_id), `Kick chain references unknown prop_id ${event.prop_id}`);
    }
    totalCost += event.cost_delta_cents;
    if (event.type === 'PROP_SHATTER' || event.type === 'EXPLOSIVE_RICOCHET') {
      shatterCount += 1;
    }
    prevTick = event.tick;
  }
  assert(
    totalCost === chain.totals.total_cost_cents,
    `Kick chain cost total mismatch: sum=${totalCost}, declared=${chain.totals.total_cost_cents}`
  );
  assert(
    shatterCount === chain.totals.shattered_prop_count,
    `Kick chain shatter count mismatch: sum=${shatterCount}, declared=${chain.totals.shattered_prop_count}`
  );

  const feeds = repos.stepCounter.listFeeds();
  const seenSteps = feeds.map((f) => f.daily_steps).sort((a, b) => a - b);
  for (const tier of EXPECTED_STEP_TIERS) {
    assert(seenSteps.includes(tier), `Missing required step-budget feed for ${tier} steps`);
  }

  const profile = repos.hubClient.getProfile();
  assert(profile.environment === 'mock', 'Mock Hub profile environment must be "mock"');
  assert(
    typeof profile.hub_origin === 'string' && profile.hub_origin.includes('-stag'),
    'Mock Hub profile hub_origin must use -stag hostname'
  );
  assert(Array.isArray(profile.avatars) && profile.avatars.length >= 1, 'Mock profile must include avatars');

  return {
    rooms: rooms.length,
    props: propIds.size,
    chainEvents: chain.events.length,
    totalCostCents: totalCost,
    stepTiers: seenSteps,
    profileHandle: profile.handle,
  };
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const summary = validateMockSandbox();
  console.log('[seed_mock] Offline mock sandbox OK:', JSON.stringify(summary));
}
