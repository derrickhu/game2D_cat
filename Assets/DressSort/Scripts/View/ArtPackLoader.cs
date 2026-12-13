using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DressSort
{
    /// <summary>
    /// 微信小游戏 WebGL + Unity Editor 双通道零白闪按需 CDN ArtPack 加载器（Phase 1 千关扩容统一底座）：
    /// 1. 严格对接 ArtPackBuilder 产出的 ArtPackManifest.json（版本 / baseUrl / 32 位 MD5 文件名 / assets 反向索引）；
    /// 2. 无缝双通道：
    ///    - Unity Editor（默认 ForceAssetBundlesInEditor = false）：直接通过 AssetDatabase 0ms 同步加载 Assets/DressSort/ArtCdn/...，
    ///      同时支持置 ForceAssetBundlesInEditor = true 实测本地 Library/CdnOut/StreamingAssets/ArtPacks/*.bundle 真包链路；
    ///    - 微信小游戏 WebGL：按资产路径自动反查归属包，走 UnityWebRequestAssetBundle 拉取共享 CDN（原生吃满 WXGameKit 200 MB 磁盘缓存）；
    /// 3. 并发硬上限 <= 3 路 + 合并并发重复请求 + 令牌防错位覆盖（快速滑动/切换标签绝不串图）+ 零白闪 0.18s 淡入；
    /// 4. LRU 内存缓存管理 + 显式 PinPack / UnloadPack(true) 防止真机连续多头/多章切换后 WASM 显存泄漏。
    /// </summary>
    public sealed class ArtPackLoader : MonoBehaviour
    {
        public const int MaxConcurrentDownloads = 3;
        public const int DefaultMaxLoadedPacks = 8;
        const int TimeoutSeconds = 18;
        const float RetryCooldownSec = 20f;
        const float FadeInDurationSec = 0.18f;

        public const string ArtCdnRoot = "Assets/DressSort/ArtCdn/";
        public const string DefaultBaseUrl =
            "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/ArtPacks/";

        public const string PackUiIconsWave2 = "ui_icons_wave2";
        public const string PackWingsWave2 = "wings_wave2";
        public const string PackDressesWave2 = "dresses_wave2";
        public const string PackPropsMeta = "props_meta";
        public const string PackPropsChapters = "props_chapters";
        public const string PackBoard25DWave2 = "board25d_wave2";

        /// <summary>
        /// Editor 调试开关：默认 false（直接通过 AssetDatabase 0ms 读取 Assets/DressSort/ArtCdn/，无需先打包）；
        /// 置 true 时在 Editor Play Mode 下强制读取 Library/CdnOut/StreamingAssets/ArtPacks/*.bundle 实测真实 AssetBundle 链路。
        /// </summary>
        public static bool ForceAssetBundlesInEditor;

        [Serializable]
        public sealed class ArtPackManifestData
        {
            public int version;
            public string baseUrl;
            public string generatedUtc;
            public ArtPackEntry[] packs;
        }

        [Serializable]
        public sealed class ArtPackEntry
        {
            public string id;
            public string file;
            public string md5;
            public long bytes;
            public string[] assets;
        }

        public struct HeadAssets
        {
            public string headId;
            public GameObject modelPrefab;
            public Texture2D albedoTex;
            public Texture2D exprTex;
            public bool IsValid => modelPrefab != null && albedoTex != null;
        }

        public struct WingAssets
        {
            public string wingId;
            public GameObject modelPrefab;
            public Texture2D albedoTex;
            public bool IsValid => modelPrefab != null && albedoTex != null;
        }

        public struct Dress3DAssets
        {
            public string dressId;
            public GameObject modelPrefab;
            public Texture2D albedoTex;
            public bool IsValid => modelPrefab != null;
        }

        public struct Prop3DAssets
        {
            public string propId;
            public GameObject modelPrefab;
            public Texture2D albedoTex;
            public Sprite uiSprite;
            public bool IsValid => modelPrefab != null;
        }

        sealed class LoadedPack
        {
            public string id;
            public AssetBundle bundle;
            public int pinCount;
            public float lastAccessTime;
        }

        sealed class DownloadTask
        {
            public string packId;
            public bool urgent;
            public readonly List<Action<AssetBundle>> callbacks = new List<Action<AssetBundle>>(4);
        }

        static ArtPackLoader runner;
        static Sprite transparentSprite;
        static Texture2D transparentTex;

        static readonly Dictionary<string, ArtPackEntry> ManifestMap = new Dictionary<string, ArtPackEntry>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> AssetToPackMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, LoadedPack> Loaded = new Dictionary<string, LoadedPack>(StringComparer.Ordinal);
        static readonly List<string> LruOrder = new List<string>();
        static readonly Dictionary<string, DownloadTask> ActiveOrQueued = new Dictionary<string, DownloadTask>(StringComparer.Ordinal);
        static readonly List<DownloadTask> Queue = new List<DownloadTask>();
        static readonly Dictionary<string, float> FailedAt = new Dictionary<string, float>(StringComparer.Ordinal);
        static readonly Dictionary<int, int> ImageRequestTokens = new Dictionary<int, int>();

        static string manifestBaseUrl = DefaultBaseUrl;
        static bool manifestLoaded;
        static bool manifestLoading;
        static readonly List<Action> ManifestWaiters = new List<Action>();
        static int activeDownloads;
        static int maxLoadedPacks = DefaultMaxLoadedPacks;
        static int nextRequestToken;

        public static bool IsManifestReady => manifestLoaded;
        public static int LoadedPackCount => Loaded.Count;
        public static int ActiveDownloadCount => activeDownloads;
        public static int RegisteredManifestPackCount => ManifestMap.Count;

        static bool UseEditorDirectAssets
        {
            get
            {
#if UNITY_EDITOR
                return !ForceAssetBundlesInEditor;
#else
                return false;
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            runner = null;
            transparentSprite = null;
            transparentTex = null;
            ManifestMap.Clear();
            AssetToPackMap.Clear();
            Loaded.Clear();
            LruOrder.Clear();
            ActiveOrQueued.Clear();
            Queue.Clear();
            FailedAt.Clear();
            ImageRequestTokens.Clear();
            ManifestWaiters.Clear();
            manifestBaseUrl = DefaultBaseUrl;
            manifestLoaded = false;
            manifestLoading = false;
            activeDownloads = 0;
            maxLoadedPacks = DefaultMaxLoadedPacks;
            nextRequestToken = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoWarmManifestOnBoot()
        {
            if (!UseEditorDirectAssets)
                EnsureManifest();
        }

        /// <summary>1×1 全透明像素 Sprite：乘任意 Image.color 恒不可见，彻底根治异步加载瞬间刺眼纯白方块！</summary>
        public static Sprite TransparentSprite
        {
            get
            {
                if (transparentSprite != null) return transparentSprite;
                transparentTex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "ArtPack_Transparent1x1",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                transparentTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
                transparentTex.Apply(false, true);
                transparentSprite = Sprite.Create(transparentTex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 100f);
                return transparentSprite;
            }
        }

        static ArtPackLoader EnsureRunner()
        {
            if (runner != null) return runner;
            var go = new GameObject("ArtPackLoader");
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            runner = go.AddComponent<ArtPackLoader>();
            return runner;
        }

        public static void SetCacheLimit(int maxPacks)
        {
            maxLoadedPacks = Mathf.Clamp(maxPacks, 2, 24);
            EvictOverflow();
        }

        /// <summary>手动注入或本地加载 ArtPackManifest.json（同时建立 assetPath → packId 反向索引表）。</summary>
        public static void LoadManifestJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                var data = JsonUtility.FromJson<ArtPackManifestData>(json);
                if (data == null) return;
                if (!string.IsNullOrEmpty(data.baseUrl))
                    manifestBaseUrl = data.baseUrl.EndsWith("/") ? data.baseUrl : data.baseUrl + "/";
                ManifestMap.Clear();
                AssetToPackMap.Clear();
                if (data.packs != null)
                {
                    for (int i = 0; i < data.packs.Length; i++)
                    {
                        ArtPackEntry e = data.packs[i];
                        if (e == null || string.IsNullOrEmpty(e.id)) continue;
                        ManifestMap[e.id] = e;
                        if (e.assets == null) continue;
                        for (int j = 0; j < e.assets.Length; j++)
                        {
                            string ap = e.assets[j];
                            if (!string.IsNullOrEmpty(ap))
                                AssetToPackMap[NormalizeAssetPath(ap)] = e.id;
                        }
                    }
                }
                manifestLoaded = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArtPackLoader] 解析 ArtPackManifest 失败: " + ex.Message);
            }
        }

        public static void EnsureManifest(Action onReady = null)
        {
            if (manifestLoaded)
            {
                onReady?.Invoke();
                return;
            }
            if (onReady != null) ManifestWaiters.Add(onReady);
            if (manifestLoading) return;
            manifestLoading = true;

            // 编辑器优先读取本地构建产物（兼容主仓 Library/CdnOut 与影子导出回传 wechat-minigame/cdn_artpacks），离线可测
            if (Application.isEditor)
            {
                string localManifest = FindLocalEditorArtPacksFile("ArtPackManifest.json");
                if (!string.IsNullOrEmpty(localManifest))
                {
                    LoadManifestJson(File.ReadAllText(localManifest));
                    FinishManifestLoad();
                    return;
                }
            }

            if (!Application.isPlaying)
            {
                FinishManifestLoad();
                return;
            }
            EnsureRunner().StartCoroutine(FetchRemoteManifest());
        }

        static IEnumerator FetchRemoteManifest()
        {
            string url = manifestBaseUrl + "ArtPackManifest.json?v=" + UnityWebRequest.EscapeURL(Application.version);
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    LoadManifestJson(req.downloadHandler.text);
                else
                    Debug.Log("[ArtPackLoader] 未发现远端 ArtPackManifest（仅走首包 Resources 兜底）：" + req.error);
            }
            FinishManifestLoad();
        }

        static void FinishManifestLoad()
        {
            manifestLoading = false;
            manifestLoaded = true;
            for (int i = 0; i < ManifestWaiters.Count; i++)
                ManifestWaiters[i]?.Invoke();
            ManifestWaiters.Clear();
        }

        public static bool HasPack(string packId) =>
            !string.IsNullOrEmpty(packId) && ManifestMap.ContainsKey(packId);

        public static bool IsPackLoaded(string packId) =>
            !string.IsNullOrEmpty(packId) && Loaded.TryGetValue(packId, out LoadedPack p) && p.bundle != null;

        /// <summary>按 ArtCdn 资产路径反查其归属的 AssetBundle ID（优先读 Manifest 索引，兜底按目录契约推断）。</summary>
        public static string ResolvePackIdForPath(string artCdnAssetPath)
        {
            if (string.IsNullOrEmpty(artCdnAssetPath)) return null;
            string norm = NormalizeAssetPath(artCdnAssetPath);
            if (AssetToPackMap.TryGetValue(norm, out string mapped))
                return mapped;

            if (!norm.StartsWith(ArtCdnRoot, StringComparison.OrdinalIgnoreCase))
                return null;

            string rel = norm.Substring(ArtCdnRoot.Length);
            if (rel.EndsWith("_icon.png", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("Icons/", StringComparison.OrdinalIgnoreCase))
                return PackUiIconsWave2;

            if (rel.StartsWith("Heads/", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = rel.Split('/');
                if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                    return parts[1].ToLowerInvariant();
            }
            if (rel.StartsWith("Wings/", StringComparison.OrdinalIgnoreCase))
                return PackWingsWave2;
            if (rel.StartsWith("Dresses/", StringComparison.OrdinalIgnoreCase))
                return PackDressesWave2;
            if (rel.StartsWith("Board25D/", StringComparison.OrdinalIgnoreCase))
                return PackBoard25DWave2;
            if (rel.StartsWith("Props/", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = rel.Split('/');
                if (parts.Length >= 2 && parts[1].StartsWith("prop_ch", StringComparison.OrdinalIgnoreCase))
                    return PackPropsChapters;
                return PackPropsMeta;
            }
            return null;
        }

        /// <summary>静默后台预热指定 ArtPack（低优先级、不阻塞交互、严守 <=3 并发）。</summary>
        public static void PrewarmPack(string packId)
        {
            if (UseEditorDirectAssets || string.IsNullOrEmpty(packId) || IsPackLoaded(packId)) return;
            EnsureManifest(() =>
            {
                if (ManifestMap.ContainsKey(packId) && !IsPackLoaded(packId))
                    EnqueuePack(packId, false, null);
            });
        }

        public static void PrewarmPacks(params string[] packIds)
        {
            if (packIds == null) return;
            for (int i = 0; i < packIds.Length; i++)
                PrewarmPack(packIds[i]);
        }

        public static void PrewarmUiIcons() => PrewarmPack(PackUiIconsWave2);
        public static void PrewarmMetaProps() => PrewarmPack(PackPropsMeta);

        /// <summary>预热一组 Wave-2 棋盘裙 ID 所属的 Board25D 分包（自动兼容单包 board25d_wave2 或分片 board25d_ch2_5 / ch6_10）。</summary>
        public static void PrewarmBoard25DForItems(IEnumerable<string> itemIds, Action onReady = null)
        {
            if (UseEditorDirectAssets || itemIds == null)
            {
                onReady?.Invoke();
                return;
            }
            EnsureManifest(() =>
            {
                var needed = new HashSet<string>(StringComparer.Ordinal);
                foreach (string rawId in itemIds)
                {
                    if (string.IsNullOrEmpty(rawId)) continue;
                    string path = FindBoard25DArtCdnPath(rawId);
                    string packId = ResolvePackIdForPath(path);
                    if (!string.IsNullOrEmpty(packId) && ManifestMap.ContainsKey(packId) && !IsPackLoaded(packId))
                        needed.Add(packId);
                }
                if (needed.Count == 0)
                {
                    onReady?.Invoke();
                    return;
                }
                int remaining = needed.Count;
                foreach (string pid in needed)
                {
                    LoadPack(pid, _ =>
                    {
                        remaining--;
                        if (remaining <= 0)
                            onReady?.Invoke();
                    }, false);
                }
            });
        }

        /// <summary>请求加载整个 ArtPack AssetBundle（命中内存 LRU 0ms 同步回调）。</summary>
        public static void LoadPack(string packId, Action<AssetBundle> onLoaded, bool urgent = true)
        {
            if (string.IsNullOrEmpty(packId))
            {
                onLoaded?.Invoke(null);
                return;
            }
            if (Loaded.TryGetValue(packId, out LoadedPack cached) && cached.bundle != null)
            {
                TouchLru(packId);
                onLoaded?.Invoke(cached.bundle);
                return;
            }
            EnsureManifest(() =>
            {
                if (!ManifestMap.ContainsKey(packId))
                {
                    onLoaded?.Invoke(null);
                    return;
                }
                EnqueuePack(packId, urgent, onLoaded);
            });
        }

        /// <summary>按完整 ArtCdn 路径加载任意 Unity 资产（Editor 直接 AssetDatabase 0ms，WebGL 走对应 AssetBundle）。</summary>
        public static void LoadAssetByArtCdnPath<T>(string artCdnAssetPath, Action<T> onReady, string fallbackResourcesPath = null)
            where T : UnityEngine.Object
        {
            if (UseEditorDirectAssets)
            {
                T direct = LoadEditorAsset<T>(artCdnAssetPath);
                if (direct == null && !string.IsNullOrEmpty(fallbackResourcesPath))
                    direct = Resources.Load<T>(fallbackResourcesPath);
                onReady?.Invoke(direct);
                return;
            }

            EnsureManifest(() =>
            {
                string packId = ResolvePackIdForPath(artCdnAssetPath);
                if (string.IsNullOrEmpty(packId) || !ManifestMap.ContainsKey(packId))
                {
                    T fb = !string.IsNullOrEmpty(fallbackResourcesPath) ? Resources.Load<T>(fallbackResourcesPath) : null;
                    onReady?.Invoke(fb);
                    return;
                }

                LoadPack(packId, bundle =>
                {
                    T asset = LoadFromBundle<T>(bundle, artCdnAssetPath);
                    if (asset == null && !string.IsNullOrEmpty(fallbackResourcesPath))
                        asset = Resources.Load<T>(fallbackResourcesPath);
                    onReady?.Invoke(asset);
                }, true);
            });
        }

        /// <summary>按需加载 3D 资产（兼容旧签名）：未到位前自动回退 Resources 基础保底，绝不闪白或空模。</summary>
        public static void LoadAssetAsync<T>(string packId, string assetName, string fallbackResourcesPath, Action<T> onReady)
            where T : UnityEngine.Object
        {
            if (UseEditorDirectAssets && !string.IsNullOrEmpty(assetName)
                && assetName.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            {
                T direct = LoadEditorAsset<T>(assetName);
                if (direct == null && !string.IsNullOrEmpty(fallbackResourcesPath))
                    direct = Resources.Load<T>(fallbackResourcesPath);
                onReady?.Invoke(direct);
                return;
            }

            if (!string.IsNullOrEmpty(fallbackResourcesPath))
            {
                T local = Resources.Load<T>(fallbackResourcesPath);
                if (local != null && (string.IsNullOrEmpty(packId) || !HasPack(packId)))
                {
                    onReady?.Invoke(local);
                    return;
                }
            }

            LoadPack(packId, bundle =>
            {
                T asset = LoadFromBundle<T>(bundle, assetName);
                if (asset == null && !string.IsNullOrEmpty(fallbackResourcesPath))
                    asset = Resources.Load<T>(fallbackResourcesPath);
                onReady?.Invoke(asset);
            }, true);
        }

        // ============================================================ 强类型 Phase 1 3D 资产加载 API

        /// <summary>
        /// 加载纸娃娃头部三件套（模型 + HairMask 贴图 + 3 帧 UVFaceExpr 表情贴图）：
        /// 1. 优先命中首包 Resources/Dress3D（hair_apricot / hair_milktea_long）0ms 返回；
        /// 2. 否则按需加载 ArtCdn/Heads/&lt;headId&gt;/ 独立分包（自动 Unload 其余未锁定旧头包以省 WASM 显存）。
        /// </summary>
        public static void LoadHeadAssets(string headId, Action<HeadAssets> onReady)
        {
            if (string.IsNullOrEmpty(headId))
            {
                onReady?.Invoke(default);
                return;
            }

            // 1. 首包 Resources 零延迟直命中（兼容 starter 双头 hair_apricot / hair_milktea_long）
            GameObject resModel = Resources.Load<GameObject>("Dress3D/Models/" + headId);
            Texture2D resAlbedo = Resources.Load<Texture2D>("Dress3D/Textures/" + headId);
            if (resModel != null && resAlbedo != null)
            {
                onReady?.Invoke(new HeadAssets
                {
                    headId = headId,
                    modelPrefab = resModel,
                    albedoTex = resAlbedo,
                    exprTex = Resources.Load<Texture2D>("Dress3D/Textures/expr_" + headId),
                });
                return;
            }

            string baseDir = $"{ArtCdnRoot}Heads/{headId}/{headId}";
            string modelPath = baseDir + ".fbx";
            string albedoPath = baseDir + "_albedo.png";
            string exprPath = baseDir + "_expr.png";

            if (UseEditorDirectAssets)
            {
                onReady?.Invoke(new HeadAssets
                {
                    headId = headId,
                    modelPrefab = LoadEditorAsset<GameObject>(modelPath),
                    albedoTex = LoadEditorAsset<Texture2D>(albedoPath),
                    exprTex = LoadEditorAsset<Texture2D>(exprPath),
                });
                return;
            }

            string packId = headId.ToLowerInvariant();
            LoadPack(packId, bundle =>
            {
                if (bundle == null)
                {
                    onReady?.Invoke(default);
                    return;
                }
                UnloadOthersWithPrefix("head_", packId);
                onReady?.Invoke(new HeadAssets
                {
                    headId = headId,
                    modelPrefab = LoadFromBundle<GameObject>(bundle, modelPath),
                    albedoTex = LoadFromBundle<Texture2D>(bundle, albedoPath),
                    exprTex = LoadFromBundle<Texture2D>(bundle, exprPath),
                });
            }, true);
        }

        /// <summary>加载翅膀/背饰 3D 资产（优先首包 wing_aqua / wing_rose，Wave-2 10 款走 wings_wave2）。</summary>
        public static void LoadWingAssets(string wingId, Action<WingAssets> onReady)
        {
            if (string.IsNullOrEmpty(wingId))
            {
                onReady?.Invoke(default);
                return;
            }

            GameObject resModel = Resources.Load<GameObject>("Dress3D/Models/" + wingId);
            Texture2D resAlbedo = Resources.Load<Texture2D>("Dress3D/Textures/" + wingId);
            if (resModel != null && resAlbedo != null)
            {
                onReady?.Invoke(new WingAssets
                {
                    wingId = wingId,
                    modelPrefab = resModel,
                    albedoTex = resAlbedo,
                });
                return;
            }

            string baseDir = $"{ArtCdnRoot}Wings/{wingId}/{wingId}";
            string modelPath = baseDir + ".fbx";
            string albedoPath = baseDir + "_albedo.png";

            if (UseEditorDirectAssets)
            {
                onReady?.Invoke(new WingAssets
                {
                    wingId = wingId,
                    modelPrefab = LoadEditorAsset<GameObject>(modelPath),
                    albedoTex = LoadEditorAsset<Texture2D>(albedoPath),
                });
                return;
            }

            EnsureManifest(() =>
            {
                string packId = ResolvePackIdForPath(modelPath) ?? PackWingsWave2;
                LoadPack(packId, bundle =>
                {
                    if (bundle == null)
                    {
                        onReady?.Invoke(default);
                        return;
                    }
                    onReady?.Invoke(new WingAssets
                    {
                        wingId = wingId,
                        modelPrefab = LoadFromBundle<GameObject>(bundle, modelPath),
                        albedoTex = LoadFromBundle<Texture2D>(bundle, albedoPath),
                    });
                }, true);
            });
        }

        /// <summary>加载 3D 试衣裙轮廓与基础贴图（优先首包 tpl_*，Wave-2 6 款混元新轮廓走 dresses_wave2）。</summary>
        public static void LoadDress3DAssets(string dressId, Action<Dress3DAssets> onReady)
        {
            if (string.IsNullOrEmpty(dressId))
            {
                onReady?.Invoke(default);
                return;
            }

            GameObject resModel = Resources.Load<GameObject>("Dress3D/Models/" + dressId);
            if (resModel != null)
            {
                onReady?.Invoke(new Dress3DAssets
                {
                    dressId = dressId,
                    modelPrefab = resModel,
                    albedoTex = Resources.Load<Texture2D>("Dress3D/Textures/" + dressId),
                });
                return;
            }

            string canonicalId = dressId.StartsWith("dress_", StringComparison.Ordinal) ? dressId : "dress_" + dressId;
            string baseDir = $"{ArtCdnRoot}Dresses/{canonicalId}/{canonicalId}";
            string modelPath = baseDir + ".fbx";
            string albedoPath = baseDir + "_albedo.png";

            if (UseEditorDirectAssets)
            {
                onReady?.Invoke(new Dress3DAssets
                {
                    dressId = canonicalId,
                    modelPrefab = LoadEditorAsset<GameObject>(modelPath),
                    albedoTex = LoadEditorAsset<Texture2D>(albedoPath),
                });
                return;
            }

            EnsureManifest(() =>
            {
                string packId = ResolvePackIdForPath(modelPath) ?? PackDressesWave2;
                LoadPack(packId, bundle =>
                {
                    if (bundle == null)
                    {
                        onReady?.Invoke(default);
                        return;
                    }
                    onReady?.Invoke(new Dress3DAssets
                    {
                        dressId = canonicalId,
                        modelPrefab = LoadFromBundle<GameObject>(bundle, modelPath),
                        albedoTex = LoadFromBundle<Texture2D>(bundle, albedoPath),
                    });
                }, true);
            });
        }

        /// <summary>加载 3D 场景/系统道具资产（优先首包 prop_lucky_cat / prop_heart_mirror，Wave-2 12 件走 props_meta / props_chapters）。</summary>
        public static void LoadProp3DAssets(string propId, Action<Prop3DAssets> onReady)
        {
            if (string.IsNullOrEmpty(propId))
            {
                onReady?.Invoke(default);
                return;
            }

            GameObject resModel = Resources.Load<GameObject>("Dress3D/Props/" + propId);
            if (resModel != null)
            {
                onReady?.Invoke(new Prop3DAssets
                {
                    propId = propId,
                    modelPrefab = resModel,
                    albedoTex = Resources.Load<Texture2D>("Dress3D/Props/" + propId),
                    uiSprite = Resources.Load<Sprite>("Dress3D/Board25D/" + propId),
                });
                return;
            }

            string baseDir = $"{ArtCdnRoot}Props/{propId}/{propId}";
            string modelPath = baseDir + ".fbx";
            string albedoPath = baseDir + "_albedo.png";
            string uiPath = baseDir + "_ui.png";

            if (UseEditorDirectAssets)
            {
                onReady?.Invoke(new Prop3DAssets
                {
                    propId = propId,
                    modelPrefab = LoadEditorAsset<GameObject>(modelPath),
                    albedoTex = LoadEditorAsset<Texture2D>(albedoPath),
                    uiSprite = LoadEditorAsset<Sprite>(uiPath),
                });
                return;
            }

            EnsureManifest(() =>
            {
                string packId = ResolvePackIdForPath(modelPath)
                    ?? (propId.StartsWith("prop_ch", StringComparison.OrdinalIgnoreCase) ? PackPropsChapters : PackPropsMeta);
                LoadPack(packId, bundle =>
                {
                    if (bundle == null)
                    {
                        onReady?.Invoke(default);
                        return;
                    }
                    onReady?.Invoke(new Prop3DAssets
                    {
                        propId = propId,
                        modelPrefab = LoadFromBundle<GameObject>(bundle, modelPath),
                        albedoTex = LoadFromBundle<Texture2D>(bundle, albedoPath),
                        uiSprite = LoadFromBundle<Sprite>(bundle, uiPath),
                    });
                }, true);
            });
        }

        // ============================================================ Board25D & 工作室 2.5D UI 图标 API

        /// <summary>同步查缓存获取 Board25D 柔胶手办精灵（命中首包 Resources / Editor ArtCdn / 已加载分包时 0ms 返回）。</summary>
        public static Sprite TryGetBoard25DSpriteCached(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;

            Sprite res = LoadBoard25DFromResources(itemId);
            if (res != null) return res;

            string path = FindBoard25DArtCdnPath(itemId);
            if (string.IsNullOrEmpty(path)) return null;

            if (UseEditorDirectAssets)
                return LoadEditorAsset<Sprite>(path);

            string packId = ResolvePackIdForPath(path);
            if (!string.IsNullOrEmpty(packId) && Loaded.TryGetValue(packId, out LoadedPack cached) && cached.bundle != null)
            {
                TouchLru(packId);
                return LoadFromBundle<Sprite>(cached.bundle, path);
            }
            return null;
        }

        /// <summary>异步加载任意 Ch.1–Ch.10 棋盘裙 Board25D 精灵（自动兼容首包与 Wave-2 分包）。</summary>
        public static void LoadBoard25DSprite(string itemId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                onReady?.Invoke(null);
                return;
            }
            Sprite cached = TryGetBoard25DSpriteCached(itemId);
            if (cached != null)
            {
                onReady?.Invoke(cached);
                return;
            }
            if (UseEditorDirectAssets)
            {
                onReady?.Invoke(null);
                return;
            }

            EnsureManifest(() =>
            {
                string path = FindBoard25DArtCdnPath(itemId);
                string packId = ResolvePackIdForPath(path);
                if (string.IsNullOrEmpty(packId) || !ManifestMap.ContainsKey(packId))
                {
                    onReady?.Invoke(null);
                    return;
                }
                LoadPack(packId, bundle =>
                {
                    onReady?.Invoke(LoadFromBundle<Sprite>(bundle, path));
                }, true);
            });
        }

        /// <summary>加载头部 256² 工作室缩略图（双排发型选择器第 1 排使用，首发双头优先 0ms 读 Resources）。</summary>
        public static void LoadHeadIcon(string headId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(headId))
            {
                onReady?.Invoke(null);
                return;
            }
            Sprite res = Resources.Load<Sprite>("Dress3D/Board25D/head_" + headId + "_icon");
            if (res != null)
            {
                onReady?.Invoke(res);
                return;
            }
            string path = $"{ArtCdnRoot}Heads/{headId}/{headId}_icon.png";
            LoadAssetByArtCdnPath(path, onReady);
        }

        /// <summary>加载翅膀/背饰 256² 工作室缩略图（首发双翅优先 0ms 读 Resources）。</summary>
        public static void LoadWingIcon(string wingId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(wingId))
            {
                onReady?.Invoke(null);
                return;
            }
            Sprite res = Resources.Load<Sprite>("Dress3D/Board25D/" + wingId + "_icon");
            if (res != null)
            {
                onReady?.Invoke(res);
                return;
            }
            string path = $"{ArtCdnRoot}Wings/{wingId}/{wingId}_icon.png";
            LoadAssetByArtCdnPath(path, onReady);
        }

        /// <summary>加载任意装扮的精准配色 256² 3D 工作室图标（ArtCdn/Icons/&lt;itemId&gt;.png，全部打入 ui_icons_wave2）。</summary>
        public static void LoadItemIcon(string itemId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                onReady?.Invoke(null);
                return;
            }
            string path = $"{ArtCdnRoot}Icons/{itemId}.png";
            LoadAssetByArtCdnPath(path, onReady);
        }

        /// <summary>同步查询缓存中的 3D 装扮图标（给飞入粒子等瞬时动效复用，绝不阻塞）。</summary>
        public static Sprite TryGetItemIconCached(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return null;
            string path = $"{ArtCdnRoot}Icons/{itemId}.png";
            if (UseEditorDirectAssets)
            {
                Sprite direct = LoadEditorAsset<Sprite>(path);
                if (direct != null) return direct;
            }
            else
            {
                string packId = ResolvePackIdForPath(path) ?? PackUiIconsWave2;
                if (Loaded.TryGetValue(packId, out LoadedPack cached) && cached.bundle != null)
                {
                    TouchLru(packId);
                    Sprite bundled = LoadFromBundle<Sprite>(cached.bundle, path);
                    if (bundled != null) return bundled;
                }
            }
            Sprite res = Resources.Load<Sprite>("Dress3D/Board25D/dress_" + itemId)
                ?? Resources.Load<Sprite>("Dress3D/Board25D/head_" + itemId + "_icon")
                ?? Resources.Load<Sprite>("Dress3D/Board25D/" + itemId + "_icon");
            return res;
        }

        /// <summary>加载裙装 256²/512² 工作室缩略图（按顺序兼容 Dresses/&lt;id&gt;_icon、Icons/&lt;id&gt;、Board25D）。</summary>
        public static void LoadDressIcon(string dressId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(dressId))
            {
                onReady?.Invoke(null);
                return;
            }

            string path = FindDressIconArtCdnPath(dressId);
            if (!string.IsNullOrEmpty(path))
            {
                LoadAssetByArtCdnPath<Sprite>(path, sp =>
                {
                    if (sp != null)
                    {
                        onReady?.Invoke(sp);
                        return;
                    }
                    LoadBoard25DSprite(dressId, onReady);
                });
                return;
            }
            LoadBoard25DSprite(dressId, onReady);
        }

        /// <summary>加载 Meta/章节道具 512² 工作室 2.5D UI 展示图（先查首包 Board25D，再查 ArtCdn/Props/&lt;id&gt;/&lt;id&gt;_ui.png）。</summary>
        public static void LoadPropUiSprite(string propId, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(propId))
            {
                onReady?.Invoke(null);
                return;
            }
            Sprite res = Resources.Load<Sprite>("Dress3D/Board25D/" + propId);
            if (res != null)
            {
                onReady?.Invoke(res);
                return;
            }
            string path = $"{ArtCdnRoot}Props/{propId}/{propId}_ui.png";
            LoadAssetByArtCdnPath(path, onReady);
        }

        // ============================================================ 零白闪 + 令牌防串图 UI Image 绑定器

        public static void BindItemIcon(Image target, string itemId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadItemIcon(itemId, cb));

        public static void BindHeadIcon(Image target, string headId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadHeadIcon(headId, cb));

        public static void BindWingIcon(Image target, string wingId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadWingIcon(wingId, cb));

        public static void BindDressIcon(Image target, string dressId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadDressIcon(dressId, cb));

        public static void BindPropUiSprite(Image target, string propId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadPropUiSprite(propId, cb));

        public static void BindBoard25DSprite(Image target, string itemId, Sprite immediateFallback = null) =>
            BindImageZeroFlashInternal(target, immediateFallback, cb => LoadBoard25DSprite(itemId, cb));

        /// <summary>零白闪绑定 UI Image（按包名与精灵名或完整 ArtCdn 路径）：Editor 自动走 AssetDatabase，WebGL 自动反查归属包 + 令牌防串图 + 0.18s 淡入。</summary>
        public static void BindSpriteZeroFlash(Image target, string packId, string spriteName, Sprite immediateFallback = null)
        {
            BindImageZeroFlashInternal(target, immediateFallback, cb =>
            {
                if (string.IsNullOrEmpty(spriteName))
                {
                    cb(null);
                    return;
                }
                string artPath = spriteName.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase)
                    ? spriteName
                    : ResolveShortArtCdnSpritePath(packId, spriteName);

                if (UseEditorDirectAssets)
                {
                    Sprite direct = !string.IsNullOrEmpty(artPath) ? LoadEditorAsset<Sprite>(artPath) : null;
                    if (direct == null)
                        direct = Resources.Load<Sprite>("Dress3D/Board25D/" + spriteName);
                    cb(direct);
                    return;
                }

                EnsureManifest(() =>
                {
                    string resolvedPack = !string.IsNullOrEmpty(artPath) ? ResolvePackIdForPath(artPath) : null;
                    if (string.IsNullOrEmpty(resolvedPack) || !ManifestMap.ContainsKey(resolvedPack))
                        resolvedPack = packId;
                    if (string.IsNullOrEmpty(resolvedPack) || !ManifestMap.ContainsKey(resolvedPack))
                    {
                        cb(Resources.Load<Sprite>("Dress3D/Board25D/" + spriteName));
                        return;
                    }
                    LoadPack(resolvedPack, bundle =>
                    {
                        Sprite sp = !string.IsNullOrEmpty(artPath) ? LoadFromBundle<Sprite>(bundle, artPath) : null;
                        if (sp == null) sp = LoadFromBundle<Sprite>(bundle, spriteName);
                        if (sp == null) sp = Resources.Load<Sprite>("Dress3D/Board25D/" + spriteName);
                        cb(sp);
                    }, true);
                });
            });
        }

        static string ResolveShortArtCdnSpritePath(string packId, string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return null;
            string stem = spriteName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                ? spriteName.Substring(0, spriteName.Length - 4)
                : spriteName;

            if (stem.EndsWith("_ui", StringComparison.OrdinalIgnoreCase))
            {
                string propId = stem.Substring(0, stem.Length - 3);
                return $"{ArtCdnRoot}Props/{propId}/{stem}.png";
            }
            if (stem.EndsWith("_icon", StringComparison.OrdinalIgnoreCase))
            {
                string ownerId = stem.Substring(0, stem.Length - 5);
                if (ownerId.StartsWith("head_", StringComparison.OrdinalIgnoreCase))
                    return $"{ArtCdnRoot}Heads/{ownerId}/{stem}.png";
                if (ownerId.StartsWith("wing_", StringComparison.OrdinalIgnoreCase))
                    return $"{ArtCdnRoot}Wings/{ownerId}/{stem}.png";
                if (ownerId.StartsWith("dress_", StringComparison.OrdinalIgnoreCase))
                    return $"{ArtCdnRoot}Dresses/{ownerId}/{stem}.png";
            }
            if (!string.IsNullOrEmpty(packId))
            {
                if (packId == PackPropsMeta || packId == PackPropsChapters)
                    return $"{ArtCdnRoot}Props/{stem}/{stem}_ui.png";
                if (packId.StartsWith("head_", StringComparison.OrdinalIgnoreCase))
                    return $"{ArtCdnRoot}Heads/{packId}/{stem}.png";
                if (packId == PackWingsWave2)
                    return $"{ArtCdnRoot}Wings/{stem}/{stem}_icon.png";
                if (packId == PackDressesWave2)
                    return $"{ArtCdnRoot}Dresses/{stem}/{stem}_icon.png";
                if (packId == PackUiIconsWave2)
                    return $"{ArtCdnRoot}Icons/{stem}.png";
                if (packId.StartsWith("board25d", StringComparison.OrdinalIgnoreCase))
                    return FindBoard25DArtCdnPath(stem);
            }
            return FindBoard25DArtCdnPath(stem);
        }

        static void BindImageZeroFlashInternal(Image target, Sprite immediateFallback, Action<Action<Sprite>> fetch)
        {
            if (target == null) return;
            int instanceId = target.GetInstanceID();
            int token = ++nextRequestToken;
            ImageRequestTokens[instanceId] = token;

            Color goalColor = target.color;
            if (goalColor.a <= 0.01f)
                goalColor = new Color(goalColor.r, goalColor.g, goalColor.b, 1f);

            bool completedSync = false;
            Sprite syncResult = null;
            bool inFetch = true;

            fetch(sp =>
            {
                if (inFetch)
                {
                    completedSync = true;
                    syncResult = sp;
                    return;
                }
                if (target == null) return;
                if (!ImageRequestTokens.TryGetValue(instanceId, out int latest) || latest != token) return;
                if (sp == null) return;
                target.sprite = sp;
                if (Application.isPlaying && target.gameObject.activeInHierarchy)
                    EnsureRunner().StartCoroutine(FadeInSprite(target, instanceId, token, goalColor));
                else
                    target.color = goalColor;
            });
            inFetch = false;

            if (completedSync)
            {
                if (syncResult != null)
                {
                    target.sprite = syncResult;
                    target.color = goalColor;
                }
                else if (immediateFallback != null)
                {
                    target.sprite = immediateFallback;
                    target.color = goalColor;
                }
                else
                {
                    target.sprite = TransparentSprite;
                }
                return;
            }

            // 异步飞行中：恒赋兜底或全透明 1x1 像素（0% 刺眼白块）
            target.sprite = immediateFallback != null ? immediateFallback : TransparentSprite;
        }

        static IEnumerator FadeInSprite(Image target, int instanceId, int token, Color goalColor)
        {
            float elapsed = 0f;
            float startA = 0f;
            while (elapsed < FadeInDurationSec && target != null)
            {
                if (!ImageRequestTokens.TryGetValue(instanceId, out int latest) || latest != token)
                    yield break;
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / FadeInDurationSec);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                target.color = new Color(goalColor.r, goalColor.g, goalColor.b, Mathf.Lerp(startA, goalColor.a, ease));
                yield return null;
            }
            if (target != null && ImageRequestTokens.TryGetValue(instanceId, out int cur) && cur == token)
                target.color = goalColor;
        }

        // ============================================================ Pin / LRU / Unload 显存控制

        /// <summary>锁定某包防止被 LRU 淘汰（如当前穿戴头模或当前章节包）。</summary>
        public static void PinPack(string packId, bool pin)
        {
            if (string.IsNullOrEmpty(packId)) return;
            if (!Loaded.TryGetValue(packId, out LoadedPack p)) return;
            p.pinCount = Mathf.Max(0, p.pinCount + (pin ? 1 : -1));
            if (p.pinCount == 0)
                EvictOverflow();
        }

        /// <summary>显式卸载指定 ArtPack 并释放全部纹理/网格显存（Unload(true)）。</summary>
        public static void UnloadPack(string packId)
        {
            if (string.IsNullOrEmpty(packId)) return;
            if (!Loaded.TryGetValue(packId, out LoadedPack p)) return;
            Loaded.Remove(packId);
            LruOrder.Remove(packId);
            if (p.bundle != null)
                p.bundle.Unload(true);
        }

        /// <summary>换章/换头专用：卸载同前缀旧包（如所有非当前头的 head_*），确保同屏仅驻留 1 套！</summary>
        public static void UnloadOthersWithPrefix(string prefix, string keepPackId)
        {
            if (string.IsNullOrEmpty(prefix)) return;
            var toDrop = new List<string>();
            foreach (var kv in Loaded)
            {
                if (kv.Key == keepPackId) continue;
                if (kv.Key.StartsWith(prefix, StringComparison.Ordinal) && kv.Value.pinCount <= 0)
                    toDrop.Add(kv.Key);
            }
            for (int i = 0; i < toDrop.Count; i++)
                UnloadPack(toDrop[i]);
        }

        // ============================================================ 内部路径解析与队列调度

        static Sprite LoadBoard25DFromResources(string itemId)
        {
            Sprite s = Resources.Load<Sprite>("Dress3D/Board25D/" + itemId);
            if (s != null) return s;
            if (!itemId.StartsWith("dress_", StringComparison.Ordinal) && !itemId.StartsWith("prop_", StringComparison.Ordinal))
                return Resources.Load<Sprite>("Dress3D/Board25D/dress_" + itemId);
            return null;
        }

        static string FindBoard25DArtCdnPath(string itemId)
        {
            string direct = $"{ArtCdnRoot}Board25D/{itemId}.png";
            string prefixed = itemId.StartsWith("dress_", StringComparison.Ordinal) || itemId.StartsWith("prop_", StringComparison.Ordinal)
                ? null
                : $"{ArtCdnRoot}Board25D/dress_{itemId}.png";

            if (UseEditorDirectAssets)
            {
                if (EditorAssetExists(direct)) return direct;
                if (prefixed != null && EditorAssetExists(prefixed)) return prefixed;
                return direct;
            }
            if (AssetToPackMap.ContainsKey(NormalizeAssetPath(direct))) return direct;
            if (prefixed != null && AssetToPackMap.ContainsKey(NormalizeAssetPath(prefixed))) return prefixed;
            return prefixed ?? direct;
        }

        static string FindDressIconArtCdnPath(string dressId)
        {
            string canonical = dressId.StartsWith("dress_", StringComparison.Ordinal) ? dressId : "dress_" + dressId;
            string bare = dressId.StartsWith("dress_", StringComparison.Ordinal) ? dressId.Substring(6) : dressId;
            string[] candidates =
            {
                $"{ArtCdnRoot}Dresses/{canonical}/{canonical}_icon.png",
                $"{ArtCdnRoot}Icons/{bare}.png",
                $"{ArtCdnRoot}Icons/{canonical}.png",
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (UseEditorDirectAssets)
                {
                    if (EditorAssetExists(c)) return c;
                }
                else if (AssetToPackMap.ContainsKey(NormalizeAssetPath(c)))
                {
                    return c;
                }
            }
            return null;
        }

        static T LoadEditorAsset<T>(string assetPath) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(assetPath)) return null;
            return AssetDatabase.LoadAssetAtPath<T>(assetPath);
#else
            return null;
#endif
        }

        static bool EditorAssetExists(string assetPath)
        {
#if UNITY_EDITOR
            return !string.IsNullOrEmpty(assetPath) && !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(assetPath));
#else
            return false;
#endif
        }

        static T LoadFromBundle<T>(AssetBundle bundle, string assetPathOrName) where T : UnityEngine.Object
        {
            if (bundle == null || string.IsNullOrEmpty(assetPathOrName)) return null;
            T asset = bundle.LoadAsset<T>(assetPathOrName);
            if (asset != null) return asset;
            string lower = assetPathOrName.Replace('\\', '/').ToLowerInvariant();
            asset = bundle.LoadAsset<T>(lower);
            if (asset != null) return asset;
            string shortName = Path.GetFileNameWithoutExtension(assetPathOrName);
            return !string.IsNullOrEmpty(shortName) ? bundle.LoadAsset<T>(shortName) : null;
        }

        static string NormalizeAssetPath(string p) => p.Replace('\\', '/');

        static void EnqueuePack(string packId, bool urgent, Action<AssetBundle> callback)
        {
            if (Loaded.TryGetValue(packId, out LoadedPack cached) && cached.bundle != null)
            {
                TouchLru(packId);
                callback?.Invoke(cached.bundle);
                return;
            }

            if (FailedAt.TryGetValue(packId, out float failedTime) && Time.unscaledTime - failedTime < RetryCooldownSec)
            {
                callback?.Invoke(null);
                return;
            }

            if (ActiveOrQueued.TryGetValue(packId, out DownloadTask existing))
            {
                if (callback != null) existing.callbacks.Add(callback);
                if (urgent && !existing.urgent)
                {
                    existing.urgent = true;
                    int idx = Queue.IndexOf(existing);
                    if (idx > 0)
                    {
                        Queue.RemoveAt(idx);
                        Queue.Insert(0, existing);
                    }
                }
                return;
            }

            var task = new DownloadTask { packId = packId, urgent = urgent };
            if (callback != null) task.callbacks.Add(callback);
            ActiveOrQueued[packId] = task;
            if (urgent) Queue.Insert(0, task);
            else Queue.Add(task);

            PumpQueue();
        }

        static void PumpQueue()
        {
            if (!Application.isPlaying) return;
            ArtPackLoader host = EnsureRunner();
            while (activeDownloads < MaxConcurrentDownloads && Queue.Count > 0)
            {
                DownloadTask next = Queue[0];
                Queue.RemoveAt(0);
                activeDownloads++;
                host.StartCoroutine(DownloadRoutine(next));
            }
        }

        static IEnumerator DownloadRoutine(DownloadTask task)
        {
            AssetBundle bundle = null;
            if (ManifestMap.TryGetValue(task.packId, out ArtPackEntry entry) && !string.IsNullOrEmpty(entry.file))
            {
                string url = ResolveBundleUrl(entry.file);
                using (UnityWebRequest req = UnityWebRequestAssetBundle.GetAssetBundle(url))
                {
                    req.timeout = TimeoutSeconds;
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        bundle = DownloadHandlerAssetBundle.GetContent(req);
                    }
                    else
                    {
                        FailedAt[task.packId] = Time.unscaledTime;
                        Debug.LogWarning("[ArtPackLoader] 拉取 ArtPack 失败: " + task.packId + " (" + req.error + ")");
                    }
                }
            }

            if (bundle != null)
            {
                Loaded[task.packId] = new LoadedPack
                {
                    id = task.packId,
                    bundle = bundle,
                    pinCount = 0,
                    lastAccessTime = Time.unscaledTime,
                };
                TouchLru(task.packId);
                EvictOverflow();
            }

            activeDownloads = Mathf.Max(0, activeDownloads - 1);
            ActiveOrQueued.Remove(task.packId);
            for (int i = 0; i < task.callbacks.Count; i++)
                task.callbacks[i]?.Invoke(bundle);
            PumpQueue();
        }

        static string ResolveBundleUrl(string fileName)
        {
            if (Application.isEditor)
            {
                string localPath = FindLocalEditorArtPacksFile(fileName);
                if (!string.IsNullOrEmpty(localPath))
                    return new Uri(localPath).AbsoluteUri;
            }
            return manifestBaseUrl + fileName;
        }

        static string FindLocalEditorArtPacksFile(string fileName)
        {
            string cwd = Directory.GetCurrentDirectory();
            string p1 = Path.GetFullPath(Path.Combine(cwd, "Library/CdnOut/StreamingAssets/ArtPacks", fileName));
            string p2 = Path.GetFullPath(Path.Combine(cwd, "wechat-minigame/cdn_artpacks", fileName));
            bool e1 = File.Exists(p1);
            bool e2 = File.Exists(p2);
            if (e1 && e2)
                return File.GetLastWriteTimeUtc(p2) > File.GetLastWriteTimeUtc(p1) ? p2 : p1;
            if (e1) return p1;
            if (e2) return p2;
            return null;
        }

        static void TouchLru(string packId)
        {
            LruOrder.Remove(packId);
            LruOrder.Add(packId);
            if (Loaded.TryGetValue(packId, out LoadedPack p))
                p.lastAccessTime = Time.unscaledTime;
        }

        static void EvictOverflow()
        {
            int guard = 0;
            while (Loaded.Count > maxLoadedPacks && guard < LruOrder.Count)
            {
                string oldest = LruOrder[guard];
                if (Loaded.TryGetValue(oldest, out LoadedPack p) && p.pinCount > 0)
                {
                    guard++;
                    continue;
                }
                UnloadPack(oldest);
            }
        }

        void OnDestroy()
        {
            if (runner == this)
                runner = null;
        }
    }
}
