using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>关卡和专车共用的开箱舞台。按同一时间轴摆位，跳过演出也能准确落在终态。只管展示。</summary>
    internal sealed class RewardShow
    {
        internal const float Land = .30f, Open = .56f, Ready = 1.24f;
        static readonly Vector2 Center = Vector2.one * .5f;
        readonly RectTransform box, lid, rays, flare;
        readonly RectTransform[] sparks = new RectTransform[10];
        readonly CanvasGroup lidFade;
        readonly Image light;
        readonly float focus, rest, width;
        readonly Text title;
        internal readonly RectTransform Banner;

        public RewardShow(RectTransform parent, float focusY, float baseY, float spread, bool plainRibbon = false)
        {
            focus = focusY;
            rest = baseY;
            width = spread;
            rays = Art(parent, "Rays", "soft_rays", focus, 1340, 1340);
            box = UiKit.Rect(parent, "Case", Center, Vector2.zero, Vector2.zero);
            var body = Art(box, "Basket", "keepsake_box", 0, 510, 228);
            Ui3DKits.AddSoftShadow(body.GetComponent<Image>(), Vector2.down * 12, new Color32(17, 15, 50, 128));
            flare = Art(box, "Flash", "fx_vfx_starburst", 85, 610, 610);
            light = flare.GetComponent<Image>();
            lid = Art(box, "Lid", "keepsake_lid", 162, 526, 226);
            lidFade = lid.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < sparks.Length; i++)
                sparks[i] = Art(parent, "Twinkle", "stage_spark", 0, 66, 66);

            // 主线用无星的玫红缎面和细金边。专车保留原来的开箱标题。
            Banner = plainRibbon
                ? Art(parent, "Ribbon", "modal_ribbon_gold", 0, 936, 283)
                : Art(parent, "Ribbon", "keepsake_banner", 0, 946, 322);
            if (plainRibbon)
            {
                var face = Art(Banner, "Satin", "modal_ribbon_rose", 1, 925, 263).GetComponent<Image>();
                face.preserveAspect = false;
                face.color = new Color32(255, 160, 182, 255);
            }
            Ui3DKits.AddSoftShadow(Banner.GetComponent<Image>(), Vector2.down * 11, new Color32(31, 12, 62, 110));
            title = Ui3DKits.MakeText(Banner, "Title", "", Center, Vector2.up * 27, new Vector2(580, 116),
                78, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Truncate;
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 46;
            title.resizeTextMaxSize = 78;
            Ui3DKits.ApplyCandyText(title, new Color32(151, 25, 62, 255), 4f, useGradient: true,
                topColor: Color.white, bottomColor: new Color32(255, 239, 193, 255), bottomLip: 1.25f, shadowAlpha: .32f);
        }

        static RectTransform Art(RectTransform parent, string name, string sprite, float y, float w, float h)
        {
            return UiKit.Icon(parent, name, Ui3DKits.GetSprite(sprite), Center, Vector2.up * y,
                new Vector2(w, h)).rectTransform;
        }

        internal void Header(string text, float y)
        {
            title.text = text;
            Banner.anchoredPosition = Vector2.up * y;
        }

        internal static Color Shade(float t) =>
            new Color(.055f, .065f, .205f, .89f * Mathf.SmoothStep(0, 1, t / .19f));

        static readonly SfxId[] Chimes = { SfxId.Fold1, SfxId.Fold2, SfxId.Fold3, SfxId.Fold4 };

        internal static void Chime(float last, float now, int count, float firstBeat, float gain = 1f)
        {
            for (int i = 0; i < count && i < Chimes.Length; i++)
            {
                float beat = firstBeat + i * .083f;
                if (last < beat && now >= beat)
                {
                    Sfx.Play(Chimes[i], gain);
                    break;
                }
            }
        }

        internal static float Pop(float t) => Ease.OutBack(Mathf.Clamp01(t), 1.65f);

        // rect 可以处于相对舞台有偏移的容器中，起点要对应真实盒口。
        internal void Prize(RectTransform rect, Vector2 end, float t, int index, float originY = 0)
        {
            float u = Mathf.Clamp01((t - Open - index * .064f) / .39f);
            float arc = Mathf.Sin(Mathf.PI * u);
            float travel = 1 - Mathf.Pow(1 - u, 2.6f);
            rect.anchoredPosition = Vector2.Lerp(new Vector2(0, rest + 66 - originY), end, travel)
                + Vector2.up * (arc * 95);
            rect.localScale = Vector3.one * Pop(u);
            rect.localRotation = Quaternion.Euler(0, 0, (index % 2 == 0 ? 10 : -10) * arc);
        }

        internal void Pose(float t, Vector2 from, bool recap = false)
        {
            var scale = Pop(t / .32f);
            Banner.localScale = new Vector3(scale, Mathf.Sqrt(Mathf.Max(0, scale)), 1);
            // 回顾展示已经发过的四车材料，不再重播最后一车的开盖动作。
            if (recap)
            {
                box.anchoredPosition = Vector2.up * rest;
                box.localScale = Vector3.one * (.69f * Pop(t / .37f));
                lidFade.alpha = 0;
                light.color = Color.clear;
                rays.localScale = Vector3.one * Pop(t / .59f);
                Idle(t, Mathf.Clamp01(t / .55f));
                return;
            }
            float jump = Mathf.Clamp01(t / Land);
            float squash = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - Land) / .13f));
            float wind = Mathf.SmoothStep(0, 1, (t - .42f) / .14f);
            float p = Mathf.Clamp01((t - Open) / .34f);
            float settle = Mathf.SmoothStep(0, 1, p);
            float squeeze = .115f * squash + .082f * wind * (1 - settle) - .075f * Mathf.Sin(p * Mathf.PI);
            float size = Mathf.Lerp(.26f, 1f, Mathf.SmoothStep(0, 1, jump)) - .31f * settle;
            box.localScale = new Vector3(size * (1 + squeeze), size * (1 - squeeze), 1);
            box.anchoredPosition = Vector2.Lerp(from, Vector2.up * (rest + 92), jump)
                + Vector2.up * (190 * Mathf.Sin(jump * Mathf.PI) - 107 * squeeze - 92 * settle);
            box.localRotation = Quaternion.Euler(0, 0, 10 * Mathf.Sin(jump * Mathf.PI)
                + 3.8f * wind * (1 - settle) * Mathf.Sin(t * 79));
            lid.anchoredPosition = new Vector2(404 * p * p, 162 + 355 * Mathf.Sin(p * 2.5f));
            lid.localRotation = Quaternion.Euler(0, 0, -62 * p);
            lidFade.alpha = 1 - Mathf.SmoothStep(0, 1, (p - .18f) / .53f);
            flare.localScale = Vector3.one * (.18f + p * 1.32f);
            light.color = new Color(1, .85f, .40f, .24f * wind * (1 - p) + .76f * Mathf.Sin(p * Mathf.PI));
            rays.localScale = Vector3.one * (.26f * jump + .74f * Pop(p));
            rays.anchoredPosition = Vector2.up * Mathf.Lerp(rest + 125, focus, settle);
            Idle(t, p);
        }

        internal void Idle(float t, float brightness = 1f)
        {
            rays.localRotation = Quaternion.Euler(0, 0, -14f * t);
            for (int i = 0; i < sparks.Length; i++)
            {
                float phase = t * 3.2f + i * 4.7f;
                float y = (i / 2 - 2) * 108f;
                float x = width - Mathf.Abs(y) * .45f + Mathf.Sin(i * 2.3f) * 48;
                sparks[i].anchoredPosition = new Vector2((i % 2 == 0 ? -1 : 1) * x, focus + y + Mathf.Cos(phase) * 18);
                sparks[i].localScale = Vector3.one * (brightness * Mathf.Pow(.5f + .5f * Mathf.Sin(phase), 2f));
            }
        }
    }
}
