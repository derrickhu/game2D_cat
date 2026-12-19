using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DressSort
{
    /// <summary>只加载 3D 穿戴资产。按清单合并同包请求，用 LRU 和穿戴锁管理驻留。</summary>
    public sealed class ArtPackLoader : MonoBehaviour
    {
        public const int MaxConcurrentDownloads = 3;
        public const int DefaultMaxLoadedPacks = 8;
        // 同时试穿会并发下载裙装、发型和背饰。慢网下 18 秒可能截断仍在传输的模型，
        // 让试穿额外拉取备用廓形。仅放宽异步分包的总时限，清单与启动互不等待。
        const int BundleTimeoutSeconds = 60;
        const float RetryCooldownSec = 20f;

        public const string ArtCdnRoot = "Assets/DressSort/ArtCdn/";
        public const string DefaultBaseUrl =
            "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/ArtPacks/";

        // Wearables from the machine never need to load with a regular level reward.
        public static string WingPack(string modelId) =>
            modelId.StartsWith("wing_spool_", StringComparison.OrdinalIgnoreCase)
                ? "wings_wave2_b" : "wings_wave2_a";
        public const string PackDressesWave2 = "dresses_wave2";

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

        static readonly Dictionary<string, ArtPackEntry> ManifestMap = new Dictionary<string, ArtPackEntry>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> AssetToPackMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, LoadedPack> Loaded = new Dictionary<string, LoadedPack>(StringComparer.Ordinal);
        static readonly List<string> LruOrder = new List<string>();
        static readonly Dictionary<string, DownloadTask> ActiveOrQueued = new Dictionary<string, DownloadTask>(StringComparer.Ordinal);
        static readonly List<DownloadTask> Queue = new List<DownloadTask>();
        static readonly Dictionary<string, float> FailedAt = new Dictionary<string, float>(StringComparer.Ordinal);

        static string manifestBaseUrl = DefaultBaseUrl;
        static bool manifestLoaded;
        static bool manifestLoading;
        static readonly List<Action> ManifestWaiters = new List<Action>();
        static int activeDownloads;
        static int maxLoadedPacks = DefaultMaxLoadedPacks;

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
            ManifestMap.Clear();
            AssetToPackMap.Clear();
            Loaded.Clear();
            LruOrder.Clear();
            ActiveOrQueued.Clear();
            Queue.Clear();
            FailedAt.Clear();
            ManifestWaiters.Clear();
            manifestBaseUrl = DefaultBaseUrl;
            manifestLoaded = false;
            manifestLoading = false;
            activeDownloads = 0;
            maxLoadedPacks = DefaultMaxLoadedPacks;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoWarmManifestOnBoot()
        {
            if (!UseEditorDirectAssets)
                EnsureManifest();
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
            string url = manifestBaseUrl + "ArtPackManifest.v3.json?v=" + UnityWebRequest.EscapeURL(Application.version);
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
            if (rel.StartsWith("Heads/", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = rel.Split('/');
                if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[1]))
                    return parts[1].ToLowerInvariant();
            }
            if (rel.StartsWith("Wings/", StringComparison.OrdinalIgnoreCase))
                return WingPack(Path.GetFileNameWithoutExtension(norm));
            if (rel.StartsWith("Dresses/", StringComparison.OrdinalIgnoreCase))
                return PackDressesWave2;
            return null;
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
        /// 1. 优先命中首包 Resources/Dress3D（hair_apricot）0ms 返回；
        /// 2. 否则按需加载 ArtCdn/Heads/&lt;headId&gt;/ 独立分包（自动 Unload 其余未锁定旧头包以省 WASM 显存）。
        /// </summary>
        public static void LoadHeadAssets(string headId, Action<HeadAssets> onReady)
        {
            if (string.IsNullOrEmpty(headId))
            {
                onReady?.Invoke(default);
                return;
            }

            // 1. 首包 Resources 零延迟直命中（hair_apricot）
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

        /// <summary>加载翅膀/背饰 3D 资产（优先首包 wing_aqua / wing_rose，常规和扭蛋分别按需拉取）。</summary>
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
                string packId = ResolvePackIdForPath(modelPath) ?? WingPack(wingId);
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

        static T LoadEditorAsset<T>(string assetPath) where T : UnityEngine.Object
        {
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(assetPath)) return null;
            return AssetDatabase.LoadAssetAtPath<T>(assetPath);
#else
            return null;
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
                    req.timeout = BundleTimeoutSeconds;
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
            // Keep the worn models pinned and at most one spare tailoring page.
            // The newest page may still be waiting for its equip callback.
            bool haveSpare = false;
            for (int i = LruOrder.Count - 1; i >= 0; i--)
            {
                string id = LruOrder[i];
                if (!id.StartsWith("atelier_", StringComparison.Ordinal) ||
                    !Loaded.TryGetValue(id, out LoadedPack page) || page.pinCount > 0) continue;
                if (haveSpare) UnloadPack(id);
                haveSpare = true;
            }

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
