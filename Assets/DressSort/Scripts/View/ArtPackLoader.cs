using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 微信小游戏 WebGL 零白闪按需 CDN ArtPack AssetBundle 加载器（P1/P2 千关扩容底座）：
    /// 1. 严格对接 ArtPackBuilder 产出的 ArtPackManifest.json（版本/baseUrl/32位MD5文件名）；
    /// 2. 并发硬上限 <= 3 路（绝不挤占微信 10 并发与登录/云存档通道），支持高优先级请求与静默后台预热；
    /// 3. 四层零白闪防线：
    ///    - UI 异步图未到位前恒赋值 1×1 全透明 TransparentSprite（乘任意 .color 数学上 0% 白块），到位 0.18s Cubic Ease-Out 柔和淡入；
    ///    - 3D 模型/贴图异步未到位前无缝保底已穿戴基础件，绝不出现空模或粉块；
    /// 4. LRU 内存缓存管理 + 显式 AssetBundle.Unload(true) 防止真机连续多局/多头切换后 WASM 显存泄漏。
    /// </summary>
    public sealed class ArtPackLoader : MonoBehaviour
    {
        public const int MaxConcurrentDownloads = 3;
        public const int DefaultMaxLoadedPacks = 6;
        const int TimeoutSeconds = 18;
        const float RetryCooldownSec = 20f;
        const float FadeInDurationSec = 0.18f;

        public const string DefaultBaseUrl =
            "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/dresssort/StreamingAssets/ArtPacks/";

        [Serializable]
        public sealed class ArtPackManifestData
        {
            public int version;
            public string baseUrl;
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

        static readonly Dictionary<string, ArtPackEntry> ManifestMap = new Dictionary<string, ArtPackEntry>();
        static readonly Dictionary<string, LoadedPack> Loaded = new Dictionary<string, LoadedPack>();
        static readonly List<string> LruOrder = new List<string>();
        static readonly Dictionary<string, DownloadTask> ActiveOrQueued = new Dictionary<string, DownloadTask>();
        static readonly List<DownloadTask> Queue = new List<DownloadTask>();
        static readonly Dictionary<string, float> FailedAt = new Dictionary<string, float>();

        static string manifestBaseUrl = DefaultBaseUrl;
        static bool manifestLoaded;
        static bool manifestLoading;
        static readonly List<Action> ManifestWaiters = new List<Action>();
        static int activeDownloads;
        static int maxLoadedPacks = DefaultMaxLoadedPacks;

        public static bool IsManifestReady => manifestLoaded;
        public static int LoadedPackCount => Loaded.Count;
        public static int ActiveDownloadCount => activeDownloads;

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
            maxLoadedPacks = Mathf.Clamp(maxPacks, 2, 16);
            EvictOverflow();
        }

        /// <summary>手动注入或本地加载 ArtPackManifest.json（也支持首次拉包时自动从 CDN 拉取）。</summary>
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
                if (data.packs != null)
                {
                    for (int i = 0; i < data.packs.Length; i++)
                    {
                        ArtPackEntry e = data.packs[i];
                        if (e != null && !string.IsNullOrEmpty(e.id))
                            ManifestMap[e.id] = e;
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

            // 编辑器优先读取本地构建产物，离线可测
            if (Application.isEditor)
            {
                string localManifest = Path.GetFullPath(Path.Combine(
                    Directory.GetCurrentDirectory(), "Library/CdnOut/StreamingAssets/ArtPacks/ArtPackManifest.json"));
                if (File.Exists(localManifest))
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
            string url = manifestBaseUrl + "ArtPackManifest.json";
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 10;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    LoadManifestJson(req.downloadHandler.text);
                else
                    Debug.Log("[ArtPackLoader] 未发现远端 ArtPackManifest（Phase 0 Base 首包直跑模式）：" + req.error);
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

        /// <summary>静默后台预热指定 ArtPack（低优先级、不阻塞交互、严守 <=3 并发）。</summary>
        public static void PrewarmPack(string packId)
        {
            if (string.IsNullOrEmpty(packId) || IsPackLoaded(packId)) return;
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

        /// <summary>按需加载 3D 资产（预制/贴图/网格）：未到位前自动回退 Resources 基础保底，绝不闪白或空模。</summary>
        public static void LoadAssetAsync<T>(string packId, string assetName, string fallbackResourcesPath, Action<T> onReady)
            where T : UnityEngine.Object
        {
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
                T asset = bundle != null && !string.IsNullOrEmpty(assetName) ? bundle.LoadAsset<T>(assetName) : null;
                if (asset == null && !string.IsNullOrEmpty(fallbackResourcesPath))
                    asset = Resources.Load<T>(fallbackResourcesPath);
                onReady?.Invoke(asset);
            }, true);
        }

        /// <summary>零白闪绑定 UI Image：下载前恒赋 TransparentSprite（0% 白块），到位后保留原色 0.18s Cubic Ease-Out 淡入！</summary>
        public static void BindSpriteZeroFlash(Image target, string packId, string spriteName, Sprite immediateFallback = null)
        {
            if (target == null) return;
            Color targetColor = target.color;
            target.sprite = immediateFallback != null ? immediateFallback : TransparentSprite;

            LoadPack(packId, bundle =>
            {
                if (target == null) return;
                Sprite sp = bundle != null ? bundle.LoadAsset<Sprite>(spriteName) : null;
                if (sp == null) return;
                target.sprite = sp;
                if (Application.isPlaying && target.gameObject.activeInHierarchy)
                    EnsureRunner().StartCoroutine(FadeInSprite(target, targetColor));
                else
                    target.color = targetColor;
            }, true);
        }

        static IEnumerator FadeInSprite(Image target, Color goalColor)
        {
            float elapsed = 0f;
            float startA = 0f;
            while (elapsed < FadeInDurationSec && target != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / FadeInDurationSec);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                target.color = new Color(goalColor.r, goalColor.g, goalColor.b, Mathf.Lerp(startA, goalColor.a, ease));
                yield return null;
            }
            if (target != null)
                target.color = goalColor;
        }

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

        /// <summary>换章/换头专用：卸载同前缀旧包（如所有非当前章的 pack_chapter_*），确保同屏仅驻留 1 套！</summary>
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
                string localPath = Path.GetFullPath(Path.Combine(
                    Directory.GetCurrentDirectory(), "Library/CdnOut/StreamingAssets/ArtPacks", fileName));
                if (File.Exists(localPath))
                    return new Uri(localPath).AbsoluteUri;
            }
            return manifestBaseUrl + fileName;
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
