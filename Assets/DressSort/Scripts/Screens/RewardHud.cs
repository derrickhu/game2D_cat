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
                medals[i].gameObject.SetActive(false);
            }
            ribbonRoot = UiKit.Icon(content, "Ribbon", Ui3DKits.GetSprite("soft_ribbon"),
                Center, Vector2.zero, new Vector2(834, 262)).rectTransform;

            plate = UiKit.Rect(content, "Plate", Center, Vector2.zero, new Vector2(960, 154));
            nameLabel = Line("Name", 29, 62, Color.white);
            hintLabel = Line("Hint", -42, 36, new Color32(227, 222, 255, 255));
            takeButton = Action("TakeButton", "soft_bar_blue", "收下并试穿", out takeLabel);
            continueButton = Action("ContinueButton", "soft_bar_lime", "继续下一关", out continueLabel);
            ApplyChrome(false);
        }

        Text Line(string key, float y, int size, Color color)
        {
            var label = Ui3DKits.MakeText(plate, key, "", Center, Vector2.up * y,
                new Vector2(940, size * 1.42f), size, color);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 26;
            label.resizeTextMaxSize = size;
            Ui3DKits.AddSoftShadow(label, Vector2.down * 5, new Color32(22, 14, 43, 220));
            return label;
        }

        Button Action(string name, string key, string caption, out Text text)
        {
            var button = Ui3DKits.MakeJellyButton(content, name, key, caption, Center,
                Vector2.zero, new Vector2(616, 151), 54, Color.white,
                outlineText: false, pressedScale: .91f);
            text = button.GetComponentInChildren<Text>();
            Ui3DKits.AddSoftShadow(text, Vector2.down * 5, new Color32(24, 30, 62, 140));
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
            backdrop.color = overGame ? new Color(.50f, .54f, .77f, .84f * amount) : Color.white;
        }

        public void ApplyChrome(bool withDouble)
        {
            float safe = ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad;
            content.anchoredPosition = Vector2.up * ((ScreenFit.BottomPad - ScreenFit.TopPad) * .5f);
            content.localScale = Vector3.one * Mathf.Min(1, safe / 1720f, ScreenFit.CanvasW / 1080f);
            float air = Mathf.Clamp((safe - 1720f) * .16f, 0, 90);
            ribbonRoot.anchoredPosition = Vector2.up * ((withDouble ? 588 : 535) + air);
            stage.anchoredPosition = Vector2.up * ((withDouble ? 193 : 125) + air * .4f);
            plate.anchoredPosition = Vector2.down * ((withDouble ? 102 : 202) + air * .3f);
            DoubleButtonY = -293 - air;
            ((RectTransform)takeButton.transform).anchoredPosition = Vector2.down * ((withDouble ? 457 : 416) + air);
            var next = (RectTransform)continueButton.transform;
            next.sizeDelta = new Vector2(650, 167);
            next.anchoredPosition = Vector2.down * ((withDouble ? 636 : 598) + air);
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
