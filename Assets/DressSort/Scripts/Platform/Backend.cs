using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using UnityEngine;


namespace DressSort
{
    [Serializable]
    public sealed class RankRow
    {
        public int rank;
        public int cleared;
        public string displayName;
        public string avatarUrl;
        public bool isMe;
    }

    /// <summary>旧客户端只写 meta，服务端按字段合并。3D 档一旦建立就优先读取。</summary>
    [Serializable]
    public sealed class CloudPayload
    {
        public string meta;
        public string meta3D;
        public string Current => string.IsNullOrEmpty(meta3D) ? meta : meta3D;
    }

    // A separate write shape prevents JsonUtility emitting an empty "meta"
    // and erasing the live 2D client's save during the rollout.
    [Serializable]
    public sealed class WardrobePayload
    {
        public string meta3D;
    }

    [Serializable]
    public sealed class CloudRemote
    {
        public long wipeEpoch;
        public long updatedAt;
        public CloudPayload payload;
    }

    [Serializable]
    public sealed class PushBody
    {
        public string wipeId;
        public long wipeEpoch;
        public int schemaVersion;
        public long updatedAt;
        public long baseRemoteUpdatedAt;
        public string clientFingerprint;
        public WardrobePayload payload;
    }

    /// <summary>各接口的 data 字段并在一起：login 用 token，pull/push 用 exists/payload/updatedAt，409 带 remote，rank/list 用 list/mine，游戏圈用 postCount。</summary>
    [Serializable]
    public sealed class CloudData
    {
        public long wipeEpoch;
        public string unionId;
        public string token;
        public string userId;
        public string platform;
        public long expiresAt;
        public bool replayed;
        public bool exists;
        public long updatedAt;
        public CloudPayload payload;
        public CloudRemote remote;
        public RankRow[] list;
        public RankRow mine;
        public int postCount;
    }

    [Serializable]
    public sealed class CloudReply
    {
        public bool ok;
        public string code;
        public string error;
        public CloudData data;
    }

    /// <summary>
    /// 登录拿 JWT，之后每次请求带 Bearer；401 清 token 重登一次。
    /// 真机走宿主登录 的 code，编辑器等其它环境用本机匿名 ID。
    /// </summary>
    public static class Backend
    {
        [Serializable]
        sealed class LoginBody
        {
            public string platform;
            public string code;
            public string anonId;
        }

        [Serializable]
        sealed class StoredToken
        {
            public string unionId;
            public string token;
            public string userId;
            public string platform;
            public long expiresAt;
        }

        static StoredToken _tok;
        static bool loggingIn;
        static string lastLoginError;
        public static string UnionId => _tok?.unionId ?? "";
        public static bool Verified => _tok != null && _tok.expiresAt > NowMs() && _tok.platform == CloudConfig.Host
            && UserId.StartsWith(CloudConfig.Host + ":",StringComparison.Ordinal) && UserId.Length > 3;

        static void Bind(StoredToken token, string source)
        {
            DressSortPublishBridge.EnsureInitialized();
            _tok = token;
            var session = new PublishSession {
                gameKey = CloudConfig.GameKey, platform = token.platform, userId = UserId,
                openId = UserId.StartsWith(CloudConfig.Host + ":", StringComparison.Ordinal) ? UserId.Substring(3) : "",
                unionId = UnionId, unionReady = !string.IsNullOrEmpty(UnionId),
                token = token.token, expiresAt = token.expiresAt
            };
            PublishAuthClient.LogIdentity(source, session);
            GmAccess.OnLogin(session);
        }

        // Keep session_key with dresssort-api. All concurrent consumers share the same login.
        public static Task RefreshIdentityAsync(bool force)
        {
            var finished = new TaskCompletionSource<bool>();
            PublishCoroutineRunner.Run(EnsureToken(err => finished.TrySetResult(err == null), force));
            return finished.Task;
        }

        public static string UserId => _tok != null ? (_tok.userId ?? "") : "";

        static bool UseHost => WxBridge.IsMiniGame && !Application.isEditor;
        static string PlatformCode => UseHost ? CloudConfig.Host : "anon";

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>done(null) 表示拿到了有效 token，否则是失败原因。</summary>
        public static IEnumerator EnsureToken(Action<string> done, bool force = false)
        {
            if (loggingIn)
            {
                while (loggingIn) yield return null;
                done(lastLoginError);
                yield break;
            }
            if (!force && _tok != null && _tok.expiresAt - NowMs() > 60000L) { done(null); yield break; }
            // Resolve the current WeChat account once at cold start, even with a cached token.
            // Never enable remote tools using an account left over from an earlier player.
            if (!force && !UseHost)
            {
                var cached = LoadToken();
                if (cached != null && cached.expiresAt - NowMs() > 60000L)
                {
                    Bind(cached, "cache");
                    done(null);
                    yield break;
                }
            }
            loggingIn = true;
            lastLoginError = "login interrupted";
            try { yield return LoginOnce(err => lastLoginError = err); }
            finally { loggingIn = false; }
            if (lastLoginError != null) GmAccess.Reset();
            done(lastLoginError);
        }

        static IEnumerator LoginOnce(Action<string> done)
        {
            var body = new LoginBody { platform = PlatformCode };
            if (UseHost)
            {
                string code = null, fail = null;
                bool back = false;
                WxBridge.Login(c => { code = c; back = true; }, e => { fail = e; back = true; });
                float until = Time.realtimeSinceStartup + CloudConfig.RequestTimeoutSec;
                while (!back && Time.realtimeSinceStartup < until) yield return null;
                if (string.IsNullOrEmpty(code))
                {
                    done(CloudConfig.Host + ".login gave no code: " + (fail ?? "timeout"));
                    yield break;
                }
                body.code = code;
            }
            else body.anonId = AnonId();

            long status = 0;
            CloudReply reply = null;
            yield return Post(CloudConfig.LoginPath, JsonUtility.ToJson(body), null, (s, r) => { status = s; reply = r; });
            if (status != 200 || reply == null || !reply.ok || reply.data == null || string.IsNullOrEmpty(reply.data.token))
            {
                done(Describe(status, reply));
                yield break;
            }
            var current = new StoredToken
            {
                unionId = reply.data.unionId ?? "",
                token = reply.data.token,
                userId = reply.data.userId ?? "",
                platform = string.IsNullOrEmpty(reply.data.platform) ? body.platform : reply.data.platform,
                expiresAt = reply.data.expiresAt
            };
            if (current.platform != body.platform || !MatchesHost(current))
            {
                done("login identity mismatch");
                yield break;
            }
            Bind(current, "dresssort-api");
            PlayerPrefs.SetString(CloudConfig.TokenKey, JsonUtility.ToJson(current));
            PlayerPrefs.Save();
            done(null);
        }

        /// <summary>done(status, reply, err)：err 为 null 表示 200 且 ok。</summary>
        public static IEnumerator Call(string path, string json, Action<long, CloudReply, string> done)
        {
            string owner = UserId;
            string err = null;
            yield return EnsureToken(e => err = e);
            if (err != null) { done(0, null, err); yield break; }

            if (owner.Length > 0 && UserId != owner) { done(0, null, "account changed"); yield break; }
            owner = UserId;
            long status = 0;
            CloudReply reply = null;
            yield return Post(path, json, _tok.token, (s, r) => { status = s; reply = r; });
            if (owner != UserId) { done(0, null, "account changed"); yield break; }
            if (status == 401)
            {
                ClearToken();
                yield return EnsureToken(e => err = e);
                if (err != null) { done(401, reply, err); yield break; }
                if (owner != UserId) { done(0, null, "account changed"); yield break; }
                yield return Post(path, json, _tok.token, (s, r) => { status = s; reply = r; });
            }
            if (owner != UserId) { done(0, null, "account changed"); yield break; }
            bool ok = status == 200 && reply != null && reply.ok;
            done(status, reply, ok ? null : Describe(status, reply));
        }

        public static void ClearToken()
        {
            _tok = null;
            GmAccess.Reset();
            PublishAuthClient.ClearSession();
            PlayerPrefs.DeleteKey(CloudConfig.TokenKey);
        }

        static IEnumerator Post(string path, string json, string token, Action<long, CloudReply> done)
        {
            DressSortPublishBridge.EnsureInitialized();
            var headers = new Dictionary<string,string>();
            if (!string.IsNullOrEmpty(token)) headers["Authorization"] = "Bearer " + token;
            var request = PublishSdk.Http.PostPathAsync(path,json,headers,CloudConfig.RequestTimeoutSec * 1000);
            while (!request.IsCompleted) yield return null;
            if (request.IsFaulted || request.IsCanceled) { done(0, null); yield break; }
            var response = request.Result;
            CloudReply reply = null;
            if (!string.IsNullOrEmpty(response.RawText))
            {
                try { reply = JsonUtility.FromJson<CloudReply>(response.RawText); }
                catch (ArgumentException) { }
            }
            done(response.StatusCode, reply);
        }

        static StoredToken LoadToken()
        {
            string raw = PlayerPrefs.GetString(CloudConfig.TokenKey, "");
            if (string.IsNullOrEmpty(raw)) return null;
            StoredToken t;
            try { t = JsonUtility.FromJson<StoredToken>(raw); }
            catch (Exception) { return null; }
            if (t == null || string.IsNullOrEmpty(t.token)) return null;
            // 同一台设备换了宿主（编辑器 anon ↔ 真机 wx）时旧 token 带的是别的身份，丢掉重登。
            if (t.platform != PlatformCode || !MatchesHost(t)) return null;
            return t;
        }

        static bool MatchesHost(StoredToken t) =>
            !string.IsNullOrEmpty(t.userId) && t.userId.StartsWith(t.platform + ":", StringComparison.Ordinal)
            && t.userId.Length > t.platform.Length + 1;

        static string AnonId()
        {
            string id = PlayerPrefs.GetString(CloudConfig.AnonKey, "");
            if (!string.IsNullOrEmpty(id)) return id;
            id = "anon_" + NowMs().ToString("x") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            PlayerPrefs.SetString(CloudConfig.AnonKey, id);
            PlayerPrefs.Save();
            return id;
        }

        static string Describe(long status, CloudReply reply)
        {
            if (reply == null) return "HTTP " + status;
            return (reply.code ?? ("HTTP " + status)) + " " + (reply.error ?? "");
        }
    }
}
