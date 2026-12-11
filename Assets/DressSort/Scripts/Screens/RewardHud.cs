using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 过关领奖页 3D 休闲风 HUD：
    /// 顶部暖金 3D 丝带标题 + 中央 3D 胜利礼盒与金芒舞台 + 底部三层高光泽 3D 果冻行动按钮（严格适配 720×1280 与 1170×2532 安全区）。
    /// 保留所有公共字段与方法签名以 100% 兼容 RewardPanel / RewardPrefabBuilder / DressSortVerify。
    /// </summary>
    public class RewardHud : MonoBehaviour
    {
        public const float PodiumY = 0.355f;
        public const float GiftW = 356f;
        public const float DressSize = 340f;

        public Image backdrop;
        public RectTransform stage;
        public RectTransform gift;
        public Image closed;
        public Image boxBase;
        public Image lid;
        public Image rays;
        public Image dress;
        public Image blueprintIcon;
        public RectTransform plate;
        public Text nameLabel;
        public Text hintLabel;
        public Button takeButton;
        public Text takeLabel;
        public Button continueButton;
        public Text continueLabel;
        public RectTransform fxLayer;
        public Image popperLeft;
        public Image popperRight;
        public Button tapButton;

        RectTransform ribbonRoot;

        public static RewardHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("RewardScreen", typeof(RectTransform), typeof(RewardHud));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<RewardHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            // 1. 暖绒庆典幕布底图（低饱和暖桃玫瑰柔光，衬托前景 3D 金色礼盒与奖品）
            backdrop = UiKit.Icon(transform, "Backdrop", db != null ? db.rewardBg : null,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 1920f));
            Stretch(backdrop.rectTransform);
            backdrop.preserveAspect = false;
            backdrop.color = db != null && db.rewardBg != null
                ? new Color(1f, 0.96f, 0.94f, 1f)
                : new Color32(0x3B, 0x1E, 0x29, 0xFF);
            backdrop.raycastTarget = true;

            // 暖奶油顶部微光晕，增强 3D 展示台氛围层次
            Image veil = UiKit.Icon(transform, "WarmGlow", Ui3DKits.FallbackCircle,
                new Vector2(0.5f, 0.52f), Vector2.zero, new Vector2(960f, 960f));
            veil.color = new Color(1f, 0.92f, 0.78f, 0.18f);
            veil.raycastTarget = false;

            // 2. 顶部高光泽 3D 金丝带标题（居中避让微信右上胶囊）
            ribbonRoot = UiKit.Rect(transform, "Ribbon", new Vector2(0.5f, 1f),
                new Vector2(0f, -(ScreenFit.TopPad + 116f)), new Vector2(680f, 128f));

            Image tailL = UiKit.Icon(ribbonRoot, "TailL", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 0.5f), new Vector2(-286f, -14f), new Vector2(120f, 64f));
            tailL.color = new Color32(0xD6, 0x7E, 0x12, 0xFF);
            tailL.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 12f);
            tailL.raycastTarget = false;

            Image tailR = UiKit.Icon(ribbonRoot, "TailR", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 0.5f), new Vector2(286f, -14f), new Vector2(120f, 64f));
            tailR.color = tailL.color;
            tailR.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -12f);
            tailR.raycastTarget = false;

            RectTransform ribFace = UiKit.Rect(ribbonRoot, "Face", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(580f, 118f));
            Image ribImg = ribFace.gameObject.AddComponent<Image>();
            ribImg.raycastTarget = false;
            Ui3DKits.ApplySprite(ribImg, Ui3DKits.Keys.BtnGold, new Vector2(580f, 118f),
                db != null ? db.rewardRibbon : null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(ribImg, new Vector2(0f, -8f));

            // 两侧 3D 耀金小星徽点缀
            Sprite starSp = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoStar, false);
            if (starSp != null)
            {
                Image starL = UiKit.Icon(ribFace, "StarL", starSp, new Vector2(0f, 0.5f),
                    new Vector2(54f, 6f), new Vector2(58f, 58f));
                starL.preserveAspect = true;
                starL.raycastTarget = false;
                starL.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 14f);

                Image starR = UiKit.Icon(ribFace, "StarR", starSp, new Vector2(1f, 0.5f),
                    new Vector2(-54f, 6f), new Vector2(58f, 58f));
                starR.preserveAspect = true;
                starR.raycastTarget = false;
                starR.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -14f);
            }

            Text title = Ui3DKits.MakeText(ribFace, "Title", "整理完成", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 6f), new Vector2(440f, 88f), 50, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            Ui3DKits.AddSoftShadow(title, new Vector2(0f, -3f), Ui3DKits.CocoaShadow);

            // 3. 中央 3D 礼盒与旋转金芒展示台
            stage = UiKit.Rect(transform, "Stage", new Vector2(0.5f, PodiumY), Vector2.zero, Vector2.zero);
            rays = UiKit.Icon(stage, "Rays", db != null ? db.rewardRays : null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 290f), new Vector2(940f, 940f));
            rays.raycastTarget = false;

            gift = UiKit.Rect(stage, "Gift", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Sprite closedFallback = db != null ? db.rewardGiftClosed : null;
            float k = closedFallback != null ? GiftW / closedFallback.rect.width : 1f;
            Vector2 closedSize = new Vector2(GiftW, GiftW);
            Vector2 baseSize = SizeOf(db != null ? db.rewardGiftBase : null, k, new Vector2(GiftW, GiftW * 0.72f));
            Vector2 lidSize = SizeOf(db != null ? db.rewardGiftLid : null, k, new Vector2(GiftW, GiftW * 0.54f));

            // 礼盒底座与投影
            Image groundShadow = UiKit.Icon(gift, "GroundShadow", Ui3DKits.FallbackCircle,
                new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(GiftW * 0.96f, 52f));
            groundShadow.color = new Color(0.18f, 0.07f, 0.11f, 0.36f);
            groundShadow.raycastTarget = false;

            boxBase = UiKit.Icon(gift, "Base", db != null ? db.rewardGiftBase : null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, baseSize.y * 0.5f), baseSize);
            boxBase.raycastTarget = false;

            dress = UiKit.Icon(gift, "Dress", null, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(DressSize, DressSize));
            dress.raycastTarget = false;

            blueprintIcon = UiKit.Icon(dress.transform, "BlueprintIcon", null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 6f), new Vector2(170f, 170f));
            blueprintIcon.raycastTarget = false;

            // 优先使用 Blender 棚拍 2.5D 3D 质感丝绒金冠胜利礼盒（Resources/Dress3D/Board25D/prop_victory_box.png）
            closed = UiKit.Icon(gift, "Closed", closedFallback, new Vector2(0.5f, 0.5f),
                new Vector2(0f, closedSize.y * 0.48f), closedSize);
            closed.preserveAspect = true;
            closed.raycastTarget = false;
            Ui3DKits.AddSoftShadow(closed, new Vector2(0f, -8f), Ui3DKits.CocoaShadow);
            ArtPackLoader.BindPropUiSprite(closed, "prop_victory_box", closedFallback);

            lid = UiKit.Icon(gift, "Lid", db != null ? db.rewardGiftLid : null, new Vector2(0.5f, 0.5f),
                Vector2.zero, lidSize);
            lid.raycastTarget = false;

            tapButton = UiKit.HitArea(stage, "Tap", new Vector2(0.5f, 0.5f), new Vector2(0f, 290f),
                new Vector2(760f, 820f), () => { });

            // 4. 奖励名字与提示铭牌（悬于丝带与展品之间，零遮挡 + 暖可可强描边）
            Image plateImage = UiKit.Slice(transform, "Plate", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 0.72f), Vector2.zero, new Vector2(880f, 118f),
                new Color(0.24f, 0.11f, 0.16f, 0.36f));
            plateImage.raycastTarget = false;
            plate = plateImage.rectTransform;

            nameLabel = Ui3DKits.MakeText(plate, "Name", "", new Vector2(0.5f, 0.5f), new Vector2(0f, 24f),
                new Vector2(836f, 62f), 46, Color.white, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            hintLabel = Ui3DKits.MakeText(plate, "Hint", "", new Vector2(0.5f, 0.5f), new Vector2(0f, -28f),
                new Vector2(836f, 42f), 28, Ui3DKits.CreamLight, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            StyleCaption();

            // 5. 底部黄金拇指区高光泽 3D 果冻按钮（自动抬高避让 Home Indicator）
            takeButton = MakeJellyAction("TakeButton", Ui3DKits.Keys.BtnRose, "收下并试穿",
                out takeLabel, breathing: true);
            continueButton = MakeJellyAction("ContinueButton", Ui3DKits.Keys.BtnMint, "继续下一关",
                out continueLabel, breathing: false);

            // 6. 礼花与彩带层
            fxLayer = UiKit.Stretch(transform, "Confetti");
            popperLeft = UiKit.Icon(transform, "PopperL", db != null ? db.rewardPopper : null,
                new Vector2(0f, 0.29f), new Vector2(126f, 0f), new Vector2(198f, 200f));
            popperLeft.raycastTarget = false;
            popperRight = UiKit.Icon(transform, "PopperR", db != null ? db.rewardPopper : null,
                new Vector2(1f, 0.29f), new Vector2(-126f, 0f), new Vector2(198f, 200f));
            popperRight.raycastTarget = false;
            popperRight.transform.SetAsLastSibling();
            popperLeft.transform.SetAsLastSibling();

            ApplyChrome(db);
        }

        /// <summary>按当前屏幕分辨率刷新安全区顶/底定位与 3D 按钮样式。</summary>
        public void ApplyChrome(GameDatabase db)
        {
            if (ribbonRoot != null)
                ribbonRoot.anchoredPosition = new Vector2(0f, -(ScreenFit.TopPad + 116f));

            StyleCaption();

            float bottomBase = Mathf.Max(26f, ScreenFit.BottomPad) + 64f;
            PlaceBottomButton(continueButton, bottomBase, 560f, 100f);
            PlaceBottomButton(takeButton, bottomBase + 116f, 560f, 104f);
        }

        /// <summary>供 RewardPanel 定位可选的「看视频 材料翻倍」3D 翡翠按钮（永远在 takeButton 上方，零叠压）。</summary>
        public float DoubleButtonBottomY => Mathf.Max(26f, ScreenFit.BottomPad) + 64f + 232f;

        public void Wire(UnityAction onTap, UnityAction onTake, UnityAction onContinue)
        {
            Sfx.BindSilent(tapButton, onTap);
            Sfx.BindSilent(takeButton, onTake);
            Sfx.BindSilent(continueButton, onContinue);
        }

        void StyleCaption()
        {
            if (plate != null)
            {
                float topY = -(ScreenFit.TopPad + 252f);
                plate.anchorMin = new Vector2(0.5f, 1f);
                plate.anchorMax = new Vector2(0.5f, 1f);
                plate.anchoredPosition = new Vector2(0f, topY);
                plate.sizeDelta = new Vector2(880f, 118f);
            }
            if (hintLabel != null && plate != null && hintLabel.transform.parent != plate)
                hintLabel.transform.SetParent(plate, false);

            StyleLine(nameLabel, Color.white, 46, 30, new Vector2(0f, 24f), new Vector2(836f, 62f), 2.5f);
            StyleLine(hintLabel, Ui3DKits.CreamLight, 28, Ui3DKits.MinFontSize, new Vector2(0f, -28f), new Vector2(836f, 42f), 2f);
        }

        static void StyleLine(Text label, Color color, int size, int min, Vector2 offset, Vector2 box, float rim)
        {
            if (label == null) return;
            label.color = color;
            label.fontSize = size;
            label.fontStyle = FontStyle.Normal;
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            label.rectTransform.anchoredPosition = offset;
            label.rectTransform.sizeDelta = box;
            FitText(label, Mathf.Max(Ui3DKits.MinFontSize, min), size);
            Outline outline = label.GetComponent<Outline>() ?? label.gameObject.AddComponent<Outline>();
            outline.effectColor = Ui3DKits.CocoaOutline;
            outline.effectDistance = new Vector2(rim, -rim);
        }

        static void PlaceBottomButton(Button button, float bottomY, float width, float height)
        {
            if (button == null) return;
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, bottomY);
            rect.sizeDelta = new Vector2(width, height);
        }

        Button MakeJellyAction(string name, string spriteKey, string caption, out Text label, bool breathing)
        {
            Button btn = Ui3DKits.MakeJellyButton(transform, name, spriteKey, caption,
                new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(560f, 102f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.93f);
            Ui3DKits.AddSoftShadow(btn.targetGraphic, new Vector2(0f, -6f));
            label = btn.GetComponentInChildren<Text>();
            if (label != null)
            {
                FitText(label, Ui3DKits.T3, Ui3DKits.T1);
                Ui3DKits.AddSoftShadow(label, new Vector2(0f, -2.5f), Ui3DKits.CocoaShadow);
            }
            if (breathing)
                btn.gameObject.AddComponent<Ui3DBreathe>();
            return btn;
        }

        static Vector2 SizeOf(Sprite sprite, float k, Vector2 fallback) =>
            sprite != null ? sprite.rect.size * k : fallback;

        static void FitText(Text label, int min, int max)
        {
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(Ui3DKits.MinFontSize, min);
            label.resizeTextMaxSize = max;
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
