using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GameHud
    {
        Image stand, oakFloor, levelPlaque, heroHeartBubble, lowStepsGlow;
        Coroutine heartPopRoutine;
        float topCapsuleLift;
        public int ActiveWardrobeTheme { get; private set; }

        /// <summary>低步数（<=5）场景化红光内框告警脉冲（替代死板文字提醒）。</summary>
        void SetLowStepsGlowAlpha(float alpha)
        {
            if (lowStepsGlow == null) return;
            bool show = alpha > 0.01f;
            if (lowStepsGlow.gameObject.activeSelf != show)
                lowStepsGlow.gameObject.SetActive(show);
            if (show)
                lowStepsGlow.color = new Color(1f, 1f, 1f, alpha);
        }

        /// <summary>
        /// 按 5 关一轮自动轮换高体积感 3D 蓝莓衣柜内景（0=经典法式正蓝，1=纯净浅紫蓝），
        /// 1000 关长线游玩杜绝审美疲劳，同时保持 100% 相同 3D 柜体几何与 9-Slice 边界。
        /// </summary>
        public int ApplyWardrobeTheme(int levelIndex)
        {
            int theme = (Mathf.Max(0, levelIndex - 1) / 5) % 2;
            ActiveWardrobeTheme = theme;
            if (tray != null)
            {
                // 同一套柜体轮换两种光色，避免章节切换时跳回旧木框。
                tray.color = theme == 1 ? new Color32(255, 240, 255, 255) : Color.white;
            }
            return theme;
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
            // 下方 78% 依次为清爽浅蓝墙 (sunlit_mint_wall) -> 蓝紫地板与白踢脚线 (sunlit_oak_floor) -> 蓝莓色立体圆角衣柜 (berry_well, 9-Slice, 完整保留底脚不裁切！)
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

            // 高体积感 3D 立体圆角蓝莓衣柜（默认经典法式正蓝，按章节轮换纯净浅紫蓝，短柜脚稳踩在蓝紫地板上！）
            tray = UiKit.Backdrop(transform, Ui3DKits.GetSprite("berry_well"));
            tray.type = Image.Type.Sliced;
            tray.pixelsPerUnitMultiplier = 1.72f;
            tray.preserveAspect = false;
            Ui3DKits.AddSoftShadow(tray, new Vector2(0f, -12f), new Color(0.10f, 0.17f, 0.42f, 0.30f));

            // 场景化低步数（<=5步）内沿珊瑚红光脉冲框（对标 Parking Jam Flow 满载红边告警，零干扰文字）
            Sprite glowRimSp = Ui3DKits.GetSprite("low_steps_glow", false);
            if (glowRimSp != null)
            {
                RectTransform glowRt = UiKit.Stretch(tray.transform, "LowStepsGlow");
                glowRt.offsetMin = new Vector2(54f, 84f);
                glowRt.offsetMax = new Vector2(-54f, -56f);
                lowStepsGlow = glowRt.gameObject.AddComponent<Image>();
                lowStepsGlow.sprite = glowRimSp;
                lowStepsGlow.type = Image.Type.Sliced;
                lowStepsGlow.pixelsPerUnitMultiplier = 1.4f;
                lowStepsGlow.raycastTarget = false;
                lowStepsGlow.color = new Color(1f, 1f, 1f, 0f);
                lowStepsGlow.gameObject.SetActive(false);
            }

            // 只拉长杆身，圆珠按原图 72 像素高等比缩到 48 设计单位。
            rod = UiKit.Icon(transform, "Rail", Ui3DKits.GetSprite("atelier_rail"),
                new Vector2(.5f, 1f), Vector2.zero, new Vector2(968f, 48f));
            rod.type = Image.Type.Sliced;
            rod.pixelsPerUnitMultiplier = 72f / 48f;
            rod.color = Color.white;
            rod.preserveAspect = false;

            // 顶部阳光舞台里的粉色爱心小气泡（陪伴真 3D 少女+小猫，成列时欢呼弹跳！）
            heroHeartBubble = UiKit.Icon(transform, "HeroHeartBubble", Ui3DKits.GetSprite("sunlit_heart_bubble"),
                new Vector2(.5f, 1f), new Vector2(158f, -210f), new Vector2(92f, 82f));
            heroHeartBubble.preserveAspect = true;
            heroHeartBubble.raycastTarget = false;

            boardRoot = UiKit.Stretch(transform, "Board");
            Sprite hangerSp = Ui3DKits.GetSprite("wardrobe_hanger", false) ?? Ui3DKits.GetSprite("berry_hanger");
            for (int i = 0; i < MaxHangers; i++)
            {
                hangers[i] = UiKit.Icon(boardRoot, "Pin_" + i, hangerSp,
                    new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 78f);
                hangers[i].preserveAspect = true;
                hangers[i].gameObject.SetActive(false);
            }

            stand = UiKit.Icon(boardRoot, "Stand", Ui3DKits.GetSprite("berry_stand"),
                new Vector2(.5f, 0f), Vector2.zero, new Vector2(246f, 114f));
            stand.preserveAspect = true;
            Ui3DKits.AddSoftShadow(stand, new Vector2(0f, -6f), new Color(0.18f, 0.26f, 0.48f, 0.28f));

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

            // 衣柜顶沿与上方舞台对齐，挂杆位于内框。
            float cabinetTopFromTop = top + stage.RailY - 56f;
            float cabinetBottomFromBottom = bottom + StageLayout.DockTop - 16f;

            // 浅蓝墙从屏底铺至衣柜顶沿（顶部 ~22% 完全透明，实时露出真 3D 阳光精品屋人偶+小猫！）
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

            // 蓝莓色 3D 立体衣柜
            if (tray != null)
            {
                tray.rectTransform.offsetMin = new Vector2(12f, cabinetBottomFromBottom);
                tray.rectTransform.offsetMax = new Vector2(-12f, -cabinetTopFromTop);
            }

            rod.rectTransform.anchoredPosition = new Vector2(0f, -top - stage.RailY);

            // 微信真机全面屏 TopPad 包含右上角胶囊高度；左暂停与中关卡牌可安全上抬至胶囊平行高度（彻底释放人物头顶空间），
            // 右侧步数牌稳居胶囊正下方且偏右（在木斗柜上方，零压盖人物！）
            topCapsuleLift = Mathf.Clamp((top - 114f) * 0.62f, 0f, 64f);
            if (gear != null)
                gear.rectTransform.anchoredPosition = new Vector2(-446f, -26f + topCapsuleLift);
            if (levelPlaque != null)
                levelPlaque.rectTransform.anchoredPosition = new Vector2(0f, -26f + topCapsuleLift);
            if (stepsPlate != null)
                stepsPlate.rectTransform.anchoredPosition = new Vector2(356f, -28f);

            LayoutButtons();

            // 同步顶部 3D 阳光精品屋人偶小舞台视口高度（顶栏底沿 + 34px 呼吸净空，彻底告别压头发！）
            float effectiveLevelBottom = top - topCapsuleLift + 111f;
            float cabinetTopVpY = 1f - cabinetTopFromTop / canvasH;
            float topBarBottomVpY = 1f - (effectiveLevelBottom + 34f) / canvasH;
            HeroStageSingleton.Instance?.SetGameStageHorizon(cabinetTopVpY, topBarBottomVpY);

            if (heroHeartBubble != null)
            {
                float bubbleY = -(effectiveLevelBottom + Mathf.Max(42f, (cabinetTopFromTop - effectiveLevelBottom) * 0.44f));
                heroHeartBubble.rectTransform.anchoredPosition = new Vector2(154f, bubbleY);
            }

            for (int i = 0; i < hangers.Length; i++)
            {
                hangers[i].gameObject.SetActive(i < stage.Columns);
                // 挂钩内侧贴住杆身上沿，横梁落在第一件裙子的领口上方。
                const float pinHeight = 74f;
                float width = Mathf.Min(stage.Pitch * .90f, 112f);
                hangers[i].preserveAspect = true;
                hangers[i].rectTransform.sizeDelta = new Vector2(width, pinHeight);
                hangers[i].rectTransform.anchoredPosition = new Vector2(stage.X(i),
                    -stage.RailY - StageLayout.PinHeight + pinHeight * .5f);
                hangers[i].rectTransform.localScale = Vector3.one;
            }
            // 将奶油绒面展台与临时挂钩整体稳稳落入高体积感 3D 蓝莓衣柜内壁底板之上，零压边！
            holdSlot.anchoredPosition = new Vector2(0f, stage.HoldY + 38f);
            stand.rectTransform.anchoredPosition = new Vector2(0f, stage.HoldY - stage.HeldSize * .32f + 28f);
            hookSlot.anchoredPosition = new Vector2(316f, stage.HoldY + 30f);
            if (toastPill != null)
            {
                RectTransform tr = toastPill.rectTransform;
                tr.anchorMin = new Vector2(0.5f, 0f);
                tr.anchorMax = new Vector2(0.5f, 0f);
                tr.anchoredPosition = new Vector2(0f, stage.HoldY + stage.HeldSize * 0.5f + 72f);
            }
            ApplyResponsiveDockLayout();
        }

        void BuildTopBar(GameDatabase db)
        {
            topBar = UiKit.Stretch(transform, "TopBar");
            var anchor = new Vector2(.5f, 1f);

            // 左：清透皇家蓝 3D 立体暂停钮（与关卡牌/步数牌统一商业蓝家族，在蓝色墙面前醒目清透！）
            gear = UiKit.Icon(topBar, "Gear", Ui3DKits.GetSprite("soft_blue"), anchor,
                new Vector2(-446f, -26f), new Vector2(96f, 96f));
            gear.preserveAspect = true;
            gear.raycastTarget = true;
            Ui3DKits.AddSoftShadow(gear, new Vector2(0f, -5f), new Color(0.14f, 0.28f, 0.56f, 0.30f));
            MakeHit(gear);
            Ui3DPressSquish.Attach(gear, .92f);

            // 中：皇家天蓝 3D 釉面关卡牌（高饱和蓝白立体糖果字，绝不与背景融色，位置抬高零压人物！）
            RectTransform plaqueRt = UiKit.Rect(topBar, "LevelPlaque", anchor, new Vector2(0f, -26f), new Vector2(304f, 82f));
            levelPlaque = plaqueRt.gameObject.AddComponent<Image>();
            levelPlaque.raycastTarget = false;
            Ui3DKits.ApplySprite(levelPlaque, "soft_bar_blue", new Vector2(304f, 82f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(levelPlaque, new Vector2(0f, -5f), new Color(0.14f, 0.28f, 0.56f, 0.28f));

            levelLabel = Ui3DKits.MakeText(plaqueRt, "Level", "", Vector2.one * .5f, new Vector2(0f, 3f),
                new Vector2(270f, 64f), 43, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            levelLabel.resizeTextForBestFit = true;
            levelLabel.resizeTextMinSize = 26;
            levelLabel.resizeTextMaxSize = 38;
            Ui3DKits.ApplyCandyText(levelLabel, Ui3DKits.StrokeTeal, 2.4f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xE8, 0xF5, 0xFF, 0xFF),
                bottomLip: 1.10f, shadowAlpha: 0.24f);

            BuildButtons();

            // 右：同系皇家天蓝 3D 釉面步数胶囊（低步数 <=5 自动切高饱和草莓红 soft_bar_rose！）
            RectTransform stepsRt = UiKit.Rect(topBar, "Steps", anchor, new Vector2(356f, -28f), new Vector2(254f, 78f));
            stepsPlate = stepsRt.gameObject.AddComponent<Image>();
            stepsPlate.raycastTarget = false;
            Ui3DKits.ApplySprite(stepsPlate, "soft_bar_blue", new Vector2(254f, 78f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(stepsPlate, new Vector2(0f, -5f), new Color(0.14f, 0.28f, 0.56f, 0.28f));

            movesLabel = Ui3DKits.MakeText(stepsRt, "Moves", "", Vector2.one * .5f,
                new Vector2(0f, 3f), new Vector2(222f, 56f), 34, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            movesLabel.resizeTextForBestFit = true;
            movesLabel.resizeTextMinSize = 24;
            movesLabel.resizeTextMaxSize = 34;
            Ui3DKits.ApplyCandyText(movesLabel, Ui3DKits.StrokeTeal, 2.3f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xE8, 0xF5, 0xFF, 0xFF),
                bottomLip: 1.08f, shadowAlpha: 0.24f);

            EnsureStepsAd(db);
        }
    }
}
