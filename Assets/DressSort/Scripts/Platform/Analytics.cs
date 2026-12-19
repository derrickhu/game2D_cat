using System;
using System.Collections.Generic;
using Gp.PublishSdk;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 《一裙又一裙》经分埋点薄门面：统一委托至 com.gp.publish-sdk 的 PublishSdk.Analytics
    /// （自动捕获微信 launch_scene / query / referrerInfo 归因触点、机型档位、网络类型、双域容灾与死信队列；编辑器不发）。
    /// </summary>
    public static class Analytics
    {
        static bool _ready;
        static bool _sessionStarted;
        static bool _hideHooked;
        static string _boundUserId = "";
        static int _levelId;
        static string _levelName = "";
        static float _levelAt;
        static bool _levelOpen;
        static float _lastEndAt = -10f;
        static long _lastHideMs;
        static Pump _pump;

        public static void Ensure()
        {
            if (_ready) return;
            _ready = true;
            DressSortPublishBridge.EnsureInitialized();
            if (Application.isEditor) return;

            var go = new GameObject("DressSortAnalytics");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _pump = go.AddComponent<Pump>();
            _hideHooked = WxBridge.OnHide(() => OnHide("app-hide"));
            WxBridge.OnShowLaunchOptions(OnShow);
        }

        /// <summary>登录协程结束时调用。有 userId 先绑定并补发 login，再打 session_start。</summary>
        public static void BindUser(string userId)
        {
            Ensure();
            if (Application.isEditor) return;

            if (!string.IsNullOrEmpty(userId) && !string.Equals(_boundUserId, userId, StringComparison.Ordinal))
            {
                _boundUserId = userId;
                PublishSdk.Analytics.SetUserId(userId, trackLogin: true, flushImmediately: true);
            }

            if (_sessionStarted) return;
            _sessionStarted = true;
            // 初始化时 SDK 已自动采集冷启动归因，登录回调不重复上报。
            PublishSdk.Analytics.TrackSessionStart("main", string.IsNullOrEmpty(_boundUserId) ? "anon" : "confirmed");
            _ = PublishSdk.Analytics.FlushAsync("session_start");
        }

        public static void OnHide(string reason)
        {
            if (!_ready || Application.isEditor) return;
            if (Time.realtimeSinceStartup - _lastEndAt < 1f)
            {
                Flush();
                return;
            }
            _lastEndAt = Time.realtimeSinceStartup;
            _lastHideMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_sessionStarted)
                PublishSdk.Analytics.TrackSessionEnd(string.IsNullOrEmpty(reason) ? "app-hide" : reason);
            Flush();
        }

        static void OnShow(string scene, string refAppId, Dictionary<string, string> query)
        {
            if (!_ready || Application.isEditor) return;
            GmAccess.Foreground();
            if (_lastHideMs <= 0) return;
            long bgMs = Math.Max(0L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _lastHideMs);
            _lastHideMs = 0;
            PublishLaunchOptions lo = null;
            if (!string.IsNullOrEmpty(scene) || !string.IsNullOrEmpty(refAppId) || (query != null && query.Count > 0))
            {
                lo = new PublishLaunchOptions
                {
                    Scene = scene ?? "",
                    ReferrerAppId = refAppId ?? "",
                    Query = query ?? new Dictionary<string, string>(),
                };
            }
            if (lo != null)
                PublishSdk.Analytics.CaptureLaunchAttribution(lo, isReengagement: true);
            PublishSdk.Analytics.TrackAppShow(bgMs);
            Flush();
        }

        public static void LevelStart(int levelId, string name)
        {
            Ensure();
            if (_levelOpen) LevelFail("quit_to_home", 0f);
            _levelOpen = true;
            _levelId = levelId;
            _levelName = name ?? "";
            _levelAt = Time.realtimeSinceStartup;
            if (Application.isEditor) return;
            PublishSdk.Analytics.TrackLevelStart(_levelId.ToString(), new Dictionary<string, object>
            {
                ["level_name"] = _levelName,
                ["mode"] = "stage",
            });
        }

        public static void LevelClear()
        {
            if (!_levelOpen) return;
            _levelOpen = false;
            if (Application.isEditor) return;
            long durationMs = Mathf.Max(0, Mathf.RoundToInt((Time.realtimeSinceStartup - _levelAt) * 1000f));
            PublishSdk.Analytics.TrackLevelClear(_levelId.ToString(), durationMs, new Dictionary<string, object>
            {
                ["level_name"] = _levelName,
                ["mode"] = "stage",
            });
        }

        public static void LevelFail(string reason, float progress)
        {
            if (!_levelOpen) return;
            _levelOpen = false;
            if (Application.isEditor) return;
            int pct = Mathf.Clamp(Mathf.RoundToInt(progress * 100f), 0, 100);
            long durationMs = Mathf.Max(0, Mathf.RoundToInt((Time.realtimeSinceStartup - _levelAt) * 1000f));
            PublishSdk.Analytics.TrackLevelFail(_levelId.ToString(), string.IsNullOrEmpty(reason) ? "fail" : reason, durationMs, new Dictionary<string, object>
            {
                ["level_name"] = _levelName,
                ["mode"] = "stage",
                ["progress_pct"] = pct,
            });
        }

        public static void AdRequest(string scene, string unit)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.TrackAdRequest(
                string.IsNullOrEmpty(scene) ? "unknown" : scene,
                "rewarded",
                unit ?? "",
                AdExtra());
        }

        public static void AdShow(string scene, string unit)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.TrackAdShow(
                string.IsNullOrEmpty(scene) ? "unknown" : scene,
                "rewarded",
                unit ?? "",
                AdExtra());
        }

        public static void AdClose(string scene, string unit, bool ended)
        {
            Ensure();
            if (Application.isEditor) return;
            var extra = AdExtra();
            extra["is_ended"] = ended;
            PublishSdk.Analytics.TrackAdClose(
                string.IsNullOrEmpty(scene) ? "unknown" : scene,
                ended,
                "rewarded",
                unit ?? "",
                extra);
        }

        public static void AdError(string scene, string unit, string msg)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.TrackAdError(
                string.IsNullOrEmpty(scene) ? "unknown" : scene,
                -1,
                string.IsNullOrEmpty(msg) ? "unknown" : msg,
                "rewarded",
                unit ?? "",
                AdExtra());
        }

        public static void CheckIn(int day)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("checkin_sign", new Dictionary<string, object> { ["day"] = day });
            Flush();
        }

        public static void WorkshopCraft(string itemId, string slot)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("workshop_craft", new Dictionary<string, object>
            {
                ["item_id"] = itemId ?? "",
                ["slot"] = slot ?? "",
            });
            Flush();
        }

        public static void DressUpEquip(string itemId, string slot)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("dressup_equip", new Dictionary<string, object>
            {
                ["item_id"] = itemId ?? "",
                ["slot"] = slot ?? "",
            });
        }

        public static void QuestClaim(int tier, int completed, int buttons)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("quest_claim", new Dictionary<string, object>
            {
                ["required_count"] = TaskCatalog.Required(tier),
                ["completed_count"] = completed,
                ["reward_type"] = "button",
                ["reward_count"] = buttons,
            });
            Flush();
        }

        public static void PackStart(int playNumber)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("pack_start", new Dictionary<string, object> { ["play_number"] = playNumber });
        }

        public static void PackBlocked(PackBoard board, string offer)
        {
            if (Application.isEditor || !board.IsDaily) return;
            Ensure();
            PublishSdk.Analytics.Track("pack_blocked", new Dictionary<string, object>
            {
                ["route"] = board.Route + 1,
                ["car_index"] = board.Car + 1,
                ["rule"] = board.Rule.ToString(),
                ["seats"] = board.SeatsFilled,
                ["steps_left"] = board.StepsLeft,
                ["offer"] = offer
            });
        }

        public static void PackCarClear(int carIndex, bool won)
        {
            Ensure();
            if (Application.isEditor) return;
            PublishSdk.Analytics.Track("pack_car_clear", new Dictionary<string, object>
            {
                ["car_index"] = carIndex,
                ["won"] = won,
            });
            if (won) Flush();
        }

        /// <summary>只记发起转发，不代表对方点进来。</summary>
        public static void ShareApp(string entry, string title, string imageUrl, string imageUrlId = null)
        {
            Ensure();
            if (Application.isEditor) return;
            var extra = new Dictionary<string, object>
            {
                ["entry_point"] = string.IsNullOrEmpty(entry) ? "wx_other" : entry,
                ["title"] = title ?? "",
                ["image_url"] = imageUrl ?? "",
                ["image_url_id"] = imageUrlId ?? "",
                ["query"] = "",
            };
            if (_levelOpen) extra["level_id"] = _levelId;
            PublishSdk.Analytics.TrackShare(string.IsNullOrEmpty(entry) ? "wx_other" : entry, extra);
            Flush();
        }

        public static void ShareTimeline(string title, string imageUrl)
        {
            Ensure();
            if (Application.isEditor) return;
            var extra = new Dictionary<string, object>
            {
                ["entry_point"] = "wx_timeline",
                ["title"] = title ?? "",
                ["image_url"] = imageUrl ?? "",
                ["query"] = "",
            };
            if (_levelOpen) extra["level_id"] = _levelId;
            PublishSdk.Analytics.Track("share_timeline", extra);
            Flush();
        }

        public static void Flush()
        {
            if (!_ready || Application.isEditor) return;
            _ = PublishSdk.Analytics.FlushAsync("manual");
        }

        static Dictionary<string, object> AdExtra()
        {
            var extra = new Dictionary<string, object>();
            if (_levelOpen) extra["level_id"] = _levelId;
            return extra;
        }

        sealed class Pump : MonoBehaviour
        {
            float _next;

            void Update()
            {
                if (Time.realtimeSinceStartup < _next) return;
                _next = Time.realtimeSinceStartup + 15f;
                if (PublishSdk.Analytics.PendingCount > 0) Flush();
            }

            void OnApplicationPause(bool paused)
            {
                if (paused && !_hideHooked) OnHide("app-hide");
            }

            void OnApplicationQuit()
            {
                OnHide("quit");
            }
        }
    }
}
