/**
 * 存档 pull / push 处理
 *
 * 数据模型（MongoDB collection: playerData）：
 *   {
 *     _id,
 *     userId: 'wx:...' | 'dy:...' | 'tap:...' | 'anon:...',
 *     schemaVersion: number,
 *     updatedAt: number (ms),
 *     baseRemoteUpdatedAt: number (ms), // 客户端本地修改基于的云端版本
 *     clientFingerprint: string,
 *     payload: { [key: string]: string },  // 客户端上行的白名单 key -> 原始 JSON 字符串
 *     payloadKeys: string[],
 *     lastWriteAt: number (ms, 服务端写入时间，用于排障)
 *   }
 */

const { httpError } = require('./http');
const { requireUser } = require('./auth');
const { getCollection, getDb } = require('./db');
const { getMaxBytes, getGameKey, getCollectionName } = require('./config');

async function handlePull(req) {
  const { userId, platform } = requireUser(req);
  const col = getCollection();

  const res = await col.where({ userId }).limit(1).get();
  const doc = (res && Array.isArray(res.data) && res.data[0]) || null;

  if (!doc) {
    return {
      userId,
      platform,
      exists: false,
      wipeEpoch: 0,
      schemaVersion: 0,
      updatedAt: 0,
      payload: {},
      payloadKeys: [],
    };
  }

  return {
    userId,
    platform,
    exists: true,
    wipeEpoch: doc.wipeEpoch || 0,
    schemaVersion: doc.schemaVersion || 0,
    updatedAt: doc.updatedAt || 0,
    payload: doc.payload || {},
    payloadKeys: Array.isArray(doc.payloadKeys)
      ? doc.payloadKeys
      : Object.keys(doc.payload || {}),
    clientFingerprint: doc.clientFingerprint || '',
  };
}

// Only 3D saves share the level sequence. Never compare the retired 2D field with it.
function cleared(raw) {
  if (typeof raw !== 'string') return 0;
  try {
    const count = JSON.parse(raw)?.levelsCleared;
    return Number.isSafeInteger(count) && count >= 0 ? count : 0;
  } catch { return 0; }
}

function detectProgressRegression(existing, payload) {
  return Object.hasOwn(payload, 'meta3D') &&
    cleared(payload.meta3D) < cleared(existing?.payload?.meta3D);
}

// Requires an admin-only history collection. Snapshot failure must not block play.
// Revision/epoch guards still apply to the write after this read.
async function maybeWriteSnapshot(old, next, wiping = false) {
  if (!old?.payload) return;
  const level = cleared(old.payload.meta3D);
  const now = Date.now();
  const advance = cleared(next.payload.meta3D) > level;
  if (!wiping && !advance && (!level || now - (old.lastSnapshotAt || 0) < 6 * 3600000)) return;
  try {
    await getDb().collection(getCollectionName('playerData_history')).add({
      userId: old.userId, platform: old.platform, updatedAt: old.updatedAt,
      schemaVersion: old.schemaVersion, wipeEpoch: old.wipeEpoch || 0,
      payload: old.payload, snapshotAt: now, reason: wiping ? 'wipe' : advance ? 'level' : 'interval',
    });
    next.lastSnapshotAt = now;
  } catch {
    console.warn('[save] previous revision snapshot unavailable');
  }
}

async function handlePush(req) {
  const { userId, platform } = requireUser(req);
  const body = req.body || {};

  const schemaVersion = Number(body.schemaVersion);
  const updatedAt = Number(body.updatedAt);
  const baseRemoteUpdatedAt = Number(body.baseRemoteUpdatedAt || 0);
  const payload = body.payload;
  const clientFingerprint = String(body.clientFingerprint || '').slice(0, 200);
  const wipeEpoch = body.wipeEpoch ?? 0;

  if (!Number.isFinite(schemaVersion) || schemaVersion <= 0) {
    throw httpError(400, 'BAD_SCHEMA', 'schemaVersion 非法');
  }
  if (!Number.isFinite(updatedAt) || updatedAt <= 0) {
    throw httpError(400, 'BAD_UPDATED_AT', 'updatedAt 非法');
  }
  if (!Number.isFinite(baseRemoteUpdatedAt) || baseRemoteUpdatedAt < 0) {
    throw httpError(400, 'BAD_BASE_REMOTE_UPDATED_AT', 'baseRemoteUpdatedAt 非法');
  }
  if (!payload || typeof payload !== 'object' || Array.isArray(payload)) {
    throw httpError(400, 'BAD_PAYLOAD', 'payload 必须是 object');
  }

  // 体积上限（粗略按 JSON 序列化后字节数）
  const size = Buffer.byteLength(JSON.stringify(payload), 'utf8');
  const maxBytes = getMaxBytes();
  if (size > maxBytes) {
    throw httpError(413, 'PAYLOAD_TOO_LARGE', `payload 超限: ${size}B > ${maxBytes}B`);
  }

  // 每个 value 必须是字符串（与客户端 PersistService 约定一致）
  const payloadKeys = [];
  for (const k of Object.keys(payload)) {
    const v = payload[k];
    if (typeof v !== 'string') {
      throw httpError(400, 'BAD_PAYLOAD_VALUE', `payload[${k}] 必须是字符串`);
    }
    payloadKeys.push(k);
  }

  const col = getCollection();
  const existingRes = await col.where({ userId }).limit(1).get();
  const existing = (existingRes && Array.isArray(existingRes.data) && existingRes.data[0]) || null;

  checkEpoch(existing, wipeEpoch);
  const prev = existing?.updatedAt || 0;
  if (existing && (updatedAt < prev || baseRemoteUpdatedAt < prev)) conflict(existing, wipeEpoch);

  if (detectProgressRegression(existing, payload)) conflict(existing, wipeEpoch, 'PROGRESS_REGRESSION');

  // 上行只覆盖本次出现的 key，缺 key 不删云端已有的那份。
  let mergedPayload = { ...(existing && existing.payload ? existing.payload : {}) };
  for (const k of Object.keys(payload)) {
    const v = payload[k];
    if (v === undefined || v === null) {
      delete mergedPayload[k];
    } else {
      mergedPayload[k] = v;
    }
  }
  const mergedPayloadKeys = Object.keys(mergedPayload);
  const mergedSize = Buffer.byteLength(JSON.stringify(mergedPayload), 'utf8');
  if (mergedSize > maxBytes) {
    throw httpError(413, 'PAYLOAD_TOO_LARGE', `payload 超限: ${mergedSize}B > ${maxBytes}B`);
  }

  const now = Date.now();
  const docData = {
    userId,
    platform,
    schemaVersion,
    updatedAt,
    baseRemoteUpdatedAt,
    clientFingerprint,
    payload: mergedPayload,
    payloadKeys: mergedPayloadKeys,
    lastWriteAt: now,
  };

  if (existing && existing._id) {
    await maybeWriteSnapshot(existing, docData);
    await updateRevision(col, existing, docData, wipeEpoch);
    return { userId, updatedAt, savedAt: now, mode: 'update', sizeBytes: mergedSize };
  }

  const addRes = await insertRevision(col, docData, wipeEpoch);
  return {
    userId,
    updatedAt,
    savedAt: now,
    mode: 'insert',
    sizeBytes: size,
    _id: addRes && (addRes.id || (addRes._id)),
  };
}

async function latest(col, userId) {
  const res = await col.where({ userId }).limit(1).get();
  return res.data[0] || null;
}

function conflict(doc, epoch, reason) {
  const wipeEpoch = doc?.wipeEpoch || 0;
  const code = wipeEpoch > epoch ? 'WIPED_BY_OTHER_CLIENT' : 'STALE_UPDATE';
  const remote = {
    wipeEpoch, updatedAt: doc?.updatedAt || 0, schemaVersion: doc?.schemaVersion || 0,
    payload: doc?.payload || {}, payloadKeys: doc?.payloadKeys || [],
  };
  throw Object.assign(httpError(409, code, '云存档已变动'), { data: { remote, reason } });
}

function checkEpoch(doc, epoch) {
  if (!Number.isSafeInteger(epoch) || epoch < 0) throw httpError(400, 'BAD_EPOCH', '代际号非法');
  if (epoch !== (doc?.wipeEpoch || 0)) conflict(doc, epoch);
}

// A push may already have read the old version when another phone wipes.
// The revision predicate must be part of the write, not just the earlier read.
async function updateRevision(col, old, next, epoch) {
  const match = { _id: old._id, updatedAt: old.updatedAt };
  if (old.wipeEpoch != null) match.wipeEpoch = old.wipeEpoch;
  const result = await col.where(match).update(next);
  if (result.updated === 1) return;
  conflict(await latest(col, old.userId), epoch);
}

async function insertRevision(col, next, epoch) {
  try {
    return await col.add(next); // playerData has a unique userId index
  } catch (err) {
    const doc = await latest(col, next.userId);
    if (doc) conflict(doc, epoch);
    throw err;
  }
}

async function requireWipePermission({ userId, unionId, platform }) {
  if (platform !== 'wx' || !userId.startsWith('wx:') || userId.length === 3)
    throw httpError(403, 'WX_REQUIRED', '请先登录微信');
  const url = 'https://rosa-env-d7grf78r5dbd37323.service.tcloudbase.com/game-analysis/api/client/v1/game-config';
  let config;
  try {
    const response = await fetch(url, {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        game_key: getGameKey(), platform: 'wechat',
        user_id: userId, open_id: userId.slice(3), union_id: unionId,
      }),
      signal: AbortSignal.timeout(5000), redirect: 'error',
    });
    if (response.ok) config = await response.json();
  } catch (_) { /* unavailable is never a grant */ }
  if (config?.ok !== true || !config.gm)
    throw httpError(503, 'GM_UNAVAILABLE', '无法确认权限');
  const { enabled, permissions } = config.gm;
  const id = config.identity;
  // Mirror GameManageClient.ApplyRemote's default full-access role.
  const allowed = permissions == null || (Array.isArray(permissions) &&
    (!permissions.length || permissions.some(p => typeof p === 'string' && (p === '*' || p.toLowerCase() === 'wipe'))));
  if (enabled !== true || !allowed || (id?.open_id && id.open_id !== userId.slice(3)) ||
      (id?.union_id && unionId && id.union_id !== unionId))
    throw httpError(403, 'GM_DENIED', '当前账号无清档权限');
}

async function handleWipe(req) {
  const principal = requireUser(req);
  await requireWipePermission(principal);
  const { userId, platform } = principal;
  const col = getCollection();
  const old = await latest(col, userId);
  const { verifyOnly, wipeId, wipeEpoch, payload } = req.body || {};
  if (verifyOnly === true) return { wipeEpoch: old?.wipeEpoch || 0 };
  if (typeof wipeId !== 'string' || !/^[a-f0-9]{32}$/.test(wipeId))
    throw httpError(400, 'BAD_WIPE_ID', '缺少清档请求号');
  if (old?.lastWipeId === wipeId && old.wipeEpoch === wipeEpoch + 1)
    return { wipeEpoch: old.wipeEpoch, updatedAt: old.lastWipeAt, replayed: true };
  checkEpoch(old, wipeEpoch);
  const raw = payload?.meta3D;
  if (typeof raw !== 'string' || Buffer.byteLength(raw) > getMaxBytes())
    throw httpError(400, 'BAD_PAYLOAD', '新存档无效');
  let fresh;
  try { fresh = JSON.parse(raw); } catch (_) { /* invalid */ }
  if (!fresh || typeof fresh !== 'object' || Array.isArray(fresh) || !Object.keys(fresh).length)
    throw httpError(400, 'BAD_PAYLOAD', '新存档无效');
  const now = Date.now();
  const updatedAt = Math.max(now, (old?.updatedAt || 0) + 1);
  const next = {
    userId, platform, schemaVersion: 1, wipeEpoch: wipeEpoch + 1, lastWipeId: wipeId,
    lastWipeAt: updatedAt, updatedAt, lastWriteAt: now, baseRemoteUpdatedAt: old?.updatedAt || 0,
    payloadKeys: ['meta3D'], payload: { meta3D: raw }, clientFingerprint: '',
  };
  if (old) {
    await maybeWriteSnapshot(old, next, true);
    next.payload = getDb().command.set(next.payload);
    await updateRevision(col, old, next, wipeEpoch);
  } else {
    await insertRevision(col, next, wipeEpoch);
  }
  return { updatedAt, wipeEpoch: next.wipeEpoch };
}

module.exports = { handlePull, handlePush, handleWipe };
