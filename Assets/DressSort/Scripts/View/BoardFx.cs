using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 关卡页最上面一层特效：烟尘、星爆、光环、彩纸、飘字、横幅、震屏。
    /// 位置一律传世界坐标，这里自己换算成本层坐标，所以棋盘怎么摆都不影响。
    /// 碎片用池子复用，一局下来不会越堆越多。
    /// </summary>
    public class BoardFx : MonoBehaviour
    {
        class Bit
        {
            public RectTransform rect;
            public Image image;
            public Vector2 velocity;
            public float gravity;
            public float drag;
            public float spin;
            public float life;
            public float age;
            public float sway;
            public float grow;
            public float startSize;
            public Color tint;
            public bool flip;
        }

        static readonly Color Cocoa = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        static readonly Color Gold = new Color32(0xFF, 0xD3, 0x4E, 0xFF);

        static Sprite ringSprite;
        static Sprite glowSprite;
        static Material additiveMat;
        static bool additiveMatChecked;

        /// <summary>WebGL 安全的 UI Additive 发光材质（内置于 Resources/Materials/UiAdditiveGlow 永不裁剪）。</summary>
        public static Material AdditiveMat
        {
            get
            {
                if (!additiveMatChecked)
                {
                    additiveMatChecked = true;
                    additiveMat = Resources.Load<Material>("Materials/UiAdditiveGlow");
                    if (additiveMat == null)
                    {
                        Shader sh = Shader.Find("DressSort/UiAdditiveGlow");
                        if (sh != null)
                            additiveMat = new Material(sh);
                    }
                }
                return additiveMat;
            }
        }

        RectTransform layer;
        GameDatabase db;
        readonly List<Bit> bits = new List<Bit>();
        readonly Stack<Bit> spare = new Stack<Bit>();
        readonly Dictionary<RectTransform, Coroutine> shakes = new Dictionary<RectTransform, Coroutine>();

        public static BoardFx Create(Transform parent, GameDatabase db)
        {
            RectTransform rect = UiKit.Stretch(parent, "Fx");
            var fx = rect.gameObject.AddComponent<BoardFx>();
            fx.layer = rect;
            fx.db = db;
            return fx;
        }

        public RectTransform Layer => layer;

        Vector2 Local(Vector3 world) => layer.InverseTransformPoint(world);

        // ------------------------------------------------------------ 程序贴图

        /// <summary>空心圆环，光环扩散用。</summary>
        public static Sprite Ring
        {
            get
            {
                if (ringSprite == null)
                    ringSprite = BuildRadial(128, d => Mathf.Clamp01(1f - Mathf.Abs(d - 0.84f) / 0.12f));
                return ringSprite;
            }
        }

        /// <summary>中心实、边缘柔的光斑。</summary>
        public static Sprite Glow
        {
            get
            {
                if (glowSprite == null)
                    glowSprite = BuildRadial(128, d => Mathf.Pow(Mathf.Clamp01(1f - d), 1.6f));
                return glowSprite;
            }
        }

        static Sprite BuildRadial(int size, System.Func<float, float> alphaAt)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(half, half)) / half;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, d > 1f ? 0f : alphaAt(d));
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        // ------------------------------------------------------------ 碎片

        Bit Spawn(Sprite sprite, Vector2 at, float size, Color tint, bool additive = false)
        {
            if (sprite == null) return null;
            Bit bit = spare.Count > 0 ? spare.Pop() : null;
            if (bit == null || bit.rect == null)
            {
                Image image = UiKit.Icon(layer, "Bit", sprite, new Vector2(0.5f, 0.5f), at, Vector2.one * size);
                bit = new Bit { rect = image.rectTransform, image = image };
            }
            bit.rect.gameObject.SetActive(true);
            bit.rect.SetAsLastSibling();
            bit.image.sprite = sprite;
            bit.image.material = additive ? AdditiveMat : null;
            bit.image.preserveAspect = true;
            bit.image.color = tint;
            bit.rect.anchorMin = bit.rect.anchorMax = new Vector2(0.5f, 0.5f);
            bit.rect.sizeDelta = Vector2.one * size;
            bit.rect.anchoredPosition = at;
            bit.rect.localRotation = Quaternion.identity;
            bit.rect.localScale = Vector3.one;
            bit.velocity = Vector2.zero;
            bit.gravity = 0f;
            bit.drag = 0f;
            bit.spin = 0f;
            bit.life = 0.6f;
            bit.age = 0f;
            bit.sway = 0f;
            bit.grow = 0f;
            bit.startSize = size;
            bit.tint = tint;
            bit.flip = false;
            bits.Add(bit);
            return bit;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                Bit bit = bits[i];
                if (bit.rect == null)
                {
                    bits.RemoveAt(i);
                    continue;
                }
                bit.age += dt;
                bit.velocity.y -= bit.gravity * dt;
                bit.velocity *= Mathf.Exp(-bit.drag * dt);
                Vector2 pos = bit.rect.anchoredPosition + bit.velocity * dt;
                if (bit.sway > 0f)
                    pos.x += Mathf.Sin(bit.age * 3.4f + i) * bit.sway * dt;
                bit.rect.anchoredPosition = pos;
                bit.rect.Rotate(0f, 0f, bit.spin * dt);
                float k = Mathf.Clamp01(bit.age / bit.life);
                float scale = 1f + bit.grow * k;
                float sx = bit.flip ? Mathf.Max(0.2f, Mathf.Abs(Mathf.Cos(bit.age * 7f + i))) : 1f;
                bit.rect.localScale = new Vector3(scale * sx, scale, 1f);
                Color c = bit.tint;
                c.a *= Mathf.Clamp01((bit.life - bit.age) / Mathf.Min(0.35f, bit.life * 0.6f));
                bit.image.color = c;
                if (bit.age >= bit.life)
                {
                    bit.rect.gameObject.SetActive(false);
                    bits.RemoveAt(i);
                    spare.Push(bit);
                }
            }
        }

        public void Clear()
        {
            foreach (Bit bit in bits)
            {
                if (bit.rect == null) continue;
                bit.rect.gameObject.SetActive(false);
                spare.Push(bit);
            }
            bits.Clear();
        }

        // ------------------------------------------------------------ 组合效果

        /// <summary>落地扬起的 Q 版云环微尘（棚拍手绘云环 fx_vfx_puff + 柔和星尘）。</summary>
        public void Puff(Vector3 world, float size)
        {
            Vector2 at = Local(world);
            Sprite puffSp = Ui3DKits.GetSprite("fx_vfx_puff", false);
            if (puffSp != null)
            {
                Bit ring = Spawn(puffSp, at + new Vector2(0f, -size * 0.10f), size * 0.58f,
                    new Color(1f, 1f, 1f, 0.92f), additive: false);
                if (ring != null)
                {
                    ring.grow = 1.05f;
                    ring.life = 0.28f;
                    ring.spin = Random.Range(-35f, 35f);
                }
            }
            Sprite sprite = db != null ? db.boardPuff : null;
            int count = puffSp != null ? 2 : 4;
            for (int i = 0; i < count; i++)
            {
                float side = i % 2 == 0 ? -1f : 1f;
                float s = size * Random.Range(0.28f, 0.40f);
                Bit bit = sprite != null
                    ? Spawn(sprite, at + new Vector2(side * size * 0.18f, -size * 0.05f), s, Color.white)
                    : Spawn(UiKit.Circle, at, s * 0.55f, new Color(1f, 1f, 1f, 0.85f));
                if (bit == null) continue;
                bit.velocity = new Vector2(side * Random.Range(150f, 270f), Random.Range(45f, 130f));
                bit.drag = 5.5f;
                bit.life = Random.Range(0.28f, 0.38f);
                bit.grow = 0.35f;
                bit.spin = side * Random.Range(30f, 90f);
            }
        }

        /// <summary>卡通星爆：先胀开再淡出，垫在主体后面。</summary>
        public void Burst(Vector3 world, float size, float life = 0.32f)
        {
            Sprite sprite = db != null ? db.boardBurst : null;
            if (sprite == null) return;
            Bit bit = Spawn(sprite, Local(world), size * 0.45f, Color.white);
            if (bit == null) return;
            bit.grow = 1.4f;
            bit.life = life;
            bit.spin = Random.Range(-90f, 90f);
        }

        public void RingWave(Vector3 world, float size, Color color, float life = 0.42f)
        {
            Bit bit = Spawn(Ring, Local(world), size * 0.35f, color);
            if (bit == null) return;
            bit.grow = 2.6f;
            bit.life = life;
        }

        public void Flash(Vector3 world, float size, Color color, float life = 0.28f)
        {
            Bit bit = Spawn(Glow, Local(world), size, color);
            if (bit == null) return;
            bit.grow = 0.6f;
            bit.life = life;
        }

        // Same pool as the other board effects, including the luminous silk trail behind a flying dress.
        public void Silk(Vector3 world, float size, bool trail = false, Color? accent = null)
        {
            var at = Local(world);
            Color c = accent ?? new Color(1f, 0.88f, 0.48f, 1f);
            if (trail)
            {
                Sprite trailSp = Ui3DKits.GetSprite("fx_vfx_trail", false) ?? Glow;
                Bit wisp = Spawn(trailSp, at, size * 1.45f, new Color(c.r, c.g, c.b, 0.68f), additive: true);
                if (wisp != null)
                {
                    wisp.life = 0.16f;
                    wisp.grow = -0.68f;
                    wisp.rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(-18f, 18f));
                }
                Sprite star = Ui3DKits.GetSprite("stage_spark", false);
                if (star != null)
                {
                    var mote = Spawn(star, at + new Vector2(Random.Range(-16f, 16f), Random.Range(-12f, 12f)),
                        size * 0.56f, Color.white, additive: true);
                    if (mote != null)
                    {
                        mote.velocity = new Vector2(Random.Range(-65f, 65f), Random.Range(20f, 80f));
                        mote.drag = 3.2f;
                        mote.spin = Random.Range(-180f, 180f);
                        mote.life = 0.22f;
                        mote.grow = -0.70f;
                    }
                }
                return;
            }

            // Dual-Pass Starburst on column clear beat: rich AlphaBlend color core + Additive white-hot bloom!
            Sprite burstSp = Ui3DKits.GetSprite("fx_vfx_starburst", false) ?? Glow;
            Bit core = Spawn(burstSp, at, size * 1.48f, new Color(c.r, c.g, c.b, 0.90f), additive: false);
            if (core != null)
            {
                core.life = 0.30f;
                core.grow = 0.62f;
                core.spin = Random.Range(-55f, 55f);
            }
            Bit bloom = Spawn(burstSp, at, size * 1.72f, Color.Lerp(c, Color.white, 0.52f), additive: true);
            if (bloom != null)
            {
                bloom.life = 0.26f;
                bloom.grow = 0.85f;
                bloom.spin = Random.Range(-70f, 70f);
            }
            var spark = Ui3DKits.GetSprite("stage_spark", false);
            for (int i = 0; i < 6; ++i)
            {
                float a = i * 1.047f + Random.Range(-0.22f, 0.22f);
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var b = Spawn(spark, at + dir * size * .18f, size * (0.56f - i * 0.04f),
                    i % 2 == 0 ? Color.white : Color.Lerp(c, Color.white, 0.38f), additive: true);
                if (b == null) break;
                b.velocity = dir * Random.Range(260f, 430f) + Vector2.up * 55f;
                b.drag = 3.2f;
                b.spin = i % 2 == 0 ? 185f : -185f;
                b.life = 0.36f + i * 0.03f;
                b.grow = -0.72f;
            }
        }

        /// <summary>
        /// 对标头部休闲大作的「成列核弹级同色双通光柱扫射」：
        /// 底层饱和 AlphaBlend 锁定纯正裙色，顶层 Additive 高能白热核心沿整列自下而上迸发！
        /// </summary>
        public void ColumnBeam(Vector3 bottomWorld, Vector3 topWorld, float width, Color dressColor, float life = 0.58f)
        {
            if (layer == null || !isActiveAndEnabled) return;
            Vector2 bot = Local(bottomWorld);
            Vector2 top = Local(topWorld);
            StartCoroutine(ColumnBeamRoutine(bot, top, width, dressColor, life));
        }

        IEnumerator ColumnBeamRoutine(Vector2 bot, Vector2 top, float width, Color dressColor, float life)
        {
            Sprite beamSp = Ui3DKits.GetSprite("fx_vfx_beam", false) ?? Glow;
            Vector2 mid = (bot + top) * 0.5f;
            float fullH = Mathf.Max(220f, Mathf.Abs(top.y - bot.y) + width * 1.15f);

            // Pass 1: Vibrant AlphaBlend Color Pillar
            Image core = UiKit.Icon(layer, "ColBeamCore", beamSp, new Vector2(0.5f, 0.5f), mid, new Vector2(width * 1.25f, fullH));
            core.preserveAspect = false;
            core.raycastTarget = false;
            core.color = new Color(dressColor.r, dressColor.g, dressColor.b, 0f);

            // Pass 2: Luminous Additive Bloom Core
            Image glow = UiKit.Icon(layer, "ColBeamGlow", beamSp, new Vector2(0.5f, 0.5f), mid, new Vector2(width * 1.56f, fullH * 1.06f));
            glow.preserveAspect = false;
            glow.raycastTarget = false;
            glow.material = AdditiveMat;
            Color hot = Color.Lerp(dressColor, Color.white, 0.52f);
            glow.color = new Color(hot.r, hot.g, hot.b, 0f);

            float t = 0f;
            while (t < life && core != null && glow != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                // Explosive snap-in (0..0.18), radiant hold (0.18..0.52), silky taper-out (0.52..1.0)
                float inK = Mathf.Clamp01(k / 0.16f);
                float outK = k < 0.45f ? 1f : 1f - Ease.OutQuad((k - 0.45f) / 0.55f);
                float sx = Mathf.Lerp(0.45f, 1.18f, Ease.OutBack(inK, 1.4f)) * Mathf.Lerp(1f, 0.28f, Mathf.Clamp01((k - 0.50f) / 0.50f));
                float sy = Mathf.Lerp(0.28f, 1.08f, Ease.OutCubic(Mathf.Clamp01(k / 0.24f)));
                float yLift = (k - 0.25f) * 34f;

                core.rectTransform.anchoredPosition = mid + new Vector2(0f, yLift);
                core.rectTransform.localScale = new Vector3(sx, sy, 1f);
                core.color = new Color(dressColor.r, dressColor.g, dressColor.b, 0.88f * inK * outK);

                glow.rectTransform.anchoredPosition = mid + new Vector2(0f, yLift + 8f);
                glow.rectTransform.localScale = new Vector3(sx * 1.14f, sy * 1.04f, 1f);
                glow.color = new Color(hot.r, hot.g, hot.b, 0.95f * inK * outK);
                yield return null;
            }
            UiKit.Discard(core);
            UiKit.Discard(glow);
        }

        /// <summary>
        /// 成列消除后飞出 3 枚实体 3D 金星，沿优雅贝塞尔弧线连击飞入顶栏进度点/少女，
        /// 到达瞬间迸发 Additive 星芒并回调触发顶栏弹跳与少女欢呼！
        /// </summary>
        public void FlyStarsToTarget(Vector3 fromWorld, Vector3 targetWorld, Color tint, int count = 3, System.Action onEachArrive = null)
        {
            if (layer == null || !isActiveAndEnabled) return;
            Vector2 from = Local(fromWorld);
            Vector2 to = Local(targetWorld);
            for (int i = 0; i < count; i++)
                StartCoroutine(FlySingleStarRoutine(from, to, tint, i * 0.065f, i - (count - 1) * 0.5f, onEachArrive));
        }

        IEnumerator FlySingleStarRoutine(Vector2 from, Vector2 to, Color tint, float delay, float spreadSign, System.Action onArrive)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            Sprite starSp = Ui3DKits.GetSprite("lobby_star", false) ?? Ui3DKits.GetSprite("stage_spark", false);
            Sprite burstSp = Ui3DKits.GetSprite("fx_vfx_starburst", false) ?? Glow;
            if (starSp == null) yield break;

            Image halo = UiKit.Icon(layer, "FlyStarHalo", burstSp, new Vector2(0.5f, 0.5f), from, new Vector2(118f, 118f));
            halo.material = AdditiveMat;
            halo.raycastTarget = false;
            halo.color = Color.Lerp(tint, Color.white, 0.45f);

            Image star = UiKit.Icon(layer, "FlyStar", starSp, new Vector2(0.5f, 0.5f), from, new Vector2(68f, 68f));
            star.preserveAspect = true;
            star.raycastTarget = false;

            // Phase 1: Juicy outward burst pop (0.14s)
            Vector2 popPos = from + new Vector2(spreadSign * 86f, Random.Range(24f, 68f));
            const float popDur = 0.13f;
            float t = 0f;
            while (t < popDur && star != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / popDur);
                Vector2 p = Vector2.Lerp(from, popPos, Ease.OutCubic(k));
                float s = Ease.OutBack(k, 1.8f) * 1.12f;
                star.rectTransform.anchoredPosition = p;
                star.rectTransform.localScale = Vector3.one * s;
                halo.rectTransform.anchoredPosition = p;
                halo.rectTransform.localScale = Vector3.one * (s * 1.1f);
                yield return null;
            }

            // Phase 2: Curved Bezier flight straight into target progress dot (0.38s)
            Vector2 ctrl = Vector2.Lerp(popPos, to, 0.45f) + new Vector2(spreadSign * 145f, 90f);
            const float flyDur = 0.36f;
            t = 0f;
            float nextTrail = 0f;
            while (t < flyDur && star != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / flyDur);
                float k = u * u * (3f - 2f * u); // smooth S-accel into snappy arrival
                float inv = 1f - k;
                Vector2 p = inv * inv * popPos + 2f * inv * k * ctrl + k * k * to;
                float s = Mathf.Lerp(1.12f, 0.62f, k);
                star.rectTransform.anchoredPosition = p;
                star.rectTransform.localScale = Vector3.one * s;
                star.rectTransform.Rotate(0f, 0f, 380f * Time.deltaTime);
                halo.rectTransform.anchoredPosition = p;
                halo.rectTransform.localScale = Vector3.one * (s * 1.25f);
                if (t >= nextTrail)
                {
                    nextTrail = t + 0.045f;
                    Bit m = Spawn(Ui3DKits.GetSprite("stage_spark", false) ?? Glow, p, 34f,
                        Color.Lerp(tint, Color.white, 0.5f), additive: true);
                    if (m != null) { m.life = 0.16f; m.grow = -0.8f; }
                }
                yield return null;
            }

            // Arrival starburst pop + callback!
            Bit pop = Spawn(burstSp, to, 132f, Color.Lerp(tint, Color.white, 0.4f), additive: true);
            if (pop != null) { pop.life = 0.24f; pop.grow = 0.72f; }
            UiKit.Discard(halo);
            UiKit.Discard(star);
            onArrive?.Invoke();
        }

        public void Ribbons(Vector3 world, int count, float speed)
        {
            Vector2 at = Local(world);
            for (int i = 0; i < count; ++i)
            {
                var bit = Spawn(UiKit.Rounded, at, Random.Range(19f, 34f), Color.HSVToRGB(i * .618f % 1f, .76f, 1));
                bit.image.preserveAspect = false;
                bit.rect.sizeDelta = new Vector2(bit.startSize * .58f, bit.startSize);
                bit.velocity = new Vector2(Random.Range(-1f, 1f), Random.Range(.18f, .86f)) * speed;
                bit.gravity = 1900;
                bit.drag = 1.9f;
                bit.life = Random.Range(.62f, .96f);
                bit.spin = Random.Range(-540f, 540f);
                bit.flip = true;
            }
        }

        public void Sparkles(Vector3 world, int count, float speed, float size = 56f)
        {
            Sprite sprite = db != null ? db.rewardSparkle : null;
            if (sprite == null) return;
            Vector2 at = Local(world);
            for (int i = 0; i < count; i++)
            {
                float rad = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                Bit bit = Spawn(sprite, at, Random.Range(size * 0.7f, size * 1.15f), Color.white);
                if (bit == null) continue;
                bit.velocity = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * speed * Random.Range(0.7f, 1.1f);
                bit.drag = 3.4f;
                bit.life = Random.Range(0.5f, 0.75f);
                bit.spin = Random.Range(-200f, 200f);
                bit.grow = -0.4f;
            }
        }

        /// <summary>彩纸从一点往上喷，落下时翻面飘。</summary>
        public void Confetti(Vector3 world, int count, float power, float spread = 0.9f, float angle = 90f)
        {
            float aim = angle * Mathf.Deg2Rad;
            List<Sprite> pool = db != null ? db.rewardConfetti : null;
            if (pool == null || pool.Count == 0) return;
            Vector2 at = Local(world);
            for (int i = 0; i < count; i++)
            {
                Sprite sprite = pool[Random.Range(0, pool.Count)];
                Bit bit = Spawn(sprite, at, Random.Range(30f, 48f), Color.white);
                if (bit == null) continue;
                float rad = aim + Random.Range(-spread, spread);
                bit.velocity = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * power * Random.Range(0.55f, 1.05f);
                bit.gravity = 1500f;
                bit.drag = 1.6f;
                bit.life = Random.Range(1.1f, 1.6f);
                bit.spin = Random.Range(-540f, 540f);
                bit.sway = Random.Range(30f, 80f);
                bit.flip = true;
                bit.rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            }
        }

        /// <summary>整屏从上往下飘彩纸。</summary>
        public IEnumerator ConfettiRain(int count, float span)
        {
            List<Sprite> pool = db != null ? db.rewardConfetti : null;
            if (pool == null || pool.Count == 0) yield break;
            Rect area = layer.rect;
            float step = span / Mathf.Max(1, count);
            for (int i = 0; i < count; i++)
            {
                Vector2 from = new Vector2(Random.Range(-0.5f, 0.5f) * area.width, area.height * 0.5f + 40f);
                Bit bit = Spawn(pool[Random.Range(0, pool.Count)], from, Random.Range(34f, 54f), Color.white);
                if (bit != null)
                {
                    bit.velocity = new Vector2(Random.Range(-80f, 80f), -Random.Range(420f, 680f));
                    bit.gravity = 120f;
                    bit.life = 3.2f;
                    bit.spin = Random.Range(-400f, 400f);
                    bit.sway = Random.Range(60f, 120f);
                    bit.flip = true;
                    bit.rect.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                }
                if (step > 0f)
                    yield return new WaitForSeconds(step);
            }
        }

        // ------------------------------------------------------------ 字

        Text Word(string text, Vector2 at, int fontSize, Color fill, Color rim, float stroke = 5f)
        {
            Text label = UiKit.Label(layer, "Word", text, new Vector2(0.5f, 0.5f), at,
                new Vector2(900f, fontSize * 1.6f), fontSize, fill);
            label.fontStyle = FontStyle.Normal;
            float r = Mathf.Clamp(stroke * 0.72f, 2.2f, 5.2f);
            Ui3DKits.ApplyCandyText(label, rim, r,
                useGradient: true,
                topColor: Color.Lerp(fill, Color.white, 0.25f),
                bottomColor: fill,
                bottomLip: 1.18f, shadowAlpha: 0.34f);
            return label;
        }

        /// <summary>夸奖字：弹出、上浮、淡出。位置收进屏幕，避免贴在边列时被裁掉。</summary>
        public void FloatWord(Vector3 world, string text, Color fill, int fontSize = 48)
        {
            Vector2 at = Local(world);
            Rect area = layer.rect;
            float halfW = text.Length * fontSize * 0.55f;
            float limitX = Mathf.Max(0f, area.width * 0.5f - halfW - 28f);
            at.x = Mathf.Clamp(at.x, -limitX, limitX);
            float ceiling = area.height * 0.5f - fontSize - 150f;
            at.y = Mathf.Min(at.y, ceiling);
            Text label = Word(text, at, fontSize, fill, Color.white, 3f);
            StartCoroutine(FloatRoutine(label));
        }

        IEnumerator FloatRoutine(Text label)
        {
            RectTransform rect = label.rectTransform;
            Vector2 start = rect.anchoredPosition;
            float t = 0f;
            const float life = 0.95f;
            while (t < life && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / life);
                float pop = k < 0.18f ? Ease.OutBack(k / 0.18f) * 1.0f : 1f;
                rect.localScale = Vector3.one * Mathf.Max(0.01f, pop);
                rect.anchoredPosition = start + new Vector2(0f, Ease.OutCubic(k) * 96f);
                Color c = label.color;
                c.a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f;
                label.color = c;
                yield return null;
            }
            UiKit.Discard(label);
        }

        /// <summary>过关横幅：飘带从小弹大，停一会儿再缩回去。</summary>
        public IEnumerator Banner(string text, float hold, Sprite lettering = null)
        {
            Sprite ribbon = db != null ? db.rewardRibbon : null;
            RectTransform root = UiKit.Rect(layer, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0f, 120f),
                new Vector2(900f, 267f));
            Image glow = UiKit.Icon(root, "Glow", Glow, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 700f));
            if (lettering != null)
            {
                var shade = UiKit.Stretch(layer, "Banner");
                shade.SetSiblingIndex(root.GetSiblingIndex());
                var dim = shade.gameObject.AddComponent<Image>();
                dim.color = new Color32(9, 13, 44, 153);
                dim.raycastTarget = false;
                glow.color = new Color(1f, .85f, .5f, .4f);
                UiKit.Icon(root, "Title", lettering, Vector2.one * .5f, Vector2.zero, new Vector2(766f, 236f));
            }
            else
            {
                glow.color = new Color(1f, .95f, .75f, .85f);
                if (ribbon != null)
                    UiKit.Icon(root, "Ribbon", ribbon, Vector2.one * .5f, Vector2.zero, new Vector2(900f, 267f));
                Text label = Word(text, new Vector2(0f, 26f), 84, Color.white, new Color32(0x8A, 0x1E, 0x3A, 0xFF));
                label.rectTransform.SetParent(root, false);
                label.rectTransform.anchoredPosition = new Vector2(0f, 26f);
            }

            float t = 0f;
            const float inTime = 0.38f;
            while (t < inTime)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / inTime);
                root.localScale = Vector3.one * Ease.OutBack(k, 2.2f);
                root.localRotation = Quaternion.Euler(0f, 0f, (1f - k) * -8f);
                yield return null;
            }
            root.localScale = Vector3.one;
            root.localRotation = Quaternion.identity;

            t = 0f;
            while (t < hold)
            {
                t += Time.deltaTime;
                float breathe = 1f + Mathf.Sin(t * 6f) * 0.025f;
                root.localScale = Vector3.one * breathe;
                glow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 20f);
                yield return null;
            }
        }

        public void ClearBanners()
        {
            for (int i = layer.childCount - 1; i >= 0; i--)
            {
                Transform child = layer.GetChild(i);
                if (child.name == "Banner" || child.name == "Splash" || child.name == "Word")
                    UiKit.Discard(child);
            }
        }

        /// <summary>难关开场：压暗、大红字砸下来、小字补一句，再收掉。</summary>
        public IEnumerator Splash(string title, string sub)
        {
            RectTransform root = UiKit.Stretch(layer, "Splash");
            var dim = root.gameObject.AddComponent<Image>();
            dim.color = new Color(0.12f, 0.04f, 0.08f, 0f);
            dim.raycastTarget = true;
            Text big = Word(title, new Vector2(0f, 140f), 120, new Color32(0xFF, 0x4D, 0x5E, 0xFF), Color.white);
            big.rectTransform.SetParent(root, false);
            big.rectTransform.anchoredPosition = new Vector2(0f, 140f);
            Text small = UiKit.Label(root, "Sub", sub, new Vector2(0.5f, 0.5f), new Vector2(0f, 30f),
                new Vector2(900f, 70f), 44, Color.white);
            Ui3DKits.ApplyCandyText(small, Ui3DKits.StrokeCocoa, 2.6f,
                useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xF2, 0xD6, 0xFF),
                bottomLip: 1.10f, shadowAlpha: 0.28f);

            float t = 0f;
            const float total = 1.5f;
            while (t < total)
            {
                t += Time.deltaTime;
                float k = t / total;
                float fadeIn = Mathf.Clamp01(t / 0.18f);
                float fadeOut = Mathf.Clamp01((total - t) / 0.3f);
                dim.color = new Color(0.12f, 0.04f, 0.08f, 0.62f * fadeIn * fadeOut);
                float slam = t < 0.26f ? Mathf.Lerp(2.6f, 1f, Ease.OutCubic(t / 0.26f)) : 1f;
                big.rectTransform.localScale = Vector3.one * slam;
                Color c = big.color;
                c.a = Mathf.Clamp01(t / 0.12f) * fadeOut;
                big.color = c;
                Color s = small.color;
                s.a = Mathf.Clamp01((t - 0.25f) / 0.2f) * fadeOut;
                small.color = s;
                if (t > 0.26f && t - Time.deltaTime <= 0.26f)
                    Shake(layer.parent as RectTransform, 16f, 0.25f);
                yield return null;
            }
            UiKit.Discard(root);
        }

        // ------------------------------------------------------------ 震

        public void Shake(RectTransform target, float amplitude, float duration)
        {
            if (target == null) return;
            if (shakes.TryGetValue(target, out Coroutine running) && running != null)
                return;
            shakes[target] = StartCoroutine(ShakeRoutine(target, amplitude, duration));
        }

        IEnumerator ShakeRoutine(RectTransform target, float amplitude, float duration)
        {
            Vector2 home = target.anchoredPosition;
            float t = 0f;
            while (t < duration && target != null)
            {
                t += Time.deltaTime;
                float fall = 1f - Mathf.Clamp01(t / duration);
                target.anchoredPosition = home + new Vector2(
                    Mathf.Sin(t * 95f) * amplitude * fall,
                    Mathf.Cos(t * 77f) * amplitude * 0.6f * fall);
                yield return null;
            }
            if (target != null)
                target.anchoredPosition = home;
            shakes.Remove(target);
        }
    }

    public static class Ease
    {
        public static float OutCubic(float k) => 1f - Mathf.Pow(1f - Mathf.Clamp01(k), 3f);
        public static float OutQuad(float k) => 1f - (1f - k) * (1f - k);

        public static float OutBack(float k, float s = 1.7f)
        {
            k = Mathf.Clamp01(k) - 1f;
            return k * k * ((s + 1f) * k + s) + 1f;
        }

        /// <summary>阻尼弹簧：0 处位移 1，越往后晃得越小。</summary>
        public static float Spring(float k, float freq = 3.2f, float damp = 5f)
        {
            k = Mathf.Clamp01(k);
            return Mathf.Exp(-damp * k) * Mathf.Cos(freq * Mathf.PI * 2f * k);
        }
    }
}
