using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    /// <summary>按需分发发型、背饰与穿戴裙装。棋盘和衣橱图标只用本地图集。</summary>
    public static class ArtPackBuilder
    {
        public const string ArtCdnRoot = "Assets/DressSort/ArtCdn";
        public const string StageDirRel = "Library/ArtPackBuildStage";
        public const string CdnPacksRel = "Library/CdnOut/StreamingAssets/ArtPacks";
        /// <summary>影子工程回传镜像目录（与 wechat-minigame/minigame 平级，绝不进微信代码包，但会被影子导出自动 rsync 回主仓供 upload_cdn.py 上传！）。</summary>
        public const string ShadowMirrorRel = "wechat-minigame/cdn_artpacks";
        public const string PublicBaseUrl =
            "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/ArtPacks/";

        [Serializable]
        public class PackEntry
        {
            public string id;
            public string file;
            public string md5;
            public long bytes;
            public string[] assets;
        }

        [Serializable]
        public class ManifestDoc
        {
            public int version = 3;
            public string baseUrl = PublicBaseUrl;
            public string generatedUtc;
            public PackEntry[] packs;
        }

        [MenuItem("一裙又一裙/CDN 资源/构建 ArtPacks AssetBundles (LZ4 + MD5)", priority = 50)]
        public static void BuildAllArtPacks()
        {
            // 硬门禁：严禁把任何 ArtCdn 目录放进 Resources/
            if (AssetDatabase.IsValidFolder("Assets/DressSort/Resources/ArtCdn"))
                throw new InvalidOperationException("[ArtPackBuilder] 检测到 Assets/DressSort/Resources/ArtCdn！严禁将 CDN 资产放进 Resources/，请移回 Assets/DressSort/ArtCdn！");

            // 先统一校准全部 ArtCdn 模型与贴图导入配置（ASTC_4x4 Q100、HairMask Alpha）
            Dress3DAssetImporter.EnsureArtCdnImportSettings();

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string stageDir = Path.Combine(projectRoot, StageDirRel);
            string outDir = Path.Combine(projectRoot, CdnPacksRel);
            Directory.CreateDirectory(outDir);

            List<AssetBundleBuild> builds = CollectBuilds(out Dictionary<string, string[]> packAssetMap);
            if (builds.Count == 0)
            {
                throw new InvalidDataException("未生成任何 3D 穿戴分包，请核对 ArtCdn。");
            }

            if (Directory.Exists(stageDir))
                Directory.Delete(stageDir, true);
            Directory.CreateDirectory(stageDir);

            BuildTarget target = ResolveWeixinBuildTarget();
            BuildAssetBundleOptions opts = BuildAssetBundleOptions.ChunkBasedCompression
                | BuildAssetBundleOptions.StrictMode;

            Debug.Log($"[ArtPackBuilder] 开始构建 {builds.Count} 个 LZ4 ArtPacks（目标平台：{target}）...");
            AssetBundleManifest unityManifest = BuildPipeline.BuildAssetBundles(
                stageDir, builds.ToArray(), opts, target);

            if (unityManifest == null)
                throw new InvalidOperationException("[ArtPackBuilder] BuildPipeline.BuildAssetBundles 失败，返回 null！");

            // 清理输出目录旧 bundle，只保留本轮最新带 32 位 MD5 哈希的产物
            foreach (string oldFile in Directory.GetFiles(outDir, "*.bundle"))
                File.Delete(oldFile);

            string[] builtNames = unityManifest.GetAllAssetBundles();
            Array.Sort(builtNames, StringComparer.Ordinal);

            var entries = new List<PackEntry>(builtNames.Length);
            long totalBytes = 0;
            foreach (string bundleName in builtNames)
            {
                string srcPath = Path.Combine(stageDir, bundleName);
                if (!File.Exists(srcPath))
                {
                    throw new FileNotFoundException("3D 穿戴分包构建产物缺失", srcPath);
                }

                byte[] raw = File.ReadAllBytes(srcPath);
                string md5 = ComputeMd5Hex(raw);
                string packId = bundleName.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase)
                    ? bundleName.Substring(0, bundleName.Length - ".bundle".Length)
                    : bundleName;
                string hashedFile = $"{packId}_{md5}.bundle";
                string dstPath = Path.Combine(outDir, hashedFile);
                File.WriteAllBytes(dstPath, raw);
                totalBytes += raw.Length;

                packAssetMap.TryGetValue(packId, out string[] assetList);
                entries.Add(new PackEntry
                {
                    id = packId,
                    file = hashedFile,
                    md5 = md5,
                    bytes = raw.Length,
                    assets = assetList ?? Array.Empty<string>(),
                });
                Debug.Log($"[ArtPackBuilder]  + {hashedFile} ({raw.Length / 1024f:F1} KB, {(assetList != null ? assetList.Length : 0)} assets)");
            }

            var doc = new ManifestDoc
            {
                version = 3,
                baseUrl = PublicBaseUrl,
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                packs = entries.ToArray(),
            };
            string manifestPath = Path.Combine(outDir, "ArtPackManifest.json");
            File.WriteAllText(manifestPath, JsonUtility.ToJson(doc, true) + "\n", new UTF8Encoding(false));

            MirrorArtPacksForShadowExport(outDir, Path.Combine(projectRoot, ShadowMirrorRel));
            Debug.Log($"[ArtPackBuilder] 完成！共 {entries.Count} 个 ArtPacks，总计 {totalBytes / (1024f * 1024f):F2} MiB → {outDir}");
        }

        public static void SyncShadowMirror()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string srcDir = Path.Combine(projectRoot, CdnPacksRel);
            if (!Directory.Exists(srcDir)) return;
            MirrorArtPacksForShadowExport(srcDir, Path.Combine(projectRoot, ShadowMirrorRel));
        }

        static void MirrorArtPacksForShadowExport(string srcDir, string mirrorDir)
        {
            Directory.CreateDirectory(mirrorDir);
            foreach (string old in Directory.GetFiles(mirrorDir, "*.bundle"))
                File.Delete(old);
            foreach (string f in Directory.GetFiles(srcDir, "*.bundle"))
                File.Copy(f, Path.Combine(mirrorDir, Path.GetFileName(f)), true);
            string manifestSrc = Path.Combine(srcDir, "ArtPackManifest.json");
            if (File.Exists(manifestSrc))
                File.Copy(manifestSrc, Path.Combine(mirrorDir, "ArtPackManifest.json"), true);
        }

        [MenuItem("一裙又一裙/CDN 资源/预检 ArtPacks 源目录与分包清单", priority = 51)]
        public static void InspectArtPacksSources()
        {
            List<AssetBundleBuild> builds = CollectBuilds(out Dictionary<string, string[]> map);
            if (builds.Count == 0)
            {
                Debug.Log($"[ArtPackBuilder] {ArtCdnRoot} 当前无待打包资产（0 packs）。");
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"[ArtPackBuilder] 扫描到 {builds.Count} 个待打包 ArtPacks：");
            var keys = new List<string>(map.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (string k in keys)
                sb.AppendLine($"  - {k}: {map[k].Length} assets");
            Debug.Log(sb.ToString());
        }

        static List<AssetBundleBuild> CollectBuilds(out Dictionary<string, string[]> packAssetMap)
        {
            var packBuckets = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            var globalSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddAsset(string packId, string assetPath)
            {
                if (string.IsNullOrEmpty(packId) || string.IsNullOrEmpty(assetPath)) return;
                if (!globalSeen.Add(assetPath))
                {
                    Debug.LogWarning($"[ArtPackBuilder] 跳过重复归属资产（已分配给其他分包）：{assetPath}");
                    return;
                }
                if (!packBuckets.TryGetValue(packId, out List<string> list))
                {
                    list = new List<string>();
                    packBuckets[packId] = list;
                }
                list.Add(assetPath);
            }

            // 1. Phase 1 主目录：Assets/DressSort/ArtCdn/
            if (AssetDatabase.IsValidFolder(ArtCdnRoot))
            {
                // 1a) 10 新头模：每个头独立打成一个小包 <headId>
                string headsRoot = ArtCdnRoot + "/Heads";
                if (AssetDatabase.IsValidFolder(headsRoot))
                {
                    foreach (string subDir in SortedSubFolders(headsRoot))
                    {
                        string headId = Path.GetFileName(subDir).ToLowerInvariant();
                        if (ShouldSkipFolderName(headId)) continue;
                        foreach (string ap in FindPackableAssets(subDir))
                        {
                            if (IsUiIconAsset(ap)) continue;
                            AddAsset(headId, ap);
                        }
                    }
                }

                // Regular wings and Studio wings are independently requested.
                // Keep each FBX and its polish palette together in the same pack.
                string wingsRoot = ArtCdnRoot + "/Wings";
                if (AssetDatabase.IsValidFolder(wingsRoot))
                {
                    foreach (string subDir in SortedSubFolders(wingsRoot))
                    {
                        string wingId = Path.GetFileName(subDir).ToLowerInvariant();
                        if (ShouldSkipFolderName(wingId)) continue;
                        string pack = ArtPackLoader.WingPack(wingId);
                        foreach (string ap in FindPackableAssets(subDir))
                            if (!IsUiIconAsset(ap)) AddAsset(pack, ap);
                    }
                }

                // 1c) 6 新混元裙轮廓 → dresses_wave2
                string dressesRoot = ArtCdnRoot + "/Dresses";
                if (AssetDatabase.IsValidFolder(dressesRoot))
                {
                    // Bound the size of a cold try-on download. CollectBuilds sorts paths
                    // and the manifest supplies the exact asset-to-pack mapping.
                    int tailored = 0;
                    foreach (string ap in FindPackableAssets(dressesRoot))
                    {
                        if (IsUiIconAsset(ap)) continue;
                        if (ap.StartsWith(dressesRoot + "/Atelier/", StringComparison.Ordinal))
                            AddAsset("atelier_" + (tailored++ / 8).ToString("D2"), ap);
                        else
                            AddAsset(ArtPackLoader.PackDressesWave2, ap);
                    }
                }

            }

            var result = new List<AssetBundleBuild>(packBuckets.Count);
            packAssetMap = new Dictionary<string, string[]>(StringComparer.Ordinal);
            var sortedPackIds = new List<string>(packBuckets.Keys);
            sortedPackIds.Sort(StringComparer.Ordinal);
            foreach (string packId in sortedPackIds)
            {
                List<string> assets = packBuckets[packId];
                if (assets.Count == 0) continue;
                assets.Sort(StringComparer.Ordinal);
                string[] arr = assets.ToArray();
                packAssetMap[packId] = arr;
                result.Add(new AssetBundleBuild
                {
                    assetBundleName = packId,
                    assetNames = arr,
                });
            }
            return result;
        }

        static bool IsUiIconAsset(string assetPath) =>
            assetPath.EndsWith("_icon.png", StringComparison.OrdinalIgnoreCase);

        static bool ShouldSkipFolderName(string folderName) =>
            string.IsNullOrEmpty(folderName) || folderName.StartsWith("_") || folderName.StartsWith(".");

        static string[] SortedSubFolders(string parentFolder)
        {
            string[] subs = AssetDatabase.GetSubFolders(parentFolder);
            Array.Sort(subs, StringComparer.Ordinal);
            return subs;
        }

        static List<string> FindPackableAssets(string folder)
        {
            string[] guids = AssetDatabase.FindAssets("", new[] { folder });
            var list = new List<string>(guids.Length);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string g in guids)
            {
                string ap = AssetDatabase.GUIDToAssetPath(g);
                if (string.IsNullOrEmpty(ap) || AssetDatabase.IsValidFolder(ap))
                    continue;
                if (ap.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                    || ap.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)
                    || ap.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                    || ap.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
                    || ap.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(ap))
                    list.Add(ap);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static BuildTarget ResolveWeixinBuildTarget()
        {
            try
            {
                return (BuildTarget)Enum.Parse(typeof(BuildTarget), "WeixinMiniGame");
            }
            catch
            {
                return BuildTarget.WebGL;
            }
        }

        static string ComputeMd5Hex(byte[] bytes)
        {
            using (var md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(bytes);
                var sb = new StringBuilder(32);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
