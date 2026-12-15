using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 0 全 3D 休闲首页 HUD：
    /// 纯透明前景叠于 3D 精品屋舞台之上（零不透明 2D 幕布）；
    /// 顶栏严格避让微信右上胶囊（720x1280 与 1170x2532 双分辨率右侧留空 >=32%）；
    /// 左右 3+3 无框 3D 精雕悬浮大图标；底部黄金拇指区超大呼吸薄荷翡翠主 CTA + 玫瑰粉装扮 CTA + 收集进度胶囊。
    /// 完整保留 HomePanel 所需的全部公开字段与方法签名。
    /// </summary>
    public class HomeHud : MonoBehaviour
    {
        public RectTransform dollSlot;
        public Text starLabel;
        public Text energyLabel;
        public Image energyIcon;
        public Image energyFill;
        public Text progressLabel;
        public Text toastLabel;
        public Button startButton;
        public Button dressButton;
        public Button gearButton;
        public Button wipeButton;
        public Button gmButton;
        public Button energyPlus;
        public Button shareButton;
        public Text shareLabel;
        public HomeSideEntry[] sideButtons;

        // Phase 0 3D Casual HUD 扩展引用
        public Button profileButton;
        public Image starRibbon;
        public Image progressPill;
        public Image toastPill;

        static readonly string[] LeftIds = { "rank", "checkin", "circle" };
        static readonly string[] LeftNames = { "排行榜", "签到", "游戏圈" };
        static readonly string[] LeftIconKeys =
        {
            "lobby_rank", "lobby_checkin", "lobby_circle"
        };

        static readonly string[] RightIds = { "workshop", "quest", "event" };
        static readonly string[] RightNames = { "工坊", "任务", "活动" };
        static readonly string[] RightIconKeys =
        {
            "lobby_workshop", "lobby_quest", "lobby_event"
        };

        // 左右 3+3 无框 3D 悬浮图标（零米色方块底板，留足下方呼吸空间彻底避让小猫与针织圆毯）
        static readonly float[] SideYs = { 496f, 296f, 96f };

        const float WingOffsetX = 104f;
        const float WingIconSize = 118f;
        const float TopRowY = -64f;
        const float StagePodiumY = 0.258f;
        const float DollHeightFrac = 0.42f;
        const float PortraitAspect = 864f / 1084f;
        const float StageAspect = 1080f / 1920f;

        bool builtUi3D;
        App cachedApp;
        Image energyPlate;
        Image starIcon;
        RectTransform tapHintBubble;
        Coroutine tapHintRoutine;
        static bool homeTapHintDismissed;

        public static HomeHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("HomeScreen", typeof(RectTransform), typeof(HomeHud));
            go.transform.SetParent(parent, false);
            Ui3DKits.Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<HomeHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            builtUi3D = true;

            // 透明立绘槽（Mode A 同步 Option B RT 贴合 3D 圆台；Mode B 直渲时完全透明无遮挡）
            dollSlot = UiKit.Rect(transform, "DollSlot", new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            ConfigureDefaultDollSlot();

            BuildInteractiveStageHotzones();
            BuildTopBar(db);
            BuildWingIcons(db);
            BuildBottomThumbZone(db);
            BuildToast();
            EnsureGmButton();
        }

        /// <summary>
        /// 首页“活舞台”互动热区（对标 Parking Jam Flow 首页 Tap to rev!）：
        /// 轻戳少女触发 3D 转圈甩裙 + 爱心星尘，轻戳小白猫触发欢快二连跳 + 爱心气泡，置底绝不挡任何功能按钮！
        /// </summary>
        void BuildInteractiveStageHotzones()
        {
            Button girlBtn = MakeStageHotzone("GirlTapZone", new Vector2(0.5f, 0.52f), new Vector2(0f, 36f), new Vector2(440f, 620f));
            girlBtn.onClick.AddListener(() =>
            {
                DismissTapHint();
                HeroStageSingleton.Instance?.PlayTwirlAndSmile();
                Sfx.Play(SfxId.Heart);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                SpawnStageHeartPop(new Vector2(150f, 220f), true);
            });

            Button catBtn = MakeStageHotzone("CatTapZone", new Vector2(0.5f, 0.42f), new Vector2(290f, -68f), new Vector2(220f, 220f));
            catBtn.onClick.AddListener(() =>
            {
                DismissTapHint();
                HeroStageSingleton.Instance?.PlayCatTapJoy();
                Sfx.Play(SfxId.Hop);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                SpawnStageHeartPop(new Vector2(290f, 28f), false);
            });

            if (!homeTapHintDismissed)
            {
                tapHintBubble = UiKit.Rect(transform, "TapHintBubble", new Vector2(0.5f, 0.5f),
                    new Vector2(288f, 44f), new Vector2(180f, 52f));
                Image bg = tapHintBubble.gameObject.AddComponent<Image>();
                Ui3DKits.ApplySprite(bg, "hud_currency_tray", new Vector2(174f, 52f), null, preserveAspect: false);
                bg.raycastTarget = false;
                Ui3DKits.AddSoftShadow(bg, new Vector2(0f, -4f), new Color(0.24f, 0.20f, 0.16f, 0.24f));
                Text lbl = Ui3DKits.MakeBodyText(tapHintBubble, "Txt", "点我互动 ♡", Vector2.one * 0.5f,
                    new Vector2(0f, 2f), new Vector2(160f, 40f), 26, Ui3DKits.HudInk, TextAnchor.MiddleCenter);
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 22;
                lbl.resizeTextMaxSize = 26;
                if (Application.isPlaying)
                    tapHintRoutine = StartCoroutine(TapHintBobRoutine());
            }
        }

        Button MakeStageHotzone(string name, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            RectTransform rt = UiKit.Rect(transform, name, anchor, offset, size);
            Image hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;
            Button btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            return btn;
        }

        void DismissTapHint()
        {
            homeTapHintDismissed = true;
            if (tapHintRoutine != null) { StopCoroutine(tapHintRoutine); tapHintRoutine = null; }
            if (tapHintBubble != null) tapHintBubble.gameObject.SetActive(false);
        }

        IEnumerator TapHintBobRoutine()
        {
            Vector2 basePos = tapHintBubble.anchoredPosition;
            float t = 0f;
            const float showLife = 5.5f;
            while (t < showLife && tapHintBubble != null && tapHintBubble.gameObject.activeInHierarchy)
            {
                t += Time.deltaTime;
                tapHintBubble.anchoredPosition = basePos + new Vector2(0f, Mathf.Sin(t * 4.2f) * 7f);
                float fade = t > showLife - 0.6f ? Mathf.Clamp01((showLife - t) / 0.6f) : Mathf.Clamp01(t / 0.28f);
                tapHintBubble.localScale = Vector3.one * (0.85f + 0.15f * fade);
                yield return null;
            }
            if (tapHintBubble != null) tapHintBubble.gameObject.SetActive(false);
            tapHintRoutine = null;
        }

        void SpawnStageHeartPop(Vector2 at, bool withSparkles)
        {
            if (!isActiveAndEnabled || !Application.isPlaying) return;
            StartCoroutine(StageHeartPopRoutine(at, withSparkles));
        }

        IEnumerator StageHeartPopRoutine(Vector2 at, bool withSparkles)
        {
            Sprite heartSp = Ui3DKits.GetSprite("sunlit_heart_bubble", false);
            Sprite sparkSp = Ui3DKits.GetSprite("stage_spark", false);
            Image heart = heartSp != null
                ? UiKit.Icon(transform, "TapHeart", heartSp, new Vector2(0.5f, 0.5f), at, new Vector2(96f, 86f))
                : null;
            if (heart != null)
            {
                heart.preserveAspect = true;
                heart.raycastTarget = false;
            }

            Image[] sparks = null;
            Vector2[] vels = null;
            if (withSparkles && sparkSp != null)
            {
                sparks = new Image[4];
                vels = new Vector2[4];
                for (int i = 0; i < 4; i++)
                {
                    float ang = (0.35f + i * 0.78f) * Mathf.PI;
                    sparks[i] = UiKit.Icon(transform, "TapSpark", sparkSp, new Vector2(0.5f, 0.5f),
                        at + new Vector2(-120f + i * 75f, -40f), new Vector2(54f, 54f));
                    sparks[i].material = BoardFx.AdditiveMat;
                    sparks[i].raycastTarget = false;
                    sparks[i].color = i % 2 == 0 ? new Color(1f, 0.85f, 0.35f, 1f) : new Color(1f, 0.52f, 0.72f, 1f);
                    vels[i] = new Vector2(Mathf.Cos(ang) * 160f, Mathf.Abs(Mathf.Sin(ang)) * 180f + 70f);
                }
            }

            float t = 0f;
            const float dur = 0.75f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                if (heart != null)
                {
                    float s = k < 0.25f ? Ease.OutBack(k / 0.25f, 1.8f) : Mathf.Lerp(1f, 1.08f, (k - 0.25f) / 0.75f);
                    heart.rectTransform.localScale = Vector3.one * s;
                    heart.rectTransform.anchoredPosition = at + new Vector2(Mathf.Sin(k * 6f) * 10f, Ease.OutCubic(k) * 78f);
                    heart.color = new Color(1f, 1f, 1f, k < 0.65f ? 1f : 1f - (k - 0.65f) / 0.35f);
                }
                if (sparks != null)
                {
                    for (int i = 0; i < sparks.Length; i++)
                    {
                        if (sparks[i] == null) continue;
                        sparks[i].rectTransform.anchoredPosition += vels[i] * Time.deltaTime;
                        sparks[i].rectTransform.Rotate(0f, 0f, 220f * Time.deltaTime);
                        sparks[i].rectTransform.localScale = Vector3.one * Mathf.Max(0.01f, 1f - k);
                    }
                }
                yield return null;
            }
            UiKit.Discard(heart);
            if (sparks != null)
                for (int i = 0; i < sparks.Length; i++) UiKit.Discard(sparks[i]);
        }

        void ConfigureDefaultDollSlot()
        {
            if (dollSlot == null) return;
            dollSlot.pivot = new Vector2(0.5f, 0f);
            dollSlot.anchorMin = new Vector2(0.14f, 0.25f);
            dollSlot.anchorMax = new Vector2(0.86f, 0.77f);
            dollSlot.offsetMin = Vector2.zero;
            dollSlot.offsetMax = Vector2.zero;
            dollSlot.anchoredPosition = Vector2.zero;
        }

        void BuildTopBar(GameDatabase db)
        {
            // 商业精品香槟金框 × 暖可可丝绒内凹货币栏（在阳光窗景前具备 10:1 高级对比度，右侧留空 >38% 完美避让微信胶囊）
            profileButton = null;

            Sprite legacyEnergyIcon = db != null ? db.iconHomeEnergy : null;
            Sprite legacyPill = db != null ? db.btnGameSteps : null;
            energyPlate = Ui3DKits.MakeHudPill(transform, "EnergyPill", new Vector2(0f, 1f),
                new Vector2(188f, TopRowY), new Vector2(284f, 82f),
                "lobby_energy", "5/5", 40,
                out energyLabel, out energyIcon, Ui3DKits.HudInk,
                "hud_currency_tray", legacyPill, legacyEnergyIcon);
            energyLabel.rectTransform.anchoredPosition = new Vector2(128f, 1f);
            Ui3DKits.AddSoftShadow(energyPlate, new Vector2(0f, -5f), new Color(0.28f, 0.22f, 0.16f, 0.26f));

            Sprite legacyPlus = db != null && db.adBtn != null ? db.adBtn : (db != null ? db.craftBtnMint : null);
            energyPlus = Ui3DKits.MakeJellyButton(transform, "EnergyPlus", "btn_plus_emerald", "",
                new Vector2(0f, 1f), new Vector2(314f, TopRowY), new Vector2(72f, 72f),
                44, Color.white, outlineText: false, pressedScale: 0.92f, legacyFallback: legacyPlus);
            if (energyPlus.targetGraphic is Image plusImg) plusImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(energyPlus.targetGraphic, new Vector2(0f, -5f), new Color(0.16f, 0.30f, 0.14f, 0.30f));

            // 星数收集纯正暖奶白货币栏（x ∈ [392, 654]，右侧留空 426px = 39.4% 给微信胶囊）
            Sprite legacyStar = db != null ? db.iconStar : null;
            starRibbon = Ui3DKits.MakeHudPill(transform, "StarRibbon", new Vector2(0f, 1f),
                new Vector2(522f, TopRowY), new Vector2(260f, 82f),
                "lobby_star", "0", 40,
                out starLabel, out starIcon, Ui3DKits.HudInk,
                "hud_currency_tray", legacyPill, legacyStar);
            Ui3DKits.AddSoftShadow(starRibbon, new Vector2(0f, -5f), new Color(0.28f, 0.22f, 0.16f, 0.26f));
        }

        static void StripOutline(Graphic g)
        {
            if (g == null) return;
            var ol = g.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
        }

        void BuildWingIcons(GameDatabase db)
        {
            var sides = new List<HomeSideEntry>(6);
            for (int i = 0; i < 3; i++)
            {
                sides.Add(MakeWingEntry(LeftIds[i], LeftNames[i], LeftIconKeys[i],
                    LegacySideSprite(db, LeftIds[i]),
                    new Vector2(0f, 0.5f), new Vector2(WingOffsetX, SideYs[i])));

                sides.Add(MakeWingEntry(RightIds[i], RightNames[i], RightIconKeys[i],
                    LegacySideSprite(db, RightIds[i]),
                    new Vector2(1f, 0.5f), new Vector2(-WingOffsetX, SideYs[i])));
            }
            sideButtons = sides.ToArray();
        }

        HomeSideEntry MakeWingEntry(string id, string caption, string iconKey, Sprite legacyFallback,
            Vector2 anchor, Vector2 offset)
        {
            var size = new Vector2(160f, 174f);
            RectTransform cell = UiKit.Rect(transform, "Side_" + id, anchor, offset, size);
            // 透明触控底板：彻底移除旧米色方块底板，让 3D 精雕图标直接悬浮在阳光精品屋中！
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            var btn = cell.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, .91f);

            Image icon = UiKit.Icon(cell, "Icon", Ui3DKits.GetSprite(iconKey) ?? legacyFallback,
                new Vector2(.5f, .5f), new Vector2(0f, 20f), Vector2.one * WingIconSize);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -7f), new Color(0.42f, 0.24f, 0.22f, 0.34f));

            // 精致深梅子圆角文字胶囊标签（紧贴 3D 图标下方，完全复刻 Scheme A 商业视觉标杆）
            RectTransform pillRt = UiKit.Rect(cell, "LabelPill", new Vector2(.5f, .5f),
                new Vector2(0f, -52f), new Vector2(142f, 44f));
            var pillImg = pillRt.gameObject.AddComponent<Image>();
            pillImg.raycastTarget = false;
            Ui3DKits.ApplySprite(pillImg, "sunlit_wing_pill", new Vector2(142f, 44f), null, preserveAspect: false);

            Text label = Ui3DKits.MakeText(pillRt, "Label", caption, new Vector2(.5f, .5f),
                new Vector2(0f, 2f), new Vector2(134f, 40f), 28, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            return new HomeSideEntry
            {
                id = id,
                caption = caption,
                button = btn,
                icon = icon,
                label = label,
            };
        }

        void BuildBottomThumbZone(GameDatabase db)
        {
            // Tier-1 手绘奶霜 Q 弹 3D 玩具主按钮：厚实奶白陶瓷软壳 × 翡翠/珊瑚果冻芯 + 同源奶白可可收藏徽章
            Sprite legacyStart = db != null ? db.btnHomeStart : UiKit.SpriteOf(Chip.Teal);
            startButton = Ui3DKits.MakeJellyButton(transform, "Cta_Start", "hero_btn_emerald", "开始第 1 关",
                new Vector2(0.5f, 0f), new Vector2(0f, 334f), new Vector2(548f, 168f),
                56, Color.white, outlineText: true, pressedScale: 0.94f, legacyFallback: legacyStart);
            if (startButton.targetGraphic is Image startImg) startImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(startButton.targetGraphic, new Vector2(0f, -10f), new Color(0.24f, 0.16f, 0.12f, 0.34f));
            var startLbl = startButton.GetComponentInChildren<Text>();
            if (startLbl != null)
                startLbl.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            if (startButton.GetComponent<Ui3DBreathe>() == null)
                startButton.gameObject.AddComponent<Ui3DBreathe>();

            Sprite legacyDress = db != null ? db.btnHomeDress : UiKit.SpriteOf(Chip.Pink);
            dressButton = Ui3DKits.MakeJellyButton(transform, "Cta_Dress", "hero_btn_rose", "装扮",
                new Vector2(.5f, 0f), new Vector2(0f, 152f), new Vector2(432f, 142f),
                46, Color.white, outlineText: true, pressedScale: .94f, legacyFallback: legacyDress);
            if (dressButton.targetGraphic is Image dressImg) dressImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(dressButton.targetGraphic, new Vector2(0f, -8f), new Color(0.30f, 0.14f, 0.16f, 0.32f));
            var dressLbl = dressButton.GetComponentInChildren<Text>();
            if (dressLbl != null)
            {
                dressLbl.rectTransform.sizeDelta = new Vector2(200f, 70f);
                dressLbl.rectTransform.anchoredPosition = new Vector2(44f, 4f);
            }
            var hanger = UiKit.Icon(dressButton.transform, "Hanger", Ui3DKits.GetSprite("berry_hanger"),
                Vector2.one * .5f, new Vector2(-62f, 5f), Vector2.one * 74f);
            hanger.preserveAspect = true;
            hanger.raycastTarget = false;

            // 精致香槟金边可可丝绒收藏进度徽章（紧贴装扮按钮底部正中，与顶栏货币栏 100% 同源材质！）
            RectTransform progRt = UiKit.Rect(dressButton.transform, "ProgressPill", Vector2.one * .5f,
                new Vector2(0f, -62f), new Vector2(216f, 52f));
            progressPill = progRt.gameObject.AddComponent<Image>();
            Ui3DKits.ApplySprite(progressPill, "hud_currency_tray", new Vector2(216f, 52f), null, preserveAspect: false);
            progressPill.raycastTarget = false;
            Ui3DKits.AddSoftShadow(progressPill, new Vector2(0f, -4f), new Color(0.28f, 0.15f, 0.12f, 0.30f));

            progressLabel = Ui3DKits.MakeText(progressPill.transform, "Progress", "", Vector2.one * .5f,
                new Vector2(0f, 2f), new Vector2(198f, 40f), 27, Ui3DKits.HudInk, TextAnchor.MiddleCenter,
                withOutline: false);
            progressLabel.raycastTarget = false;

            // GM / 重置按钮仅开发态显示，绝不与进度胶囊重叠
            gmButton = Ui3DKits.MakeJellyButton(transform, "Btn_GM", "sunlit_wing_pill", "GM",
                new Vector2(0f, 0f), new Vector2(80f, 52f), new Vector2(116f, 52f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);
            wipeButton = Ui3DKits.MakeJellyButton(transform, "Btn_Wipe", "sunlit_wing_pill", "重置",
                new Vector2(1f, 0f), new Vector2(-80f, 52f), new Vector2(116f, 52f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);
        }

        void BuildToast()
        {
            toastPill = Ui3DKits.MakeCreamCard(transform, "ToastPill", new Vector2(0.5f, 0f),
                new Vector2(0f, 486f), new Vector2(640f, 68f), slotStyle: false);
            toastLabel = Ui3DKits.MakeText(toastPill.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(600f, 56f), Ui3DKits.T3, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastPill.gameObject.SetActive(false);
        }

        /// <summary>
        /// 兼容旧 HomeScreen.prefab 实例化与新 3D Assemble：
        /// 若检测到旧 2D 预制体结构，自动重建为全 3D 休闲 HUD，彻底杜绝旧 UI 残留。
        /// </summary>
        public void ApplyChromeLayout()
        {
            if (!builtUi3D)
            {
                RebuildFromLegacy(UiKit.Skin);
                return;
            }

            // Keep the play action close to the runway on tall devices.
            float lift = Mathf.Clamp((ScreenFit.CanvasH - ScreenFit.DesignH) * .15f, 0f, 64f);
            if (startButton) ((RectTransform)startButton.transform).anchoredPosition = new Vector2(0f, 330f + lift);
            if (dressButton) ((RectTransform)dressButton.transform).anchoredPosition = new Vector2(0f, 152f + lift * .65f);
            if (toastPill) toastPill.rectTransform.anchoredPosition = new Vector2(0f, 466f + lift);

            HideNamed("Title");
            HideNamed("Gear");
            if (gearButton != null)
                gearButton.gameObject.SetActive(false);

            EnsureShare(UiKit.Skin);
            RefreshGm();
            SyncStarsFromApp();
        }

        void RebuildFromLegacy(GameDatabase db)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                UiKit.Discard(child);
            }
            dollSlot = null;
            starLabel = null;
            energyLabel = null;
            energyIcon = null;
            energyFill = null;
            progressLabel = null;
            toastLabel = null;
            startButton = null;
            dressButton = null;
            gearButton = null;
            wipeButton = null;
            gmButton = null;
            energyPlus = null;
            shareButton = null;
            shareLabel = null;
            sideButtons = null;
            profileButton = null;
            starRibbon = null;
            progressPill = null;
            toastPill = null;

            BuildChildren(db);
        }

        /// <summary>
        /// 绑定人偶舞台槽位。在 3D 精品屋模式下（frame.Find("Backdrop") 不存在或已禁用）安全保持透明前景槽位，
        /// 绝不盖任何不透明 2D 幕布。
        /// </summary>
        public void BindStage(RectTransform frame)
        {
            if (dollSlot == null) return;
            if (frame == null)
            {
                ConfigureDefaultDollSlot();
                return;
            }

            Transform bgT = frame.Find("Backdrop");
            Image bgImg = bgT != null ? bgT.GetComponent<Image>() : null;
            bool legacy2DBackdropActive = bgT != null && bgT.gameObject.activeSelf && bgImg != null && bgImg.enabled;
            if (!legacy2DBackdropActive)
            {
                if (dollSlot.parent != transform)
                    dollSlot.SetParent(transform, false);
                dollSlot.SetAsFirstSibling();
                ConfigureDefaultDollSlot();
                return;
            }

            var bg = (RectTransform)bgT;
            bg.anchorMin = new Vector2(0.5f, 0.5f);
            bg.anchorMax = new Vector2(0.5f, 0.5f);
            bg.pivot = new Vector2(0.5f, 0.5f);
            bg.anchoredPosition = Vector2.zero;
            bgImg.preserveAspect = false;

            var fitter = bg.GetComponent<AspectRatioFitter>();
            if (fitter == null)
                fitter = bg.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = StageAspect;

            dollSlot.SetParent(bg, false);
            float h = DollHeightFrac;
            float w = h * PortraitAspect / StageAspect;
            dollSlot.pivot = new Vector2(0.5f, 0f);
            dollSlot.anchorMin = new Vector2(0.5f - w * 0.5f, StagePodiumY);
            dollSlot.anchorMax = new Vector2(0.5f + w * 0.5f, StagePodiumY + h);
            dollSlot.offsetMin = Vector2.zero;
            dollSlot.offsetMax = Vector2.zero;
            dollSlot.anchoredPosition = Vector2.zero;
        }

        public void Wire(UnityAction onStart, UnityAction onDress, UnityAction onEnergyPlus,
            UnityAction onWipe, UnityAction onGm, Action<string, string> onSide)
        {
            Bind(startButton, onStart);
            Bind(dressButton, onDress);
            Bind(energyPlus, onEnergyPlus);
            Bind(wipeButton, onWipe);
            Bind(gmButton, onGm);
            if (sideButtons == null) return;
            for (int i = 0; i < sideButtons.Length; i++)
            {
                HomeSideEntry entry = sideButtons[i];
                if (entry == null || entry.button == null) continue;
                string id = entry.id;
                string title = entry.Caption;
                Bind(entry.button, () => onSide?.Invoke(id, title));
            }
        }

        static void Bind(Button button, UnityAction action)
        {
            Sfx.BindClick(button, action);
        }

        public void RefreshGm() => EnsureGmButton();

        void EnsureGmButton()
        {
            bool show = WxBridge.AllowGm;
            if (wipeButton != null)
                wipeButton.gameObject.SetActive(show);
            if (gmButton != null)
                gmButton.gameObject.SetActive(show);
        }

        public void SetStartCaption(string caption)
        {
            if (startButton == null) return;
            Text label = startButton.GetComponentInChildren<Text>();
            if (label == null) return;
            string formatted = caption ?? "开始游戏";
            if (formatted.StartsWith("第", StringComparison.Ordinal) && !formatted.StartsWith("开始", StringComparison.Ordinal))
                formatted = "开始" + formatted;
            label.text = formatted;
            label.fontSize = formatted.Length > 7 ? 52 : 60;
            StripOutline(label);
            Ui3DKits.AddSoftShadow(label, new Vector2(0f, -4f), new Color32(28, 108, 36, 235));
        }

        public void SetEnergy(int current, int max)
        {
            if (energyLabel != null)
                energyLabel.text = current + "/" + max;
            SyncStarsFromApp();
        }

        public void SetStars(int stars)
        {
            if (starLabel != null)
                starLabel.text = Mathf.Max(0, stars).ToString();
        }

        void SyncStarsFromApp()
        {
            if (starLabel == null) return;
            if (cachedApp == null)
                cachedApp = GetComponentInParent<App>();
            if (cachedApp != null && cachedApp.Wardrobe != null)
                starLabel.text = cachedApp.Wardrobe.Stars.ToString();
        }

        /// <summary>分享领道具暂关；如旧预制残留该按钮直接隐藏。</summary>
        public void EnsureShare(GameDatabase db)
        {
            if (shareButton == null)
            {
                Transform existing = transform.Find("Btn_分享得道具");
                if (existing != null)
                    shareButton = existing.GetComponent<Button>();
            }
            if (shareButton != null)
                shareButton.gameObject.SetActive(false);
        }

        public void SetSideBadge(string id, bool showDot, string countText = null)
        {
            if (sideButtons == null) return;
            for (int i = 0; i < sideButtons.Length; i++)
            {
                HomeSideEntry entry = sideButtons[i];
                if (entry == null || entry.id != id || entry.button == null) continue;
                Ui3DKits.ApplyBadge(entry.button.transform, showDot, countText, new Vector2(string.IsNullOrEmpty(countText) ? 63f : 44f, 70f));
            }
        }

        public void SetDressBadge(bool showDot)
        {
            if (dressButton == null) return;
            Ui3DKits.ApplyBadge(dressButton.transform, showDot, null, new Vector2(190f, 52f));
        }

        public void ShowToast(string message)
        {
            if (toastLabel == null) return;
            bool show = !string.IsNullOrEmpty(message);
            toastLabel.text = message ?? "";
            if (toastPill != null)
            {
                toastPill.gameObject.SetActive(show);
                if (show) toastPill.transform.SetAsLastSibling();
            }
            else
            {
                toastLabel.gameObject.SetActive(show);
            }
        }

        void HideNamed(string child)
        {
            Transform found = transform.Find(child);
            if (found != null)
                found.gameObject.SetActive(false);
        }

        static Sprite LegacySideSprite(GameDatabase db, string id)
        {
            if (db == null) return null;
            switch (id)
            {
                case "circle": return db.iconHomeCircle;
                case "rank": return db.iconHomeRank;
                case "checkin": return db.iconHomeCheckin;
                case "workshop": return db.iconHomeWorkshop;
                case "quest": return db.iconHomeQuest;
                case "event": return db.iconHomeEvent;
                default: return null;
            }
        }
    }

    [Serializable]
    public class HomeSideEntry
    {
        public string id;
        public string caption;
        public Button button;
        public Image icon;
        public Text label;

        public string Caption => !string.IsNullOrEmpty(caption) ? caption
            : label != null ? label.text : "";
    }
}
