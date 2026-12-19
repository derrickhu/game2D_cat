using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>共享一个安全区坐标系，礼物与奖励占据同一展示位。</summary>
    public class RewardHud : MonoBehaviour
    {
        public RectTransform gift, plate, fxLayer, content;
        internal RewardShow Show { get; private set; }
        internal const float Focus = 194;
        const float BannerY = 541;
        internal ButtonSettlement Buttons { get; private set; }
        internal float WalletY => Show.Banner.anchoredPosition.y + 220;
        Image preview;
        Ui3DBreathe breathe;
        Image backdrop;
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
            backdrop = UiKit.Stretch(transform, "RewardShade").gameObject.AddComponent<Image>();
            backdrop.color = Color.clear;
            backdrop.raycastTarget = true;
            fxLayer = UiKit.Stretch(transform, "Confetti");
            content = UiKit.Rect(transform, "Content", Center, Vector2.zero, new Vector2(1080, 1720));
            tapButton = backdrop.gameObject.AddComponent<Button>();
            tapButton.targetGraphic = backdrop;
            tapButton.transition = Selectable.Transition.None;
            Show = new RewardShow(content, Focus, -108, 415, plainRibbon: true);
            gift = UiKit.Rect(content, "Gift", Center, Vector2.up * Focus, Vector2.zero);
            Show.Banner.SetAsLastSibling();
            Buttons = new ButtonSettlement(content);
            plate = UiKit.Rect(content, "Plate", Center, Vector2.down * 296, new Vector2(960, 172));
            nameLabel = Line("Name", 37, 58, new Color32(255, 233, 144, 255), isBody: false);
            hintLabel = Line("Hint", -47, 40, new Color32(237, 244, 255, 255), isBody: true);
            preview = UiKit.Icon(plate, "NextPattern", null, Center, Vector2.zero, Vector2.one * 78);
            preview.gameObject.SetActive(false);
            takeButton = Action("TakeButton", "soft_bar_blue", "收下并试穿", new Vector2(406, 129), 43, out takeLabel);
            continueButton = Action("ContinueButton", "soft_bar_lime", "继续下一关", new Vector2(740, 178), 68, out continueLabel);
            breathe = continueButton.gameObject.AddComponent<Ui3DBreathe>();
        }

        internal void Hint(string message, ItemDef item = null)
        {
            hintLabel.text = message;
            var rt = hintLabel.rectTransform;
            rt.anchoredPosition = new Vector2(item != null ? 44 : 0, -47);
            preview.gameObject.SetActive(item != null);
            if (item == null) return;
            preview.rectTransform.anchoredPosition = new Vector2(-hintLabel.preferredWidth * .5f, -47);
            preview.sprite = null;
            StudioArt.Pattern(preview, item);
        }

        Text Line(string key, float y, int size, Color color, bool isBody)
        {
            Text label = isBody
                ? Ui3DKits.MakeBodyText(plate, key, "", Center, Vector2.up * y,
                    new Vector2(900, size * 1.48f), size, color, TextAnchor.MiddleCenter)
                : Ui3DKits.MakeText(plate, key, "", Center, Vector2.up * y,
                    new Vector2(900, size * 1.45f), size, color, TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.AddSoftShadow(label, Vector2.down * 4, new Color32(18, 31, 89, 155));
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

        public void SetBackdrop(bool overGame, float time = 1)
        {
            Color color = RewardShow.Shade(time);
            if (!overGame) color.a = 1;
            backdrop.color = color;
        }

        public void ApplyChrome(bool withDouble, bool secondary, string title)
        {
            float safe = ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad;
            content.anchoredPosition = Vector2.up * ((ScreenFit.BottomPad - ScreenFit.TopPad) * .5f);
            content.localScale = Vector3.one * Mathf.Min(1, safe / 1720f, ScreenFit.CanvasW / 1080f);
            float air = Mathf.Clamp((safe - 1720f) * .16f, 0, 90);
            Show.Header(title, BannerY + air);
            var take = (RectTransform)takeButton.transform;
            take.anchoredPosition = new Vector2(withDouble ? -224 : 0, -700 - air);
            take.sizeDelta = new Vector2(withDouble ? 408 : 490, 129);
            DoublePosition = new Vector2(secondary ? 222 : 0, -700 - air);
            ((RectTransform)continueButton.transform).anchoredPosition = Vector2.down * (514 + air * .64f);
        }

        internal void Actions(float time, Button ad, bool secondary)
        {
            bool ready = time >= RewardShow.Ready;
            if (!ready && breathe.enabled) breathe.enabled = false;
            Enter(continueButton, (time - .89f) / .25f);
            if (secondary) Enter(takeButton, (time - .98f) / .21f);
            else takeButton.gameObject.SetActive(false);
            if (ad != null) Enter(ad, (time - 1.02f) / .21f);
            if (ready) breathe.enabled = true;
        }

        internal static void Enter(Button button, float progress)
        {
            if (button.gameObject.activeSelf != (progress > 0)) button.gameObject.SetActive(progress > 0);
            if (progress <= 0) return;
            button.transform.localScale = Vector3.one * RewardShow.Pop(progress);
        }

        public Vector2 DoublePosition { get; private set; }

        public void Wire(UnityAction onTap, UnityAction onTake, UnityAction onContinue)
        {
            Sfx.BindSilent(tapButton, onTap);
            Sfx.BindSilent(takeButton, onTake);
            Sfx.BindSilent(continueButton, onContinue);
        }
    }
}
