using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 0 全 3D 局内关卡 HUD：
    /// - 极简通透顶栏（左 84px 暂停钮、第 N 关皇冠胶囊、步数宝石胶囊 + <=5 步琥珀脉动与滑出翡翠 +5步视频胶囊，严格避让微信右上胶囊）；
    /// - 屏幕中景 100% 透明开放，让 3D 精品衣柜架、3D 挂裙与 3D 柔光展示圆台无遮挡呈现；
    /// - 底部高光泽 3D 糖果道具坞（交换 / 撤回 / 随机），严格遵守「有库存深梅红计数章（0 视频标）vs 0 库存翡翠绿底座 + 白金播放标」二元状态；
    /// - 右下 3D 黄铜临时挂钩立架下方配备清爽非遮挡 3D 标签胶囊（免费解锁 / 点此暂存 / 点此取回 / 点此互换）。
    /// 完整保留 GamePanel / BoardView 所需的公开字段与方法签名。
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        public const int MaxHangers = 8;
        public const float RodFromTop = 392f;
        public const float HangerWidth = 152f;
        public const float HangerHeight = 104f;
        public const float RodClearance = 40f;

        const float TopRowY = -62f;
        const float BaseTrayTop = 296f;
        const float BaseDockY = 142f;
        const float ToolSize = 186f;
        const float ToolSpreadX = 256f;
        const float HookPillOffsetY = -82f;
        const float HookPillHalfH = 29f;

        static readonly Color Cocoa = Ui3DKits.Cocoa;
        static readonly Color StepsWarnInk = Ui3DKits.AmberWarn;
        static readonly Color StepsWarnPlateTint = new Color32(0xFF, 0xCC, 0x7A, 0xFF);

        // ------------------------------------------------------------ 公开字段（向后兼容 GamePanel / BoardView）
        public Image backdrop;
        public Image rod;
        public RectTransform topBar;
        public Image gear;
        public Text levelLabel;
        public Image stepsPlate;
        public Text movesLabel;
        public RectTransform boardRoot;
        public Image[] hangers = new Image[MaxHangers];
        public RectTransform holdSlot;
        public Sprite laneSolved;
        public Sprite checkSolved;
        public Sprite sparkleSprite;
        public Sprite parcelSprite;
        public Sprite coverSprite;
        public Sprite tagSprite;
        public Sprite lockSprite;
        public Sprite keySprite;
        public Sprite alarmSprite;
        public Sprite bubbleSprite;
        public Image tray;
        public Button swapButton;
        public Button undoButton;
        public Button shuffleButton;
        public Text swapCount;
        public Text shuffleCount;
        public Text toastLabel;

        public RectTransform pauseLayer;
        public Button resumeButton;
        public Button restartButton;
        public Button mapButton;
        public Button clearButton;
        public Button stepsAdButton;
        public RectTransform failLayer;
        public Button failAdButton;
        public Button failRestartButton;
        public Button failHomeButton;

        public RectTransform hookSlot;
        public Button hookButton;
        public Image hookFace;
        public Image hookHanger;
        public Image hookAdPill;
        public Text hookCaption;

        // Phase 0.6 默认开启明亮开放的绘本精品屋 2.5D 棋盘（底图/木杆/木衣架/蕾丝粉毯），同时保留全部高光泽 3D Ui3DCore HUD
        public bool Use3DBoardChrome = false;
        public Image levelPill;
        public Image toastPill;

        Image swapFace;
        Image shuffleFace;
        Image undoFace;
        Text swapCaption;
        Text shuffleCaption;
        Image swapBadgeBg;
        Image shuffleBadgeBg;
        Image swapAdMark;
        Image shuffleAdMark;
        Image hookAdIcon;
        Image hookStandIcon;
        Image stepsIcon;
        Image levelCrownIcon;
        Color stepsPlateRestColor = Color.white;
        Text failTitle;
        Text failBody;

        bool swapArmed;
        int lastSwapCount = 1;
        int lastShuffleCount = 1;
        int lastSteps = -1;
        float currentTrayTop = BaseTrayTop;
        float currentDockY = BaseDockY;
        float lastHookAnchorY = -1f;
        Coroutine stepsAdPulse;
        Coroutine toastRoutine;
        Coroutine stepsRoutine;

        public static GameHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("GameScreen", typeof(RectTransform), typeof(GameHud));
            go.transform.SetParent(parent, false);
            Ui3DKits.Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<GameHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            // 明亮开放的绘本精品屋底图（默认开启；3D 棋盘模式才隐藏）
            backdrop = UiKit.Backdrop(transform, db != null ? db.BoardBgFor(1) : null);
            backdrop.preserveAspect = false;
            backdrop.raycastTarget = false;
            backdrop.enabled = !Use3DBoardChrome;
            backdrop.gameObject.SetActive(!Use3DBoardChrome);

            rod = UiKit.Icon(transform, "Rod", db != null ? db.BoardRodFor(1) : null, new Vector2(0.5f, 1f),
                new Vector2(0f, -RodFromTop + 4f), new Vector2(1010f, 84f));
            rod.preserveAspect = false;
            rod.raycastTarget = false;
            rod.enabled = !Use3DBoardChrome && rod.sprite != null;
            rod.gameObject.SetActive(!Use3DBoardChrome);

            // 底部粉色蕾丝托盘置于 boardRoot 之前，让飞裙/手持裙/临时挂钩盖在花边之上，道具按钮盖在托盘之上
            BuildTrayBackdrop(db);

            boardRoot = UiKit.Stretch(transform, "Board");

            hangers = new Image[MaxHangers];
            Sprite hangerSprite = db != null ? db.BoardHangerFor(1) : null;
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Hanger_" + i, hangerSprite,
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(HangerWidth, HangerHeight));
                hangers[i].rectTransform.pivot = new Vector2(0.5f, 1f);
                hangers[i].gameObject.SetActive(false);
            }
            if (!Use3DBoardChrome)
                LayoutHangers(5);

            laneSolved = db != null ? db.boardLaneSolved : null;
            checkSolved = db != null ? db.boardCheckSolved : null;
            sparkleSprite = db != null ? db.rewardSparkle : null;
            BindMechanics(db);

            // 手持裙位（居中粉色蕾丝椭圆地毯上）+ 临时挂钩位（地毯右侧）
            holdSlot = UiKit.Rect(boardRoot, "Hold", new Vector2(0.5f, 0f),
                new Vector2(-56f, BaseTrayTop + 184f), new Vector2(260f, 260f));
            EnsureHook(db);

            BuildBoosterDock(db);

            BuildTopBar(db);
            BuildToast();
            BuildPause(db);
            Set3DBoardChrome(Use3DBoardChrome);
        }

        void BuildTrayBackdrop(GameDatabase db)
        {
            Sprite panelSp = db != null ? db.dressupPanel : (UiKit.Skin != null ? UiKit.Skin.dressupPanel : null);
            tray = UiKit.Icon(transform, "Tray", panelSp, new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 860f));
            var rect = tray.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, BaseTrayTop);
            rect.sizeDelta = new Vector2(0f, 860f);
            tray.preserveAspect = false;
            tray.color = Color.white;
            tray.raycastTarget = !Use3DBoardChrome;
            tray.enabled = !Use3DBoardChrome && tray.sprite != null;
            tray.gameObject.SetActive(!Use3DBoardChrome);
        }

        /// <summary>切换开放 2.5D 绘本精品屋棋盘壳（false，默认）或全 3D 透明前景（true）。</summary>
        public void Set3DBoardChrome(bool on)
        {
            Use3DBoardChrome = on;
            if (backdrop != null)
            {
                backdrop.enabled = !on;
                backdrop.gameObject.SetActive(!on);
            }
            if (rod != null)
            {
                rod.enabled = !on && rod.sprite != null;
                rod.gameObject.SetActive(!on);
            }
            if (on && hangers != null)
            {
                for (int i = 0; i < hangers.Length; i++)
                {
                    if (hangers[i] != null)
                        hangers[i].gameObject.SetActive(false);
                }
            }
            if (tray != null)
            {
                if (!on && tray.sprite == null && UiKit.Skin != null)
                    tray.sprite = UiKit.Skin.dressupPanel;
                tray.gameObject.SetActive(!on);
                tray.enabled = !on && tray.sprite != null;
                tray.raycastTarget = !on;
                tray.color = on ? new Color(1f, 1f, 1f, 0f) : Color.white;
            }
            if (hookFace != null)
            {
                if (on)
                    hookFace.color = new Color(1f, 1f, 1f, 0f);
                else
                    Ui3DKits.ApplySprite(hookFace, Ui3DKits.Keys.CardSlot, hookFace.rectTransform.sizeDelta,
                        UiKit.Skin != null ? UiKit.Skin.dressupCard : null, preserveAspect: false);
            }
            if (hookHanger != null)
                hookHanger.gameObject.SetActive(!on);
            ApplyResponsiveDockLayout();
        }

        public void BindMechanics(GameDatabase db)
        {
            if (db == null) return;
            parcelSprite = db.gameParcel;
            coverSprite = db.gameDustCover;
            tagSprite = db.gameCoverTag;
            lockSprite = db.gameLock;
            keySprite = db.gameKey;
            alarmSprite = db.gameAlarm;
            bubbleSprite = db.gameBubble;
        }

        // ------------------------------------------------------------ 顶部极简通透栏（绝对避让微信胶囊）

        void BuildTopBar(GameDatabase db)
        {
            topBar = UiKit.Stretch(transform, "TopBar");

            // 全部顶栏主元件严格位于 x ∈ [24, 748]（右侧留白 332px = 30.8%，双分辨率 0 撞微信胶囊）
            // 1. 左侧暂停按钮 84x84px（x ∈ [24, 108]）
            RectTransform gearRect = UiKit.Rect(topBar, "Gear", new Vector2(0f, 1f),
                new Vector2(66f, TopRowY), new Vector2(84f, 84f));
            gear = gearRect.gameObject.AddComponent<Image>();
            gear.raycastTarget = true;
            Ui3DKits.ApplySprite(gear, Ui3DKits.Keys.BtnCocoa, new Vector2(84f, 84f),
                db != null ? db.btnGameGear : null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(gear, new Vector2(0f, -4f));
            Image pauseGlyph = UiKit.Icon(gearRect, "PauseIcon",
                Ui3DKits.GetSprite(Ui3DKits.Keys.IcoPause, false),
                new Vector2(0.5f, 0.5f), new Vector2(0f, 3f), new Vector2(46f, 46f));
            pauseGlyph.preserveAspect = true;
            pauseGlyph.raycastTarget = false;
            pauseGlyph.gameObject.SetActive(pauseGlyph.sprite != null);
            MakeHit(gear);
            Ui3DPressSquish.Attach(gear, 0.90f);

            // 2. 中左关卡皇冠胶囊 288x74px（x ∈ [122, 410]）
            Sprite legacyPill = db != null ? db.btnGameSteps : null;
            levelPill = Ui3DKits.MakeHudPill(topBar, "LevelPill", new Vector2(0f, 1f),
                new Vector2(266f, TopRowY), new Vector2(288f, 74f),
                Ui3DKits.Keys.IcoCrown, "第 1 关", Ui3DKits.T2,
                out levelLabel, out levelCrownIcon, Ui3DKits.CreamLight,
                Ui3DKits.Keys.PillHud, legacyPill);
            Ui3DKits.AddSoftShadow(levelPill, new Vector2(0f, -4f));
            levelLabel.resizeTextForBestFit = true;
            levelLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            levelLabel.resizeTextMaxSize = Ui3DKits.T2;

            // 3. 中右步数宝石胶囊 324x74px（x ∈ [424, 748]）
            stepsPlate = Ui3DKits.MakeHudPill(topBar, "Steps", new Vector2(0f, 1f),
                new Vector2(586f, TopRowY), new Vector2(324f, 74f),
                Ui3DKits.Keys.IcoSteps, "剩余 40 步", Ui3DKits.T2,
                out movesLabel, out stepsIcon, Ui3DKits.CreamLight,
                Ui3DKits.Keys.PillHud, legacyPill);
            Ui3DKits.AddSoftShadow(stepsPlate, new Vector2(0f, -4f));
            stepsPlateRestColor = stepsPlate != null ? stepsPlate.color : Color.white;
            movesLabel.resizeTextForBestFit = true;
            movesLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            movesLabel.resizeTextMaxSize = Ui3DKits.T2;

            clearButton = BuildClearButton(topBar, db);
            EnsureStepsAd(db);
        }

        /// <summary>GM 一键通关按钮，摆在右上胶囊正下方（y=-158）且在开发态才亮。</summary>
        public void EnsureClear(GameDatabase db)
        {
            if (clearButton == null)
                clearButton = BuildClearButton(topBar != null ? topBar : transform, db);
            RefreshGm();
        }

        public void RefreshGm()
        {
            if (clearButton != null)
                clearButton.gameObject.SetActive(WxBridge.AllowGm);
        }

        Button BuildClearButton(Transform parent, GameDatabase db)
        {
            Button btn = Ui3DKits.MakeJellyButton(parent, "ClearNow", Ui3DKits.Keys.BtnGold, "一键通关",
                new Vector2(1f, 1f), new Vector2(-118f, -158f), new Vector2(196f, 62f),
                Ui3DKits.T3, Cocoa, outlineText: false, pressedScale: 0.92f,
                legacyFallback: db != null ? db.rewardBtn : null);
            Ui3DKits.AddSoftShadow(btn.targetGraphic, new Vector2(0f, -4f));
            return btn;
        }

        /// <summary>步数胶囊正下方（x=586, y=-146）滑出翡翠绿 +5步视频胶囊，<=5 步才亮。</summary>
        public void EnsureStepsAd(GameDatabase db)
        {
            if (stepsAdButton != null) return;
            Transform parent = topBar != null ? topBar : transform;
            Transform existing = parent.Find("StepsAd");
            if (existing != null)
            {
                stepsAdButton = existing.GetComponent<Button>();
                if (stepsAdButton != null) return;
            }

            stepsAdButton = Ui3DKits.MakeJellyButton(parent, "StepsAd", Ui3DKits.Keys.BtnEmerald, "看视频 +5步",
                new Vector2(0f, 1f), new Vector2(586f, -146f), new Vector2(324f, 68f),
                Ui3DKits.T3, Color.white, leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 40f,
                outlineText: true, pressedScale: 0.93f, legacyFallback: AdButton.Face(db));
            Ui3DKits.AddSoftShadow(stepsAdButton.targetGraphic, new Vector2(0f, -4f));
            stepsAdButton.gameObject.SetActive(false);
        }

        public void SetStepsAd(bool show)
        {
            if (stepsAdButton == null) return;
            if (stepsAdButton.gameObject.activeSelf == show) return;
            stepsAdButton.gameObject.SetActive(show);
            UpdateToastY();
            if (stepsAdPulse != null)
                StopCoroutine(stepsAdPulse);
            stepsAdPulse = null;
            RectTransform rect = stepsAdButton.transform as RectTransform;
            if (rect != null)
            {
                rect.anchoredPosition = new Vector2(586f, -146f);
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
            }
            if (!show || !isActiveAndEnabled) return;
            stepsAdButton.transform.SetAsLastSibling();
            stepsAdPulse = StartCoroutine(SlideAndPulseStepsAd());
        }

        IEnumerator SlideAndPulseStepsAd()
        {
            RectTransform rect = stepsAdButton.transform as RectTransform;
            // 0.20s 平滑向下滑出
            float slide = 0f;
            const float slideDur = 0.20f;
            while (slide < slideDur && stepsAdButton != null && stepsAdButton.gameObject.activeSelf)
            {
                slide += Time.deltaTime;
                float k = Mathf.Clamp01(slide / slideDur);
                float ease = 1f - Mathf.Pow(1f - k, 3f);
                rect.anchoredPosition = new Vector2(586f, Mathf.Lerp(-108f, -146f, ease));
                yield return null;
            }
            if (rect != null)
                rect.anchoredPosition = new Vector2(586f, -146f);

            float t = 0f;
            while (stepsAdButton != null && stepsAdButton.gameObject.activeSelf)
            {
                t += Time.deltaTime;
                float beat = 0.5f + 0.5f * Mathf.Sin(t * 5.8f);
                float s = 1f + beat * 0.065f;
                rect.localScale = new Vector3(s, s, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 3.2f) * 1.8f);
                yield return null;
            }
            stepsAdPulse = null;
        }

        // ------------------------------------------------------------ 底部高光泽 3D 糖果道具坞

        void BuildBoosterDock(GameDatabase db)
        {
            swapButton = BuildBooster("交换", Ui3DKits.Keys.IcoSwap, -ToolSpreadX, true, db,
                out swapFace, out swapCaption, out swapBadgeBg, out swapCount, out swapAdMark);
            undoButton = BuildBooster("撤回", Ui3DKits.Keys.IcoUndo, 0f, false, db,
                out undoFace, out _, out _, out _, out _);
            shuffleButton = BuildBooster("随机", Ui3DKits.Keys.IcoShuffle, ToolSpreadX, true, db,
                out shuffleFace, out shuffleCaption, out shuffleBadgeBg, out shuffleCount, out shuffleAdMark);

            ApplyResponsiveDockLayout();
        }

        void OnRectTransformDimensionsChange()
        {
            ApplyResponsiveDockLayout();
        }

        /// <summary>
        /// 双分辨率（720x1280 与 1170x2532）垂直平衡：
        /// 开放 2.5D 绘本模式把粉色蕾丝托盘紧贴粉毯底缘，并让 3 枚高光泽 3D 道具按钮居中落在花边内，
        /// 手持裙与临时挂钩稳稳坐在粉红蕾丝地毯上、与底部道具坞零重叠；3D 透明模式则平滑上提消除长屏空洞。
        /// </summary>
        public void ApplyResponsiveDockLayout()
        {
            float canvasH = ScreenFit.CanvasH;
            var selfRect = transform as RectTransform;
            if (selfRect != null && selfRect.rect.height > 400f)
                canvasH = selfRect.rect.height;

            if (!Use3DBoardChrome)
            {
                float tallLift = Mathf.Clamp((canvasH - ScreenFit.DesignH) * 0.14f, 0f, 64f);
                float padLift = Mathf.Max(0f, ScreenFit.BottomPad - 24f) * 0.4f;
                currentTrayTop = BaseTrayTop + Mathf.Max(tallLift, padLift);
                currentDockY = Mathf.Clamp(currentTrayTop * 0.475f + 6f, 140f, 184f);

                if (tray != null)
                    tray.rectTransform.anchoredPosition = new Vector2(0f, currentTrayTop);
                if (holdSlot != null)
                    holdSlot.anchoredPosition = new Vector2(-56f, currentTrayTop + 184f);
                if (hookSlot != null)
                    hookSlot.anchoredPosition = new Vector2(288f, currentTrayTop + 174f);
            }
            else
            {
                float tallLift = Mathf.Clamp((canvasH - ScreenFit.DesignH) * 0.24f, 0f, 110f);
                float bottomPadLift = Mathf.Max(0f, ScreenFit.BottomPad - 24f) * 0.45f;
                float desiredY = 160f + Mathf.Max(tallLift, bottomPadLift);

                if (lastHookAnchorY > 0f)
                {
                    float hookPillBottom = lastHookAnchorY + HookPillOffsetY - HookPillHalfH;
                    float maxSafeY = hookPillBottom - (ToolSize * 0.5f + 62f);
                    desiredY = Mathf.Min(desiredY, Mathf.Max(144f, maxSafeY));
                }

                currentDockY = Mathf.Clamp(desiredY, 144f, 276f);
                if (tray != null)
                    tray.rectTransform.anchoredPosition = new Vector2(0f, currentDockY);
            }

            SetDockButtonY(swapButton, -ToolSpreadX, currentDockY);
            SetDockButtonY(undoButton, 0f, currentDockY);
            SetDockButtonY(shuffleButton, ToolSpreadX, currentDockY);
        }

        static void SetDockButtonY(Button btn, float x, float y)
        {
            if (btn == null) return;
            var rt = btn.transform as RectTransform;
            if (rt != null)
                rt.anchoredPosition = new Vector2(x, y);
        }

        Button BuildBooster(string caption, string iconKey, float x, bool hasStock, GameDatabase db,
            out Image faceImg, out Text captionLbl, out Image badgeBg, out Text countLbl, out Image adMark)
        {
            RectTransform rect = UiKit.Rect(transform, "Btn_" + caption, new Vector2(0.5f, 0f),
                new Vector2(x, currentDockY), new Vector2(ToolSize, ToolSize));

            faceImg = rect.gameObject.AddComponent<Image>();
            faceImg.raycastTarget = true;
            Ui3DKits.ApplySprite(faceImg, Ui3DKits.Keys.CardSlot, new Vector2(ToolSize, ToolSize),
                null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(faceImg, new Vector2(0f, -6f), new Color(0.29f, 0.15f, 0.17f, 0.44f));

            Sprite icoSp = Ui3DKits.GetSprite(iconKey, false);
            Image icon = UiKit.Icon(rect, "Icon", icoSp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 22f), new Vector2(106f, 106f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.gameObject.SetActive(icoSp != null);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -3f), new Color(0.29f, 0.15f, 0.17f, 0.26f));

            captionLbl = Ui3DKits.MakeText(rect, "Label", caption, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -54f), new Vector2(ToolSize - 16f, 44f),
                Ui3DKits.T3, Cocoa, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: Ui3DKits.CreamOutline);

            badgeBg = null;
            countLbl = null;
            adMark = null;
            if (hasStock)
            {
                RectTransform badgeRect = UiKit.Rect(rect, "Badge", new Vector2(0.5f, 0.5f),
                    new Vector2(ToolSize * 0.38f, ToolSize * 0.38f), new Vector2(62f, 62f));
                badgeBg = badgeRect.gameObject.AddComponent<Image>();
                badgeBg.sprite = UiKit.Circle;
                badgeBg.color = Ui3DKits.PlumBadge;
                badgeBg.raycastTarget = false;
                var badgeOl = badgeBg.gameObject.AddComponent<Outline>();
                badgeOl.effectColor = Ui3DKits.CreamOutline;
                badgeOl.effectDistance = new Vector2(2.5f, -2.5f);

                countLbl = Ui3DKits.MakeText(badgeRect, "Count", "2", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 2f), new Vector2(62f, 48f), Ui3DKits.T3, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

                Sprite playSp = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoAdPlay, AdButton.Mark(db), out _);
                adMark = UiKit.Icon(rect, "VideoMark", playSp, new Vector2(0.5f, 0.5f),
                    new Vector2(ToolSize * 0.36f, ToolSize * 0.36f), new Vector2(58f, 58f));
                adMark.preserveAspect = true;
                adMark.raycastTarget = false;
                adMark.gameObject.SetActive(false);
            }

            Button btn = MakeHit(faceImg);
            Ui3DPressSquish.Attach(btn, 0.92f);
            return btn;
        }

        /// <summary>
        /// 严格二元道具态：
        /// - stock > 0：暖奶油 3D 卡座 + 深梅红计数圆章（0 视频标）；
        /// - stock == 0：高饱和翡翠绿 3D 底托 + 白金 3D 视频播放徽章（0 数字）。
        /// </summary>
        public void SetCounts(int swaps, int shuffles)
        {
            lastSwapCount = swaps;
            lastShuffleCount = shuffles;
            PaintBoosterState(swapFace, swapCaption, swapBadgeBg, swapCount, swapAdMark, swaps, swapArmed);
            PaintBoosterState(shuffleFace, shuffleCaption, shuffleBadgeBg, shuffleCount, shuffleAdMark, shuffles, false);
        }

        static void PaintBoosterState(Image face, Text caption, Image badgeBg, Text countLbl,
            Image adMark, int count, bool armed)
        {
            bool hasStock = count > 0;
            if (face != null)
            {
                string key = armed ? Ui3DKits.Keys.BtnGold
                    : hasStock ? Ui3DKits.Keys.CardSlot
                    : Ui3DKits.Keys.BtnEmerald;
                Ui3DKits.ApplySprite(face, key, new Vector2(ToolSize, ToolSize), null, preserveAspect: false);
            }
            if (caption != null)
            {
                bool whiteText = !hasStock && !armed;
                caption.color = whiteText ? Color.white : Cocoa;
                var ol = caption.GetComponent<Outline>();
                if (ol != null)
                    ol.effectColor = whiteText ? Ui3DKits.CocoaOutline : Ui3DKits.CreamOutline;
            }
            if (badgeBg != null)
                badgeBg.gameObject.SetActive(hasStock);
            if (countLbl != null)
            {
                countLbl.gameObject.SetActive(hasStock);
                if (hasStock) countLbl.text = count.ToString();
            }
            if (adMark != null)
                adMark.gameObject.SetActive(!hasStock);
        }

        public void SetSwapArmed(bool armed)
        {
            swapArmed = armed;
            if (swapButton == null) return;
            float rest = armed ? 1.08f : 1f;
            var squish = swapButton.GetComponent<Ui3DPressSquish>();
            if (squish != null)
                squish.RestScale = rest;
            else
                swapButton.transform.localScale = Vector3.one * rest;
            PaintBoosterState(swapFace, swapCaption, swapBadgeBg, swapCount, swapAdMark, lastSwapCount, swapArmed);
        }

        public void EnsureToolAdBadges(GameDatabase db)
        {
            if (swapAdMark != null && swapAdMark.sprite == null)
                swapAdMark.sprite = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoAdPlay, AdButton.Mark(db), out _);
            if (shuffleAdMark != null && shuffleAdMark.sprite == null)
                shuffleAdMark.sprite = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoAdPlay, AdButton.Mark(db), out _);
        }

        // ------------------------------------------------------------ 右下 3D 黄铜临时挂钩立架非遮挡胶囊

        public void EnsureHook(GameDatabase db)
        {
            Transform host = boardRoot != null ? (Transform)boardRoot : transform;
            if (holdSlot != null)
                holdSlot.anchoredPosition = new Vector2(-56f, currentTrayTop + 184f);

            if (hookSlot == null)
            {
                Transform existing = host.Find("HookSlot");
                if (existing != null)
                    hookSlot = existing as RectTransform;
            }
            if (hookSlot == null)
            {
                hookSlot = UiKit.Rect(host, "HookSlot", new Vector2(0.5f, 0f),
                    new Vector2(288f, currentTrayTop + 174f), new Vector2(196f, 206f));
            }
            hookSlot.anchoredPosition = new Vector2(288f, currentTrayTop + 174f);
            hookSlot.sizeDelta = new Vector2(196f, 206f);

            if (hookFace == null)
            {
                Transform t = hookSlot.Find("Face");
                hookFace = t != null ? t.GetComponent<Image>() : null;
                if (hookFace == null)
                {
                    hookFace = UiKit.Icon(hookSlot, "Face", null, new Vector2(0.5f, 0.5f),
                        new Vector2(0f, 8f), new Vector2(182f, 188f));
                    hookFace.preserveAspect = false;
                    Ui3DKits.AddSoftShadow(hookFace, new Vector2(0f, -5f), new Color(0.29f, 0.15f, 0.17f, 0.34f));
                }
            }
            if (Use3DBoardChrome)
                hookFace.color = new Color(1f, 1f, 1f, 0f);
            else
                Ui3DKits.ApplySprite(hookFace, Ui3DKits.Keys.CardSlot, hookFace.rectTransform.sizeDelta,
                    db != null ? db.dressupCard : null, preserveAspect: false);
            hookFace.raycastTarget = true;

            if (hookHanger == null)
            {
                Transform t = hookSlot.Find("HangerMark");
                hookHanger = t != null ? t.GetComponent<Image>() : null;
                if (hookHanger == null)
                {
                    Sprite h = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoHook,
                        db != null ? db.iconHanger : null, out _);
                    hookHanger = UiKit.Icon(hookSlot, "HangerMark", h, new Vector2(0.5f, 1f),
                        new Vector2(0f, -38f), new Vector2(96f, 74f));
                    hookHanger.preserveAspect = true;
                    hookHanger.raycastTarget = false;
                }
            }
            hookHanger.gameObject.SetActive(!Use3DBoardChrome);

            if (hookAdPill == null)
            {
                Transform t = hookSlot.Find("CaptionPill");
                hookAdPill = t != null ? t.GetComponent<Image>() : null;
                if (hookAdPill == null)
                {
                    RectTransform pr = UiKit.Rect(hookSlot, "CaptionPill", new Vector2(0.5f, 0.5f),
                        new Vector2(0f, HookPillOffsetY), new Vector2(218f, 58f));
                    hookAdPill = pr.gameObject.AddComponent<Image>();
                    hookAdPill.raycastTarget = false;
                    Ui3DKits.ApplySprite(hookAdPill, Ui3DKits.Keys.BtnEmerald, new Vector2(218f, 58f),
                        AdButton.Face(db), preserveAspect: false);
                    Ui3DKits.AddSoftShadow(hookAdPill, new Vector2(0f, -4f));

                    Sprite playSp = Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoAdPlay, AdButton.Mark(db), out _);
                    hookAdIcon = UiKit.Icon(pr, "AdMark", playSp, new Vector2(1f, 0.5f),
                        new Vector2(-32f, 2f), new Vector2(36f, 36f));
                    hookAdIcon.preserveAspect = true;
                    hookAdIcon.raycastTarget = false;

                    Sprite hookSp = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoHook, false);
                    hookStandIcon = UiKit.Icon(pr, "HookMark", hookSp, new Vector2(0f, 0.5f),
                        new Vector2(28f, 2f), new Vector2(34f, 34f));
                    hookStandIcon.preserveAspect = true;
                    hookStandIcon.raycastTarget = false;
                    hookStandIcon.gameObject.SetActive(false);

                    hookCaption = Ui3DKits.MakeText(pr, "Text", "免费解锁", new Vector2(0.5f, 0.5f),
                        new Vector2(-16f, 3f), new Vector2(156f, 44f), Ui3DKits.T4, Color.white,
                        TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
                }
            }

            if (hookButton == null)
            {
                hookButton = hookFace.GetComponent<Button>();
                if (hookButton == null)
                    hookButton = MakeHit(hookFace);
                Ui3DPressSquish.Attach(hookSlot, 0.92f);
            }

            EnsureToolAdBadges(db);
        }

        /// <summary>允许 Board3DStage 按 3D 临时挂钩立架实时屏幕投影微调标签胶囊落位，并同步校核底部道具坞安全间距。</summary>
        public void PositionHookLabelAtScreenPoint(Vector2 anchoredPos)
        {
            if (hookSlot != null)
                hookSlot.anchoredPosition = anchoredPos;
            lastHookAnchorY = anchoredPos.y;
            ApplyResponsiveDockLayout();
        }

        public void PaintHook(GameDatabase db, bool unlocked, bool hasHookItem, bool handEmpty)
        {
            if (!Use3DBoardChrome)
            {
                if (hookFace != null)
                {
                    string faceKey = unlocked ? Ui3DKits.Keys.CardSlot : Ui3DKits.Keys.PanelCream;
                    Ui3DKits.ApplySprite(hookFace, faceKey, hookFace.rectTransform.sizeDelta,
                        db != null ? (unlocked ? db.dressupCard : db.dressupCardLock) : null, preserveAspect: false);
                    hookFace.color = unlocked ? Color.white : new Color(0.95f, 0.92f, 0.94f, 0.94f);
                }
                if (hookHanger != null)
                {
                    hookHanger.gameObject.SetActive(true);
                    hookHanger.color = new Color(1f, 1f, 1f, hasHookItem ? 0.30f : (unlocked ? 0.96f : 0.78f));
                }
            }
            if (hookAdPill == null) return;

            bool showAd = !unlocked;
            if (hookAdIcon != null)
                hookAdIcon.gameObject.SetActive(showAd && hookAdIcon.sprite != null);
            if (hookStandIcon != null)
                hookStandIcon.gameObject.SetActive(!showAd && hookStandIcon.sprite != null);

            string pillKey = showAd
                ? Ui3DKits.Keys.BtnEmerald
                : hasHookItem ? Ui3DKits.Keys.BtnGold : Ui3DKits.Keys.PanelCream;
            Ui3DKits.ApplySprite(hookAdPill, pillKey, hookAdPill.rectTransform.sizeDelta,
                showAd ? AdButton.Face(db) : null, preserveAspect: false);

            if (hookCaption != null)
            {
                float shiftX = showAd ? -16f : (hookStandIcon != null && hookStandIcon.gameObject.activeSelf ? 14f : 0f);
                hookCaption.rectTransform.anchoredPosition = new Vector2(shiftX, 3f);
                hookCaption.color = showAd ? Color.white : Cocoa;
                var ol = hookCaption.GetComponent<Outline>();
                if (ol != null)
                    ol.effectColor = showAd ? Ui3DKits.CocoaOutline : Ui3DKits.CreamOutline;
                hookCaption.text = !unlocked
                    ? "免费解锁"
                    : !hasHookItem
                        ? "点此暂存"
                        : handEmpty
                            ? "点此取回"
                            : "点此互换";
            }
            hookAdPill.transform.SetAsLastSibling();
        }

        // ------------------------------------------------------------ 顶置轻量提示条

        void BuildToast()
        {
            Transform parent = topBar != null ? (Transform)topBar : transform;
            toastPill = Ui3DKits.MakeCreamCard(parent, "ToastPill", new Vector2(0.5f, 1f),
                new Vector2(0f, -148f), new Vector2(820f, 60f), slotStyle: false);
            toastPill.color = new Color(1f, 0.98f, 0.95f, 0.94f);
            Ui3DKits.AddSoftShadow(toastPill, new Vector2(0f, -4f));
            toastLabel = Ui3DKits.MakeText(toastPill.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(776f, 48f), Ui3DKits.T3, Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            toastLabel.resizeTextMaxSize = Ui3DKits.T3;
            toastPill.gameObject.SetActive(false);
        }

        void UpdateToastY()
        {
            if (toastPill == null) return;
            bool adShown = stepsAdButton != null && stepsAdButton.gameObject.activeSelf;
            toastPill.rectTransform.anchoredPosition = new Vector2(0f, adShown ? -206f : -148f);
        }

        /// <summary>轻量化顶置浮条，不压盖 3D 衣柜。</summary>
        public void ShowToast(string message, bool sticky = false)
        {
            if (toastLabel == null) return;
            if (toastRoutine != null)
                StopCoroutine(toastRoutine);
            toastRoutine = null;

            bool hasMsg = !string.IsNullOrEmpty(message);
            toastLabel.text = message ?? "";
            if (toastPill != null)
            {
                toastPill.gameObject.SetActive(hasMsg);
                UpdateToastY();
                Color bg = toastPill.color;
                bg.a = 0.94f;
                toastPill.color = bg;
                toastPill.rectTransform.localScale = Vector3.one;
            }
            Color c = toastLabel.color;
            c.a = 1f;
            toastLabel.color = c;
            if (!hasMsg || !isActiveAndEnabled) return;
            toastRoutine = StartCoroutine(ToastRoutine(sticky));
        }

        IEnumerator ToastRoutine(bool sticky)
        {
            RectTransform target = toastPill != null ? toastPill.rectTransform : toastLabel.rectTransform;
            float t = 0f;
            while (t < 0.20f)
            {
                t += Time.deltaTime;
                target.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(t / 0.20f, 2.2f));
                yield return null;
            }
            target.localScale = Vector3.one;
            if (sticky)
            {
                toastRoutine = null;
                yield break;
            }
            yield return new WaitForSeconds(1.8f);
            t = 0f;
            Color tc = toastLabel.color;
            Color bc = toastPill != null ? toastPill.color : Color.white;
            while (t < 0.30f)
            {
                t += Time.deltaTime;
                float k = 1f - t / 0.30f;
                tc.a = k;
                toastLabel.color = tc;
                if (toastPill != null)
                {
                    bc.a = 0.94f * k;
                    toastPill.color = bc;
                }
                yield return null;
            }
            toastLabel.text = "";
            if (toastPill != null)
                toastPill.gameObject.SetActive(false);
            toastRoutine = null;
        }

        // ------------------------------------------------------------ 暂停与失败 3D 糖果弹窗

        void BuildPause(GameDatabase db)
        {
            pauseLayer = UiKit.Stretch(transform, "Pause");
            var dim = pauseLayer.gameObject.AddComponent<Image>();
            dim.color = Ui3DKits.ModalDim;
            dim.raycastTarget = true;

            Image board = Ui3DKits.MakeCreamCard(pauseLayer, "Board", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 24f), new Vector2(720f, 760f), slotStyle: false,
                legacyFallback: db != null ? db.gamePauseBoard : null);
            board.raycastTarget = true;

            Image ribbon = UiKit.Icon(board.transform, "HeaderRibbon", null, new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(460f, 100f));
            Ui3DKits.ApplySprite(ribbon, Ui3DKits.Keys.BtnGold, new Vector2(460f, 100f), null, preserveAspect: false);
            Ui3DKits.MakeText(ribbon.transform, "Title", "暂停一下", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 6f), new Vector2(420f, 76f), Ui3DKits.T0, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

            resumeButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_继续", Ui3DKits.Keys.BtnMint, "继续",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 124f), new Vector2(460f, 108f),
                40, Color.white, outlineText: true, pressedScale: 0.94f);
            restartButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_重新开始", Ui3DKits.Keys.BtnRose, "重新开始",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -22f), new Vector2(460f, 108f),
                38, Color.white, outlineText: true, pressedScale: 0.94f);
            mapButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_返回首页", Ui3DKits.Keys.BtnCocoa, "返回首页",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -168f), new Vector2(460f, 104f),
                36, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);

            pauseLayer.gameObject.SetActive(false);
            EnsureFail(db);
        }

        public void EnsureFail(GameDatabase db)
        {
            if (failLayer != null) return;

            failLayer = UiKit.Stretch(transform, "Fail");
            var dim = failLayer.gameObject.AddComponent<Image>();
            dim.color = Ui3DKits.ModalDim;
            dim.raycastTarget = true;

            Image board = Ui3DKits.MakeCreamCard(failLayer, "Board", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 16f), new Vector2(740f, 840f), slotStyle: false,
                legacyFallback: db != null ? db.gamePauseBoard : null);
            board.raycastTarget = true;

            Image ribbon = UiKit.Icon(board.transform, "HeaderRibbon", null, new Vector2(0.5f, 1f),
                new Vector2(0f, -12f), new Vector2(500f, 104f));
            Ui3DKits.ApplySprite(ribbon, Ui3DKits.Keys.BtnRose, new Vector2(500f, 104f), null, preserveAspect: false);
            failTitle = Ui3DKits.MakeText(ribbon.transform, "Title", "步数用完了", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 6f), new Vector2(460f, 76f), Ui3DKits.T0, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

            failBody = Ui3DKits.MakeText(board.transform, "Body", "看视频，再加 5 步", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 224f), new Vector2(620f, 68f), Ui3DKits.T2, Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);

            failAdButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_FailAd", Ui3DKits.Keys.BtnEmerald, "看视频 +5步",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 92f), new Vector2(480f, 110f),
                38, Color.white, leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 52f,
                outlineText: true, pressedScale: 0.94f, legacyFallback: AdButton.Face(db));
            failRestartButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_重新开始", Ui3DKits.Keys.BtnRose, "重新开始",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -52f), new Vector2(480f, 106f),
                38, Color.white, outlineText: true, pressedScale: 0.94f);
            failHomeButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_回到首页", Ui3DKits.Keys.BtnCocoa, "回到首页",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -192f), new Vector2(480f, 102f),
                36, Ui3DKits.CreamLight, outlineText: false, pressedScale: 0.94f);

            failLayer.gameObject.SetActive(false);
        }

        public void ShowFail(string title, string body, bool offerAd)
        {
            if (failLayer == null) return;
            if (failTitle != null) failTitle.text = title;
            if (failBody != null) failBody.text = body;
            if (failAdButton != null)
            {
                failAdButton.gameObject.SetActive(offerAd);
                failAdButton.interactable = true;
            }
            LayoutFailButtons();
            failLayer.gameObject.SetActive(true);
            failLayer.SetAsLastSibling();
            if (pauseLayer != null)
                pauseLayer.gameObject.SetActive(false);
        }

        public void HideFail()
        {
            if (failLayer != null)
                failLayer.gameObject.SetActive(false);
        }

        void LayoutFailButtons()
        {
            var shown = new List<Button>(3);
            if (failAdButton != null && failAdButton.gameObject.activeSelf) shown.Add(failAdButton);
            if (failRestartButton != null) shown.Add(failRestartButton);
            if (failHomeButton != null) shown.Add(failHomeButton);

            float top = shown.Count == 3 ? 88f : 42f;
            float gap = 140f;
            for (int i = 0; i < shown.Count; i++)
            {
                var rect = shown[i].transform as RectTransform;
                if (rect == null) continue;
                rect.anchoredPosition = new Vector2(0f, top - i * gap);
            }
        }

        public void ShowPause(bool on)
        {
            if (pauseLayer == null) return;
            pauseLayer.gameObject.SetActive(on);
            if (on)
                pauseLayer.SetAsLastSibling();
        }

        public void SetFailAdCaption(string caption)
        {
            if (failAdButton == null) return;
            Text t = failAdButton.GetComponentInChildren<Text>();
            if (t != null) t.text = caption;
        }

        public void SetStepsAdCaption(string caption)
        {
            if (stepsAdButton == null) return;
            Text t = stepsAdButton.GetComponentInChildren<Text>();
            if (t != null) t.text = caption;
        }

        // ------------------------------------------------------------ 主题 / 旧兼容衣架布局 / 事件绑定

        public void ApplyTheme(Sprite background, Sprite hanger, Sprite rodSprite, int columns)
        {
            if (!Use3DBoardChrome)
            {
                if (backdrop != null)
                {
                    if (background != null) backdrop.sprite = background;
                    backdrop.enabled = true;
                    backdrop.gameObject.SetActive(true);
                }
                if (rod != null)
                {
                    if (rodSprite != null) rod.sprite = rodSprite;
                    rod.enabled = rod.sprite != null;
                    rod.gameObject.SetActive(true);
                }
                if (tray != null)
                {
                    if (tray.sprite == null && UiKit.Skin != null)
                        tray.sprite = UiKit.Skin.dressupPanel;
                    tray.gameObject.SetActive(true);
                    tray.enabled = tray.sprite != null;
                    tray.raycastTarget = true;
                }
                if (hanger != null && hangers != null)
                {
                    for (int i = 0; i < hangers.Length; i++)
                    {
                        if (hangers[i] != null)
                            hangers[i].sprite = hanger;
                    }
                }
                LayoutHangers(columns);
            }
            else
            {
                Set3DBoardChrome(true);
            }
            ApplyResponsiveDockLayout();
        }

        public void LayoutHangers(int columns)
        {
            if (Use3DBoardChrome) return;
            columns = Mathf.Clamp(columns, 1, MaxHangers);
            float pitch = 920f / columns;
            float width = Mathf.Min(HangerWidth, pitch * 0.88f);
            float height = HangerHeight * (width / HangerWidth);
            for (int i = 0; i < hangers.Length; i++)
            {
                if (hangers[i] == null) continue;
                bool on = i < columns;
                hangers[i].gameObject.SetActive(on);
                if (!on) continue;
                float x = (i - (columns - 1) * 0.5f) * pitch;
                var rect = hangers[i].rectTransform;
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(x, -RodFromTop);
                rect.sizeDelta = new Vector2(width, height);
            }
        }

        public Image Hanger(int index)
        {
            if (hangers == null || index < 0 || index >= hangers.Length)
                return null;
            return hangers[index];
        }

        public void Wire(UnityAction onSwap, UnityAction onUndo, UnityAction onShuffle, UnityAction onGear,
            UnityAction onResume, UnityAction onRestart, UnityAction onMap, UnityAction onClear)
        {
            Sfx.BindSilent(swapButton, onSwap);
            Sfx.BindSilent(undoButton, onUndo);
            Sfx.BindSilent(shuffleButton, onShuffle);
            Sfx.BindSilent(clearButton, onClear);
            Sfx.BindClick(gear != null ? gear.GetComponent<Button>() : null, onGear);
            Sfx.BindClick(resumeButton, onResume);
            Sfx.BindSilent(restartButton, onRestart);
            Sfx.BindClick(mapButton, onMap);
        }

        // ------------------------------------------------------------ 步数更新与 <=5 步琥珀脉动

        public void SetSteps(int left, bool animate)
        {
            if (movesLabel == null) return;
            movesLabel.text = "剩余 " + left + " 步";
            bool low = left <= 5;
            movesLabel.color = low ? StepsWarnInk : Ui3DKits.CreamLight;
            if (stepsPlate != null)
                stepsPlate.color = low ? StepsWarnPlateTint : stepsPlateRestColor;

            if (animate && lastSteps >= 0 && left < lastSteps && (left == 5 || left == 1))
                Sfx.Play(SfxId.StepsWarn);

            bool changed = lastSteps != left;
            lastSteps = left;
            if (stepsPlate == null || !isActiveAndEnabled) return;
            if (stepsRoutine != null)
                StopCoroutine(stepsRoutine);
            stepsRoutine = null;
            stepsPlate.rectTransform.localScale = Vector3.one;
            stepsPlate.rectTransform.localRotation = Quaternion.identity;
            if ((animate && changed) || low)
                stepsRoutine = StartCoroutine(StepsRoutine(animate && changed, low));
        }

        IEnumerator StepsRoutine(bool punch, bool low)
        {
            RectTransform rect = stepsPlate.rectTransform;
            float t = 0f;
            if (punch)
            {
                const float duration = 0.28f;
                while (t < duration)
                {
                    t += Time.deltaTime;
                    float k = t / duration;
                    float s = Ease.Spring(k, 1.5f, 4f) * (low ? 0.18f : 0.11f);
                    rect.localScale = new Vector3(1f + s, 1f + s, 1f);
                    if (low)
                        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 5f) * 4.5f * (1f - k));
                    yield return null;
                }
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
            }
            if (!low)
            {
                stepsRoutine = null;
                yield break;
            }
            t = 0f;
            while (stepsPlate != null && isActiveAndEnabled)
            {
                t += Time.deltaTime;
                float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 4.8f)), 4f);
                rect.localScale = Vector3.one * (1f + beat * 0.065f);
                stepsPlate.color = Color.Lerp(stepsPlateRestColor, StepsWarnPlateTint, 0.35f + beat * 0.65f);
                yield return null;
            }
            stepsRoutine = null;
        }

        static Button MakeHit(Image image)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            return button;
        }
    }
}
