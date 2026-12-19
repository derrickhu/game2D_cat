using System;
using System.Threading.Tasks;
using Gp.PublishSdk;
using UnityEngine;

namespace DressSort
{
    public sealed partial class CloudSync
    {
        bool _wiping;
        string _owner;
        public static event Action WipedRemotely;
        public const string WipeDenied = "GM_DENIED";
        public static string Status => _it == null ? "本地存档" :
            _it._m.forceOverwrite ? "等待同步清档" :
            _it._auth != Authority.Confirmed ? "本地存档" :
            _it._m.dirty ? "待同步" : "已同步";
        public static string ResetStatus => It._m.forceOverwrite ? "本地已清档，等待云端同步" :
            It._m.wipeEpoch > 0 ? "清档已同步 · 第 " + It._m.wipeEpoch + " 次" : "本地存档已重置";

        public static Task<GmWipeResult> WipeSave(WardrobeService save, string owner) =>
            It.ResetAccount(save, owner);

        async Task<GmWipeResult> ResetAccount(WardrobeService save, string owner)
        {
            DressSortPublishBridge.EnsureInitialized();
            bool remote = WxBridge.IsMiniGame && !Application.isEditor;
            bool Permitted() => owner == Backend.UserId && GmAccess.Wipe &&
                (!remote || (Backend.Verified && _owner == owner));
            if (!Permitted()) return new GmWipeResult { Message = "请先确认清档权限" };
            if (_wiping || _syncing || _m.forceOverwrite ||
                (remote && (!_ready || !_initDone || _auth != Authority.Confirmed)))
                return new GmWipeResult { Message = "请等待云端同步后再试" };

            _wiping = true;
            _pushAt = -1;
            try
            {
                // The server resolves the signed account itself. Do not touch either slot on denial.
                if (remote)
                {
                    var check = await RequestWipe("{\"verifyOnly\":true}");
                    if (check?.ok != true || check.data == null || !Permitted())
                        return new GmWipeResult { Message = "云端未确认清档权限，存档未变动" };
                    if (check.data.wipeEpoch != _m.wipeEpoch)
                        return new GmWipeResult { Message = "存档已变化，请重进游戏" };
                }

                var epoch = _m.wipeEpoch;
                return await PublishSdk.Manage.ExecuteStandardWipeAsync(new GmWipeRequest {
                    SavePrimaryKey = WardrobeService.Key, SaveBackupKey = WardrobeService.Backup,
                    ExtraLocalKeys = new[] { CloudConfig.SyncMetaKey, CloudConfig.RankSentKey },
                    ResetMemoryAndInitFresh = () => {
                        ResetQueue();
                        _m = new SyncMeta {
                            wipeEpoch = epoch, forceOverwrite = remote,
                            wipeOwner = remote ? owner : "", wipeId = remote ? Guid.NewGuid().ToString("N") : ""
                        };
                        save.ResetFreshSave(); // Persists the pending operation together with the fresh save.
                    },
                    WipeRemoteAsync = async () => remote ? await SendWipe() : new GmRemoteWipeOutcome()
                });
            }
            finally { ResumeSync(); }
        }

        Task<CloudReply> RequestWipe(string json)
        {
            var task = new TaskCompletionSource<CloudReply>();
            StartCoroutine(Backend.Call(CloudConfig.WipePath, json, (_, reply, err) => task.TrySetResult(reply)));
            return task.Task;
        }

        async Task RetryWipe()
        {
            if (_wiping || _syncing || !_m.forceOverwrite || _m.wipeOwner != Backend.UserId) return;
            _wiping = true;
            try { await SendWipe(); }
            finally { ResumeSync(); }
        }

        async Task<GmRemoteWipeOutcome> SendWipe()
        {
            // Retries keep the original id so a lost acknowledgement cannot erase later progress.
            var result = new GmRemoteWipeOutcome { Available = true, Error = "等待同步" };
            var pending = _m;
            var raw = WardrobeService.RawLocal;
            if (string.IsNullOrEmpty(raw) || !Backend.Verified || pending.wipeOwner != Backend.UserId) return result;
            var sent = pending.updatedAt;
            var reply = pending.wipeDenied ? null : await RequestWipe(SerializePush(raw, sent, pending.wipeId));
            if (_m != pending || pending.wipeOwner != Backend.UserId) return result;
            if (HandleRemoteWipe(reply)) return result;
            if (pending.wipeDenied || reply?.code == WipeDenied || reply?.code == "WX_REQUIRED")
            {
                // Permission was withdrawn between preflight and commit. Never retry a
                // denied reset on a future grant. Restore only this user's current cloud save.
                _m.wipeDenied = true;
                WriteMeta();
                PlayerPrefs.Save();
                CloudReply pull = null;
                var done = new TaskCompletionSource<bool>();
                StartCoroutine(Backend.Call(CloudConfig.PullPath, "{}", (_, r, err) => {
                    pull = r;
                    done.TrySetResult(err == null);
                }));
                if (await done.Task && _m == pending && pending.wipeOwner == Backend.UserId && pull?.data != null)
                {
                    var current = pull.data;
                    if (current.exists)
                        ReplaceAfterWipe(current.wipeEpoch, current.updatedAt, current.payload?.Current);
                    else
                    {
                        _m.forceOverwrite = _m.wipeDenied = false;
                        _m.wipeOwner = _m.wipeId = "";
                        WriteMeta();
                        PlayerPrefs.Save();
                        Confirm();
                    }
                }
                result.Error = WipeDenied;
                return result;
            }
            var d = reply?.data;
            if (reply?.ok != true || d == null || d.wipeEpoch != pending.wipeEpoch + 1) return result;
            _m.wipeEpoch = d.wipeEpoch;
            _m.forceOverwrite = false;
            _m.wipeOwner = _m.wipeId = "";
            _m.baseRemote = d.updatedAt;
            _m.dirty = sent != _m.updatedAt || d.replayed;
            _m.updatedAt = Math.Max(d.updatedAt, _m.updatedAt) + (_m.dirty ? 1 : 0);
            WriteMeta();
            PlayerPrefs.Save();
            Confirm();
            result.Success = true;
            result.Error = "";
            return result;
        }

        void ResumeSync()
        {
            _wiping = false;
            if (_m.forceOverwrite) _retryAt = Time.realtimeSinceStartup + CloudConfig.RetryInterval;
            else if (_m.dirty) Schedule("after-wipe");
        }

        void ResetQueue()
        {
            _pending = _disabled = false;
            _fail = 0;
            _pushAt = _retryAt = -1;
        }

        bool HandleRemoteWipe(CloudReply reply)
        {
            var remote = reply?.data?.remote;
            if (reply?.code != "WIPED_BY_OTHER_CLIENT" || remote == null || remote.wipeEpoch <= _m.wipeEpoch)
                return false;
            ReplaceAfterWipe(remote.wipeEpoch, remote.updatedAt, remote.payload?.Current);
            return true;
        }

        void ReplaceAfterWipe(long epoch, long revision, string json)
        {
            if (!PublishJson.IsValidJsonObject(json)) { EnterCacheOnly("invalid-wipe"); return; }
            ResetQueue();
            LocalDualSlotStore.RemoveBoth(null, WardrobeService.Key, WardrobeService.Backup);
            PlayerPrefs.DeleteKey(CloudConfig.RankSentKey);
            _m = new SyncMeta { wipeEpoch = epoch, updatedAt = revision, baseRemote = revision };
            WardrobeService.WriteRaw(json);
            WriteMeta();
            PlayerPrefs.Save();
            Confirm();
            if (_booted) WipedRemotely?.Invoke();
        }
    }
}
