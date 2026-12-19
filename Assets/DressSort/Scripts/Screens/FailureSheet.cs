using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>本局未完成。棋盘留在遮罩下，广告取消或失败时保留所有选择。</summary>
    public sealed class FailureSheet : MonoBehaviour
    {
        static readonly Vector2 Center = Vector2.one * .5f;
        Button rescue, retry, home;
        public Button RescueButton => rescue;
        Text detail;
        Image shade;
        RectTransform card, kitten, ribbon;

        public static FailureSheet Open(Transform parent, string reason, string context,
            string rescueLabel, UnityAction onRescue, string retryLabel, UnityAction onRetry,
            string exitLabel, UnityAction onExit, SfxId sound)
        {
            var layer = UiKit.Stretch(parent, "Failure");
            var sheet = layer.gameObject.AddComponent<FailureSheet>();
            sheet.Build(reason, context, rescueLabel, onRescue, retryLabel, onRetry, exitLabel, onExit);
            WxBridge.Vibrate(WxBridge.Buzz.Heavy);
            Sfx.PlaySting(sound);
            return sheet;
        }

        void Build(string reason, string context, string rescueLabel, UnityAction onRescue,
            string retryLabel, UnityAction onRetry, string exitLabel, UnityAction onExit)
        {
            shade = gameObject.AddComponent<Image>();
            shade.color = new Color32(16, 21, 65, 218);
            shade.raycastTarget = true;
            var size = new Vector2(970, 1380);
            card = UiKit.Rect(transform, "Card", Center, Vector2.zero, size);
            Ui3DKits.FitBoardToSafeArea(card, size, 0);
            var art = Resources.Load<Sprite>("Defeat/Snowdrop");
            kitten = UiKit.Icon(card, "Snowdrop", art, Center, Vector2.up * 396, new Vector2(750, 500)).rectTransform;
            var header = UiKit.Icon(card, "Ribbon", Ui3DKits.GetSprite("modal_ribbon_aqua"),
                Center, Vector2.up * 104, new Vector2(858, 256));
            ribbon = header.rectTransform;
            Ui3DKits.AddSoftShadow(header, Vector2.down * 9, new Color32(20, 24, 65, 112));
            var title = Ui3DKits.MakeText(ribbon, "Reason", reason, Center, Vector2.up * 24,
                new Vector2(620, 116), 78, Color.white, withOutline: false);
            Ui3DKits.ApplyCandyText(title, new Color32(27, 59, 145, 255), 4.4f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(213, 242, 255, 255),
                bottomLip: 2.2f, shadowAlpha: .34f);
            detail = Ui3DKits.MakeText(card, "Detail", context, Center, Vector2.down * 68,
                new Vector2(920, 82), 44, Color.white, withOutline: false);
            detail.resizeTextForBestFit = true;
            detail.resizeTextMinSize = 34;
            detail.resizeTextMaxSize = 44;
            Ui3DKits.AddSoftShadow(detail, Vector2.down * 4, new Color32(12, 12, 54, 170));

            if (rescueLabel != null)
            {
                rescue = Ui3DKits.MakeJellyButton(card, "Rescue", "hero_btn_emerald", rescueLabel,
                    Center, Vector2.down * 246, new Vector2(748, 186), 59, Color.white,
                    leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 86, onClick: onRescue);
                Ui3DKits.AddSoftShadow(rescue.targetGraphic, Vector2.down * 8, new Color32(9, 16, 54, 130));
                rescue.gameObject.AddComponent<Ui3DBreathe>();
            }
            if (retryLabel != null)
            {
                bool primary = rescue == null;
                retry = Ui3DKits.MakeJellyButton(card, "Retry", primary ? "hero_btn_emerald" : "soft_bar_blue",
                    retryLabel, Center, Vector2.down * (primary ? 246 : 445),
                    primary ? new Vector2(706, 172) : new Vector2(548, 130),
                    primary ? 54 : 42, Color.white, onClick: onRetry);
            }
            float exitY = retry && rescue ? -606 : -430;
            var exitRect = UiKit.Rect(card, "Exit", Center, Vector2.up * exitY, new Vector2(384, 114));
            var hit = exitRect.gameObject.AddComponent<Image>();
            hit.color = Color.clear;
            home = exitRect.gameObject.AddComponent<Button>();
            home.targetGraphic = hit;
            Ui3DPressSquish.Attach(home, .94f);
            Sfx.BindClick(home, onExit);
            var exit = Ui3DKits.MakeText(exitRect, "Label", exitLabel, Center, Vector2.zero,
                new Vector2(376, 92), 42, new Color32(223, 232, 255, 255), withOutline: false);
            Ui3DKits.AddSoftShadow(exit, Vector2.down * 3);
            if (Application.isPlaying) StartCoroutine(Arrive());
        }

        // A short downward settle matches the falling notes. Keep the hit areas fixed.
        IEnumerator Arrive()
        {
            var rest = kitten.anchoredPosition;
            var tint = shade.color;
            for (float t = 0; t < .46f; t += Time.unscaledDeltaTime)
            {
                float fall = Mathf.Clamp01(t / .29f);
                shade.color = Color.Lerp(new Color(.06f, .08f, .25f, .48f), tint, t / .20f);
                kitten.anchoredPosition = rest + Vector2.up * (96 * (1 - fall * fall)
                    + (t > .29f ? 10 * Mathf.Sin((t - .29f) * Mathf.PI / .17f) : 0));
                ribbon.localScale = Vector3.one * Mathf.LerpUnclamped(.88f, 1f, Ease.OutBack(Mathf.Clamp01(t / .34f), 1.4f));
                yield return null;
            }
            shade.color = tint;
            kitten.anchoredPosition = rest;
            ribbon.localScale = Vector3.one;
        }

        public void SetBusy(bool busy)
        {
            if (rescue) rescue.interactable = !busy;
            if (retry) retry.interactable = !busy;
            home.interactable = !busy;
            if (busy) Sfx.StopSting();
        }

        public void ShowError(string message)
        {
            SetBusy(false);
            detail.text = message;
        }

        public void Close()
        {
            Sfx.StopSting();
            gameObject.SetActive(false);
            UiKit.Discard(this);
        }
    }
}
