using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 棋盘 2.5D 烘图解析器 + 局内手持/飞行真 3D 翻面舞台（与 mori-rosa 战车同款离屏 RT 架构）。
    /// - 静态 64 格棋盘走 Blender 离线烘焙的 2.5D 立体迷你裙精灵（Board25D/dress_{id}），0 额外 DrawCall；
    /// - 手里拿着 & 飞行翻圈的那 1 件走单张 256x256 4xMSAA 离屏 3D 舞台，实现真 360° Y 轴立体翻面！
    /// </summary>
    public static class BoardDress25DCache
    {
        public static bool Use25D = true;
        const string Board25DRoot = "Dress3D/Board25D/";
        static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Sprite> PropCache = new Dictionary<string, Sprite>();

        public static Sprite Resolve(ItemDef item)
        {
            if (item == null) return null;
            if (!Use25D || string.IsNullOrEmpty(item.id))
                return item.icon;

            if (item.id == "mystery")
                return ResolveProp("prop_mystery_box", item.icon);

            if (item.slot != ItemSlot.Dress)
                return item.icon;

            if (Cache.TryGetValue(item.id, out Sprite cached) && cached != null)
                return cached;

            Sprite sp25 = Resources.Load<Sprite>(Board25DRoot + "dress_" + item.id);
            if (sp25 == null)
                sp25 = ArtPackLoader.TryGetBoard25DSpriteCached(item.id);
            if (sp25 == null)
            {
                string canonical = GameDatabase.CanonicalId(item.id);
                if (!string.IsNullOrEmpty(canonical) && canonical != item.id)
                {
                    sp25 = Resources.Load<Sprite>(Board25DRoot + "dress_" + canonical)
                        ?? ArtPackLoader.TryGetBoard25DSpriteCached(canonical);
                }
            }
            if (sp25 != null)
                Cache[item.id] = sp25;
            return sp25 != null ? sp25 : item.icon;
        }

        /// <summary>解析与 2.5D 烘焙裙同棚同质感的混元 3D 关卡道具图（prop_mystery_box/gold_lock/wing_key/retro_alarm/victory_box）。</summary>
        public static Sprite ResolveProp(string propKey, Sprite fallback = null)
        {
            if (!Use25D || string.IsNullOrEmpty(propKey))
                return fallback;

            if (PropCache.TryGetValue(propKey, out Sprite cached))
                return cached != null ? cached : fallback;

            Sprite sp = Resources.Load<Sprite>(Board25DRoot + propKey);
            PropCache[propKey] = sp;
            return sp != null ? sp : fallback;
        }

        public static void ClearCache()
        {
            Cache.Clear();
            PropCache.Clear();
        }
    }

    public sealed class FlyingDress3DRig : MonoBehaviour
    {
        const string ResBase = "Dress3D/";
        static readonly Dictionary<string, GameObject> ModelCache = new Dictionary<string, GameObject>();

        RenderTexture rt;
        GameObject studioRoot;
        Camera rigCam;
        Transform pitchRoot;
        Transform spinRoot;
        GameObject activeModel;
        string activeModelKey;

        Shader toonShader;
        Shader premulUiShader;
        Material dressMat;
        Material uiMat;

        RawImage overlay;
        Image boundSource;
        float swayClock;
        bool flightActive;
        float flightYawDeg;
        float flightPitchDeg;

        public bool IsReady => rt != null && studioRoot != null;

        public static bool CanCreate()
        {
            return Resources.Load<GameObject>(ResBase + "BoardModels/mini_teal_sailor") != null;
        }

        public static FlyingDress3DRig Create(Transform host)
        {
            var go = new GameObject("FlyingDress3DRig");
            go.transform.SetParent(host, false);
            var rig = go.AddComponent<FlyingDress3DRig>();
            rig.BuildStudio();
            return rig;
        }

        void BuildStudio()
        {
            toonShader = Resources.Load<Shader>(ResBase + "Shaders/DressComicToon")
                ?? Shader.Find("DressSort/ComicToon3D")
                ?? Shader.Find("Standard");
            premulUiShader = Resources.Load<Shader>(ResBase + "Shaders/DressPremulUI")
                ?? Shader.Find("DressSort/PremulUI");

            // 统一使用 512x512 超采样 RT（与顶栏 512x512 Board25D 精灵完全 1:1 等清，杜绝 WebGL1 192px 发糊！）
            int res = 512;
            rt = new RenderTexture(res, res, 16, RenderTextureFormat.ARGB32)
            {
                name = "FlyingDress3D_RT",
                antiAliasing = 4,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            rt.Create();

            dressMat = new Material(toonShader) { name = "Mat_MiniBoardDress3D" };
            dressMat.SetColor("_ShadowTint", new Color(0.91f, 0.86f, 0.92f, 1f));
            dressMat.SetFloat("_OutlineWidth", 0.0f);
            dressMat.SetFloat("_IsFace", 0.30f);
            dressMat.SetFloat("_RimStrength", 0.20f);
            dressMat.SetVector("_LightDir", new Vector4(-0.34f, 0.70f, -0.62f, 0f));

            if (premulUiShader != null)
            {
                uiMat = new Material(premulUiShader) { name = "Mat_FlyingDress3D_UI" };
                // 与顶栏 2.5D 烘焙裙在手机实际显示像素完全 1:1 对齐的浓郁可可棕漫画外描边 + 贴纸白边！
                uiMat.SetColor("_OutlineColor", new Color(0.24f, 0.12f, 0.14f, 1f));
                uiMat.SetFloat("_OutlinePx", 6.8f);
                uiMat.SetColor("_StickerColor", new Color(1.0f, 0.995f, 0.985f, 1f));
                uiMat.SetFloat("_StickerPx", 8.0f);
            }

            studioRoot = new GameObject("FlyingDress3DStudio");
            studioRoot.transform.position = new Vector3(760f, 520f, 0f);

            var camGo = new GameObject("MiniDressCam");
            camGo.transform.SetParent(studioRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.02f, -3.2f);
            rigCam = camGo.AddComponent<Camera>();
            rigCam.orthographic = true;
            rigCam.orthographicSize = 0.58f;
            rigCam.nearClipPlane = 0.2f;
            rigCam.farClipPlane = 12f;
            rigCam.clearFlags = CameraClearFlags.SolidColor;
            rigCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            rigCam.targetTexture = rt;
            rigCam.allowMSAA = true;
            rigCam.allowHDR = false;
            rigCam.depth = -35;

            pitchRoot = new GameObject("Pitch").transform;
            pitchRoot.SetParent(studioRoot.transform, false);
            // 负 X 倾角：与棋盘 2.5D 20° 轻俯视保持一致（看到精致领口与立体肩线，不露裙底暗面）
            pitchRoot.localRotation = Quaternion.Euler(-14f, 0f, 0f);

            spinRoot = new GameObject("Spin").transform;
            spinRoot.SetParent(pitchRoot, false);
        }

        /// <summary>将 3D 离屏迷你裙叠加到指定 UI 槽位（手持或正在飞行翻圈的那件）。</summary>
        public bool BindTo(Image sourceImage, ItemDef dress)
        {
            if (!IsReady || sourceImage == null || dress == null || dress.slot != ItemSlot.Dress)
            {
                ReleaseOverlay();
                return false;
            }

            string id = dress.id;
            GameObject prefab = LoadMiniModel(id);
            if (prefab == null)
            {
                // 其余未单独建 3D 迷你裙的款式在 PoC 中自动保持 2D/2.5D 图不硬套
                ReleaseOverlay();
                return false;
            }

            if (boundSource != null && boundSource != sourceImage)
                RestoreSourceVisual(boundSource);

            boundSource = sourceImage;
            if (activeModelKey != id || activeModel == null)
            {
                if (activeModel != null) SafeDestroy(activeModel);
                activeModel = Instantiate(prefab, spinRoot, false);
                activeModel.transform.localPosition = Vector3.zero;
                activeModel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                activeModel.transform.localScale = Vector3.one;
                activeModelKey = id;

                Texture2D tex = Resources.Load<Texture2D>(ResBase + "Textures/dress_" + id);
                if (tex != null) dressMat.mainTexture = tex;
                dressMat.SetColor("_Color", Color.white);
                foreach (var mr in activeModel.GetComponentsInChildren<MeshRenderer>(true))
                    mr.sharedMaterial = dressMat;
            }

            // 隐藏原 2D Image 本体（但保留 RectTransform / 位置 / 缩放驱动）并挂上 3D RawImage 覆盖层
            Color c = sourceImage.color;
            sourceImage.color = new Color(c.r, c.g, c.b, 0f);

            if (overlay == null)
            {
                var ovGo = new GameObject("MiniDress3DOverlay", typeof(RectTransform), typeof(RawImage));
                overlay = ovGo.GetComponent<RawImage>();
                overlay.raycastTarget = false;
                overlay.texture = rt;
                if (uiMat != null) overlay.material = uiMat;
            }
            overlay.transform.SetParent(sourceImage.transform, false);
            var rtRect = overlay.rectTransform;
            rtRect.anchorMin = Vector2.zero;
            rtRect.anchorMax = Vector2.one;
            rtRect.offsetMin = new Vector2(-10f, -10f);
            rtRect.offsetMax = new Vector2(10f, 10f);
            overlay.gameObject.SetActive(true);
            studioRoot.SetActive(true);
            flightActive = false;
            return true;
        }

        public void SetFlightSpin(float yawDegrees, float arcProgress01)
        {
            flightActive = true;
            flightYawDeg = yawDegrees;
            flightPitchDeg = -14f - Mathf.Sin(arcProgress01 * Mathf.PI) * 12f;
            if (pitchRoot != null) pitchRoot.localRotation = Quaternion.Euler(flightPitchDeg, 0f, 0f);
            if (spinRoot != null) spinRoot.localRotation = Quaternion.Euler(0f, flightYawDeg, 0f);
        }

        public void EndFlight()
        {
            flightActive = false;
            flightYawDeg = 0f;
            flightPitchDeg = -14f;
            if (pitchRoot != null) pitchRoot.localRotation = Quaternion.Euler(flightPitchDeg, 0f, 0f);
            if (spinRoot != null) spinRoot.localRotation = Quaternion.identity;
        }

        public void RenderNow()
        {
            if (rigCam != null && rt != null && studioRoot != null && studioRoot.activeSelf)
                rigCam.Render();
        }

        public void ReleaseOverlay()
        {
            if (boundSource != null)
            {
                RestoreSourceVisual(boundSource);
                boundSource = null;
            }
            if (overlay != null)
            {
                overlay.transform.SetParent(transform, false);
                overlay.gameObject.SetActive(false);
            }
            if (studioRoot != null)
                studioRoot.SetActive(false);
            flightActive = false;
        }

        static void RestoreSourceVisual(Image img)
        {
            if (img == null) return;
            Color c = img.color;
            img.color = new Color(c.r, c.g, c.b, 1f);
        }

        static GameObject LoadMiniModel(string dressId)
        {
            if (string.IsNullOrEmpty(dressId)) return null;
            if (ModelCache.TryGetValue(dressId, out GameObject cached))
                return cached;
            GameObject loaded = Resources.Load<GameObject>(ResBase + "BoardModels/mini_" + dressId);
            ModelCache[dressId] = loaded;
            return loaded;
        }

        void Update()
        {
            if (!IsReady || !studioRoot.activeSelf || spinRoot == null) return;
            if (boundSource == null)
            {
                ReleaseOverlay();
                return;
            }
            if (flightActive)
            {
                pitchRoot.localRotation = Quaternion.Euler(flightPitchDeg, 0f, 0f);
                spinRoot.localRotation = Quaternion.Euler(0f, flightYawDeg, 0f);
            }
            else
            {
                swayClock += Time.deltaTime;
                pitchRoot.localRotation = Quaternion.Euler(-14f + Mathf.Sin(swayClock * 2.1f) * 3.5f, 0f, 0f);
                spinRoot.localRotation = Quaternion.Euler(0f, Mathf.Sin(swayClock * 1.9f) * 19f, 0f);
            }
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void OnDestroy()
        {
            ReleaseOverlay();
            if (rigCam != null) rigCam.targetTexture = null;
            if (studioRoot != null) SafeDestroy(studioRoot);
            if (rt != null)
            {
                rt.Release();
                SafeDestroy(rt);
            }
            if (dressMat != null) SafeDestroy(dressMat);
            if (uiMat != null) SafeDestroy(uiMat);
        }
    }
}
