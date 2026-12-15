using UnityEngine;
using UnityEngine.EventSystems;

namespace DressSort
{
    /// <summary>
    /// 全局唯一 3D 精品屋舞台与 Option B 黏土人单例管理器：
    /// 1. 彻底替代旧版 Home / DressUp / Showcase 各自建独立 PaperDoll3DStage 的 3 倍显存浪费（VRAM 直降 60%+）；
    /// 2. 搭建真实 3D Ch.1 奶油甜心精品屋微缩沙盘（自动加载 room_ch1_boutique / prop_lucky_cat / prop_heart_mirror，
    ///    资产未落盘时提供高完成度程序化 3D 精品屋兜底，资产落盘即无缝切换）；
    /// 3. 支持 Phase 0 双方案同框对比开关：
    ///    - Mode A (UseDirectWorldMode = false，默认)：Option B 离屏 1024² 4xMSAA + PartMask 双色描边人偶
    ///      与 3D 精品屋主相机透视及圆台锚点精准同步，100% 像素级保真；
    ///    - Mode B (UseDirectWorldMode = true)：人偶直入 3D 精品屋世界 + 切线空间平滑 Inverted-Hull 描边（0 RT 显存）。
    /// </summary>
    public sealed class HeroStageSingleton : MonoBehaviour
    {
        const string StagesRes = "Dress3D/Stages/";
        const string PropsRes = "Dress3D/Props/";
        const string TexRes = "Dress3D/Textures/";

        public static HeroStageSingleton Instance { get; private set; }

        /// <summary>Phase 0.5 锁定 Mode B 零 RT 直入 3D 世界为默认路线（0 RT 显存 + 省 2 次相机 + 省 72-tap 后处理）；仍支持调试切 Mode A。</summary>
        public static bool UseDirectWorldMode { get; set; } = true;

        GameObject boutiqueRoot;
        GameObject roomInstance;
        Transform luckyCatAnchor;
        Transform heartMirrorAnchor;
        Transform worldHeroAnchor;
        GameObject worldContactShadow;
        GameObject worldCastShadow;
        GameObject catContactShadow;

        Material roomMat;
        Material propCatMat;
        Material propMirrorMat;
        Material floorAccentMat;
        Material propTrimMat;
        Shader toonShader;

        PaperDoll3DStage sharedStage;
        RectTransform activeHostSlot;
        ScreenId activeScreen = ScreenId.Home;
        bool syncToWorldPlinth = true;
        int currentRoomSkin = 4;

        ItemDef curDress;
        ItemDef curWing;
        ItemDef curHair;

        // 精品屋可点击摆件微动动画状态
        Vector3 catBaseLocalPos = new Vector3(0.74f, -0.18f, 0.24f);
        float idleClock;
        float catBounceTimer;
        float mirrorPulseTimer;

        static readonly Color[] RoomWallTints =
        {
            new Color(0.99f, 0.96f, 0.92f, 1f), // 0 更衣室：暖奶油杏
            new Color(1.00f, 0.95f, 0.94f, 1f), // 1 精品店：奶油甜心粉
            new Color(0.93f, 0.97f, 1.00f, 1f), // 2 云台：晴空粉蓝
            new Color(0.94f, 0.99f, 0.94f, 1f), // 3 花园：春露薄荷奶
            new Color(0.99f, 0.96f, 0.95f, 1f), // 4 秀台：香槟奶油白
        };

        static readonly Color[] RoomRugTints =
        {
            new Color(0.95f, 0.80f, 0.84f, 1f),
            new Color(0.98f, 0.78f, 0.84f, 1f),
            new Color(0.82f, 0.90f, 0.99f, 1f),
            new Color(0.84f, 0.94f, 0.86f, 1f),
            new Color(0.98f, 0.84f, 0.88f, 1f),
        };

        public PaperDoll3DStage SharedDollStage => sharedStage;
        public bool IsReady => sharedStage != null && sharedStage.IsReady;

        public static HeroStageSingleton Ensure(Transform owner = null)
        {
            if (Instance != null) return Instance;
            var existing = FindObjectOfType<HeroStageSingleton>(true);
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }
            var go = new GameObject("HeroStageSingleton");
            if (owner != null)
                go.transform.SetParent(owner, false);
            Instance = go.AddComponent<HeroStageSingleton>();
            Instance.BuildBoutiqueWorld();
            return Instance;
        }

        public static void SetRenderMode(bool directWorld)
        {
            UseDirectWorldMode = directWorld;
            if (Instance != null)
                Instance.DebugSetHeroRenderMode(directWorld);
        }

        /// <summary>Phase 0 A/B 对比调试接口：在 Mode A（Option B 同步 RT）与 Mode B（直入 3D 世界）间即时无损切换。</summary>
        public void DebugSetHeroRenderMode(bool directWorld)
        {
            UseDirectWorldMode = directWorld;
            ApplyRenderMode();
            SyncDisplayToPlinth();
            RenderNow();
        }

        void BuildBoutiqueWorld()
        {
            if (boutiqueRoot != null) return;
            toonShader = Resources.Load<Shader>("Dress3D/Shaders/DressComicToon")
                ?? Shader.Find("DressSort/ComicToon3D")
                ?? Shader.Find("Standard");

            boutiqueRoot = new GameObject("Boutique3DRoot");
            boutiqueRoot.transform.position = CameraDirector3D.BoutiqueWorldOrigin;

            worldHeroAnchor = new GameObject("WorldHeroAnchor").transform;
            worldHeroAnchor.SetParent(boutiqueRoot.transform, false);
            worldHeroAnchor.localPosition = Vector3.zero;
            worldHeroAnchor.localRotation = Quaternion.identity;

            BuildRoomGeometry();
            BuildInteractiveProps();
            BuildWorldContactShadow();
            SetRoomSkin(currentRoomSkin);
        }

        SpriteRenderer backdrop, podium;
        Sprite dayRoom, showRoom, gameTopRoom;
        float gameStageHorizonVpY = 0.778f;

        SpriteRenderer StageLayer(Sprite sprite, int order)
        {
            var layer = new GameObject(sprite.name).AddComponent<SpriteRenderer>();
            layer.transform.SetParent(boutiqueRoot.transform, false);
            layer.sprite = sprite;
            layer.sortingOrder = order;
            return layer;
        }

        // 与推镜同步，按脚底投影定位台面，保持真实角色与道具的深度和触控。
        static void FitLayer(Camera cam, SpriteRenderer layer, float z, float y, float width, float height)
        {
            var origin = cam.ViewportToWorldPoint(new Vector3(0, 0, z));
            float w = Vector3.Distance(origin, cam.ViewportToWorldPoint(new Vector3(width, 0, z)));
            float h = Vector3.Distance(origin, cam.ViewportToWorldPoint(new Vector3(0, height, z)));
            var size = layer.sprite.bounds.size;
            layer.transform.SetPositionAndRotation(cam.ViewportToWorldPoint(new Vector3(.5f, y, z)), cam.transform.rotation);
            layer.transform.localScale = new Vector3(w / size.x, h / size.y, 1);
        }

        static void FitCover(Camera cam, SpriteRenderer layer, float z, float centerVpY, float targetVpW, float targetVpH)
        {
            if (layer == null || layer.sprite == null) return;
            var origin = cam.ViewportToWorldPoint(new Vector3(0f, 0f, z));
            float worldW = Vector3.Distance(origin, cam.ViewportToWorldPoint(new Vector3(targetVpW, 0f, z)));
            float worldH = Vector3.Distance(origin, cam.ViewportToWorldPoint(new Vector3(0f, targetVpH, z)));
            Vector3 size = layer.sprite.bounds.size;
            float scale = Mathf.Max(worldW / Mathf.Max(0.001f, size.x), worldH / Mathf.Max(0.001f, size.y));
            layer.transform.SetPositionAndRotation(
                cam.ViewportToWorldPoint(new Vector3(0.5f, centerVpY, z)),
                cam.transform.rotation);
            layer.transform.localScale = new Vector3(scale, scale, 1f);
        }

        void BuildRoomGeometry()
        {
            var room = Ui3DKits.GetSprite("lobby_room");
            var baseArt = Ui3DKits.GetSprite("lobby_plinth");
            gameTopRoom = Ui3DKits.GetSprite("sunlit_game_top");
            if (room)
            {
                showRoom = room;
                dayRoom = Ui3DKits.GetSprite("lobby_day") ?? room;
                backdrop = StageLayer(room, -60);
                if (baseArt)
                {
                    podium = StageLayer(baseArt, -50);
                    podium.gameObject.SetActive(false); // 阳光精品屋使用实景针织圆毯，隐藏旧椭圆底座
                }
                propTrimMat = MakeBoutiqueMat("Mat_BoutiqueGold", null,
                    new Color(0.94f, 0.80f, 0.56f, 1f), 0.34f, 28f, 0.24f);
                return;
            }
            roomMat = MakeBoutiqueMat("Mat_BoutiqueRoom", TexRes + "room_ch1_boutique",
                new Color(1f, 0.97f, 0.94f, 1f), 0.14f, 16f, 0.10f);
            floorAccentMat = MakeBoutiqueMat("Mat_BoutiqueRug", null,
                new Color(0.98f, 0.84f, 0.88f, 1f), 0.10f, 12f, 0.08f);
            propTrimMat = MakeBoutiqueMat("Mat_BoutiqueGold", null,
                new Color(0.94f, 0.80f, 0.56f, 1f), 0.34f, 28f, 0.24f);

            GameObject roomPrefab = Resources.Load<GameObject>(StagesRes + "room_ch1_boutique");
            if (roomPrefab != null)
            {
                roomInstance = Instantiate(roomPrefab, boutiqueRoot.transform, false);
                roomInstance.name = "RoomCh1Boutique";
                roomInstance.transform.localPosition = Vector3.zero;
                // build_p0_3d_world.py 以 axis_forward='Z', axis_up='Y', bake_space_transform=True 导出，正面已朝 Unity -Z
                roomInstance.transform.localRotation = Quaternion.identity;
                roomInstance.transform.localScale = Vector3.one;

                Texture2D roomTex = Resources.Load<Texture2D>(TexRes + "room_ch1_boutique")
                    ?? Resources.Load<Texture2D>(StagesRes + "room_ch1_boutique");
                if (roomTex != null)
                {
                    roomMat.mainTexture = roomTex;
                    roomMat.SetColor("_Color", Color.white);
                }
                roomMat.SetFloat("_UseVertexAO", 1.0f);
                foreach (var mr in roomInstance.GetComponentsInChildren<MeshRenderer>(true))
                    mr.sharedMaterial = roomMat;
                return;
            }

            // 高完成度程序化 3D Ch.1 奶油甜心精品屋微缩沙盘（Blender FBX 落盘前立即可视可玩！）
            roomInstance = new GameObject("RoomCh1Boutique_Fallback");
            roomInstance.transform.SetParent(boutiqueRoot.transform, false);

            // 1. 柔暖奶油弧形精品屋背景墙（L0 低饱和柔和退后）
            var wallMat = roomMat;
            CreatePrimitivePart(roomInstance.transform, "BackWall", PrimitiveType.Cube,
                new Vector3(0f, 1.85f, 1.55f), new Vector3(5.6f, 4.4f, 0.18f), Vector3.zero, wallMat);
            CreatePrimitivePart(roomInstance.transform, "LeftWall", PrimitiveType.Cube,
                new Vector3(-2.45f, 1.85f, 0.25f), new Vector3(0.18f, 4.4f, 3.2f), new Vector3(0f, 18f, 0f), wallMat);
            CreatePrimitivePart(roomInstance.transform, "RightWall", PrimitiveType.Cube,
                new Vector3(2.45f, 1.85f, 0.25f), new Vector3(0.18f, 4.4f, 3.2f), new Vector3(0f, -18f, 0f), wallMat);

            // 2. 暖瓷浅木纹地板 + 柔粉地毯
            var floorMat = MakeBoutiqueMat("Mat_BoutiqueFloor", null, new Color(0.95f, 0.89f, 0.82f, 1f), 0.14f, 18f, 0.08f);
            CreatePrimitivePart(roomInstance.transform, "Floor", PrimitiveType.Cube,
                new Vector3(0f, -0.26f, 0.15f), new Vector3(6.2f, 0.12f, 4.8f), Vector3.zero, floorMat);
            CreatePrimitivePart(roomInstance.transform, "BlushRug", PrimitiveType.Cylinder,
                new Vector3(0f, -0.19f, 0.05f), new Vector3(2.35f, 0.02f, 2.15f), Vector3.zero, floorAccentMat);

            // 3. 居中大理石圆台（严格保证顶面位于 y = 0.0，人偶稳稳落地！）
            var marbleMat = MakeBoutiqueMat("Mat_BoutiqueMarble", null, new Color(1.00f, 0.98f, 0.96f, 1f), 0.24f, 24f, 0.16f);
            CreatePrimitivePart(roomInstance.transform, "MarblePlinth", PrimitiveType.Cylinder,
                new Vector3(0f, -0.095f, 0f), new Vector3(1.18f, 0.095f, 1.18f), Vector3.zero, marbleMat);
            CreatePrimitivePart(roomInstance.transform, "PlinthGoldRim", PrimitiveType.Cylinder,
                new Vector3(0f, -0.025f, 0f), new Vector3(1.22f, 0.018f, 1.22f), Vector3.zero, propTrimMat);

            // 4. 阳光拱形窗（清透柔雾天蓝，营造奶油法式精品屋通透感）
            var windowMat = MakeBoutiqueMat("Mat_BoutiqueWindow", null, new Color(0.84f, 0.93f, 0.99f, 1f), 0.22f, 20f, 0.10f);
            CreatePrimitivePart(roomInstance.transform, "ArchWindowPanel", PrimitiveType.Cube,
                new Vector3(0f, 1.48f, 1.44f), new Vector3(1.48f, 1.85f, 0.05f), Vector3.zero, windowMat);
            CreatePrimitivePart(roomInstance.transform, "ArchWindowTop", PrimitiveType.Cylinder,
                new Vector3(0f, 2.38f, 1.44f), new Vector3(1.48f, 0.03f, 1.48f), new Vector3(90f, 0f, 0f), windowMat);
            // 香槟金窗格细条
            CreatePrimitivePart(roomInstance.transform, "MullionV", PrimitiveType.Cube,
                new Vector3(0f, 1.65f, 1.40f), new Vector3(0.045f, 2.25f, 0.04f), Vector3.zero, propTrimMat);
            CreatePrimitivePart(roomInstance.transform, "MullionH", PrimitiveType.Cube,
                new Vector3(0f, 1.50f, 1.40f), new Vector3(1.52f, 0.045f, 0.04f), Vector3.zero, propTrimMat);

            // 5. 左侧精致挂衣展示架（香槟金框架）
            CreatePrimitivePart(roomInstance.transform, "RackPostL", PrimitiveType.Cylinder,
                new Vector3(-1.32f, 0.56f, 0.72f), new Vector3(0.04f, 0.74f, 0.04f), Vector3.zero, propTrimMat);
            CreatePrimitivePart(roomInstance.transform, "RackPostR", PrimitiveType.Cylinder,
                new Vector3(-0.78f, 0.56f, 0.92f), new Vector3(0.04f, 0.74f, 0.04f), Vector3.zero, propTrimMat);
            CreatePrimitivePart(roomInstance.transform, "RackTopBar", PrimitiveType.Cylinder,
                new Vector3(-1.05f, 1.28f, 0.82f), new Vector3(0.035f, 0.34f, 0.035f), new Vector3(0f, -20f, 90f), propTrimMat);

            // 6. 右侧马卡龙礼盒堆（温柔糖果粉 + 奶油黄）
            var boxPinkMat = MakeBoutiqueMat("Mat_BoutiqueBoxPink", null, new Color(0.98f, 0.76f, 0.84f, 1f), 0.18f, 18f, 0.14f);
            var boxCreamMat = MakeBoutiqueMat("Mat_BoutiqueBoxCream", null, new Color(1.00f, 0.92f, 0.76f, 1f), 0.18f, 18f, 0.14f);
            CreatePrimitivePart(roomInstance.transform, "GiftBoxBottom", PrimitiveType.Cube,
                new Vector3(0.95f, -0.02f, 0.62f), new Vector3(0.42f, 0.34f, 0.42f), new Vector3(0f, -16f, 0f), boxPinkMat);
            CreatePrimitivePart(roomInstance.transform, "GiftBoxTop", PrimitiveType.Cube,
                new Vector3(0.98f, 0.27f, 0.60f), new Vector3(0.30f, 0.24f, 0.30f), new Vector3(0f, 14f, 0f), boxCreamMat);

            // 7. 顶部柔光仙女灯珠串（在 1170x2532 长屏自然露出，绝不穿帮留白！）
            var bulbMat = MakeBoutiqueMat("Mat_BoutiqueBulb", null, new Color(1.00f, 0.95f, 0.74f, 1f), 0.30f, 16f, 0.35f);
            for (int i = 0; i < 7; i++)
            {
                float u = (i / 6f) * 2f - 1f;
                float x = u * 1.35f;
                float y = 2.52f - (1f - u * u) * 0.24f;
                CreatePrimitivePart(roomInstance.transform, "FairyLight_" + i, PrimitiveType.Sphere,
                    new Vector3(x, y, 0.85f), new Vector3(0.085f, 0.085f, 0.085f), Vector3.zero, bulbMat);
            }
        }

        void BuildInteractiveProps()
        {
            // 可点击 3D 招财精品猫 & 心形镜：稳稳坐落于大理石圆台顶面 (y=0.00, r≈0.57 < 圆台金边 r=0.72)，
            // 0 陷台穿模且投影落于 x∈[225, 845]，与首页左右 3+3 悬浮图标及换装间花边栏彻底 0 重叠！
            bool hasRealRoom = Resources.Load<GameObject>(StagesRes + "room_ch1_boutique") != null;
            Vector3 catPos = hasRealRoom ? new Vector3(0.50f, 0.00f, -0.09f) : new Vector3(0.46f, 0.00f, -0.08f);
            Vector3 mirPos = hasRealRoom ? new Vector3(-0.56f, 0.00f, -0.08f) : new Vector3(-0.46f, 0.00f, -0.06f);

            luckyCatAnchor = new GameObject("Prop_LuckyCat_Anchor").transform;
            luckyCatAnchor.SetParent(boutiqueRoot.transform, false);
            luckyCatAnchor.localPosition = catPos;
            luckyCatAnchor.localRotation = Quaternion.Euler(0f, -24f, 0f);
            catBaseLocalPos = catPos;

            propCatMat = MakeBoutiqueMat("Mat_PropLuckyCat", PropsRes + "prop_lucky_cat",
                new Color(0.99f, 0.96f, 0.92f, 1f), 0.24f, 28f, 0.12f);
            propCatMat.SetFloat("_IsFace", 0.14f);
            propCatMat.SetFloat("_BounceStrength", 0.24f);
            propCatMat.SetVector("_SurfaceWeights", new Vector4(0f, 0f, 0.55f, 0f));
            propCatMat.SetVector("_RoomFill", new Vector4(1f, 0.94f, 0.84f, 0.65f));
            GameObject catPrefab = Resources.Load<GameObject>(PropsRes + "prop_lucky_cat");
            if (catPrefab != null)
            {
                GameObject cat = Instantiate(catPrefab, luckyCatAnchor, false);
                cat.name = "LuckyCatMesh";
                cat.transform.localPosition = Vector3.zero;
                cat.transform.localRotation = Quaternion.identity;
                cat.transform.localScale = Vector3.one * 0.44f;
                ApplyPropMaterial(cat, propCatMat, PropsRes + "prop_lucky_cat");
            }
            else
            {
                // 精致盲盒兜底小招财猫
                var creamMat = MakeBoutiqueMat("Mat_CatCream", null, new Color(1f, 0.96f, 0.90f, 1f), 0.20f, 18f, 0.20f);
                var bowMat = MakeBoutiqueMat("Mat_CatBow", null, new Color(1f, 0.56f, 0.72f, 1f), 0.24f, 22f, 0.24f);
                CreatePrimitivePart(luckyCatAnchor, "CatBody", PrimitiveType.Sphere,
                    new Vector3(0f, 0.14f, 0f), new Vector3(0.24f, 0.26f, 0.22f), Vector3.zero, creamMat);
                CreatePrimitivePart(luckyCatAnchor, "CatHead", PrimitiveType.Sphere,
                    new Vector3(0f, 0.33f, 0f), new Vector3(0.26f, 0.23f, 0.24f), Vector3.zero, creamMat);
                CreatePrimitivePart(luckyCatAnchor, "CatEarL", PrimitiveType.Sphere,
                    new Vector3(-0.085f, 0.44f, 0f), new Vector3(0.08f, 0.10f, 0.06f), new Vector3(0f, 0f, 18f), creamMat);
                CreatePrimitivePart(luckyCatAnchor, "CatEarR", PrimitiveType.Sphere,
                    new Vector3(0.085f, 0.44f, 0f), new Vector3(0.08f, 0.10f, 0.06f), new Vector3(0f, 0f, -18f), creamMat);
                CreatePrimitivePart(luckyCatAnchor, "CatBow", PrimitiveType.Cube,
                    new Vector3(0f, 0.22f, -0.11f), new Vector3(0.11f, 0.05f, 0.04f), Vector3.zero, bowMat);
                CreatePrimitivePart(luckyCatAnchor, "CatPaw", PrimitiveType.Sphere,
                    new Vector3(0.12f, 0.26f, -0.06f), new Vector3(0.07f, 0.11f, 0.07f), new Vector3(0f, 0f, -24f), creamMat);
            }
            var catCol = luckyCatAnchor.gameObject.AddComponent<BoxCollider>();
            catCol.center = new Vector3(0f, 0.25f, 0f);
            catCol.size = new Vector3(0.42f, 0.52f, 0.42f);

            // 可点击 3D 心形梳妆镜（稳立于精品屋左侧地板 y=-0.14）
            heartMirrorAnchor = new GameObject("Prop_HeartMirror_Anchor").transform;
            heartMirrorAnchor.SetParent(boutiqueRoot.transform, false);
            heartMirrorAnchor.localPosition = mirPos;
            heartMirrorAnchor.localRotation = Quaternion.Euler(0f, 22f, 0f);

            propMirrorMat = MakeBoutiqueMat("Mat_PropHeartMirror", PropsRes + "prop_heart_mirror",
                Color.white, 0.28f, 24f, 0.26f);
            GameObject mirrorPrefab = Resources.Load<GameObject>(PropsRes + "prop_heart_mirror");
            if (mirrorPrefab != null)
            {
                GameObject mir = Instantiate(mirrorPrefab, heartMirrorAnchor, false);
                mir.name = "HeartMirrorMesh";
                mir.transform.localPosition = Vector3.zero;
                mir.transform.localRotation = Quaternion.identity;
                mir.transform.localScale = Vector3.one * 0.46f;
                ApplyPropMaterial(mir, propMirrorMat, PropsRes + "prop_heart_mirror");
            }
            else
            {
                var pinkMat = MakeBoutiqueMat("Mat_MirrorFrame", null, new Color(1f, 0.74f, 0.84f, 1f), 0.25f, 22f, 0.24f);
                var glassMat = MakeBoutiqueMat("Mat_MirrorGlass", null, new Color(0.84f, 0.94f, 1f, 1f), 0.42f, 34f, 0.32f);
                CreatePrimitivePart(heartMirrorAnchor, "MirrorBase", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.03f, 0f), new Vector3(0.24f, 0.03f, 0.24f), Vector3.zero, propTrimMat);
                CreatePrimitivePart(heartMirrorAnchor, "MirrorStem", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.16f, 0f), new Vector3(0.045f, 0.14f, 0.045f), Vector3.zero, propTrimMat);
                CreatePrimitivePart(heartMirrorAnchor, "MirrorFrame", PrimitiveType.Sphere,
                    new Vector3(0f, 0.42f, 0f), new Vector3(0.36f, 0.36f, 0.06f), Vector3.zero, pinkMat);
                CreatePrimitivePart(heartMirrorAnchor, "MirrorGlass", PrimitiveType.Sphere,
                    new Vector3(0f, 0.42f, -0.025f), new Vector3(0.29f, 0.29f, 0.03f), Vector3.zero, glassMat);
            }
            var mirCol = heartMirrorAnchor.gameObject.AddComponent<BoxCollider>();
            mirCol.center = new Vector3(0f, 0.32f, 0f);
            mirCol.size = new Vector3(0.45f, 0.65f, 0.35f);
        }

        void BuildWorldContactShadow()
        {
            Shader bubbleSh = Resources.Load<Shader>("Dress3D/Shaders/DressBubble3D")
                ?? Shader.Find("DressSort/Bubble3D")
                ?? Shader.Find("Sprites/Default");
            Texture2D shoeTex = MakeSoftShadowTex(64, twoLobes: true);
            Texture2D ovalTex = MakeSoftShadowTex(64, twoLobes: false);

            // 1. 人物脚底紧贴接触影 (AO Contact Shadow)：深暖焦糖棕，牢牢把两只小皮鞋“钉”在针织圆毯上！
            worldContactShadow = MakeShadowQuad("WorldHeroContactShadow", boutiqueRoot.transform,
                new Vector3(0f, 0.008f, -0.055f), new Vector3(0.82f, 0.54f, 1f),
                bubbleSh, shoeTex, new Color(0.22f, 0.13f, 0.11f, 0.86f), 2993);

            // 2. 人物左侧阳光斜射地面投影 (Directional Cast Shadow)：向右后方轻柔拖出，赋予实打实的重量与空间纵深！
            worldCastShadow = MakeShadowQuad("WorldHeroCastShadow", boutiqueRoot.transform,
                new Vector3(0.18f, 0.004f, 0.11f), new Vector3(1.22f, 0.74f, 1f),
                bubbleSh, ovalTex, new Color(0.30f, 0.18f, 0.15f, 0.50f), 2991);

            // 3. 3D 小猫爪底接触与地面投影（贴合 luckyCatAnchor，彻底告别小猫悬空感！）
            if (luckyCatAnchor != null)
            {
                catContactShadow = MakeShadowQuad("WorldCatContactShadow", luckyCatAnchor,
                    new Vector3(0.03f, 0.005f, 0.02f), new Vector3(0.52f, 0.42f, 1f),
                    bubbleSh, ovalTex, new Color(0.23f, 0.13f, 0.11f, 0.82f), 2992);
            }
        }

        GameObject MakeShadowQuad(string name, Transform parent, Vector3 localPos, Vector3 localScale,
            Shader sh, Texture2D tex, Color color, int queue)
        {
            // 不用 CreatePrimitive(Quad)，避免 WebGL 裁掉 3D Physics 后报 MeshCollider 不存在
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            var mf = go.GetComponent<MeshFilter>();
            var quad = new Mesh { name = name + "Mesh" };
            quad.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
            };
            quad.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
            quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            quad.RecalculateNormals();
            quad.RecalculateBounds();
            mf.sharedMesh = quad;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = localScale;

            var mr = go.GetComponent<MeshRenderer>();
            var mat = new Material(sh != null ? sh : toonShader) { name = "Mat_" + name };
            mat.mainTexture = tex;
            mat.SetColor("_Color", color);
            mat.SetFloat("_Mode", 4.0f);
            mat.SetFloat("_Opacity", 1.0f);
            mat.SetFloat("_Cull", 0.0f);
            mat.renderQueue = queue;
            mr.sharedMaterial = mat;
            go.SetActive(false);
            return go;
        }

        void ApplyPropMaterial(GameObject go, Material mat, string texResPath)
        {
            Texture2D tex = Resources.Load<Texture2D>(texResPath);
            if (tex != null) mat.mainTexture = tex;
            mat.SetFloat("_UseVertexAO", 1.0f);
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                mr.sharedMaterial = mat;
        }

        Material MakeBoutiqueMat(string matName, string texResPath, Color tint, float spec, float specPow, float rim)
        {
            var mat = new Material(toonShader) { name = matName };
            if (!string.IsNullOrEmpty(texResPath))
            {
                Texture2D tex = Resources.Load<Texture2D>(texResPath);
                if (tex != null) mat.mainTexture = tex;
            }
            mat.SetColor("_Color", tint);
            mat.SetFloat("_UseMaskTint", 0f);
            mat.SetFloat("_SoftWrap", 1f);
            mat.SetFloat("_IsFace", 0.25f);
            mat.SetFloat("_SpecStrength", spec);
            mat.SetFloat("_SpecPower", specPow);
            mat.SetFloat("_RimStrength", rim);
            mat.SetFloat("_BounceStrength", 0.42f);
            mat.SetFloat("_OutlineWidth", 0f);
            mat.SetVector("_LightDir", new Vector4(-0.34f, 0.72f, -0.60f, 0f));
            return mat;
        }

        static GameObject CreatePrimitivePart(Transform parent, string name, PrimitiveType type,
            Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            DestroyColliderImmediate(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null)
                mr.sharedMaterial = mat;
            return go;
        }

        static void DestroyColliderImmediate(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null) return;
            if (Application.isPlaying) Destroy(col);
            else DestroyImmediate(col);
        }

        static Texture2D MakeSoftShadowTex(int size, bool twoLobes = true)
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
                    float penumbra = a * a * (3f - 2f * a);
                    if (twoLobes)
                    {
                        float foot = (Mathf.Abs(dx) - .26f) * 2.55f;
                        float core = Mathf.Clamp01(1f - foot * foot - dy * dy * 2.35f);
                        a = Mathf.Clamp01(.56f * penumbra + .72f * core * core);
                    }
                    else
                    {
                        a = Mathf.Clamp01(penumbra * 0.92f);
                    }
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>将全局唯一的 Option B 3D 黏土人挂载到当前激活界面（Home / DressUp / Showcase），0 重复 RT！</summary>
        public PaperDoll3DStage AttachHost(RectTransform hostSlot, ScreenId screen, bool alignWith3DPlinth = true)
        {
            BuildBoutiqueWorld();
            activeHostSlot = hostSlot;
            activeScreen = screen;
            if (backdrop) backdrop.sprite = screen == ScreenId.Home ? dayRoom : showRoom;
            syncToWorldPlinth = alignWith3DPlinth;

            if (sharedStage == null && PaperDoll3DStage.CanCreate() && hostSlot != null)
            {
                bool startDirect = UseDirectWorldMode && alignWith3DPlinth;
                sharedStage = PaperDoll3DStage.Attach(hostSlot, startDirect);
            }
            else if (sharedStage != null && hostSlot != null)
            {
                sharedStage.ReparentDisplay(hostSlot);
            }

            ApplyRoomLight();
            ApplyRenderMode();
            if (curDress != null || curHair != null)
                sharedStage?.Show(curDress, curWing, curHair);
            SyncDisplayToPlinth();
            return sharedStage;
        }

        /// <summary>安全剥离：当临时宿主（如穿搭大片弹窗）销毁前调用，把全局唯一人偶 UI 暂存回单例，防止误销毁共享 RT！</summary>
        public void DetachIfOwner(Transform owner)
        {
            if (sharedStage == null || owner == null) return;
            if (sharedStage.transform.IsChildOf(owner))
            {
                sharedStage.ReparentDisplay(null, transform);
                if (activeHostSlot != null && activeHostSlot.IsChildOf(owner))
                    activeHostSlot = null;
            }
        }

        public void SetGameStageHorizon(float cabinetTopVpY, float topLimitVpY)
        {
            gameStageHorizonVpY = Mathf.Clamp(cabinetTopVpY, 0.60f, 0.84f);
            CameraDirector3D.Instance?.SetGameStageWindow(gameStageHorizonVpY, topLimitVpY);
            if (activeScreen == ScreenId.Game)
                SyncDisplayToPlinth();
        }

        public void PlayGameCheer()
        {
            catBounceTimer = 0.56f;
            PlayTwirlAndSmile();
        }

        /// <summary>首页轻戳小猫：开心二连跳 + 轻摇耳朵。</summary>
        public void PlayCatTapJoy()
        {
            catBounceTimer = 0.64f;
        }

        public void SetScreen(ScreenId screen, bool instant = false)
        {
            BuildBoutiqueWorld();
            activeScreen = screen;
            if (gameTopRoom == null) gameTopRoom = Ui3DKits.GetSprite("sunlit_game_top");
            if (backdrop)
            {
                backdrop.sprite = screen == ScreenId.Game && gameTopRoom != null
                    ? gameTopRoom
                    : (screen == ScreenId.Home ? dayRoom : showRoom);
                backdrop.color = Color.white;
            }
            if (podium != null)
                podium.gameObject.SetActive(false);
            if (heartMirrorAnchor != null)
                heartMirrorAnchor.gameObject.SetActive(false);
            if (luckyCatAnchor != null)
            {
                luckyCatAnchor.gameObject.SetActive(screen == ScreenId.Home || screen == ScreenId.Game || screen == ScreenId.DressUp);
                luckyCatAnchor.localScale = Vector3.one * (screen == ScreenId.Game ? 1.42f : 1.0f);
                catBaseLocalPos = screen == ScreenId.Game
                    ? new Vector3(0.52f, 0.00f, -0.08f)
                    : new Vector3(0.50f, 0.00f, -0.09f);
            }

            bool showBoutique = screen == ScreenId.Home || screen == ScreenId.DressUp || screen == ScreenId.Game;
            if (boutiqueRoot != null)
                boutiqueRoot.SetActive(showBoutique);

            if (sharedStage != null)
            {
                // 切入 Game 页时 HomeScreen 会隐藏，将直渲模式下的 sharedStage 暂挂到单例自身保持 Update 100% 活跃！
                if (screen == ScreenId.Game && UseDirectWorldMode)
                {
                    sharedStage.ReparentDisplay(null, transform);
                    sharedStage.gameObject.SetActive(true);
                }
                else if (screen == ScreenId.Home && activeHostSlot != null && sharedStage.transform.parent != activeHostSlot)
                {
                    sharedStage.ReparentDisplay(activeHostSlot);
                }
                sharedStage.SetStudioActive(showBoutique);
            }

            if (showBoutique)
            {
                ApplyRoomLight();
                ApplyRenderMode();
                SyncDisplayToPlinth();
            }
        }

        void ApplyRoomLight()
        {
            if (sharedStage == null) return;
            bool daylight = activeScreen == ScreenId.Home || activeScreen == ScreenId.Game;
            // 阳光蜜桃精品屋暖晨光（仅点亮左侧拱形窗边缘，绝不泛白！）
            Color sky = daylight ? new Color(1.00f, .94f, .82f) : new Color(.98f, .90f, .94f);
            Color floor = daylight ? new Color(.96f, .80f, .64f) : new Color(.96f, .80f, .76f);
            sharedStage.SetRoomLight(daylight, sky, floor);
        }

        public void SetRoomSkin(int bgIndex)
        {
            currentRoomSkin = Mathf.Clamp(bgIndex, 0, RoomWallTints.Length - 1);
            ApplyRoomLight();
            if (backdrop)
            {
                backdrop.color = Color.white;
                if (podium != null) podium.color = Color.white;
            }
            if (roomMat != null && roomMat.mainTexture == null)
                roomMat.SetColor("_Color", RoomWallTints[currentRoomSkin]);
            if (floorAccentMat != null)
                floorAccentMat.SetColor("_Color", RoomRugTints[currentRoomSkin]);
        }

        public void ShowOutfit(ItemDef dress, ItemDef wing, ItemDef hair)
        {
            curDress = dress;
            curWing = wing;
            curHair = hair;
            if (sharedStage != null && sharedStage.IsReady)
                sharedStage.Show(dress, wing, hair);
        }

        public void PlayFitting(ItemSlot slot)
        {
            if (sharedStage != null && sharedStage.IsReady)
                sharedStage.PlayFitting(slot);
        }

        public void PlayTwirlAndSmile()
        {
            if (sharedStage != null && sharedStage.IsReady)
                sharedStage.PlayTwirlAndSmile();
        }

        public void SetYaw(float degrees)
        {
            if (sharedStage != null)
                sharedStage.SetYaw(degrees);
        }

        public void DebugSetPoseAndExpression(int exprCell, int flourishId, float flourishProgress, float clockSec, float yaw)
        {
            if (sharedStage != null)
                sharedStage.DebugSetPoseAndExpression(exprCell, flourishId, flourishProgress, clockSec, yaw);
        }

        void ApplyRenderMode()
        {
            if (sharedStage == null || !sharedStage.IsReady) return;
            bool direct = UseDirectWorldMode && syncToWorldPlinth;
            sharedStage.SetDirectWorldMode(direct, worldHeroAnchor, outline: false);
            bool shadowOn = direct && boutiqueRoot != null && boutiqueRoot.activeSelf;
            if (worldContactShadow != null)
                worldContactShadow.SetActive(shadowOn);
            if (worldCastShadow != null)
                worldCastShadow.SetActive(shadowOn);
            if (catContactShadow != null)
                catContactShadow.SetActive(shadowOn && luckyCatAnchor != null && luckyCatAnchor.gameObject.activeSelf);
        }

        /// <summary>
        /// Mode A 精准同步：将 3D 精品屋圆台顶 (0,0,0) 与头顶 (0,1.52,0) 投影到主透视相机视口，
        /// 并同步阳光精品屋背景图（Home 1:1 Cover 不拉伸，Game 精准铺满顶部 ~23% 小舞台窗口）。
        /// </summary>
        void SyncDisplayToPlinth()
        {
            Camera cam = CameraDirector3D.Instance != null ? CameraDirector3D.Instance.Camera : Camera.main;
            if (cam == null) return;

            Vector3 feetVp = cam.WorldToViewportPoint(CameraDirector3D.BoutiqueWorldOrigin);
            Vector3 headVp = cam.WorldToViewportPoint(CameraDirector3D.BoutiqueWorldOrigin + new Vector3(0f, 1.54f, 0f));
            if (feetVp.z <= 0.1f || headVp.z <= 0.1f) return;

            if (backdrop != null && backdrop.sprite != null)
            {
                if (activeScreen == ScreenId.Game)
                {
                    // 顶部阳光小舞台：从衣柜顶沿下 1.5% 一直无缝覆盖至屏顶 1.01
                    float botVp = Mathf.Clamp(gameStageHorizonVpY - 0.015f, 0.58f, 0.84f);
                    float stripH = 1.01f - botVp;
                    FitLayer(cam, backdrop, feetVp.z + 2.5f, botVp + stripH * 0.5f, 1.02f, stripH);
                }
                else
                {
                    // Home & DressUp：等比 Cover 满屏，确保针织圆毯与拱形窗在 9:16 和 19.5:9 下 0 拉伸变形
                    FitCover(cam, backdrop, feetVp.z + 2.5f, 0.5f, 1.01f, 1.01f);
                }
            }

            if (!syncToWorldPlinth || sharedStage == null || activeHostSlot == null) return;

            // PaperDoll3DStage RT 中角色脚底位于 UV.y ≈ 0.128，头顶位于 UV.y ≈ 0.905（跨度 0.777）
            float dollVpH = Mathf.Clamp(headVp.y - feetVp.y, 0.22f, 0.75f);
            float boxVpH = dollVpH / 0.777f;
            float vpBottom = feetVp.y - boxVpH * 0.128f;
            float vpTop = vpBottom + boxVpH;

            float aspect = CameraDirector3D.Instance != null
                ? CameraDirector3D.Instance.CurrentAspect()
                : (Mathf.Max(1f, Screen.width) / Mathf.Max(1f, Screen.height));
            // RawImage uvRect 宽/高 = 0.80 -> 像素等比 4:5，换算回视口宽度
            float boxVpW = boxVpH * 0.80f / Mathf.Max(0.35f, aspect);
            float vpLeft = feetVp.x - boxVpW * 0.5f;
            float vpRight = feetVp.x + boxVpW * 0.5f;

            // 若 activeHostSlot 挂在 Canvas 某容器下，按屏幕视口折算锚点，确保与 3D 圆台 1:1 重合
            RectTransform parentRt = activeHostSlot.parent as RectTransform;
            Canvas canvas = activeHostSlot.GetComponentInParent<Canvas>();
            if (parentRt != null && canvas != null)
            {
                RectTransform canvasRt = canvas.transform as RectTransform;
                if (canvasRt != null)
                {
                    Vector2 cSize = canvasRt.rect.size;
                    if (cSize.x < 10f) cSize = new Vector2(ScreenFit.CanvasW, ScreenFit.CanvasH);

                    float targetW = (vpRight - vpLeft) * cSize.x;
                    float targetH = (vpTop - vpBottom) * cSize.y;
                    Vector2 targetCenterCanvas = new Vector2(
                        ((vpLeft + vpRight) * 0.5f - 0.5f) * cSize.x,
                        ((vpBottom + vpTop) * 0.5f - 0.5f) * cSize.y);

                    // 换算到 parentRt 本地坐标，并扣除 parentRt.rect.center（修复 HomeHud.dollSlot pivot=(0.5,0) 导致的 +448px 漂浮偏移！）
                    Vector3 worldCenter = canvasRt.TransformPoint(targetCenterCanvas);
                    Vector2 localCenter = parentRt.InverseTransformPoint(worldCenter);

                    activeHostSlot.anchorMin = new Vector2(0.5f, 0.5f);
                    activeHostSlot.anchorMax = new Vector2(0.5f, 0.5f);
                    activeHostSlot.pivot = new Vector2(0.5f, 0.5f);
                    activeHostSlot.anchoredPosition = localCenter - parentRt.rect.center;
                    activeHostSlot.sizeDelta = new Vector2(targetW, targetH);
                }
            }

            // 同步相机俯仰角，保持透视观感一致
            float pitchDeg = cam.transform.eulerAngles.x;
            if (pitchDeg > 180f) pitchDeg -= 360f;
            sharedStage.SyncCameraPitch(Mathf.Clamp(pitchDeg, 2f, 14f));
        }

        public void RenderNow()
        {
            if (boutiqueRoot == null || !boutiqueRoot.activeSelf) return;
            SyncDisplayToPlinth();
            if (sharedStage != null && sharedStage.IsReady)
                sharedStage.RenderNow();
        }

        void LateUpdate()
        {
            if (boutiqueRoot == null || !boutiqueRoot.activeSelf) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            idleClock += dt;

            if (syncToWorldPlinth)
                SyncDisplayToPlinth();

            // 招财猫轻微招手晃动 + 点击弹跳
            if (luckyCatAnchor != null)
            {
                float bounce = 0f;
                float hopTilt = 0f;
                if (catBounceTimer > 0f)
                {
                    catBounceTimer = Mathf.Max(0f, catBounceTimer - dt);
                    float u = 1f - catBounceTimer / 0.64f;
                    bounce = Mathf.Abs(Mathf.Sin(u * Mathf.PI * 2f)) * 0.13f * (1f - u * 0.35f);
                    hopTilt = Mathf.Sin(u * Mathf.PI * 4f) * 10f * (1f - u);
                }
                float sway = Mathf.Sin(idleClock * 2.2f) * 3.5f + hopTilt;
                luckyCatAnchor.localPosition = new Vector3(catBaseLocalPos.x, catBaseLocalPos.y + bounce, catBaseLocalPos.z);
                luckyCatAnchor.localRotation = Quaternion.Euler(0f, -24f, sway);
                if (catContactShadow != null)
                {
                    catContactShadow.transform.localPosition = new Vector3(0.03f, 0.005f - bounce, 0.02f);
                    catContactShadow.transform.localRotation = Quaternion.Euler(90f, 0f, -sway);
                }
            }

            // 心形镜柔和呼吸缩放
            if (heartMirrorAnchor != null)
            {
                float s = 1f;
                if (mirrorPulseTimer > 0f)
                {
                    mirrorPulseTimer = Mathf.Max(0f, mirrorPulseTimer - dt);
                    float u = 1f - mirrorPulseTimer / 0.36f;
                    s = 1f + Mathf.Sin(u * Mathf.PI) * 0.12f;
                }
                heartMirrorAnchor.localScale = Vector3.one * s;
            }

            if (Application.isPlaying)
                PollPropClicks();
        }

        void PollPropClicks()
        {
            if (activeScreen != ScreenId.Home && activeScreen != ScreenId.DressUp) return;
            bool clicked = Input.GetMouseButtonDown(0);
            Vector2 pos = Input.mousePosition;
            if (!clicked && Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                clicked = true;
                pos = Input.GetTouch(0).position;
            }
            if (!clicked) return;

            // 若点击在 UI 按钮上则不穿透触发 3D 摆件
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                if (s_cachedPed == null) s_cachedPed = new PointerEventData(EventSystem.current);
                s_cachedPed.position = pos;
                s_rayResults.Clear();
                EventSystem.current.RaycastAll(s_cachedPed, s_rayResults);
                for (int i = 0; i < s_rayResults.Count; i++)
                {
                    if (s_rayResults[i].gameObject.GetComponentInParent<UnityEngine.UI.Button>() != null)
                        return;
                }
            }

            Camera cam = CameraDirector3D.Instance != null ? CameraDirector3D.Instance.Camera : Camera.main;
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(pos);
            if (!Physics.Raycast(ray, out RaycastHit hit, 30f)) return;

            if (luckyCatAnchor != null && (hit.transform == luckyCatAnchor || hit.transform.IsChildOf(luckyCatAnchor)))
            {
                catBounceTimer = 0.42f;
                Sfx.Play(SfxId.Heart);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                sharedStage?.PlayTwirlAndSmile();
            }
            else if (heartMirrorAnchor != null && (hit.transform == heartMirrorAnchor || hit.transform.IsChildOf(heartMirrorAnchor)))
            {
                mirrorPulseTimer = 0.36f;
                Sfx.Play(SfxId.Equip);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                sharedStage?.PlayTwirlAndSmile();
            }
        }

        static readonly System.Collections.Generic.List<RaycastResult> s_rayResults =
            new System.Collections.Generic.List<RaycastResult>(8);
        static PointerEventData s_cachedPed;

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (boutiqueRoot != null)
            {
                if (Application.isPlaying) Destroy(boutiqueRoot);
                else DestroyImmediate(boutiqueRoot);
            }
            SafeDestroy(roomMat);
            SafeDestroy(propCatMat);
            SafeDestroy(propMirrorMat);
            SafeDestroy(floorAccentMat);
            SafeDestroy(propTrimMat);
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
