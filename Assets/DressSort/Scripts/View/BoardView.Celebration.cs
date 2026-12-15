using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class BoardView
    {
        static readonly string[] Praise = { "stage_nice", "stage_great", "stage_super", "stage_perfect" };
        const float Duration = 1f;
        sealed class Fold
        {
            public int column = -1;
            public float elapsed;
            public Image sweep;
            public int lit;
            public bool burst;
            public bool quick;
            public Color accent;
            public readonly Image[] stars = new Image[6];
        }

        Color VibrantClearColor(int column)
        {
            Color fallback = new Color32(0xFF, 0xD6, 0x4A, 0xFF);
            if (board == null || palette == null || column < 0 || column >= board.ColumnCount)
                return fallback;
            IReadOnlyList<int> colData = board.Column(column);
            if (colData == null || colData.Count == 0) return fallback;
            int type = colData[0] & 0xFF;
            if (type < 0 || type >= palette.Count || palette[type] == null) return fallback;
            Color c = palette[type].accent;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            // 黑裙/白裙/极浅灰裙自动升格为华丽星钻香槟金，保证高能光柱色彩饱满通透！
            if (s < 0.22f || v < 0.28f)
                return new Color32(0xFF, 0xD8, 0x52, 0xFF);
            return Color.HSVToRGB(h, Mathf.Max(s, 0.80f), Mathf.Max(v, 0.96f));
        }

        // Consecutive moves can overlap. Reuse both light strips and keep only the latest caption.
        readonly Fold[] folds = { new Fold(), new Fold() };
        readonly List<Image> pouches = new List<Image>();
        Image lettering;
        Fold captionOwner;

        void AddPouch(int c)
        {
            var anchor = new Vector2(.5f, 1f);
            var pos = SlotPosition(c, 0);
            var bag = UiKit.Icon(root, "Pouch_" + c, Ui3DKits.GetSprite("stage_pouch"),
                anchor, pos, new Vector2(layout.Size * 1.00f, layout.Size * 1.18f));
            bag.preserveAspect = true;
            Image sample = UiKit.Icon(bag.transform, "Sample", null, new Vector2(.5f, .42f),
                Vector2.zero, Vector2.one * (layout.Size * .56f));
            sample.preserveAspect = true;
            bag.gameObject.SetActive(false);
            pouches.Add(bag);
        }

        bool Folding(int c) => folds[0].column == c || folds[1].column == c;

        void SetPacked(int c, bool packed)
        {
            var bag = pouches[c];
            if (packed)
            {
                var sample = bag.transform.GetChild(0).GetComponent<Image>();
                sample.sprite = laneItems[c][0].sprite;
                bag.rectTransform.localScale = Vector3.one;
            }
            if (bag.gameObject.activeSelf != packed) bag.gameObject.SetActive(packed);
            bool visible = !packed;
            foreach (var item in laneItems[c])
                if (item.gameObject.activeSelf != visible) item.gameObject.SetActive(visible);
        }

        void Celebrate(int column)
        {
            combo = moveCount - lastClearMove <= 2 ? combo + 1 : 1;
            lastClearMove = moveCount;
            Sfx.Play(SfxId.Fold1 + Mathf.Clamp(combo - 1, 0, 3));
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            BeginCelebration(column, board.IsWin() ? Praise.Length : combo);
        }

        Fold BeginCelebration(int column, int chain)
        {
            Fold f = folds[0].column < 0 ? folds[0] : folds[1].column < 0 ? folds[1] :
                folds[0].elapsed >= folds[1].elapsed ? folds[0] : folds[1];
            FinishFold(f);
            var anchor = new Vector2(.5f, 1f);
            if (f.sweep == null)
            {
                Sprite beamSp = Ui3DKits.GetSprite("fx_vfx_beam", false) ?? BoardFx.Glow;
                f.sweep = UiKit.Icon(root, "SilkLight", beamSp, anchor, Vector2.zero, Vector2.one);
                f.sweep.material = BoardFx.AdditiveMat;
                f.sweep.preserveAspect = false;
                for (int i = 0; i < f.stars.Length; ++i)
                {
                    f.stars[i] = UiKit.Icon(root, "Glint", Ui3DKits.GetSprite("stage_spark"),
                        anchor, Vector2.zero, Vector2.one * 58f);
                    f.stars[i].material = BoardFx.AdditiveMat;
                }
            }
            f.column = column;
            f.elapsed = 0f;
            f.lit = 0;
            f.burst = false;
            f.accent = VibrantClearColor(column);
            SetPacked(column, false);
            foreach (var item in laneItems[column]) StopSquish(item.rectTransform);
            f.sweep.gameObject.SetActive(true);
            f.sweep.rectTransform.sizeDelta = new Vector2(layout.LaneWidth * 1.42f, layout.Size * 1.45f);
            f.sweep.transform.SetAsLastSibling();
            if (fx != null && column >= 0 && column < laneItems.Count && laneItems[column].Count > 0)
            {
                var colItems = laneItems[column];
                Vector3 botW = colItems[colItems.Count - 1].rectTransform.position;
                Vector3 topW = colItems[0].rectTransform.position;
                fx.ColumnBeam(botW, topW, layout.LaneWidth * 1.34f, f.accent, 0.62f);
                fx.Shake(root, 7.5f, 0.16f);
            }
            foreach (Image star in f.stars)
            {
                star.gameObject.SetActive(true);
                star.transform.SetAsLastSibling();
            }
            // A quick second clear would otherwise replace the first caption before any praise appeared.
            f.quick = captionOwner != null && captionOwner.elapsed < .70f;
            if (lettering != null) lettering.gameObject.SetActive(false);
            captionOwner = null;
            if (chain > 0)
            {
                if (lettering == null)
                    lettering = UiKit.Icon(root, "Praise", null, anchor, Vector2.zero, new Vector2(352, 156));
                lettering.sprite = Ui3DKits.GetSprite(Praise[Mathf.Min(chain - 1, Praise.Length - 1)]);
                lettering.gameObject.SetActive(true);
                lettering.transform.SetAsLastSibling();
                captionOwner = f;
            }
            DrawCelebration(f, 0f);
            return f;
        }

        void TickCelebration()
        {
            foreach (var f in folds)
            {
                if (f.column < 0) continue;
                f.elapsed += Time.deltaTime;
                if (f.elapsed >= Duration || !board.IsColumnSolved(f.column)) FinishFold(f);
                else
                {
                    // Keep the caption readable while the next move is already playable.
                    float t = f.elapsed <= .58f ? f.elapsed / .84f :
                        Mathf.Lerp(.58f / .84f, 1, (f.elapsed - .58f) / (Duration - .58f));
                    DrawCelebration(f, t);
                }
            }
        }

        void DrawCelebration(Fold f, float t)
        {
            int col = f.column;
            var items = laneItems[col];
            int last = items.Count - 1;
            var top = SlotPosition(col, 0);
            var bottom = SlotPosition(col, last);
            float wave = Mathf.Clamp01(t * 2.25f);
            while (f.lit <= last && t >= .16f + .30f * f.lit / Mathf.Max(1, last))
            {
                if (fx != null) fx.Silk(items[last - f.lit].rectTransform.position, Mathf.Min(138, layout.Size * .92f), false, f.accent);
                f.lit++;
            }
            if (!f.burst && t >= .46f)
            {
                f.burst = true;
                if (fx != null)
                {
                    var point = pouches[col].rectTransform.position;
                    fx.Ribbons(point, board.IsWin() ? 34 : 16, board.IsWin() ? 1100 : 720);
                    fx.Flash(point, layout.Size * 2.3f, Color.Lerp(f.accent, Color.white, 0.35f), .26f);
                    fx.RingWave(point, layout.Size * 1.75f, f.accent, 0.32f);

                    // 3 枚实体 3D 金星沿贝塞尔弧线连击飞入顶栏进度点，到达瞬间触发进度点爆闪 + 3D 少女鼓掌欢呼！
                    int dotIdx = Mathf.Clamp((board != null ? board.SolvedCount : 1) - 1, 0, GameHud.MaxHangers - 1);
                    Vector3 targetWorld = hud != null ? hud.GetProgressDotWorld(dotIdx) : point + Vector3.up * 520f;
                    bool cheered = false;
                    fx.FlyStarsToTarget(point, targetWorld, f.accent, 3, () =>
                    {
                        if (hud != null)
                            hud.PulseProgressDot(dotIdx);
                        if (!cheered)
                        {
                            cheered = true;
                            hud?.PopHeroHeart();
                            HeroStageSingleton.Instance?.PlayGameCheer();
                        }
                    });
                }
            }
            for (int i = 0; i <= last; i++)
            {
                float order = (last - i) / (float)Mathf.Max(1, last);
                float pop = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - order * .31f) * 5f));
                float fold = Mathf.SmoothStep(0f, 1f, (t - .18f - order * .31f) / .24f);
                var rt = items[i].rectTransform;
                rt.anchoredPosition = Vector2.Lerp(SlotPosition(col, i) + Vector2.up * (pop * 10f), top, fold);
                rt.localScale = Vector3.one * ((1f + pop * .13f) * (1f - fold));
            }
            f.sweep.rectTransform.anchoredPosition = Vector2.Lerp(bottom, top, wave);
            Color sw = Color.Lerp(f.accent, Color.white, 0.38f);
            f.sweep.color = new Color(sw.r, sw.g, sw.b, 0.85f * Mathf.Sin(wave * Mathf.PI));
            for (int i = 0; i < f.stars.Length; i++)
            {
                float p = i / (f.stars.Length - 1f);
                float shine = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - p * .43f) * 2.6f));
                var rt = f.stars[i].rectTransform;
                rt.anchoredPosition = Vector2.Lerp(bottom, top, p)
                    + new Vector2((i % 2 == 0 ? -1 : 1) * layout.Size * .36f, shine * 12f);
                rt.localScale = Vector3.one * Mathf.Max(0, shine);
            }
            var pouch = pouches[col];
            if (t >= .53f)
            {
                if (!pouch.gameObject.activeSelf)
                {
                    pouch.transform.GetChild(0).GetComponent<Image>().sprite = items[0].sprite;
                    pouch.gameObject.SetActive(true);
                }
                if (!squishes.ContainsKey(pouch.rectTransform))
                    pouch.rectTransform.localScale = Vector3.one * Ease.OutBack(Mathf.Clamp01((t - .53f) / .32f), 1.45f);
            }
            if (captionOwner != f) return;
            float x = Mathf.Clamp(top.x, -352f, 352f);
            float popIn = f.quick ? Mathf.Clamp01(t * 7f) : Mathf.Clamp01((t - .18f) * 5f);
            lettering.rectTransform.localScale = Vector3.one * Ease.OutBack(popIn, 1.8f);
            // 落于衣柜中上区开阔光柱处，彻底避让顶部金杆与翡翠对勾勋章！
            lettering.rectTransform.anchoredPosition = new Vector2(x, -layout.RailY - 196f + 46f * popIn + 18f * t);
            lettering.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1f - t) * 5f));
        }

        void FinishFold(Fold f)
        {
            int c = f.column;
            if (c < 0) return;
            f.column = -1;
            if (c < laneItems.Count)
            {
                var items = laneItems[c];
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].rectTransform.anchoredPosition = SlotPosition(c, i);
                    items[i].rectTransform.localScale = Vector3.one;
                }
                SetPacked(c, !pickMode && board.IsColumnSolved(c));
            }
            if (captionOwner == f)
            {
                lettering.gameObject.SetActive(false);
                captionOwner = null;
            }
            f.sweep.gameObject.SetActive(false);
            foreach (var star in f.stars) star.gameObject.SetActive(false);
        }

        void ResetCelebration()
        {
            foreach (var f in folds) FinishFold(f);
        }

        public void DebugTriggerColumnClearFx(int column)
        {
            if (board == null || column < 0 || column >= laneItems.Count) return;
            DrawCelebration(BeginCelebration(column, 2), .35f);
        }
    }
}
