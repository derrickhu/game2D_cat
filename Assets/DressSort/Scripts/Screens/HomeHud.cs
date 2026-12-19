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
        public Text energyLabel;
        public Image energyIcon;
        public Image energyFill;
        public Text progressLabel;
        public Text toastLabel;
        public Button startButton;
        public Button dressButton;
        public Button gearButton;
        public Button versionButton;
        public Text playerCode;
        public Button gmButton;
        public Button energyPlus;
        public Button shareButton;
        public Text shareLabel;
        public HomeSideEntry[] sideButtons;

        // Phase 0 3D Casual HUD 扩展引用
        public Button profileButton;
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
        const float WingIconSize = 140f;
        const float TopRowY = -64f;
        const float StagePodiumY = 0.258f;
        const float DollHeightFrac = 0.42f;
        const float PortraitAspect = 864f / 1084f;
        const float StageAspect = 1080f / 1920f;

        bool builtUi3D;
        Image energyPlate;
        ButtonWalletView buttonWallet;

        internal RectTransform ButtonTarget => buttonWallet?.Icon.rectTransform;
        public void SetButtonBalance(int amount) => buttonWallet.SetBalance(amount);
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

            BuildCatInteraction();
            BuildTopBar(db);
            BuildWingIcons(db);
            BuildBottomThumbZone(db);
            BuildToast();
            EnsureGmButton();
        }

        // 人物轻点和拖动都由舞台接收，透明按钮会截断身体区域的拖动。
        internal void OnDollTapped()
        {
            DismissTapHint();
            HeroStageSingleton.Instance?.PlayTwirlAndSmile();
            Sfx.Play(SfxId.Heart);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            SpawnStageHeartPop(new Vector2(150f, 220f), true);
        }

        void BuildCatInteraction()
        {
            Button catBtn = MakeStageHotzone("CatTapZone", new Vector2(0.5f, 0.5f), new Vector2(310f, -132f), new Vector2(224f, 268f));
            catBtn.onClick.AddListener(() =>
            {
                DismissTapHint();
                HeroStageSingleton.Instance?.PlayCatTapJoy();
                Sfx.Play(SfxId.Kitten);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                SpawnStageHeartPop(new Vector2(280f, 5f), false);
            });

            if (!homeTapHintDismissed)
            {
                // Keep the hint below both ears. Let taps on it reach the same button.
                tapHintBubble = UiKit.Rect(catBtn.transform, "TapHintBubble", new Vector2(0.5f, 0.5f),
                    new Vector2(-12f, -170f), new Vector2(180f, 52f));
                Image bg = tapHintBubble.gameObject.AddComponent<Image>();
                Ui3DKits.ApplySprite(bg, "hud_currency_tray", new Vector2(174f, 52f), null, preserveAspect: false);
                bg.raycastTarget = true;
                Ui3DKits.AddSoftShadow(bg, new Vector2(0f, -4f), new Color(0.10f, 0.17f, 0.42f, 0.24f));
                Text lbl = Ui3DKits.MakeBodyText(tapHintBubble, "Txt", "点我互动", Vector2.one * 0.5f,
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
            // 两种资源同排，右侧留给微信胶囊。
            profileButton = null;

            Sprite legacyEnergyIcon = db != null ? db.iconHomeEnergy : null;
            Sprite legacyPill = db != null ? db.btnGameSteps : null;
            energyPlate = Ui3DKits.MakeHudPill(transform, "EnergyPill", new Vector2(0f, 1f),
                new Vector2(188f, TopRowY), new Vector2(284f, 82f),
                "lobby_energy", "5/5", 40,
                out energyLabel, out energyIcon, Ui3DKits.HudInk,
                "hud_currency_tray", legacyPill, legacyEnergyIcon);
            energyLabel.rectTransform.anchoredPosition = new Vector2(128f, 1f);
            Ui3DKits.AddSoftShadow(energyPlate, new Vector2(0f, -5f), new Color(0.10f, 0.17f, 0.42f, 0.26f));

            // 蓝色操作键与旁边圆形绿纽扣区分，沿用关卡按钮的立体底和白字。
            energyPlus = Ui3DKits.MakeJellyButton(transform, "EnergyPlus", "soft_bar_blue", "+",
                new Vector2(0f, 1f), new Vector2(314f, TopRowY), new Vector2(72f, 72f),
                58, Color.white, pressedScale: .92f);
            Ui3DKits.AddSoftShadow(energyPlus.targetGraphic, Vector2.down * 5, new Color(.14f, .28f, .56f, .30f));
            buttonWallet = new ButtonWalletView(transform, new Vector2(0, 1), new Vector2(519f, TopRowY));
        }

        void BuildWingIcons(GameDatabase db)
        {
            var sides = new List<HomeSideEntry>(6);
            for (int i = 0; i < 3; i++)
            {
                if (DouyinBridge.IsDouyin && LeftIds[i] == "circle")
                {
                    sidebar = MakeWingEntry("sidebar", "侧边栏", "atelier_gift", null,
                        new Vector2(0, .5f), new Vector2(WingOffsetX, SideYs[i]));
                    sides.Add(sidebar);
                    sides.Add(MakeWingEntry("desktop", "桌面", "lobby_cat", null,
                        new Vector2(1, .5f), new Vector2(-WingOffsetX, -118)));
                }
                else
                    sides.Add(MakeWingEntry(LeftIds[i], LeftNames[i], LeftIconKeys[i],
                        LegacySideSprite(db, LeftIds[i]),
                        new Vector2(0f, .5f), new Vector2(WingOffsetX, SideYs[i])));

                sides.Add(MakeWingEntry(RightIds[i], RightNames[i], RightIconKeys[i],
                    LegacySideSprite(db, RightIds[i]),
                    new Vector2(1f, 0.5f), new Vector2(-WingOffsetX, SideYs[i])));
            }
            var studio = MakeWingEntry("studio", "扭蛋", "berry_gift", null,
                new Vector2(0,.5f), new Vector2(WingOffsetX,-118f));
            studio.icon.sprite = StudioArt.Get(StudioArt.Machine);
            studio.icon.rectTransform.sizeDelta = Vector2.one * 170;
            var flag = studio.button.transform.Find("LabelPill").GetComponent<Image>();
            Ui3DKits.ApplySprite(flag,"soft_bar_rose",new Vector2(180,66),null,false);
            sides.Add(studio);
            studioIcon = studio.icon.rectTransform;
            sideButtons = sides.ToArray();
            if (sidebar != null)
            {
                studioSlot = (RectTransform)studio.button.transform;
                SyncDouyinEntries();
            }
        }

        HomeSideEntry sidebar;
        RectTransform studioSlot;

        public void SyncDouyinEntries()
        {
            if (sidebar == null || !studioSlot) return;
            bool supported = DouyinBridge.SidebarSupported;
            sidebar.button.gameObject.SetActive(supported);
            studioSlot.anchoredPosition = new Vector2(WingOffsetX, supported ? -118 : SideYs[2]);
        }

        RectTransform studioIcon;
        bool highlighted;
        public void HighlightStudio()
        {
            if(highlighted||!studioIcon)return;
            highlighted=true;
            StartCoroutine(PopStudio());
        }

        IEnumerator PopStudio()
        {
            yield return new WaitForSecondsRealtime(.35f);
            for(float t=0;t<.95f;t+=Time.unscaledDeltaTime)
            {
                float p=t/.95f;
                float k=Mathf.Abs(Mathf.Sin(p*2*Mathf.PI))*(1-.62f*p);
                studioIcon.localScale=Vector3.one*(1+.14f*k);
                studioIcon.localRotation=Quaternion.Euler(0,0,Mathf.Sin(p*4*Mathf.PI)*8*k);
                yield return null;
            }
            ResetStudioIcon();
        }
        public void ResetStudioIcon()
        {
            if(!studioIcon)return;
            studioIcon.localRotation=Quaternion.identity;
            studioIcon.localScale=Vector3.one;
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
                new Vector2(.5f, .5f), new Vector2(0f, 24f), Vector2.one * WingIconSize);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -7f), new Color(0.10f, 0.17f, 0.42f, 0.34f));

            // 精致蓝莓色圆角文字胶囊标签（紧贴 3D 图标下方，完全复刻 Scheme A 商业视觉标杆）
            RectTransform pillRt = UiKit.Rect(cell, "LabelPill", new Vector2(.5f, .5f),
                new Vector2(0f, -60f), new Vector2(164f, 56f));
            var pillImg = pillRt.gameObject.AddComponent<Image>();
            pillImg.raycastTarget = false;
            Ui3DKits.ApplySprite(pillImg, "sunlit_wing_pill", new Vector2(164f, 56f), null, preserveAspect: false);

            Text label = Ui3DKits.MakeText(pillRt, "Label", caption, new Vector2(.5f, .5f),
                new Vector2(0f, 2f), new Vector2(158f, 50f), 34, Color.white, TextAnchor.MiddleCenter, withOutline: false);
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
            // Tier-1 青柠主按钮、莓粉装扮与白瓷进度牌
            Sprite legacyStart = db != null ? db.btnHomeStart : UiKit.SpriteOf(Chip.Teal);
            startButton = Ui3DKits.MakeJellyButton(transform, "Cta_Start", "hero_btn_emerald", "开始第 1 关",
                new Vector2(0.5f, 0f), new Vector2(0f, 334f), new Vector2(648f, 192f),
                72, Color.white, outlineText: true, pressedScale: 0.94f, legacyFallback: legacyStart);
            if (startButton.targetGraphic is Image startImg) startImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(startButton.targetGraphic, new Vector2(0f, -10f), new Color(0.10f, 0.17f, 0.42f, 0.34f));
            var startLbl = startButton.GetComponentInChildren<Text>();
            if (startLbl != null)
                startLbl.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            if (startButton.GetComponent<Ui3DBreathe>() == null)
                startButton.gameObject.AddComponent<Ui3DBreathe>();

            Sprite legacyDress = db != null ? db.btnHomeDress : UiKit.SpriteOf(Chip.Pink);
            dressButton = Ui3DKits.MakeJellyButton(transform, "Cta_Dress", "hero_btn_rose", "装扮",
                new Vector2(.5f, 0f), new Vector2(0f, 152f), new Vector2(432f, 142f),
                52, Color.white, outlineText: true, pressedScale: .94f, legacyFallback: legacyDress);
            if (dressButton.targetGraphic is Image dressImg) dressImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(dressButton.targetGraphic, new Vector2(0f, -8f), new Color(0.10f, 0.17f, 0.42f, 0.32f));
            var dressLbl = dressButton.GetComponentInChildren<Text>();
            if (dressLbl != null)
            {
                dressLbl.rectTransform.sizeDelta = new Vector2(200f, 70f);
                dressLbl.rectTransform.anchoredPosition = new Vector2(44f, 4f);
            }
            var hanger = UiKit.Icon(dressButton.transform, "Hanger", Ui3DKits.GetSprite("berry_hanger"),
                Vector2.one * .5f, new Vector2(-69f, 6f), Vector2.one * 84f);
            hanger.preserveAspect = true;
            hanger.raycastTarget = false;

            // 精致白瓷收藏进度徽章（紧贴装扮按钮底部正中，与顶栏货币栏 100% 同源材质！）
            RectTransform progRt = UiKit.Rect(dressButton.transform, "ProgressPill", Vector2.one * .5f,
                new Vector2(0f, -62f), new Vector2(216f, 52f));
            progressPill = progRt.gameObject.AddComponent<Image>();
            Ui3DKits.ApplySprite(progressPill, "hud_currency_tray", new Vector2(216f, 52f), null, preserveAspect: false);
            progressPill.raycastTarget = false;
            Ui3DKits.AddSoftShadow(progressPill, new Vector2(0f, -4f), new Color(0.10f, 0.17f, 0.42f, 0.30f));

            progressLabel = Ui3DKits.MakeText(progressPill.transform, "Progress", "", Vector2.one * .5f,
                new Vector2(0f, 2f), new Vector2(202f, 46f), 31, Ui3DKits.HudInk, TextAnchor.MiddleCenter,
                withOutline: false);
            progressLabel.raycastTarget = false;

            gmButton = Ui3DKits.MakeJellyButton(transform, "Btn_GM", "soft_bar_blue", "GM",
                Vector2.zero, new Vector2(102f, 74f), new Vector2(148f, 82f),
                38, Color.white, pressedScale: 0.93f);
            gmButton.gameObject.SetActive(false);
            var corner = Vector2.right;
            versionButton = UiKit.HitArea(transform, "AccountVersion", corner,
                new Vector2(-114, 60), new Vector2(202, 82), () => {});
            var ink = new Color32(52,68,136,255);
            UiKit.Label(versionButton.transform,"Version", Gp.PublishSdk.AppVersionInfo.ShortDisplay,
                Vector2.one*.5f, Vector2.zero, new Vector2(194, 54), 27, ink);
            var copyId = UiKit.HitArea(transform,"CopyId",corner,new Vector2(-362,60),new Vector2(276,82),
                () =>
                {
                    if (DouyinBridge.IsDouyin) DouyinBridge.CopyText(GmAccess.PlayerCode);
                    else Gp.PublishSdk.WxClipboard.Copy(GmAccess.PlayerCode,
                        () => ShowToast("已复制玩家 ID"), () => ShowToast("复制失败，请重试"));
                });
            playerCode = UiKit.Label(copyId.transform,"AccountCode","",Vector2.one*.5f,
                Vector2.zero,new Vector2(286,64),26,ink,TextAnchor.MiddleRight);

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
        }

        void RebuildFromLegacy(GameDatabase db)
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                UiKit.Discard(child);
            }
            dollSlot = null;
            energyLabel = null;
            energyIcon = null;
            energyFill = null;
            progressLabel = null;
            toastLabel = null;
            startButton = null;
            dressButton = null;
            gearButton = null;
            versionButton = null;
            gmButton = null;
            energyPlus = null;
            shareButton = null;
            shareLabel = null;
            sideButtons = null;
            profileButton = null;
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
            UnityAction onVersion, UnityAction onGm, Action<string, string> onSide)
        {
            Bind(startButton, onStart);
            Bind(dressButton, onDress);
            var wallet = buttonWallet.Icon.transform.parent;
            UiKit.HitArea(wallet,"OpenStudio",Vector2.one*.5f,Vector2.zero,new Vector2(252,90),
                ()=>onSide?.Invoke("studio","扭蛋"));
            Bind(energyPlus, onEnergyPlus);
            Bind(versionButton, onVersion);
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
            if (playerCode != null) playerCode.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(GmAccess.PlayerCode));
            if (playerCode != null)
                playerCode.text = string.IsNullOrEmpty(GmAccess.PlayerCode) ? "" : "ID  " + GmAccess.PlayerCode;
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
            label.fontSize = formatted.Length > 7 ? 64 : 76;
            Ui3DKits.ApplyCandyText(label, Ui3DKits.StrokeEmerald, 3.8f, bottomLip: 1.16f);
        }

        public void SetEnergy(int current, int max)
        {
            if (energyLabel != null)
                energyLabel.text = current + "/" + max;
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
