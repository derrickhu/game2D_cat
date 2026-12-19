using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>局内关卡 HUD。蓝紫收纳台与顶栏见 GameHud.Stage。</summary>
    public partial class GameHud : MonoBehaviour
    {
        public const int MaxHangers = 8;
        const float BaseDockY = 108f;
        const float ToolSize = 192f;
        const float ToolSpreadX = 312f;
        const float HookPillOffsetY = -74f;
        const float HookPillHalfH = 34f;

        static readonly Color Cocoa = Ui3DKits.Cocoa;
        static readonly Color StepsWarnInk = new Color32(255, 245, 246, 255);
        static readonly Color StepsWarnPlateTint = new Color32(255, 224, 228, 255);
        bool stepsPlateLowVisual;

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
        public Sprite laneSolved; // 保留旧关卡预制序列化引用，供 GamePrefabBuilder 检查。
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
        public Text toastLabel;

        public RectTransform pauseLayer;
        public Button resumeButton;
        public Button mapButton;
        public Button clearButton;
        public Button stepsAdButton;

        public RectTransform hookSlot;
        public Button hookButton;
        public Image hookFace;
        public Image hookHanger;
        public Image hookAdPill;
        public Text hookCaption;

        public bool Use3DBoardChrome;
        public Image toastPill;

        Image swapFace;
        Image undoAdMark;
        Image swapAdMark;
        Image shuffleAdMark;
        Image hookAdIcon;
        Color stepsPlateRestColor = Color.white;

        int lastSteps = -1;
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
            BuildStage();
            laneSolved = db != null ? db.boardLaneSolved : null;
            checkSolved = Ui3DKits.GetSprite("stage_done");
            sparkleSprite = db != null ? db.rewardSparkle : null;
            BindMechanics(db);

            EnsureHook(db);
            BuildBoosterDock(db);

            BuildTopBar(db);
            BuildToast();
            BuildPause();
            Set3DBoardChrome(Use3DBoardChrome);
        }
        public void Set3DBoardChrome(bool on)
        {
            Use3DBoardChrome = on;
            foreach (var img in new[] { backdrop, oakFloor, rod, tray, stand, heroHeartBubble })
                if (img != null) img.gameObject.SetActive(!on);
            if (on)
                foreach (var pin in hangers) pin.gameObject.SetActive(false);
            if (hookFace != null) hookFace.color = on ? Color.clear : Color.white;
            if (hookHanger != null) hookHanger.gameObject.SetActive(!on);
            ApplyResponsiveDockLayout();
        }

        public void BindMechanics(GameDatabase db)
        {
            if (db == null) return;
            parcelSprite = Ui3DKits.GetSprite("berry_gift");
            coverSprite = Ui3DKits.GetSprite("atelier_cover");
            tagSprite = db.gameCoverTag;
            lockSprite = Ui3DKits.GetSprite("atelier_lock");
            keySprite = Ui3DKits.GetSprite("atelier_key");
            alarmSprite = Ui3DKits.GetSprite("atelier_alarm");
            bubbleSprite = db.gameBubble;
        }

        // 调试入口放在暂停层，不占用棋盘和步数区域。
        public void EnsureClear(GameDatabase db)
        {
            if (clearButton == null)
                clearButton = BuildClearButton(pauseLayer.Find("Board"), db);
            RefreshGm();
        }

        public void RefreshGm()
        {
            if (clearButton != null)
                clearButton.gameObject.SetActive(GmAccess.Levels);
        }

        Button BuildClearButton(Transform parent, GameDatabase db)
        {
            Button btn = Ui3DKits.MakeJellyButton(parent, "ClearNow", "soft_bar_mango", "一键通关",
                new Vector2(.5f, .5f), new Vector2(0f, -396f), new Vector2(196f, 62f),
                Ui3DKits.T3, Cocoa, outlineText: false, pressedScale: 0.92f,
                legacyFallback: db != null ? db.rewardBtn : null);
            Ui3DKits.AddSoftShadow(btn.targetGraphic, new Vector2(0f, -4f));
            return btn;
        }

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

            stepsAdButton = Ui3DKits.MakeJellyButton(parent, "StepsAd", "soft_bar_lime", "看视频 +5步",
                new Vector2(0f, 1f), new Vector2(898f, -164f), new Vector2(296f, 62f),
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
                rect.anchoredPosition = new Vector2(898f, -164f);
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
            }
            if (!show || !isActiveAndEnabled || !Application.isPlaying) return;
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
                rect.anchoredPosition = new Vector2(898f, Mathf.Lerp(-155f, -164f, ease));
                yield return null;
            }
            if (rect != null)
                rect.anchoredPosition = new Vector2(898f, -164f);

            float t = 0f;
            while (stepsAdButton != null && stepsAdButton.gameObject.activeSelf)
            {
                t += Time.deltaTime;
                float beat = 0.5f + 0.5f * Mathf.Sin(t * 5.8f);
                float s = 1f + beat * 0.025f;
                rect.localScale = new Vector3(s, s, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 3.2f) * 0.6f);
                yield return null;
            }
            stepsAdPulse = null;
        }

        // ------------------------------------------------------------ 底部高光泽 3D 糖果道具坞

        void BuildBoosterDock(GameDatabase db)
        {
            swapButton = BuildBooster("交换", "berry_swap", -ToolSpreadX, db, out swapFace, out swapAdMark);
            undoButton = BuildBooster("撤回", "berry_undo", 0f, db, out _, out undoAdMark);
            shuffleButton = BuildBooster("随机", "berry_shuffle", ToolSpreadX, db, out _, out shuffleAdMark);

            ApplyResponsiveDockLayout();
        }

        void OnRectTransformDimensionsChange()
        {
            ApplyResponsiveDockLayout();
        }

        public void ApplyResponsiveDockLayout()
        {
            float canvasH = ScreenFit.CanvasH;
            var selfRect = transform as RectTransform;
            if (selfRect != null && selfRect.rect.height > 400f)
                canvasH = selfRect.rect.height;

            if (!Use3DBoardChrome)
            {
                currentDockY = ScreenFit.BottomPad + BaseDockY;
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

        Button BuildBooster(string caption, string iconKey, float x, GameDatabase db,
            out Image faceImg, out Image adMark)
        {
            RectTransform rect = UiKit.Rect(transform, "Btn_" + caption, new Vector2(0.5f, 0f),
                new Vector2(x, currentDockY), new Vector2(ToolSize, ToolSize));

            faceImg = rect.gameObject.AddComponent<Image>();
            faceImg.raycastTarget = true;
            Skin(faceImg, "booster_base_blue");
            faceImg.preserveAspect = true;
            Ui3DKits.AddSoftShadow(faceImg, new Vector2(0f, -10f), new Color(0.10f, 0.17f, 0.42f, 0.36f));

            Sprite icoSp = Ui3DKits.GetSprite(iconKey, false);
            Image icon = UiKit.Icon(rect, "Icon", icoSp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 27f), new Vector2(118f, 118f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.gameObject.SetActive(icoSp != null);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -7f), new Color(0.06f, 0.12f, 0.24f, 0.36f));

            // 白瓷托盘上用蓝色正文字，颜色留给道具和视频角标。
            Ui3DKits.MakeText(rect, "Label", caption, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -53f), new Vector2(156f, 52f),
                36, Ui3DKits.HudInk, TextAnchor.MiddleCenter,
                withOutline: false);

            Sprite playSp = AdButton.Mark(db);
            adMark = UiKit.Icon(rect, "VideoMark", playSp, new Vector2(0.5f, 0.5f),
                new Vector2(68f, 68f), new Vector2(56f, 56f));
            adMark.preserveAspect = true;
            adMark.raycastTarget = false;

            Button btn = MakeHit(faceImg);
            Ui3DPressSquish.Attach(btn, 0.91f);
            return btn;
        }

        public void SetSwapArmed(bool armed)
        {
            if (swapButton == null) return;
            float rest = armed ? 1.12f : 1f;
            var squish = swapButton.GetComponent<Ui3DPressSquish>();
            if (squish != null)
                squish.RestScale = rest;
            else
                swapButton.transform.localScale = Vector3.one * rest;
            if (swapFace != null) Skin(swapFace, armed ? "soft_mango" : "booster_base_blue");
        }

        public void EnsureToolAdBadges(GameDatabase db)
        {
            if (undoAdMark != null && undoAdMark.sprite == null)
                undoAdMark.sprite = AdButton.Mark(db);
            if (swapAdMark != null && swapAdMark.sprite == null)
                swapAdMark.sprite = AdButton.Mark(db);
            if (shuffleAdMark != null && shuffleAdMark.sprite == null)
                shuffleAdMark.sprite = AdButton.Mark(db);
        }

        // ------------------------------------------------------------ 右下 3D 黄铜临时挂钩立架非遮挡胶囊

        public void EnsureHook(GameDatabase db)
        {
            Transform host = boardRoot != null ? (Transform)boardRoot : transform;

            if (hookSlot == null)
            {
                Transform existing = host.Find("HookSlot");
                if (existing != null)
                    hookSlot = existing as RectTransform;
            }
            if (hookSlot == null)
            {
                hookSlot = UiKit.Rect(host, "HookSlot", new Vector2(0.5f, 0f),
                    new Vector2(317f, 454f), new Vector2(196f, 206f));
            }

            if (hookFace == null)
            {
                Transform t = hookSlot.Find("Face");
                hookFace = t != null ? t.GetComponent<Image>() : null;
                if (hookFace == null)
                {
                    hookFace = UiKit.Icon(hookSlot, "Face", null, new Vector2(0.5f, 0.5f),
                        new Vector2(0f, 12f), new Vector2(166f, 166f));
                    hookFace.preserveAspect = true;
                    Ui3DKits.AddSoftShadow(hookFace, new Vector2(0f, -6f), new Color(0.16f, 0.24f, 0.44f, 0.28f));
                }
            }
            if (Use3DBoardChrome)
                hookFace.color = new Color(1f, 1f, 1f, 0f);
            else
                Ui3DKits.ApplySprite(hookFace, "lobby_tile", new Vector2(166f, 166f), null, preserveAspect: true);
            hookFace.raycastTarget = true;

            if (hookHanger == null)
            {
                Transform t = hookSlot.Find("HangerMark");
                hookHanger = t != null ? t.GetComponent<Image>() : null;
                if (hookHanger == null)
                {
                    Sprite h = Ui3DKits.GetSprite("wardrobe_hanger", false)
                        ?? Ui3DKits.GetSpriteOr("berry_hanger", db != null ? db.iconHanger : null, out _);
                    hookHanger = UiKit.Icon(hookSlot, "HangerMark", h, new Vector2(0.5f, 1f),
                        new Vector2(0f, -86f), new Vector2(124f, 98f));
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
                        new Vector2(0f, HookPillOffsetY), new Vector2(216f, 62f));
                    hookAdPill = pr.gameObject.AddComponent<Image>();
                    hookAdPill.raycastTarget = true;
                    Ui3DKits.ApplySprite(hookAdPill, "soft_bar_lime", new Vector2(216f, 62f),
                        AdButton.Face(db), preserveAspect: false);
                    Ui3DKits.AddSoftShadow(hookAdPill, new Vector2(0f, -4f), new Color(0.20f, 0.44f, 0.40f, 0.28f));

                    Sprite playSp = AdButton.Mark(db);
                    hookAdIcon = UiKit.Icon(pr, "AdMark", playSp, new Vector2(1f, 0.5f),
                        new Vector2(-34f, 3f), new Vector2(38f, 38f));
                    hookAdIcon.preserveAspect = true;
                    hookAdIcon.raycastTarget = false;

                    hookCaption = Ui3DKits.MakeText(pr, "Text", "视频暂存", new Vector2(0.5f, 0.5f),
                        new Vector2(-14f, 4f), new Vector2(158f, 48f), 28, Color.white,
                        TextAnchor.MiddleCenter, withOutline: false);
                    Ui3DKits.ApplyCandyText(hookCaption, Ui3DKits.StrokeEmerald, 2.0f,
                        useGradient: true, topColor: Color.white, bottomColor: new Color32(0xF2, 0xFF, 0xD8, 0xFF),
                        bottomLip: 1.05f, shadowAlpha: 0.22f);
                }
            }

            if (hookButton == null)
            {
                hookButton = hookSlot.gameObject.AddComponent<Button>();
                hookButton.targetGraphic = hookFace;
                hookButton.transition = Selectable.Transition.None;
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

        public void PaintHook(GameDatabase db, bool hasHookItem, bool handEmpty)
        {
            if (!Use3DBoardChrome)
            {
                if (hookHanger != null)
                {
                    hookHanger.gameObject.SetActive(!hasHookItem);
                    hookHanger.color = new Color(1f, 1f, 1f, 1f);
                }
            }
            if (hookAdPill == null) return;

            if (hookAdIcon != null) hookAdIcon.gameObject.SetActive(hookAdIcon.sprite != null);
            const string pillKey = "soft_bar_lime";
            Ui3DKits.ApplySprite(hookAdPill, pillKey, hookAdPill.rectTransform.sizeDelta, AdButton.Face(db), preserveAspect: false);
            if (hookCaption != null)
            {
                hookCaption.rectTransform.anchoredPosition = new Vector2(-14f, 4f);
                hookCaption.color = Color.white;
                Ui3DKits.ResolveCandyTextStyle(pillKey, out Color st, out Color gb);
                Ui3DKits.ApplyCandyText(hookCaption, st, 2.0f, useGradient: true, topColor: Color.white,
                    bottomColor: gb, bottomLip: 1.05f, shadowAlpha: 0.22f);
                hookCaption.text = !hasHookItem ? "视频暂存" : handEmpty ? "视频取回" : "视频互换";
            }

            hookAdPill.transform.SetAsLastSibling();
        }

        // ------------------------------------------------------------ 顶置轻量提示条

        void BuildToast()
        {
            Transform parent = boardRoot != null ? (Transform)boardRoot : transform;
            toastPill = Ui3DKits.MakeCreamCard(parent, "ToastPill", new Vector2(0.5f, 0f),
                new Vector2(0f, 460f), new Vector2(640f, 52f), slotStyle: false);
            Ui3DKits.ApplySprite(toastPill, "sunlit_wing_pill", toastPill.rectTransform.sizeDelta);
            Ui3DKits.AddSoftShadow(toastPill, new Vector2(0f, -4f), new Color(0.12f, 0.18f, 0.36f, 0.28f));
            toastLabel = Ui3DKits.MakeBodyText(toastPill.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 1f), new Vector2(596f, 42f), 26, Color.white,
                TextAnchor.MiddleCenter);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = 22;
            toastLabel.resizeTextMaxSize = 26;
            toastPill.gameObject.SetActive(false);
        }

        void UpdateToastY()
        {
            if (toastPill == null) return;
            toastPill.transform.SetAsLastSibling();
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
            if (!hasMsg || !isActiveAndEnabled || !Application.isPlaying) return;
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

        void BuildPause()
        {
            pauseLayer = UiKit.Stretch(transform, "Pause");
            var dim = pauseLayer.gameObject.AddComponent<Image>();
            dim.color = new Color32(24, 40, 100, 150);
            dim.raycastTarget = true;

            // 睡猫和蓝莓框是一整张透明图。标题与操作仍为独立文本和触控区。
            Image board = UiKit.Icon(pauseLayer, "Board", Ui3DKits.GetSprite("lobby_break"),
                new Vector2(.5f, .5f), new Vector2(0, 42), new Vector2(790, 982));
            board.raycastTarget = true;
            var title = Ui3DKits.MakeText(board.transform, "Title", "暂停一下", new Vector2(.5f, .5f),
                new Vector2(0, 163), new Vector2(500, 90), 56, Cocoa,
                withOutline: false);

            resumeButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_继续", "lobby_lime", "继续",
                new Vector2(.5f, .5f), new Vector2(0, -25), new Vector2(538, 150),
                52, Color.white, outlineText: true, pressedScale: .94f);
            mapButton = Ui3DKits.MakeJellyButton(board.transform, "Btn_返回首页", "soft_bar_slate", "返回首页",
                new Vector2(.5f, .5f), new Vector2(0, -218), new Vector2(468, 122),
                42, Color.white, outlineText: true, pressedScale: .94f);

            pauseLayer.gameObject.SetActive(false);
        }

        public void ShowPause(bool on)
        {
            if (pauseLayer == null) return;
            pauseLayer.gameObject.SetActive(on);
            if (on)
                pauseLayer.SetAsLastSibling();
        }

        public void SetStepsAdCaption(string caption)
        {
            if (stepsAdButton == null) return;
            Text t = stepsAdButton.GetComponentInChildren<Text>();
            if (t != null) t.text = caption;
        }

        public Image Hanger(int index)
        {
            if (hangers == null || index < 0 || index >= hangers.Length)
                return null;
            return hangers[index];
        }

        public void Wire(UnityAction onSwap, UnityAction onUndo, UnityAction onShuffle, UnityAction onGear,
            UnityAction onResume, UnityAction onMap, UnityAction onClear)
        {
            Sfx.BindSilent(swapButton, onSwap);
            Sfx.BindSilent(undoButton, onUndo);
            Sfx.BindSilent(shuffleButton, onShuffle);
            Sfx.BindSilent(clearButton, onClear);
            Sfx.BindClick(gear != null ? gear.GetComponent<Button>() : null, onGear);
            Sfx.BindClick(resumeButton, onResume);
            Sfx.BindClick(mapButton, onMap);
        }

        // ------------------------------------------------------------ 步数更新与 <=5 步琥珀脉动

        public void SetSteps(int left, bool animate)
        {
            if (movesLabel == null) return;
            movesLabel.text = "步数 " + left;
            bool low = left <= 5;
            if (stepsPlate != null && stepsPlateLowVisual != low)
            {
                stepsPlateLowVisual = low;
                Ui3DKits.ApplySprite(stepsPlate, low ? "soft_bar_rose" : "soft_bar_blue",
                    stepsPlate.rectTransform.sizeDelta, null, preserveAspect: false);
                Ui3DKits.ApplyCandyText(movesLabel, low ? Ui3DKits.StrokeBerry : Ui3DKits.StrokeTeal, 2.3f,
                    useGradient: true, topColor: Color.white,
                    bottomColor: low ? new Color32(0xFF, 0xEE, 0xE8, 0xFF) : new Color32(0xE8, 0xF5, 0xFF, 0xFF),
                    bottomLip: 1.08f, shadowAlpha: 0.24f);
            }
            movesLabel.color = Color.white;
            if (stepsPlate != null)
                stepsPlate.color = stepsPlateRestColor;

            if (animate && lastSteps >= 0 && left < lastSteps && (left == 5 || left == 1))
                Sfx.Play(SfxId.StepsWarn);

            bool changed = lastSteps != left;
            lastSteps = left;
            if (!low) SetLowStepsGlowAlpha(0f);
            if (stepsPlate == null || !isActiveAndEnabled || !Application.isPlaying) return;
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
                    {
                        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 5f) * 4.5f * (1f - k));
                        SetLowStepsGlowAlpha(Mathf.Lerp(0.26f, 0.78f, 0.5f + 0.5f * Mathf.Sin(t * 7.5f)));
                    }
                    yield return null;
                }
                rect.localScale = Vector3.one;
                rect.localRotation = Quaternion.identity;
            }
            if (!low)
            {
                SetLowStepsGlowAlpha(0f);
                stepsRoutine = null;
                yield break;
            }
            t = 0f;
            while (stepsPlate != null && isActiveAndEnabled)
            {
                t += Time.deltaTime;
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 5.2f);
                SetLowStepsGlowAlpha(Mathf.Lerp(0.24f, 0.78f, pulse));
                float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 4.8f)), 4f);
                rect.localScale = Vector3.one * (1f + beat * 0.025f);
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
