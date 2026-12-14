using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GameHud
    {
        Image stand, oakFloor, levelPlaque, heroHeartBubble;
        Coroutine heartPopRoutine;
        readonly Image[] progress = new Image[MaxHangers];

        public void SetProgress(int solved, int total)
        {
            for (int i = 0; i < progress.Length; i++)
            {
                var dot = progress[i];
                if (i >= solved) dot.rectTransform.localScale = Vector3.one;
                dot.gameObject.SetActive(i < total);
                if (i >= total) continue;
                dot.rectTransform.anchoredPosition = new Vector2((i - (total - 1) * .5f) * 24f, -94f);
                bool lit = i < solved;
                if (lit && dot.color.a < .95f && Application.isPlaying && isActiveAndEnabled)
                    StartCoroutine(PulseButton(dot.rectTransform));
                dot.color = lit ? new Color32(42, 206, 134, 255) : new Color32(236, 214, 186, 210);
            }
        }

        public void PopHeroHeart()
        {
            if (heroHeartBubble == null || !isActiveAndEnabled || !Application.isPlaying) return;
            if (heartPopRoutine != null) StopCoroutine(heartPopRoutine);
            heartPopRoutine = StartCoroutine(PopHeartRoutine());
        }

        System.Collections.IEnumerator PopHeartRoutine()
        {
            RectTransform rt = heroHeartBubble.rectTransform;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.36f)
            {
                float s = 1f + 0.36f * Mathf.Sin(t * Mathf.PI);
                rt.localScale = Vector3.one * s;
                yield return null;
            }
            rt.localScale = Vector3.one;
            heartPopRoutine = null;
        }

        static System.Collections.IEnumerator PulseButton(RectTransform target)
        {
            for (float t = 0; t < 1; t += Time.deltaTime / .26f)
            {
                target.localScale = Vector3.one * (1 + .46f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            target.localScale = Vector3.one;
        }

        static void Skin(Image target, string key)
        {
            target.type = Image.Type.Simple;
            target.preserveAspect = false;
            target.sprite = Ui3DKits.GetSprite(key);
            target.color = Color.white;
        }

        void BuildStage()
        {
            // Scheme A 阳光蜜桃薄荷舞台：
            // 顶部 ~22% 保持透明直通真 3D 阳光精品屋人偶+小猫小舞台；
            // 下方 78% 依次为清爽薄荷奶墙 (sunlit_mint_wall) -> 暖橡木地板与白踢脚线 (sunlit_oak_floor) -> 奶油橡木立体圆角衣柜 (berry_well, 9-Slice, 完整保留底脚不裁切！)
            backdrop = UiKit.Backdrop(transform, Ui3DKits.GetSprite("sunlit_mint_wall") ?? Ui3DKits.GetSprite("berry_bg"));
            backdrop.preserveAspect = false;

            RectTransform floorRt = UiKit.Rect(transform, "OakFloor", new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1080f, 244f));
            floorRt.anchorMin = new Vector2(0f, 0f);
            floorRt.anchorMax = new Vector2(1f, 0f);
            floorRt.pivot = new Vector2(0.5f, 0f);
            floorRt.offsetMin = Vector2.zero;
            floorRt.offsetMax = new Vector2(0f, 244f);
            oakFloor = floorRt.gameObject.AddComponent<Image>();
            oakFloor.sprite = Ui3DKits.GetSprite("sunlit_oak_floor");
            oakFloor.preserveAspect = false;
            oakFloor.raycastTarget = false;

            // 奶油橡木 3D 立体圆角衣柜（无 Mask 裁切，短木腿稳踩在暖橡木地板上！）
            tray = UiKit.Backdrop(transform, Ui3DKits.GetSprite("berry_well"));
            tray.type = Image.Type.Sliced;
            tray.pixelsPerUnitMultiplier = 1.65f;
            tray.preserveAspect = false;
            Ui3DKits.AddSoftShadow(tray, new Vector2(0f, -10f), new Color(0.32f, 0.22f, 0.14f, 0.26f));

            // 哑光香槟金挂衣杆（9-Slice 水平拉伸，两端球头绝不压扁）
            rod = UiKit.Icon(transform, "Rail", Ui3DKits.GetSprite("atelier_rail"),
                new Vector2(.5f, 1f), Vector2.zero, new Vector2(968f, 34f));
            rod.type = Image.Type.Sliced;
            rod.pixelsPerUnitMultiplier = 1.45f;
            rod.color = Color.white;
            rod.preserveAspect = false;

            // 顶部阳光舞台里的粉色爱心小气泡（陪伴真 3D 少女+小猫，成列时欢呼弹跳！）
            heroHeartBubble = UiKit.Icon(transform, "HeroHeartBubble", Ui3DKits.GetSprite("sunlit_heart_bubble"),
                new Vector2(.5f, 1f), new Vector2(158f, -210f), new Vector2(92f, 82f));
            heroHeartBubble.preserveAspect = true;
            heroHeartBubble.raycastTarget = false;

            boardRoot = UiKit.Stretch(transform, "Board");
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Pin_" + i, Ui3DKits.GetSprite("berry_hanger"),
                    new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 72f);
                hangers[i].preserveAspect = true;
                hangers[i].gameObject.SetActive(false);
            }

            stand = UiKit.Icon(boardRoot, "Stand", Ui3DKits.GetSprite("berry_stand"),
                new Vector2(.5f, 0f), Vector2.zero, new Vector2(246f, 114f));
            stand.preserveAspect = true;
            Ui3DKits.AddSoftShadow(stand, new Vector2(0f, -6f), new Color(0.24f, 0.45f, 0.46f, 0.28f));

            holdSlot = UiKit.Rect(boardRoot, "Hold", new Vector2(.5f, 0f), Vector2.zero,
                new Vector2(240f, 240f));
        }

        public void SetStageLayout(StageLayout stage)
        {
            if (Use3DBoardChrome) return;
            float top = ScreenFit.TopPad;
            float bottom = ScreenFit.BottomPad;
            float canvasH = ScreenFit.CanvasH > 100f ? ScreenFit.CanvasH : ScreenFit.DesignH;

            boardRoot.offsetMin = new Vector2(0f, bottom);
            boardRoot.offsetMax = new Vector2(0f, -top);

            // 衣柜顶沿与阳光小舞台分隔木条精准对齐
            float cabinetTopFromTop = top + stage.RailY - 46f;
            float cabinetBottomFromBottom = bottom + StageLayout.DockTop - 36f;

            // 薄荷墙从屏底铺至衣柜顶沿（顶部 ~22% 完全透明，实时露出真 3D 阳光精品屋人偶+小猫！）
            if (backdrop != null)
            {
                backdrop.rectTransform.offsetMin = Vector2.zero;
                backdrop.rectTransform.offsetMax = new Vector2(0f, -(cabinetTopFromTop + 14f));
            }
            if (oakFloor != null)
            {
                float floorH = Mathf.Max(228f, bottom + 228f);
                oakFloor.rectTransform.offsetMin = Vector2.zero;
                oakFloor.rectTransform.offsetMax = new Vector2(0f, floorH);
            }

            // 奶油橡木 3D 立体衣柜
            if (tray != null)
            {
                tray.rectTransform.offsetMin = new Vector2(12f, cabinetBottomFromBottom);
                tray.rectTransform.offsetMax = new Vector2(-12f, -cabinetTopFromTop);
            }

            rod.rectTransform.anchoredPosition = new Vector2(0f, -top - stage.RailY);

            // 同步顶部 3D 阳光精品屋人偶小舞台视口高度（顶栏下沿留足 36px 呼吸空间，绝不压头顶进度点！）
            float cabinetTopVpY = 1f - cabinetTopFromTop / canvasH;
            float topBarBottomVpY = 1f - (top + 114f) / canvasH;
            HeroStageSingleton.Instance?.SetGameStageHorizon(cabinetTopVpY, topBarBottomVpY);

            if (heroHeartBubble != null)
            {
                float bubbleY = -(top + 118f + Mathf.Max(36f, (cabinetTopFromTop - top - 118f) * 0.36f));
                heroHeartBubble.rectTransform.anchoredPosition = new Vector2(154f, bubbleY);
            }

            for (int i = 0; i < hangers.Length; i++)
            {
                hangers[i].gameObject.SetActive(i < stage.Columns);
                float width = Mathf.Min(stage.Pitch * .82f, 118f);
                hangers[i].preserveAspect = true;
                hangers[i].rectTransform.sizeDelta = new Vector2(width, 76f);
                hangers[i].rectTransform.anchoredPosition = new Vector2(stage.X(i), -stage.RailY - 26f);
                hangers[i].rectTransform.localScale = Vector3.one;
            }
            // 将奶油绒面展台与免费挂钩整体稳稳落入木衣柜内部底板之上，绝不压出下沿木框！
            holdSlot.anchoredPosition = new Vector2(0f, stage.HoldY + 26f);
            stand.rectTransform.anchoredPosition = new Vector2(0f, stage.HoldY - stage.HeldSize * .32f + 16f);
            hookSlot.anchoredPosition = new Vector2(316f, stage.HoldY + 18f);
            if (toastPill != null)
            {
                RectTransform tr = toastPill.rectTransform;
                tr.anchorMin = new Vector2(0.5f, 0f);
                tr.anchorMax = new Vector2(0.5f, 0f);
                tr.anchoredPosition = new Vector2(0f, stage.HoldY + stage.HeldSize * 0.5f + 64f);
            }
            ApplyResponsiveDockLayout();
        }

        void BuildTopBar(GameDatabase db)
        {
            topBar = UiKit.Stretch(transform, "TopBar");
            var anchor = new Vector2(.5f, 1f);

            // 左：青瓷金边立体圆形暂停钮（已内置奶油双竖条，不再叠旧白图标）
            gear = UiKit.Icon(topBar, "Gear", Ui3DKits.GetSprite("soft_blue"), anchor,
                new Vector2(-446f, -46f), new Vector2(102f, 102f));
            gear.preserveAspect = true;
            gear.raycastTarget = true;
            Ui3DKits.AddSoftShadow(gear, new Vector2(0f, -5f), new Color(0.40f, 0.25f, 0.16f, 0.28f));
            MakeHit(gear);
            Ui3DPressSquish.Attach(gear, .92f);

            // 中：奶油蜂蜜金边框立体关卡牌（居中对齐，暖可可圆体字，零脏黑硬描边！）
            RectTransform plaqueRt = UiKit.Rect(topBar, "LevelPlaque", anchor, new Vector2(0f, -46f), new Vector2(304f, 88f));
            levelPlaque = plaqueRt.gameObject.AddComponent<Image>();
            levelPlaque.raycastTarget = false;
            Ui3DKits.ApplySprite(levelPlaque, "sunlit_level_plaque", new Vector2(304f, 88f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(levelPlaque, new Vector2(0f, -5f), new Color(0.42f, 0.26f, 0.16f, 0.26f));

            levelLabel = Ui3DKits.MakeText(plaqueRt, "Level", "", Vector2.one * .5f, new Vector2(0f, 3f),
                new Vector2(264f, 64f), 42, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            levelLabel.resizeTextForBestFit = true;
            levelLabel.resizeTextMinSize = 28;
            levelLabel.resizeTextMaxSize = 42;

            for (int i = 0; i < progress.Length; i++)
                progress[i] = UiKit.Icon(topBar, "Progress_" + i, Ui3DKits.GetSprite("berry_button"), anchor, Vector2.zero, Vector2.one * 18f);

            // 右：薄荷青瓷奶油步数胶囊（避让微信右上角，与关卡牌视觉平衡）
            RectTransform stepsRt = UiKit.Rect(topBar, "Steps", anchor, new Vector2(356f, -46f), new Vector2(270f, 88f));
            stepsPlate = stepsRt.gameObject.AddComponent<Image>();
            stepsPlate.raycastTarget = false;
            Ui3DKits.ApplySprite(stepsPlate, "soft_counter", new Vector2(270f, 88f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(stepsPlate, new Vector2(0f, -5f), new Color(0.32f, 0.36f, 0.34f, 0.24f));

            movesLabel = Ui3DKits.MakeText(stepsRt, "Moves", "", Vector2.one * .5f,
                new Vector2(0f, 3f), new Vector2(232f, 62f), 36, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            movesLabel.resizeTextForBestFit = true;
            movesLabel.resizeTextMinSize = 26;
            movesLabel.resizeTextMaxSize = 36;

            EnsureStepsAd(db);
        }
    }
}
