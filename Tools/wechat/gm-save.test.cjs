// node --test Tools/wechat/gm-save.test.cjs   (install dresssort-api dependencies first)
// No CloudBase client or network traffic. Login and bearer validation use the real game code.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const lib = '../../cloudfunctions/dresssort-api/lib/';
const db = new Map();
let race;
const col = {
  where(filter) {
    const read = () => [...db.values()].find(doc => Object.keys(filter).every(k => doc[k] === filter[k]));
    return {
      limit() { return this; },
      async get() { return { data: read() ? [structuredClone(read())] : [] }; },
      async update(next) {
        if (race) { const run = race; race = null; await run(); }
        const doc = read();
        if (!doc) return { updated: 0 };
        Object.assign(doc, next);
        return { updated: 1 };
      },
    };
  },
  async add(doc) {
    if (db.has(doc.userId)) throw Error('duplicate');
    db.set(doc.userId, { ...doc, _id: db.size + 1 });
    return { id: db.size };
  },
};
function mock(module, exports) { require.cache[require.resolve(lib + module)] = { exports }; }
const history = [];
let unavailable = false;
mock('db', { getCollection: () => col, getDb: () => ({
  command: { set: value => value },
  collection: name => ({ add: async row => {
    if (unavailable) throw Error('unavailable');
    history.push({ name, ...structuredClone(row) });
  } }),
}) });
let clubSession;
mock('game-club', { upsertWxSession: (id, key) => { clubSession = { id, key }; } });
Object.assign(process.env, {
  DRESSSORT_TT_APPID: 'test-only', DRESSSORT_TT_SECRET: 'test-only',
  GAME_KEY: 'dresssort', DRESSSORT_JWT_SECRET: 'test-only', DRESSSORT_WX_APPID: 'fake', DRESSSORT_WX_SECRET: 'fake',
});
const { handleLogin } = require(lib + 'auth');
const { handlePull, handlePush, handleWipe } = require(lib + 'save');
let gm, last;
global.fetch = async (url, options) => {
  if (url.includes('toutiao.com/api/apps/v2/jscode2session')) {
    assert.equal(options.method, 'POST');
    return { text: async () => JSON.stringify({ err_no: 0, data: { openid: JSON.parse(options.body).code } }) };
  }
  if (url.includes('jscode2session')) {
    const openid = new URL(url).searchParams.get('js_code');
    return { text: async () => JSON.stringify({ openid, session_key: 'stub', unionid: openid === 'first' ? 'global-id' : '' }) };
  }
  assert.ok(url.endsWith('/game-config'));
  last = JSON.parse(options.body);
  return { ok: gm != null, json: async () => ({ ok: true, gm }) };
};
const login = code => handleLogin({ body: { platform: 'wx', code, unionId: 'spoof' } });
const request = ({ token }, body = {}) => ({ headers: { authorization: 'Bearer ' + token }, body });
const push = (account, updatedAt, baseRemoteUpdatedAt, extra = {}) => handlePush(request(account, {
  updatedAt, baseRemoteUpdatedAt, schemaVersion: 1, payload: { meta3D: '{"levelsCleared":29}' }, ...extra,
}));
const reset = (wipeEpoch = 0, digit = 'a') => ({
  wipeEpoch, wipeId: digit.repeat(32), payload: { meta3D: '{"levelsCleared":0}' },
  userId: 'wx:other', unionId: 'spoof',
});

test('signed WeChat identity, permission check and no cross-account targeting', async () => {
  const first = await login('first');
  assert.equal(first.unionId, 'global-id');
  assert.deepEqual(clubSession, { id: 'wx:first', key: 'stub' });
  const other = await login('other');
  assert.equal(other.unionId, '');
  await push(other, 10, 0);
  await push(first, 11, 0, { payload: { meta: '{}', meta3D: '{"levelsCleared":42}' } });
  const before = structuredClone(db);
  await assert.rejects(handleWipe({ body: reset() }), { status: 401 });
  const anon = await handleLogin({ body: { platform: 'anon', anonId: 'anonymous-test-id' } });
  await assert.rejects(handleWipe(request(anon, reset())), { status: 403 });
  for (const role of [null, { enabled: false }, { enabled: true, permissions: ['level'] }]) {
    gm = role;
    await assert.rejects(handleWipe(request(first, reset())), { status: role ? 403 : 503 });
  }
  gm = { enabled: true, permissions: ['wipe'] };
  await handleWipe(request(first, { ...reset(), verifyOnly: true }));
  assert.deepEqual(last, { game_key: 'dresssort', user_id: 'wx:first', platform: 'wechat', open_id: 'first', union_id: 'global-id' });
  await assert.rejects(handleWipe(request(first, { ...reset(), payload: {} })), { status: 400 });
  assert.deepEqual(db, before);
  await handleWipe(request(first, reset()));
  const pulled = await handlePull(request(first));
  assert.equal(pulled.wipeEpoch, 1);
  assert.equal(history.at(-1).reason, 'wipe');
  assert.deepEqual(history.at(-1).payload, before.get('wx:first').payload);
  assert.deepEqual(pulled.payload, reset().payload);
  assert.deepEqual(db.get('wx:other'), before.get('wx:other'));
});
test('old client, stale base, lost wipe reply, and in-flight old push', async () => {
  const first = await login('first');
  gm = { enabled: true, permissions: ['*'] };
  const doc = db.get('wx:first');
  const base = doc.updatedAt;
  await assert.rejects(push(first, base + 10, base, { force: true }), { status: 409, code: 'WIPED_BY_OTHER_CLIENT' });
  await assert.rejects(push(first, base + 10, 1, { wipeEpoch: 1 }), { status: 409, code: 'STALE_UPDATE' });
  await push(first, base + 11, base, { wipeEpoch: 1 });
  const replay = await handleWipe(request(first, reset()));
  assert.equal(replay.replayed, true);
  assert.equal(replay.updatedAt, base);
  assert.equal(doc.updatedAt, base + 11);
  race = () => handleWipe(request(first, reset(1, 'b')));
  await assert.rejects(push(first, base + 22, base + 11, { wipeEpoch: 1 }), err =>
    err.code === 'WIPED_BY_OTHER_CLIENT' && err.data.remote.wipeEpoch === 2);
  assert.deepEqual(doc.payload, reset().payload);
  await assert.rejects(handleWipe(request(first, reset())), { status: 409 });
  const legacy = await login('open-only');
  await handleWipe(request(legacy, reset()));
  assert.equal(last.union_id, '');
  assert.equal(last.open_id, 'open-only');
  assert.equal((await handlePull(request(legacy))).wipeEpoch, 1);
});


test('identical channel IDs remain isolated and stale lower progress is never accepted', async () => {
  const wx = await login('same');
  const dy = await handleLogin({ body: { platform: 'dy', code: 'same' } });
  assert.equal(dy.userId, 'dy:same');
  assert.equal(wx.userId, 'wx:same');
  await push(wx, 100, 0);
  assert.equal((await handlePull(request(dy))).exists, false);
  const progress = levelsCleared => ({ payload: { meta3D: JSON.stringify({ levelsCleared }) } });
  await push(dy, 100, 0, progress(2));
  await push(dy, 101, 100, progress(5));
  const snapshots = history.length;
  assert.equal(history.at(-1).name, 'dresssort_playerData_history');
  assert.equal(history.at(-1).userId, dy.userId);
  assert.deepEqual(history.at(-1).payload, progress(2).payload);
  await assert.rejects(push(dy, 200, 101, progress(1)), err =>
    err.code === 'STALE_UPDATE' && err.status === 409 && err.data.reason === 'PROGRESS_REGRESSION');
  await push(dy, 102, 101, progress(5));
  assert.equal(history.length, snapshots);
  await assert.rejects(handleWipe(request(dy, reset())), {status:403});
  unavailable = true;
  try { await push(dy, 103, 102, progress(6)); } finally { unavailable = false; }
  assert.deepEqual((await handlePull(request(dy))).payload, progress(6).payload);
  assert.deepEqual((await handlePull(request(wx))).payload, progress(29).payload);
});
