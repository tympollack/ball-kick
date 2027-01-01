import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { checkBoundaries } from '../check_boundaries.mjs';
import { createRepositories } from '../lib/repository_router.mjs';
import { validateMockSandbox } from '../seed_mock.mjs';

test('validateMockSandbox succeeds offline with explicit BALLKICK_MOCK_MODE=true', () => {
  const summary = validateMockSandbox(undefined, { BALLKICK_MOCK_MODE: 'true' });
  assert.equal(summary.rooms, 2);
  assert.ok(summary.props >= 8);
  assert.deepEqual(summary.stepTiers, [0, 1200, 5400, 12000]);
  assert.equal(summary.totalCostCents, 189600);
});

test('validateMockSandbox fails closed when BALLKICK_MOCK_MODE is disabled or unset', () => {
  assert.throws(
    () => validateMockSandbox(undefined, { BALLKICK_MOCK_MODE: 'false' }),
    /requires live SUPABASE_URL and SUPABASE_ANON_KEY/
  );
  assert.throws(
    () => validateMockSandbox(undefined, { BALLKICK_MOCK_MODE: '' }),
    /must be set explicitly to "true" or "false"/
  );
});

test('repository router binds in-memory providers when BALLKICK_MOCK_MODE=true', () => {
  const repos = createRepositories({ env: { BALLKICK_MOCK_MODE: 'true' } });
  assert.equal(repos.mode, 'mock');

  const livingRoom = repos.propCatalog.getRoom('living_room_01');
  assert.ok(livingRoom);
  livingRoom.label = 'mutated';
  assert.notEqual(
    repos.propCatalog.getRoom('living_room_01').label,
    'mutated',
    'Mock provider must return defensive clones'
  );

  const zeroSteps = repos.stepCounter.getFeedBySteps(0);
  assert.equal(zeroSteps.daily_steps, 0);
  assert.equal(repos.stepCounter.getFeedBySteps(12000).daily_steps, 12000);
  assert.equal(repos.hubClient.getProfile().environment, 'mock');
});

test('repository router fails closed when BALLKICK_MOCK_MODE=false without live creds', () => {
  assert.throws(
    () =>
      createRepositories({
        env: {
          BALLKICK_MOCK_MODE: 'false',
          SUPABASE_URL: 'YOUR_SUPABASE_URL',
          SUPABASE_ANON_KEY: '',
        },
      }),
    /requires live SUPABASE_URL and SUPABASE_ANON_KEY/
  );
});

test('checkBoundaries detects UnityEngine imports in src/SimCore', () => {
  const tmpRoot = mkdtempSync(join(tmpdir(), 'ball-kick-boundaries-'));
  try {
    const simDir = join(tmpRoot, 'src', 'SimCore');
    mkdirSync(simDir, { recursive: true });
    writeFileSync(
      join(simDir, 'BadFile.cs'),
      'using UnityEngine;\npublic class BadFile {}\n',
      'utf8'
    );
    writeFileSync(
      join(simDir, 'GoodFile.cs'),
      '// Mentioning UnityEngine in a comment is fine.\npublic class GoodFile {}\n',
      'utf8'
    );

    const result = checkBoundaries(tmpRoot);
    assert.equal(result.scannedFiles, 2);
    assert.equal(result.violations.length, 1);
    assert.match(result.violations[0].file, /BadFile\.cs$/);
  } finally {
    rmSync(tmpRoot, { recursive: true, force: true });
  }
});

test('checkBoundaries passes on current repository layout', () => {
  const result = checkBoundaries();
  assert.equal(result.violations.length, 0);
});
