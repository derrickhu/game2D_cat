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
            "macaron_sky", "mint_latte", "tennis_dress",
        };

        static readonly HashSet<string> SleevelessIds = new HashSet<string>
        {
            "ivory_lace", "orange_slice", "strawberry", "berry_buns", "candy_berry",
            "candy_blueberry", "candy_grape", "mint_bow", "mint_apron", "honey_bow",
            "coral_sun", "blueberry", "cream_cat", "cream_cloud", "cream_collar",
            "apple_denim", "hawthorn_jumper", "matcha_pinafore", "fruit_melon",
            "starfish_dress", "cherry_red", "lemon_raincoat", "sunflower",
        };

        static readonly HashSet<string> TieredCakeIds = new HashSet<string>
        {
            "black_ribbon", "black_gold", "night_gown", "ivory_pearl", "lilac_lace",
            "peach_dance", "rose_velvet", "rose_wine", "ruby_heart", "sapphire_star",
            "wisteria_jewel", "glacier_gold", "lavender_star", "camel_cape", "snow_coat",
            "maple_coat", "pine_velvet", "camellia", "festival_hydrangea", "festival_lantern",
            "festival_matcha", "fruit_mango", "fruit_plum", "honey_amber",
            "macaron_lemon", "macaron_pistachio", "sea_coral", "sea_peach", "mystery",
        };

        struct HairStyleSpec
        {
            public string wig;
            public Color hair;
            public Color trim;
            public Color accent;
            public bool trimHasOutline; // true=帽体/遮阳帽/珠链勾内线(2.0), false=发束挑染无缝融合(3.0)

            public HairStyleSpec(string w, string hexHair, string hexTrim, string hexAcc, bool outlineTrim = false)
            {
                wig = w;
                hair = ParseHex(hexHair);
                trim = ParseHex(hexTrim);
                accent = ParseHex(hexAcc);
                trimHasOutline = outlineTrim;
            }
        }

        static Color ParseHex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        // 全衣柜 30 款发型 1:1 对齐 2D 图标的模块化 3D 假发映射 + 3 区盲盒手办精准配色表
        static readonly Dictionary<string, HairStyleSpec> HairCatalog = new Dictionary<string, HairStyleSpec>
        {
            // 1. 招牌侧低马尾 + 饼干发卡 (5 款)
            { "hair_apricot",       new HairStyleSpec("wig_side_pony",    "#F4A658", "#F4A658", "#FFF3DE") },
            { "hair_milktea",       new HairStyleSpec("wig_side_pony",    "#CBA482", "#CBA482", "#FFF2DC") },
            { "hair_denim",         new HairStyleSpec("wig_side_pony",    "#7A96B6", "#7A96B6", "#F7E7CC") },
            { "hair_pink",          new HairStyleSpec("wig_side_pony",    "#F494B4", "#F494B4", "#FFF0F6") },
            { "hair_wisteria",      new HairStyleSpec("wig_side_pony",    "#D8C2E8", "#D8C2E8", "#FFF2EC") },

            // 2. 温柔波浪长发 + 挑染发束 + 侧发夹 (7 款)
            { "hair_milktea_long",  new HairStyleSpec("wig_long_wave",    "#C89468", "#C89468", "#FAB4C6") },
            { "hair_ice_wave",      new HairStyleSpec("wig_long_wave",    "#9ED8F6", "#BEE8FC", "#76C2F2") },
            { "hair_honey_cascade", new HairStyleSpec("wig_long_wave",    "#EE9E48", "#F4B262", "#FFE294") },
            { "hair_grape_gloss",   new HairStyleSpec("wig_long_wave",    "#764EA6", "#64DCEB", "#D6A8F6") },
            { "hair_lilac_streak",  new HairStyleSpec("wig_long_wave",    "#D4B6F2", "#7AE2F6", "#ECC6FA") },
            { "hair_navy_curl",     new HairStyleSpec("wig_long_wave",    "#344C78", "#426090", "#F8E6BA") },
            { "hair_mint_hook",     new HairStyleSpec("wig_long_wave",    "#52AAB4", "#70C4CE", "#E8FAF5") },

            // 3. 蓬松内扣齐肩波波头 + 甜美侧发卡 (3 款)
            { "hair_caramel",       new HairStyleSpec("wig_bob_short",    "#C6864A", "#C6864A", "#FFF2DC") },
            { "hair_sea_bob",       new HairStyleSpec("wig_bob_short",    "#4A86C8", "#4A86C8", "#F6B4C0") },
            { "hair_coral_wings",   new HairStyleSpec("wig_bob_short",    "#EE8872", "#EE8872", "#FFF0DC") },

            // 4. 软萌双丸子头 + 双蝴蝶结飘带 (3 款)
            { "hair_baguette",      new HairStyleSpec("wig_double_bun",   "#DC9650", "#DC9650", "#FFEBC8") },
            { "hair_berry",         new HairStyleSpec("wig_double_bun",   "#9A665C", "#9A665C", "#DC4854") },
            { "hair_sakura",        new HairStyleSpec("wig_double_bun",   "#F8C6D0", "#F8C6D0", "#FFF3D8") },

            // 5. 蓬松螺旋长双马尾 + 双蝴蝶结 (4 款)
            { "hair_cream_twins",   new HairStyleSpec("wig_twin_tails",   "#F5EAD0", "#F5EAD0", "#EE6046") },
            { "hair_cafe_tails",    new HairStyleSpec("wig_twin_tails",   "#805844", "#805844", "#FAF0CA") },
            { "hair_coral",         new HairStyleSpec("wig_twin_tails",   "#F28076", "#F28076", "#FFF2DA") },
            { "hair_matcha",        new HairStyleSpec("wig_twin_tails",   "#8CAA64", "#8CAA64", "#F4A0B4") },

            // 6. 优雅皇室高丸子 + 珠链蝴蝶结 (4 款)
            { "hair_ink",           new HairStyleSpec("wig_high_bun",     "#363640", "#F4C85E", "#EAB648", true) },
            { "hair_jewel",         new HairStyleSpec("wig_high_bun",     "#9A78BC", "#F4CE6E", "#E8BA4E", true) },
            { "hair_peach_bun",     new HairStyleSpec("wig_high_bun",     "#F8D8C6", "#FFECF2", "#F49EB4", true) },
            { "hair_glacier",       new HairStyleSpec("wig_high_bun",     "#B0D8EE", "#FFE284", "#F4CB6C", true) },

            // 7. 法式枫叶贝雷帽短发 (1 款)
            { "hair_maple_beret",   new HairStyleSpec("wig_beret_bob",    "#8C563E", "#E46832", "#CA3A26", true) },

            // 8. 公主头顶大蝴蝶结长卷发 (1 款)
            { "hair_sakura_bow",    new HairStyleSpec("wig_princess_bow", "#F69AB8", "#F69AB8", "#DA4E78") },

            // 9. 森系编发小花皇冠长卷发 (1 款)
            { "hair_tea_crown",     new HairStyleSpec("wig_flower_crown", "#5C4034", "#F8CE68", "#FFF9EE", true) },

            // 10. 活力高马尾 + 运动遮阳帽 (1 款)
            { "hair_tennis_pony",   new HairStyleSpec("wig_tennis_pony",  "#F4D466", "#FCFBF7", "#FCECA0", true) },
        };

        static int s_nextStudioSlot;

        int studioSlot;
        RawImage display;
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
        GameObject headBaseGo;
        GameObject activeDressGo;
        GameObject activeHairGo;
        GameObject activeWingGo;
        bool modularHeadReady;
        string loadedDressArchetype;
        string loadedHairArchetype;
        string loadedWingArchetype;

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

        public bool IsReady => heroInstance != null && rt != null;

        public static bool CanCreate()
        {
            return Resources.Load<GameObject>(ResBase + "Models/hero_chibi_rig") != null;
        }

        public static PaperDoll3DStage Attach(RectTransform parent)
        {
            // 双层实感舞台接地投影（柔和环境散射影 + 紧贴双鞋底的深接触影，彻底消除“浮空贴纸感”，秒变实景手办！）
            var sTex = MakeSoftEllipseTexture(64);
            var shadowSprite = Sprite.Create(sTex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 100f);

            var shadowGo = new GameObject("PaperDoll3DShadow", typeof(RectTransform), typeof(Image));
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

            var contactGo = new GameObject("PaperDoll3DContactShadow", typeof(RectTransform), typeof(Image));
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
            stage.BuildStudio();
            return stage;
        }

        void BuildStudio()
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
            // 采用 1024x1024 标准 2 的幂 (POT) 离屏 RT + 原生 Trilinear Mipmap（WebGL1/2 100% 兼容！）：
            // 通过 RawImage.uvRect 居中截取 80% 宽度 (819x1024 ≈ 4:5)，像素 1:1 正方不变形，
            // 在手机屏缩小时走硬件三线性降采样抗锯齿，彻底根治真机发糊与细线跳采样断裂！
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

            display.texture = rt;
            display.uvRect = new Rect(0.10f, 0.0f, 0.80f, 1.0f);
            display.color = Color.white;
            if (premulUiShader != null)
            {
                uiMat = new Material(premulUiShader) { name = "PaperDoll3D_PremulUI" };
                // 手办级内外统一轻盈彩线：外轮廓收细至 2.45px + 50% 智能吸边暖焦糖棕（告别厚黑贴纸框！），
                // 内描边提升至 2.05px 同系暖棕（告别里面看不清！），内外粗细协调精致如 PopMart 盲盒插画！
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

            // 远端隔离摄影棚（每个实例错开 30 米，首页/装扮/大片互不穿插，无需额外 Layer！）
            studioRoot = new GameObject("PaperDoll3DStudio_" + studioSlot);
            studioRoot.transform.position = new Vector3(520f + studioSlot * 30f, 520f, 0f);

            var camGo = new GameObject("StudioCam");
            camGo.transform.SetParent(studioRoot.transform, false);
            // 弱透视 23.5° + 4.5° 柔和轻俯视，角色脚底恰好贴合 2D 秀台圆盘！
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

            turntabRoot = new GameObject("Turntable").transform;
            turntabRoot.SetParent(studioRoot.transform, false);
            turntabRoot.localPosition = Vector3.zero;

            // 实例化唯一共享骨架素体（阴影已改至 2D UGUI 层，离屏 RT 仅渲纯净 3D 主体以便精确屏幕空间描边）
            heroInstance = Instantiate(rigPrefab, turntabRoot, false);
            heroInstance.name = "HeroRigInstance";
            heroInstance.transform.localPosition = Vector3.zero;
            // Blender -Y 正面经 FBX(-Z, Y) 导出后朝向 Unity +Z，转 180° 面向相机(-Z)
            heroInstance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            heroInstance.transform.localScale = Vector3.one;

            CacheSkeleton(heroInstance.transform);

            // 创建 5 套盲盒手办哑光 PVC 材质（柔光箱高光 + 3D 烘焙 AO + 舞台底面暖反光 + 精准部位 ID）
            bool hasModularHead = Resources.Load<GameObject>(ResBase + "Models/hero_head_base") != null;
            faceMat = CreateToonMat("Mat_Face",
                hasModularHead ? (ResBase + "Textures/face_head_base") : (ResBase + "Textures/face_atlas"),
                0.0f, 0.90f, 0.22f, 0.12f, 22f, 0.14f);
            faceMat.mainTextureScale = Vector2.one;
            faceMat.mainTextureOffset = Vector2.zero;
            if (hasModularHead)
            {
                Texture2D exprBase = Resources.Load<Texture2D>(ResBase + "Textures/expr_head_base");
                if (exprBase != null) faceMat.SetTexture("_FaceExprTex", exprBase);
                faceMat.SetFloat("_FaceExprWeight", 0.0f);
            }

            bodyMat = CreateToonMat("Mat_Body", ResBase + "Textures/body_skin", 0.0f, 0.72f, 0.42f, 0.16f, 20f, 0.20f);
            dressMat = CreateToonMat("Mat_Dress", ResBase + "Textures/tpl_teal_sailor", 0.0f, 0.14f, 0.62f, 0.20f, 16f, 0.26f);
            dressMat.SetFloat("_SubPartMode", 1.0f);

            if (hasModularHead)
            {
                // 模块化纯假发材质：3 区精准染色 + 天使光环丝绒高光 + 独立部位 ID(0.52) 清晰勾出刘海发丝线！
                hairMat = CreateToonMat("Mat_Hair", ResBase + "Textures/tpl_wig_anime", 0.0f, 0.26f, 0.52f, 0.25f, 15f, 0.28f);
                hairMat.SetFloat("_UseMaskTint", 1.0f);
                hairMat.SetFloat("_SubPartMode", 3.0f);
            }
            else
            {
                hairMat = CreateToonMat("Mat_Hair", ResBase + "Textures/hair_apricot", 0.0f, 0.76f, 0.22f, 0.15f, 18f, 0.22f);
            }
            wingMat = CreateToonMat("Mat_Wing", ResBase + "Textures/wing_aqua", 0.0f, 0.48f, 1.00f, 0.26f, 14f, 0.28f);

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

            // 挂载唯一统一高颜值陶瓷素脸头雕（换任何一款发型长相 100% 稳定一致，且全量共享动态眨眼与表情！）
            if (hasModularHead)
            {
                headBaseGo = MountSkinnedPart(ResBase + "Models/hero_head_base", faceMat);
                modularHeadReady = headBaseGo != null;
            }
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
            mat.SetFloat("_BounceStrength", 0.78f);
            mat.SetVector("_LightDir", new Vector4(-0.36f, 0.68f, -0.64f, 0f));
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

        void EquipDress(ItemDef dress)
        {
            string id = dress != null && !string.IsNullOrEmpty(dress.id) ? dress.id : "teal_sailor";
            bool sleeveless = SleevelessIds.Contains(id);

            // 路线二：全衣柜 66 款连衣裙统一路由至 4 套光滑四边面精修母版（零碎边、零穿帮、统一洁净 6 槽 UV！）
            string archetype;
            if (SailorDressIds.Contains(id))
                archetype = "tpl_sailor_puff";
            else if (sleeveless)
                archetype = "tpl_sleeveless_a";
            else if (TieredCakeIds.Contains(id))
                archetype = "tpl_tiered_cake";
            else
                archetype = "tpl_peterpan_puff";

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

            // 优先匹配专属手绘 1024px 母版贴图（草莓系共享 tpl_strawberry），其余款走 3 区精准染色保雪白领口+撞色结！
            string bespokeKey = (id == "berry_buns" || id == "candy_berry") ? "strawberry" : id;
            Texture2D bespoke = Resources.Load<Texture2D>(ResBase + "Textures/tpl_" + bespokeKey);
            if (bespoke != null)
            {
                dressMat.mainTexture = bespoke;
                dressMat.SetFloat("_UseMaskTint", 0.0f);
                dressMat.SetColor("_Color", Color.white);
            }
            else
            {
                string baseTexName = "tpl_base_solid";
                if (id.Contains("check") || id.Contains("gingham") || id.Contains("school") || id.Contains("plaid"))
                    baseTexName = "tpl_base_gingham";
                else if (id.Contains("dot") || id.Contains("star") || id.Contains("candy") || id.Contains("berry")
                      || id.Contains("sakura") || id.Contains("cat") || id.Contains("cloud") || id.Contains("jewel")
                      || id.Contains("pearl") || id.Contains("fruit"))
                    baseTexName = "tpl_base_polka";

                Texture2D baseTex = Resources.Load<Texture2D>(ResBase + "Textures/" + baseTexName)
                    ?? Resources.Load<Texture2D>(ResBase + "Textures/tpl_base_solid");
                dressMat.mainTexture = baseTex != null ? baseTex : Texture2D.whiteTexture;
                dressMat.SetFloat("_UseMaskTint", 1.0f);

                Color acc = dress != null ? dress.accent : new Color(0.95f, 0.65f, 0.74f, 1f);
                float lum = acc.r * 0.299f + acc.g * 0.587f + acc.b * 0.114f;
                // 主布料保持清爽马卡龙糖果色（深色礼裙保浓郁质感，亮色裙不过曝）
                Color fabricCol = lum < 0.30f
                    ? Color.Lerp(acc, new Color(0.24f, 0.22f, 0.30f, 1f), 0.18f)
                    : Color.Lerp(acc, Color.white, 0.12f);
                Color trimCol = new Color(1.0f, 0.992f, 0.976f, 1f);
                // 蝴蝶结与腰带自动配高颜值撞色（深裙配奶油金/浅粉结，浅裙配鲜明饱和糖果结）
                Color bowCol = lum < 0.35f
                    ? new Color(1.0f, 0.92f, 0.72f, 1f)
                    : Color.Lerp(acc, new Color(0.94f, 0.42f, 0.56f, 1f), 0.42f);

                dressMat.SetColor("_Color", fabricCol);
                dressMat.SetColor("_TrimColor", trimCol);
                dressMat.SetColor("_AccentColor", bowCol);
            }
        }

        void EquipHair(ItemDef hair)
        {
            string id = hair != null && !string.IsNullOrEmpty(hair.id) ? hair.id : "hair_apricot";

            if (modularHeadReady)
            {
                if (!HairCatalog.TryGetValue(id, out HairStyleSpec spec))
                    spec = HairCatalog["hair_apricot"];

                string archetype = spec.wig;
                if (loadedHairArchetype != archetype || activeHairGo == null)
                {
                    if (activeHairGo != null) SafeDestroy(activeHairGo);
                    activeHairGo = MountSkinnedPart(ResBase + "Models/" + archetype, hairMat);
                    loadedHairArchetype = archetype;
                }

                Texture2D wigTex = Resources.Load<Texture2D>(ResBase + "Textures/tpl_wig_anime");
                if (wigTex != null) hairMat.mainTexture = wigTex;
                hairMat.SetFloat("_UseMaskTint", 1.0f);
                hairMat.SetFloat("_SubPartMode", spec.trimHasOutline ? 2.0f : 3.0f);
                hairMat.SetColor("_Color", spec.hair);
                hairMat.SetColor("_TrimColor", spec.trim);
                hairMat.SetColor("_AccentColor", spec.accent);
                ApplyFaceCell(activeFaceCell);
                return;
            }

            // 兼容兜底：旧版整头模式
            bool isLong = id.Contains("long") || id.Contains("wisteria") || id.Contains("denim") || id.Contains("princess");
            string legacyArch = isLong ? "hair_milktea_long" : "hair_apricot";

            if (loadedHairArchetype != legacyArch || activeHairGo == null)
            {
                if (activeHairGo != null) SafeDestroy(activeHairGo);
                activeHairGo = MountSkinnedPart(ResBase + "Models/" + legacyArch, hairMat);
                loadedHairArchetype = legacyArch;
            }

            Texture2D hTex = Resources.Load<Texture2D>(ResBase + "Textures/" + legacyArch);
            if (hTex != null) hairMat.mainTexture = hTex;
            Texture2D exprTex = Resources.Load<Texture2D>(ResBase + "Textures/expr_" + legacyArch);
            if (exprTex != null) hairMat.SetTexture("_FaceExprTex", exprTex);
            hairMat.SetColor("_Color", Color.white);
            ApplyFaceCell(activeFaceCell);
        }

        void EquipWings(ItemDef wingItem)
        {
            if (wingItem == null)
            {
                if (activeWingGo != null) activeWingGo.SetActive(false);
                return;
            }

            string id = !string.IsNullOrEmpty(wingItem.id) ? wingItem.id : "wing_aqua";
            bool isWarm = id.Contains("rose") || id.Contains("sakura") || id.Contains("plum")
                || id.Contains("sunflower") || id.Contains("cocoa") || id.Contains("pearl");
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
                : Color.Lerp(Color.white, wingItem.accent, 0.48f);
            wingMat.SetColor("_Color", tint);
        }

        /// <summary>
        /// 真·纸娃娃共享骨架挂载：提取源 FBX 的 SkinnedMeshRenderer，将所有骨骼数组重定向到 HeroRig 同一套骨骼上。
        /// </summary>
        GameObject MountSkinnedPart(string resPath, Material mat)
        {
            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null) return null;

            GameObject temp = Instantiate(prefab);
            SkinnedMeshRenderer srcSmr = temp.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (srcSmr == null || srcSmr.sharedMesh == null)
            {
                SafeDestroy(temp);
                return null;
            }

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
            if (studioRoot == null || !studioRoot.activeSelf) return;
            // EditMode/离屏单帧截图下强制刷新所有 SkinnedMeshRenderer 骨骼矩阵，确保动作姿态 100% 实时生效！
            if (heroInstance != null)
            {
                foreach (var smr in heroInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.forceMatrixRecalculationPerRender = true;
            }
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
            // 模块化头雕模式下表情驱动 faceMat (HeroHeadBase)，旧版兜底驱动 hairMat
            Material targetFaceMat = modularHeadReady ? faceMat : hairMat;
            if (targetFaceMat != null)
            {
                if (cell < 0)
                {
                    targetFaceMat.SetFloat("_FaceExprWeight", 0.0f);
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
                    targetFaceMat.SetVector("_FaceExprST", st);
                    targetFaceMat.SetFloat("_FaceExprWeight", 1.0f);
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
            float hopY = hopPhase > 0f ? Mathf.Sin(hopPhase * Mathf.PI) * 0.085f : 0f;

            // 计算当前待机小动作的平滑包络 [0..1]
            float fProg = (curFlourish != IdleFlourish.None && flourishDuration > 0.01f)
                ? Mathf.Clamp01(flourishElapsed / flourishDuration) : 0f;
            float fEnv = SmoothEnvelope(fProg, 0.22f, 0.26f);

            float tiltEnv = curFlourish == IdleFlourish.HeadTilt ? fEnv : 0f;
            float waveEnv = curFlourish == IdleFlourish.CuteWave ? fEnv : 0f;
            float swayEnv = curFlourish == IdleFlourish.SkirtSway ? fEnv : 0f;
            float bounceEnv = curFlourish == IdleFlourish.HappyBounce ? fEnv : 0f;

            // 开心小踮步自带双轻弹跳跃
            float bounceHop = bounceEnv > 0.001f
                ? Mathf.Abs(Mathf.Sin(fProg * Mathf.PI * 2f)) * 0.042f * bounceEnv
                : 0f;
            float totalHop = hopY + bounceHop;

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
            turntabRoot.localRotation = Quaternion.Euler(0f, yawDeg + dressSwayYaw * 0.35f, 0f);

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
            float cheerLift = totalHop * 140f + (twirlRemain > 0f ? Mathf.Sin((twirlRemain / twirlDuration) * Mathf.PI) * 14f : 0f);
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
            skirtFlareVel += ((targetFlare - skirtFlare) * 46f - skirtFlareVel * 7.2f) * dt;
            skirtFlare = Mathf.Clamp(skirtFlare + skirtFlareVel * dt, -4f, 26f);

            float targetLag = Mathf.Clamp(-effectiveSpin * 0.045f + sway * 2.5f, -24f, 24f);
            hairLagVel += ((targetLag - hairLag) * 36f - hairLagVel * 6.5f) * dt;
            hairLag = Mathf.Clamp(hairLag + hairLagVel * dt, -28f, 28f);

            float waveS = Mathf.Sin(animClock * 2.35f) * 1.6f;
            ApplyBoneOffset("Skirt.F", Quaternion.Euler(-(skirtFlare + waveS), 0f, hairLag * 0.35f));
            ApplyBoneOffset("Skirt.B", Quaternion.Euler( (skirtFlare + waveS), 0f, hairLag * 0.35f));
            ApplyBoneOffset("Skirt.L", Quaternion.Euler(0f, 0f, -(skirtFlare + waveS * 0.85f)));
            ApplyBoneOffset("Skirt.R", Quaternion.Euler(0f, 0f,  (skirtFlare + waveS * 0.85f)));

            ApplyBoneOffset("HairBack.1", Quaternion.Euler(skirtFlare * 0.65f + 2f, hairLag * 0.72f, 0f));
            ApplyBoneOffset("HairBack.2", Quaternion.Euler(skirtFlare * 0.95f + waveS, hairLag * 1.12f, 0f));

            // 5. 蝴蝶翅膀轻柔双谐波自然扇动（呼吸、招手、小跳时欢快加速！）
            float wingAmp = 8.5f + bounceEnv * 6.0f + waveEnv * 3.5f + tapCheer * 7.0f;
            float wingFlap = Mathf.Sin(animClock * 3.1f) * wingAmp + Mathf.Sin(animClock * 6.2f) * 1.6f + totalHop * 155f;
            ApplyBoneOffset("Wing.L", Quaternion.Euler(0f,  wingFlap, 0f));
            ApplyBoneOffset("Wing.R", Quaternion.Euler(0f, -wingFlap, 0f));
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
        }

        void OnDisable()
        {
            if (studioRoot != null) studioRoot.SetActive(false);
        }

        void OnDestroy()
        {
            if (rigCam != null) rigCam.targetTexture = null;
            if (maskCam != null) maskCam.targetTexture = null;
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
