using System.Collections;
using UnityEngine;

namespace DressSort
{
    /// <summary>
    /// 局内全 3D 零 GC 对象池特效引擎：
    /// - 96 枚预分配 3D 立体彩纸/星芒碎片（单一 GPU Instanced 材质 + MaterialPropertyBlock，Update 0 GC）；
    /// - 8 通道整列满款金色流光扫光带（DressBubble3D Mode 3）；
    /// - 8 枚列顶 3D 金丝带完成印章（加载 Stages/charm_ribbon_bow，内置精雕兜底）；
    /// - 3D 翼形金钥匙弧线飞锁解锁动画（加载 Props/prop_wing_key，内置精雕兜底）；
    /// - 支持 EditMode 确定性定格截图（SpawnInstantBurstForSnapshot / ShowInstantSweepForSnapshot）。
    /// </summary>
    public sealed class Board3DFx : MonoBehaviour
    {
        const int ConfettiPoolSize = 96;
        const int MaxCols = 8;

        struct Particle3D
        {
            public Transform tr;
            public MeshRenderer mr;
            public Vector3 pos;
            public Vector3 vel;
            public Vector3 rotEuler;
            public Vector3 rotSpeed;
            public Vector3 baseScale;
            public Color color;
            public float life;
            public float age;
            public float gravity;
            public float drag;
            public float swayAmp;
            public float swayPhase;
            public bool active;
        }

        struct SweepAnim
        {
            public Transform tr;
            public MeshRenderer mr;
            public float elapsed;
            public float duration;
            public bool active;
            public bool frozen;
        }

        struct SealAnim
        {
            public Transform tr;
            public float elapsed;
            public bool active;
            public bool animating;
        }

        static readonly Color[] CandyPalette =
        {
            new Color32(0xFF, 0x5A, 0x8A, 0xFF), // 糖果玫瑰
            new Color32(0x24, 0xC7, 0x96, 0xFF), // 薄荷翡翠
            new Color32(0xFF, 0xC8, 0x3A, 0xFF), // 香槟耀金
            new Color32(0x52, 0xC4, 0xFF, 0xFF), // 晴空糖蓝
            new Color32(0xC2, 0x8E, 0xFF, 0xFF), // 薰衣草紫
            new Color32(0xFF, 0x9A, 0x62, 0xFF), // 暖蜜桃橙
        };

        static readonly int PropColor = Shader.PropertyToID("_Color");
        static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
        static readonly int PropMode = Shader.PropertyToID("_Mode");
        static readonly int PropOpacity = Shader.PropertyToID("_Opacity");
        static readonly int PropSweepProg = Shader.PropertyToID("_SweepProgress");
        static readonly int PropUseMask = Shader.PropertyToID("_UseMaskTint");
        static readonly int PropOutlineW = Shader.PropertyToID("_OutlineWidth");

        Transform fxRoot;
        Material confettiMat;
        Material sweepMat;
        Material sealGoldMat;
        Material sealGemMat;
        Material keyMat;
        MaterialPropertyBlock sharedMpb;

        readonly Particle3D[] particles = new Particle3D[ConfettiPoolSize];
        readonly SweepAnim[] sweeps = new SweepAnim[MaxCols];
        readonly SealAnim[] seals = new SealAnim[MaxCols];
        int activeParticles;
        int nextParticleCursor;

        GameObject flyingKeyGo;
        float feverGlow;
        bool initialized;

        public float FeverIntensity => feverGlow;

        public void Initialize(Transform boardRoot, Shader toonShader, Shader bubbleShader)
        {
            if (initialized) return;
            initialized = true;
            sharedMpb = new MaterialPropertyBlock();

            fxRoot = new GameObject("Board3DFxRoot").transform;
            fxRoot.SetParent(boardRoot, false);
            fxRoot.localPosition = Vector3.zero;

            Shader toon = toonShader ?? Shader.Find("DressSort/ComicToon3D") ?? Shader.Find("Standard");
            Shader bubble = bubbleShader ?? Shader.Find("DressSort/Bubble3D") ?? toon;

            confettiMat = new Material(toon) { name = "Mat_Fx3D_Confetti", enableInstancing = true };
            confettiMat.SetColor(PropColor, Color.white);
            confettiMat.SetFloat(PropUseMask, 0f);
            confettiMat.SetFloat("_SoftWrap", 0f);
            confettiMat.SetFloat("_IsFace", 0.55f);
            confettiMat.SetFloat("_RimStrength", 0.35f);
            confettiMat.SetFloat(PropOutlineW, 0f);

            sweepMat = new Material(bubble) { name = "Mat_Fx3D_Sweep", enableInstancing = true };
            sweepMat.SetColor(PropColor, new Color(1.0f, 0.88f, 0.42f, 1f));
            sweepMat.SetColor(PropRimColor, new Color(1.0f, 0.98f, 0.85f, 1f));
            sweepMat.SetFloat(PropMode, 3.0f);
            sweepMat.SetFloat("_Cull", 0.0f);
            sweepMat.SetFloat(PropOpacity, 1.0f);

            sealGoldMat = new Material(toon) { name = "Mat_Fx3D_SealGold", enableInstancing = true };
            sealGoldMat.SetColor(PropColor, new Color(0.99f, 0.92f, 0.72f, 1f));
            sealGoldMat.SetFloat("_SoftWrap", 1f);
            sealGoldMat.SetFloat("_SpecStrength", 0.42f);
            sealGoldMat.SetFloat("_SpecPower", 28f);
            sealGoldMat.SetFloat("_RimStrength", 0.35f);
            sealGoldMat.SetFloat(PropOutlineW, 0.0020f);
            sealGoldMat.SetColor("_OutlineColor", new Color(0.55f, 0.36f, 0.20f, 1f));

            sealGemMat = new Material(toon) { name = "Mat_Fx3D_SealGem", enableInstancing = true };
            Texture2D rackTrim = Resources.Load<Texture2D>("Dress3D/Textures/rack_ch1_wardrobe");
            if (rackTrim != null) sealGemMat.mainTexture = rackTrim;
            sealGemMat.SetColor(PropColor, rackTrim != null ? Color.white : new Color(1.0f, 0.40f, 0.62f, 1f));
            sealGemMat.SetFloat("_SoftWrap", 1f);
            sealGemMat.SetFloat("_SpecStrength", 0.50f);
            sealGemMat.SetFloat("_SpecPower", 36f);
            sealGemMat.SetFloat("_RimStrength", 0.30f);

            keyMat = new Material(toon) { name = "Mat_Fx3D_WingKey" };
            Texture2D keyTex = Resources.Load<Texture2D>("Dress3D/Props/prop_wing_key");
            if (keyTex != null) keyMat.mainTexture = keyTex;
            keyMat.SetColor(PropColor, keyTex != null ? Color.white : new Color(1.0f, 0.84f, 0.34f, 1f));
            keyMat.SetFloat("_SoftWrap", 1f);
            keyMat.SetFloat("_SpecStrength", 0.45f);
            keyMat.SetFloat("_SpecPower", 30f);
            keyMat.SetFloat("_RimStrength", 0.35f);

            BuildConfettiPool();
            BuildSweepPool();
            BuildSealPool();
            BuildFlyingKey();
        }

        void BuildConfettiPool()
        {
            Mesh quadMesh = BuildDoubleSidedCardMesh();
            Transform poolHost = new GameObject("ConfettiPool").transform;
            poolHost.SetParent(fxRoot, false);

            for (int i = 0; i < ConfettiPoolSize; i++)
            {
                var go = new GameObject("Confetti_" + i);
                go.transform.SetParent(poolHost, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = quadMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = confettiMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);

                particles[i] = new Particle3D
                {
                    tr = go.transform,
                    mr = mr,
                    active = false,
                };
            }
        }

        void BuildSweepPool()
        {
            Transform sweepHost = new GameObject("SweepPool").transform;
            sweepHost.SetParent(fxRoot, false);

            for (int i = 0; i < MaxCols; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "ColSweep_" + i;
                DestroyCollider(go);
                go.transform.SetParent(sweepHost, false);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = sweepMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                go.SetActive(false);

                sweeps[i] = new SweepAnim
                {
                    tr = go.transform,
                    mr = mr,
                    active = false,
                };
            }
        }

        void BuildSealPool()
        {
            GameObject ribbonPrefab = Resources.Load<GameObject>("Dress3D/Stages/charm_ribbon_bow");
            Transform sealHost = new GameObject("SealPool").transform;
            sealHost.SetParent(fxRoot, false);

            for (int i = 0; i < MaxCols; i++)
            {
                GameObject sealRoot = new GameObject("ColSeal_" + i);
                sealRoot.transform.SetParent(sealHost, false);

                // 精致珠光香槟金细圆徽底托 + 放大主体 3D 丝带蝴蝶结（柔和高级，告别生硬黄圆盘）
                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                disc.name = "GoldDisc";
                DestroyCollider(disc);
                disc.transform.SetParent(sealRoot.transform, false);
                disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                disc.transform.localScale = new Vector3(0.32f, 0.028f, 0.32f);
                disc.GetComponent<MeshRenderer>().sharedMaterial = sealGoldMat;

                if (ribbonPrefab != null)
                {
                    GameObject bow = Instantiate(ribbonPrefab, sealRoot.transform, false);
                    bow.name = "RibbonBow";
                    bow.transform.localPosition = new Vector3(0f, 0f, -0.055f);
                    bow.transform.localRotation = Quaternion.identity;
                    bow.transform.localScale = Vector3.one * 1.18f;
                    foreach (var mr in bow.GetComponentsInChildren<MeshRenderer>(true))
                        mr.sharedMaterial = sealGemMat;
                }
                else
                {
                    // 精致玫瑰糖果蝴蝶结与中心宝石
                    GameObject gem = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    gem.name = "CenterGem";
                    DestroyCollider(gem);
                    gem.transform.SetParent(sealRoot.transform, false);
                    gem.transform.localPosition = new Vector3(0f, 0f, -0.055f);
                    gem.transform.localScale = new Vector3(0.18f, 0.18f, 0.10f);
                    gem.GetComponent<MeshRenderer>().sharedMaterial = sealGemMat;

                    GameObject wingL = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wingL.name = "BowL";
                    DestroyCollider(wingL);
                    wingL.transform.SetParent(sealRoot.transform, false);
                    wingL.transform.localPosition = new Vector3(-0.18f, 0f, -0.05f);
                    wingL.transform.localRotation = Quaternion.Euler(0f, 0f, 16f);
                    wingL.transform.localScale = new Vector3(0.22f, 0.13f, 0.05f);
                    wingL.GetComponent<MeshRenderer>().sharedMaterial = sealGemMat;

                    GameObject wingR = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    wingR.name = "BowR";
                    DestroyCollider(wingR);
                    wingR.transform.SetParent(sealRoot.transform, false);
                    wingR.transform.localPosition = new Vector3(0.18f, 0f, -0.05f);
                    wingR.transform.localRotation = Quaternion.Euler(0f, 0f, -16f);
                    wingR.transform.localScale = new Vector3(0.22f, 0.13f, 0.05f);
                    wingR.GetComponent<MeshRenderer>().sharedMaterial = sealGemMat;
                }

                sealRoot.SetActive(false);
                seals[i] = new SealAnim { tr = sealRoot.transform, active = false };
            }
        }

        void BuildFlyingKey()
        {
            GameObject keyPrefab = Resources.Load<GameObject>("Dress3D/Props/prop_wing_key");
            if (keyPrefab != null)
            {
                flyingKeyGo = Instantiate(keyPrefab, fxRoot, false);
                flyingKeyGo.name = "FlyingWingKey3D";
                foreach (var mr in flyingKeyGo.GetComponentsInChildren<MeshRenderer>(true))
                    mr.sharedMaterial = keyMat;
            }
            else
            {
                flyingKeyGo = new GameObject("FlyingWingKey3D_Fallback");
                flyingKeyGo.transform.SetParent(fxRoot, false);
                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                DestroyCollider(head);
                head.transform.SetParent(flyingKeyGo.transform, false);
                head.transform.localPosition = new Vector3(0f, 0.16f, 0f);
                head.transform.localScale = new Vector3(0.22f, 0.22f, 0.08f);
                head.GetComponent<MeshRenderer>().sharedMaterial = keyMat;

                GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                DestroyCollider(shaft);
                shaft.transform.SetParent(flyingKeyGo.transform, false);
                shaft.transform.localPosition = new Vector3(0f, -0.08f, 0f);
                shaft.transform.localScale = new Vector3(0.065f, 0.18f, 0.065f);
                shaft.GetComponent<MeshRenderer>().sharedMaterial = keyMat;

                GameObject wL = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(wL);
                wL.transform.SetParent(flyingKeyGo.transform, false);
                wL.transform.localPosition = new Vector3(-0.18f, 0.18f, 0f);
                wL.transform.localRotation = Quaternion.Euler(0f, 0f, 22f);
                wL.transform.localScale = new Vector3(0.20f, 0.09f, 0.04f);
                wL.GetComponent<MeshRenderer>().sharedMaterial = sealGemMat;

                GameObject wR = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(wR);
                wR.transform.SetParent(flyingKeyGo.transform, false);
                wR.transform.localPosition = new Vector3(0.18f, 0.18f, 0f);
                wR.transform.localRotation = Quaternion.Euler(0f, 0f, -22f);
                wR.transform.localScale = new Vector3(0.20f, 0.09f, 0.04f);
                wR.GetComponent<MeshRenderer>().sharedMaterial = sealGemMat;
            }
            flyingKeyGo.SetActive(false);
        }

        static Mesh BuildDoubleSidedCardMesh()
        {
            var m = new Mesh { name = "Fx3D_DoubleCard" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            m.normals = new[]
            {
                Vector3.back, Vector3.back, Vector3.back, Vector3.back,
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward,
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7 };
            return m;
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) Destroy(c);
            else DestroyImmediate(c);
        }

        public void ClearAll()
        {
            for (int i = 0; i < ConfettiPoolSize; i++)
            {
                particles[i].active = false;
                if (particles[i].tr != null)
                    particles[i].tr.gameObject.SetActive(false);
            }
            activeParticles = 0;

            for (int i = 0; i < MaxCols; i++)
            {
                sweeps[i].active = false;
                sweeps[i].frozen = false;
                if (sweeps[i].tr != null)
                    sweeps[i].tr.gameObject.SetActive(false);

                seals[i].active = false;
                seals[i].animating = false;
                if (seals[i].tr != null)
                    seals[i].tr.gameObject.SetActive(false);
            }
            if (flyingKeyGo != null) flyingKeyGo.SetActive(false);
            feverGlow = 0f;
        }

        public void BurstConfetti(Vector3 worldPos, int count, float spread = 1.45f)
        {
            if (!initialized) return;
            Vector3 localPos = fxRoot.InverseTransformPoint(worldPos);
            for (int n = 0; n < count; n++)
            {
                int idx = AcquireParticleSlot();
                float angle = (n / (float)Mathf.Max(1, count)) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                float speed = Random.Range(1.6f, 3.8f) * spread;
                Color c = CandyPalette[n % CandyPalette.Length];

                ref Particle3D p = ref particles[idx];
                p.pos = localPos + new Vector3(Random.Range(-0.18f, 0.18f), Random.Range(-0.15f, 0.15f), -0.35f);
                p.vel = new Vector3(Mathf.Cos(angle) * speed * 0.72f, Mathf.Abs(Mathf.Sin(angle)) * speed + 1.4f, Random.Range(-0.85f, -0.15f));
                p.rotEuler = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f));
                p.rotSpeed = new Vector3(Random.Range(-320f, 320f), Random.Range(-420f, 420f), Random.Range(-280f, 280f));
                bool ribbon = (n % 3) != 0;
                p.baseScale = ribbon ? new Vector3(0.09f, 0.22f, 1f) : new Vector3(0.14f, 0.14f, 1f);
                p.color = c;
                p.life = Random.Range(0.75f, 1.35f);
                p.age = 0f;
                p.gravity = 5.4f;
                p.drag = 1.35f;
                p.swayAmp = Random.Range(0.4f, 1.1f);
                p.swayPhase = Random.Range(0f, 6.28f);
                p.active = true;

                p.tr.localPosition = p.pos;
                p.tr.localEulerAngles = p.rotEuler;
                p.tr.localScale = p.baseScale;
                p.tr.gameObject.SetActive(true);
                ApplyParticleColor(p.mr, p.color);
            }
        }

        public void BurstSparkles(Vector3 worldPos, Color tint, int count = 10)
        {
            if (!initialized) return;
            Vector3 localPos = fxRoot.InverseTransformPoint(worldPos);
            for (int n = 0; n < count; n++)
            {
                int idx = AcquireParticleSlot();
                float a = (n / (float)Mathf.Max(1, count)) * Mathf.PI * 2f;
                float spd = Random.Range(1.2f, 2.5f);
                ref Particle3D p = ref particles[idx];
                p.pos = localPos + new Vector3(0f, 0f, -0.30f);
                p.vel = new Vector3(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd + 0.6f, -0.35f);
                p.rotEuler = new Vector3(0f, 0f, 45f);
                p.rotSpeed = new Vector3(0f, 0f, Random.Range(-220f, 220f));
                p.baseScale = new Vector3(0.12f, 0.12f, 1f);
                p.color = Color.Lerp(tint, Color.white, 0.35f);
                p.life = Random.Range(0.32f, 0.56f);
                p.age = 0f;
                p.gravity = 1.2f;
                p.drag = 2.6f;
                p.swayAmp = 0f;
                p.swayPhase = 0f;
                p.active = true;

                p.tr.localPosition = p.pos;
                p.tr.localEulerAngles = p.rotEuler;
                p.tr.localScale = p.baseScale;
                p.tr.gameObject.SetActive(true);
                ApplyParticleColor(p.mr, p.color);
            }
        }

        public void PlayColumnSweep(int col, Vector3 columnCenterWorld, float width, float height)
        {
            if (!initialized || col < 0 || col >= MaxCols) return;
            ref SweepAnim s = ref sweeps[col];
            s.tr.localPosition = fxRoot.InverseTransformPoint(columnCenterWorld) + new Vector3(0f, 0f, -0.52f);
            s.tr.localScale = new Vector3(width * 1.06f, height, 1f);
            s.elapsed = 0f;
            s.duration = 0.52f;
            s.active = true;
            s.frozen = false;
            s.tr.gameObject.SetActive(true);
            UpdateSweepMpb(s.mr, 0.0f, 1.0f);
        }

        public void SetColumnSeal(int col, bool visible, Vector3 worldPos, bool popAnimate)
        {
            if (!initialized || col < 0 || col >= MaxCols) return;
            ref SealAnim s = ref seals[col];
            s.active = visible;
            if (!visible)
            {
                s.animating = false;
                if (s.tr != null) s.tr.gameObject.SetActive(false);
                return;
            }
            s.tr.localPosition = fxRoot.InverseTransformPoint(worldPos) + new Vector3(0f, 0f, -0.55f);
            s.tr.gameObject.SetActive(true);
            if (popAnimate && Application.isPlaying)
            {
                s.elapsed = 0f;
                s.animating = true;
                s.tr.localScale = Vector3.one * 0.01f;
            }
            else
            {
                s.animating = false;
                s.tr.localScale = Vector3.one;
            }
        }

        public void PulseFever(int combo)
        {
            feverGlow = Mathf.Clamp01(0.35f + combo * 0.22f);
        }

        public IEnumerator PlayKeyFlight(Vector3 fromWorld, Vector3 toWorld, System.Action onArrive)
        {
            if (!initialized || flyingKeyGo == null)
            {
                onArrive?.Invoke();
                yield break;
            }
            Vector3 p0 = fxRoot.InverseTransformPoint(fromWorld) + new Vector3(0f, 0f, -0.55f);
            Vector3 p2 = fxRoot.InverseTransformPoint(toWorld) + new Vector3(0f, 0f, -0.62f);
            Vector3 p1 = (p0 + p2) * 0.5f + new Vector3(0f, 1.45f, -0.95f);

            flyingKeyGo.SetActive(true);
            flyingKeyGo.transform.localScale = Vector3.one * 1.25f;
            float elapsed = 0f;
            const float dur = 0.42f;
            int sparkCount = 0;
            while (elapsed < dur)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / dur);
                float e = 1f - (1f - u) * (1f - u) * (1f - u);
                float omt = 1f - e;
                Vector3 pos = omt * omt * p0 + 2f * omt * e * p1 + e * e * p2;
                flyingKeyGo.transform.localPosition = pos;
                flyingKeyGo.transform.localRotation = Quaternion.Euler(0f, e * 540f, Mathf.Sin(e * Mathf.PI) * 28f);

                if (sparkCount < 4 && u > (sparkCount + 1) * 0.20f)
                {
                    sparkCount++;
                    BurstSparkles(fxRoot.TransformPoint(pos), new Color(1f, 0.86f, 0.32f, 1f), 4);
                }
                yield return null;
            }

            flyingKeyGo.SetActive(false);
            BurstConfetti(toWorld, 18, 1.15f);
            onArrive?.Invoke();
        }

        /// <summary>EditMode 确定性截图入口：立刻在指定列生成可见的 3D 满屏彩纸爆发 + 扫光中段 + 3D 金丝带完成印章！</summary>
        public void TriggerInstantClearSnapshot(int col, Vector3 columnCenterWorld, Vector3 sealWorldPos, float width, float height)
        {
            if (!initialized || col < 0 || col >= MaxCols) return;

            SetColumnSeal(col, true, sealWorldPos, false);

            ref SweepAnim s = ref sweeps[col];
            s.tr.localPosition = fxRoot.InverseTransformPoint(columnCenterWorld) + new Vector3(0f, 0f, -0.52f);
            s.tr.localScale = new Vector3(width * 1.08f, height, 1f);
            s.active = true;
            s.frozen = true;
            s.tr.gameObject.SetActive(true);
            UpdateSweepMpb(s.mr, 0.56f, 0.95f);

            Vector3 localCenter = fxRoot.InverseTransformPoint(columnCenterWorld);
            const int snapCount = 26;
            for (int i = 0; i < snapCount; i++)
            {
                int idx = AcquireParticleSlot();
                float a = (i / (float)snapCount) * Mathf.PI * 2f + 0.19f;
                float r = 0.42f + (i % 4) * 0.34f;
                ref Particle3D p = ref particles[idx];
                p.pos = localCenter + new Vector3(Mathf.Cos(a) * r * 0.92f, Mathf.Sin(a) * r * 1.45f + 0.45f, -0.68f - (i % 3) * 0.08f);
                p.vel = Vector3.zero;
                p.rotEuler = new Vector3(25f + i * 31f, 15f + i * 47f, i * 29f);
                p.rotSpeed = Vector3.zero;
                p.baseScale = (i % 3 != 0) ? new Vector3(0.11f, 0.26f, 1f) : new Vector3(0.16f, 0.16f, 1f);
                p.color = CandyPalette[i % CandyPalette.Length];
                p.life = 10f;
                p.age = 0f;
                p.gravity = 0f;
                p.drag = 0f;
                p.swayAmp = 0f;
                p.active = true;

                p.tr.localPosition = p.pos;
                p.tr.localEulerAngles = p.rotEuler;
                p.tr.localScale = p.baseScale;
                p.tr.gameObject.SetActive(true);
                ApplyParticleColor(p.mr, p.color);
            }
        }

        int AcquireParticleSlot()
        {
            for (int n = 0; n < ConfettiPoolSize; n++)
            {
                int idx = (nextParticleCursor + n) % ConfettiPoolSize;
                if (!particles[idx].active)
                {
                    nextParticleCursor = (idx + 1) % ConfettiPoolSize;
                    activeParticles++;
                    return idx;
                }
            }
            int reuse = nextParticleCursor;
            nextParticleCursor = (nextParticleCursor + 1) % ConfettiPoolSize;
            return reuse;
        }

        void ApplyParticleColor(MeshRenderer mr, Color col)
        {
            sharedMpb.Clear();
            sharedMpb.SetColor(PropColor, col);
            sharedMpb.SetFloat(PropUseMask, 0f);
            sharedMpb.SetFloat(PropOutlineW, 0f);
            mr.SetPropertyBlock(sharedMpb);
        }

        void UpdateSweepMpb(MeshRenderer mr, float progress, float opacity)
        {
            sharedMpb.Clear();
            sharedMpb.SetColor(PropColor, new Color(1.0f, 0.88f, 0.42f, 1f));
            sharedMpb.SetColor(PropRimColor, new Color(1.0f, 0.98f, 0.86f, 1f));
            sharedMpb.SetFloat(PropMode, 3.0f);
            sharedMpb.SetFloat(PropSweepProg, progress);
            sharedMpb.SetFloat(PropOpacity, opacity);
            mr.SetPropertyBlock(sharedMpb);
        }

        void Update()
        {
            if (!initialized || !Application.isPlaying) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            if (feverGlow > 0f)
                feverGlow = Mathf.Max(0f, feverGlow - dt * 0.35f);

            if (activeParticles > 0)
            {
                for (int i = 0; i < ConfettiPoolSize; i++)
                {
                    ref Particle3D p = ref particles[i];
                    if (!p.active) continue;
                    p.age += dt;
                    if (p.age >= p.life)
                    {
                        p.active = false;
                        p.tr.gameObject.SetActive(false);
                        activeParticles = Mathf.Max(0, activeParticles - 1);
                        continue;
                    }
                    p.vel.y -= p.gravity * dt;
                    float damp = Mathf.Exp(-p.drag * dt);
                    p.vel.x *= damp;
                    p.vel.z *= damp;
                    p.pos += p.vel * dt;
                    if (p.swayAmp > 0f)
                        p.pos.x += Mathf.Sin(p.age * 4.5f + p.swayPhase) * p.swayAmp * dt;
                    p.rotEuler += p.rotSpeed * dt;

                    float remain = Mathf.Clamp01((p.life - p.age) / Mathf.Min(0.32f, p.life * 0.45f));
                    p.tr.localPosition = p.pos;
                    p.tr.localEulerAngles = p.rotEuler;
                    p.tr.localScale = p.baseScale * remain;
                }
            }

            for (int c = 0; c < MaxCols; c++)
            {
                ref SweepAnim s = ref sweeps[c];
                if (s.active && !s.frozen)
                {
                    s.elapsed += dt;
                    float u = Mathf.Clamp01(s.elapsed / s.duration);
                    if (u >= 1f)
                    {
                        s.active = false;
                        s.tr.gameObject.SetActive(false);
                    }
                    else
                    {
                        float prog = Mathf.Lerp(-0.1f, 1.15f, u);
                        float fade = Mathf.Sin(u * Mathf.PI);
                        UpdateSweepMpb(s.mr, prog, fade);
                    }
                }

                ref SealAnim seal = ref seals[c];
                if (seal.active && seal.animating)
                {
                    seal.elapsed += dt;
                    float u = Mathf.Clamp01(seal.elapsed / 0.34f);
                    float scale = Ease.OutBack(u, 2.2f);
                    seal.tr.localScale = Vector3.one * Mathf.Max(0.01f, scale);
                    if (u >= 1f)
                    {
                        seal.animating = false;
                        seal.tr.localScale = Vector3.one;
                    }
                }
            }
        }

        void OnDestroy()
        {
            SafeDestroy(confettiMat);
            SafeDestroy(sweepMat);
            SafeDestroy(sealGoldMat);
            SafeDestroy(sealGemMat);
            SafeDestroy(keyMat);
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
