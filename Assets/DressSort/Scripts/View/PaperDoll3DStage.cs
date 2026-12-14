using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 真·3D Q版纸娃娃离屏赛璐璐舞台（复用 mori-rosa 实证的离屏 MSAA RenderTexture 架构）：
    /// - 唯一共享 20 骨 HeroRig，所有母版裙/发型/翅膀实时共享骨骼重定向，零重复 Animator；
    /// - 穿连衣裙时自动隐藏躯干内衬 ChibiTorsoInner，彻底 0% 穿模；
    /// - 内置呼吸微动、自然眨眼（2x2 表情贴图）、4 骨裙摆 + 2 骨后发 + 2 骨翅膀弹性跟动；
    /// - 支持手指水平拖动 360° 自由旋转、点击互动惊喜表情、换装欢呼 360° 转圈！
    /// </summary>
    public sealed class PaperDoll3DStage : MonoBehaviour,
        IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerClickHandler
    {
        const string ResBase = "Dress3D/";

        static readonly HashSet<string> SailorDressIds = new HashSet<string>
        {
            "teal_sailor", "navy_stripe", "sea_navy", "grape_school",
            "macaron_sky", "mint_latte", "tennis_dress", "sky_dot",
        };

        static readonly HashSet<string> LolitaBellIds = new HashSet<string>
        {
            "lilac_lace", "peach_dance", "rose_velvet", "ruby_heart",
            "wisteria_jewel", "lavender_star", "sakura_bloom", "camellia",
            "festival_hydrangea", "rose_wine", "sapphire_star",
        };

        static readonly HashSet<string> PinaforeOverallIds = new HashSet<string>
        {
            "apple_denim", "hawthorn_jumper", "matcha_pinafore", "mint_apron",
            "cream_cat", "cream_cloud", "cream_collar", "honey_bow",
        };

        static readonly HashSet<string> SleevelessIds = new HashSet<string>
        {
            "ivory_lace", "orange_slice", "strawberry", "berry_buns", "candy_berry",
            "candy_blueberry", "candy_grape", "mint_apron", "honey_bow",
            "coral_sun", "blueberry", "cream_cat", "cream_cloud", "cream_collar",
            "apple_denim", "hawthorn_jumper", "matcha_pinafore", "fruit_melon",
            "starfish_dress", "lemon_raincoat",
        };

        static readonly HashSet<string> TieredCakeIds = new HashSet<string>
        {
            "black_ribbon", "black_gold", "night_gown", "ivory_pearl", "lilac_lace",
            "peach_dance", "rose_velvet", "rose_wine", "ruby_heart", "sapphire_star",
            "wisteria_jewel", "glacier_gold", "lavender_star", "camel_cape", "snow_coat",
            "maple_coat", "pine_velvet", "camellia", "festival_hydrangea", "festival_lantern",
            "festival_matcha", "fruit_mango", "fruit_plum", "honey_amber",
            "macaron_lemon", "macaron_pistachio", "sea_coral", "sea_peach", "cherry_red", "mystery",
        };

        struct HairDyeSpec
        {
            public string headArch;   // "hair_apricot" (短发侧马尾) | "hair_milktea_long" (温柔长卷发)
            public float baseLuma;    // 原贴图头发中位 sRGB 明度（Gamma 空间精确对齐）
            public float weight;      // 0 = 100% 原始无损混元3D贴图, 1 = 启用像素级纯头发 Alpha 遮罩换色
            public Color dyeColor;    // 清透哑光手办主发色
            public Color shadowColor; // 温润发丝暗部色

            public HairDyeSpec(string arch, bool original, string hexMain = "#FFFFFF", string hexShadow = "#CCCCCC")
            {
                headArch = arch;
                baseLuma = arch == "hair_milktea_long" ? 0.700f : 0.820f;
                weight = original ? 0.0f : 1.0f;
                dyeColor = ParseHex(hexMain);
                shadowColor = ParseHex(hexShadow);
            }
        }

        static Color ParseHex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        // 全衣柜 30 款发型映射：严格保留原版高颜值混元 3D 双头模与五官瓷肌，通过像素级 Alpha 遮罩只染头发不染脸！
        static readonly Dictionary<string, HairDyeSpec> HairCatalog = new Dictionary<string, HairDyeSpec>
        {
            // === 短发侧马尾 + 饼干发卡（hair_apricot 原版高颜值头模，18 款）===
            { "hair_apricot",       new HairDyeSpec("hair_apricot",      true) },
            { "hair_milktea",       new HairDyeSpec("hair_apricot",      false, "#CCA27E", "#A27756") },
            { "hair_denim",         new HairDyeSpec("hair_apricot",      false, "#6E90B8", "#4C6B94") },
            { "hair_pink",          new HairDyeSpec("hair_apricot",      false, "#F49CB8", "#D46D90") },
            { "hair_wisteria",      new HairDyeSpec("hair_apricot",      false, "#C6ACE8", "#9B7EC9") },
            { "hair_caramel",       new HairDyeSpec("hair_apricot",      false, "#C8824C", "#985A2E") },
            { "hair_sea_bob",       new HairDyeSpec("hair_apricot",      false, "#5CA4D8", "#3B7CB4") },
            { "hair_coral_wings",   new HairDyeSpec("hair_apricot",      false, "#F08E7A", "#C96354") },
            { "hair_baguette",      new HairDyeSpec("hair_apricot",      false, "#E4A862", "#BA7B3C") },
            { "hair_berry",         new HairDyeSpec("hair_apricot",      false, "#B06B74", "#82444F") },
            { "hair_sakura",        new HairDyeSpec("hair_apricot",      false, "#F6B6C6", "#D688A0") },
            { "hair_ink",           new HairDyeSpec("hair_apricot",      false, "#44465A", "#2B2D3E") },
            { "hair_jewel",         new HairDyeSpec("hair_apricot",      false, "#A484CA", "#7A5BA4") },
            { "hair_peach_bun",     new HairDyeSpec("hair_apricot",      false, "#F5C6AE", "#D4987E") },
            { "hair_glacier",       new HairDyeSpec("hair_apricot",      false, "#A6D4EE", "#78AED2") },
            { "hair_maple_beret",   new HairDyeSpec("hair_apricot",      false, "#A66248", "#783F2C") },
            { "hair_tennis_pony",   new HairDyeSpec("hair_apricot",      false, "#F2D278", "#CFA44B") },
            { "hair_coral",         new HairDyeSpec("hair_apricot",      false, "#F2847C", "#CA5A56") },

            // === 温柔长卷发 + 粉色双蝴蝶结（hair_milktea_long 原版高颜值头模，12 款）===
            { "hair_milktea_long",  new HairDyeSpec("hair_milktea_long", true) },
            { "hair_ice_wave",      new HairDyeSpec("hair_milktea_long", false, "#84C6F2", "#589AD2") },
            { "hair_honey_cascade", new HairDyeSpec("hair_milktea_long", false, "#EEA452", "#C67730") },
            { "hair_grape_gloss",   new HairDyeSpec("hair_milktea_long", false, "#7E5CA8", "#583A84") },
            { "hair_lilac_streak",  new HairDyeSpec("hair_milktea_long", false, "#CBB0F0", "#9E7ED0") },
            { "hair_navy_curl",     new HairDyeSpec("hair_milktea_long", false, "#4B6494", "#314672") },
            { "hair_mint_hook",     new HairDyeSpec("hair_milktea_long", false, "#66BCC0", "#42949C") },
            { "hair_cream_twins",   new HairDyeSpec("hair_milktea_long", false, "#F4E2B8", "#D0B482") },
            { "hair_sakura_bow",    new HairDyeSpec("hair_milktea_long", false, "#F49AB6", "#D26B8D") },
            { "hair_tea_crown",     new HairDyeSpec("hair_milktea_long", false, "#78584A", "#52392E") },
            { "hair_cafe_tails",    new HairDyeSpec("hair_milktea_long", false, "#8E6550", "#644232") },
            { "hair_matcha",        new HairDyeSpec("hair_milktea_long", false, "#8EB46A", "#668A46") },
        };

        static int s_nextStudioSlot;

        int studioSlot;
        RawImage display;
        GameObject shadowGo;
        GameObject contactGo;
        bool directWorldMode;
        RenderTexture rt;
        RenderTexture maskRt;
        GameObject studioRoot;
        Camera rigCam;
        Camera maskCam;
        Transform turntabRoot;
        GameObject heroInstance;
        readonly Dictionary<string, Transform> boneMap = new Dictionary<string, Transform>();

        // 缓存初始姿态用于增量程序化动画（呼吸/转圈/角色空间骨骼微动作/弹簧跟动）
        readonly Dictionary<string, Quaternion> restLocalRot = new Dictionary<string, Quaternion>();
        readonly Dictionary<string, Vector3> restLocalPos = new Dictionary<string, Vector3>();
        readonly Dictionary<string, Quaternion> restHeroRot = new Dictionary<string, Quaternion>();

        Shader toonShader;
        Shader partMaskShader;
        Shader premulUiShader;
        Material faceMat;
        Material bodyMat;
        Material dressMat;
        Material hairMat;
        Material wingMat;
        Material uiMat;

        GameObject torsoInnerGo;
        GameObject upperArmsGo;
        GameObject activeDressGo;
        GameObject activeHairGo;
        GameObject activeWingGo;
        string loadedDressArchetype;
        string loadedHairArchetype;
        string loadedWingArchetype;
        int dressReqSerial;
        int hairReqSerial;
        int wingReqSerial;

        // 互动旋转与灵动待机状态机
        enum IdleFlourish { None = 0, HeadTilt = 1, CuteWave = 2, SkirtSway = 3, HappyBounce = 4 }

        float yawDeg;
        float yawVel;
        bool dragging;
        bool draggedMoved;
        float animClock;

        // 3 帧丝滑自动眨眼（睁眼 → 半闭 → 全闭 → 半闭 → 睁眼，偶发俏皮双眨眼）+ 互动表情
        float blinkTimer = 2.4f;
        float blinkElapsed = -1f;
        const float BlinkTotalDur = 0.165f;
        bool pendingDoubleBlink;
        float reactTimer;
        int reactFaceCell = -1; // -1=Default, 0=HalfBlink, 1=FullBlink, 2=Happy^^, 3=SparkleWink
        int activeFaceCell = -1;
        int tapCycle;

        // 自主可爱待机微动作（歪头 / 招手 Wink / 摆裙欣赏 / 开心小踮步）
        IdleFlourish curFlourish = IdleFlourish.None;
        float flourishTimer = 3.8f;
        float flourishElapsed;
        float flourishDuration = 2.1f;
        float flourishSign = 1f;
        int lastFlourishIdx;

        // 换装转圈与点击弹性跳动
        float twirlRemain;
        float twirlDuration = 0.68f;
        float hopPhase;
        float tapWaveRemain;

        // 确定性预览锁定（仅用于 Unity 自动化截图验收，正常游戏恒为 false）
        bool debugPoseLocked;

        // 二阶弹簧状态（裙摆/长发/翅膀）
        float skirtFlare;
        float skirtFlareVel;
        float hairLag;
        float hairLagVel;
        float hemTwist, hemVelocity, trailingTwist, trailingVelocity;
        Image contactImage;
        float contactOpacity;

        public bool IsReady => heroInstance != null && (directWorldMode || rt != null);
        public bool HasOffscreenRenderTexture => rt != null || maskRt != null;

        public static bool CanCreate()
        {
            return Resources.Load<GameObject>(ResBase + "Models/hero_chibi_rig") != null;
        }

        public static PaperDoll3DStage Attach(RectTransform parent, bool startDirectWorld = false)
        {
            // Mode B 直渲模式不创建 2D 阴影节点，0 冗余 UI 对象
            GameObject shadowGo = null;
            GameObject contactGo = null;
            if (!startDirectWorld)
            {
                var sTex = MakeSoftEllipseTexture(64);
                var shadowSprite = Sprite.Create(sTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);

                shadowGo = new GameObject("PaperDoll3DShadow", typeof(RectTransform), typeof(Image));
                shadowGo.transform.SetParent(parent, false);
                var sRect = (RectTransform)shadowGo.transform;
                sRect.anchorMin = new Vector2(0.5f, 0.132f);
                sRect.anchorMax = new Vector2(0.5f, 0.132f);
                sRect.pivot = new Vector2(0.5f, 0.5f);
                sRect.sizeDelta = new Vector2(246f, 46f);
                var sImg = shadowGo.GetComponent<Image>();
                sImg.raycastTarget = false;
                sImg.sprite = shadowSprite;
                sImg.color = new Color(0.30f, 0.15f, 0.19f, 0.36f);

                contactGo = new GameObject("PaperDoll3DContactShadow", typeof(RectTransform), typeof(Image));
                contactGo.transform.SetParent(parent, false);
                var cRect = (RectTransform)contactGo.transform;
                cRect.anchorMin = new Vector2(0.5f, 0.136f);
                cRect.anchorMax = new Vector2(0.5f, 0.136f);
                cRect.pivot = new Vector2(0.5f, 0.5f);
                cRect.sizeDelta = new Vector2(138f, 24f);
                var cImg = contactGo.GetComponent<Image>();
                cImg.raycastTarget = false;
                cImg.sprite = shadowSprite;
                cImg.color = new Color(0.22f, 0.10f, 0.14f, 0.50f);
            }

            var go = new GameObject("PaperDoll3D", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var stage = go.AddComponent<PaperDoll3DStage>();
            stage.display = go.GetComponent<RawImage>();
            stage.display.raycastTarget = true;
            stage.shadowGo = shadowGo;
            stage.contactGo = contactGo;
            stage.directWorldMode = startDirectWorld;
            stage.BuildStudio(startDirectWorld);
            return stage;
        }

        /// <summary>在全局唯一 HeroStageSingleton 模式下，将同一张 1024² RT 显示层与阴影无缝迁移到新界面宿主。</summary>
        public void ReparentDisplay(RectTransform newParent, Transform fallbackParent = null)
        {
            Transform target = newParent != null ? (Transform)newParent : fallbackParent;
            if (target == null) return;
            if (shadowGo != null) shadowGo.transform.SetParent(target, false);
            if (contactGo != null) contactGo.transform.SetParent(target, false);
            transform.SetParent(target, false);

            if (newParent != null)
            {
                var rect = (RectTransform)transform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                gameObject.SetActive(true);
                if (shadowGo != null) shadowGo.SetActive(!directWorldMode);
                if (contactGo != null) contactGo.SetActive(!directWorldMode);
            }
            else
            {
                if (shadowGo != null) shadowGo.SetActive(false);
                if (contactGo != null) contactGo.SetActive(false);
                // Mode B 直入 3D 世界时即使挂载到单例节点，也必须保持 active 才能在 Game 顶部小舞台持续呼吸、眨眼与欢呼！
                gameObject.SetActive(directWorldMode);
            }
        }

        /// <summary>控制离屏 3D 摄影棚开关（切到局内 3D 衣柜页时自动休眠省电）。</summary>
        public void SetStudioActive(bool active)
        {
            if (studioRoot != null)
                studioRoot.SetActive(active);
            if (rigCam != null)
                rigCam.enabled = active && !directWorldMode;
            if (maskCam != null)
                maskCam.enabled = active && !directWorldMode;
        }

        /// <summary>
        /// Phase 0.5 默认锁定 Mode B 零 RT 高性能直渲；仅当显式切换 Mode A 时按需延迟创建离屏 1024² RT！
        /// </summary>
        public void SetDirectWorldMode(bool directWorld, Transform worldAnchor, bool outline = true)
        {
            directWorldMode = directWorld;
            if (!directWorld)
                EnsureOffscreenRtAllocated();

            if (turntabRoot != null)
            {
                Transform targetParent = (directWorld && worldAnchor != null)
                    ? worldAnchor
                    : (studioRoot != null ? studioRoot.transform : null);
                if (targetParent != null && turntabRoot.parent != targetParent)
                {
                    turntabRoot.SetParent(targetParent, false);
                    turntabRoot.localPosition = Vector3.zero;
                    turntabRoot.localScale = Vector3.one;
                }
            }

            if (rigCam != null) rigCam.enabled = !directWorld;
            if (maskCam != null) maskCam.enabled = !directWorld;
            if (shadowGo != null) shadowGo.SetActive(!directWorld && gameObject.activeSelf);
            if (contactGo != null) contactGo.SetActive(!directWorld && gameObject.activeSelf);

            if (display != null)
            {
                // Mode B 下保留透明 raycastTarget，让手指 360° 拖动旋转人偶照常生效（且不绑 RT，0 显存！）
                display.color = directWorld ? new Color(1f, 1f, 1f, 0f) : Color.white;
            }

            // Scheme A：阳光蜜桃精品屋全面采用无黑描边盲盒手办软质 PVC 光影（零厚重漫画描边外壳）
            Color modeBOutline = new Color(0.38f, 0.22f, 0.24f, 1f);
            float clothOutline = 0.0f;
            float faceOutline = 0.0f;
            if (dressMat != null) { dressMat.SetFloat("_OutlineWidth", clothOutline); dressMat.SetColor("_OutlineColor", modeBOutline); }
            if (bodyMat != null)  { bodyMat.SetFloat("_OutlineWidth", clothOutline);  bodyMat.SetColor("_OutlineColor", modeBOutline); }
            if (wingMat != null)  { wingMat.SetFloat("_OutlineWidth", clothOutline);  wingMat.SetColor("_OutlineColor", modeBOutline); }
            if (faceMat != null)  { faceMat.SetFloat("_OutlineWidth", faceOutline);   faceMat.SetColor("_OutlineColor", modeBOutline); }
            if (hairMat != null)  { hairMat.SetFloat("_OutlineWidth", faceOutline);   hairMat.SetColor("_OutlineColor", modeBOutline); }
            blinkElapsed = -1f;
            if (blinkTimer < 1.5f) blinkTimer = 3.2f;
            if (reactTimer <= 0f) ApplyFaceCell(-1);
        }

        /// <summary>同步主相机俯仰角（Mode A 透视对齐 3D 精品屋圆台）。</summary>
        public void SyncCameraPitch(float pitchDeg)
        {
            if (rigCam == null) return;
            float p = Mathf.Clamp(pitchDeg, 3.5f, 11.5f);
            float rad = p * Mathf.Deg2Rad;
            const float dist = 4.15f;
            const float targetY = 0.713f;
            rigCam.transform.localPosition = new Vector3(0f, targetY + dist * Mathf.Sin(rad), -dist * Mathf.Cos(rad));
            rigCam.transform.localRotation = Quaternion.Euler(p, 0f, 0f);
        }

        void BuildStudio(bool startDirectWorld = false)
        {
            toonShader = Resources.Load<Shader>(ResBase + "Shaders/DressComicToon")
                ?? Shader.Find("DressSort/ComicToon3D")
                ?? Shader.Find("Standard");
            partMaskShader = Resources.Load<Shader>(ResBase + "Shaders/DressPartMask")
                ?? Shader.Find("DressSort/PartMask3D");
            premulUiShader = Resources.Load<Shader>(ResBase + "Shaders/DressPremulUI")
                ?? Shader.Find("DressSort/PremulUI");

            GameObject rigPrefab = Resources.Load<GameObject>(ResBase + "Models/hero_chibi_rig");
            if (rigPrefab == null)
            {
                Debug.LogWarning("[一裙又一裙] 未找到 3D 素体 Resources/Dress3D/Models/hero_chibi_rig，回退 2D 纸娃娃");
                return;
            }

            studioSlot = s_nextStudioSlot++;
            studioRoot = new GameObject("PaperDoll3DStudio_" + studioSlot);
            studioRoot.transform.position = new Vector3(520f + studioSlot * 30f, 520f, 0f);

            if (!startDirectWorld)
            {
                EnsureOffscreenRtAllocated();
            }
            else if (display != null)
            {
                display.texture = null;
                display.color = new Color(1f, 1f, 1f, 0f);
            }

            turntabRoot = new GameObject("Turntable").transform;
            turntabRoot.SetParent(studioRoot.transform, false);
            turntabRoot.localPosition = Vector3.zero;

            // 实例化唯一共享骨架素体（Mode B 直入 3D 世界 0 RT 显存；Mode A 按需走离屏 RT）
            heroInstance = Instantiate(rigPrefab, turntabRoot, false);
            heroInstance.name = "HeroRigInstance";
            heroInstance.transform.localPosition = Vector3.zero;
            // Blender -Y 正面经 FBX(-Z, Y) 导出后朝向 Unity +Z，转 180° 面向相机(-Z)
            heroInstance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            heroInstance.transform.localScale = Vector3.one;

            CacheSkeleton(heroInstance.transform);

            // 创建 5 套盲盒手办哑光 PVC 材质（强化立体层次与饱和度，降低 bodyMat faceSoft 让手臂双腿饱满立体！）
            faceMat = CreateToonMat("Mat_Face", ResBase + "Textures/face_atlas", 0.0f, 0.78f, 0.22f, 0.14f, 24f, 0.12f);
            faceMat.mainTextureScale = Vector2.one;
            faceMat.mainTextureOffset = Vector2.zero;

            bodyMat = CreateToonMat("Mat_Body", ResBase + "Textures/body_skin", 0.0f, 0.34f, 0.42f, 0.18f, 24f, 0.15f);
            dressMat = CreateToonMat("Mat_Dress", ResBase + "Textures/tpl_teal_sailor", 0.0f, 0.08f, 0.62f, 0.20f, 22f, 0.16f);
            dressMat.SetFloat("_SubPartMode", 1.0f);

            hairMat = CreateToonMat("Mat_Hair", ResBase + "Textures/hair_apricot", 0.0f, 0.72f, 0.22f, 0.22f, 26f, 0.16f);
            wingMat = CreateToonMat("Mat_Wing", ResBase + "Textures/wing_aqua", 0.0f, 0.36f, 1.00f, 0.26f, 16f, 0.22f);

            foreach (var smr in heroInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;
                EnsureOutlineTangentsRuntime(smr.sharedMesh);
                string n = smr.gameObject.name;
                if (n.Contains("Head"))
                    smr.sharedMaterial = faceMat;
                else if (n.Contains("TorsoInner"))
                {
                    smr.sharedMaterial = bodyMat;
                    torsoInnerGo = smr.gameObject;
                }
                else if (n.Contains("UpperArms"))
                {
                    smr.sharedMaterial = bodyMat;
                    upperArmsGo = smr.gameObject;
                }
                else
                    smr.sharedMaterial = bodyMat;
            }
        }

        /// <summary>按需延迟分配 Mode A 离屏 1024² RT 与双相机（默认 Mode B 永远不调用，节省 24 MB VRAM 与 2 次渲染！）。</summary>
        void EnsureOffscreenRtAllocated()
        {
            if (rt != null || studioRoot == null) return;
            int rtSize = 1024;
            rt = new RenderTexture(rtSize, rtSize, 24, RenderTextureFormat.ARGB32)
            {
                name = "DressPaperDoll3D_RT_" + studioSlot,
                antiAliasing = 4,
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                mipMapBias = -0.45f,
            };
            rt.Create();

            if (partMaskShader != null)
            {
                maskRt = new RenderTexture(rtSize, rtSize, 24, RenderTextureFormat.ARGB32)
                {
                    name = "DressPaperDoll3D_MaskRT_" + studioSlot,
                    antiAliasing = 1,
                    useMipMap = false,
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                maskRt.Create();
            }

            if (display != null)
            {
                display.texture = rt;
                display.uvRect = new Rect(0.10f, 0.0f, 0.80f, 1.0f);
                display.color = Color.white;
                if (premulUiShader != null)
                {
                    uiMat = new Material(premulUiShader) { name = "PaperDoll3D_PremulUI" };
                    uiMat.SetColor("_OutlineColor", new Color(0.35f, 0.19f, 0.21f, 1f));
                    uiMat.SetFloat("_OutlinePx", 2.45f);
                    uiMat.SetFloat("_OutlineTintMix", 0.50f);
                    uiMat.SetFloat("_StickerPx", 0.0f);
                    if (maskRt != null)
                    {
                        uiMat.SetTexture("_MaskTex", maskRt);
                        uiMat.SetFloat("_UsePartMask", 1.0f);
                        uiMat.SetColor("_InnerColor", new Color(0.35f, 0.18f, 0.20f, 1f));
                        uiMat.SetFloat("_InnerPx", 2.05f);
                        uiMat.SetFloat("_InnerStrength", 0.84f);
                        uiMat.SetFloat("_CreasePx", 1.55f);
                        uiMat.SetFloat("_CreaseStrength", 0.38f);
                    }
                    display.material = uiMat;
                }
            }

            var camGo = new GameObject("StudioCam");
            camGo.transform.SetParent(studioRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.04f, -4.15f);
            camGo.transform.localRotation = Quaternion.Euler(4.5f, 0f, 0f);
            rigCam = camGo.AddComponent<Camera>();
            rigCam.orthographic = false;
            rigCam.fieldOfView = 23.5f;
            rigCam.nearClipPlane = 0.2f;
            rigCam.farClipPlane = 20f;
            rigCam.clearFlags = CameraClearFlags.SolidColor;
            rigCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            rigCam.targetTexture = rt;
            rigCam.allowMSAA = true;
            rigCam.allowHDR = false;
            rigCam.depth = -40 - studioSlot * 2;

            if (partMaskShader != null && maskRt != null)
            {
                var mCamGo = new GameObject("StudioMaskCam");
                mCamGo.transform.SetParent(camGo.transform, false);
                mCamGo.transform.localPosition = Vector3.zero;
                mCamGo.transform.localRotation = Quaternion.identity;
                maskCam = mCamGo.AddComponent<Camera>();
                maskCam.orthographic = false;
                maskCam.fieldOfView = rigCam.fieldOfView;
                maskCam.nearClipPlane = rigCam.nearClipPlane;
                maskCam.farClipPlane = rigCam.farClipPlane;
                maskCam.clearFlags = CameraClearFlags.SolidColor;
                maskCam.backgroundColor = new Color(0f, 1f, 0.5f, 0f);
                maskCam.targetTexture = maskRt;
                maskCam.allowMSAA = false;
                maskCam.allowHDR = false;
                maskCam.depth = rigCam.depth - 1;
                maskCam.SetReplacementShader(partMaskShader, "");
            }

            // 补建 Mode A 2D 阴影（仅在显式从 Mode B 切回 Mode A 时）
            if (shadowGo == null && transform.parent is RectTransform pRt)
            {
                var sTex = MakeSoftEllipseTexture(64);
                var shadowSprite = Sprite.Create(sTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);

                shadowGo = new GameObject("PaperDoll3DShadow", typeof(RectTransform), typeof(Image));
                shadowGo.transform.SetParent(pRt, false);
                shadowGo.transform.SetSiblingIndex(0);
                var sRect = (RectTransform)shadowGo.transform;
                sRect.anchorMin = new Vector2(0.5f, 0.132f);
                sRect.anchorMax = new Vector2(0.5f, 0.132f);
                sRect.pivot = new Vector2(0.5f, 0.5f);
                sRect.sizeDelta = new Vector2(246f, 46f);
                var sImg = shadowGo.GetComponent<Image>();
                sImg.raycastTarget = false;
                sImg.sprite = shadowSprite;
                sImg.color = new Color(0.30f, 0.15f, 0.19f, 0.36f);

                contactGo = new GameObject("PaperDoll3DContactShadow", typeof(RectTransform), typeof(Image));
                contactGo.transform.SetParent(pRt, false);
                contactGo.transform.SetSiblingIndex(1);
                var cRect = (RectTransform)contactGo.transform;
                cRect.anchorMin = new Vector2(0.5f, 0.136f);
                cRect.anchorMax = new Vector2(0.5f, 0.136f);
                cRect.pivot = new Vector2(0.5f, 0.5f);
                cRect.sizeDelta = new Vector2(138f, 24f);
                var cImg = contactGo.GetComponent<Image>();
                cImg.raycastTarget = false;
                cImg.sprite = shadowSprite;
                cImg.color = new Color(0.22f, 0.10f, 0.14f, 0.50f);
            }
        }

        // The offscreen character camera cannot inherit lighting from the UI backdrop.
        public void SetRoomLight(bool daylight, Color sky, Color floor)
        {
            Vector4 key = daylight ? new Vector4(-.54f, .71f, -.58f, 0)
                                   : new Vector4(-.49f, .78f, -.47f, 0);
            void Set(Material mat, float amount, float sheen)
            {
                if (mat == null) return;
                mat.SetVector("_LightDir", key);
                mat.SetVector("_SurfaceWeights", new Vector4(mat == hairMat ? 1 : 0,
                    mat == faceMat || mat == bodyMat ? 1 : 0, mat == dressMat ? 1 : 0, mat == faceMat ? 1 : 0));
                mat.SetVector("_RoomFill", new Vector4(sky.r, sky.g, sky.b, amount));
                mat.SetVector("_FloorFill", new Vector4(floor.r, floor.g, floor.b, sheen));
            }
            Set(faceMat, .44f, 0);
            Set(bodyMat, .61f, 0);
            Set(hairMat, .88f, .18f);
            Set(dressMat, .93f, 1);
            Set(wingMat, 1, .65f);
        }

        Material CreateToonMat(string matName, string texResPath, float outlineW, float faceSoft, float partId,
                               float specStrength = 0.18f, float specPower = 18f, float rimStrength = 0.24f)
        {
            var mat = new Material(toonShader) { name = matName };
            Texture2D tex = Resources.Load<Texture2D>(texResPath);
            if (tex != null) mat.mainTexture = tex;
            mat.SetColor("_Color", Color.white);
            mat.SetColor("_TrimColor", new Color(1.0f, 0.992f, 0.978f, 1f));
            mat.SetColor("_AccentColor", new Color(0.98f, 0.68f, 0.76f, 1f));
            mat.SetFloat("_UseMaskTint", 0.0f);
            mat.SetFloat("_PartId", partId);
            mat.SetFloat("_SubPartMode", 0.0f);
            mat.SetColor("_OutlineColor", new Color(0.35f, 0.19f, 0.21f, 1f));
            mat.SetFloat("_OutlineWidth", outlineW);
            mat.SetFloat("_IsFace", faceSoft);
            mat.SetFloat("_RimStrength", rimStrength);
            // 开启盲盒黏土人哑光 PVC 手办光影 + 烘焙 3D 接触 AO + 秀台底面暖光反射！
            mat.SetFloat("_UseVertexAO", 1.0f);
            mat.SetFloat("_SoftWrap", 1.0f);
            mat.SetFloat("_SpecStrength", specStrength);
            mat.SetFloat("_SpecPower", specPower);
            mat.SetFloat("_BounceStrength", 0.45f);
            mat.SetVector("_LightDir", new Vector4(-0.46f, 0.66f, -0.59f, 0f));
            return mat;
        }

        static Texture2D MakeSoftEllipseTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    byte ba = (byte)Mathf.RoundToInt(a * 255f);
                    px[y * size + x] = new Color32(255, 255, 255, ba);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        void CacheSkeleton(Transform root)
        {
            boneMap.Clear();
            restLocalRot.Clear();
            restLocalPos.Clear();
            restHeroRot.Clear();
            Quaternion invHero = Quaternion.Inverse(root.rotation);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!boneMap.ContainsKey(t.name))
                {
                    boneMap[t.name] = t;
                    restLocalRot[t.name] = t.localRotation;
                    restLocalPos[t.name] = t.localPosition;
                    restHeroRot[t.name] = invHero * t.rotation;
                }
            }
        }

        /// <summary>热换装核心入口：与旧版 PaperDoll.Show 保持 100% 接口一致。</summary>
        public void Show(ItemDef dress, ItemDef wingItem, ItemDef hair)
        {
            if (!IsReady) return;
            EquipDress(dress);
            EquipHair(hair);
            EquipWings(wingItem);
        }

        /// <summary>
        /// 统一解析 100% 一致的连衣裙 3D 廓形母版、贴图与 3 区染色方案（供纸娃娃 LOD0 与 3D 棋盘挂裙 LOD1 共享！）。
        /// 自动支持 Phase 0 6 套廓形（含新增 lolita_bell / pinafore_overall）与 4 张程序纹，资产未落盘时优雅回退。
        /// </summary>
        public static void ResolveDressStyle(
            ItemDef dress,
            out string archetypeKey,
            out bool sleeveless,
            out string textureResPath,
            out bool useMaskTint,
            out Color fabricCol,
            out Color trimCol,
            out Color accentCol)
        {
            string id = dress != null && !string.IsNullOrEmpty(dress.id) ? dress.id : "teal_sailor";
            sleeveless = SleevelessIds.Contains(id);

            if (SailorDressIds.Contains(id))
                archetypeKey = "sailor_puff";
            else if (PinaforeOverallIds.Contains(id))
            {
                archetypeKey = "pinafore_overall";
                sleeveless = true; // 背带裙母版为无袖造型，保留素体光滑裸上臂 0 穿模
            }
            else if (sleeveless)
                archetypeKey = "sleeveless_a";
            else if (LolitaBellIds.Contains(id))
                archetypeKey = "lolita_bell";
            else if (TieredCakeIds.Contains(id))
                archetypeKey = "tiered_cake";
            else
                archetypeKey = "peterpan_puff";

            // 优先匹配专属手绘 1024px 母版贴图（草莓系共享 tpl_strawberry；新母版可配 tpl_p0_lolita / tpl_p0_pinafore）
            string bespokeKey = (id == "berry_buns" || id == "candy_berry") ? "strawberry" : id;
            string bespokePath = ResBase + "Textures/tpl_" + bespokeKey;
            if (Resources.Load<Texture2D>(bespokePath) != null)
            {
                textureResPath = bespokePath;
                useMaskTint = false;
                fabricCol = Color.white;
                trimCol = new Color(1.0f, 0.992f, 0.978f, 1f);
                accentCol = new Color(0.98f, 0.68f, 0.76f, 1f);
                return;
            }

            textureResPath = PatternBaseTexPath(WardrobeStyleCatalog.PatternKeyOf(id));
            useMaskTint = true;
            ComputeZoneTints(dress, out fabricCol, out trimCol, out accentCol);
        }

        /// <summary>花纹键 → Resources 中的 tpl_base_* 中性白底贴图路径（新纹未落盘时优雅回退至既有格纹/波点/纯色基底）。</summary>
        static string PatternBaseTexPath(string patternKey)
        {
            string baseTexName = "tpl_base_" + (string.IsNullOrEmpty(patternKey) ? "solid" : patternKey);
            string candidatePath = ResBase + "Textures/" + baseTexName;
            if (Resources.Load<Texture2D>(candidatePath) == null)
            {
                if (baseTexName == "tpl_base_plaid" || baseTexName == "tpl_base_stripe")
                    candidatePath = ResBase + "Textures/tpl_base_gingham";
                else if (baseTexName == "tpl_base_heart" || baseTexName == "tpl_base_lace")
                    candidatePath = ResBase + "Textures/tpl_base_polka";
                if (Resources.Load<Texture2D>(candidatePath) == null)
                    candidatePath = ResBase + "Textures/tpl_base_solid";
            }
            return candidatePath;
        }

        /// <summary>
        /// 3 区语义染色配色（Starter tpl_* 与 6 套 Wave-2 重建廓形共用，且与 Blender Sunlit Board25D/Icons 渲染公式严格一致）：
        /// R=主面料（取消旧版 10% 混白漂白，保持高饱和阳光糖果色） / G=暖象牙白领·蕾丝·绒边 / B=蝴蝶结·腰带。
        /// </summary>
        public static void ComputeZoneTints(ItemDef dress, out Color fabricCol, out Color trimCol, out Color accentCol)
        {
            Color acc = dress != null ? dress.accent : new Color(0.95f, 0.48f, 0.66f, 1f);
            float lum = acc.r * 0.299f + acc.g * 0.587f + acc.b * 0.114f;
            fabricCol = lum < 0.26f
                ? Color.Lerp(acc, new Color(0.20f, 0.18f, 0.28f, 1f), 0.10f)
                : acc;
            fabricCol.a = 1f;
            trimCol = new Color(1.0f, 0.992f, 0.976f, 1f);
            if (lum < 0.34f)
                accentCol = new Color(1.0f, 0.89f, 0.60f, 1f);
            else if (lum > 0.85f)
                accentCol = new Color(0.98f, 0.56f, 0.36f, 1f);
            else
                accentCol = Color.Lerp(acc, new Color(0.96f, 0.34f, 0.52f, 1f), 0.36f);
            accentCol.a = 1f;
        }

        void EquipDress(ItemDef dress)
        {
            int req = ++dressReqSerial;
            if (WardrobeStyleCatalog.TryGetArtCdnDressVisual(dress, out WardrobeStyleCatalog.DressVisual cdnVis))
            {
                bool appliedSync = false;
                ArtPackLoader.LoadDress3DAssets(cdnVis.silhouetteId, assets =>
                {
                    if (this == null || req != dressReqSerial || dressMat == null) return;
                    if (!assets.IsValid)
                    {
                        EquipStarterDress(dress);
                        return;
                    }
                    appliedSync = true;
                    ApplyArtCdnDressAssets(assets, cdnVis, dress);
                });
                // 若 WeChat 端正在异步下载新廓形包且当前尚无任何衣服，先穿基础同系廓形过渡，绝不出现裸模/白块！
                if (!appliedSync && activeDressGo == null)
                    EquipStarterDress(dress);
                return;
            }
            EquipStarterDress(dress);
        }

        /// <summary>
        /// 6 套 Wave-2 重建 Catmull-Clark 廓形（与 tpl_* 共享 6 槽 UV 图集 + R/G/B 三区语义顶点色）：
        /// 统一走 _UseMaskTint=1 三区染色（彻底弃用发丝拉伸染色），有花纹的款直接套 tpl_base_<pattern>，旗袍保留自带刺绣 albedo。
        /// </summary>
        void ApplyArtCdnDressAssets(ArtPackLoader.Dress3DAssets assets, WardrobeStyleCatalog.DressVisual vis, ItemDef dress)
        {
            string archetype = "cdn_" + vis.silhouetteId;
            if (loadedDressArchetype != archetype || activeDressGo == null)
            {
                if (activeDressGo != null) SafeDestroy(activeDressGo);
                activeDressGo = MountSkinnedPartFromPrefab(assets.modelPrefab, dressMat, "Pelvis");
                loadedDressArchetype = archetype;
            }

            if (torsoInnerGo != null)
                torsoInnerGo.SetActive(activeDressGo == null);
            if (upperArmsGo != null)
                upperArmsGo.SetActive(activeDressGo == null || vis.sleeveless);

            Texture2D tex = null;
            if (!string.IsNullOrEmpty(vis.patternHint) && vis.patternHint != "solid")
                tex = Resources.Load<Texture2D>(PatternBaseTexPath(vis.patternHint));
            if (tex == null)
                tex = assets.albedoTex;
            dressMat.mainTexture = tex != null ? tex : Texture2D.whiteTexture;

            ComputeZoneTints(dress, out Color fabricCol, out Color trimCol, out Color accentCol);
            dressMat.SetFloat("_HairRecolorWeight", 0.0f);
            dressMat.SetFloat("_UseMaskTint", 1.0f);
            dressMat.SetColor("_Color", fabricCol);
            dressMat.SetColor("_TrimColor", trimCol);
            dressMat.SetColor("_AccentColor", accentCol);
        }

        void EquipStarterDress(ItemDef dress)
        {
            ResolveDressStyle(dress, out string archetypeKey, out bool sleeveless,
                out string texPath, out bool useMaskTint, out Color fabricCol, out Color trimCol, out Color accentCol);

            string archetype = "tpl_" + archetypeKey;
            if (Resources.Load<GameObject>(ResBase + "Models/" + archetype) == null)
            {
                // 新母版未落盘前无缝回退至同廓形家族已有母版，0 空模风险
                if (archetypeKey == "lolita_bell") archetype = "tpl_tiered_cake";
                else if (archetypeKey == "pinafore_overall") { archetype = "tpl_sleeveless_a"; sleeveless = true; }
            }

            if (loadedDressArchetype != archetype || activeDressGo == null)
            {
                if (activeDressGo != null) SafeDestroy(activeDressGo);
                activeDressGo = MountSkinnedPart(ResBase + "Models/" + archetype, dressMat);
                loadedDressArchetype = archetype;
            }

            // 物理级 0 穿帮分区遮罩：穿裙隐藏躯干内衬；穿有袖母版自动隐藏素体上臂，无袖母版保留裸臂！
            if (torsoInnerGo != null)
                torsoInnerGo.SetActive(activeDressGo == null);
            if (upperArmsGo != null)
                upperArmsGo.SetActive(activeDressGo == null || sleeveless);

            Texture2D tex = Resources.Load<Texture2D>(texPath);
            dressMat.mainTexture = tex != null ? tex : Texture2D.whiteTexture;
            dressMat.SetFloat("_HairRecolorWeight", 0.0f);
            dressMat.SetFloat("_UseMaskTint", useMaskTint ? 1.0f : 0.0f);
            dressMat.SetColor("_Color", fabricCol);
            dressMat.SetColor("_TrimColor", trimCol);
            dressMat.SetColor("_AccentColor", accentCol);
        }

        void EquipHair(ItemDef hair)
        {
            int req = ++hairReqSerial;
            string id = hair != null && !string.IsNullOrEmpty(hair.id) ? hair.id : "hair_apricot";
            WardrobeStyleCatalog.TryGetHairDye(id, out WardrobeStyleCatalog.HairDyeVisual hv);

            if (hv.isArtCdn)
            {
                bool appliedSync = false;
                ArtPackLoader.LoadHeadAssets(hv.headModelId, assets =>
                {
                    if (this == null || req != hairReqSerial || hairMat == null) return;
                    if (!assets.IsValid)
                    {
                        EquipStarterHairFallback(hv);
                        return;
                    }
                    appliedSync = true;
                    ApplyLoadedHeadAssets(assets, hv);
                });
                // 若 WeChat 端正在异步下载头模且当前尚未挂头，先用基础头模+目标发色过渡，0 无头闪烁！
                if (!appliedSync && activeHairGo == null)
                    EquipStarterHairFallback(hv);
                return;
            }

            string archetype = hv.headModelId;
            if (loadedHairArchetype != archetype || activeHairGo == null)
            {
                if (activeHairGo != null) SafeDestroy(activeHairGo);
                activeHairGo = MountSkinnedPart(ResBase + "Models/" + archetype, hairMat);
                loadedHairArchetype = archetype;
            }

            Texture2D hTex = Resources.Load<Texture2D>(ResBase + "Textures/" + archetype);
            if (hTex != null) hairMat.mainTexture = hTex;
            Texture2D exprTex = Resources.Load<Texture2D>(ResBase + "Textures/expr_" + archetype);
            if (exprTex != null) hairMat.SetTexture("_FaceExprTex", exprTex);
            ApplyHairDyeParams(hv);
        }

        void ApplyLoadedHeadAssets(ArtPackLoader.HeadAssets assets, WardrobeStyleCatalog.HairDyeVisual hv)
        {
            string archetype = "cdn_" + hv.headModelId;
            if (loadedHairArchetype != archetype || activeHairGo == null)
            {
                if (activeHairGo != null) SafeDestroy(activeHairGo);
                activeHairGo = MountSkinnedPartFromPrefab(assets.modelPrefab, hairMat, "Head");
                loadedHairArchetype = archetype;
            }

            if (assets.albedoTex != null) hairMat.mainTexture = assets.albedoTex;
            if (assets.exprTex != null) hairMat.SetTexture("_FaceExprTex", assets.exprTex);
            ApplyHairDyeParams(hv);
        }

        void EquipStarterHairFallback(WardrobeStyleCatalog.HairDyeVisual hv)
        {
            const string fallbackArch = "hair_apricot";
            if (loadedHairArchetype != fallbackArch || activeHairGo == null)
            {
                if (activeHairGo != null) SafeDestroy(activeHairGo);
                activeHairGo = MountSkinnedPart(ResBase + "Models/" + fallbackArch, hairMat);
                loadedHairArchetype = fallbackArch;
            }
            Texture2D hTex = Resources.Load<Texture2D>(ResBase + "Textures/" + fallbackArch);
            if (hTex != null) hairMat.mainTexture = hTex;
            Texture2D exprTex = Resources.Load<Texture2D>(ResBase + "Textures/expr_" + fallbackArch);
            if (exprTex != null) hairMat.SetTexture("_FaceExprTex", exprTex);
            ApplyHairDyeParams(hv);
        }

        void ApplyHairDyeParams(WardrobeStyleCatalog.HairDyeVisual hv)
        {
            hairMat.SetColor("_Color", Color.white);
            hairMat.SetFloat("_UseMaskTint", 0.0f);
            hairMat.SetFloat("_SubPartMode", 0.0f);
            hairMat.SetFloat("_HairRecolorWeight", hv.useOriginalTex ? 0.0f : 1.0f);
            hairMat.SetFloat("_HairBaseLuma", hv.baseLuma);
            hairMat.SetColor("_HairDyeColor", hv.dyeMain);
            hairMat.SetColor("_HairShadowColor", hv.dyeShadow);
            ApplyFaceCell(activeFaceCell);
        }

        void EquipWings(ItemDef wingItem)
        {
            int req = ++wingReqSerial;
            if (wingItem == null)
            {
                if (activeWingGo != null) activeWingGo.SetActive(false);
                return;
            }

            string id = !string.IsNullOrEmpty(wingItem.id) ? wingItem.id : "wing_aqua";
            WardrobeStyleCatalog.TryGetWingVisual(id, out WardrobeStyleCatalog.WingVisual wv);

            if (wv.isArtCdn)
            {
                bool appliedSync = false;
                ArtPackLoader.LoadWingAssets(wv.wingModelId, assets =>
                {
                    if (this == null || req != wingReqSerial || wingMat == null) return;
                    if (!assets.IsValid)
                    {
                        EquipStarterWingFallback(wingItem);
                        return;
                    }
                    appliedSync = true;
                    ApplyLoadedWingAssets(assets, wv);
                });
                if (!appliedSync && activeWingGo == null)
                    EquipStarterWingFallback(wingItem);
                return;
            }

            string archetype = wv.wingModelId;
            if (loadedWingArchetype != archetype || activeWingGo == null)
            {
                if (activeWingGo != null) SafeDestroy(activeWingGo);
                activeWingGo = MountSkinnedPart(ResBase + "Models/" + archetype, wingMat);
                loadedWingArchetype = archetype;
            }
            if (activeWingGo != null) activeWingGo.SetActive(true);

            Texture2D wTex = Resources.Load<Texture2D>(ResBase + "Textures/" + archetype);
            if (wTex != null) wingMat.mainTexture = wTex;
            wingMat.SetColor("_Color", wv.useOriginalTex ? Color.white : wv.tintColor);
        }

        void ApplyLoadedWingAssets(ArtPackLoader.WingAssets assets, WardrobeStyleCatalog.WingVisual wv)
        {
            string archetype = "cdn_" + wv.wingModelId;
            if (loadedWingArchetype != archetype || activeWingGo == null)
            {
                if (activeWingGo != null) SafeDestroy(activeWingGo);
                activeWingGo = MountSkinnedPartFromPrefab(assets.modelPrefab, wingMat, "Chest");
                loadedWingArchetype = archetype;
            }
            if (activeWingGo != null) activeWingGo.SetActive(true);
            if (assets.albedoTex != null) wingMat.mainTexture = assets.albedoTex;
            wingMat.SetColor("_Color", wv.useOriginalTex ? Color.white : wv.tintColor);
        }

        void EquipStarterWingFallback(ItemDef wingItem)
        {
            string id = wingItem != null && !string.IsNullOrEmpty(wingItem.id) ? wingItem.id : "wing_aqua";
            bool isWarm = id.Contains("rose") || id.Contains("sakura") || id.Contains("plum")
                || id.Contains("sunflower") || id.Contains("cocoa") || id.Contains("pearl")
                || id.Contains("amber") || id.Contains("crimson") || id.Contains("peach") || id.Contains("honey");
            string archetype = isWarm ? "wing_rose" : "wing_aqua";
            if (loadedWingArchetype != archetype || activeWingGo == null)
            {
                if (activeWingGo != null) SafeDestroy(activeWingGo);
                activeWingGo = MountSkinnedPart(ResBase + "Models/" + archetype, wingMat);
                loadedWingArchetype = archetype;
            }
            if (activeWingGo != null) activeWingGo.SetActive(true);
            Texture2D wTex = Resources.Load<Texture2D>(ResBase + "Textures/" + archetype);
            if (wTex != null) wingMat.mainTexture = wTex;
            Color tint = (id == "wing_aqua" || id == "wing_rose")
                ? Color.white
                : Color.Lerp(Color.white, wingItem != null ? wingItem.accent : Color.white, 0.48f);
            wingMat.SetColor("_Color", tint);
        }

        /// <summary>
        /// 真·纸娃娃共享骨架挂载：提取源 FBX 的 SkinnedMeshRenderer，将所有骨骼数组重定向到 HeroRig 同一套骨骼上。
        /// </summary>
        GameObject MountSkinnedPart(string resPath, Material mat)
        {
            GameObject prefab = Resources.Load<GameObject>(resPath);
            return MountSkinnedPartFromPrefab(prefab, mat, "Pelvis");
        }

        GameObject MountSkinnedPartFromPrefab(GameObject prefab, Material mat, string fallbackBoneName)
        {
            if (prefab == null || heroInstance == null) return null;
            if (boneMap.Count == 0)
                CacheSkeleton(heroInstance.transform);

            GameObject temp = Instantiate(prefab);
            SkinnedMeshRenderer srcSmr = temp.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (srcSmr != null && srcSmr.sharedMesh != null)
            {
                EnsureOutlineTangentsRuntime(srcSmr.sharedMesh);

                var partGo = new GameObject(srcSmr.gameObject.name);
                partGo.transform.SetParent(heroInstance.transform, false);
                var dstSmr = partGo.AddComponent<SkinnedMeshRenderer>();
                dstSmr.sharedMesh = srcSmr.sharedMesh;
                dstSmr.sharedMaterial = mat;
                dstSmr.localBounds = srcSmr.localBounds;
                dstSmr.updateWhenOffscreen = true;

                Transform[] srcBones = srcSmr.bones;
                var remapped = new Transform[srcBones.Length];
                for (int i = 0; i < srcBones.Length; i++)
                {
                    string bn = srcBones[i] != null ? srcBones[i].name : null;
                    if (!string.IsNullOrEmpty(bn) && boneMap.TryGetValue(bn, out Transform targetBone))
                        remapped[i] = targetBone;
                    else if (!string.IsNullOrEmpty(fallbackBoneName) && boneMap.TryGetValue(fallbackBoneName, out Transform fb))
                        remapped[i] = fb;
                    else
                        remapped[i] = heroInstance.transform;
                }
                dstSmr.bones = remapped;
                if (srcSmr.rootBone != null && boneMap.TryGetValue(srcSmr.rootBone.name, out Transform rb))
                    dstSmr.rootBone = rb;
                else if (boneMap.TryGetValue("Pelvis", out Transform pelvis))
                    dstSmr.rootBone = pelvis;

                SafeDestroy(temp);
                return partGo;
            }

            // 兼容静态无骨骼挂件（如单件背饰/头冠），直接精准挂载到对应目标骨骼！
            MeshFilter srcMf = temp.GetComponentInChildren<MeshFilter>(true);
            if (srcMf == null || srcMf.sharedMesh == null)
            {
                SafeDestroy(temp);
                return null;
            }

            EnsureOutlineTangentsRuntime(srcMf.sharedMesh);
            Transform attachBone = (!string.IsNullOrEmpty(fallbackBoneName) && boneMap.TryGetValue(fallbackBoneName, out Transform b))
                ? b
                : heroInstance.transform;

            var staticGo = new GameObject(srcMf.gameObject.name, typeof(MeshFilter), typeof(MeshRenderer));
            staticGo.transform.SetParent(attachBone, false);
            staticGo.transform.localPosition = Vector3.zero;
            staticGo.transform.localRotation = Quaternion.identity;
            staticGo.transform.localScale = Vector3.one;
            staticGo.GetComponent<MeshFilter>().sharedMesh = srcMf.sharedMesh;
            var mr = staticGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            SafeDestroy(temp);
            return staticGo;
        }

        public string DebugSummary()
        {
            int smrCount = heroInstance != null ? heroInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length : 0;
            return $"smr={smrCount} bones={boneMap.Count} dress={(activeDressGo != null ? activeDressGo.name : "null")} "
                 + $"hair={(activeHairGo != null ? activeHairGo.name : "null")} wing={(activeWingGo != null && activeWingGo.activeSelf ? activeWingGo.name : "none")} "
                 + $"torsoHidden={(torsoInnerGo != null && !torsoInnerGo.activeSelf)} shader={(toonShader != null ? toonShader.name : "null")}";
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            // 先立即隐藏，消除 Play Mode 下 Destroy 延迟到帧末导致的新旧裙子同屏 1 帧重影
            if (obj is GameObject go) go.SetActive(false);
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        static void EnsureOutlineTangentsRuntime(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable) return;
            Vector4[] t = mesh.tangents;
            if (t != null && t.Length == mesh.vertexCount && t.Length > 0 && t[0].w > 0.5f)
                return;

            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            if (verts == null || norms == null || norms.Length != verts.Length) return;

            var accum = new Dictionary<Vector3Int, Vector3>(verts.Length);
            const float Q = 2000f;
            for (int i = 0; i < verts.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(verts[i].x * Q), Mathf.RoundToInt(verts[i].y * Q), Mathf.RoundToInt(verts[i].z * Q));
                accum[k] = accum.TryGetValue(k, out Vector3 s) ? s + norms[i] : norms[i];
            }
            var tangents = new Vector4[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(verts[i].x * Q), Mathf.RoundToInt(verts[i].y * Q), Mathf.RoundToInt(verts[i].z * Q));
                Vector3 sn = accum[k];
                sn = sn.sqrMagnitude > 1e-6f ? sn.normalized : norms[i];
                tangents[i] = new Vector4(sn.x, sn.y, sn.z, 1f);
            }
            mesh.tangents = tangents;
        }

        // x: turntable yaw, y: head tilt weight, z: arm lift. Blend from the
        // current sample when swatches change faster than the pose can finish.
        Vector3 fitting, fittingStart, fittingPeak;
        float fittingTime, fittingDuration;

        public void PlayFitting(ItemSlot slot)
        {
            debugPoseLocked = false;
            bool hair = slot == ItemSlot.Hair;
            bool wings = slot == ItemSlot.Wings;
            fittingStart = fitting;
            fittingPeak = hair ? new Vector3(-9, .78f, 0) :
                wings ? new Vector3(52, .12f, 16) : new Vector3(-24, .2f, 9);
            fittingTime = 0;
            fittingDuration = hair ? .58f : wings ? .88f : .74f;
            flourishTimer = 4f;
            TriggerReaction(hair ? 3 : 2, hair ? .32f : .41f);
            if (slot == ItemSlot.Dress) skirtFlareVel = Mathf.Max(skirtFlareVel, 84f);
        }

        float StepFitting(float dt)
        {
            if (fittingDuration <= 0) return 0;
            float before = fitting.x;
            fittingTime += dt;
            float t = Mathf.Clamp01(fittingTime / fittingDuration);
            if (dragging || twirlRemain > 0)
                fitting = Vector3.MoveTowards(fitting, Vector3.zero, dt * 360);
            else if (t < .4f)
                fitting = Vector3.Lerp(fittingStart, fittingPeak, Mathf.SmoothStep(0, 1, t / .4f));
            else
                fitting = fittingPeak * (1 - Ease.OutBack(Mathf.Clamp01((t - .4f) / .6f), .95f));
            if (t >= 1 || ((dragging || twirlRemain > 0) && fitting == Vector3.zero))
            {
                fitting = Vector3.zero;
                fittingDuration = 0;
            }
            return (fitting.x - before) / Mathf.Max(.001f, dt);
        }

        /// <summary>换装仪式感：360° 轻盈转圈 + 开心弯弯笑眼 + 裙摆飞扬！</summary>
        public void PlayTwirlAndSmile()
        {
            debugPoseLocked = false;
            curFlourish = IdleFlourish.None;
            twirlRemain = twirlDuration;
            hopPhase = 1f;
            TriggerReaction(2, 1.35f); // Happy ^ ^
            skirtFlareVel += 130f;
            hairLagVel += 105f;
        }

        public void SetYaw(float degrees)
        {
            yawDeg = degrees;
            yawVel = 0f;
            if (turntabRoot != null)
                turntabRoot.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
        }

        /// <summary>确定性测试入口：直接定格任意姿态 + 表情 + 朝向，便于全量截图质检。</summary>
        public void DebugSetPoseAndExpression(int exprCell, int flourishId, float flourishProgress, float clockSec, float yaw)
        {
            debugPoseLocked = true;
            animClock = clockSec;
            yawDeg = yaw;
            yawVel = 0f;
            twirlRemain = 0f;
            hopPhase = 0f;
            tapWaveRemain = 0f;
            curFlourish = (IdleFlourish)Mathf.Clamp(flourishId, 0, 4);
            flourishDuration = 2.2f;
            flourishElapsed = Mathf.Clamp01(flourishProgress) * flourishDuration;
            flourishSign = 1f;
            skirtFlare = flourishId == (int)IdleFlourish.SkirtSway ? 7.5f : 1.5f;
            hairLag = flourishId == (int)IdleFlourish.SkirtSway ? 8.0f : 0f;
            ApplyFaceCell(exprCell);
            EvaluatePose(0.016f, 0f);
            RenderNow();
        }

        public void DebugUnlockPose()
        {
            debugPoseLocked = false;
            ApplyFaceCell(-1);
        }

        public void RenderNow()
        {
            if (!Application.isPlaying && !debugPoseLocked && IsReady)
                EvaluatePose(0.016f, 0f);
            if (heroInstance != null)
            {
                foreach (var smr in heroInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.forceMatrixRecalculationPerRender = true;
            }
            if (directWorldMode) return;
            if (studioRoot == null || !studioRoot.activeSelf) return;
            if (maskCam != null && maskRt != null)
                maskCam.Render();
            if (rigCam != null && rt != null)
                rigCam.Render();
        }

        void TriggerReaction(int cell, float duration)
        {
            reactFaceCell = cell;
            reactTimer = duration;
            blinkElapsed = -1f;
            ApplyFaceCell(cell);
        }

        void ApplyFaceCell(int cell)
        {
            activeFaceCell = cell;
            if (hairMat != null)
            {
                if (cell < 0)
                {
                    hairMat.SetFloat("_FaceExprWeight", 0.0f);
                }
                else
                {
                    // 2x2 表情贴图集 UV 布局（0=HalfBlink TL, 1=FullBlink TR, 2=Happy^^ BL, 3=SparkleWink BR）
                    Vector4 st;
                    switch (cell)
                    {
                        case 0: st = new Vector4(0.5f, 0.5f, 0.0f, 0.5f); break;
                        case 1: st = new Vector4(0.5f, 0.5f, 0.5f, 0.5f); break;
                        case 2: st = new Vector4(0.5f, 0.5f, 0.0f, 0.0f); break;
                        case 3: st = new Vector4(0.5f, 0.5f, 0.5f, 0.0f); break;
                        default: st = new Vector4(0.5f, 0.5f, 0.0f, 0.5f); break;
                    }
                    hairMat.SetVector("_FaceExprST", st);
                    hairMat.SetFloat("_FaceExprWeight", 1.0f);
                }
            }
        }

        static float SmoothEnvelope(float u, float rampIn = 0.22f, float rampOut = 0.28f)
        {
            if (u <= 0f || u >= 1f) return 0f;
            float a = u < rampIn ? u / rampIn : (u > 1f - rampOut ? (1f - u) / rampOut : 1f);
            a = Mathf.Clamp01(a);
            return a * a * (3f - 2f * a);
        }

        void Update()
        {
            if (!IsReady || debugPoseLocked) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            animClock += dt;

            // 1. 旋转台（换装转圈 + 手指 360° 惯性拖动）
            float frameSpinSpeed = 0f;
            if (twirlRemain > 0f)
            {
                float prevT = 1f - twirlRemain / twirlDuration;
                twirlRemain = Mathf.Max(0f, twirlRemain - dt);
                float nextT = 1f - twirlRemain / twirlDuration;
                float easePrev = 1f - Mathf.Pow(1f - prevT, 3f);
                float easeNext = 1f - Mathf.Pow(1f - nextT, 3f);
                float deltaDeg = (easeNext - easePrev) * 360f;
                yawDeg += deltaDeg;
                frameSpinSpeed = deltaDeg / Mathf.Max(dt, 0.001f);
            }
            else if (!dragging)
            {
                yawDeg += yawVel * dt;
                frameSpinSpeed = yawVel;
                yawVel = Mathf.Lerp(yawVel, 0f, dt * 6.5f);
            }
            else
            {
                frameSpinSpeed = yawVel;
            }

            frameSpinSpeed += StepFitting(dt);
            if (hopPhase > 0f)
                hopPhase = Mathf.Max(0f, hopPhase - dt * 2.45f);
            if (tapWaveRemain > 0f)
                tapWaveRemain = Mathf.Max(0f, tapWaveRemain - dt);

            // 2. 自主可爱待机微动作调度（每 4.5~8.0 秒自然触发一次，平滑淡入淡出）
            if (dragging || twirlRemain > 0.01f)
            {
                curFlourish = IdleFlourish.None;
            }
            else if (curFlourish != IdleFlourish.None)
            {
                flourishElapsed += dt;
                if (flourishElapsed >= flourishDuration)
                {
                    curFlourish = IdleFlourish.None;
                    flourishTimer = Random.Range(4.4f, 7.8f);
                }
            }
            else
            {
                flourishTimer -= dt;
                if (flourishTimer <= 0f)
                {
                    // 轮换不重复：歪头卖萌 / 招手 Wink / 摆裙欣赏 / 轻快小踮步
                    int next = (lastFlourishIdx + Random.Range(1, 4)) % 4;
                    lastFlourishIdx = next;
                    curFlourish = (IdleFlourish)(next + 1);
                    flourishElapsed = 0f;
                    flourishSign = Random.value < 0.5f ? 1f : -1f;
                    switch (curFlourish)
                    {
                        case IdleFlourish.HeadTilt:
                            flourishDuration = 2.35f;
                            break;
                        case IdleFlourish.CuteWave:
                            flourishDuration = 2.25f;
                            TriggerReaction(3, 1.45f); // 招手同步俏皮 Wink！
                            break;
                        case IdleFlourish.SkirtSway:
                            flourishDuration = 2.55f;
                            TriggerReaction(2, 1.55f); // 摆裙同步弯弯笑眼！
                            skirtFlareVel += 38f;
                            break;
                        case IdleFlourish.HappyBounce:
                            flourishDuration = 1.50f;
                            TriggerReaction(2, 1.15f);
                            skirtFlareVel += 45f;
                            break;
                    }
                }
            }

            EvaluatePose(dt, frameSpinSpeed);

            // 3. 丝滑 3 帧自然眨眼（睁 → 半闭 → 全闭 → 半闭 → 睁，25% 几率偶发可爱双眨眼）+ 互动表情
            if (reactTimer > 0f)
            {
                reactTimer -= dt;
                if (reactTimer <= 0f)
                    ApplyFaceCell(-1);
                else if (reactTimer < 0.042f && reactFaceCell >= 2)
                    ApplyFaceCell(0); // 表情回落前轻过半闭帧，眼神丝滑自然！
            }
            else if (blinkElapsed >= 0f)
            {
                blinkElapsed += dt;
                if (blinkElapsed < 0.038f)
                    ApplyFaceCell(0);      // 下降半闭
                else if (blinkElapsed < 0.118f)
                    ApplyFaceCell(1);      // 温柔全闭
                else if (blinkElapsed < BlinkTotalDur)
                    ApplyFaceCell(0);      // 抬起半闭
                else
                {
                    blinkElapsed = -1f;
                    ApplyFaceCell(-1);
                    if (pendingDoubleBlink)
                    {
                        pendingDoubleBlink = false;
                        blinkTimer = 0.13f;
                    }
                    else
                    {
                        blinkTimer = Random.Range(2.6f, 4.7f);
                    }
                }
            }
            else
            {
                blinkTimer -= dt;
                if (blinkTimer <= 0f)
                {
                    blinkElapsed = 0f;
                    pendingDoubleBlink = Random.value < 0.24f;
                    ApplyFaceCell(0);
                }
            }
        }

        void EvaluatePose(float dt, float frameSpinSpeed)
        {
            if (boneMap.Count == 0 && heroInstance != null)
                CacheSkeleton(heroInstance.transform);
            float hopY = hopPhase > 0f ? Mathf.Sin(hopPhase * Mathf.PI) * 0.085f : 0f;

            // 计算当前待机小动作的平滑包络 [0..1]
            float fProg = (curFlourish != IdleFlourish.None && flourishDuration > 0.01f)
                ? Mathf.Clamp01(flourishElapsed / flourishDuration) : 0f;
            float fEnv = SmoothEnvelope(fProg, 0.22f, 0.26f);

            float tiltEnv = Mathf.Max(fitting.y, curFlourish == IdleFlourish.HeadTilt ? fEnv : 0f);
            float waveEnv = curFlourish == IdleFlourish.CuteWave ? fEnv : 0f;
            float swayEnv = curFlourish == IdleFlourish.SkirtSway ? fEnv : 0f;
            float bounceEnv = curFlourish == IdleFlourish.HappyBounce ? fEnv : 0f;

            // 开心小踮步自带双轻弹跳跃
            float bounceHop = bounceEnv > 0.001f
                ? Mathf.Abs(Mathf.Sin(fProg * Mathf.PI * 2f)) * 0.042f * bounceEnv
                : 0f;
            float totalHop = hopY + bounceHop;
            if (contactGo != null && !directWorldMode)
            {
                if (contactImage == null)
                {
                    contactImage = contactGo.GetComponent<Image>();
                    contactOpacity = contactImage.color.a;
                }
                float lift = Mathf.Clamp01(totalHop / .085f);
                Color ink = contactImage.color;
                ink.a = contactOpacity * (1 - .78f * lift);
                contactImage.color = ink;
                contactImage.rectTransform.localScale = new Vector3(1.15f + lift * .38f, 1 + lift * .3f, 1);
            }

            // 轻柔多频有机呼吸 + 重心微移（打破单一正弦机械感）
            float breathe = Mathf.Sin(animClock * 1.95f) + 0.18f * Mathf.Sin(animClock * 3.90f + 0.4f);
            float sway = Mathf.Sin(animClock * 0.92f) + 0.22f * Mathf.Sin(animClock * 0.43f + 1.1f);
            float headLagSway = Mathf.Sin(animClock * 0.92f - 0.36f) + 0.22f * Mathf.Sin(animClock * 0.43f + 0.78f);
            float headNod = Mathf.Sin(animClock * 1.95f - 0.45f);

            // 摆裙欣赏左右优雅转体
            float dressSwayYaw = swayEnv * Mathf.Sin(fProg * Mathf.PI * 2f) * 15.5f * flourishSign;
            float dressSwayRoll = swayEnv * Mathf.Sin(fProg * Mathf.PI * 2f) * 3.2f * flourishSign;

            // 旋转台高度与水平轻摆（鞋底稳定接地不悬空）
            turntabRoot.localPosition = new Vector3(sway * 0.004f, totalHop, 0f);
            turntabRoot.localRotation = Quaternion.Euler(0f, yawDeg + fitting.x + dressSwayYaw * 0.35f, 0f);

            // 1. 骨盆 / 腰腹 / 胸腔：轻柔重心微倾 + 自然胸廓呼吸
            ApplyCharBoneOffset("Pelvis",
                pitchX: breathe * 0.6f,
                yawY: sway * 1.6f + dressSwayYaw * 0.42f,
                rollZ: sway * 1.3f + dressSwayRoll * 0.45f);

            ApplyCharBoneOffset("Spine",
                pitchX: breathe * 1.35f - totalHop * 30f,
                yawY: sway * 1.2f + dressSwayYaw * 0.35f,
                rollZ: -sway * 1.55f - dressSwayRoll * 0.25f);

            ApplyCharBoneOffset("Chest",
                pitchX: breathe * 1.25f + tiltEnv * 2.2f,
                yawY: -sway * 0.8f + dressSwayYaw * 0.25f + waveEnv * 4.5f,
                rollZ: -sway * 0.9f + tiltEnv * 2.4f * flourishSign - waveEnv * 3.2f);

            // 2. 脖颈 + 头部：带 0.36s 延迟跟随（Disney 重叠动作原理）+ 好奇小歪头
            ApplyCharBoneOffset("Neck",
                pitchX: headNod * 0.9f + tiltEnv * 1.8f,
                yawY: headLagSway * 1.6f - dressSwayYaw * 0.25f,
                rollZ: headLagSway * 1.1f + tiltEnv * 3.2f * flourishSign + waveEnv * 2.6f);

            ApplyCharBoneOffset("Head",
                pitchX: headNod * 1.9f + tiltEnv * 3.5f - totalHop * 25f - waveEnv * 2.0f,
                yawY: headLagSway * 3.8f - dressSwayYaw * 0.45f + tiltEnv * 5.0f * flourishSign - waveEnv * 4.5f,
                rollZ: headLagSway * 2.2f + tiltEnv * 9.5f * flourishSign + waveEnv * 5.8f);

            // 3. 双肩 & 双臂 & 小臂 & 手掌：
            //    告别僵硬对称 A-Pose！改为柔和微垂前收 + 手肘自然微曲 + 轻微不对称 + 招手俏皮互动，
            //    且严格避开蓬蓬裙摆，保证有袖/无袖裙全部 0% 穿模！
            float cheerLift = fitting.z + totalHop * 140f + (twirlRemain > 0f ? Mathf.Sin((twirlRemain / twirlDuration) * Mathf.PI) * 14f : 0f);
            float tapCheer = tapWaveRemain > 0f ? Mathf.Sin(Mathf.Clamp01(tapWaveRemain / 0.55f) * Mathf.PI) : 0f;
            float armBreathL = Mathf.Sin(animClock * 1.95f - 0.25f);
            float armBreathR = Mathf.Sin(animClock * 1.95f - 0.65f);

            ApplyCharBoneOffset("Shoulder.L",
                pitchX: 0f,
                yawY: 1.5f,
                rollZ: -1.6f - armBreathL * 1.2f - cheerLift * 0.16f);
            ApplyCharBoneOffset("Shoulder.R",
                pitchX: 0f,
                yawY: -1.5f,
                rollZ: 1.6f + armBreathR * 1.2f + cheerLift * 0.16f + waveEnv * 4.5f);

            // 左臂（角色左手 = 画面右侧）：柔和微垂(-7°) + 微前收(+9°) + 肘部自然微曲
            float uaL_roll = 6.5f - armBreathL * 2.2f - cheerLift - tapCheer * 14f - swayEnv * 6f;
            float uaL_yaw  = 9.5f + sway * 2.0f + dressSwayYaw * 0.25f;
            ApplyCharBoneOffset("UpperArm.L",
                pitchX: 1.5f + armBreathL * 1.2f,
                yawY: uaL_yaw,
                rollZ: uaL_roll);

            ApplyCharBoneOffset("LowerArm.L",
                pitchX: -4.5f - armBreathL * 1.5f,
                yawY: 14.5f + armBreathL * 2.4f + tapCheer * 8f,
                rollZ: -9.5f - armBreathL * 1.8f - cheerLift * 0.35f);

            ApplyCharBoneOffset("Hand.L",
                pitchX: -3.0f,
                yawY: 5.0f + Mathf.Sin(animClock * 1.95f - 0.9f) * 3.5f,
                rollZ: 5.5f + armBreathL * 2.8f);

            // 右臂（角色右手 = 画面左侧）：略带可爱不对称 + 招手微动作时轻抬并微前探（自然避开长发发梢！）
            float waveOsc = waveEnv > 0.001f ? Mathf.Sin(fProg * Mathf.PI * 5.0f) * waveEnv : 0f;
            float uaR_roll = -5.5f + armBreathR * 2.2f + cheerLift + tapCheer * 18f + waveEnv * 26.0f + swayEnv * 6f;
            float uaR_yaw  = -8.0f + sway * 2.0f - waveEnv * 21.0f + dressSwayYaw * 0.25f;
            ApplyCharBoneOffset("UpperArm.R",
                pitchX: 1.2f + armBreathR * 1.2f - waveEnv * 6.0f,
                yawY: uaR_yaw,
                rollZ: uaR_roll);

            ApplyCharBoneOffset("LowerArm.R",
                pitchX: -4.0f - armBreathR * 1.5f - waveEnv * 9.0f,
                yawY: -12.5f - armBreathR * 2.4f - waveEnv * 18.0f,
                rollZ: 8.5f + armBreathR * 1.8f + cheerLift * 0.35f + waveEnv * 38.0f + waveOsc * 9.0f);

            ApplyCharBoneOffset("Hand.R",
                pitchX: -2.5f,
                yawY: -4.5f - Mathf.Sin(animClock * 1.95f - 1.1f) * 3.5f,
                rollZ: -5.0f - armBreathR * 2.8f + waveOsc * 16.0f);

            // 4. 4 骨裙摆 & 2 骨长发二阶弹簧物理跟动（旋转、摆裙、轻跳都有丝滑飘动！）
            float effectiveSpin = frameSpinSpeed + dressSwayYaw * 4.5f;
            float targetFlare = Mathf.Clamp(Mathf.Abs(effectiveSpin) * 0.032f + totalHop * 110f + swayEnv * 4.5f, 0f, 24f);
            float targetLag = Mathf.Clamp(-effectiveSpin * .045f + sway * 2.5f, -24f, 24f);
            float twistTarget = Mathf.Clamp(-effectiveSpin * .055f, -13f, 13f);
            // Short substeps keep damping consistent during slow frames. The rear panels
            // follow the leading edge, so a reversal passes through the hem as a wave.
            int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 90));
            float h = dt / steps;
            for (int n = 0; n < steps; n++)
            {
                Spring(ref skirtFlare, ref skirtFlareVel, targetFlare, 75, 11, h);
                skirtFlare = Mathf.Clamp(skirtFlare, -2, 25);
                Spring(ref hairLag, ref hairLagVel, targetLag, 48, 8, h);
                hairLag = Mathf.Clamp(hairLag, -28, 28);
                Spring(ref hemTwist, ref hemVelocity, twistTarget, 152, 15, h);
                Spring(ref trailingTwist, ref trailingVelocity, hemTwist, 112, 14, h);
            }

            float waveS = Mathf.Sin(animClock * 2.35f) * 1.25f;
            float bias = (hemTwist - trailingTwist) * .45f + sway * .76f;
            float spread = skirtFlare + waveS;
            ApplyBoneOffset("Skirt.F", Quaternion.Euler(-spread, hemTwist, bias));
            ApplyBoneOffset("Skirt.B", Quaternion.Euler(skirtFlare - .45f * waveS, trailingTwist, -bias));
            ApplyBoneOffset("Skirt.L", Quaternion.Euler(bias, hemTwist * .72f, -skirtFlare - bias - .5f * waveS));
            ApplyBoneOffset("Skirt.R", Quaternion.Euler(-bias, trailingTwist * .72f, skirtFlare - bias + .5f * waveS));

            ApplyBoneOffset("HairBack.1", Quaternion.Euler(skirtFlare * 0.65f + 2f, hairLag * 0.72f, 0f));
            ApplyBoneOffset("HairBack.2", Quaternion.Euler(skirtFlare * 0.95f + waveS, hairLag * 1.12f, 0f));

            // 5. 蝴蝶翅膀轻柔双谐波自然扇动（呼吸、招手、小跳时欢快加速！）
            float wingAmp = 8.5f + bounceEnv * 6.0f + waveEnv * 3.5f + tapCheer * 7.0f;
            float wingFlap = Mathf.Sin(animClock * 3.1f) * wingAmp + Mathf.Sin(animClock * 6.2f) * 1.6f + totalHop * 155f;
            ApplyBoneOffset("Wing.L", Quaternion.Euler(0f,  wingFlap, 0f));
            ApplyBoneOffset("Wing.R", Quaternion.Euler(0f, -wingFlap, 0f));
        }

        static void Spring(ref float angle, ref float speed, float target, float stiffness, float damping, float dt)
        {
            speed += ((target - angle) * stiffness - speed * damping) * dt;
            angle += speed * dt;
        }

        void ApplyCharBoneOffset(string boneName, float pitchX, float yawY, float rollZ)
        {
            if (!boneMap.TryGetValue(boneName, out Transform t)) return;
            if (!restLocalRot.TryGetValue(boneName, out Quaternion rest)) return;
            if (!restHeroRot.TryGetValue(boneName, out Quaternion rHero)) return;
            Quaternion qHero = Quaternion.Euler(pitchX, yawY, rollZ);
            Quaternion qLocal = Quaternion.Inverse(rHero) * qHero * rHero;
            t.localRotation = rest * qLocal;
        }

        void ApplyBoneOffset(string boneName, Quaternion delta)
        {
            if (boneMap.TryGetValue(boneName, out Transform t) && restLocalRot.TryGetValue(boneName, out Quaternion rest))
                t.localRotation = rest * delta;
        }

        // -------------------- 玩家触摸交互：360° 拖动旋转 + 点击卖萌 --------------------

        public void OnPointerDown(PointerEventData eventData)
        {
            debugPoseLocked = false;
            dragging = true;
            draggedMoved = false;
            yawVel = 0f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            float dx = eventData.delta.x;
            if (Mathf.Abs(dx) > 1.5f) draggedMoved = true;
            float deg = -dx * 0.48f;
            yawDeg += deg;
            yawVel = deg / Mathf.Max(Time.deltaTime, 0.016f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            dragging = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (draggedMoved) return;
            debugPoseLocked = false;
            Sfx.Play(SfxId.Tap);
            hopPhase = 0.88f;
            tapWaveRemain = 0.55f;
            // 交替展示开心弯弯笑眼 ^ ^ 与俏皮闪亮 Wink ✦_⌒
            int expr = (tapCycle++ % 2 == 0) ? 2 : 3;
            TriggerReaction(expr, 1.15f);
            skirtFlareVel += 72f;
            hairLagVel += 42f;
        }

        void OnEnable()
        {
            if (studioRoot != null) studioRoot.SetActive(true);
            if (rigCam != null) rigCam.enabled = !directWorldMode;
            if (maskCam != null) maskCam.enabled = !directWorldMode;
        }

        void OnDisable()
        {
            fitting = Vector3.zero;
            fittingDuration = 0;
            hemTwist = hemVelocity = trailingTwist = trailingVelocity = 0;
            if (!directWorldMode && studioRoot != null)
                studioRoot.SetActive(false);
        }

        void OnDestroy()
        {
            if (shadowGo != null) SafeDestroy(shadowGo);
            if (contactGo != null) SafeDestroy(contactGo);
            if (rigCam != null) rigCam.targetTexture = null;
            if (maskCam != null) maskCam.targetTexture = null;
            if (turntabRoot != null && studioRoot != null && turntabRoot.parent != studioRoot.transform)
                SafeDestroy(turntabRoot.gameObject);
            if (studioRoot != null) SafeDestroy(studioRoot);
            if (rt != null)
            {
                rt.Release();
                SafeDestroy(rt);
            }
            if (maskRt != null)
            {
                maskRt.Release();
                SafeDestroy(maskRt);
            }
            if (faceMat != null) SafeDestroy(faceMat);
            if (bodyMat != null) SafeDestroy(bodyMat);
            if (dressMat != null) SafeDestroy(dressMat);
            if (hairMat != null) SafeDestroy(hairMat);
            if (wingMat != null) SafeDestroy(wingMat);
            if (uiMat != null) SafeDestroy(uiMat);
        }
    }
}
