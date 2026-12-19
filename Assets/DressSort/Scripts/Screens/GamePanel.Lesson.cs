using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Lesson = DressSort.LevelCatalog.Lesson;

namespace DressSort
{
    public partial class GamePanel
    {
        RectTransform lessonLayer;
        Coroutine lessonMotion;

        void CloseLesson()
        {
            if (lessonMotion != null) StopCoroutine(lessonMotion);
            lessonMotion = null;
            if (lessonLayer == null) return;
            lessonLayer.gameObject.SetActive(false);
            Destroy(lessonLayer.gameObject);
            lessonLayer = null;
        }

        void ShowLesson()
        {
            Lesson lesson = LevelCatalog.FirstLesson(level.index);
            if (lesson == Lesson.None || (!app.GmPlay && app.Wardrobe.HasSeen(lesson))) return;
            string title, tip;
            Sprite first, second = board.SpriteFor(0);
            switch (lesson)
            {
                case Lesson.Parcel:
                    title = "神秘包裹";
                    tip = "把包裹推到最底下，\n就能看到里面的裙子。";
                    first = hud.parcelSprite;
                    break;
                case Lesson.Cover:
                    title = "防尘罩";
                    tip = "数字代表还要整理几列。\n每整理好一列减一，归零就打开。";
                    first = hud.coverSprite;
                    break;
                case Lesson.Target:
                    title = "专属衣架";
                    tip = "这列最后要挂满气泡里的同款。\n中途可以先挂别的裙子。";
                    for (int c = 0; c < level.columns; c++)
                        if (logic.TargetOf(c) >= 0) { second = board.SpriteFor(logic.TargetOf(c)); break; }
                    first = second;
                    break;
                case Lesson.Lock:
                    title = "钥匙与锁";
                    tip = "把带钥匙的裙子从列底推出，\n就能打开锁住的那一列。";
                    first = hud.keySprite;
                    second = hud.lockSprite;
                    break;
                default:
                    title = "倒计时闹钟";
                    tip = "在数字归零之前，\n把带闹钟的裙子从列底推出。";
                    first = hud.alarmSprite;
                    break;
            }

            lessonLayer = UiKit.Stretch(transform, "Lesson");
            var dim = lessonLayer.gameObject.AddComponent<Image>();
            dim.raycastTarget = true;
            Vector2 mid = Vector2.one * .5f;
            var card = UiKit.Icon(lessonLayer, "Card", Ui3DKits.GetSprite("salon_frame"), mid,
                Vector2.up * ((ScreenFit.BottomPad - ScreenFit.TopPad) * .5f), new Vector2(868, 988));
            card.preserveAspect = false;
            card.type = Image.Type.Sliced;
            var banner = UiKit.Icon(card.transform, "Banner", Ui3DKits.GetSprite("modal_ribbon_gold"),
                mid, Vector2.up * 388, new Vector2(746, 222));
            banner.raycastTarget = false;
            var niche = UiKit.Icon(card.transform, "Niche", null, mid, Vector2.up * 50, new Vector2(690, 236));
            Ui3DKits.ApplySprite(niche, "atelier_niche", niche.rectTransform.sizeDelta);
            niche.raycastTarget = false;
            var accept = UiKit.Icon(card.transform, "AcceptFace", null, mid, Vector2.down * 347, new Vector2(584, 154));
            Ui3DKits.ApplySprite(accept, "soft_bar_lime", accept.rectTransform.sizeDelta, null, preserveAspect: false);
            accept.raycastTarget = false;
            void Label(string id, string value, float y, int font, Color outline)
            {
                var text = Ui3DKits.MakeText(card.transform, id, value, mid, Vector2.up * y,
                    new Vector2(780, 146), font, Color.white, withOutline: false);
                Ui3DKits.ApplyCandyText(text, outline, 3.4f,
                    useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xF3, 0xC8, 0xFF),
                    bottomLip: 1.18f, shadowAlpha: 0.28f);
            }
            Label("Title", "新玩法解锁", 408, 60, Ui3DKits.StrokeAmber);
            Text nameLbl = Ui3DKits.MakeText(card.transform, "Name", title, mid, Vector2.up * 238,
                new Vector2(720, 90), 48, Ui3DKits.Cocoa, TextAnchor.MiddleCenter,
                withOutline: false);
            var inset = UiKit.Rect(card.transform, "Demo", mid, Vector2.up * 49, new Vector2(696, 212));
            RectTransform Icon(string id, Sprite sprite, float x, float size)
            {
                var icon = UiKit.Icon(inset.transform, id, sprite, mid, new Vector2(x, 14), Vector2.one * size);
                return icon.rectTransform;
            }
            if (lesson == Lesson.Alarm)
            {
                Icon("Dress", second, -160, 171);
                second = hud.checkSolved;
            }
            var left = Icon("Before", first, -160, 180);
            if (lesson == Lesson.Alarm)
            {
                left.sizeDelta = Vector2.one * 112;
                left.anchoredPosition += new Vector2(40, 24);
                var number = UiKit.Label(left, "Count", "", mid, Vector2.zero, left.sizeDelta, 40, Color.white);
                BoardView.SetAlarmCount(number, left.sizeDelta.x, 3);
            }
            var right = Icon("After", second, 160, 182);
            var arrow = Icon("Arrow", Ui3DKits.GetSprite("atelier_arrow"), 0, 91);
            if (lesson == Lesson.Target)
            {
                var bubble = Icon("Bubble", hud.bubbleSprite, -160, 200);
                bubble.SetAsFirstSibling();
                left.sizeDelta = Vector2.one * 128;
                left.anchoredPosition += Vector2.up * 9;
                right.sizeDelta = Vector2.one * 95;
                right.anchoredPosition += Vector2.up * 43;
                Icon("Match", second, 160, 95).anchoredPosition -= Vector2.up * 49;
            }
            if (lesson == Lesson.Cover)
                BoardView.AddCoverBadge(left, hud.tagSprite, 68f).text = "1";
            Text tipLbl = Ui3DKits.MakeText(card.transform, "Tip", tip, mid, Vector2.up * -152,
                new Vector2(740, 146), 40, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            tipLbl.lineSpacing = 1.18f;
            Label("Accept", "知道了", -336, 58, new Color32(43, 100, 10, 255));
            UiKit.HitArea(card.transform, "GotIt", mid, Vector2.down * 347, new Vector2(604, 164), () =>
                {
                    Sfx.Play(SfxId.Tap);
                    if (!app.GmPlay) app.Wardrobe.RememberLesson(lesson);
                    CloseLesson();
                });
            lessonMotion = StartCoroutine(PreviewLesson(dim, card.rectTransform, left, arrow, right, lesson));
        }

        IEnumerator PreviewLesson(Image dim, RectTransform card, RectTransform left, RectTransform arrow, RectTransform right, Lesson lesson)
        {
            float scale = Mathf.Min(1, ScreenFit.CanvasW / 910,
                (ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad) / 1100);
            card.localScale = Vector3.zero;
            dim.color = Color.clear;
            while (board.Busy) yield return null;
            Sfx.Play(SfxId.Popup);
            Vector2 origin = left.anchoredPosition;
            for (float t = 0; ; t += Time.deltaTime)
            {
                dim.color = new Color(0.09f, 0.16f, 0.40f, Mathf.SmoothStep(0, 0.65f, t / .18f));
                card.localScale = Vector3.one * (scale * Ease.OutBack(Mathf.Clamp01(t / .28f), 1.2f));
                float k = t % 2.1f;
                float Pulse(float delay) => Mathf.Sin(Mathf.PI * Mathf.Clamp01((k - delay) / .42f));
                left.localScale = Vector3.one * (1 + .13f * Pulse(.2f));
                arrow.anchoredPosition = new Vector2(24 * Pulse(.45f), 14);
                right.localScale = Vector3.one * (1 + .14f * Pulse(.69f));
                if (lesson == Lesson.Parcel || lesson == Lesson.Alarm)
                    left.localRotation = Quaternion.Euler(0, 0, 12 * Pulse(.23f) * Mathf.Sin(40 * k));
                if (lesson == Lesson.Lock)
                {
                    float fly = Mathf.SmoothStep(0, 1, (k - .32f) / .42f);
                    left.anchoredPosition = Vector2.Lerp(origin, right.anchoredPosition, fly) +
                        Vector2.up * (45 * Mathf.Sin(fly * Mathf.PI));
                    left.localScale = Vector3.one * (1 - fly * .56f) * (1 - Mathf.SmoothStep(0, 1, (k - .70f) / .15f));
                    arrow.localScale = Vector3.one * (1 - fly);
                    right.localRotation = Quaternion.Euler(0, 0, -18 * Pulse(.68f));
                    right.localScale *= 1 - .24f * Pulse(.92f);
                    // 锁芯轻弹时就补回示例，避免玩家读到半幅空白图。
                    if (k > .85f)
                    {
                        left.anchoredPosition = origin;
                        arrow.localScale = left.localScale =
                            Vector3.one * Ease.OutBack(Mathf.Clamp01((k - .85f) / .23f));
                    }
                }
                yield return null;
            }
        }
    }
}
