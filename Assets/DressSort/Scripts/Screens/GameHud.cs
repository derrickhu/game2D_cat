using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 关卡页预制：底图、横杆、衣架、顶栏、底部花边托盘和三个道具按钮、暂停面板都在这里摆好。
    /// 换关只换底图或衣架图。
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        public const int MaxHangers = 8;
        public const float RodFromTop = 392f;
        public const float HangerWidth = 152f;
        public const float HangerHeight = 104f;
        public const float RodClearance = 40f;

        const float TrayTop = 330f;
        const float ToolSize = 196f;
        const float ToolY = 134f;

        static readonly Color Cocoa = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        static readonly Color TextShade = new Color(0.29f, 0.08f, 0.14f, 0.7f);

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
        Image swapAdMark;
        Image shuffleAdMark;

        public static GameHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("GameScreen", typeof(RectTransform), typeof(GameHud));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<GameHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            backdrop = UiKit.Backdrop(transform, db != null ? db.BoardBgFor(1) : null);
            backdrop.preserveAspect = false;
            backdrop.raycastTarget = false;

            rod = UiKit.Icon(transform, "Rod", db != null ? db.gameRod : null, new Vector2(0.5f, 1f),
                new Vector2(0f, -RodFromTop + 4f), new Vector2(1010f, 84f));
            rod.preserveAspect = false;
            rod.raycastTarget = false;
            rod.enabled = rod.sprite != null;

            boardRoot = UiKit.Stretch(transform, "Board");

            hangers = new Image[MaxHangers];
            Sprite hangerSprite = db != null ? db.BoardHangerFor(1) : null;
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Hanger_" + i, hangerSprite,
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(HangerWidth, HangerHeight));
                hangers[i].rectTransform.pivot = new Vector2(0.5f, 1f);
            }
            LayoutHangers(5);

            laneSolved = db != null ? db.boardLaneSolved : null;
            checkSolved = db != null ? db.boardCheckSolved : null;
            sparkleSprite = db != null ? db.rewardSparkle : null;
            parcelSprite = db != null ? db.gameParcel : null;
            coverSprite = db != null ? db.gameDustCover : null;
            tagSprite = db != null ? db.gameCoverTag : null;
            BindMechanics(db);

            BuildTray(db);

            holdSlot = UiKit.Rect(boardRoot, "Hold", new Vector2(0.5f, 0f),
                new Vector2(-42f, TrayTop + 176f), new Vector2(260f, 260f));
            EnsureHook(db);

            toastLabel = UiKit.Label(transform, "Toast", "", new Vector2(0.5f, 0f),
                new Vector2(0f, TrayTop + 356f), new Vector2(960f, 56f), 30, Cocoa);
            var glow = toastLabel.gameObject.AddComponent<Outline>();
            glow.effectColor = new Color(1f, 0.98f, 0.93f, 0.9f);
            glow.effectDistance = new Vector2(2f, -2f);

            BuildTopBar(db);
            BuildPause(db);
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

        void BuildTray(GameDatabase db)
        {
            tray = UiKit.Icon(transform, "Tray", db != null ? db.dressupPanel : null, new Vector2(0.5f, 0f),
                Vector2.zero, new Vector2(0f, 860f));
            var rect = tray.rectTransform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, TrayTop);
            rect.sizeDelta = new Vector2(0f, 860f);
            tray.preserveAspect = false;
            tray.raycastTarget = true;

            swapButton = Tool("交换", db != null ? db.btnGameSwap : null, -330f, db, out swapCount);
            undoButton = Tool("撤回", db != null ? db.btnGameUndo : null, 0f, db, out _);
            shuffleButton = Tool("随机", db != null ? db.btnGameShuffle : null, 330f, db, out shuffleCount);
        }

        /// <summary>方形道具键：图标在上半，字压在底部可可色条上，右上角挂剩余次数。</summary>
        Button Tool(string name, Sprite sprite, float x, GameDatabase db, out Text count)
        {
            Image face = UiKit.Icon(transform, "Btn_" + name, sprite, new Vector2(0.5f, 0f),
                new Vector2(x, ToolY), new Vector2(ToolSize, ToolSize));
            face.preserveAspect = true;
            Text label = Label(face.transform, name, new Vector2(0f, -ToolSize * 0.355f),
                new Vector2(ToolSize, 56f), 36, Color.white);
            Shade(label);

            count = null;
            if (name != "撤回")
            {
                Image badge = UiKit.Icon(face.transform, "Badge", db != null ? db.gameBadge : null,
                    new Vector2(0.5f, 0.5f), new Vector2(ToolSize * 0.42f, ToolSize * 0.42f), new Vector2(66f, 66f));
                badge.preserveAspect = true;
                badge.raycastTarget = false;
                if (badge.sprite == null)
                {
                    badge.sprite = UiKit.Circle;
                    badge.color = Cocoa;
                }
                count = Label(badge.transform, "0", new Vector2(0f, 1f), new Vector2(66f, 60f), 32, Color.white);
            }
            return MakeHit(face);
        }

        void BuildTopBar(GameDatabase db)
        {
            topBar = UiKit.Stretch(transform, "TopBar");

            gear = UiKit.Icon(topBar, "Gear",
                db != null && db.btnGameGear != null ? db.btnGameGear : db != null ? db.iconGear : null,
                new Vector2(0f, 1f), new Vector2(36f + 48f, -24f - 50f), new Vector2(96f, 104f));
            gear.preserveAspect = true;
            MakeHit(gear);

            levelLabel = UiKit.Label(topBar, "Level", "第1关", new Vector2(0f, 1f),
                new Vector2(150f + 160f, -24f - 48f), new Vector2(320f, 80f), 48, Cocoa);
            levelLabel.alignment = TextAnchor.MiddleLeft;
            var rim = levelLabel.gameObject.AddComponent<Outline>();
            rim.effectColor = new Color(1f, 0.98f, 0.93f, 1f);
            rim.effectDistance = new Vector2(3f, -3f);

            stepsPlate = Capsule(topBar, "Steps", db != null ? db.btnGameSteps : null, Vector2.zero,
                new Vector2(300f, 88f));
            var sr = stepsPlate.rectTransform;
            sr.anchorMin = sr.anchorMax = new Vector2(1f, 1f);
            sr.anchoredPosition = new Vector2(-36f - 150f, -24f - 48f);
            stepsPlate.raycastTarget = false;
            movesLabel = Label(stepsPlate.transform, "剩余 40 步", new Vector2(0f, 3f), new Vector2(280f, 70f),
                36, Color.white);
            clearButton = ClearButton(topBar, db);
            EnsureStepsAd(db);
        }

        /// <summary>步数牌右下角。一键通关只给编辑器和开发者工具。</summary>
        public void EnsureClear(GameDatabase db)
        {
            if (clearButton == null)
                clearButton = ClearButton(topBar != null ? topBar : transform, db);
            RefreshGm();
        }

        public void RefreshGm()
        {
            if (clearButton != null)
                clearButton.gameObject.SetActive(WxBridge.AllowGm);
        }

        Button ClearButton(Transform parent, GameDatabase db)
        {
            Image face = Capsule(parent, "ClearNow", db != null ? db.rewardBtn : null,
                Vector2.zero, new Vector2(220f, 72f));
            RectTransform rect = face.rectTransform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-36f, -132f);
            Text label = Label(face.transform, "一键通关", new Vector2(0f, 2f), new Vector2(200f, 60f), 32, Color.white);
            label.fontStyle = FontStyle.Bold;
            Shade(label);
            return MakeHit(face);
        }

        /// <summary>步数牌正下方、一键通关左边。剩 5 步以内才亮。</summary>
        public void EnsureStepsAd(GameDatabase db)
        {
            if (stepsAdButton != null)
            {
                AdButton.Apply(stepsAdButton, db);
                return;
            }
            Transform parent = topBar != null ? topBar : transform;
            Transform existing = parent.Find("StepsAd");
            if (existing != null)
                stepsAdButton = existing.GetComponent<Button>();
            if (stepsAdButton != null)
            {
                AdButton.Apply(stepsAdButton, db);
                return;
            }

            Image face = Capsule(parent, "StepsAd", AdButton.Face(db), Vector2.zero, new Vector2(292f, 80f));
            if (face.sprite == null)
            {
                face.sprite = UiKit.Rounded;
                face.type = Image.Type.Sliced;
                face.color = new Color(1f, 0.72f, 0.18f, 1f);
            }
            RectTransform rect = face.rectTransform;
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-36f, -128f);
            rect.sizeDelta = new Vector2(360f, 76f);
            Text label = Label(face.transform, "看广告 +5步", new Vector2(0f, 2f), new Vector2(280f, 64f), 30, Color.white);
            label.fontStyle = FontStyle.Bold;
            stepsAdButton = MakeHit(face);
            AdButton.Apply(stepsAdButton, db);
            stepsAdButton.gameObject.SetActive(false);
        }

        Coroutine stepsAdPulse;

        public void SetStepsAd(bool show)
        {
            if (stepsAdButton == null) return;
            if (stepsAdButton.gameObject.activeSelf == show) return;
            stepsAdButton.gameObject.SetActive(show);
            if (clearButton != null)
            {
                RectTransform clearRect = clearButton.transform as RectTransform;
                clearRect.anchoredPosition = new Vector2(-36f, show ? -216f : -132f);
            }
            if (stepsAdPulse != null)
                StopCoroutine(stepsAdPulse);
            stepsAdPulse = null;
            stepsAdButton.transform.localScale = Vector3.one;
            stepsAdButton.transform.localRotation = Quaternion.identity;
            if (!show || !isActiveAndEnabled) return;
            stepsAdButton.transform.SetAsLastSibling();
            stepsAdPulse = StartCoroutine(PulseStepsAd());
        }

        System.Collections.IEnumerator PulseStepsAd()
        {
            RectTransform rect = stepsAdButton.transform as RectTransform;
            float t = 0f;
            while (stepsAdButton != null && stepsAdButton.gameObject.activeSelf)
            {
                t += Time.deltaTime;
                float beat = 0.5f + 0.5f * Mathf.Sin(t * 6.2f);
                float s = 1f + beat * 0.1f;
                rect.localScale = new Vector3(s, s, 1f);
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 3.4f) * 2.4f);
                yield return null;
            }
            stepsAdPulse = null;
        }

        void BuildPause(GameDatabase db)
        {
            pauseLayer = UiKit.Stretch(transform, "Pause");
            var dim = pauseLayer.gameObject.AddComponent<Image>();
            dim.color = new Color(0.16f, 0.07f, 0.1f, 0.55f);
            dim.raycastTarget = true;

            Image board = UiKit.Icon(pauseLayer, "Board", db != null ? db.gamePauseBoard : null,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(680f, 860f));
            board.preserveAspect = true;
            board.raycastTarget = true;
            if (board.sprite == null)
                board.sprite = UiKit.Rounded;

            Text title = Label(board.transform, "暂停一下", new Vector2(0f, 312f), new Vector2(560f, 90f), 50,
                Color.white);
            Shade(title);

            resumeButton = PauseButton(board.transform, "继续", db != null ? db.dressupSave : null, 120f,
                Color.white);
            restartButton = PauseButton(board.transform, "重新开始", db != null ? db.dressupTabOn : null, -35f,
                Cocoa);
            mapButton = PauseButton(board.transform, "返回首页", db != null ? db.dressupTabTrack : null, -190f,
                Color.white);

            pauseLayer.gameObject.SetActive(false);
            EnsureFail(db);
        }

        /// <summary>步数用完或闹钟响了。铺在棋盘上，不挡右上角的一键通关。</summary>
        public void EnsureFail(GameDatabase db)
        {
            if (failLayer != null)
            {
                Transform oldUndo = failLayer.Find("Board/Btn_撤回一步");
                if (oldUndo != null)
                    oldUndo.gameObject.SetActive(false);
                if (failAdButton != null)
                    AdButton.Apply(failAdButton, db);
                return;
            }
            failLayer = UiKit.Stretch(transform, "Fail");
            Image dim = failLayer.gameObject.AddComponent<Image>();
            dim.color = new Color(0.16f, 0.07f, 0.1f, 0.55f);
            dim.raycastTarget = true;

            Image board = UiKit.Icon(failLayer, "Board", db != null ? db.gamePauseBoard : null,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 20f), new Vector2(680f, 900f));
            board.preserveAspect = true;
            board.raycastTarget = true;
            if (board.sprite == null)
                board.sprite = UiKit.Rounded;

            failTitle = Label(board.transform, "步数用完了", new Vector2(0f, 318f), new Vector2(520f, 80f), 48, Color.white);
            failTitle.fontStyle = FontStyle.Bold;
            Shade(failTitle);
            failBody = Label(board.transform, "看广告，再加 5 步", new Vector2(0f, 210f), new Vector2(520f, 64f), 32, Cocoa);
            failBody.fontStyle = FontStyle.Bold;

            failAdButton = PauseButton(board.transform, "看广告 +5步", AdButton.Face(db), 80f, Cocoa);
            AdButton.Apply(failAdButton, db);
            failRestartButton = PauseButton(board.transform, "重新开始", db != null ? db.dressupSave : null, -160f, Color.white);
            failHomeButton = PauseButton(board.transform, "回到首页", db != null ? db.dressupTabTrack : null, -280f, Color.white);
            failLayer.gameObject.SetActive(false);
        }

        Text failTitle;
        Text failBody;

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
            var shown = new System.Collections.Generic.List<Button>();
            if (failAdButton != null && failAdButton.gameObject.activeSelf) shown.Add(failAdButton);
            if (failRestartButton != null) shown.Add(failRestartButton);
            if (failHomeButton != null) shown.Add(failHomeButton);
            float height = shown.Count > 3 ? 96f : 116f;
            float gap = shown.Count > 3 ? 108f : 150f;
            float top = shown.Count > 3 ? 118f : 110f;
            for (int i = 0; i < shown.Count; i++)
            {
                RectTransform rect = shown[i].transform as RectTransform;
                rect.sizeDelta = new Vector2(440f, height);
                rect.anchoredPosition = new Vector2(0f, top - i * gap);
            }
        }

        Button PauseButton(Transform parent, string text, Sprite sprite, float y, Color ink)
        {
            Image face = Capsule(parent, "Btn_" + text, sprite, new Vector2(0f, y), new Vector2(440f, 116f));
            Text label = Label(face.transform, text, new Vector2(0f, 6f), new Vector2(420f, 80f), 42, ink);
            if (ink == Color.white)
                Shade(label);
            return MakeHit(face);
        }

        public void ShowPause(bool on)
        {
            if (pauseLayer == null) return;
            pauseLayer.gameObject.SetActive(on);
            if (on)
                pauseLayer.SetAsLastSibling();
        }

        /// <summary>底部手持位右侧的「临时挂钩」槽位，看广告解锁本局全程可用。</summary>
        public void EnsureHook(GameDatabase db)
        {
            Transform host = boardRoot != null ? (Transform)boardRoot : transform;
            if (holdSlot != null)
                holdSlot.anchoredPosition = new Vector2(-56f, TrayTop + 176f);

            if (hookSlot == null)
            {
                Transform existing = host.Find("HookSlot");
                if (existing != null)
                    hookSlot = existing as RectTransform;
            }
            if (hookSlot == null)
            {
                hookSlot = UiKit.Rect(host, "HookSlot", new Vector2(0.5f, 0f),
                    new Vector2(288f, TrayTop + 166f), new Vector2(188f, 198f));
            }
            hookSlot.anchoredPosition = new Vector2(288f, TrayTop + 166f);
            hookSlot.sizeDelta = new Vector2(188f, 198f);

            if (hookFace == null)
            {
                Transform t = hookSlot.Find("Face");
                hookFace = t != null ? t.GetComponent<Image>() : null;
                if (hookFace == null)
                {
                    Sprite card = db != null && db.dressupCard != null ? db.dressupCard : UiKit.Octagon;
                    hookFace = UiKit.Icon(hookSlot, "Face", card, new Vector2(0.5f, 0.5f),
                        new Vector2(0f, 8f), new Vector2(174f, 182f));
                    hookFace.preserveAspect = false;
                }
            }

            if (hookHanger == null)
            {
                Transform t = hookSlot.Find("HangerMark");
                hookHanger = t != null ? t.GetComponent<Image>() : null;
                if (hookHanger == null)
                {
                    Sprite h = db != null && db.iconHanger != null ? db.iconHanger : UiKit.Circle;
                    hookHanger = UiKit.Icon(hookSlot, "HangerMark", h, new Vector2(0.5f, 1f),
                        new Vector2(0f, -34f), new Vector2(88f, 60f));
                    hookHanger.preserveAspect = true;
                    hookHanger.color = new Color(1f, 1f, 1f, 0.78f);
                }
            }

            if (hookAdPill == null)
            {
                Transform t = hookSlot.Find("CaptionPill");
                hookAdPill = t != null ? t.GetComponent<Image>() : null;
                if (hookAdPill == null)
                {
                    Sprite pill = AdButton.Face(db) ?? UiKit.Rounded;
                    hookAdPill = Capsule(hookSlot, "CaptionPill", pill, new Vector2(0f, -72f),
                        new Vector2(184f, 54f));
                    hookAdPill.raycastTarget = false;
                    Sprite mark = AdButton.Mark(db);
                    Image adIcon = UiKit.Icon(hookAdPill.transform, "AdMark", mark, new Vector2(0f, 0.5f),
                        new Vector2(26f, 1f), new Vector2(34f, 34f));
                    adIcon.preserveAspect = true;
                    adIcon.raycastTarget = false;
                    adIcon.gameObject.SetActive(mark != null);
                    hookCaption = Label(hookAdPill.transform, "临时挂钩", new Vector2(14f, 2f),
                        new Vector2(138f, 44f), 24, Cocoa);
                }
            }
            if (hookCaption == null && hookAdPill != null)
            {
                Transform t = hookAdPill.transform.Find("Text");
                if (t != null) hookCaption = t.GetComponent<Text>();
            }

            if (hookButton == null)
            {
                hookButton = hookFace.GetComponent<Button>();
                if (hookButton == null)
                    hookButton = MakeHit(hookFace);
                PressScale.Attach(hookButton, 0.90f);
            }

            EnsureToolAdBadges(db);
        }

        public void EnsureToolAdBadges(GameDatabase db)
        {
            swapAdMark = EnsureOneToolAdMark(swapCount, db);
            shuffleAdMark = EnsureOneToolAdMark(shuffleCount, db);
        }

        static Image EnsureOneToolAdMark(Text countLabel, GameDatabase db)
        {
            Sprite mark = AdButton.Mark(db);
            if (countLabel == null || mark == null) return null;
            Transform badge = countLabel.transform.parent;
            if (badge == null) return null;
            Transform existing = badge.Find("VideoMark");
            Image img = existing != null ? existing.GetComponent<Image>() : null;
            if (img == null)
            {
                img = UiKit.Icon(badge, "VideoMark", mark, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 1f), new Vector2(44f, 44f));
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            img.sprite = mark;
            img.gameObject.SetActive(false);
            return img;
        }

        public void PaintHook(GameDatabase db, bool unlocked, bool hasHookItem, bool handEmpty)
        {
            if (hookFace == null) return;
            if (db != null)
            {
                Sprite unlockedCard = db.dressupCard != null ? db.dressupCard : UiKit.Octagon;
                Sprite lockedCard = db.dressupCardLock != null ? db.dressupCardLock : unlockedCard;
                hookFace.sprite = unlocked ? unlockedCard : lockedCard;
            }
            if (hookHanger != null)
                hookHanger.color = new Color(1f, 1f, 1f, hasHookItem ? 0.35f : (unlocked ? 0.92f : 0.68f));

            if (hookAdPill == null) return;
            Transform adMark = hookAdPill.transform.Find("AdMark");
            bool showAd = !unlocked && adMark != null && AdButton.Mark(db) != null;
            if (adMark != null)
                adMark.gameObject.SetActive(showAd);

            Sprite pill = !unlocked
                ? (AdButton.Face(db) ?? UiKit.Rounded)
                : (db != null && db.dressupBtnCream != null ? db.dressupBtnCream : UiKit.Rounded);
            UiKit.FitPill(hookAdPill, pill, 54f);

            if (hookCaption != null)
            {
                hookCaption.rectTransform.anchoredPosition = new Vector2(showAd ? 15f : 0f, 2f);
                hookCaption.rectTransform.sizeDelta = new Vector2(showAd ? 136f : 168f, 44f);
                hookCaption.text = !unlocked
                    ? "临时挂钩"
                    : !hasHookItem
                        ? "点此暂存"
                        : handEmpty
                            ? "点此取回"
                            : "点此互换";
            }
            hookAdPill.transform.SetAsLastSibling();
        }

        public void SetFailAdCaption(string caption)
        {
            if (failAdButton == null) return;
            Text t = failAdButton.GetComponentInChildren<Text>();
            if (t != null)
                t.text = caption;
        }

        public void SetStepsAdCaption(string caption)
        {
            if (stepsAdButton == null) return;
            Text t = stepsAdButton.GetComponentInChildren<Text>();
            if (t != null)
                t.text = caption;
        }

        public void SetCounts(int swaps, int shuffles)
        {
            UpdateToolBadge(swapCount, swapAdMark, swaps);
            UpdateToolBadge(shuffleCount, shuffleAdMark, shuffles);
            Dim(swapButton, true);
            Dim(shuffleButton, true);
        }

        static void UpdateToolBadge(Text label, Image adMark, int count)
        {
            if (label == null) return;
            bool has = count > 0;
            if (adMark != null && adMark.sprite != null)
            {
                adMark.gameObject.SetActive(!has);
                label.gameObject.SetActive(has);
                if (has) label.text = count.ToString();
                Image badgeBg = label.transform.parent != null ? label.transform.parent.GetComponent<Image>() : null;
                if (badgeBg != null)
                    badgeBg.color = has ? Color.white : new Color32(0x76, 0xDF, 0xA8, 0xFF);
                return;
            }
            label.gameObject.SetActive(true);
            label.text = has ? count.ToString() : "视频";
            label.fontSize = has ? 32 : 20;
        }

        public void SetSwapArmed(bool armed)
        {
            if (swapButton == null) return;
            float rest = armed ? 1.08f : 1f;
            var press = swapButton.GetComponent<PressScale>();
            if (press != null)
                press.Rest = rest;
            else
                swapButton.transform.localScale = Vector3.one * rest;
        }

        static void Dim(Button button, bool ready)
        {
            if (button == null) return;
            var face = button.targetGraphic as Image;
            if (face != null)
                face.color = ready ? Color.white : new Color(0.78f, 0.74f, 0.76f, 1f);
        }

        public void ApplyTheme(Sprite background, Sprite hanger, Sprite rodSprite, int columns)
        {
            if (backdrop != null && background != null)
                backdrop.sprite = background;
            if (rod != null && rodSprite != null)
                rod.sprite = rodSprite;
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

        public void LayoutHangers(int columns)
        {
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
            Bind(gear != null ? gear.GetComponent<Button>() : null, onGear);
            Bind(resumeButton, onResume);
            Sfx.BindSilent(restartButton, onRestart);
            Bind(mapButton, onMap);
            PressScale.Attach(swapButton, 0.88f);
            PressScale.Attach(undoButton, 0.88f);
            PressScale.Attach(shuffleButton, 0.88f);
            PressScale.Attach(gear, 0.86f);
            PressScale.Attach(clearButton, 0.92f);
            PressScale.Attach(resumeButton, 0.94f);
            PressScale.Attach(restartButton, 0.94f);
            PressScale.Attach(mapButton, 0.94f);
        }

        Coroutine toastRoutine;

        /// <summary>提示弹出来，停一会儿自己淡掉；sticky 的一直留着，直到下一条把它顶掉。</summary>
        public void ShowToast(string message, bool sticky = false)
        {
            if (toastLabel == null) return;
            if (toastRoutine != null)
                StopCoroutine(toastRoutine);
            toastRoutine = null;
            toastLabel.text = message;
            Color c = toastLabel.color;
            c.a = 1f;
            toastLabel.color = c;
            toastLabel.rectTransform.localScale = Vector3.one;
            if (string.IsNullOrEmpty(message) || !isActiveAndEnabled) return;
            toastRoutine = StartCoroutine(ToastRoutine(sticky));
        }

        System.Collections.IEnumerator ToastRoutine(bool sticky)
        {
            RectTransform rect = toastLabel.rectTransform;
            float t = 0f;
            while (t < 0.22f)
            {
                t += Time.deltaTime;
                rect.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(t / 0.22f, 2.4f));
                yield return null;
            }
            rect.localScale = Vector3.one;
            if (sticky)
            {
                toastRoutine = null;
                yield break;
            }
            yield return new WaitForSeconds(2.2f);
            t = 0f;
            Color c = toastLabel.color;
            while (t < 0.35f)
            {
                t += Time.deltaTime;
                c.a = 1f - t / 0.35f;
                toastLabel.color = c;
                yield return null;
            }
            toastLabel.text = "";
            c.a = 1f;
            toastLabel.color = c;
            toastRoutine = null;
        }

        static readonly Color StepsWarnInk = new Color32(0xFF, 0xE0, 0x3A, 0xFF);
        int lastSteps = -1;
        Coroutine stepsRoutine;

        /// <summary>每走一步步数牌跳一下；剩 5 步以内字变黄、牌子一直轻轻跳，剩 5 步和最后 1 步各响一声提醒。</summary>
        public void SetSteps(int left, bool animate)
        {
            if (movesLabel == null) return;
            movesLabel.text = "剩余 " + left + " 步";
            bool low = left <= 5;
            movesLabel.color = low ? StepsWarnInk : Color.white;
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

        System.Collections.IEnumerator StepsRoutine(bool punch, bool low)
        {
            RectTransform rect = stepsPlate.rectTransform;
            float t = 0f;
            if (punch)
            {
                const float duration = 0.32f;
                while (t < duration)
                {
                    t += Time.deltaTime;
                    float k = t / duration;
                    float s = Ease.Spring(k, 1.6f, 4f) * (low ? 0.22f : 0.14f);
                    rect.localScale = new Vector3(1f + s, 1f + s, 1f);
                    if (low)
                        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(k * Mathf.PI * 6f) * 6f * (1f - k));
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
            while (true)
            {
                t += Time.deltaTime;
                float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 5.2f)), 6f);
                rect.localScale = Vector3.one * (1f + beat * 0.08f);
                yield return null;
            }
        }

        static Image Capsule(Transform parent, string name, Sprite sprite, Vector2 offset, Vector2 size)
        {
            Image image = UiKit.Icon(parent, name, sprite, new Vector2(0.5f, 0.5f), offset, size);
            image.preserveAspect = false;
            if (sprite != null && sprite.border.sqrMagnitude > 0f)
            {
                image.type = Image.Type.Sliced;
                image.pixelsPerUnitMultiplier = sprite.rect.height / size.y;
            }
            return image;
        }

        static Text Label(Transform parent, string text, Vector2 offset, Vector2 size, int fontSize, Color color)
        {
            Text label = UiKit.Label(parent, "Text", text, new Vector2(0.5f, 0.5f), offset, size, fontSize, color);
            label.fontStyle = FontStyle.Normal;
            label.raycastTarget = false;
            return label;
        }

        static void Shade(Text label)
        {
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = TextShade;
            shadow.effectDistance = new Vector2(0f, -3f);
        }

        static Button MakeHit(Image image)
        {
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            return button;
        }

        static void Bind(Button button, UnityAction action)
        {
            Sfx.BindClick(button, action);
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
