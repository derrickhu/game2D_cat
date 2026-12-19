#if !UNITY_EDITOR && DOUYIN_MINIGAME
#define DRESS_DY_JSLIB
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 抖音小游戏宿主桥接（对接 Assets/Plugins/DouyinBridge.jslib）：
    /// - 宿主探测严格先判 tt 再判 wx；
    /// - 侧边栏 3 字段强合规（scene === '021036' && launch_from === 'homepage' && location === 'sidebar_card'）与 onShow 实时刷新；
    /// - 添加桌面全端支持（Android + iOS）含 21500 手势兜底；
    /// - 原生录屏（getGameRecorderManager）与拍抖音分享（>=3s 玩家点击触发）；
    /// - 流式 BGM（tt.createInnerAudioContext）与激励视频（禁 multiton、严格 isEnded === true）。
    /// </summary>
    public sealed class DouyinBridge : MonoBehaviour
    {
        [Serializable]
        sealed class JsMsg
        {
            public string type;
            public int ok;
            public string data;
        }

        [Serializable]
        sealed class LaunchDto
        {
            public string scene;
            public string referrerAppId;
            public string queryJson;
        }

        [Serializable]
        sealed class ProfileDto
        {
            public string nickName;
            public string avatarUrl;
        }

#if DRESS_DY_JSLIB
        [DllImport("__Internal")] static extern void Douyin_Init();
        [DllImport("__Internal")] static extern int Douyin_MusicPlaying();
        [DllImport("__Internal")] static extern void Douyin_Vibrate(int level);
        [DllImport("__Internal")] static extern void Douyin_Exit();
        [DllImport("__Internal")] static extern int Douyin_GetHost();
        [DllImport("__Internal")] static extern int Douyin_IsDevtools();
        [DllImport("__Internal")] static extern int Douyin_IsLaunchedFromSidebar();
        [DllImport("__Internal")] static extern int Douyin_GetLaunchInfo(byte[] outBuf, int bufLen);
        [DllImport("__Internal")] static extern int Douyin_GetSafeArea(byte[] outBuf, int bufLen);
        [DllImport("__Internal")] static extern void Douyin_CheckSidebar();
        [DllImport("__Internal")] static extern void Douyin_NavigateSidebar();
        [DllImport("__Internal")] static extern void Douyin_CheckShortcut();
        [DllImport("__Internal")] static extern void Douyin_ArmAddShortcut();
        [DllImport("__Internal")] static extern void Douyin_DisarmAddShortcut();
        [DllImport("__Internal")] static extern void Douyin_AddShortcut();
        [DllImport("__Internal")] static extern void Douyin_Login();
        [DllImport("__Internal")] static extern void Douyin_ShowRewardedAd(string unitId);
        [DllImport("__Internal")] static extern void Douyin_SubmitRank(int cleared);
        [DllImport("__Internal")] static extern int Douyin_ShowRank();
        [DllImport("__Internal")] static extern void Douyin_InstallShare(string title, string query);
        [DllImport("__Internal")] static extern void Douyin_ShareAppMessage(string title, string query);
        [DllImport("__Internal")] static extern void Douyin_SetClipboard(string text);
        [DllImport("__Internal")] static extern void Douyin_NavigateMiniProgram(string appId, string path);
        [DllImport("__Internal")] static extern void Douyin_ArmUserProfile();
        [DllImport("__Internal")] static extern void Douyin_DisarmUserProfile();
        [DllImport("__Internal")] static extern void Douyin_RequestUserProfile();
        [DllImport("__Internal")] static extern void Douyin_AskOpenSetting(string content);
        [DllImport("__Internal")] static extern void Douyin_MusicWarm(string name, string url);
        [DllImport("__Internal")] static extern void Douyin_MusicPlay(string name, string url, float vol);
        [DllImport("__Internal")] static extern void Douyin_MusicStop();
        [DllImport("__Internal")] static extern void Douyin_MusicSetVolume(float vol);
        [DllImport("__Internal")] static extern void Douyin_MusicSetDuck(int duck);
        [DllImport("__Internal")] static extern void Douyin_RecorderStart(int durationSec);
        [DllImport("__Internal")] static extern void Douyin_RecorderClip(int beforeSec, int afterSec);
        [DllImport("__Internal")] static extern void Douyin_RecorderStop();
        [DllImport("__Internal")] static extern void Douyin_RecorderShare(string title, string topicsCsv);
#endif

        static DouyinBridge _inst;
        static int _host = -1;
        static bool _simSidebarFromCard;
        static bool _simShortcutAdded;
        static bool _simHasVideo;

        static Action<bool, string> _navCb;
        static Action<bool, string> _shortcutCb;
        static Action<string, string> _loginOk;
        static Action<string> _loginFail;
        static Action _adShown;
        static Action<bool> _adClosed;
        static Action<string> _adError;
        static bool _adBusy;
        static Action _shareOk;
        static Action _shareNo;
        static Action<bool, string> _navMpCb;
        static Action<string, string, string> _profileCb;
        static Action<bool> _settingCb;
        static Action<bool, string> _videoShareCb;

        public static bool ForceSimulateDouyin { get; private set; }
        public static bool SidebarSupported { get; private set; }
        public static int SidebarVisitDay { get; private set; }
        public static bool LaunchedFromSidebar
        {
            get => fromSidebar;
            private set
            {
                fromSidebar = value;
                SidebarVisitDay = value ? WardrobeService.TaskDay : 0;
            }
        }
        static bool fromSidebar;
        public static bool ShortcutAdded { get; private set; }
        public static bool IsRecording { get; private set; }
        public static bool HasRecordedVideo { get; private set; }
        public static int RecordedDurationMs { get; private set; }

        public static string LaunchScene { get; private set; } = "";
        public static string LaunchReferrerAppId { get; private set; } = "";
        public static readonly Dictionary<string, string> LaunchQuery = new Dictionary<string, string>(StringComparer.Ordinal);

        public static event Action StateChanged;
        public static event Action AppHidden;
        public static event Action AppShown;

        public static string HostDisplayName => IsDouyin ? "抖音" : "微信";

        public static bool IsDouyin
        {
            get
            {
                if (ForceSimulateDouyin) return true;
#if DOUYIN_MINIGAME
                if (!Application.isEditor) return true;
#endif
                if (_host < 0)
                {
#if DRESS_DY_JSLIB
                    try { _host = Douyin_GetHost(); }
                    catch (Exception) { _host = 0; }
#else
                    _host = 0;
#endif
                }
                return _host == 1;
            }
        }

        public static bool IsWeChat
        {
            get
            {
                if (ForceSimulateDouyin) return false;
#if DOUYIN_MINIGAME
                if (!Application.isEditor) return false;
#endif
                if (_host < 0)
                {
#if DRESS_DY_JSLIB
                    try { _host = Douyin_GetHost(); }
                    catch (Exception) { _host = 0; }
#else
                    _host = 0;
#endif
                }
                return _host == 2;
            }
        }

        public static bool IsDevtools
        {
            get
            {
                if (ForceSimulateDouyin && Application.isEditor) return true;
                if (!IsDouyin) return false;
#if DRESS_DY_JSLIB
                try { return Douyin_IsDevtools() == 1; }
                catch (Exception) { return false; }
#else
                return false;
#endif
            }
        }

        public static void SetSimulate(bool on)
        {
            if (!Application.isEditor) return;
            ForceSimulateDouyin = on;
            if (on)
            {
                SidebarSupported = true;
                LaunchedFromSidebar = _simSidebarFromCard;
                ShortcutAdded = _simShortcutAdded;
                HasRecordedVideo = _simHasVideo;
            }
            else
            {
                _simSidebarFromCard = false;
                _simShortcutAdded = false;
                _simHasVideo = false;
                SidebarSupported = false;
                LaunchedFromSidebar = false;
                ShortcutAdded = false;
                HasRecordedVideo = false;
            }
            StateChanged?.Invoke();
        }

        public static void Vibrate(int level)
        {
#if DRESS_DY_JSLIB
            Douyin_Vibrate(level);
#endif
        }

        public static void Exit()
        {
#if DRESS_DY_JSLIB
            Douyin_Exit();
#endif
        }

        public static void Init()
        {
            if (_inst != null) return;
            var go = new GameObject("DouyinBridge");
            DontDestroyOnLoad(go);
            _inst = go.AddComponent<DouyinBridge>();
#if DRESS_DY_JSLIB
            try
            {
                Douyin_Init();
                _host = Douyin_GetHost();
                if (_host == 1 || IsDouyin)
                {
                    LaunchedFromSidebar = Douyin_IsLaunchedFromSidebar() == 1;
                    RefreshLaunchInfo();
                    // 严格遵循抖音侧边栏规范：展示前由 tt.checkScene({ scene: 'sidebar' }) 确认宿主支持
                    SidebarSupported = false;
                    Douyin_CheckSidebar();
                    Douyin_CheckShortcut();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Douyin] Init failed: " + e.Message);
            }
#endif
        }

        public static void RefreshLaunchInfo()
        {
#if DRESS_DY_JSLIB
            if (!IsDouyin || Application.isEditor) return;
            try
            {
                var buf = new byte[1024];
                if (Douyin_GetLaunchInfo(buf, buf.Length) != 1) return;
                int len = Array.IndexOf(buf, (byte)0);
                if (len <= 0) return;
                string raw = System.Text.Encoding.UTF8.GetString(buf, 0, len);
                var dto = JsonUtility.FromJson<LaunchDto>(raw);
                if (dto == null) return;
                if (!string.IsNullOrEmpty(dto.scene)) LaunchScene = dto.scene;
                if (!string.IsNullOrEmpty(dto.referrerAppId)) LaunchReferrerAppId = dto.referrerAppId;
                ParseFlatQuery(dto.queryJson);
            }
            catch (Exception) { }
#endif
        }

        static void ParseFlatQuery(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Length < 4) return;
            int i = 0;
            while (i < json.Length)
            {
                int k0 = json.IndexOf('"', i);
                if (k0 < 0) break;
                int k1 = json.IndexOf('"', k0 + 1);
                if (k1 < 0) break;
                int colon = json.IndexOf(':', k1 + 1);
                if (colon < 0) break;
                int v0 = json.IndexOf('"', colon + 1);
                if (v0 < 0) break;
                int v1 = json.IndexOf('"', v0 + 1);
                if (v1 < 0) break;
                string k = json.Substring(k0 + 1, k1 - k0 - 1);
                string v = json.Substring(v0 + 1, v1 - v0 - 1);
                if (!string.IsNullOrEmpty(k) && !string.IsNullOrEmpty(v))
                    LaunchQuery[k] = v;
                i = v1 + 1;
            }
        }

        public static bool TryGetSafeAreaFracs(out float topFrac, out float bottomFrac, out float capsuleBottomFrac)
        {
            topFrac = bottomFrac = capsuleBottomFrac = -1f;
            if (!IsDouyin || Application.isEditor) return false;
#if DRESS_DY_JSLIB
            try
            {
                var buf = new byte[160];
                if (Douyin_GetSafeArea(buf, buf.Length) != 1) return false;
                int len = Array.IndexOf(buf, (byte)0);
                if (len <= 0) return false;
                string s = System.Text.Encoding.UTF8.GetString(buf, 0, len);
                string[] p = s.Split(',');
                if (p.Length < 5) return false;
                float sh = ParseF(p[1]);
                float safeTop = ParseF(p[2]);
                float safeBottom = ParseF(p[3]);
                float menuBottom = ParseF(p[4]);
                float dpr = p.Length >= 6 ? Mathf.Max(1f, ParseF(p[5])) : 1f;
                if (sh < 1f) return false;
                topFrac = Mathf.Clamp01(safeTop / sh);
                bottomFrac = Mathf.Clamp01(safeBottom / sh);
                if (menuBottom > 0f)
                {
                    // 胶囊底边像素 + 8px 余量换算成屏幕高度比例
                    float pxH = sh * dpr;
                    capsuleBottomFrac = Mathf.Clamp01((menuBottom * dpr + 8f) / Mathf.Max(1f, pxH));
                }
                return true;
            }
            catch (Exception) { return false; }
#else
            return false;
#endif
        }

        static float ParseF(string v) =>
            float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ? r : 0f;

        public static void NavigateToSidebar(Action<bool, string> done = null)
        {
            Init();
            if (ForceSimulateDouyin && Application.isEditor)
            {
                _simSidebarFromCard = true;
                LaunchedFromSidebar = true;
                StateChanged?.Invoke();
                done?.Invoke(true, "sim");
                return;
            }
#if DRESS_DY_JSLIB
            _navCb = done;
            try { Douyin_NavigateSidebar(); }
            catch (Exception e) { _navCb = null; done?.Invoke(false, e.Message); }
#else
            done?.Invoke(false, "not_douyin");
#endif
        }

        public static void CheckShortcut()
        {
            if (!IsDouyin || Application.isEditor) return;
            Init();
#if DRESS_DY_JSLIB
            try { Douyin_CheckShortcut(); }
            catch (Exception) { }
#endif
        }

        public static void BindAddShortcutGesture(RectTransform btn, Action<bool, string> done)
        {
            if (btn == null) return;
            GameObject target = btn.gameObject;
            var hit = btn.GetComponentInChildren<Graphic>();
            if (hit != null && hit.raycastTarget) target = hit.gameObject;
            var arm = target.GetComponent<ShortcutTouchArm>() ?? target.AddComponent<ShortcutTouchArm>();
            arm.Callback = done;
            arm.enabled = done != null;
        }

        public static void AddShortcut(Action<bool, string> done = null)
        {
            Init();
            if (ForceSimulateDouyin && Application.isEditor)
            {
                _simShortcutAdded = true;
                ShortcutAdded = true;
                StateChanged?.Invoke();
                done?.Invoke(true, "sim");
                return;
            }
#if DRESS_DY_JSLIB
            _shortcutCb = done;
            try { Douyin_AddShortcut(); }
            catch (Exception e) { _shortcutCb = null; done?.Invoke(false, e.Message); }
#else
            done?.Invoke(false, "not_douyin");
#endif
        }

        static void ArmAddShortcut(Action<bool, string> done)
        {
            if (!IsDouyin || Application.isEditor) return;
            Init();
            _shortcutCb = done;
#if DRESS_DY_JSLIB
            try { Douyin_ArmAddShortcut(); }
            catch (Exception) { }
#endif
        }

        static void DisarmAddShortcut()
        {
#if DRESS_DY_JSLIB
            if (!Application.isEditor)
            {
                try { Douyin_DisarmAddShortcut(); }
                catch (Exception) { }
            }
#endif
        }

        sealed class ShortcutTouchArm : MonoBehaviour, IPointerDownHandler, IPointerExitHandler, IBeginDragHandler
        {
            public Action<bool, string> Callback;
            public void OnPointerDown(PointerEventData eventData) => ArmAddShortcut(Callback);
            public void OnPointerExit(PointerEventData eventData) => DisarmAddShortcut();
            public void OnBeginDrag(PointerEventData eventData) => DisarmAddShortcut();
        }

        public static void Login(Action<string, string> ok, Action<string> fail)
        {
            Init();
#if DRESS_DY_JSLIB
            _loginOk = ok;
            _loginFail = fail;
            try { Douyin_Login(); }
            catch (Exception e)
            {
                _loginOk = null;
                _loginFail = null;
                fail?.Invoke(e.Message);
            }
#else
            fail?.Invoke("not_douyin");
#endif
        }

        public static void ShowRewardedAd(string unitId, Action onShown, Action<bool> onClosed, Action<string> onError)
        {
            Init();
            if (_adBusy)
            {
                onError?.Invoke("ad_busy");
                return;
            }
#if DRESS_DY_JSLIB
            _adBusy = true;
            _adShown = onShown;
            _adClosed = onClosed;
            _adError = onError;
            try { Douyin_ShowRewardedAd(unitId ?? ""); }
            catch (Exception e)
            {
                _adBusy = false;
                _adShown = null;
                _adClosed = null;
                _adError = null;
                onError?.Invoke(e.Message);
            }
#else
            onError?.Invoke("not_douyin");
#endif
        }

        public static void SubmitRank(int cleared)
        {
#if DRESS_DY_JSLIB
            if (cleared > 0 && !IsDevtools) Douyin_SubmitRank(cleared);
#endif
        }

        public static bool ShowRank()
        {
#if DRESS_DY_JSLIB
            return Douyin_ShowRank() == 1;
#else
            return false;
#endif
        }

        public static void InstallShare(string title, string query = "")
        {
            if (!IsDouyin || Application.isEditor) return;
            Init();
#if DRESS_DY_JSLIB
            try { Douyin_InstallShare(title ?? "一裙又一裙", query ?? ""); }
            catch (Exception) { }
#endif
        }

        public static void ShareAppMessage(string title, string query, Action onOk, Action onNo)
        {
            Init();
            if (Application.isEditor)
            {
                onOk?.Invoke();
                return;
            }
#if DRESS_DY_JSLIB
            _shareOk = onOk;
            _shareNo = onNo;
            try { Douyin_ShareAppMessage(title ?? "一裙又一裙", query ?? ""); }
            catch (Exception)
            {
                _shareOk = null;
                _shareNo = null;
                onNo?.Invoke();
            }
#else
            onOk?.Invoke();
#endif
        }

        public static void CancelShare()
        {
            _shareOk = null;
            _shareNo = null;
        }

        public static void CopyText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
#if DRESS_DY_JSLIB
            if (!Application.isEditor && IsDouyin)
            {
                try { Douyin_SetClipboard(text); return; }
                catch (Exception) { }
            }
#endif
            GUIUtility.systemCopyBuffer = text;
        }

        public static void NavigateToMiniProgram(string appId, string path, Action<bool, string> done = null)
        {
            if (string.IsNullOrEmpty(appId))
            {
                done?.Invoke(false, "empty_appid");
                return;
            }
            Init();
#if DRESS_DY_JSLIB
            if (!Application.isEditor && IsDouyin)
            {
                _navMpCb = done;
                try { Douyin_NavigateMiniProgram(appId, path ?? ""); return; }
                catch (Exception e) { _navMpCb = null; done?.Invoke(false, e.Message); return; }
            }
#endif
            done?.Invoke(false, "editor_preview");
        }

        public static void BindUserProfileGesture(RectTransform btn, Action<string, string, string> got)
        {
            if (btn == null || !IsDouyin) return;
            GameObject target = btn.gameObject;
            var hit = btn.GetComponentInChildren<Graphic>();
            if (hit != null && hit.raycastTarget) target = hit.gameObject;
            var arm = target.GetComponent<ProfileTouchArm>() ?? target.AddComponent<ProfileTouchArm>();
            arm.Callback = got;
        }

        public static void RequestUserProfile(Action<string, string, string> got)
        {
            Init();
            if (Application.isEditor)
            {
                got?.Invoke("搭配师" + UnityEngine.Random.Range(10, 99), "", null);
                return;
            }
#if DRESS_DY_JSLIB
            _profileCb = got;
            try { Douyin_RequestUserProfile(); }
            catch (Exception e) { _profileCb = null; got?.Invoke(null, null, e.Message); }
#else
            got?.Invoke(null, null, "not_douyin");
#endif
        }

        static void ArmUserProfile(Action<string, string, string> got)
        {
            if (!IsDouyin || Application.isEditor) return;
            Init();
            _profileCb = got;
#if DRESS_DY_JSLIB
            try { Douyin_ArmUserProfile(); }
            catch (Exception) { }
#endif
        }

        static void DisarmUserProfile()
        {
#if DRESS_DY_JSLIB
            if (!Application.isEditor)
            {
                try { Douyin_DisarmUserProfile(); }
                catch (Exception) { }
            }
#endif
        }

        sealed class ProfileTouchArm : MonoBehaviour, IPointerDownHandler, IPointerExitHandler, IBeginDragHandler
        {
            public Action<string, string, string> Callback;
            public void OnPointerDown(PointerEventData eventData) => ArmUserProfile(Callback);
            public void OnPointerExit(PointerEventData eventData) => DisarmUserProfile();
            public void OnBeginDrag(PointerEventData eventData) => DisarmUserProfile();
        }

        public static void AskOpenSetting(string content, Action<bool> done)
        {
            Init();
            if (Application.isEditor)
            {
                done?.Invoke(false);
                return;
            }
#if DRESS_DY_JSLIB
            _settingCb = done;
            try { Douyin_AskOpenSetting(content ?? ""); }
            catch (Exception) { _settingCb = null; done?.Invoke(false); }
#else
            done?.Invoke(false);
#endif
        }

        // ---- 流式 BGM（tt.createInnerAudioContext） ----

        public static bool MusicPlaying
        {
            get
            {
#if DRESS_DY_JSLIB
                return Douyin_MusicPlaying() == 1;
#else
                return false;
#endif
            }
        }

        public static void MusicWarm(string name, string url)
        {
            if (!IsDouyin || Application.isEditor || string.IsNullOrEmpty(url)) return;
            Init();
#if DRESS_DY_JSLIB
            try { Douyin_MusicWarm(name ?? "", url); }
            catch (Exception) { }
#endif
        }

        public static void MusicPlay(string name, string url, float vol)
        {
            if (!IsDouyin || Application.isEditor || string.IsNullOrEmpty(url)) return;
            Init();
#if DRESS_DY_JSLIB
            try { Douyin_MusicPlay(name ?? "", url, Mathf.Clamp01(vol)); }
            catch (Exception) { }
#endif
        }

        public static void MusicStop()
        {
            if (!IsDouyin || Application.isEditor) return;
#if DRESS_DY_JSLIB
            try { Douyin_MusicStop(); }
            catch (Exception) { }
#endif
        }

        public static void MusicSetVolume(float vol)
        {
            if (!IsDouyin || Application.isEditor) return;
#if DRESS_DY_JSLIB
            try { Douyin_MusicSetVolume(Mathf.Clamp01(vol)); }
            catch (Exception) { }
#endif
        }

        public static void MusicSetDuck(bool duck)
        {
            if (!IsDouyin || Application.isEditor) return;
#if DRESS_DY_JSLIB
            try { Douyin_MusicSetDuck(duck ? 1 : 0); }
            catch (Exception) { }
#endif
        }

        // ---- 原生录屏（getGameRecorderManager）与拍抖音分享 ----

        internal static void ResetVideo()
        {
            HasRecordedVideo = false;
            RecordedDurationMs = 0;
        }

        public static void StartRecord(int durationSec = 120)
        {
            if (!IsDouyin) return;
            ResetVideo();
            if (ForceSimulateDouyin && Application.isEditor)
            {
                IsRecording = true;
                return;
            }
            Init();
#if DRESS_DY_JSLIB
            try { Douyin_RecorderStart(durationSec); }
            catch (Exception) { }
#endif
        }

        public static void RecordClip(int beforeSec = 2, int afterSec = 3)
        {
            if (!IsDouyin || !IsRecording || Application.isEditor) return;
#if DRESS_DY_JSLIB
            try { Douyin_RecorderClip(beforeSec, afterSec); }
            catch (Exception) { }
#endif
        }

        public static void StopRecord()
        {
            if (!IsDouyin) return;
            if (ForceSimulateDouyin && Application.isEditor)
            {
                if (IsRecording)
                {
                    IsRecording = false;
                    _simHasVideo = true;
                    HasRecordedVideo = true;
                    RecordedDurationMs = 12000;
                    StateChanged?.Invoke();
                }
                return;
            }
#if DRESS_DY_JSLIB
            try { Douyin_RecorderStop(); }
            catch (Exception) { }
#endif
        }

        public static void ShareRecordedVideo(string title, string topicsCsv, Action<bool, string> done)
        {
            if (!IsDouyin)
            {
                done?.Invoke(false, "not_douyin");
                return;
            }
            if (ForceSimulateDouyin && Application.isEditor)
            {
                done?.Invoke(true, "sim");
                return;
            }
            if (!HasRecordedVideo || RecordedDurationMs < 3000)
            {
                done?.Invoke(false, "short_video");
                return;
            }
            Init();
#if DRESS_DY_JSLIB
            _videoShareCb = done;
            try { Douyin_RecorderShare(title ?? "一裙又一裙高光时刻", topicsCsv ?? "一裙又一裙,换装收纳,抖音小游戏"); }
            catch (Exception e) { _videoShareCb = null; done?.Invoke(false, e.Message); }
#else
            done?.Invoke(false, "not_douyin");
#endif
        }

        /// <summary>由 DouyinBridge.jslib 通过 SendMessage('DouyinBridge', 'OnJsEvent', json) 回调。</summary>
        [UnityEngine.Scripting.Preserve]
        public void OnJsEvent(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            JsMsg m;
            try { m = JsonUtility.FromJson<JsMsg>(json); }
            catch (Exception) { return; }
            if (m == null || string.IsNullOrEmpty(m.type)) return;

            switch (m.type)
            {
                case "sidebar_show":
                    LaunchedFromSidebar = true;
                    RefreshLaunchInfo();
                    StateChanged?.Invoke();
                    AppShown?.Invoke();
                    break;
                case "app_show":
#if DRESS_DY_JSLIB
                    try
                    {
                        LaunchedFromSidebar = Douyin_IsLaunchedFromSidebar() == 1;
                    }
                    catch (Exception) { }
#endif
                    RefreshLaunchInfo();
                    StateChanged?.Invoke();
                    AppShown?.Invoke();
                    break;
                case "app_hide":
                    AppHidden?.Invoke();
                    break;
                case "sidebar_sup":
                    SidebarSupported = m.ok == 1;
                    StateChanged?.Invoke();
                    break;
                case "sidebar_nav":
                {
                    var cb = _navCb;
                    _navCb = null;
                    cb?.Invoke(m.ok == 1, m.data);
                    break;
                }
                case "shortcut_state":
                    ShortcutAdded = m.ok == 1;
                    StateChanged?.Invoke();
                    break;
                case "shortcut_add":
                {
                    if (m.ok == 1) CheckShortcut();
                    StateChanged?.Invoke();
                    var cb = _shortcutCb;
                    _shortcutCb = null;
                    cb?.Invoke(m.ok == 1, m.data);
                    break;
                }
                case "login":
                {
                    var ok = _loginOk;
                    var fail = _loginFail;
                    _loginOk = null;
                    _loginFail = null;
                    if (m.ok == 1 && !string.IsNullOrEmpty(m.data))
                    {
                        string[] parts = m.data.Split('|');
                        string code = parts.Length > 0 ? parts[0] : "";
                        string anon = parts.Length > 1 ? parts[1] : "";
                        ok?.Invoke(code, anon);
                    }
                    else
                    {
                        fail?.Invoke(string.IsNullOrEmpty(m.data) ? "tt.login fail" : m.data);
                    }
                    break;
                }
                case "ad_shown":
                    _adShown?.Invoke();
                    break;
                case "ad_closed":
                {
                    _adBusy = false;
                    var cb = _adClosed;
                    _adShown = null;
                    _adClosed = null;
                    _adError = null;
                    cb?.Invoke(m.ok == 1);
                    break;
                }
                case "ad_error":
                {
                    _adBusy = false;
                    var cb = _adError;
                    _adShown = null;
                    _adClosed = null;
                    _adError = null;
                    cb?.Invoke(m.data ?? "ad_error");
                    break;
                }
                case "share_res":
                {
                    var ok = _shareOk;
                    var no = _shareNo;
                    _shareOk = null;
                    _shareNo = null;
                    if (m.ok == 1) ok?.Invoke();
                    else no?.Invoke();
                    break;
                }
                case "nav_mp":
                {
                    var cb = _navMpCb;
                    _navMpCb = null;
                    cb?.Invoke(m.ok == 1, m.data);
                    break;
                }
                case "user_profile":
                {
                    var cb = _profileCb;
                    _profileCb = null;
                    if (m.ok == 1 && !string.IsNullOrEmpty(m.data))
                    {
                        ProfileDto dto = null;
                        try { dto = JsonUtility.FromJson<ProfileDto>(m.data); }
                        catch (Exception) { dto = null; }
                        if (dto != null && !string.IsNullOrEmpty(dto.nickName))
                        {
                            cb?.Invoke(dto.nickName, dto.avatarUrl ?? "", null);
                            break;
                        }
                    }
                    cb?.Invoke(null, null, string.IsNullOrEmpty(m.data) ? "cancel" : m.data);
                    break;
                }
                case "open_setting":
                {
                    var cb = _settingCb;
                    _settingCb = null;
                    cb?.Invoke(m.ok == 1);
                    break;
                }
                case "rec_start":
                    IsRecording = true;
                    break;
                case "rec_stop":
                {
                    IsRecording = false;
                    int dur = 0;
                    if (!string.IsNullOrEmpty(m.data))
                    {
                        int sep = m.data.IndexOf('|');
                        if (sep > 0) int.TryParse(m.data.Substring(0, sep), out dur);
                    }
                    RecordedDurationMs = dur;
                    HasRecordedVideo = m.ok == 1;
                    StateChanged?.Invoke();
                    break;
                }
                case "rec_error":
                    IsRecording = false;
                    break;
                case "video_share":
                {
                    var cb = _videoShareCb;
                    _videoShareCb = null;
                    cb?.Invoke(m.ok == 1, m.data);
                    break;
                }
            }
        }
    }
}
