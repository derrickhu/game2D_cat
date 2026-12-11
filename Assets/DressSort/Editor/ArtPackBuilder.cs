using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    /// <summary>
    /// 按需 CDN ArtPacks AssetBundle 构建器（LZ4 压缩 + 32 位 MD5 内容命名）：
    /// - 扫描 Assets/DressSort/ArtPacks/<packId>/ 每个子目录打成独立包（严格位于 Resources/ 之外，0 污染首包 data.bin）；
    /// - 目标平台 WeixinMiniGame，采用 ChunkBasedCompression (LZ4) + StrictMode；
    /// - 输出带 32 位 MD5 哈希的 `<packId>_<32md5>.bundle` 与 `ArtPackManifest.json` 至
    ///   `Library/CdnOut/StreamingAssets/ArtPacks/`，与 MiniGameConfig `bundleHashLength: 32` +
    ///   `bundlePathIdentifier: StreamingAssets;` 100% 对齐，原生吃满 WXGameKit 200 MB 自动磁盘缓存与 LRU！
    /// - 后续统一由 `Tools/upload_cdn.py` 增量上传至共享 CDN 前缀 `dresssort/StreamingAssets/ArtPacks/`。
    /// </summary>
    public static class ArtPackBuilder
    {
        public const string SourceRoot = "Assets/DressSort/ArtPacks";
        public const string StageDirRel = "Library/ArtPackBuildStage";
        public const string CdnPacksRel = "Library/CdnOut/StreamingAssets/ArtPacks";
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
            public int version = 1;
            public string baseUrl = PublicBaseUrl;
            public string generatedUtc;
            public PackEntry[] packs;
        }

        [MenuItem("一裙又一裙/CDN 资源/构建 ArtPacks AssetBundles (LZ4 + MD5)", priority = 50)]
        public static void BuildAllArtPacks()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string stageDir = Path.Combine(projectRoot, StageDirRel);
            string outDir = Path.Combine(projectRoot, CdnPacksRel);
            Directory.CreateDirectory(outDir);

            List<AssetBundleBuild> builds = CollectBuilds(out Dictionary<string, string[]> packAssetMap);
            if (builds.Count == 0)
            {
                WriteEmptyManifest(outDir);
                Debug.Log($"[ArtPackBuilder] {SourceRoot} 暂无分包目录（Phase 0 首包模式），已生成空清单：{Path.Combine(outDir, "ArtPackManifest.json")}");
                return;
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

            // 清理输出目录旧文件，只保留本轮最新带 MD5 哈希的 bundle 与清单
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
                    Debug.LogError($"[ArtPackBuilder] 找不到构建产物：{srcPath}");
                    continue;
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
                version = 1,
                baseUrl = PublicBaseUrl,
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                packs = entries.ToArray(),
            };
            string manifestPath = Path.Combine(outDir, "ArtPackManifest.json");
            File.WriteAllText(manifestPath, JsonUtility.ToJson(doc, true) + "\n", new UTF8Encoding(false));

            Debug.Log($"[ArtPackBuilder] 完成！共 {entries.Count} 个 ArtPacks，总计 {totalBytes / (1024f * 1024f):F2} MiB → {outDir}");
        }

        [MenuItem("一裙又一裙/CDN 资源/预检 ArtPacks 源目录与体积", priority = 51)]
        public static void InspectArtPacksSources()
        {
            List<AssetBundleBuild> builds = CollectBuilds(out Dictionary<string, string[]> map);
            if (builds.Count == 0)
            {
                Debug.Log($"[ArtPackBuilder] {SourceRoot} 当前无子分包目录（0 packs）。");
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"[ArtPackBuilder] 扫描到 {builds.Count} 个待打包 ArtPacks：");
            foreach (var kv in map)
                sb.AppendLine($"  - {kv.Key}: {kv.Value.Length} assets");
            Debug.Log(sb.ToString());
        }

        static List<AssetBundleBuild> CollectBuilds(out Dictionary<string, string[]> packAssetMap)
        {
            var result = new List<AssetBundleBuild>();
            packAssetMap = new Dictionary<string, string[]>(StringComparer.Ordinal);

            if (!AssetDatabase.IsValidFolder(SourceRoot))
                return result;

            string[] subDirs = AssetDatabase.GetSubFolders(SourceRoot);
            Array.Sort(subDirs, StringComparer.Ordinal);
            foreach (string dir in subDirs)
            {
                string packId = Path.GetFileName(dir).ToLowerInvariant();
                if (string.IsNullOrEmpty(packId) || packId.StartsWith("_") || packId.StartsWith("."))
                    continue;

                string[] guids = AssetDatabase.FindAssets("", new[] { dir });
                var assets = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string g in guids)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(g);
                    if (string.IsNullOrEmpty(assetPath) || AssetDatabase.IsValidFolder(assetPath))
                        continue;
                    if (assetPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                        || assetPath.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (seen.Add(assetPath))
                        assets.Add(assetPath);
                }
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

        static void WriteEmptyManifest(string outDir)
        {
            var doc = new ManifestDoc
            {
                version = 1,
                baseUrl = PublicBaseUrl,
                generatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
                packs = Array.Empty<PackEntry>(),
            };
            File.WriteAllText(
                Path.Combine(outDir, "ArtPackManifest.json"),
                JsonUtility.ToJson(doc, true) + "\n",
                new UTF8Encoding(false));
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
