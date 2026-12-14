using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.U2D;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 0 3D 休闲糖果果冻 UI 视觉套件。
    /// 统一从 Resources/Atlases/Ui3DCore 加载 ASTC_4x4 Q100 SpriteAtlas（源 PNG 位于非 Resources 的 AtlasSources/Ui3D/），
    /// 并提供多级兜底（Editor 源图 -> 程序化糖果质感占位），杜绝粉块/白块。
    /// 严格执行 T0-T4 黄金字阶（>=26px 底线、禁纯黑 #000000、禁粗体 TTF 叠 Bold）、>=56px 触控热区与 0.94x 果冻按压回弹。
    /// </summary>
    public static class Ui3DKits
    {
        public const string AtlasResourcePath = "Atlases/Ui3DCore";
        public const string EditorSourceFolder = "Assets/DressSort/AtlasSources/Ui3D/";

        // ------------------------------------------------------------ T0-T4 黄金字阶（1080x1920 基准）
        public const int T0 = 46; // 大标题 44-50px
        public const int T1 = 38; // 主 CTA 36-42px
        public const int T2 = 32; // 次钮 / 顶栏胶囊 30-34px
        public const int T3 = 28; // 正文 / 道具名 28-30px
        public const int T4 = 26; // 辅标硬底线 >=26px
        public const int MinFontSize = 26;
        public const float MinTouchSize = 56f;

        // ------------------------------------------------------------ 统一 3D 休闲糖果色板（严禁纯黑 #000000）
        public static readonly Color Cocoa = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        public static readonly Color CocoaSoft = new Color32(0x6D, 0x42, 0x49, 0xFF);
        public static readonly Color CocoaMuted = new Color32(0x7A, 0x4D, 0x55, 0xFF);
        public static readonly Color CreamLight = new Color32(0xFF, 0xF9, 0xF2, 0xFF);
        public static readonly Color CreamWarm = new Color32(0xFD, 0xF1, 0xE3, 0xFF);
        public static readonly Color Champagne = new Color32(0xE8, 0xC9, 0x9B, 0xFF);
        public static readonly Color Mint = new Color32(0x24, 0xC7, 0x96, 0xFF);
        public static readonly Color Rose = new Color32(0xFF, 0x5A, 0x8A, 0xFF);
        public static readonly Color RosePink = new Color32(0xFF, 0x5A, 0x8A, 0xFF);
        public static readonly Color Gold = new Color32(0xFF, 0xB8, 0x30, 0xFF);
        public static readonly Color Emerald = new Color32(0x18, 0xC9, 0x7E, 0xFF);
        public static readonly Color Sky = new Color32(0x4D, 0xB8, 0xFF, 0xFF);
        public static readonly Color PlumBadge = new Color32(0xC8, 0x28, 0x5E, 0xFF);
        public static readonly Color RubyDot = new Color32(0xFF, 0x38, 0x5C, 0xFF);
        public static readonly Color AmberWarn = new Color32(0xFF, 0xE0, 0x4A, 0xFF);
        public static readonly Color CocoaOutline = new Color32(0x4A, 0x26, 0x2C, 0xE8);
        public static readonly Color CocoaShadow = new Color32(0x4A, 0x26, 0x2C, 0x6B);
        public static readonly Color CreamOutline = new Color32(0xFF, 0xF9, 0xF2, 0xF2);
        public static readonly Color ModalDim = new Color32(0x2A, 0x15, 0x1B, 0x92);

        // ------------------------------------------------------------ 26 枚 P0 精灵键名常量
        public static class Keys
        {
            // Buttons & 9-slice frames (9)
            public const string BtnMint = "btn_mint";
            public const string BtnRose = "btn_rose";
            public const string BtnGold = "btn_gold";
            public const string BtnEmerald = "btn_emerald";
            public const string BtnSky = "btn_sky";
            public const string BtnCocoa = "btn_cocoa";
            public const string PanelCream = "panel_cream";
            public const string PillHud = "pill_hud";
            public const string CardSlot = "card_slot";

            // 6 Frameless 3D sculpted Home wing icons
            public const string IcoRank = "ico_rank";
            public const string IcoCheckin = "ico_checkin";
            public const string IcoClub = "ico_club";
            public const string IcoWorkshop = "ico_workshop";
            public const string IcoQuest = "ico_quest";
            public const string IcoEvent = "ico_event";

            // 11 Top HUD & In-Level Booster 3D icons
            public const string IcoEnergy = "ico_energy";
            public const string IcoStar = "ico_star";
            public const string IcoCrown = "ico_crown";
            public const string IcoSteps = "ico_steps";
            public const string IcoPause = "ico_pause";
            public const string IcoProfile = "ico_profile";
            public const string IcoAdPlay = "ico_ad_play";
            public const string IcoSwap = "ico_swap";
            public const string IcoUndo = "ico_undo";
            public const string IcoShuffle = "ico_shuffle";
            public const string IcoHook = "ico_hook";
        }

        static SpriteAtlas cachedAtlas;
        static bool atlasLoaded;
        static bool missingAtlasLogged;
        static readonly Dictionary<string, Sprite> spriteCache = new Dictionary<string, Sprite>(32);
        static Sprite fallbackPill;
        static Sprite fallbackCard;
        static Sprite fallbackCircle;

        public static readonly string[] AllRequiredKeys =
        {
            Keys.BtnMint, Keys.BtnRose, Keys.BtnGold, Keys.BtnEmerald, Keys.BtnSky, Keys.BtnCocoa,
            Keys.PanelCream, Keys.PillHud, Keys.CardSlot,
            Keys.IcoRank, Keys.IcoCheckin, Keys.IcoClub, Keys.IcoWorkshop, Keys.IcoQuest, Keys.IcoEvent,
            Keys.IcoEnergy, Keys.IcoStar, Keys.IcoCrown, Keys.IcoSteps, Keys.IcoPause, Keys.IcoProfile,
            Keys.IcoAdPlay, Keys.IcoSwap, Keys.IcoUndo, Keys.IcoShuffle, Keys.IcoHook,
        };

        /// <summary>编辑器重新导入图集后可清理缓存，确保拿到最新精灵。</summary>
        public static void ClearCache()
        {
            cachedAtlas = null;
            atlasLoaded = false;
            missingAtlasLogged = false;
            spriteCache.Clear();
        }

        /// <summary>
        /// 优先从 Resources/Atlases/Ui3DCore 加载已打包 SpriteAtlas。
        /// 在 Play Mode 或微信真机下若图集缺失或 spriteCount == 0，立即报 Debug.LogError，绝不静默掩盖！
        /// </summary>
        public static SpriteAtlas LoadAtlas(bool forceReload = false)
        {
            if (forceReload)
            {
                cachedAtlas = null;
                atlasLoaded = false;
                missingAtlasLogged = false;
            }
            if (!atlasLoaded)
            {
                atlasLoaded = true;
                cachedAtlas = Resources.Load<SpriteAtlas>(AtlasResourcePath);
                int count = cachedAtlas != null ? cachedAtlas.spriteCount : 0;
                if ((cachedAtlas == null || count == 0) && !missingAtlasLogged)
                {
                    missingAtlasLogged = true;
                    string msg = "[Ui3DKits] SpriteAtlas 'Resources/" + AtlasResourcePath
                        + "' missing or empty (spriteCount=" + count
                        + ")! Ensure ProjectSettings/EditorSettings.asset m_SpritePackerMode == 4 and run SpriteAtlasUtility.PackAllAtlases.";
                    if (Application.isPlaying || !Application.isEditor)
                        Debug.LogError(msg);
                    else
                        Debug.LogWarning(msg);
                }
            }
            return cachedAtlas;
        }

        /// <summary>
        /// 严格验证打包后的 Resources/Atlases/Ui3DCore 精灵数量（绝不走 Editor AssetDatabase 兜底）。
        /// QA 验收门禁断言返回值 >= 26。
        /// </summary>
        public static int DebugVerifyAtlasLoaded()
        {
            SpriteAtlas atlas = Resources.Load<SpriteAtlas>(AtlasResourcePath);
            if (atlas == null) return 0;
            cachedAtlas = atlas;
            atlasLoaded = true;
            return atlas.spriteCount;
        }

        /// <summary>严格逐一校验 26 枚必需 UI 精灵是否均可直接从打包后的 Ui3DCore SpriteAtlas 取出。</summary>
        public static int DebugVerifyAllRequiredFromAtlas()
        {
            SpriteAtlas atlas = Resources.Load<SpriteAtlas>(AtlasResourcePath);
            if (atlas == null || atlas.spriteCount == 0) return 0;
            int ok = 0;
            for (int i = 0; i < AllRequiredKeys.Length; i++)
            {
                Sprite s = atlas.GetSprite(AllRequiredKeys[i]);
                if (s != null) ok++;
            }
            return ok;
        }

        static SpriteAtlas Atlas => LoadAtlas(false);

        /// <summary>
        /// 按键名从 Ui3DCore SpriteAtlas 取精灵（带缓存）。
        /// Play Mode 与微信端严格直读打包图集（缺失即报 Debug.LogError，绝不用 Editor AssetDatabase 掩盖真机空图集问题）；
        /// 仅 Editor 非播放离线模式下允许回退 AtlasSources/Ui3D/。
        /// </summary>
        public static Sprite GetSprite(string key, bool allowProceduralFallback = false)
        {
            if (string.IsNullOrEmpty(key))
                return allowProceduralFallback ? FallbackPill : null;

            if (spriteCache.TryGetValue(key, out Sprite cached) && cached != null)
                return cached;

            Sprite found = null;
            SpriteAtlas atlas = LoadAtlas(false);
            if (atlas != null && atlas.spriteCount > 0)
                found = atlas.GetSprite(key);

            if (found == null)
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    found = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(EditorSourceFolder + key + ".png");
                }
                else
                {
                    Debug.LogError("[Ui3DKits] Sprite '" + key + "' not found in packed SpriteAtlas 'Resources/"
                        + AtlasResourcePath + "' (spriteCount=" + (atlas != null ? atlas.spriteCount : 0) + ")!");
                }
#else
                Debug.LogError("[Ui3DKits] Sprite '" + key + "' missing from packed SpriteAtlas 'Resources/"
                    + AtlasResourcePath + "'!");
#endif
            }

            if (found != null)
            {
                spriteCache[key] = found;
                return found;
            }

            if (!allowProceduralFallback)
                return null;

            if (key == Keys.PanelCream || key == Keys.CardSlot)
                return FallbackCard;
            if (key.StartsWith("btn_", StringComparison.Ordinal) || key == Keys.PillHud)
                return FallbackPill;
            return FallbackCircle;
        }

        /// <summary>尝试取图集精灵；缺失时回退给定旧 Sprite，再回退安全程序占位。</summary>
        public static Sprite GetSpriteOr(string key, Sprite legacyFallback, out bool usedProcedural)
        {
            Sprite s = GetSprite(key, false);
            if (s != null)
            {
                usedProcedural = false;
                return s;
            }
            if (legacyFallback != null)
            {
                usedProcedural = false;
                return legacyFallback;
            }
            usedProcedural = true;
            return GetSprite(key, true);
        }

        public static Color FallbackTintFor(string key)
        {
            switch (key)
            {
                case Keys.BtnMint: return Mint;
                case Keys.BtnRose: return Rose;
                case Keys.BtnGold: return Gold;
                case Keys.BtnEmerald: return Emerald;
                case Keys.BtnSky: return Sky;
                case Keys.BtnCocoa: return Cocoa;
                case Keys.PillHud: return new Color32(0x58, 0x31, 0x39, 0xE8);
                case Keys.PanelCream: return CreamLight;
                case Keys.CardSlot: return CreamWarm;
                default: return Color.white;
            }
        }

        public static Sprite FallbackPill
        {
            get
            {
                if (fallbackPill == null)
                    fallbackPill = BuildGlossySprite(96, 48, 22, true);
                return fallbackPill;
            }
        }

        public static Sprite FallbackCard
        {
            get
            {
                if (fallbackCard == null)
                    fallbackCard = BuildGlossySprite(96, 96, 22, true);
                return fallbackCard;
            }
        }

        public static Sprite FallbackCircle
        {
            get
            {
                if (fallbackCircle == null)
                    fallbackCircle = BuildGlossySprite(64, 64, 31, false);
                return fallbackCircle;
            }
        }

        /// <summary>极简柔光糖果渐变占位（仅当 Ui3DCore 与源图皆尚未落盘时兜底，绝不白块/粉块）。</summary>
        static Sprite BuildGlossySprite(int w, int h, int r, bool withLip)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color[w * h];
            float lipH = withLip ? h * 0.16f : 0f;
            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, r, w - r);
                    float cy = Mathf.Clamp(y + 0.5f, r, h - r);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(r - d + 0.6f);
                    if (a <= 0.001f)
                    {
                        px[y * w + x] = Color.clear;
                        continue;
                    }
                    // Top bright sheen + gentle gradient + bottom darker 3D lip
                    float shade = Mathf.Lerp(0.84f, 1.06f, ny);
                    if (withLip && y < lipH)
                        shade *= 0.80f;
                    if (ny > 0.72f && ny < 0.90f && d < r - 3.5f)
                        shade = Mathf.Min(1.18f, shade + 0.14f);
                    // Crisp soft rim
                    float edge = Mathf.Clamp01((r - d) / 2.2f);
                    float c = Mathf.Lerp(0.62f, shade, edge);
                    px[y * w + x] = new Color(Mathf.Min(1f, c), Mathf.Min(1f, c), Mathf.Min(1f, c), a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            int bx = Mathf.Min(r, w / 3);
            int by = Mathf.Min(r, h / 3);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(bx, by, bx, by));
        }

        // ------------------------------------------------------------ 布局与九宫工具

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            if (rect == null) return;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        public static void Stretch(RectTransform rect)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>按控件高度/宽度自适应九宫缩放，防止胶囊或卡片出现尖角挤压。</summary>
        public static void ApplySprite(Image image, string key, Vector2 size, Sprite legacyFallback = null,
            bool preserveAspect = false)
        {
            if (image == null) return;
            Sprite sprite = GetSpriteOr(key, legacyFallback, out bool procedural);
            image.sprite = sprite;
            image.color = procedural ? FallbackTintFor(key) : Color.white;
            if (sprite == null) return;

            if (!preserveAspect && sprite.border.sqrMagnitude > 0.01f)
            {
                image.preserveAspect = false;
                image.type = Image.Type.Sliced;
                float scale = 100f / Mathf.Max(1f, sprite.pixelsPerUnit);
                float bx = (sprite.border.x + sprite.border.z) * scale;
                float by = (sprite.border.y + sprite.border.w) * scale;
                Rect sr = sprite.rect;
                float mul;
                if (by <= 0.01f && bx > 0.01f && size.y > 1f)
                {
                    // 纯水平三宫胶囊（border.y == border.w == 0）：按目标高度精确等比缩放端帽（支持放大与缩小），保证 1:1 完美半圆弧
                    mul = (sr.height * scale) / size.y;
                    if (size.x > 1f && bx / mul > size.x * 0.92f)
                        mul = bx / (size.x * 0.92f);
                }
                else
                {
                    mul = 1f;
                    if (size.x > 1f && bx > size.x * 0.88f)
                        mul = Mathf.Max(mul, bx / (size.x * 0.88f));
                    if (size.y > 1f && by > size.y * 0.88f)
                        mul = Mathf.Max(mul, by / (size.y * 0.88f));
                    if (size.y > 1f && sr.width > sr.height * 1.25f)
                        mul = Mathf.Max(mul, (sr.height * scale) / size.y);
                }
                image.pixelsPerUnitMultiplier = mul;
            }
            else
            {
                image.type = Image.Type.Simple;
                image.preserveAspect = preserveAspect;
            }
        }

        // ------------------------------------------------------------ 字体与可读性规范（12 向圆周描边 + 色彩协调）

        public static readonly Color HudInk        = new Color32(0x26, 0x3B, 0x66, 0xFF);
        public static readonly Color StrokeEmerald = new Color32(0x14, 0x5B, 0x18, 0xFF);
        public static readonly Color StrokeTeal    = new Color32(0x10, 0x44, 0x8F, 0xFF);
        public static readonly Color StrokeBerry   = new Color32(0x96, 0x1F, 0x3A, 0xFF);
        public static readonly Color StrokeAmber   = new Color32(0x9A, 0x46, 0x05, 0xFF);
        public static readonly Color StrokeSlate   = new Color32(0x36, 0x47, 0x62, 0xFF);
        public static readonly Color StrokeCocoa   = new Color32(0x3D, 0x20, 0x1A, 0xFF);

        /// <summary>将弹窗配色键统一映射到专属手绘香槟金丝绸折耳标题丝带（绝不再拿按钮胶囊冒充弹窗标题）。</summary>
        public static string ResolveModalRibbonKey(string barOrRibbonKey)
        {
            string k = barOrRibbonKey ?? "";
            if (k.Contains("blue") || k.Contains("sky") || k.Contains("mint") || k.Contains("aqua"))
                return "modal_ribbon_aqua";
            if (k.Contains("mango") || k.Contains("gold") || k.Contains("amber"))
                return "modal_ribbon_gold";
            return "modal_ribbon_rose";
        }

        /// <summary>按按钮/丝带皮肤色相自动匹配商业级同色系深描边与柔光底色（Royal Match 质感核心）。</summary>
        public static void ResolveCandyTextStyle(string skinKey, out Color strokeColor, out Color gradBottom)
        {
            string k = skinKey ?? "";
            if (k.Contains("lime") || k.Contains("emerald"))
            {
                strokeColor = StrokeEmerald;
                gradBottom = new Color32(0xF2, 0xFF, 0xD8, 0xFF);
            }
            else if (k.Contains("blue") || k.Contains("sky") || k.Contains("mint") || k.Contains("aqua"))
            {
                strokeColor = StrokeTeal;
                gradBottom = new Color32(0xE8, 0xFC, 0xFF, 0xFF);
            }
            else if (k.Contains("mango") || k.Contains("gold") || k.Contains("amber"))
            {
                strokeColor = StrokeAmber;
                gradBottom = new Color32(0xFF, 0xF3, 0xC6, 0xFF);
            }
            else if (k.Contains("rose") || k.Contains("pink") || k.Contains("ribbon"))
            {
                strokeColor = StrokeBerry;
                gradBottom = new Color32(0xFF, 0xF1, 0xE2, 0xFF);
            }
            else if (k.Contains("slate") || k.Contains("grey") || k.Contains("gray"))
            {
                strokeColor = StrokeSlate;
                gradBottom = new Color32(0xF0, 0xF4, 0xFA, 0xFF);
            }
            else
            {
                strokeColor = StrokeCocoa;
                gradBottom = new Color32(0xF8, 0xEC, 0xDC, 0xFF);
            }
        }

        /// <summary>为 Text 挂载 12 向圆周描边 + 3D 底沿（自动清理旧版四角 Outline 与重影 Shadow）。</summary>
        public static CrispCandyText ApplyCandyText(Text txt, Color strokeColor, float radius = 2.6f,
            bool useGradient = false, Color? topColor = null, Color? bottomColor = null,
            float bottomLip = 1.12f, float shadowAlpha = 0.24f)
        {
            if (txt == null) return null;
            StripLegacyTextEffects(txt);
            var fx = txt.GetComponent<CrispCandyText>();
            if (fx == null) fx = txt.gameObject.AddComponent<CrispCandyText>();
            fx.enabled = true;
            fx.StrokeColor = strokeColor;
            fx.Radius = radius;
            fx.BottomLip = bottomLip;
            fx.ShadowOffsetY = 2.6f;
            fx.ShadowAlpha = shadowAlpha;
            fx.UseGradient = useGradient;
            if (topColor.HasValue) fx.TopColor = topColor.Value;
            if (bottomColor.HasValue) fx.BottomColor = bottomColor.Value;
            return fx;
        }

        /// <summary>彻底清除会造成四角分叉或 10 倍重影糊团的旧版 Outline/Shadow 文本特效。</summary>
        public static void StripLegacyTextEffects(Text txt)
        {
            if (txt == null) return;
            var shadows = txt.GetComponents<Shadow>();
            for (int i = 0; i < shadows.Length; i++)
            {
                if (shadows[i] != null) shadows[i].enabled = false;
            }
        }

        /// <summary>创建符合 T0-T4（>=26px 硬底线、ResourceHanRoundedCN-Heavy 粗圆体、12 向圆周描边）的展示文字。</summary>
        public static Text MakeText(Transform parent, string name, string content, Vector2 anchor,
            Vector2 offset, Vector2 size, int fontSize, Color color,
            TextAnchor align = TextAnchor.MiddleCenter, bool withOutline = false, Color? outlineColor = null)
        {
            int safeSize = Mathf.Max(MinFontSize, fontSize);
            Text txt = UiKit.Label(parent, name, content, anchor, offset, size, safeSize, color, align);
            txt.fontStyle = FontStyle.Normal;
            txt.raycastTarget = false;
            txt.resizeTextForBestFit = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;

            if (withOutline)
            {
                Color oc = outlineColor ?? (IsLightColor(color) ? StrokeCocoa : CreamOutline);
                bool lightFace = IsLightColor(color);
                float r = lightFace
                    ? Mathf.Clamp(safeSize * 0.068f, 2.0f, 3.6f)
                    : Mathf.Clamp(safeSize * 0.048f, 1.4f, 2.2f);
                ApplyCandyText(txt, oc, r,
                    useGradient: false,
                    bottomLip: lightFace ? 1.10f : 0f,
                    shadowAlpha: lightFace ? 0.24f : 0f);
            }
            return txt;
        }

        /// <summary>创建正文/副标题/引导文案（ResourceHanRoundedCN-Medium 柔圆体，零模糊描边，干净高级）。</summary>
        public static Text MakeBodyText(Transform parent, string name, string content, Vector2 anchor,
            Vector2 offset, Vector2 size, int fontSize, Color color,
            TextAnchor align = TextAnchor.MiddleCenter)
        {
            int safeSize = Mathf.Max(MinFontSize, fontSize);
            Text txt = UiKit.Label(parent, name, content, anchor, offset, size, safeSize, color, align);
            txt.font = UiKit.BodyFont;
            txt.fontStyle = FontStyle.Normal;
            txt.raycastTarget = false;
            txt.resizeTextForBestFit = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }

        public static void AddSoftShadow(Graphic graphic, Vector2? dist = null, Color? color = null)
        {
            if (graphic == null) return;
            // 对已经挂载 12 向 CrispCandyText 的文本严禁叠挂 Unity Shadow，彻底杜绝 10 倍重影发糊！
            if (graphic is Text textComp)
            {
                var candy = textComp.GetComponent<CrispCandyText>();
                if (candy != null && candy.enabled)
                {
                    Vector2 d = dist ?? new Vector2(0f, -3f);
                    candy.ShadowOffsetY = Mathf.Clamp(Mathf.Abs(d.y), 1.5f, 4.5f);
                    candy.ShadowAlpha = Mathf.Max(candy.ShadowAlpha, color.HasValue ? Mathf.Min(0.32f, color.Value.a) : 0.26f);
                    return;
                }
            }
            var sh = graphic.GetComponent<Shadow>();
            if (sh == null) sh = graphic.gameObject.AddComponent<Shadow>();
            sh.effectColor = color ?? CocoaShadow;
            sh.effectDistance = dist ?? new Vector2(0f, -4f);
            sh.enabled = true;
        }

        // ------------------------------------------------------------ 高光泽 3D 控件构建器

        /// <summary>构建高光泽 3D 糖果果冻按钮（支持可选左侧 3D 图标、同色系 12 向圆周描边 + 光泽渐变、0.94x 按压回弹）。</summary>
        public static Button MakeJellyButton(Transform parent, string name, string buttonKey, string caption,
            Vector2 anchor, Vector2 offset, Vector2 size, int fontSize, Color textColor,
            string leadingIconKey = null, float iconSize = 0f, bool outlineText = true,
            float pressedScale = 0.94f, Sprite legacyFallback = null,
            UnityEngine.Events.UnityAction onClick = null)
        {
            Vector2 safeSize = new Vector2(Mathf.Max(MinTouchSize, size.x), Mathf.Max(MinTouchSize, size.y));
            RectTransform rect = UiKit.Rect(parent, name, anchor, offset, safeSize);
            var face = rect.gameObject.AddComponent<Image>();
            face.raycastTarget = true;
            ApplySprite(face, buttonKey, safeSize, legacyFallback, preserveAspect: false);

            float yOffset = safeSize.y * 0.055f;
            bool lightFace = IsLightColor(textColor);
            bool glossyColorfulButton = buttonKey != null
                && (buttonKey.Contains("lime") || buttonKey.Contains("blue") || buttonKey.Contains("rose")
                    || buttonKey.Contains("pink") || buttonKey.Contains("mango") || buttonKey.Contains("gold")
                    || buttonKey.Contains("emerald") || buttonKey.Contains("sky") || buttonKey.Contains("mint")
                    || buttonKey.Contains("slate"));
            bool wantCandyStroke = (outlineText || (lightFace && glossyColorfulButton)) && lightFace;

            // 先建文本以精确量取 preferredWidth，再把 [图标 + 间距 + 文字] 作为整体光学居中
            Text label = MakeText(rect, "Label", caption, new Vector2(0.5f, 0.5f),
                new Vector2(0f, yOffset),
                new Vector2(Mathf.Max(60f, safeSize.x - 36f), safeSize.y * 0.72f),
                fontSize, textColor, TextAnchor.MiddleCenter, withOutline: false);

            if (!string.IsNullOrEmpty(leadingIconKey))
            {
                float icoSz = iconSize > 1f ? iconSize : Mathf.Clamp(safeSize.y * 0.56f, 36f, 68f);
                Sprite icoSp = GetSprite(leadingIconKey, false);
                if (icoSp != null)
                {
                    float gap = Mathf.Clamp(fontSize * 0.34f, 10f, 18f);
                    float maxTextW = Mathf.Max(60f, safeSize.x - icoSz - gap - 56f);
                    float measuredW = label.preferredWidth;
                    if (measuredW <= 1f && !string.IsNullOrEmpty(caption))
                        measuredW = caption.Length * fontSize * 0.85f;
                    float textW = Mathf.Min(measuredW, maxTextW);
                    float pairW = icoSz + gap + textW;
                    float minIcoX = -safeSize.x * 0.5f + 26f + icoSz * 0.5f;
                    float icoX = Mathf.Max(minIcoX, -pairW * 0.5f + icoSz * 0.5f);
                    float lblX = icoX + icoSz * 0.5f + gap + textW * 0.5f;

                    Image ico = UiKit.Icon(rect, "Icon", icoSp, new Vector2(0.5f, 0.5f),
                        new Vector2(icoX, yOffset - 1f), new Vector2(icoSz, icoSz));
                    ico.preserveAspect = true;
                    ico.raycastTarget = false;

                    label.rectTransform.anchoredPosition = new Vector2(lblX, yOffset);
                    label.rectTransform.sizeDelta = new Vector2(maxTextW, safeSize.y * 0.72f);
                }
            }

            if (wantCandyStroke)
            {
                ResolveCandyTextStyle(buttonKey, out Color strokeCol, out Color gradBot);
                float r = Mathf.Clamp(fontSize * 0.068f, 2.1f, 3.6f);
                ApplyCandyText(label, strokeCol, r,
                    useGradient: true, topColor: Color.white, bottomColor: gradBot,
                    bottomLip: 1.15f, shadowAlpha: 0.24f);
            }
            else if (outlineText && !lightFace)
            {
                // 浅底深字按钮保持利落清晰，不堆厚重糊边
                label.color = textColor;
            }

            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(button, pressedScale);
            if (onClick != null)
                Sfx.BindClick(button, onClick);
            return button;
        }

        /// <summary>构建无框 3D 精雕悬浮大图标按钮（首页左右 3+3 双翼：104px 雕塑图标 + 软投影 + 26px 可可描边字）。</summary>
        public static Button MakeFloatingIconButton(Transform parent, string name, string iconKey, string caption,
            Vector2 anchor, Vector2 offset, out Image iconImage, out Text captionLabel,
            float iconSize = 104f, int captionFontSize = T4, Sprite legacyFallback = null)
        {
            float hitW = Mathf.Max(MinTouchSize, iconSize + 24f);
            float hitH = Mathf.Max(MinTouchSize, iconSize + 44f);
            RectTransform root = UiKit.Rect(parent, name, anchor, offset, new Vector2(hitW, hitH));

            // 透明触控底板确保热区宽松 >=128x148 且画面 100% 无框通透
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            Sprite sp = GetSpriteOr(iconKey, legacyFallback, out bool proc);
            // 底部柔和环境投影（暖可可半透，非黑块）
            Image drop = UiKit.Icon(root, "DropShadow", sp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 12f - 7f), new Vector2(iconSize * 1.02f, iconSize * 1.02f));
            drop.color = new Color(0.29f, 0.15f, 0.17f, 0.24f);
            drop.preserveAspect = true;
            drop.raycastTarget = false;
            drop.gameObject.SetActive(sp != null && !proc);

            iconImage = UiKit.Icon(root, "Icon", sp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 12f), new Vector2(iconSize, iconSize));
            iconImage.color = proc ? FallbackTintFor(iconKey) : Color.white;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;

            captionLabel = MakeText(root, "Label", caption, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -iconSize * 0.5f - 10f), new Vector2(hitW + 24f, 38f),
                Mathf.Max(T4, captionFontSize), Cocoa, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: CreamOutline);
            AddSoftShadow(captionLabel, new Vector2(0f, -2.5f), new Color(0.29f, 0.15f, 0.17f, 0.34f));

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, 0.92f);
            return btn;
        }

        /// <summary>构建 9-Slice 暖瓷奶油 3D 面板或道具缓冲卡槽。</summary>
        public static Image MakeCreamCard(Transform parent, string name, Vector2 anchor, Vector2 offset,
            Vector2 size, bool slotStyle = false, Sprite legacyFallback = null)
        {
            string key = slotStyle ? Keys.CardSlot : Keys.PanelCream;
            RectTransform rect = UiKit.Rect(parent, name, anchor, offset, size);
            var img = rect.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            ApplySprite(img, key, size, legacyFallback, preserveAspect: false);
            return img;
        }

        /// <summary>构建高光泽 3D 顶栏状态胶囊（左侧嵌入式/溢出式 3D 图标 + 右侧防折行数值）。</summary>
        public static Image MakeHudPill(Transform parent, string name, Vector2 anchor, Vector2 offset,
            Vector2 size, string iconKey, string initialText, int fontSize,
            out Text valueLabel, out Image iconImage, Color? textColor = null,
            string pillKey = Keys.PillHud, Sprite legacyPillFallback = null, Sprite legacyIconFallback = null)
        {
            RectTransform rect = UiKit.Rect(parent, name, anchor, offset, size);
            var plate = rect.gameObject.AddComponent<Image>();
            plate.raycastTarget = false;
            ApplySprite(plate, pillKey, size, legacyPillFallback, preserveAspect: false);

            float icoSz = Mathf.Clamp(size.y * 0.96f, 48f, 82f);
            Sprite icoSp = GetSpriteOr(iconKey, legacyIconFallback, out bool proc);
            iconImage = UiKit.Icon(rect, "Icon", icoSp, new Vector2(0f, 0.5f),
                new Vector2(icoSz * 0.34f, 1f), new Vector2(icoSz, icoSz));
            iconImage.color = proc ? Gold : Color.white;
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = false;
            iconImage.gameObject.SetActive(icoSp != null);
            if (icoSp != null)
                AddSoftShadow(iconImage, new Vector2(0f, -4f), new Color(0.24f, 0.12f, 0.10f, 0.32f));

            Color ink = textColor ?? CreamLight;
            float leftPad = icoSp != null ? icoSz * 0.72f : 12f;
            float availW = Mathf.Max(64f, size.x - leftPad - 18f);
            bool lightInk = IsLightColor(ink);
            valueLabel = MakeText(rect, "Text", initialText, new Vector2(0f, 0.5f),
                new Vector2(leftPad + availW * 0.5f, 1f), new Vector2(availW, size.y * 0.82f),
                Mathf.Max(MinFontSize, fontSize), ink, TextAnchor.MiddleCenter,
                withOutline: lightInk, outlineColor: StrokeCocoa);
            return plate;
        }

        /// <summary>通用高光泽宝石红点 / 计数微章（文字底线 >=26px）。</summary>
        public static void ApplyBadge(Transform host, bool showDot, string countText, Vector2 pos)
        {
            if (host == null) return;
            Transform found = host.Find("RedDot");
            bool visible = showDot || !string.IsNullOrEmpty(countText);
            if (!visible)
            {
                if (found != null) found.gameObject.SetActive(false);
                return;
            }

            Image dot = found != null ? found.GetComponent<Image>() : null;
            Text txt;
            if (dot == null)
            {
                dot = UiKit.Icon(host, "RedDot", null, new Vector2(0.5f, 0.5f), pos, new Vector2(36f, 36f));
                dot.raycastTarget = false;
                txt = MakeText(dot.transform, "Count", "", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 2f), new Vector2(90f, 38f), T4, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true, outlineColor: CocoaOutline);
            }
            else
            {
                txt = dot.transform.Find("Count")?.GetComponent<Text>();
            }

            bool hasText = !string.IsNullOrEmpty(countText);
            dot.rectTransform.anchoredPosition = pos;
            if (hasText)
            {
                Vector2 sz = new Vector2(Mathf.Max(78f, countText.Length * 22f + 26f), 42f);
                dot.rectTransform.sizeDelta = sz;
                ApplySprite(dot, Keys.BtnRose, sz, null, preserveAspect: false);
                if (dot.sprite == FallbackPill)
                    dot.color = RubyDot;
            }
            else
            {
                dot.rectTransform.sizeDelta = new Vector2(34f, 34f);
                dot.sprite = FallbackCircle;
                dot.type = Image.Type.Simple;
                dot.preserveAspect = true;
                dot.color = RubyDot;
                var ol = dot.GetComponent<Outline>() ?? dot.gameObject.AddComponent<Outline>();
                ol.effectColor = CreamOutline;
                ol.effectDistance = new Vector2(2f, -2f);
            }

            if (txt != null)
            {
                txt.gameObject.SetActive(hasText);
                if (hasText)
                {
                    txt.fontSize = T4;
                    txt.text = countText;
                }
            }
            dot.gameObject.SetActive(true);
            dot.transform.SetAsLastSibling();
        }

        static bool IsLightColor(Color c) => (c.r * 0.299f + c.g * 0.587f + c.b * 0.114f) > 0.62f;

        // ------------------------------------------------------------ Phase 1 Meta 3D UI 通用构件

        /// <summary>
        /// 统一将任意居中弹窗底板适配到 720x1280 与 1170x2532 安全区内（严格避让顶栏微信胶囊与底部 Home Indicator）。
        /// </summary>
        public static void FitBoardToSafeArea(RectTransform board, Vector2 boardSize, float topOverflow = 88f)
        {
            if (board == null) return;
            float canvasW = ScreenFit.CanvasW > 100f ? ScreenFit.CanvasW : ScreenFit.DesignW;
            float canvasH = ScreenFit.CanvasH > 100f ? ScreenFit.CanvasH : ScreenFit.DesignH;
            float availW = Mathf.Max(640f, canvasW - 44f);
            float availH = Mathf.Max(880f, canvasH - ScreenFit.TopPad - ScreenFit.BottomPad - 36f);
            float totalW = boardSize.x + 28f;
            float totalH = boardSize.y + topOverflow + 28f;
            float scale = Mathf.Min(1f, availW / totalW, availH / totalH);
            board.localScale = new Vector3(scale, scale, 1f);
            float yBias = (ScreenFit.BottomPad - ScreenFit.TopPad) * 0.35f - topOverflow * 0.32f * scale;
            board.anchoredPosition = new Vector2(0f, yBias);
        }

        /// <summary>统一高光泽 3D 宝石红香槟金边关闭按钮（×，专属圆角宝石件，零胶囊挤压）。</summary>
        public static Button MakeCloseButton(Transform parent, Vector2 anchor, Vector2 offset,
            UnityEngine.Events.UnityAction onClose = null)
        {
            Button btn = MakeJellyButton(parent, "Close", "btn_close_rose", "", anchor, offset,
                new Vector2(86f, 86f), 46, Color.white, outlineText: false, pressedScale: 0.90f);
            if (btn.targetGraphic is Image img) img.preserveAspect = true;
            Text lbl = btn.GetComponentInChildren<Text>();
            if (lbl != null) lbl.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            AddSoftShadow(btn.targetGraphic, new Vector2(0f, -5f));
            if (onClose != null)
                Sfx.BindClick(btn, onClose);
            return btn;
        }

        /// <summary>统一高光泽 3D 返回胶囊按钮（144x72 热区，零字形缺失，严格避让微信左上安全区）。</summary>
        public static Button MakeBackButton(Transform parent, Vector2 anchor, Vector2 offset,
            UnityEngine.Events.UnityAction onBack = null)
        {
            Button btn = MakeJellyButton(parent, "Back", Keys.BtnCocoa, "返回", anchor, offset,
                new Vector2(142f, 74f), T2, CreamLight, outlineText: true, pressedScale: 0.92f);
            AddSoftShadow(btn.targetGraphic, new Vector2(0f, -4f));
            if (onBack != null)
                Sfx.BindClick(btn, onBack);
            return btn;
        }

        /// <summary>
        /// 统一 3D 休闲弹窗壳：暖可可半透遮罩 + 暖瓷奶油 3D 面板 + 顶部高光泽丝带标题 + 宝石红 × 关闭钮 + 浮动提示条。
        /// 严禁使用死灰/暗紫生硬矩形。
        /// </summary>
        public static RectTransform MakeModalShell(Transform parent, string name, string title,
            Vector2 boardSize, string ribbonKey, out Button closeButton, out Text titleLabel,
            out Image headerRibbon, out Image toastPlate, out Text toastLabel)
        {
            RectTransform root = UiKit.Stretch(parent, name);
            var dim = root.gameObject.AddComponent<Image>();
            dim.color = new Color32(46, 28, 26, 158);
            dim.raycastTarget = true;

            RectTransform board = UiKit.Rect(root, "Board", new Vector2(0.5f, 0.5f), Vector2.zero, boardSize);
            var boardHit = board.gameObject.AddComponent<Image>();
            boardHit.color = new Color(1f, 1f, 1f, 0f);
            boardHit.raycastTarget = true;

            // 统一使用阳光蜜桃精品屋珍珠金边橡木画框（salon_frame），与签到/任务/排行/游戏圈 100% 同源！
            Sprite salonSp = GetSprite("salon_frame", false);
            Image frameImg;
            if (salonSp != null)
            {
                frameImg = UiKit.Icon(board, "Frame", salonSp, new Vector2(0.5f, 0.5f), Vector2.zero,
                    boardSize + new Vector2(68f, 76f));
                frameImg.preserveAspect = false;
                frameImg.raycastTarget = false;
                AddSoftShadow(frameImg, new Vector2(0f, -12f), new Color(0.24f, 0.13f, 0.12f, 0.36f));
            }
            else
            {
                frameImg = MakeCreamCard(board, "Frame", new Vector2(0.5f, 0.5f), Vector2.zero, boardSize, false);
                frameImg.raycastTarget = false;
                AddSoftShadow(frameImg, new Vector2(0f, -10f), new Color(0.24f, 0.11f, 0.15f, 0.42f));
            }

            float top = boardSize.y * 0.5f;
            float ribbonW = Mathf.Min(boardSize.x * 0.82f, 600f);
            float ribbonH = ribbonW * (210f / 680f);
            string mappedRibbon = ResolveModalRibbonKey(ribbonKey);

            RectTransform ribRect = UiKit.Rect(board, "TitleRibbon", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top + 6f), new Vector2(ribbonW, ribbonH));
            headerRibbon = ribRect.gameObject.AddComponent<Image>();
            headerRibbon.raycastTarget = false;
            ApplySprite(headerRibbon, mappedRibbon, new Vector2(ribbonW, ribbonH), null, preserveAspect: true);
            AddSoftShadow(headerRibbon, new Vector2(0f, -8f), new Color(0.28f, 0.14f, 0.12f, 0.30f));

            ResolveCandyTextStyle(mappedRibbon, out Color ribStroke, out Color ribGradBot);
            titleLabel = MakeText(ribRect, "Title", title, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 16f), new Vector2(ribbonW * 0.68f, 76f), T0, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            ApplyCandyText(titleLabel, ribStroke, 3.2f,
                useGradient: true, topColor: Color.white, bottomColor: ribGradBot,
                bottomLip: 1.18f, shadowAlpha: 0.26f);

            closeButton = MakeJellyButton(board, "Close", "btn_close_rose", "", new Vector2(0.5f, 0.5f),
                new Vector2(boardSize.x * 0.5f - 14f, top - 16f), Vector2.one * 92f, 56, Color.white,
                outlineText: false, pressedScale: 0.92f);
            if (closeButton.targetGraphic is Image cImg) cImg.preserveAspect = true;
            Text closeLbl = closeButton.GetComponentInChildren<Text>();
            if (closeLbl != null) closeLbl.rectTransform.anchoredPosition = new Vector2(0f, 2f);
            AddSoftShadow(closeButton.targetGraphic, new Vector2(0f, -5f), new Color(0.32f, 0.14f, 0.14f, 0.30f));

            toastPlate = UiKit.Icon(root, "Toast", GetSprite("soft_counter", true), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(720f, 92f));
            toastPlate.preserveAspect = false;
            AddSoftShadow(toastPlate, new Vector2(0f, -6f));
            toastLabel = MakeText(toastPlate.transform, "Text", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(676f, 68f), T2, Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = MinFontSize;
            toastLabel.resizeTextMaxSize = T2;
            toastPlate.gameObject.SetActive(false);

            FitBoardToSafeArea(board, boardSize + new Vector2(68f, 96f), 76f);
            return board;
        }

        /// <summary>
        /// 零白闪绑定 ArtCdn/Props/&lt;propId&gt;/&lt;propId&gt;_ui.png 或 Resources/Dress3D/Board25D/&lt;propId&gt;，
        /// 统一走 ArtPackLoader.BindPropUiSprite（支持 Editor 0ms 直读、ForceAssetBundlesInEditor 与 WeChat WebGL 按需包 0.18s 淡入），
        /// 离线/缺图时安全回退 Ui3DCore。
        /// </summary>
        public static Image MakeHeroPropAccent(Transform parent, string name, Vector2 anchor, Vector2 offset,
            Vector2 size, string propId, string packId = "props_meta", string fallbackUiKey = null)
        {
            Sprite fallback = !string.IsNullOrEmpty(fallbackUiKey) ? GetSprite(fallbackUiKey, false) : null;
            Image img = UiKit.Icon(parent, name, fallback, anchor, offset, size);
            img.preserveAspect = true;
            img.raycastTarget = false;
            AddSoftShadow(img, new Vector2(0f, -5f), new Color(0.29f, 0.15f, 0.17f, 0.30f));

            if (!string.IsNullOrEmpty(propId))
                ArtPackLoader.BindPropUiSprite(img, propId, fallback);
            return img;
        }

        /// <summary>绑定 ArtCdn 图标（头模/翅膀/裙子 256² 棚拍图）到已有 Image，绝不闪白块。</summary>
        public static void BindArtCdnIcon(Image target, string packId, string spriteName,
            string editorAssetPath, Sprite immediateFallback)
        {
            if (target == null) return;
            string lookup = !string.IsNullOrEmpty(spriteName) ? spriteName : editorAssetPath;
            ArtPackLoader.BindSpriteZeroFlash(target, packId, lookup, immediateFallback);
        }

        public static Sprite LoadArtCdnSpriteEditor(string assetPath)
        {
#if UNITY_EDITOR
            if (!string.IsNullOrEmpty(assetPath))
                return UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
#endif
            return null;
        }

        /// <summary>构建试衣间双排发型选择器第 2 排的 3D 糖果发色珠（立体高光珠 + 选中耀金光环 + 锁态小徽章）。</summary>
        public static Button MakeColorBead(Transform parent, string name, Vector2 anchor, Vector2 offset,
            float beadSize, Color swatchColor, out Image activeRing, out Image swatchFill, out Image lockBadge)
        {
            float hitSize = Mathf.Max(MinTouchSize, beadSize + 18f);
            RectTransform root = UiKit.Rect(parent, name, anchor, offset, new Vector2(hitSize, hitSize));
            var hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            activeRing = UiKit.Icon(root, "Ring", FallbackCircle, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(beadSize + 14f, beadSize + 14f));
            activeRing.color = Gold;
            activeRing.raycastTarget = false;
            var ringOl = activeRing.gameObject.AddComponent<Outline>();
            ringOl.effectColor = CocoaOutline;
            ringOl.effectDistance = new Vector2(2f, -2f);
            activeRing.gameObject.SetActive(false);

            Image rim = UiKit.Icon(root, "Rim", FallbackCircle, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(beadSize + 4f, beadSize + 4f));
            rim.color = CreamLight;
            rim.raycastTarget = false;
            AddSoftShadow(rim, new Vector2(0f, -3f), CocoaShadow);

            swatchFill = UiKit.Icon(root, "Fill", FallbackCircle, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(beadSize - 6f, beadSize - 6f));
            swatchFill.color = swatchColor;
            swatchFill.raycastTarget = false;

            // 顶部月牙镜面高光，营造糖果软胶珠立体质感
            Image gloss = UiKit.Icon(root, "Gloss", FallbackCircle, new Vector2(0.5f, 0.5f),
                new Vector2(-beadSize * 0.14f, beadSize * 0.18f), new Vector2(beadSize * 0.34f, beadSize * 0.22f));
            gloss.color = new Color(1f, 1f, 1f, 0.55f);
            gloss.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 24f);
            gloss.raycastTarget = false;

            Sprite lockSp = Resources.Load<Sprite>("Dress3D/Board25D/prop_gold_lock");
            lockBadge = UiKit.Icon(root, "Lock", lockSp != null ? lockSp : FallbackCircle,
                new Vector2(1f, 0f), new Vector2(-12f, 12f), new Vector2(30f, 30f));
            lockBadge.color = lockSp != null ? Color.white : Cocoa;
            lockBadge.preserveAspect = true;
            lockBadge.raycastTarget = false;
            lockBadge.gameObject.SetActive(false);

            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, 0.90f);
            return btn;
        }
    }

    /// <summary>
    /// 3D 糖果果冻按压回弹组件（0.94x 面积守恒微压 + 欠阻尼弹簧复原，零 GC）。
    /// </summary>
    public class Ui3DPressSquish : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float pressedScale = 0.94f;
        float restScale = 1f;
        float currentScale = 1f;
        float targetScale = 1f;
        float velocity;
        bool isDown;

        public bool IsPressed => isDown;

        public float RestScale
        {
            get => restScale;
            set
            {
                restScale = value;
                if (!isDown) targetScale = restScale;
            }
        }

        public static Ui3DPressSquish Attach(Component host, float pressed = 0.94f)
        {
            if (host == null) return null;
            var squish = host.GetComponent<Ui3DPressSquish>();
            if (squish == null) squish = host.gameObject.AddComponent<Ui3DPressSquish>();
            squish.pressedScale = pressed;
            return squish;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            var sel = GetComponent<Selectable>();
            if (sel != null && !sel.IsInteractable()) return;
            isDown = true;
            targetScale = restScale * pressedScale;
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) => Release();

        void Release()
        {
            isDown = false;
            targetScale = restScale;
        }

        void Update()
        {
            if (Mathf.Abs(currentScale - targetScale) < 0.0005f && Mathf.Abs(velocity) < 0.0005f)
                return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float force = (targetScale - currentScale) * 540f - velocity * 24f;
            velocity += force * dt;
            currentScale += velocity * dt;
            // 按下时略微宽扁做果冻弹性，回弹时归正
            float squash = Mathf.Clamp((restScale - currentScale) * 0.35f, -0.025f, 0.035f);
            transform.localScale = new Vector3(currentScale + squash, currentScale - squash * 0.8f, 1f);
        }

        void OnDisable()
        {
            isDown = false;
            targetScale = currentScale = restScale;
            velocity = 0f;
            transform.localScale = Vector3.one * restScale;
        }
    }

    /// <summary>主行动 CTA 温和呼吸动效（零 GC；按下时让位给 Ui3DPressSquish）。</summary>
    public class Ui3DBreathe : MonoBehaviour
    {
        public float amplitude = 0.026f;
        public float speed = 2.8f;
        Ui3DPressSquish squish;
        float phase;

        void Awake()
        {
            squish = GetComponent<Ui3DPressSquish>();
        }

        void Update()
        {
            if (squish != null && squish.IsPressed) return;
            phase += Time.unscaledDeltaTime * speed;
            float s = 1f + Mathf.Sin(phase) * amplitude;
            if (squish != null)
                squish.RestScale = s;
            else
                transform.localScale = new Vector3(s, s, 1f);
        }

        void OnDisable()
        {
            phase = 0f;
            if (squish != null) squish.RestScale = 1f;
            else transform.localScale = Vector3.one;
        }
    }
}
