using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 3D 纸娃娃与 2.5D 棋盘裙资产自动导入管线：
    /// 1. 自动对 Resources/Dress3D/Models & BoardModels 下的 FBX 开启 isReadable、关闭外部材质导入，
    ///    并在导入期将「位置焊接平滑平均法线」烘焙至 mesh.tangents.xyz（w=1），
    ///    使 SkinnedMeshRenderer 与静态网格在微信 WebGL 真机上实现 0 CPU 开销水密 Inverted-Hull 漫画描边！
    /// 2. 自动为 Board25D/*.png 配置清晰 Sprite，为 Textures/*.png 配置高质量贴图；
    /// 3. 自动将 DressComicToon / DressPremulUI 注册进 AlwaysIncludedShaders 防小游戏打包裁剪。
    /// </summary>
    public class Dress3DAssetImporter : AssetPostprocessor
    {
        const string Root3D = "Assets/DressSort/Resources/Dress3D/";
        const string ModelsRoot = Root3D + "Models/";
        const string BoardModelsRoot = Root3D + "BoardModels/";
        const string Board25DRoot = Root3D + "Board25D/";
        const string TexturesRoot = Root3D + "Textures/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ModelsRoot) && !assetPath.StartsWith(BoardModelsRoot))
                return;

            var mi = (ModelImporter)assetImporter;
            mi.isReadable = true;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importAnimation = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.meshCompression = ModelImporterMeshCompression.Low;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            // 保留来自 Blender 的头部自定义球面法线（消除卡通脸部硬阴影）
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.None;
            // 角色素体与换装部件必须保留 Generic 骨架与蒙皮（None 会剥离 SkinnedMeshRenderer！），
            // 棋盘静态迷你裙则保持 None 以省去多余骨骼节点。
            mi.animationType = assetPath.StartsWith(ModelsRoot)
                ? ModelImporterAnimationType.Generic
                : ModelImporterAnimationType.None;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(ModelsRoot) && !assetPath.StartsWith(BoardModelsRoot))
                return;

            var processed = new HashSet<Mesh>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh != null && processed.Add(smr.sharedMesh))
                    BakeSmoothOutlineNormalsToTangents(smr.sharedMesh);
            }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null && processed.Add(mf.sharedMesh))
                    BakeSmoothOutlineNormalsToTangents(mf.sharedMesh);
            }
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root3D)) return;

            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = false;
            // hair_*.png 的 Alpha 通道存储「纯头发换色遮罩 (HairMask)」，严禁开启 alphaIsTransparency，
            // 否则 Unity 导入器会对 alpha=0 的脸部像素执行 RGB 颜色膨胀导致发色渗脸！
            bool isHairMaskTex = assetPath.StartsWith(TexturesRoot) && assetPath.Contains("/hair_");
            ti.alphaIsTransparency = !isHairMaskTex;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;

            if (assetPath.StartsWith(Board25DRoot))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spritePixelsPerUnit = 100f;
                ti.maxTextureSize = 512;
                var ts = new TextureImporterSettings();
                ti.ReadTextureSettings(ts);
                ts.spriteMeshType = SpriteMeshType.FullRect;
                ti.SetTextureSettings(ts);
            }
            else if (assetPath.StartsWith(TexturesRoot))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                // 3D 模型贴图启用 Kaiser 三线性 Mipmap + 4x 各向异性过滤：
                // 彻底消除缩放到手机屏幕后水手双杠/眼睛睫毛/波点的跳采样断线与发糊！
                ti.mipmapEnabled = true;
                ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                bool ultraRes = assetPath.Contains("/hair_");
                bool hiRes = assetPath.EndsWith("body_skin.png")
                    || assetPath.EndsWith("face_atlas.png")
                    || assetPath.Contains("/face_")
                    || assetPath.Contains("/expr_")
                    || assetPath.Contains("/dress_")
                    || assetPath.Contains("/tpl_")
                    || assetPath.Contains("/wing_");
                ti.maxTextureSize = ultraRes ? 2048 : (hiRes ? 1024 : 512);
                ti.wrapMode = TextureWrapMode.Clamp;
            }

            // 微信小游戏强制 ASTC 4x4 质量 100（绝不掉到 ASTC 6x6/8x8 导致真机五官和衣裙发糊！）
            var wx = ti.GetPlatformTextureSettings("WeixinMiniGame");
            wx.overridden = true;
            wx.maxTextureSize = ti.maxTextureSize;
            wx.format = TextureImporterFormat.ASTC_4x4;
            wx.compressionQuality = 100;
            ti.SetPlatformTextureSettings(wx);
        }

        /// <summary>
        /// 按空间位置量化聚合硬边/UV接缝处的拆分顶点，求取平均平滑法线写入 TANGENT.xyz (w=1)，
        /// 保证 Inverted-Hull 描边在 UV 接缝与尖角处 100% 严密不裂开。
        /// </summary>
        public static void BakeSmoothOutlineNormalsToTangents(Mesh mesh)
        {
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            if (verts == null || norms == null || verts.Length == 0 || norms.Length != verts.Length)
                return;

            var accum = new Dictionary<Vector3Int, Vector3>(verts.Length);
            const float Quant = 2000f;
            for (int i = 0; i < verts.Length; i++)
            {
                var key = new Vector3Int(
                    Mathf.RoundToInt(verts[i].x * Quant),
                    Mathf.RoundToInt(verts[i].y * Quant),
                    Mathf.RoundToInt(verts[i].z * Quant));
                if (accum.TryGetValue(key, out Vector3 sum))
                    accum[key] = sum + norms[i];
                else
                    accum[key] = norms[i];
            }

            var tangents = new Vector4[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var key = new Vector3Int(
                    Mathf.RoundToInt(verts[i].x * Quant),
                    Mathf.RoundToInt(verts[i].y * Quant),
                    Mathf.RoundToInt(verts[i].z * Quant));
                Vector3 sn = accum[key];
                sn = sn.sqrMagnitude > 1e-6f ? sn.normalized : norms[i];
                tangents[i] = new Vector4(sn.x, sn.y, sn.z, 1f);
            }
            mesh.tangents = tangents;
        }

        [InitializeOnLoadMethod]
        static void Ensure3DShadersAlwaysIncluded()
        {
            EditorApplication.delayCall += RegisterShadersInGraphicsSettings;
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/注册 3D 赛璐璐 Shader 并重导资产", priority = 40)]
        public static void RegisterShadersInGraphicsSettings()
        {
            string[] shaderPaths =
            {
                Root3D + "Shaders/DressComicToon.shader",
                Root3D + "Shaders/DressPartMask.shader",
                Root3D + "Shaders/DressPremulUI.shader",
            };
            var graphicsObj = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsObj == null || graphicsObj.Length == 0) return;

            var so = new SerializedObject(graphicsObj[0]);
            var prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null) return;

            bool changed = false;
            foreach (string sp in shaderPaths)
            {
                Shader sh = AssetDatabase.LoadAssetAtPath<Shader>(sp);
                if (sh == null) continue;
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == sh)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                    changed = true;
                }
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
            EnsureModelsImportedWithRig();
            EnsureHairMaskImportSettings();
        }

        static void EnsureHairMaskImportSettings()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesRoot.TrimEnd('/') });
            int reimported = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;

                if (path.Contains("/hair_"))
                {
                    if (ti.alphaIsTransparency || ti.maxTextureSize < 2048)
                    {
                        ti.alphaIsTransparency = false;
                        ti.maxTextureSize = 2048;
                        ti.SaveAndReimport();
                        reimported++;
                    }
                }
                else if (path.Contains("/expr_"))
                {
                    if (!ti.alphaIsTransparency || ti.maxTextureSize != 1024)
                    {
                        ti.alphaIsTransparency = true;
                        ti.maxTextureSize = 1024;
                        ti.SaveAndReimport();
                        reimported++;
                    }
                }
            }
            if (reimported > 0)
                Debug.Log($"[3D HairMask] 已自动校准 {reimported} 张头发遮罩/表情图集导入参数");
        }

        static void EnsureModelsImportedWithRig()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsRoot.TrimEnd('/') });
            int reimported = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi != null && mi.animationType != ModelImporterAnimationType.Generic)
                {
                    mi.animationType = ModelImporterAnimationType.Generic;
                    mi.SaveAndReimport();
                    reimported++;
                }
            }
            if (reimported > 0)
                Debug.Log($"[3D PoC] 已自动将 {reimported} 个纸娃娃 FBX 重导为 Generic 共享蒙皮骨架");
        }

        /// <summary>
        /// 离线/UnityMCP 双分辨率 PoC 实机截图验收入口（同时验证 3D 纸娃娃换装、360° 旋转与 2.5D 棋盘+3D 手持裙）。
        /// </summary>
        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成双分辨率 PoC 实机验收截图", priority = 41)]
        public static void CapturePocScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "tmp", "poc3d_shots");
            System.IO.Directory.CreateDirectory(outDir);

            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            if (db == null)
            {
                Debug.LogError("[3D PoC] 未找到 GameDatabase.asset");
                return;
            }

            CaptureSet(db, outDir, 720, 1280, "720x1280");
            CaptureSet(db, outDir, 1170, 2532, "1170x2532");
            Debug.Log("[3D PoC] 验收截图全部输出至 " + outDir);
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成自然动作与眨眼表情验收截图", priority = 42)]
        public static void CaptureExpressionAndAnimScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "tmp", "anim_expr_shots");
            System.IO.Directory.CreateDirectory(outDir);

            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            if (db == null)
            {
                Debug.LogError("[3D Anim/Expr] 未找到 GameDatabase.asset");
                return;
            }

            var rt = new RenderTexture(720, 1280, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var camGo = new GameObject("AnimCaptureCam", typeof(Camera));
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Sky;
            cam.targetTexture = rt;
            camGo.transform.position = new Vector3(0f, 0f, -100f);

            var appGo = new GameObject("App");
            var app = appGo.AddComponent<App>();
            app.Boot(cam, db);
            app.Wardrobe.Wipe();
            foreach (ItemDef item in db.items)
                app.Wardrobe.Unlock(item);

            void Snap(string dressId, string hairId, string wingId, ScreenId scr, int expr, int fl, float prog, float clk, float yaw, string file)
            {
                app.Wardrobe.Equip(db.Find(dressId));
                app.Wardrobe.Equip(db.Find(hairId));
                if (!string.IsNullOrEmpty(wingId)) app.Wardrobe.Equip(db.Find(wingId));
                else app.Wardrobe.Unequip(ItemSlot.Wings);
                app.Show(scr);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.DebugSetPoseAndExpression(expr, fl, prog, clk, yaw);
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, file));
            }

            // 短发杏橙头：5 态表情 + 自然站姿 / 歪头 / 摆裙 / 招手 / 无袖裸臂 / 3/4 视角
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,    -1, 0, 0.0f, 0.50f,   0f, "anim_01_apricot_idle_relaxed.png");
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,     0, 0, 0.0f, 0.50f,   0f, "anim_02_apricot_halfblink.png");
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,     1, 1, 0.50f, 0.80f,  0f, "anim_03_apricot_fullblink_tilt.png");
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,     2, 3, 0.25f, 1.10f,  0f, "anim_04_apricot_happy_sway.png");
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,     3, 2, 0.48f, 0.90f,  0f, "anim_05_apricot_wink_wave.png");
            Snap("strawberry",   "hair_apricot",      "wing_rose", ScreenId.Home,     3, 2, 0.48f, 0.90f,  0f, "anim_06_apricot_sleeveless_wave.png");
            Snap("lemon_print",  "hair_apricot",      "wing_rose", ScreenId.Home,     2, 0, 0.0f, 0.50f, -26f, "anim_07_apricot_34angle_happy.png");

            // 奶茶长发头：默认 / 闭眼歪头 / 招手 Wink / 开心笑眼
            Snap("pink_gingham", "hair_milktea_long", "wing_rose", ScreenId.DressUp, -1, 0, 0.0f, 0.50f,   0f, "anim_08_milktea_idle_default.png");
            Snap("pink_gingham", "hair_milktea_long", "wing_rose", ScreenId.DressUp,  1, 1, 0.50f, 0.80f,  0f, "anim_09_milktea_fullblink_tilt.png");
            Snap("pink_gingham", "hair_milktea_long", "wing_rose", ScreenId.DressUp,  3, 2, 0.48f, 0.90f,  0f, "anim_10_milktea_wink_wave.png");
            Snap("pink_gingham", "hair_milktea_long", "wing_rose", ScreenId.DressUp,  2, 3, 0.25f, 1.10f,  0f, "anim_11_milktea_happy_sway.png");

            cam.targetTexture = null;
            Object.DestroyImmediate(appGo);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(rt);
            Debug.Log("[3D Anim/Expr] 全部 11 张自然微动作与动态表情验收图已保存至 " + outDir);
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成方案B原版头+多发色与表情验收截图", priority = 43)]
        public static void CaptureHairRecolorScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "tmp", "hair_recolor_shots");
            System.IO.Directory.CreateDirectory(outDir);

            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            if (db == null)
            {
                Debug.LogError("[Option B HairRecolor] 未找到 GameDatabase.asset");
                return;
            }

            var rt = new RenderTexture(720, 1280, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var camGo = new GameObject("HairRecolorCam", typeof(Camera));
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Sky;
            cam.targetTexture = rt;
            camGo.transform.position = new Vector3(0f, 0f, -100f);

            var appGo = new GameObject("App");
            var app = appGo.AddComponent<App>();
            app.Boot(cam, db);
            app.Wardrobe.Wipe();
            foreach (ItemDef item in db.items)
                app.Wardrobe.Unlock(item);

            void Snap(string dressId, string hairId, string wingId, ScreenId scr, int expr, int fl, float prog, float yaw, string file)
            {
                app.Wardrobe.Equip(db.Find(dressId));
                app.Wardrobe.Equip(db.Find(hairId));
                if (!string.IsNullOrEmpty(wingId)) app.Wardrobe.Equip(db.Find(wingId));
                else app.Wardrobe.Unequip(ItemSlot.Wings);
                app.Show(scr);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.DebugSetPoseAndExpression(expr, fl, prog, 0.50f, yaw);
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, file));
            }

            // 原版高颜值混元 3D 双头 + 全套精准纯头发染色 + 眨眼/微表情/自然动作 + 背面质检！
            Snap("teal_sailor",  "hair_apricot",      "wing_aqua", ScreenId.Home,    -1, 0, 0.0f,   0f, "hr_01_apricot_orig_sailor.png");
            Snap("teal_sailor",  "hair_pink",         "wing_rose", ScreenId.Home,     3, 2, 0.48f,  0f, "hr_02_apricot_pink_wink.png");
            Snap("teal_sailor",  "hair_denim",        "wing_aqua", ScreenId.Home,     2, 3, 0.25f,  0f, "hr_03_apricot_denim_happy.png");
            Snap("lemon_print",  "hair_wisteria",     "wing_rose", ScreenId.Home,    -1, 0, 0.0f, -20f, "hr_04_apricot_wisteria_34.png");
            Snap("black_ribbon", "hair_ink",          "",          ScreenId.Home,    -1, 0, 0.0f,   0f, "hr_05_apricot_ink_cake.png");
            Snap("strawberry",   "hair_tennis_pony",  "wing_rose", ScreenId.Home,     3, 2, 0.48f,  0f, "hr_06_apricot_gold_sleeveless.png");

            Snap("pink_gingham", "hair_milktea_long", "wing_rose", ScreenId.DressUp, -1, 0, 0.0f,   0f, "hr_07_milktea_orig_gingham.png");
            Snap("teal_sailor",  "hair_ice_wave",     "wing_aqua", ScreenId.DressUp,  1, 1, 0.50f,  0f, "hr_08_milktea_ice_blink.png");
            Snap("ivory_lace",   "hair_grape_gloss",  "wing_rose", ScreenId.DressUp,  2, 3, 0.25f,  0f, "hr_09_milktea_grape_happy.png");
            Snap("pink_gingham", "hair_sakura_bow",   "wing_rose", ScreenId.DressUp,  3, 2, 0.48f,  0f, "hr_10_milktea_sakura_wink.png");
            Snap("lemon_print",  "hair_matcha",       "",          ScreenId.DressUp, -1, 0, 0.0f,  20f, "hr_11_milktea_matcha_34.png");
            Snap("teal_sailor",  "hair_ice_wave",     "",          ScreenId.DressUp, -1, 0, 0.0f, 160f, "hr_12_milktea_back_ice.png");

            cam.targetTexture = null;
            Object.DestroyImmediate(appGo);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(rt);
            foreach (var t in Object.FindObjectsOfType<Transform>(true))
                if (t.name.StartsWith("PaperDoll3DStudio_")) Object.DestroyImmediate(t.gameObject);
            Debug.Log("[Option B HairRecolor] 全部 12 张原版混元3D头+精准纯发换色与表情验收截图已输出至 " + outDir);
        }

        static void CaptureSet(GameDatabase db, string outDir, int w, int h, string tag)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var camGo = new GameObject("PocCaptureCam", typeof(Camera));
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Sky;
            cam.targetTexture = rt;
            camGo.transform.position = new Vector3(0f, 0f, -100f);

            var appGo = new GameObject("App");
            var app = appGo.AddComponent<App>();
            app.Boot(cam, db);
            app.Wardrobe.Wipe();
            foreach (ItemDef item in db.items)
                app.Wardrobe.Unlock(item);

            // 1) 首页：3D 招牌泳池水手裙 + 杏橙短发 + 水蓝仙翼
            app.Wardrobe.Equip(db.Find("teal_sailor"));
            app.Wardrobe.Equip(db.Find("hair_apricot"));
            app.Wardrobe.Equip(db.Find("wing_aqua"));
            app.Show(ScreenId.Home);
            RenderAll3DStages();
            foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                Debug.Log($"[3D PoC] {tag} Home stage: {st.DebugSummary()}");
            SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_01_home_3d.png"));

            if (tag == "720x1280")
            {
                // 2) 装扮页：草莓无袖裙正面（复现用户图 2，验收单根 C2 光滑流畅手臂！）
                app.Wardrobe.Equip(db.Find("strawberry"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_02_dressup_strawberry.png"));

                // 3) 装扮页：橙子背心无袖裙正面（验收无袖裸臂流畅线条！）
                app.Wardrobe.Equip(db.Find("orange_slice"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_03_dressup_orange.png"));

                // 4) 装扮页：水手裙正侧 90° + 粉格长发 + 蛋糕黑裙背面
                app.Wardrobe.Equip(db.Find("teal_sailor"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(92f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_04_dressup_side_sailor.png"));

                app.Wardrobe.Equip(db.Find("pink_gingham"));
                app.Wardrobe.Equip(db.Find("hair_milktea_long"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_05_dressup_gingham.png"));

                app.Wardrobe.Equip(db.Find("black_ribbon"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Unequip(ItemSlot.Wings);
                app.Show(ScreenId.DressUp);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(150f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_06_dressup_cake_back.png"));

                // 7) 1:1 复现用户实机黄柠檬裙截图，验收娃娃领-肩线 0 台阶顺滑过渡与盲盒手办质感！
                app.Wardrobe.Equip(db.Find("lemon_print"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.Home);
                foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, System.IO.Path.Combine(outDir, $"poc_{tag}_07_home_lemon.png"));
            }

            cam.targetTexture = null;
            Object.DestroyImmediate(appGo);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(rt);
        }

        static void RenderAll3DStages()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var st in Object.FindObjectsOfType<PaperDoll3DStage>(true))
                st.RenderNow();
            foreach (var rig in Object.FindObjectsOfType<FlyingDress3DRig>(true))
                rig.RenderNow();
        }

        static void SaveRt(Camera cam, RenderTexture rt, string path)
        {
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
