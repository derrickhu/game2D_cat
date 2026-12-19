using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GameHud
    {
        // A slot is earned in completion order. Its source is the actual column,
        // including columns exposed by a cover or finished by a tool.
        sealed class ButtonSlot
        {
            public Image socket;
            public RectTransform token;
            public RectTransform[] glints;
            public Coroutine flight;
        }

        const float ButtonRowY = -104f;
        static readonly Color32 Pearl = new Color32(202, 228, 255, 255);
        static Color32 CollectedGreen => ButtonWalletView.Green;

        internal RectTransform CollectedButton(int index) =>
            index >= 0 && index < earnedCount ? buttons[index].socket.rectTransform : null;
        readonly ButtonSlot[] buttons = new ButtonSlot[MaxHangers];
        int buttonCount, earnedMask, earnedCount;

        static Image ButtonArt(RectTransform parent, string name, Color color)
        {
            Image image = UiKit.Icon(parent, name, Ui3DKits.GetSprite(ButtonWalletView.IconKey),
                new Vector2(.5f, 1f), Vector2.zero, Vector2.one * 50f);
            image.color = color;
            var outline = image.gameObject.AddComponent<Outline>();
            outline.effectDistance = new Vector2(1.7f, -2.2f);
            outline.useGraphicAlpha = false;
            outline.effectColor = new Color32(49, 83, 146, 218);
            return image;
        }

        void BuildButtons()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                var image = ButtonArt(topBar, "Progress_" + i, Pearl);
                image.gameObject.SetActive(false);
                buttons[i] = new ButtonSlot { socket = image };
            }
        }

        void LayoutButtons()
        {
            // Leave room for the steps capsule even with eight columns and a tall safe area.
            float pitch = buttonCount == 8 ? 49f : 55f;
            float size = pitch - 5f;
            for (int i = 0; i < buttonCount; i++)
            {
                var rect = buttons[i].socket.rectTransform;
                rect.sizeDelta = Vector2.one * size;
                rect.anchoredPosition = new Vector2((i - (buttonCount - 1) * .5f) * pitch, ButtonRowY + topCapsuleLift);
            }
        }

        void SetButtonRow(int count, int completed)
        {
            buttonCount = count;
            for (int i = 0; i < buttons.Length; i++)
            {
                ButtonSlot slot = buttons[i];
                if (slot.flight != null) StopCoroutine(slot.flight);
                slot.flight = null;
                if (slot.token != null) slot.token.gameObject.SetActive(false);
                slot.socket.gameObject.SetActive(i < count);
                slot.socket.rectTransform.localScale = Vector3.one;
                slot.socket.color = i < completed ? CollectedGreen : Pearl;
            }
            LayoutButtons();
        }

        public void ResetButtons()
        {
            earnedMask = earnedCount = 0;
            SetButtonRow(0, 0);
        }

        public void SyncButtons(SortBoard board, bool animate)
        {
            int count = Mathf.Min(board.ColumnCount, MaxHangers);
            int mask = 0, completed = 0;
            for (int c = 0; c < count; c++)
            {
                if (board.IsCovered(c) || !board.IsColumnSolved(c)) continue;
                mask |= 1 << c;
                completed++;
            }

            // Snap initial state, restores and undo. Never let an old flight commit
            // after its source has disappeared. A routine HUD refresh is a no-op.
            if (!animate || !Application.isPlaying || !isActiveAndEnabled ||
                buttonCount != count || (earnedMask & ~mask) != 0)
                SetButtonRow(count, completed);
            else if (mask != earnedMask)
            {
                int next = earnedCount;
                int added = mask & ~earnedMask;
                for (int c = 0; c < count; c++)
                {
                    if ((added & (1 << c)) == 0) continue;
                    var slot = buttons[next];
                    slot.flight = StartCoroutine(CollectButton(slot, Hanger(c).rectTransform, (next - earnedCount) * .035f));
                    next++;
                }
            }
            earnedMask = mask;
            earnedCount = completed;
        }

        // The short curve rises outside the doll's face, then turns into the row.
        static Vector2 ButtonArc(Vector2 from, Vector2 to, float side, float t)
        {
            float u = 1f - t;
            float bend = side * Mathf.Lerp(165f, 35f, Mathf.Abs(from.x) / 400f);
            return new Vector2(Mathf.Lerp(from.x, to.x, t * t * (2f - t)) + bend * 4f * t * u,
                Mathf.Lerp(from.y, to.y, 1f - u * u));
        }

        IEnumerator CollectButton(ButtonSlot slot, RectTransform pin, float delay)
        {
            var target = slot.socket.rectTransform;
            if (slot.token == null)
            {
                slot.token = ButtonArt(topBar, "FlyingButton", CollectedGreen).rectTransform;
                slot.glints = new RectTransform[3];
                for (int i = 0; i < slot.glints.Length; i++)
                {
                    var spark = UiKit.Icon(slot.token, "ThreadGlint", Ui3DKits.GetSprite("stage_spark"),
                        Vector2.one * .5f, Vector2.zero, Vector2.one * (34f - i * 6f));
                    slot.glints[i] = spark.rectTransform;
                }
            }
            var token = slot.token;
            token.gameObject.SetActive(true);
            token.SetAsLastSibling();
            token.sizeDelta = target.sizeDelta;
            Vector2 from = topBar.InverseTransformPoint(pin.position);
            from.y += 35f - topBar.rect.yMax;
            float side = from.x < 0 || (from.x == 0 && target.anchoredPosition.x < 0) ? -1f : 1f;
            for (float clock = -delay; clock < .53f; clock += Time.deltaTime)
            {
                float t = Mathf.Clamp01((clock - .08f) / .45f);
                float scale = Ease.OutBack(Mathf.Clamp01(clock / .13f), 1.45f) * (1.78f - .78f * t * t);
                token.localScale = Vector3.one * scale;
                token.anchoredPosition = ButtonArc(from, target.anchoredPosition, side, t);
                token.localRotation = Quaternion.Euler(0, 0, side * 228f * (1f - t));
                for (int i = 0; i < slot.glints.Length; i++)
                {
                    float lag = .095f + i * .058f;
                    float fade = Mathf.Clamp01((t - lag) * 9f) * Mathf.Clamp01((1f - t) * 8f);
                    var glint = slot.glints[i];
                    glint.localScale = Vector3.one * (fade / Mathf.Max(scale, .01f));
                    if (fade <= 0) continue;
                    Vector2 trail = ButtonArc(from, target.anchoredPosition, side, t - lag);
                    glint.position = topBar.TransformPoint(trail + Vector2.up * topBar.rect.yMax);
                    glint.localRotation = Quaternion.Euler(0, 0, 120f * t);
                }
                yield return null;
            }
            token.gameObject.SetActive(false);
            slot.socket.color = CollectedGreen;
            // Let the column melody lead when the button flies into its socket.
            Sfx.Play(SfxId.Pin, .175f);
            for (float t = 0; t < 1f; t += Time.deltaTime / .19f)
            {
                target.localScale = Vector3.one * (1f + .23f * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            target.localScale = Vector3.one;
            slot.flight = null;
        }
    }
}
