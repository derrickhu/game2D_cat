#if !DOUYIN_MINIGAME && (UNITY_MINIGAME || WEIXINMINIGAME || UNITY_WEIXINMINIGAME || MINIGAME_SUBPLATFORM_WEIXIN)
#define DRESS_WX
#endif
using System;
using UnityEngine;

namespace DressSort
{
    public readonly struct ShareCard
    {
        public readonly string title;
        public readonly string image;

        public ShareCard(string title, string image)
        {
            this.title = title;
            this.image = image;
        }
    }

    /// <summary>
    /// 会话转发卡片。图在小游戏包 images/ 下，5:4。
    /// 下次打微信包时由 WxMiniGameMenu 从 Art/Share 拷进去。
    /// </summary>
    public static class ShareCards
    {
        public static readonly ShareCard[] All =
        {
            new ShareCard("就差这一件裙子，你来收尾", "images/share_01.jpg"),
        };

        public static ShareCard Pick()
        {
            return All[UnityEngine.Random.Range(0, All.Length)];
        }
    }

    /// <summary>
    /// 微信 SDK 用反射调用，编辑器里没有 Wx 程序集也能编译。
    /// 做法对齐 black-rosa：胶囊、安全区、触摸覆盖、启动保活。
    /// </summary>
    public static class WxBridge
    {
        static Type WxType()
        {
            return Type.GetType("WeChatWASM.WX, Wx") ?? Type.GetType("WeChatWASM.WX");
        }

        public static bool IsMiniGame
        {
            get
            {
#if DOUYIN_MINIGAME
                return true;
#elif DRESS_WX
                return true;
#else
                string p = Application.platform.ToString();
                return p.IndexOf("MiniGame", StringComparison.OrdinalIgnoreCase) >= 0
                    || p.IndexOf("Weixin", StringComparison.OrdinalIgnoreCase) >= 0;
#endif
            }
        }

        public static void InitSdk(Action ready)
        {
            var wx = WxType();
            var init = wx != null ? wx.GetMethod("InitSDK", new[] { typeof(Action<int>) }) : null;
            if (init == null)
            {
                ready?.Invoke();
                return;
            }
            Action<int> cb = _ => ready?.Invoke();
            init.Invoke(null, new object[] { cb });
        }

        public static void KeepRuntime()
        {
            WxType()?.GetMethod("GetSystemInfoSync", Type.EmptyTypes)?.Invoke(null, null);
        }

        public static void OverrideTouch(GameObject eventSystem)
        {
            if (DouyinBridge.IsDouyin) return;
            var t = Type.GetType("WXTouchInputOverride, Wx") ?? Type.GetType("WXTouchInputOverride");
            if (t == null || eventSystem == null || eventSystem.GetComponent(t) != null) return;
            eventSystem.AddComponent(t);
        }

        public enum Buzz { Light, Medium, Heavy }

        // Light pulses should not mask a completion. A stronger pulse may interrupt
        // the cooldown, but never queue a stale vibration after the player leaves.
        public struct PulseGate
        {
            float until, earliest;
            Buzz previous;

            public bool Accept(Buzz strength, float now)
            {
                if (now < earliest || (now < until && strength <= previous)) return false;
                earliest = now + .065f;
                until = now + (strength == Buzz.Heavy ? .34f : strength == Buzz.Medium ? .22f : .155f);
                previous = strength;
                return true;
            }
        }

        static PulseGate pulses;

        public static void Vibrate(Buzz strength)
        {
            if (!Application.isPlaying || !pulses.Accept(strength, Time.unscaledTime)) return;
#if DOUYIN_MINIGAME
            DouyinBridge.Vibrate((int)strength);
#elif DRESS_WX
            if (Application.isEditor) return;
            try
            {
                WeChatWASM.WX.VibrateShort(new WeChatWASM.VibrateShortOption
                {
                    type = strength == Buzz.Heavy ? "heavy" : strength == Buzz.Medium ? "medium" : "light",
                });
            }
            catch (Exception)
            {
            }
#endif
        }

        static bool _shareInstalled;

        public static void ShowShareMenu()
        {
            if (DouyinBridge.IsDouyin)
            {
                if (!_shareInstalled) DouyinBridge.InstallShare(ShareCards.Pick().title);
                _shareInstalled = true;
                return;
            }
            var wx = WxType();
            wx?.GetMethod("ShowShareMenu", Type.EmptyTypes)?.Invoke(null, null);
            InstallShareCards();
        }

        /// <summary>
        /// 右上角「转发」和朋友圈都用这张卡片。点下去先记经分，再把图交出去。
        /// </summary>
        public static void InstallShareCards()
        {
            if (_shareInstalled) return;
#if DRESS_WX
            if (Application.isEditor) return;
            try
            {
                ShareCard card = ShareCards.Pick();
                WeChatWASM.WX.OnShareAppMessage(new WeChatWASM.WXShareAppMessageParam
                {
                    title = card.title,
                    imageUrl = card.image,
                }, reply =>
                {
                    ShareCard next = ShareCards.Pick();
                    Analytics.ShareApp("wx_menu", next.title, next.image);
                    reply(new WeChatWASM.WXShareAppMessageParam
                    {
                        title = next.title,
                        imageUrl = next.image,
                    });
                });
                WeChatWASM.WX.OnShareTimeline(done =>
                {
                    ShareCard next = ShareCards.Pick();
                    Analytics.ShareTimeline(next.title, next.image);
                    done(new WeChatWASM.OnShareTimelineListenerResult
                    {
                        title = next.title,
                        imageUrl = next.image,
                    });
                });
                _shareInstalled = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[一裙又一裙] 转发菜单 " + e.Message);
            }
#endif
        }

        /// <summary>
        /// 拉起转发给朋友。微信没有分享成功回调，回到前台就当分享过。
        /// 编辑器里直接当成已经分享。
        /// </summary>
        public static void Share(string title, Action returned)
        {
            ShareCard card = ShareCards.Pick();
            Share(string.IsNullOrEmpty(title) ? card.title : title, card.image, returned, "api_share_game");
        }

        public static void Share(string title, string imageUrl, Action returned, string entry = "api_share_game")
        {
            string shown = string.IsNullOrEmpty(title) ? "来叠一裙又一裙" : title;
#if DOUYIN_MINIGAME
            Analytics.ShareApp(entry, shown, "");
            DouyinBridge.ShareAppMessage(shown, "", returned, returned);
            return;
#elif DRESS_WX
            if (!Application.isEditor)
            {
                try
                {
                    Analytics.ShareApp(entry, shown, imageUrl);
                    WeChatWASM.WX.ShareAppMessage(new WeChatWASM.ShareAppMessageOption
                    {
                        title = shown,
                        imageUrl = imageUrl,
                    });
                    Action<WeChatWASM.OnShowListenerResult> back = null;
                    back = _ =>
                    {
                        WeChatWASM.WX.OffShow(back);
                        returned?.Invoke();
                    };
                    WeChatWASM.WX.OnShow(back);
                    return;
                }
                catch (Exception)
                {
                    returned?.Invoke();
                    return;
                }
            }
#endif
            returned?.Invoke();
        }

        /// <summary>从当前宿主获取一次性登录码，由云函数换取平台身份。</summary>
        public static void Login(Action<string> ok, Action<string> fail)
        {
#if DOUYIN_MINIGAME
            DouyinBridge.Login((code, _) => ok(code), fail);
#elif DRESS_WX
            WeChatWASM.WX.Login(new WeChatWASM.LoginOption
            {
                success = r => ok(r.code),
                fail = e => fail(e.errMsg)
            });
#else
            fail("not minigame");
#endif
        }

        /// <summary>从游戏圈切回来时刷新进度。编辑器里没有，返回 false。</summary>
        public static bool OnShow(Action show)
        {
#if DOUYIN_MINIGAME
            DouyinBridge.AppShown += show;
            return true;
#elif DRESS_WX
            if (Application.isEditor) return false;
            WeChatWASM.WX.OnShow(_ => show());
            return true;
#else
            return false;
#endif
        }

        /// <summary>监听切前台并透传本次回流的 launch_scene / referrerAppId / query，供 PublishSdk 归因使用。</summary>
        public static bool OnShowLaunchOptions(Action<string, string, System.Collections.Generic.Dictionary<string, string>> onShow)
        {
#if DOUYIN_MINIGAME
            DouyinBridge.AppShown += () => onShow?.Invoke(DouyinBridge.LaunchScene,
                DouyinBridge.LaunchReferrerAppId, DouyinBridge.LaunchQuery);
            return true;
#elif DRESS_WX
            if (Application.isEditor) return false;
            WeChatWASM.WX.OnShow(res =>
            {
                string scene = res != null && res.scene > 0 ? Convert.ToInt64(res.scene).ToString() : "";
                string refAppId = res != null && res.referrerInfo != null ? (res.referrerInfo.appId ?? "") : "";
                var query = new System.Collections.Generic.Dictionary<string, string>();
                if (res != null && res.query != null)
                {
                    foreach (var kv in res.query)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && kv.Value != null)
                            query[kv.Key] = kv.Value;
                    }
                }
                onShow?.Invoke(scene, refAppId, query);
            });
            return true;
#else
            return false;
#endif
        }

        /// <summary>切到后台时收口本局。编辑器里没有，返回 false。</summary>
        public static bool OnHide(Action hide)
        {
#if DOUYIN_MINIGAME
            DouyinBridge.AppHidden += hide;
            return true;
#elif DRESS_WX
            if (Application.isEditor) return false;
            WeChatWASM.WX.OnHide(_ => hide());
            return true;
#else
            return false;
#endif
        }

        static int _gmKnown = -1;

        // Only the host environment can opt into local developer behavior.
        public static bool AllowGm => GmAccess.Allowed;
        public static bool IsDevTools
        {
            get
            {
                if (_gmKnown >= 0) return _gmKnown == 1;
                if (Application.isEditor)
                {
                    _gmKnown = 1;
                    return true;
                }
                string platform = DouyinBridge.IsDouyin ? (DouyinBridge.IsDevtools ? "devtools" : "douyin") : ReadPlatform();
                if (string.IsNullOrEmpty(platform)) return false;
                bool allow = platform.Equals("devtools", StringComparison.OrdinalIgnoreCase);
                _gmKnown = allow ? 1 : 0;
                Debug.Log("[一裙又一裙] 运行平台 " + platform + (allow ? "，GM 可用" : "，等待远程授权"));
                return allow;
            }
        }

        /// <summary>已经分清是开发者工具还是真机。还读不到时为 false，可以过几帧再问。</summary>
        public static bool GmSettled => _gmKnown >= 0;

        static string ReadPlatform()
        {
            try
            {
                return Member(SystemInfo(), "platform") as string;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>真机上才有微信原生的授权按钮和游戏圈按钮。</summary>
        public static bool CanAskProfile
        {
            get
            {
#if DOUYIN_MINIGAME
                return !Application.isEditor;
#elif DRESS_WX
                return !Application.isEditor;
#else
                return false;
#endif
            }
        }

        public static bool CanUseClub => !DouyinBridge.IsDouyin && CanAskProfile;

        /// <summary>
        /// 昵称和游戏圈数据都要先过隐私授权，才会弹出微信自己的隐私弹窗。
        /// 同意过的这次会话里不再问。编辑器没有这套接口，直接当已同意。
        /// </summary>
        public static bool PrivacyAgreed => DouyinBridge.IsDouyin || !CanAskProfile ||
            Gp.PublishSdk.WxPrivacyGate.PrivacyAgreed;

        public static void EnsurePrivacy(Action<bool> done)
        {
            // 受保护的抖音接口由宿主原生隐私弹窗接管。
            if (PrivacyAgreed) { done?.Invoke(true); return; }
            Gp.PublishSdk.WxPrivacyGate.EnsurePrivacy(UnityEngine.Object.FindObjectOfType<App>(), true, done);
        }

#if DRESS_WX
        static Gp.PublishSdk.INativeOverlayHandle _infoBtn;
        static WeChatWASM.WXGameClubButton _clubBtn;
#endif

        // 统一驱动处理屏幕像素换算和拒绝后的设置页引导。
        public static void ShowProfileButton(Rect screenRect, Action<string, string, string> got)
        {
            HideProfileButton();
#if DRESS_WX
            if (Application.isEditor || !PrivacyAgreed) return;
            _infoBtn = Gp.PublishSdk.WxPlatformBridge.Driver?.CreateUserInfoButton(screenRect,
                (nick, avatar) => got?.Invoke(nick, avatar, null));
            _infoBtn?.SetVisible(true);
#endif
        }

        public static void HideProfileButton()
        {
#if DRESS_WX
            _infoBtn?.SetVisible(false);
            _infoBtn?.Dispose();
            _infoBtn = null;
#endif
        }

        /// <summary>拒绝过一次之后微信不会再弹授权框，只能引去设置页重新打开。done(true) 表示回来时已允许。</summary>
        public static void AskOpenSetting(string content, Action<bool> done)
        {
            if (DouyinBridge.IsDouyin) { DouyinBridge.AskOpenSetting(content, done); return; }
#if DRESS_WX
            if (!Application.isEditor)
            {
                WeChatWASM.WX.ShowModal(new WeChatWASM.ShowModalOption
                {
                    title = "需要你的授权",
                    content = content,
                    confirmText = "去设置",
                    cancelText = "取消",
                    showCancel = true,
                    success = m =>
                    {
                        if (!m.confirm) { done?.Invoke(false); return; }
                        WeChatWASM.WX.OpenSetting(new WeChatWASM.OpenSettingOption
                        {
                            success = s =>
                            {
                                bool ok = s.authSetting != null && s.authSetting.ContainsKey("scope.userInfo")
                                          && s.authSetting["scope.userInfo"];
                                done?.Invoke(ok);
                            },
                            fail = _ => done?.Invoke(false),
                        });
                    },
                    fail = _ => done?.Invoke(false),
                });
                return;
            }
#endif
            done?.Invoke(false);
        }

        public const string ClubDenied = "scope.gameClubData denied";
        const string ClubScope = "scope.gameClubData";

        // Opening the club and reading post counts are independent. Returning from
        // WeChat must never reopen settings or start a second consent dialog.
        public static void EnsureClubPermission(GameClubService.Query mode, Func<bool> active, Action<string> done)
        {
#if DRESS_WX
            try
            {
                if (mode == GameClubService.Query.Settings)
                {
                    // Only invoked synchronously from the player's 去授权 tap.
                    WeChatWASM.WX.OpenSetting(new WeChatWASM.OpenSettingOption
                    {
                        success = s => done(s.authSetting != null && s.authSetting.TryGetValue(ClubScope, out var ok)
                            && ok ? null : ClubDenied),
                        fail = e => done(e?.errMsg ?? "openSetting failed"),
                    });
                    return;
                }
                WeChatWASM.WX.GetSetting(new WeChatWASM.GetSettingOption
                {
                    success = s =>
                    {
                        if (!active()) return;
                        if (s.authSetting != null && s.authSetting.TryGetValue(ClubScope, out var allowed))
                        {
                            done(allowed ? null : ClubDenied);
                            return;
                        }
                        if (mode == GameClubService.Query.Passive) { done("scope missing"); return; }
                        try
                        {
                            WeChatWASM.WX.Authorize(new WeChatWASM.AuthorizeOption
                            {
                                scope = ClubScope,
                                success = _ => done(null),
                                fail = e =>
                                {
                                    string message = e?.errMsg ?? "authorize failed";
                                    done(!message.Contains("errno 112") && (message.Contains("deny") || message.Contains("denied"))
                                        ? ClubDenied : message);
                                }
                            });
                        }
                        catch (Exception e) { done(e.Message); }
                    },
                    fail = e => done(e?.errMsg ?? "getSetting failed"),
                });
            }
            catch (Exception e) { done(e.Message); }
#else
            done("not minigame");
#endif
        }

        /// <summary>游戏圈入口只能用微信原生按钮打开，透明地盖在 Unity 按钮上。</summary>
        public static bool ShowClubButton(Rect screenRect)
        {
            HideClubButton();
#if DRESS_WX
            if (Application.isEditor) return false;
            try
            {
                var window = WeChatWASM.WX.GetWindowInfo();
                RectInt r = ClubWindowRect(screenRect, Screen.width, Screen.height,
                    (float)window.windowWidth, (float)window.windowHeight);
                if (r.width <= 0 || r.height <= 0) return false;
                _clubBtn = WeChatWASM.WX.CreateGameClubButton(new WeChatWASM.WXCreateGameClubButtonParam
                {
                    type = WeChatWASM.GameClubButtonType.text,
                    text = " ",
                    style = new WeChatWASM.GameClubButtonStyle
                    {
                        left = r.x, top = r.y, width = r.width, height = r.height,
                        backgroundColor = "rgba(0,0,0,0)",
                        borderColor = "rgba(0,0,0,0)",
                        color = "rgba(0,0,0,0)",
                        fontSize = 12,
                        lineHeight = r.height,
                    },
                });
                _clubBtn?.Show();
                return _clubBtn != null;
            }
            catch (Exception e) { Debug.LogWarning("[GameClub] button: " + e.Message); }
#endif
            return false;
        }

        public static void HideClubButton()
        {
#if DRESS_WX
            if (_clubBtn == null) return;
            _clubBtn.Destroy();
            _clubBtn = null;
#endif
        }

        /// <summary>游戏圈数据是加密的，用登录时的 session_key 在云函数里解。done(encryptedData, iv, err)。</summary>
        public static void GameClubData(int dataType, Action<string, string, string> done)
        {
#if DRESS_WX
            if (!Application.isEditor)
            {
                WeChatWASM.WX.GetGameClubData(new WeChatWASM.GetGameClubDataOption
                {
                    dataTypeList = new[] { new WeChatWASM.DataType { type = dataType } },
                    success = r => done(r.encryptedData, r.iv, string.IsNullOrEmpty(r.encryptedData) ? "empty" : null),
                    fail = e => done(null, null, e != null ? e.errMsg : "fail"),
                });
                return;
            }
#endif
            done(null, null, "not minigame");
        }

        static Font _sysFont;
        static bool _sysFontAsked;
        static Action<Font> _sysFontWait;

        /// <summary>
        /// 玩家昵称什么字都可能有，游戏字体只切了用到的几百个字。
        /// 真机拿微信的系统字体；编辑器里用本机字体。拿不到回调 null。
        /// </summary>
        public static void SystemFont(Action<Font> done)
        {
            if (_sysFont != null || (_sysFontAsked && _sysFontWait == null)) { done(_sysFont); return; }
            _sysFontWait += done;
            if (_sysFontAsked) return;
            _sysFontAsked = true;
#if DRESS_WX
            if (!Application.isEditor)
            {
                // WXGameKit.font.getCommonFont 仅真机 Android 支持无 fallbackUrl 拉取系统字体；
                // DevTools 与 iOS 传 null 会触发 "不支持获取系统字体" / "invalid usage"，直接沿用内置双字重字体。
                string plat = ReadPlatform();
                if (!string.IsNullOrEmpty(plat) && plat.Equals("android", StringComparison.OrdinalIgnoreCase))
                {
                    WeChatWASM.WX.GetWXFont(null, f => FinishFont(f));
                    return;
                }
                FinishFont(null);
                return;
            }
#endif
            FinishFont(Font.CreateDynamicFontFromOSFont(
                new[] { "PingFang SC", "Heiti SC", "Noto Sans CJK SC", "Arial Unicode MS" }, 28));
        }

        static void FinishFont(Font f)
        {
            _sysFont = f;
            Action<Font> wait = _sysFontWait;
            _sysFontWait = null;
            wait?.Invoke(f);
        }

        /// <summary>游戏圈按钮的 style 是逻辑像素，SDK 不再缩放。</summary>
        public static RectInt ClubWindowRect(Rect rect, int width, int height, float winW, float winH)
        {
            if (width <= 0 || height <= 0 || winW <= 0 || winH <= 0) return default;
            int X(float x) => Mathf.RoundToInt(Mathf.Clamp01(x / width) * winW);
            int Y(float y) => Mathf.RoundToInt(Mathf.Clamp01((height - y) / height) * winH);
            int left = X(rect.xMin), top = Y(rect.yMax);
            return new RectInt(left, top, X(rect.xMax) - left, Y(rect.yMin) - top);
        }

        /// <summary>昵称按钮的 JS 会再除 devicePixelRatio。Unity 屏幕若已是逻辑像素，这里先乘回去。</summary>
        static RectInt ToPhysical(Rect screenRect)
        {
            float winW = Num(SystemInfo(), "windowWidth");
            float dpr = Num(SystemInfo(), "pixelRatio");
            if (dpr < 1f) dpr = 1f;
            float scale = winW > 0f && Screen.width < winW * 1.5f ? dpr : 1f;
            return TopLeft(screenRect, scale);
        }

        static RectInt TopLeft(Rect screenRect, float scale)
        {
            return new RectInt(
                Mathf.RoundToInt(screenRect.xMin * scale),
                Mathf.RoundToInt((Screen.height - screenRect.yMax) * scale),
                Mathf.Max(1, Mathf.RoundToInt(screenRect.width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(screenRect.height * scale)));
        }

        /// <summary>UI 节点在屏幕上的像素矩形，左下为原点。原生按钮按它摆位置。</summary>
        public static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Canvas canvas = rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera : null;
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        static float _capsule = float.NaN;

        public static float CapsuleBottomFrac()
        {
            if (DouyinBridge.TryGetSafeAreaFracs(out _,out _,out float bottomFrac) && bottomFrac > 0)
                return bottomFrac;
            if (!float.IsNaN(_capsule)) return _capsule;
            _capsule = IsMiniGame ? 0.095f : -1f;
            try
            {
                object rect = WxType()?.GetMethod("GetMenuButtonBoundingClientRect", Type.EmptyTypes)
                    ?.Invoke(null, null);
                float bottom = Num(rect, "bottom");
                float screenH = Num(SystemInfo(), "screenHeight");
                if (bottom > 0f && screenH > 0f) _capsule = bottom / screenH;
            }
            catch (Exception)
            {
            }
            return _capsule;
        }

        static Vector2 _inset = new Vector2(float.NaN, float.NaN);

        public static Vector2 SafeInsetFrac()
        {
            if (DouyinBridge.TryGetSafeAreaFracs(out float safeTop,out float safeBottom,out _))
                return new Vector2(safeTop, safeBottom);
            if (!float.IsNaN(_inset.x)) return _inset;
            _inset = new Vector2(-1f, -1f);
            try
            {
                object sys = SystemInfo();
                float screenH = Num(sys, "screenHeight");
                object area = Member(sys, "safeArea");
                float top = Num(area, "top");
                float bottom = Num(area, "bottom");
                if (screenH > 0f && bottom > top && bottom <= screenH)
                    _inset = new Vector2(top / screenH, (screenH - bottom) / screenH);
            }
            catch (Exception)
            {
            }
            return _inset;
        }

        static object SystemInfo()
        {
            return WxType()?.GetMethod("GetSystemInfoSync", Type.EmptyTypes)?.Invoke(null, null);
        }

        /// <summary>
        /// 激励视频。编辑器仅在注入测试回调时模拟观看。
        /// 真机按广告位走微信 CreateRewardedVideoAd，看完才算成功。
        /// 五个广告位分开，不能混用。
        /// </summary>
#if DOUYIN_MINIGAME
        public const string EnergyAdUnitId = DouyinConfig.EnergyAd;
        public const string ToolAdUnitId = DouyinConfig.ToolAd;
        public const string ActivityAdUnitId = DouyinConfig.ActivityAd;
        public const string CheckInAdUnitId = DouyinConfig.CheckInAd;
        public const string RewardAdUnitId = DouyinConfig.RewardAd;
#else
        public const string EnergyAdUnitId = "adunit-52cee388fc325d1f";
        public const string ToolAdUnitId = "adunit-171dd316cf2b835d";
        public const string ActivityAdUnitId = "adunit-06f32c27fa9a0121";
        public const string CheckInAdUnitId = "adunit-65c6b2d2c18dc4e4";
        public const string RewardAdUnitId = "adunit-4f93e4825434f218";

#endif
        public static void ShowRewarded(string adUnitId, Action success, Action fail)
        {
            ShowRewarded(adUnitId, success, _ => fail?.Invoke());
        }

        static bool rewardedPending;
#if UNITY_EDITOR
        public static Action<string, Action, Action<bool>> RewardedTestDriver;
#elif DRESS_WX
        static readonly System.Collections.Generic.Dictionary<string, WeChatWASM.WXRewardedVideoAd> RewardedAds =
            new System.Collections.Generic.Dictionary<string, WeChatWASM.WXRewardedVideoAd>();
#endif

        /// <summary>fail(earlyClose)：true 表示玩家主动提前关掉视频，false 表示广告拉取或展示异常。</summary>
        public static void ShowRewarded(string adUnitId, Action success, Action<bool> fail)
        {
            if (rewardedPending || string.IsNullOrWhiteSpace(adUnitId))
            {
                fail?.Invoke(false);
                return;
            }
            rewardedPending = true;
            bool showing = false;
            bool settled = false;
            Action detach = null;
            void Finish(bool completed, bool earlyClose)
            {
                if (settled) return;
                settled = true;
                rewardedPending = false;
                detach?.Invoke();
                if (showing) Sfx.VideoActive(false);
                if (completed) success?.Invoke();
                else fail?.Invoke(earlyClose);
            }
#if UNITY_EDITOR
            if (RewardedTestDriver != null)
                RewardedTestDriver(adUnitId, () => Finish(true, false), early => Finish(false, early));
            else
                Finish(false, false);
#elif DOUYIN_MINIGAME
            showing = true;
            Sfx.VideoActive(true);
            DouyinBridge.ShowRewardedAd(adUnitId, null, completed => Finish(completed, !completed),
                _ => Finish(false, false));
#elif DRESS_WX
            try
            {
                if (!RewardedAds.TryGetValue(adUnitId, out var ad))
                {
                    ad = WeChatWASM.WX.CreateRewardedVideoAd(
                        new WeChatWASM.WXCreateRewardedVideoAdParam { adUnitId = adUnitId, multiton = true });
                    if (ad == null) { Finish(false, false); return; }
                    RewardedAds.Add(adUnitId, ad);
                }
                // Keep one SDK instance per placement, but only this request's listeners.
                void OnClose(WeChatWASM.WXRewardedVideoAdOnCloseResponse res) => Finish(res != null && res.isEnded, true);
                void OnError(WeChatWASM.WXADErrorResponse _) => Finish(false, false);
                detach = () => { ad.OffClose(OnClose); ad.OffError(OnError); };
                ad.OnClose(OnClose);
                ad.OnError(OnError);
                showing = true;
                Sfx.VideoActive(true);
                ad.Show(null, _ => Finish(false, false));
            }
            catch (Exception)
            {
                if (settled) throw;
                Finish(false, false);
            }
#else
            Finish(false, false);
#endif
        }

        static object Member(object o, string name)
        {
            if (o == null) return null;
            Type t = o.GetType();
            var f = t.GetField(name);
            if (f != null) return f.GetValue(o);
            var p = t.GetProperty(name);
            return p?.GetValue(o);
        }

        static float Num(object o, string name)
        {
            object v = Member(o, name);
            return v == null ? 0f : Convert.ToSingle(v);
        }
    }

    public static class WxRuntimeKeep
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        static void Keep()
        {
            Application.targetFrameRate = 60;
            Input.simulateMouseWithTouches = true;
#if DOUYIN_MINIGAME
            DouyinBridge.Init();
#else
            WxBridge.KeepRuntime();
#endif
        }
    }
}
