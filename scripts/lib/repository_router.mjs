import { createMockRepositories, DEFAULT_FIXTURES_DIR } from './mock_provider.mjs';

const PLACEHOLDER_VALUES = new Set([
  '',
  'YOUR_SUPABASE_URL',
  'YOUR_SUPABASE_ANON_KEY',
]);

/**
 * Routes repository interfaces to offline in-memory mock providers when
 * BALLKICK_MOCK_MODE=true. Fails closed when mock mode is disabled without
 * live staging/production credentials.
 */
export function createRepositories({
  env = process.env,
  fixturesDir = DEFAULT_FIXTURES_DIR,
} = {}) {
  const rawFlag = (env.BALLKICK_MOCK_MODE ?? '').trim().toLowerCase();
  const isMockMode = rawFlag === 'true' || rawFlag === '1';

  if (isMockMode) {
    return createMockRepositories(fixturesDir);
  }

  if (rawFlag !== 'false' && rawFlag !== '0') {
    throw new Error(
      'BALLKICK_MOCK_MODE must be set explicitly to "true" or "false". ' +
        'Copy .env.example to .env (defaults to BALLKICK_MOCK_MODE=true) for offline development.'
    );
  }

  const supabaseUrl = (env.SUPABASE_URL ?? '').trim();
  const supabaseAnonKey = (env.SUPABASE_ANON_KEY ?? '').trim();

  if (PLACEHOLDER_VALUES.has(supabaseUrl) || PLACEHOLDER_VALUES.has(supabaseAnonKey)) {
    throw new Error(
      'BALLKICK_MOCK_MODE=false requires live SUPABASE_URL and SUPABASE_ANON_KEY values. ' +
        'Set BALLKICK_MOCK_MODE=true for zero-secret offline development.'
    );
  }

  throw new Error(
    'Live Supabase/Hub adapters are not scaffolded yet (see STORY-BK-DB-HUB-BACKEND). ' +
      'Keep BALLKICK_MOCK_MODE=true during Phase 0.'
  );
}
