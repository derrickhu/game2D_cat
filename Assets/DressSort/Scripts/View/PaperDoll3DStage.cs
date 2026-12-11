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

        // 缓存初始姿态用于增量程序化动画（呼吸/转圈/弹簧跟动）
        readonly Dictionary<string, Quaternion> restLocalRot = new Dictionary<string, Quaternion>();
        readonly Dictionary<string, Vector3> restLocalPos = new Dictionary<string, Vector3>();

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

        // 互动旋转与动效状态
        float yawDeg;
        float yawVel;
        bool dragging;
        bool draggedMoved;
        float animClock;
        float blinkTimer = 3.1f;
        float blinkRemain;
        float reactTimer;
        int reactFaceCell; // 0=Smug, 1=Blink, 2=Happy, 3=Surprised
        float twirlRemain;
        float twirlDuration = 0.62f;
        float hopPhase;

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
            faceMat = CreateToonMat("Mat_Face", ResBase + "Textures/face_atlas", 0.0f, 0.90f, 0.22f, 0.10f, 22f, 0.14f);
            faceMat.mainTextureScale = Vector2.one;
            faceMat.mainTextureOffset = Vector2.zero;
            bodyMat = CreateToonMat("Mat_Body", ResBase + "Textures/body_skin", 0.0f, 0.72f, 0.42f, 0.16f, 20f, 0.20f);
            dressMat = CreateToonMat("Mat_Dress", ResBase + "Textures/tpl_teal_sailor", 0.0f, 0.14f, 0.62f, 0.20f, 16f, 0.26f);
            dressMat.SetFloat("_SubPartMode", 1.0f);
            hairMat = CreateToonMat("Mat_Hair", ResBase + "Textures/hair_apricot", 0.0f, 0.76f, 0.22f, 0.15f, 18f, 0.22f);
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
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!boneMap.ContainsKey(t.name))
                {
                    boneMap[t.name] = t;
                    restLocalRot[t.name] = t.localRotation;
                    restLocalPos[t.name] = t.localPosition;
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
            bool isLong = id.Contains("long") || id.Contains("wisteria") || id.Contains("denim") || id.Contains("princess");
            string archetype = isLong ? "hair_milktea_long" : "hair_apricot";

            if (loadedHairArchetype != archetype || activeHairGo == null)
            {
                if (activeHairGo != null) SafeDestroy(activeHairGo);
                activeHairGo = MountSkinnedPart(ResBase + "Models/" + archetype, hairMat);
                loadedHairArchetype = archetype;
            }

            Texture2D hTex = Resources.Load<Texture2D>(ResBase + "Textures/" + archetype);
            if (hTex != null) hairMat.mainTexture = hTex;
            // 重要：黏土人完整头模同时包含脸部肤色与发饰，严禁再乘深色 FallbackHairTints 把脸染成泥褐色！
            hairMat.SetColor("_Color", Color.white);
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

        /// <summary>换装仪式感：360° 轻盈转圈 + 开心微笑 + 裙摆飞扬！</summary>
        public void PlayTwirlAndSmile()
        {
            twirlRemain = twirlDuration;
            hopPhase = 1f;
            TriggerReaction(2, 0.95f); // Happy ^ ^
            skirtFlareVel += 120f;
            hairLagVel += 95f;
        }

        public void SetYaw(float degrees)
        {
            yawDeg = degrees;
            yawVel = 0f;
            if (turntabRoot != null)
                turntabRoot.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
        }

        public void RenderNow()
        {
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
            ApplyFaceCell(cell);
        }

        void ApplyFaceCell(int cell)
        {
            if (faceMat == null) return;
            // ChibiHead UV 基准落在左上格 [0..0.5, 0.5..1.0]（Smug）：
            // 0=Smug(0, 0) | 1=Blink(+0.5, 0) | 2=Happy(0, -0.5) | 3=Surprised(+0.5, -0.5)
            switch (cell)
            {
                case 1: faceMat.mainTextureOffset = new Vector2(0.5f, 0.0f); break;
                case 2: faceMat.mainTextureOffset = new Vector2(0.0f, -0.5f); break;
                case 3: faceMat.mainTextureOffset = new Vector2(0.5f, -0.5f); break;
                default: faceMat.mainTextureOffset = Vector2.zero; break;
            }
        }

        void Update()
        {
            if (!IsReady) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            animClock += dt;

            // 1. 旋转台（支持换装转圈 + 手指拖动惯性旋转 + 轻微回正舒适角）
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

            float hopY = 0f;
            if (hopPhase > 0f)
            {
                hopPhase = Mathf.Max(0f, hopPhase - dt * 2.6f);
                hopY = Mathf.Sin(hopPhase * Mathf.PI) * 0.09f;
            }

            turntabRoot.localPosition = new Vector3(0f, hopY, 0f);
            turntabRoot.localRotation = Quaternion.Euler(0f, yawDeg, 0f);

            // 2. 呼吸、歪头、手臂轻摆（零 GC 程序化骨骼动画）
            float breathe = Mathf.Sin(animClock * 2.2f);
            float sway = Mathf.Sin(animClock * 1.15f);
            ApplyBoneOffset("Spine", Quaternion.Euler(breathe * 1.6f, 0f, sway * 1.8f));
            ApplyBoneOffset("Chest", Quaternion.Euler(breathe * 1.4f, 0f, -sway * 1.0f));
            ApplyBoneOffset("Head", Quaternion.Euler(Mathf.Sin(animClock * 1.6f) * 2.2f, sway * 4.5f, sway * 2.4f));
            ApplyBoneOffset("UpperArm.L", Quaternion.Euler(0f, 0f, 3.5f + breathe * 2.8f + hopY * 90f));
            ApplyBoneOffset("UpperArm.R", Quaternion.Euler(0f, 0f, -3.5f - breathe * 2.8f - hopY * 90f));

            // 3. 4 骨裙摆 & 2 骨长发二阶弹簧跟动（旋转越大裙摆越飘扬！）
            float targetFlare = Mathf.Clamp(Mathf.Abs(frameSpinSpeed) * 0.032f + hopY * 95f, 0f, 22f);
            skirtFlareVel += ((targetFlare - skirtFlare) * 48f - skirtFlareVel * 7.5f) * dt;
            skirtFlare = Mathf.Clamp(skirtFlare + skirtFlareVel * dt, -4f, 26f);

            float targetLag = Mathf.Clamp(-frameSpinSpeed * 0.045f, -24f, 24f);
            hairLagVel += ((targetLag - hairLag) * 36f - hairLagVel * 6.5f) * dt;
            hairLag = Mathf.Clamp(hairLag + hairLagVel * dt, -28f, 28f);

            float waveS = Mathf.Sin(animClock * 2.8f) * 1.8f;
            ApplyBoneOffset("Skirt.F", Quaternion.Euler(-(skirtFlare + waveS), 0f, hairLag * 0.35f));
            ApplyBoneOffset("Skirt.B", Quaternion.Euler( (skirtFlare + waveS), 0f, hairLag * 0.35f));
            ApplyBoneOffset("Skirt.L", Quaternion.Euler(0f, 0f, -(skirtFlare + waveS)));
            ApplyBoneOffset("Skirt.R", Quaternion.Euler(0f, 0f,  (skirtFlare + waveS)));

            ApplyBoneOffset("HairBack.1", Quaternion.Euler(skirtFlare * 0.65f + 2f, hairLag * 0.7f, 0f));
            ApplyBoneOffset("HairBack.2", Quaternion.Euler(skirtFlare * 0.95f + waveS, hairLag * 1.1f, 0f));

            // 4. 蝴蝶翅膀柔和扇动
            float wingFlap = Mathf.Sin(animClock * 3.4f) * 9.5f + hopY * 140f;
            ApplyBoneOffset("Wing.L", Quaternion.Euler(0f,  wingFlap, 0f));
            ApplyBoneOffset("Wing.R", Quaternion.Euler(0f, -wingFlap, 0f));

            // 5. 自动自然眨眼 & 互动表情计时
            if (reactTimer > 0f)
            {
                reactTimer -= dt;
                if (reactTimer <= 0f) ApplyFaceCell(0);
            }
            else if (blinkRemain > 0f)
            {
                blinkRemain -= dt;
                if (blinkRemain <= 0f) ApplyFaceCell(0);
            }
            else
            {
                blinkTimer -= dt;
                if (blinkTimer <= 0f)
                {
                    blinkTimer = Random.Range(2.8f, 4.8f);
                    blinkRemain = 0.11f;
                    ApplyFaceCell(1);
                }
            }
        }

        void ApplyBoneOffset(string boneName, Quaternion delta)
        {
            if (boneMap.TryGetValue(boneName, out Transform t) && restLocalRot.TryGetValue(boneName, out Quaternion rest))
                t.localRotation = rest * delta;
        }

        // -------------------- 玩家触摸交互：360° 拖动旋转 + 点击卖萌 --------------------

        public void OnPointerDown(PointerEventData eventData)
        {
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
            Sfx.Play(SfxId.Tap);
            hopPhase = 0.85f;
            TriggerReaction(Random.value < 0.5f ? 2 : 3, 0.72f);
            skirtFlareVel += 65f;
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
