using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 3D 纸娃娃、全 3D 棋盘（BoardLod1）、雕塑道具（Props）、3D 舞台（Stages）与 CDN ArtPacks 自动导入管线：
    /// 1. Models/（含 ArtPacks 下角色/头/翅）→ Generic 骨架 + isReadable + 切线空间平滑描边法线；
    /// 2. BoardModels/、BoardLod1/、Props/、Stages/ → animationType=None + isReadable + 切线空间平滑描边法线；
    /// 3. 所有 3D 贴图强制 WeixinMiniGame ASTC_4x4 Q100（/hair_ 严禁 alphaIsTransparency + 2048px，
    ///    /expr_ alphaIsTransparency=true + 1024px，Board25D 512px Sprite，Props/Stages/Textures 512–1024px Kaiser Mipmap）；
    /// 4. 自动将 DressComicToon / DressPartMask / DressPremulUI / DressBubble3D 注册进 AlwaysIncludedShaders；
    /// 5. 提供 Phase 0 全 3D 竖切双分辨率（720×1280 & 1170×2532）实机验收截图入口。
    /// </summary>
    public class Dress3DAssetImporter : AssetPostprocessor
    {
        const string Root3D = "Assets/DressSort/Resources/Dress3D/";
        const string ArtCdnRoot = "Assets/DressSort/ArtCdn/";
        const string ArtPacksRoot = "Assets/DressSort/ArtPacks/";
        const string ModelsRoot = Root3D + "Models/";
        const string BoardModelsRoot = Root3D + "BoardModels/";
        const string BoardLod1Root = Root3D + "BoardLod1/";
        const string PropsRoot = Root3D + "Props/";
        const string StagesRoot = Root3D + "Stages/";
        const string Board25DRoot = Root3D + "Board25D/";
        const string TexturesRoot = Root3D + "Textures/";

        static bool IsRiggedModelPath(string path)
        {
            if (path.StartsWith(ModelsRoot, StringComparison.Ordinal))
                return true;
            if (path.StartsWith(ArtCdnRoot, StringComparison.Ordinal))
            {
                return path.Contains("/Heads/") || path.Contains("/Wings/") || path.Contains("/Dresses/") || path.Contains("/Models/");
            }
            if (path.StartsWith(ArtPacksRoot, StringComparison.Ordinal))
            {
                return path.Contains("/Models/") || path.Contains("/Heads/") || path.Contains("/Wings/") || path.Contains("/Dresses/");
            }
            return false;
        }

        static bool IsStaticModelPath(string path)
        {
            if (path.StartsWith(BoardModelsRoot, StringComparison.Ordinal)
                || path.StartsWith(BoardLod1Root, StringComparison.Ordinal)
                || path.StartsWith(PropsRoot, StringComparison.Ordinal)
                || path.StartsWith(StagesRoot, StringComparison.Ordinal))
                return true;
            if (path.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                || path.StartsWith(ArtPacksRoot, StringComparison.Ordinal))
            {
                return !IsRiggedModelPath(path);
            }
            return false;
        }

        static bool IsManaged3DTexturePath(string path)
        {
            return path.StartsWith(Root3D, StringComparison.Ordinal)
                || path.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                || path.StartsWith(ArtPacksRoot, StringComparison.Ordinal);
        }

        static bool IsManagedSpriteTexture(string path, out int spriteMaxSize)
        {
            if (path.StartsWith(Board25DRoot, StringComparison.Ordinal))
            {
                spriteMaxSize = 512;
                return true;
            }
            if (path.StartsWith(ArtCdnRoot, StringComparison.Ordinal))
            {
                if (path.Contains("/Board25D/") || path.EndsWith("_ui.png", StringComparison.OrdinalIgnoreCase))
                {
                    spriteMaxSize = 512;
                    return true;
                }
                if (path.EndsWith("_icon.png", StringComparison.OrdinalIgnoreCase) || path.Contains("/Icons/"))
                {
                    spriteMaxSize = 256;
                    return true;
                }
            }
            spriteMaxSize = 0;
            return false;
        }

        void OnPreprocessModel()
        {
            bool rigged = IsRiggedModelPath(assetPath);
            bool stat = !rigged && IsStaticModelPath(assetPath);
            if (!rigged && !stat)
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
            // 角色素体/母版裙/头模/翅膀必须保留 Generic 骨架与蒙皮；
            // 棋盘 LOD1 挂裙、3D 道具与 3D 舞台建筑为静态网，保持 None 省骨骼节点并利好 GPU Instancing。
            mi.animationType = rigged
                ? ModelImporterAnimationType.Generic
                : ModelImporterAnimationType.None;
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!IsRiggedModelPath(assetPath) && !IsStaticModelPath(assetPath))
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

        static void Compute3DTextureSpec(string path, out bool isAlphaMaskTex, out int expectedMaxSize, out TextureWrapMode expectedWrap)
        {
            // hair_*.png、ArtCdn/Heads/*/*_albedo.png 与 3D 裙子 *_albedo.png 的 Alpha 通道均存储「纯头发/纯主布料换色遮罩」，
            // 严禁开启 alphaIsTransparency，防止 Unity 颜色膨胀导致发色渗脸或布料色渗入纯白领结！
            bool isStarterHairMask = path.Contains("/hair_") && !path.Contains("/expr_");
            bool isArtCdnHeadMask = path.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                && path.Contains("/Heads/")
                && path.EndsWith("_albedo.png", StringComparison.OrdinalIgnoreCase);
            bool isArtCdnDressMask = path.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                && path.Contains("/Dresses/")
                && path.EndsWith("_albedo.png", StringComparison.OrdinalIgnoreCase);
            bool isDressMask = (path.Contains("/dress_") && !path.StartsWith(Board25DRoot, StringComparison.Ordinal) && !path.Contains("/Board25D/"))
                || isArtCdnDressMask;
            isAlphaMaskTex = isStarterHairMask || isArtCdnHeadMask || isDressMask;

            bool isStageOrTrim = path.StartsWith(StagesRoot, StringComparison.Ordinal)
                || path.Contains("/room_")
                || path.Contains("/board_room_")
                || path.Contains("/rack_");
            bool isPropTex = path.StartsWith(PropsRoot, StringComparison.Ordinal)
                || path.Contains("/Props/")
                || path.Contains("/prop_");
            bool hiRes = isDressMask
                || isArtCdnHeadMask
                || isStageOrTrim
                || isPropTex
                || path.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                || path.EndsWith("body_skin.png", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith("face_atlas.png", StringComparison.OrdinalIgnoreCase)
                || path.Contains("/face_")
                || path.Contains("/expr_")
                || path.Contains("/tpl_")
                || path.Contains("/wing_");
            // Unity 绝不会把 512px 源图放大到 1024px；starter 双头保 2048px，ArtCdn 全量 3D 贴图锁 1024px ASTC_4x4 Q100
            expectedMaxSize = isStarterHairMask ? 2048 : (hiRes ? 1024 : 512);
            expectedWrap = isStageOrTrim ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
        }

        void OnPreprocessTexture()
        {
            if (!IsManaged3DTexturePath(assetPath)) return;

            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = false;
            Compute3DTextureSpec(assetPath, out bool isAlphaMaskTex, out int expectedMaxSize, out TextureWrapMode expectedWrap);
            // hair_*.png 与 ArtCdn/Heads/*_albedo.png 的 Alpha 通道存储「纯头发换色遮罩 (HairMask)」，严禁开启 alphaIsTransparency，
            // 否则 Unity 导入器会对 alpha=0 的脸部像素执行 RGB 颜色膨胀导致发色渗脸！
            ti.alphaIsTransparency = !isAlphaMaskTex;
            ti.filterMode = FilterMode.Bilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;

            if (IsManagedSpriteTexture(assetPath, out int spriteMaxSize))
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spritePixelsPerUnit = 100f;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = spriteMaxSize;
                var ts = new TextureImporterSettings();
                ti.ReadTextureSettings(ts);
                ts.spriteMeshType = SpriteMeshType.FullRect;
                ti.SetTextureSettings(ts);
            }
            else if (assetPath.StartsWith(TexturesRoot, StringComparison.Ordinal)
                || assetPath.StartsWith(PropsRoot, StringComparison.Ordinal)
                || assetPath.StartsWith(StagesRoot, StringComparison.Ordinal)
                || assetPath.StartsWith(ArtCdnRoot, StringComparison.Ordinal)
                || assetPath.StartsWith(ArtPacksRoot, StringComparison.Ordinal))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                // 3D 模型贴图启用 Kaiser 三线性 Mipmap + 4x 各向异性过滤：
                // 彻底消除缩放到手机屏幕后水手双杠/眼睛睫毛/波点/衣柜线脚的跳采样断线与发糊！
                ti.mipmapEnabled = true;
                ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                ti.maxTextureSize = expectedMaxSize;
                ti.wrapMode = expectedWrap;
            }

            // 微信小游戏强制 ASTC 4x4 质量 100（绝不掉到 ASTC 6x6/8x8 导致真机五官和衣裙发糊！）
            var wx = ti.GetPlatformTextureSettings("WeixinMiniGame");
            wx.overridden = true;
            wx.maxTextureSize = ti.maxTextureSize;
            wx.format = TextureImporterFormat.ASTC_4x4;
            wx.textureCompression = TextureImporterCompression.CompressedHQ;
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
                Root3D + "Shaders/DressBubble3D.shader",
                Root3D + "Shaders/DressComicToonWorld3D.shader",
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
            EnsureBoard25DImportSettings();
            EnsureArtCdnImportSettings();
            SpriteImportSettings.EnsureUi3DCoreAtlas();
            SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget);
        }

        [MenuItem("一裙又一裙/CDN 资源/校准 ArtCdn 全量模型与贴图导入 (ASTC 4x4 Q100)", priority = 52)]
        public static void EnsureArtCdnImportSettings()
        {
            string artCdnDir = ArtCdnRoot.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(artCdnDir)) return;

            int modelFixed = 0;
            string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { artCdnDir });
            foreach (string guid in modelGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) continue;

                ModelImporterAnimationType expectedAnim = IsRiggedModelPath(path)
                    ? ModelImporterAnimationType.Generic
                    : ModelImporterAnimationType.None;
                if (mi.animationType != expectedAnim
                    || !mi.isReadable
                    || mi.materialImportMode != ModelImporterMaterialImportMode.None
                    || mi.importNormals != ModelImporterNormals.Import)
                {
                    mi.animationType = expectedAnim;
                    mi.isReadable = true;
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.importNormals = ModelImporterNormals.Import;
                    mi.importTangents = ModelImporterTangents.None;
                    mi.SaveAndReimport();
                    modelFixed++;
                }
            }

            int texFixed = 0;
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { artCdnDir });
            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;

                var wx = ti.GetPlatformTextureSettings("WeixinMiniGame");
                if (IsManagedSpriteTexture(path, out int spriteMaxSize))
                {
                    var ts = new TextureImporterSettings();
                    ti.ReadTextureSettings(ts);
                    bool mismatch = ti.textureType != TextureImporterType.Sprite
                        || ti.spriteImportMode != SpriteImportMode.Single
                        || ts.spriteMeshType != SpriteMeshType.FullRect
                        || !ti.sRGBTexture
                        || !ti.alphaIsTransparency
                        || ti.mipmapEnabled
                        || ti.filterMode != FilterMode.Bilinear
                        || ti.wrapMode != TextureWrapMode.Clamp
                        || ti.maxTextureSize != spriteMaxSize
                        || !wx.overridden
                        || wx.format != TextureImporterFormat.ASTC_4x4
                        || wx.compressionQuality != 100
                        || wx.maxTextureSize != spriteMaxSize;
                    if (!mismatch) continue;

                    ti.textureType = TextureImporterType.Sprite;
                    ti.spriteImportMode = SpriteImportMode.Single;
                    ti.spritePixelsPerUnit = 100f;
                    ti.sRGBTexture = true;
                    ti.alphaIsTransparency = true;
                    ti.mipmapEnabled = false;
                    ti.filterMode = FilterMode.Bilinear;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.maxTextureSize = spriteMaxSize;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.ReadTextureSettings(ts);
                    ts.spriteMeshType = SpriteMeshType.FullRect;
                    ti.SetTextureSettings(ts);

                    wx.overridden = true;
                    wx.maxTextureSize = spriteMaxSize;
                    wx.format = TextureImporterFormat.ASTC_4x4;
                    wx.textureCompression = TextureImporterCompression.CompressedHQ;
                    wx.compressionQuality = 100;
                    ti.SetPlatformTextureSettings(wx);
                    ti.SaveAndReimport();
                    texFixed++;
                }
                else
                {
                    Compute3DTextureSpec(path, out bool isAlphaMask, out int expectedMaxSize, out TextureWrapMode expectedWrap);
                    bool expectedAlphaTrans = !isAlphaMask;
                    bool mismatch = ti.textureType != TextureImporterType.Default
                        || !ti.sRGBTexture
                        || ti.alphaIsTransparency != expectedAlphaTrans
                        || !ti.mipmapEnabled
                        || ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter
                        || ti.filterMode != FilterMode.Trilinear
                        || ti.anisoLevel != 4
                        || ti.maxTextureSize != expectedMaxSize
                        || ti.wrapMode != expectedWrap
                        || !wx.overridden
                        || wx.format != TextureImporterFormat.ASTC_4x4
                        || wx.compressionQuality != 100
                        || wx.maxTextureSize != expectedMaxSize;
                    if (!mismatch) continue;

                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = true;
                    ti.alphaIsTransparency = expectedAlphaTrans;
                    ti.mipmapEnabled = true;
                    ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                    ti.filterMode = FilterMode.Trilinear;
                    ti.anisoLevel = 4;
                    ti.maxTextureSize = expectedMaxSize;
                    ti.wrapMode = expectedWrap;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;

                    wx.overridden = true;
                    wx.maxTextureSize = expectedMaxSize;
                    wx.format = TextureImporterFormat.ASTC_4x4;
                    wx.textureCompression = TextureImporterCompression.CompressedHQ;
                    wx.compressionQuality = 100;
                    ti.SetPlatformTextureSettings(wx);
                    ti.SaveAndReimport();
                    texFixed++;
                }
            }

            if (modelFixed > 0 || texFixed > 0)
                Debug.Log($"[ArtCdn Importer] 已自动校准 {modelFixed}/{modelGuids.Length} 个 FBX 与 {texFixed}/{texGuids.Length} 张贴图（WeixinMiniGame ASTC_4x4 Q100 / HairMask Alpha / Sprite Mip=0）");
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/校准 Board25D 精灵导入 (512 ASTC 4x4)", priority = 46)]
        public static void EnsureBoard25DImportSettings()
        {
            string board25DDir = Board25DRoot.TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(board25DDir)) return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { board25DDir });
            int reimported = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;

                var ts = new TextureImporterSettings();
                ti.ReadTextureSettings(ts);
                var wx = ti.GetPlatformTextureSettings("WeixinMiniGame");

                bool mismatch = ti.textureType != TextureImporterType.Sprite
                    || ti.spriteImportMode != SpriteImportMode.Single
                    || ts.spriteMeshType != SpriteMeshType.FullRect
                    || !ti.sRGBTexture
                    || !ti.alphaIsTransparency
                    || ti.mipmapEnabled
                    || ti.filterMode != FilterMode.Bilinear
                    || ti.wrapMode != TextureWrapMode.Clamp
                    || ti.maxTextureSize != 512
                    || !wx.overridden
                    || wx.format != TextureImporterFormat.ASTC_4x4
                    || wx.compressionQuality != 100
                    || wx.maxTextureSize != 512;

                if (!mismatch) continue;

                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.spritePixelsPerUnit = 100f;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.ReadTextureSettings(ts);
                ts.spriteMeshType = SpriteMeshType.FullRect;
                ti.SetTextureSettings(ts);

                wx.overridden = true;
                wx.maxTextureSize = 512;
                wx.format = TextureImporterFormat.ASTC_4x4;
                wx.textureCompression = TextureImporterCompression.CompressedHQ;
                wx.compressionQuality = 100;
                ti.SetPlatformTextureSettings(wx);
                ti.SaveAndReimport();
                reimported++;
            }
            if (reimported > 0)
                Debug.Log($"[Board25D Importer] 已自动校准 {reimported}/{guids.Length} 张 Board25D 精灵（Sprite/Single/FullRect/mip=false/512/WeixinMiniGame ASTC_4x4 Q100）");
        }

        static void EnsureHairMaskImportSettings()
        {
            var searchDirs = new List<string>();
            AddIfValidFolder(searchDirs, TexturesRoot.TrimEnd('/'));
            AddIfValidFolder(searchDirs, PropsRoot.TrimEnd('/'));
            AddIfValidFolder(searchDirs, StagesRoot.TrimEnd('/'));
            AddIfValidFolder(searchDirs, ArtPacksRoot.TrimEnd('/'));
            if (searchDirs.Count == 0) return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", searchDirs.ToArray());
            int reimported = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;

                Compute3DTextureSpec(path, out bool isHairMask, out int expectedMaxSize, out TextureWrapMode expectedWrap);
                bool expectedAlphaTrans = !isHairMask;
                var wx = ti.GetPlatformTextureSettings("WeixinMiniGame");
                bool mismatch = ti.textureType != TextureImporterType.Default
                    || !ti.sRGBTexture
                    || ti.alphaIsTransparency != expectedAlphaTrans
                    || !ti.mipmapEnabled
                    || ti.mipmapFilter != TextureImporterMipFilter.KaiserFilter
                    || ti.filterMode != FilterMode.Trilinear
                    || ti.anisoLevel != 4
                    || ti.maxTextureSize != expectedMaxSize
                    || ti.wrapMode != expectedWrap
                    || !wx.overridden
                    || wx.format != TextureImporterFormat.ASTC_4x4
                    || wx.compressionQuality != 100
                    || wx.maxTextureSize != expectedMaxSize;

                if (!mismatch) continue;

                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaIsTransparency = expectedAlphaTrans;
                ti.mipmapEnabled = true;
                ti.mipmapFilter = TextureImporterMipFilter.KaiserFilter;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                ti.maxTextureSize = expectedMaxSize;
                ti.wrapMode = expectedWrap;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                wx.overridden = true;
                wx.maxTextureSize = expectedMaxSize;
                wx.format = TextureImporterFormat.ASTC_4x4;
                wx.compressionQuality = 100;
                ti.SetPlatformTextureSettings(wx);
                ti.SaveAndReimport();
                reimported++;
            }
            if (reimported > 0)
                Debug.Log($"[3D Importer] 已自动校准 {reimported} 张 3D 贴图（Default/KaiserMip/Wrap/MaxSize/ASTC_4x4 Q100）");
        }

        static void EnsureModelsImportedWithRig()
        {
            int reimported = 0;
            if (AssetDatabase.IsValidFolder(ModelsRoot.TrimEnd('/')))
            {
                string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsRoot.TrimEnd('/') });
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (mi != null && (mi.animationType != ModelImporterAnimationType.Generic || !mi.isReadable))
                    {
                        mi.animationType = ModelImporterAnimationType.Generic;
                        mi.isReadable = true;
                        mi.SaveAndReimport();
                        reimported++;
                    }
                }
            }

            var staticDirs = new List<string>();
            AddIfValidFolder(staticDirs, BoardModelsRoot.TrimEnd('/'));
            AddIfValidFolder(staticDirs, BoardLod1Root.TrimEnd('/'));
            AddIfValidFolder(staticDirs, PropsRoot.TrimEnd('/'));
            AddIfValidFolder(staticDirs, StagesRoot.TrimEnd('/'));
            if (staticDirs.Count > 0)
            {
                string[] guids = AssetDatabase.FindAssets("t:Model", staticDirs.ToArray());
                foreach (string guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                    if (mi != null && (mi.animationType != ModelImporterAnimationType.None || !mi.isReadable
                        || mi.materialImportMode != ModelImporterMaterialImportMode.None))
                    {
                        mi.animationType = ModelImporterAnimationType.None;
                        mi.isReadable = true;
                        mi.materialImportMode = ModelImporterMaterialImportMode.None;
                        mi.SaveAndReimport();
                        reimported++;
                    }
                }
            }

            if (reimported > 0)
                Debug.Log($"[3D Importer] 已自动校准 {reimported} 个 3D FBX 模型导入配置");
        }

        static void AddIfValidFolder(List<string> list, string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                list.Add(folder);
        }

        // ============================================================ Phase 0 全 3D 竖切双分辨率验收截图

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成 Phase 0 全 3D 竖切双分辨率验收截图", priority = 44)]
        public static void CapturePhase0VerticalSliceScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            SpriteImportSettings.EnsureUi3DCoreAtlas();
            SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            SpriteAtlas uiAtlas = Resources.Load<SpriteAtlas>("Atlases/Ui3DCore")
                ?? AssetDatabase.LoadAssetAtPath<SpriteAtlas>(SpriteImportSettings.Ui3DAtlasPath);
            Sprite[] board25DSprites = Resources.LoadAll<Sprite>("Dress3D/Board25D");
            Debug.Log($"[Phase 0 QA] Ui3DCore.spriteatlas spriteCount = {(uiAtlas != null ? uiAtlas.spriteCount : 0)} (Mode={EditorSettings.spritePackerMode}), Board25D sprites = {(board25DSprites != null ? board25DSprites.Length : 0)}");

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "tmp", "phase0_shots");
            Directory.CreateDirectory(outDir);

            CapturePhase0Set(outDir, 720, 1280, "720x1280");
            CapturePhase0Set(outDir, 1170, 2532, "1170x2532");
            Debug.Log("[Phase 0 QA] 全部双分辨率全 3D 竖切验收截图已保存至 " + outDir);
        }

        static void CapturePhase0Set(string outDir, int w, int h, string tag)
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);

            // 必须在 NewScene(EmptyScene, Single) 之后加载 GameDatabase，防止切换空场景将其卸载置空！
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            if (db == null)
            {
                Debug.LogError($"[Phase 0 QA] ({tag}) 未找到 Assets/DressSort/Data/GameDatabase.asset");
                return;
            }

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            rt.Create();

            var camGo = new GameObject("Phase0CaptureCam", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.orthographic = false;
            cam.fieldOfView = 27f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.97f, 0.94f, 0.92f, 1f);
            cam.targetTexture = rt;
            cam.allowMSAA = true;
            cam.allowHDR = false;

            var appGo = new GameObject("App");
            var app = appGo.AddComponent<App>();
            app.Boot(cam, db);
            app.Wardrobe.Wipe();
            foreach (ItemDef item in db.items)
                app.Wardrobe.Unlock(item);

            // 默认穿戴招牌套（泳池水手裙 + 杏橙短发 + 水蓝仙翼）
            app.Wardrobe.Equip(db.Find("teal_sailor"));
            app.Wardrobe.Equip(db.Find("hair_apricot"));
            app.Wardrobe.Equip(db.Find("wing_aqua"));

            // 1) Home 3D 精品屋 — Mode B（已锁定默认高性能模式：直入 3D 世界 + 平滑切线 Inverted-Hull，0 RT 显存）
            InvokeHeroRenderMode(true);
            app.Show(ScreenId.Home);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_02_home_modeB_direct3d.png"));

            // 2) DressUp 3D 精品屋平滑推镜视角（默认 Mode B）
            app.Show(ScreenId.DressUp);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_03_dressup_boutique.png"));

            // 3) Home 3D 精品屋 — Mode A（Option B 同步透视 RT 对照保留）
            app.Show(ScreenId.Home);
            InvokeHeroRenderMode(false);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_01_home_modeA_optionB.png"));

            // 恢复锁定默认 Mode B
            InvokeHeroRenderMode(true);

            // 4) Level 1 全 3D 精品衣柜：待机态 / 拖拽悬停态 / 清列连击特效态
            EnterGameLevelForCapture(app, 1);
            InvokeBoardDragPreview(app, -1);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_04_game_lv01_idle.png"));

            InvokeBoardDragPreview(app, 1);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_05_game_lv01_drag_hover.png"));

            InvokeBoardDragPreview(app, -1);
            InvokeBoardClearFx(app, 0);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_06_game_lv01_combo_fx.png"));

            // 4b) Level 7 真实手机微信截图 1:1 对比验收（含包裹 + 多色胖萌 3D 迷你裙 + 暖木精品衣柜）
            EnterGameLevelForCapture(app, 7);
            FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_04b_game_lv07_real_compare.png"));

            // 5) 5 大核心 3D 机制验收（Lv 6 包裹 / Lv 11 防尘罩 / Lv 14 专属气泡 / Lv 19 金锁+翼钥 / Lv 23 闹钟）
            int[] mechLevels = { 6, 11, 14, 19, 23 };
            string[] mechTags = { "07_game_lv06_parcels", "08_game_lv11_dustcover", "09_game_lv14_bubble", "10_game_lv19_lock_key", "11_game_lv23_alarm" };
            for (int i = 0; i < mechLevels.Length; i++)
            {
                EnterGameLevelForCapture(app, mechLevels[i]);
                FlushAndSnap(app, cam, rt, Path.Combine(outDir, $"p0_{tag}_{mechTags[i]}.png"));
            }

            // 清理全部临时对象与离屏舞台，避免分辨率间残留
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(appGo);
            UnityEngine.Object.DestroyImmediate(camGo);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            CleanupTempStudios();
        }

        static void EnterGameLevelForCapture(App app, int levelIndex)
        {
            LevelDef lv = app.LevelAt(levelIndex);
            if (lv == null)
            {
                Debug.LogWarning($"[Phase 0 QA] 无法加载第 {levelIndex} 关 LevelDef");
                return;
            }
            app.CurrentLevel = lv;
            app.Show(ScreenId.Game);
        }

        static void FlushAndSnap(App app, Camera cam, RenderTexture rt, string path)
        {
            Canvas.ForceUpdateCanvases();
            InvokeAppFlushRender3D(app);
            RenderAll3DStages();
            Canvas.ForceUpdateCanvases();
            SaveRt(cam, rt, path);
        }

        static void InvokeAppFlushRender3D(App app)
        {
            if (app == null) return;
            MethodInfo m = typeof(App).GetMethod("FlushRender3D", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (m != null)
                m.Invoke(app, null);
        }

        static void InvokeHeroRenderMode(bool directWorld)
        {
            Type heroType = FindRuntimeType("DressSort.HeroStageSingleton");
            if (heroType == null) return;

            PropertyInfo staticProp = heroType.GetProperty("UseDirectWorldMode", BindingFlags.Public | BindingFlags.Static);
            if (staticProp != null && staticProp.CanWrite)
                staticProp.SetValue(null, directWorld);
            else
            {
                FieldInfo staticField = heroType.GetField("UseDirectWorldMode", BindingFlags.Public | BindingFlags.Static);
                if (staticField != null) staticField.SetValue(null, directWorld);
            }

            MethodInfo staticSet = heroType.GetMethod("SetRenderMode", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(bool) }, null);
            if (staticSet != null)
            {
                staticSet.Invoke(null, new object[] { directWorld });
                return;
            }

            PropertyInfo instProp = heroType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            object inst = instProp != null ? instProp.GetValue(null) : UnityEngine.Object.FindObjectOfType(heroType, true);
            if (inst != null)
            {
                MethodInfo dbg = heroType.GetMethod("DebugSetHeroRenderMode", BindingFlags.Public | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
                if (dbg != null) dbg.Invoke(inst, new object[] { directWorld });
            }
        }

        static object FindBoard3DStage(App app)
        {
            Type boardType = FindRuntimeType("DressSort.Board3DStage");
            if (boardType == null) return null;

            GamePanel gp = app != null ? app.PanelOf<GamePanel>(ScreenId.Game) : null;
            if (gp != null)
            {
                PropertyInfo stageProp = typeof(GamePanel).GetProperty("Stage3D", BindingFlags.Public | BindingFlags.Instance);
                object fromPanel = stageProp != null ? stageProp.GetValue(gp) : null;
                if (fromPanel != null) return fromPanel;
            }

            PropertyInfo activeProp = boardType.GetProperty("Active", BindingFlags.Public | BindingFlags.Static);
            object active = activeProp != null ? activeProp.GetValue(null) : null;
            return active ?? UnityEngine.Object.FindObjectOfType(boardType, true);
        }

        static BoardView FindActiveBoardView(GamePanel gp)
        {
            if (gp != null)
            {
                var inPanel = gp.GetComponentInChildren<BoardView>(true);
                if (inPanel != null && inPanel.gameObject.activeInHierarchy)
                    return inPanel;

                const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                foreach (PropertyInfo p in typeof(GamePanel).GetProperties(Flags))
                {
                    if (p.PropertyType == typeof(BoardView) && p.GetIndexParameters().Length == 0)
                    {
                        var v = p.GetValue(gp) as BoardView;
                        if (v != null && v.gameObject.activeInHierarchy) return v;
                    }
                }
                foreach (FieldInfo f in typeof(GamePanel).GetFields(Flags))
                {
                    if (f.FieldType == typeof(BoardView))
                    {
                        var v = f.GetValue(gp) as BoardView;
                        if (v != null && v.gameObject.activeInHierarchy) return v;
                    }
                }
            }
            foreach (var v in UnityEngine.Object.FindObjectsOfType<BoardView>(false))
            {
                if (v != null && v.gameObject.activeInHierarchy)
                    return v;
            }
            return null;
        }

        static bool TryInvokeBoardDebugMethod(App app, string methodName, int colIndex)
        {
            const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            GamePanel gp = app != null ? app.PanelOf<GamePanel>(ScreenId.Game) : null;

            // 1. 优先尝试 GamePanel 暴露的调试入口（兼容 BoardView / Board3DStage 任意底层）
            if (gp != null)
            {
                MethodInfo gpMethod = typeof(GamePanel).GetMethod(methodName, Flags, null, new[] { typeof(int) }, null);
                if (gpMethod != null)
                {
                    gpMethod.Invoke(gp, new object[] { colIndex });
                    return true;
                }
            }

            // 2. 尝试激活中的 BoardView（Phase 0.6 2.5D 柔雾陶泥工作室渲染模式）
            BoardView bv = FindActiveBoardView(gp);
            if (bv != null)
            {
                MethodInfo bvMethod = typeof(BoardView).GetMethod(methodName, Flags, null, new[] { typeof(int) }, null);
                if (bvMethod != null)
                {
                    bvMethod.Invoke(bv, new object[] { colIndex });
                    return true;
                }
            }

            // 3. 回退到 Board3DStage（兼容 3D 棋盘模式）
            object stage = FindBoard3DStage(app);
            if (stage != null)
            {
                MethodInfo stMethod = stage.GetType().GetMethod(methodName, Flags, null, new[] { typeof(int) }, null);
                if (stMethod != null)
                {
                    stMethod.Invoke(stage, new object[] { colIndex });
                    return true;
                }
            }
            return false;
        }

        static void InvokeBoardDragPreview(App app, int colIndex)
        {
            TryInvokeBoardDebugMethod(app, "DebugSetDragPreview", colIndex);
        }

        static void InvokeBoardClearFx(App app, int colIndex)
        {
            TryInvokeBoardDebugMethod(app, "DebugTriggerColumnClearFx", colIndex);
        }

        static Type FindRuntimeType(string fullName)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        static void CleanupTempStudios()
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>(true))
            {
                if (t == null || t.parent != null) continue;
                string n = t.name;
                if (n.StartsWith("PaperDoll3DStudio_", StringComparison.Ordinal)
                    || n.StartsWith("FlyingDress3DStudio", StringComparison.Ordinal)
                    || n.StartsWith("HeroStageSingleton", StringComparison.Ordinal)
                    || n.StartsWith("Board3DStage", StringComparison.Ordinal)
                    || n.StartsWith("CameraDirector3D", StringComparison.Ordinal))
                {
                    UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
            }
        }

        // ============================================================ 既有 PoC / 表情 / 换色验收截图

        /// <summary>
        /// 离线/UnityMCP 双分辨率 PoC 实机截图验收入口（同时验证 3D 纸娃娃换装、360° 旋转与 2.5D 棋盘+3D 手持裙）。
        /// </summary>
        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成双分辨率 PoC 实机验收截图", priority = 41)]
        public static void CapturePocScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "tmp", "poc3d_shots");
            Directory.CreateDirectory(outDir);

            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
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

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "tmp", "anim_expr_shots");
            Directory.CreateDirectory(outDir);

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
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.DebugSetPoseAndExpression(expr, fl, prog, clk, yaw);
                SaveRt(cam, rt, Path.Combine(outDir, file));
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
            UnityEngine.Object.DestroyImmediate(appGo);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(rt);
            CleanupTempStudios();
            Debug.Log("[3D Anim/Expr] 全部 11 张自然微动作与动态表情验收图已保存至 " + outDir);
        }

        [MenuItem("一裙又一裙/3D 纸娃娃 PoC/生成方案B原版头+多发色与表情验收截图", priority = 43)]
        public static void CaptureHairRecolorScreenshots()
        {
            RegisterShadersInGraphicsSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "tmp", "hair_recolor_shots");
            Directory.CreateDirectory(outDir);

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
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.DebugSetPoseAndExpression(expr, fl, prog, 0.50f, yaw);
                SaveRt(cam, rt, Path.Combine(outDir, file));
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
            UnityEngine.Object.DestroyImmediate(appGo);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(rt);
            CleanupTempStudios();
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
            foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                Debug.Log($"[3D PoC] {tag} Home stage: {st.DebugSummary()}");
            SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_01_home_3d.png"));

            if (tag == "720x1280")
            {
                app.Wardrobe.Equip(db.Find("strawberry"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_02_dressup_strawberry.png"));

                app.Wardrobe.Equip(db.Find("orange_slice"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_03_dressup_orange.png"));

                app.Wardrobe.Equip(db.Find("teal_sailor"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(92f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_04_dressup_side_sailor.png"));

                app.Wardrobe.Equip(db.Find("pink_gingham"));
                app.Wardrobe.Equip(db.Find("hair_milktea_long"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.DressUp);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_05_dressup_gingham.png"));

                app.Wardrobe.Equip(db.Find("black_ribbon"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Unequip(ItemSlot.Wings);
                app.Show(ScreenId.DressUp);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(150f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_06_dressup_cake_back.png"));

                app.Wardrobe.Equip(db.Find("lemon_print"));
                app.Wardrobe.Equip(db.Find("hair_apricot"));
                app.Wardrobe.Equip(db.Find("wing_rose"));
                app.Show(ScreenId.Home);
                foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                    st.SetYaw(0f);
                RenderAll3DStages();
                SaveRt(cam, rt, Path.Combine(outDir, $"poc_{tag}_07_home_lemon.png"));
            }

            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(appGo);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(rt);
            CleanupTempStudios();
        }

        static void RenderAll3DStages()
        {
            Canvas.ForceUpdateCanvases();
            foreach (var st in UnityEngine.Object.FindObjectsOfType<PaperDoll3DStage>(true))
                st.RenderNow();
            foreach (var rig in UnityEngine.Object.FindObjectsOfType<FlyingDress3DRig>(true))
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
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
