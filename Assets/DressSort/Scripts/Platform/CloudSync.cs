using System;
using System.Collections;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 云存档同步
    /// 同账号、同清档代际先比较已通关数，进度相同再比较 updatedAt。
    /// 本地每次 Save 标脏，防抖上行；切后台、清档立即上行；
    /// 登录或拉云失败 / 超时进 cacheOnly，这时禁止上行，免得新档盖掉云端进度；
    /// 服务端 409 STALE_UPDATE 说明云端更新，改为下行覆盖。
    /// </summary>
    public sealed partial class CloudSync : MonoBehaviour
    {
        enum Authority { Unknown, Confirmed, CacheOnly }

        [Serializable]
        sealed class SyncMeta
        {
            public long updatedAt;
            public long baseRemote;
            public bool dirty;
            public long wipeEpoch;
            public bool forceOverwrite;
            public bool wipeDenied;
            public string wipeId;
            public string wipeOwner;
            public string owner;
        }

        /// <summary>进首页之后云端覆盖了本地存档才会发，内存里的衣柜要重读。</summary>
        public static event Action Imported;

        static CloudSync _it;

        Authority _auth = Authority.Unknown;
        SyncMeta _m;
        bool _booted;
        bool _initDone;
        bool _ready;
        bool _syncing;
        bool _pending;
        bool _disabled;
        bool _hideHooked;
        int _fail;
        float _pushAt = -1f;
        float _retryAt = -1f;

        static CloudSync It
        {
            get
            {
                if (_it != null) return _it;
                var go = new GameObject("CloudSync");
                DontDestroyOnLoad(go);
                _it = go.AddComponent<CloudSync>();
                _it.LoadMeta();
                return _it;
            }
        }

        public static void Startup(Action ready) => It.StartCoroutine(It.RunStartup(ready));

        // A cold or 2D device may already have a confirmed 3D save on another phone.
        // Resolve that before presenting a destructive choice or creating a starter.
        static bool NeedsLookup => WxBridge.IsMiniGame &&
            (string.IsNullOrEmpty(WardrobeService.RawLocal) || WardrobeService.IsLegacy2D(WardrobeService.RawLocal));

        public static bool NeedsReconnect => NeedsLookup && It._auth != Authority.Confirmed;

        public static void ConfirmWelcome(string expected, Action<bool> finished)
        {
            var sync = It;
            string fresh = WardrobeService.Prepare3DWelcome(expected);
            if (fresh == null || sync._syncing || sync._wiping || sync._m.forceOverwrite || NeedsReconnect)
            {
                finished(false);
                return;
            }
            sync.StartCoroutine(sync.CommitWelcome(expected, fresh, finished));
        }

        // Commit against the exact revision that was shown. If a second phone
        // got there first (or a successful reply was lost), adopt its 3D save.
        IEnumerator CommitWelcome(string expected, string fresh, Action<bool> finished)
        {
            _syncing = true;
            _pushAt = -1f;
            long revision = Math.Max(Backend.NowMs(), _m.baseRemote + 1);
            string accepted = fresh;
            if (_ready)
            {
                CloudReply reply = null;
                string err = null;
                yield return Backend.Call(CloudConfig.PushPath, SerializePush(fresh, revision),
                    (s, r, e) => { reply = r; err = e; });
                if (err != null)
                {
                    accepted = null;
                    if (HandleRemoteWipe(reply)) { _syncing = false; finished(false); yield break; }
                    var remote = reply?.code == "STALE_UPDATE" ? reply.data?.remote : null;
                    if (remote != null)
                    {
                        revision = remote.updatedAt;
                        string latest = remote.payload?.Current;
                        if (!string.IsNullOrEmpty(latest) && !WardrobeService.IsLegacy2D(latest))
                            accepted = latest;
                        else _m.baseRemote = revision;
                    }
                }
            }
            _syncing = false;
            if (accepted == null || WardrobeService.RawLocal != expected)
            {
                finished(false);
                yield break;
            }
            bool saved = false;
            try
            {
                WardrobeService.WriteRaw(accepted);
                if (WardrobeService.RawLocal == accepted)
                {
                    PlayerPrefs.DeleteKey(CloudConfig.RankSentKey);
                    _m.updatedAt = _m.baseRemote = revision;
                    _m.dirty = _pending = false;
                    WriteMeta();
                    PlayerPrefs.Save();
                    saved = true;
                }
            }
            catch (PlayerPrefsException) { Debug.LogWarning("3D wardrobe write failed"); }
            finished(saved);
        }

        /// <summary>WardrobeService.Save 调。只改内存和 PlayerPrefs 键值，落盘由调用方 PlayerPrefs.Save。</summary>
        public static void Touch()
        {
            var s = It;
            s._m.updatedAt = Math.Max(Backend.NowMs(), s._m.updatedAt + 1);
            s._m.dirty = true;
            s.WriteMeta();
            s.Schedule("dirty");
        }

        public static void FlushNow(string reason)
        {
            var s = It;
            if (!s._ready || s._auth == Authority.CacheOnly) return;
            s._pushAt = -1f;
            s.StartCoroutine(s.Push(reason, true));
        }

        IEnumerator RunStartup(Action ready)
        {
            HookHide();
            bool done = false;
            StartCoroutine(Initialize(() => done = true));
            float until = Time.realtimeSinceStartup + CloudConfig.StartupTimeout;
            bool resolveFirst = NeedsLookup;
            while (!done && (resolveFirst || Time.realtimeSinceStartup < until)) yield return null;
            if (!done) EnterCacheOnly("startup-timeout");
            _booted = true;
            ready();
        }

        IEnumerator Initialize(Action done)
        {
            string err = null;
            yield return Backend.EnsureToken(e => err = e);
            _ready = err == null && !string.IsNullOrEmpty(Backend.UserId);
            _owner = _ready ? Backend.UserId : "";
            Analytics.BindUser(_owner);
            if (!_ready)
            {
                Debug.LogWarning("[一裙又一裙] 登录失败，先用本地存档：" + err);
                EnterCacheOnly("login-failed");
            }
            else if (_m.forceOverwrite && _m.wipeOwner == Backend.UserId)
            {
                var recovery = RetryWipe();
                while (!recovery.IsCompleted) yield return null;
            }
            else yield return PullOnStartup();

            _initDone = true;
            done();
            if (_pending && _ready)
            {
                _pending = false;
                Schedule("pending-after-init");
            }
        }

        // Only compare durable level progress within one account and wipe epoch.
        // Balances, materials and energy are consumable and must never be merged by max.
        [Serializable] sealed class Progress { public int levelsCleared; }

        static int CompareProgress(string local, string remote)
        {
            int Cleared(string raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return 0;
                try { return Math.Max(0, JsonUtility.FromJson<Progress>(raw)?.levelsCleared ?? 0); }
                catch (ArgumentException) { return 0; }
            }
            return Cleared(local).CompareTo(Cleared(remote));
        }

        public static bool PreferCloud(string local, long localAt, string remote, long remoteAt)
        {
            if (string.IsNullOrWhiteSpace(remote)) return false;
            if (string.IsNullOrWhiteSpace(local) || local.Trim() == "{}") return true;
            bool local2D = WardrobeService.IsLegacy2D(local);
            if (local2D != WardrobeService.IsLegacy2D(remote)) return local2D;
            if (!local2D)
            {
                int progress = CompareProgress(local, remote);
                if (progress != 0) return progress < 0;
            }
            return remoteAt > localAt;
        }

        IEnumerator PullOnStartup()
        {
            long startLocalAt = _m.updatedAt;
            CloudReply reply = null;
            string err = null;
            yield return Backend.Call(CloudConfig.PullPath, "{}", (s, r, e) => { reply = r; err = e; });
            if (err != null)
            {
                Debug.LogWarning("[一裙又一裙] 启动拉云失败，先用本地存档：" + err);
                EnterCacheOnly("startup-pull-failed");
                yield break;
            }

            CloudData d = reply.data;
            string local = WardrobeService.RawLocal;
            bool hasLocal = !string.IsNullOrEmpty(local);
            string meta = d?.payload?.Current;
            long remoteAt = d != null ? d.updatedAt : 0L;
            bool changedAccount = !string.IsNullOrEmpty(_m.owner) && _m.owner != _owner;
            if (changedAccount || _m.forceOverwrite || (d != null && d.wipeEpoch > _m.wipeEpoch))
            {
                // Pending wipe belongs to another account. Never submit or adopt its local payload.
                if (d != null && !string.IsNullOrEmpty(meta)) ReplaceAfterWipe(d.wipeEpoch, remoteAt, meta);
                else EnterCacheOnly("account-changed");
                yield break;
            }
            // 云端没档或空档：保留本地并上行。不能按「云端权威」清本地，
            // 真机和开发者工具各有一份本地缓存，一边还没推上去就清另一边，两边永远对不上。
            if (d == null || !d.exists || string.IsNullOrEmpty(meta))
            {
                _m.baseRemote = remoteAt;
                Confirm();
                if (!hasLocal || WardrobeService.IsLegacy2D(local)) yield break;
                if (!_m.dirty) Touch();
                else Schedule("startup-no-remote");
                yield break;
            }

            // 按启动拉云前的快照时间戳判定，避免 startup-timeout 期间本地一次 Save()
            // 掩盖云端更新进度、导致几秒后 push 撞 409 STALE_UPDATE 才突然覆写。
            bool local2D = WardrobeService.IsLegacy2D(local);
            bool remote2D = WardrobeService.IsLegacy2D(meta);
            if (PreferCloud(local, startLocalAt, meta, remoteAt))
            {
                Import(remoteAt, meta, "startup");
                yield break;
            }

            // 本地确实比云端更新：把已知远端版本对齐到 baseRemote，避免首推无意义 409。
            if (local2D || remoteAt > _m.baseRemote)
            {
                _m.baseRemote = remoteAt;
                WriteMeta();
                PlayerPrefs.Save();
            }
            Confirm();
            if (!local2D && (remote2D || (remoteAt >= startLocalAt && CompareProgress(local, meta) > 0)))
            {
                _m.updatedAt = Math.Max(_m.updatedAt, remoteAt);
                Touch();
                PlayerPrefs.Save();
                yield break;
            }
            if (_m.updatedAt > remoteAt && !_m.dirty) Touch();
            else if (_m.dirty) Schedule("startup-local-newer");
        }

        void Schedule(string reason)
        {
            if (_wiping || _m.forceOverwrite) return;
            if (_auth == Authority.CacheOnly || !_initDone)
            {
                _pending = true;
                return;
            }
            if (!_ready || _disabled) return;
            float delay = _fail > 0
                ? Mathf.Min(CloudConfig.BaseDelay * Mathf.Pow(2f, _fail - 1), CloudConfig.MaxBackoff)
                : CloudConfig.Debounce;
            _pushAt = Time.realtimeSinceStartup + delay;
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (_wiping) return;
            if (_m.forceOverwrite)
            {
                if (_ready && _initDone && now >= _retryAt && _m.wipeOwner == Backend.UserId)
                    _ = RetryWipe();
                return;
            }
            if (_pushAt > 0f && now >= _pushAt)
            {
                _pushAt = -1f;
                StartCoroutine(Push("debounce", false));
            }
            if (_disabled && _retryAt > 0f && now >= _retryAt)
            {
                _retryAt = now + CloudConfig.RetryInterval;
                if (!_syncing && _m.dirty) StartCoroutine(Push("retry-interval", true));
            }
        }

        string SerializePush(string raw, long sent, string wipeId = null)
        {
            return JsonUtility.ToJson(new PushBody
            {
                wipeEpoch = _m.wipeEpoch,
                wipeId = wipeId,
                schemaVersion = CloudConfig.SchemaVersion,
                updatedAt = sent,
                baseRemoteUpdatedAt = _m.baseRemote,
                clientFingerprint = Fingerprint(),
                payload = new WardrobePayload { meta3D = raw }
            });
        }

        IEnumerator Push(string reason, bool force)
        {
            if (Backend.UserId != _owner || _wiping || _m.forceOverwrite || !_ready || (!force && _disabled)) yield break;
            if (_auth == Authority.CacheOnly || _syncing)
            {
                _pending = true;
                yield break;
            }
            if (!_m.dirty) yield break;
            string raw = WardrobeService.RawLocal;
            if (string.IsNullOrEmpty(raw) || WardrobeService.IsLegacy2D(raw)) yield break;

            _syncing = true;
            long sent = _m.updatedAt;
            CloudReply reply = null;
            string err = null;
            yield return Backend.Call(CloudConfig.PushPath, SerializePush(raw, sent), (s, r, e) => { reply = r; err = e; });

            if (err == null)
            {
                _m.baseRemote = reply.data != null && reply.data.updatedAt > 0L ? reply.data.updatedAt : sent;
                // 上行途中又存过档就还是脏的，等下一轮。
                if (_m.updatedAt == sent) _m.dirty = false;
                WriteMeta();
                PlayerPrefs.Save();
                Confirm();
                _fail = 0;
                _disabled = false;
                _retryAt = -1f;
            }
            else if (HandleRemoteWipe(reply)) { _syncing = false; yield break; }
            else if (reply != null && reply.code == "STALE_UPDATE" && reply.data != null && reply.data.remote != null)
            {
                CloudRemote remote = reply.data.remote;
                string meta = remote.payload?.Current;
                _fail = 0;
                _disabled = false;
                if (string.IsNullOrEmpty(meta))
                    Debug.LogWarning("[一裙又一裙] 云端更新但内容是空的，保留本地");
                else if (WardrobeService.IsLegacy2D(meta) ||
                    CompareProgress(WardrobeService.RawLocal, meta) > 0)
                {
                    // A delayed 409 can also arrive after the player has cleared another level.
                    // Rebase the current 3D save on the newer revision in the same epoch.
                    _m.baseRemote = remote.updatedAt;
                    _m.updatedAt = Math.Max(_m.updatedAt, remote.updatedAt);
                    Touch();
                    PlayerPrefs.Save();
                }
                else
                {
                    Debug.LogWarning("[一裙又一裙] 云端更新，覆盖本地存档");
                    Import(remote.updatedAt > 0L ? remote.updatedAt : Backend.NowMs(), meta, "stale-update");
                }
            }
            else
            {
                _fail++;
                if (_fail <= 3) Debug.LogWarning($"[一裙又一裙] 存档上行失败 ({_fail}/{CloudConfig.MaxFail}) {reason}: {err}");
                if (_fail >= CloudConfig.MaxFail)
                {
                    _disabled = true;
                    _retryAt = Time.realtimeSinceStartup + CloudConfig.RetryInterval;
                }
                else if (_m.dirty) Schedule("retry-after-fail");
            }

            _syncing = false;
            if (_pending && !_disabled)
            {
                _pending = false;
                Schedule("pending-resume");
            }
        }

        void Import(long remoteAt, string meta, string reason)
        {
            WardrobeService.WriteRaw(meta);
            _m.updatedAt = remoteAt;
            _m.baseRemote = remoteAt;
            _m.dirty = false;
            WriteMeta();
            PlayerPrefs.Save();
            Confirm();
            Debug.Log("[一裙又一裙] 已从云端恢复存档 " + reason);
            if (_booted && Imported != null) Imported();
        }

        void Confirm()
        {
            _auth = Authority.Confirmed;
            if (_m.owner == _owner) return;
            _m.owner = _owner;
            WriteMeta();
            PlayerPrefs.Save();
        }

        void EnterCacheOnly(string reason)
        {
            if (_auth == Authority.CacheOnly) return;
            _auth = Authority.CacheOnly;
            Debug.LogWarning("[一裙又一裙] 只读本地，暂停上行 " + reason);
        }

        void HookHide()
        {
            if (_hideHooked) return;
            _hideHooked = WxBridge.OnHide(() => FlushNow("hide"));
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && !_hideHooked) FlushNow("pause");
        }

        void LoadMeta()
        {
            string raw = PlayerPrefs.GetString(CloudConfig.SyncMetaKey, "");
            _m = null;
            if (!string.IsNullOrEmpty(raw))
            {
                try { _m = JsonUtility.FromJson<SyncMeta>(raw); }
                catch (Exception) { _m = null; }
            }
            if (_m == null) _m = new SyncMeta();
        }

        void WriteMeta() => PlayerPrefs.SetString(CloudConfig.SyncMetaKey, JsonUtility.ToJson(_m));

        static string Fingerprint()
        {
            string s = SystemInfo.deviceModel + "|" + SystemInfo.operatingSystem;
            return s.Length > 160 ? s.Substring(0, 160) : s;
        }
    }
}
