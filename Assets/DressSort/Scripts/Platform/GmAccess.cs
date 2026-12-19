using System;
using System.Threading.Tasks;
using Gp.PublishSdk;
using UnityEngine;

namespace DressSort
{
    /// <summary>One live account owns a remote grant. Never persist permission or infer it from a build flag.</summary>
    public static class GmAccess
    {
        static GameManageClient Manage => PublishSdk.Manage;
        static string approved = "";
        static int generation;
        static float nextCheck, expires;
        static Task<bool> checking;
        public static event Action Changed;

        public static bool Allowed => WxBridge.IsDevTools ||
            (Backend.Verified && approved == Backend.UserId && Time.realtimeSinceStartup < expires
                && Manage.GmAllowed && Manage.RemoteGmEnabled && Manage.LastSyncOk);
        public static bool Can(string permission) => Allowed &&
            (WxBridge.IsDevTools || Manage.HasPermission(permission));
        public static bool Levels => Can("level");
        public static bool Grants => Can("grant");
        public static bool Wipe => !DouyinBridge.IsDouyin && Can("wipe");
        public static string PlayerCode => Backend.Verified ? Manage.PlayerCode : "";

        public static void Reset()
        {
            generation++;
            approved = "";
            expires = 0;
            Manage.ClearRemote();
            Changed?.Invoke();
        }

        internal static void OnLogin(PublishSession session)
        {
            Reset();
            // SyncSession also schedules a refresh when a UnionID becomes available.
            PublishAuthClient.SyncSession(session, persist:false);
            if (Backend.Verified) _ = RefreshAsync();
        }

        public static void Tick()
        {
            if (approved.Length > 0 && !Allowed) Reset();
            if (Backend.Verified && Time.realtimeSinceStartup >= nextCheck) _ = RefreshAsync();
        }

        public static void Foreground()
        {
            if (Backend.Verified) _ = RefreshAsync();
            else if (WxBridge.IsMiniGame && !Application.isEditor)
                _ = Backend.RefreshIdentityAsync(false);
        }

        public static Task<bool> RefreshAsync()
        {
            if (!Backend.Verified) return Task.FromResult(false);
            if (checking != null && !checking.IsCompleted) return checking;
            checking = CheckAsync();
            return checking;
        }

        static async Task<bool> CheckAsync()
        {
            // The SDK coalesces concurrent requests. If the account changed while waiting,
            // discard that reply and issue a new request for the current identity.
            while (Backend.Verified)
            {
                int revision = generation;
                string user = Backend.UserId;
                bool ok;
                try { ok = await Manage.RefreshAsync(true); }
                catch (Exception) { ok = false; }
                if (revision != generation || user != Backend.UserId || !Backend.Verified)
                {
                    Manage.ClearRemote();
                    continue;
                }
                // The SDK may remember a UnionID for diagnostics. A global grant must also
                // have a live UnionID from this login, even if an old cache survived.
                if (ok && Manage.RemoteGmEnabled && string.IsNullOrEmpty(Backend.UnionId) &&
                    (Manage.RemoteMatchedBy == "unionid" || Manage.RemoteScope == "global"))
                    ok = false;
                if (!ok) Manage.ClearRemote();
                approved = ok && Manage.RemoteGmEnabled ? user : "";
                nextCheck = Time.realtimeSinceStartup + 30;
                expires = nextCheck + 15;
                Changed?.Invoke(); // Also catches changes from full to restricted access.
                return ok;
            }
            return false;
        }

        public static async Task<ClaimCodeResult> ClaimAsync()
        {
            if (!Backend.Verified) await Backend.RefreshIdentityAsync(false);
            if (!Backend.Verified) return new ClaimCodeResult { Error = DouyinBridge.HostDisplayName + "登录尚未完成" };
            var user = Backend.UserId;
            var result = await Manage.RequestClaimCodeAsync();
            if (user != Backend.UserId || !Backend.Verified)
                return new ClaimCodeResult { Error = "账号已切换，请重试" };
            return result;
        }
    }
}
