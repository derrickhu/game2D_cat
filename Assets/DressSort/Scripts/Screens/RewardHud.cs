using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>共享一个安全区坐标系，礼物与奖励占据同一展示位。</summary>
    public class RewardHud : MonoBehaviour
    {
        public RectTransform stage, gift, plate, fxLayer, ribbonRoot, content;
        public Image closed, rays;
        Image backdrop;
        readonly Image[] medals = new Image[3];
        public Text nameLabel, hintLabel, takeLabel, continueLabel;
        public Button takeButton, continueButton, tapButton;
        static readonly Vector2 Center = new Vector2(.5f, .5f);

        public static RewardHud Assemble(RectTransform parent, GameDatabase db)
        {
            var hud = UiKit.Stretch(parent, "RewardScreen").gameObject.AddComponent<RewardHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            backdrop = UiKit.Backdrop(transform, Ui3DKits.GetSprite("soft_theatre"));
            backdrop.raycastTarget = true;
            fxLayer = UiKit.Stretch(transform, "Confetti");
            content = UiKit.Rect(transform, "Content", Center, Vector2.zero, new Vector2(1080, 1720));
            stage = UiKit.Rect(content, "Stage", Center, Vector2.zero, Vector2.zero);
            rays = UiKit.Icon(stage, "Rays", Ui3DKits.GetSprite("soft_rays"),
                Center, Vector2.zero, Vector2.one * 1220);
            gift = UiKit.Rect(stage, "Gift", Center, Vector2.zero, Vector2.zero);
            closed = UiKit.Icon(gift, "Closed", Ui3DKits.GetSprite("atelier_gift"), Center, Vector2.zero, Vector2.one * 420);
            Ui3DKits.AddSoftShadow(closed, Vector2.down * 12, new Color32(24, 14, 49, 120));
            tapButton = UiKit.HitArea(stage, "Tap", Center, Vector2.zero, new Vector2(964, 760), () => { });

            for (int i = 0; i < medals.Length; i++)
            {
                medals[i] = UiKit.Icon(content, "Star" + i, Ui3DKits.GetSprite("soft_star_icon"),
                    Center, Vector2.zero, Vector2.one);
                Ui3DKits.AddSoftShadow(medals[i], new Vector2(0f, -7f), new Color(0.55f, 0.28f, 0.10f, 0.34f));
                medals[i].gameObject.SetActive(false);
            }
            ribbonRoot = UiKit.Icon(content, "Ribbon", Ui3DKits.GetSprite("soft_ribbon"),
                Center, Vector2.zero, new Vector2(842, 264)).rectTransform;
            Ui3DKits.AddSoftShadow(ribbonRoot.GetComponent<Image>(), new Vector2(0f, -10f), new Color(0.45f, 0.20f, 0.16f, 0.28f));
            Text ribbonTitle = Ui3DKits.MakeText(ribbonRoot, "Caption", "整理完成", Center,
                new Vector2(0f, 26f), new Vector2(560f, 96f), 62, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(ribbonTitle, Ui3DKits.StrokeBerry, 3.5f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xF0, 0xC2, 0xFF),
                bottomLip: 1.18f, shadowAlpha: 0.28f);

            plate = UiKit.Rect(content, "Plate", Center, Vector2.zero, new Vector2(960, 168));
            nameLabel = Line("Name", 40, 52, new Color32(0x42, 0x1F, 0x1A, 0xFF), isBody: false);
            // 精致香槟金分割线，拉开主标题与副文案层次（零厚重白描边糊团）
            Image divider = UiKit.Slice(plate, "Divider", UiKit.Rounded, Center,
                new Vector2(0f, -6f), new Vector2(300f, 5f), new Color(0.84f, 0.62f, 0.38f, 0.52f));
            divider.raycastTarget = false;
            hintLabel = Line("Hint", -44, 30, new Color32(0x7B, 0x50, 0x44, 0xFF), isBody: true);
            takeButton = Action("TakeButton", "soft_bar_blue", "收下并试穿", new Vector2(548f, 128f), 42, out takeLabel);
            continueButton = Action("ContinueButton", "soft_bar_lime", "继续下一关", new Vector2(648f, 158f), 52, out continueLabel);
            if (continueButton.GetComponent<Ui3DBreathe>() == null)
                continueButton.gameObject.AddComponent<Ui3DBreathe>();
            ApplyChrome(false);
        }

        Text Line(string key, float y, int size, Color color, bool isBody)
        {
            Text label = isBody
                ? Ui3DKits.MakeBodyText(plate, key, "", Center, Vector2.up * y,
                    new Vector2(900, size * 1.48f), size, color, TextAnchor.MiddleCenter)
                : Ui3DKits.MakeText(plate, key, "", Center, Vector2.up * y,
                    new Vector2(900, size * 1.45f), size, color, TextAnchor.MiddleCenter, withOutline: false);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 26;
            label.resizeTextMaxSize = size;
            return label;
        }

        Button Action(string name, string key, string caption, Vector2 size, int fontSize, out Text text)
        {
            var button = Ui3DKits.MakeJellyButton(content, name, key, caption, Center,
                Vector2.zero, size, fontSize, Color.white,
                outlineText: true, pressedScale: .91f);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -7f), new Color(0.38f, 0.22f, 0.14f, 0.26f));
            text = button.GetComponentInChildren<Text>();
            return button;
        }

        public void ShowStars(int earned, float time)
        {
            for (int i = 0; i < medals.Length; i++)
            {
                var star = medals[i];
                star.gameObject.SetActive(i < earned);
                if (i >= earned) continue;
                float x = i - (earned - 1) * .5f;
                star.rectTransform.sizeDelta = Vector2.one * (178 - Mathf.Abs(x) * 34);
                star.rectTransform.localRotation = Quaternion.Euler(0, 0, -x * 16);
                float k = Ease.OutBack(Mathf.Clamp01((time - .13f - i * .081f) / .26f), 1.6f);
                star.rectTransform.localScale = Vector3.one * k;
                star.rectTransform.anchoredPosition = ribbonRoot.anchoredPosition +
                    new Vector2(x * 158, (158 - Mathf.Abs(x) * 40) * k);
            }
        }

        public void SetBackdrop(bool overGame, float amount = 1f)
        {
            // 100% 不透明暖金剧场底幕，彻底杜绝旧局内“第X关/步数”重影透过顶光渗出显脏
            backdrop.color = overGame ? new Color(1.00f, 0.96f, 0.90f, amount) : Color.white;
        }

        public void ApplyChrome(bool withDouble)
        {
            float safe = ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad;
            content.anchoredPosition = Vector2.up * ((ScreenFit.BottomPad - ScreenFit.TopPad) * .5f);
            content.localScale = Vector3.one * Mathf.Min(1, safe / 1720f, ScreenFit.CanvasW / 1080f);
            float air = Mathf.Clamp((safe - 1720f) * .16f, 0, 90);
            ribbonRoot.anchoredPosition = Vector2.up * ((withDouble ? 596 : 540) + air);
            stage.anchoredPosition = Vector2.up * ((withDouble ? 204 : 138) + air * .4f);
            plate.anchoredPosition = Vector2.down * ((withDouble ? 96 : 196) + air * .3f);
            DoubleButtonY = -286 - air;
            ((RectTransform)takeButton.transform).anchoredPosition = Vector2.down * ((withDouble ? 450 : 412) + air);
            var next = (RectTransform)continueButton.transform;
            next.sizeDelta = new Vector2(648, 158);
            next.anchoredPosition = Vector2.down * ((withDouble ? 628 : 592) + air);
        }

        public float DoubleButtonY { get; private set; }

        public void Wire(UnityAction onTap, UnityAction onTake, UnityAction onContinue)
        {
            Sfx.BindSilent(tapButton, onTap);
            Sfx.BindSilent(takeButton, onTake);
            Sfx.BindSilent(continueButton, onContinue);
        }
    }
}
