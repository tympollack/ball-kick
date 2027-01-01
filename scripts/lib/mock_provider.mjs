import { readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = fileURLToPath(new URL('.', import.meta.url));
export const DEFAULT_FIXTURES_DIR = resolve(__dirname, '../../fixtures/mock');

function readFixtureJson(fixturesDir, filename) {
  const fullPath = join(fixturesDir, filename);
  return JSON.parse(readFileSync(fullPath, 'utf8'));
}

/**
 * Loads deterministic zero-secret fixtures strictly in memory.
 * Never performs network I/O.
 */
export function loadMockFixtures(fixturesDir = DEFAULT_FIXTURES_DIR) {
  return {
    propsCatalog: readFixtureJson(fixturesDir, 'living_room_props.json'),
    kickChain15s: readFixtureJson(fixturesDir, 'kick_chain_15s.json'),
    stepBudgetFeeds: readFixtureJson(fixturesDir, 'step_budget_feeds.json'),
    hubProfile: readFixtureJson(fixturesDir, 'hub_profile.json'),
  };
}

/**
 * Creates pure in-memory repository providers backed by fixtures/mock/*.json.
 */
export function createMockRepositories(fixturesDir = DEFAULT_FIXTURES_DIR) {
  const fixtures = loadMockFixtures(fixturesDir);

  return {
    mode: 'mock',
    propCatalog: {
      listRooms() {
        return structuredClone(fixtures.propsCatalog.rooms);
      },
      getRoom(roomId) {
        const room = fixtures.propsCatalog.rooms.find((r) => r.room_id === roomId);
        return room ? structuredClone(room) : null;
      },
    },
    telemetryTrace: {
      getSampleKickChain() {
        return structuredClone(fixtures.kickChain15s);
      },
    },
    stepCounter: {
      listFeeds() {
        return structuredClone(fixtures.stepBudgetFeeds.feeds);
      },
      getFeedBySteps(dailySteps) {
        const feed = fixtures.stepBudgetFeeds.feeds.find(
          (f) => f.daily_steps === dailySteps
        );
        return feed ? structuredClone(feed) : null;
      },
    },
    hubClient: {
      getProfile() {
        return structuredClone(fixtures.hubProfile.player);
      },
    },
  };
}
