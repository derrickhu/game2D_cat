// node --test Tools/wechat/rank-limit.test.cjs
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');

const root = resolve(__dirname, '../..');
const lib = resolve(root, 'cloudfunctions/dresssort-api/lib');
const catalog = readFileSync(resolve(root, 'Assets/DressSort/Scripts/Data/LevelCatalog.cs'), 'utf8');
const lastLevel = Number(catalog.match(/public const int Count\s*=\s*(\d+)\s*;/)[1]);

// Exercise the real rank handler without signing in or sending scores to the live board.
process.env.GAME_KEY = 'dresssort';
delete process.env.DRESSSORT_RANK_BLOCKED_UIDS;
delete process.env.DRESSSORT_RANK_MAX_CLEARED;
let row;
const col = {
  where: () => ({ limit: () => ({ get: async () => ({ data: row ? [row] : [] }) }) }),
  add: async doc => { row = { ...doc, _id: 'test' }; },
  doc: () => ({ update: async patch => { Object.assign(row, patch); } }),
};
require.cache[require.resolve(lib + '/auth')] = {
  exports: { requireUser: () => ({ userId: 'wx:test', platform: 'wx' }) },
};
require.cache[require.resolve(lib + '/db')] = { loaded: true, exports: { getRankingCollection: () => col } };
const { handleSubmit } = require(lib + '/rank');
const submit = cleared => handleSubmit({ body: { cleared } });

test('default ranking cap follows the last playable main level', async () => {
  row = null;
  assert.equal((await submit(500)).mode, 'insert');
  assert.equal((await submit(501)).mode, 'update');
  assert.equal((await submit(lastLevel)).record.cleared, lastLevel);
  await assert.rejects(submit(lastLevel + 1), { status: 400, code: 'CLEARED_TOO_HIGH' });
  assert.equal((await submit(500)).reason, 'NOT_BETTER');
  assert.equal(row.cleared, lastLevel);
});

test('an explicit server limit is honored and an invalid one falls back to the catalog', async t => {
  row = null;
  t.after(() => { delete process.env.DRESSSORT_RANK_MAX_CLEARED; });
  process.env.DRESSSORT_RANK_MAX_CLEARED = '500';
  await assert.rejects(submit(501), { code: 'CLEARED_TOO_HIGH' });
  assert.equal(row, null);
  process.env.DRESSSORT_RANK_MAX_CLEARED = String(lastLevel);
  assert.equal((await submit(lastLevel)).mode, 'insert');
  process.env.DRESSSORT_RANK_MAX_CLEARED = 'invalid';
  assert.equal((await submit(lastLevel)).reason, 'NOT_BETTER');
});
