using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 全 3D 精品衣柜棋盘舞台（替代旧 2D BoardView + 离屏 FlyingDress3DRig）：
    /// - 3~8 列模块化 3D 精品衣柜（Stages/rack_ch1_wardrobe）按 FOV 27° / 12.5° 微俯居中排布；
    /// - 全量挂裙采用对象池 LOD1 静态 3D 网（BoardLod1/lod1_*）+ DressComicToon WebGL2 GPU Instancing
    ///   （按贴图共享 5~8 个 Material，个体配色走 MaterialPropertyBlock，64 件挂裙合批至 5~8 DrawCalls）；
    /// - 完整 3D 演绎 5 大核心机制（包裹礼盒 / 磨砂欧根纱防尘罩 / 虹彩泡泡专属列 / 心形金锁+飞空翼钥 / 震动复古闹钟）；
    /// - 主相机直渲底部 3D 手持展示转台（plinth_held_dress）与右侧 3D 黄铜临时挂钩立架（mech_temp_hook）；
    /// - 6 拍物理爽感闭环（0.18s 抛物线翻转入列 + 1.14×0.88 挤压回弹 + 18ms 骨牌级联 + 弹出到手持台 + 金扫光/彩纸/印章 + 0 阻塞连击）；
    /// - 资产未落盘时提供高完成度程序化 3D 网格兜底，真实 FBX/PNG 落盘即自动无缝渲染！
    /// </summary>
    public sealed class Board3DStage : MonoBehaviour
    {
        const string MiniRes = "Dress3D/BoardModels/";
        const string Lod1Res = "Dress3D/BoardLod1/";
        const string StagesRes = "Dress3D/Stages/";
        const string PropsRes = "Dress3D/Props/";
        const string TexRes = "Dress3D/Textures/";

        const int MaxCols = 8;
        const int MaxRows = 8;
        const float RackBaseWidth = 1.06f;
        const float RackBaseHeight = 5.45f;
        const float RackRodBaseY = 5.08f;
        const float PlumpDressBaseH = 0.78f;
        const float BoardDressOutlineWidth = 0.0125f;

        // 6 件招牌混元 3D 饱满 1:1 迷你裙精确主布料中位明度（严格对齐 #56 手术级布料遮罩烘焙结果！）
        static readonly Dictionary<string, float> MiniBaseLuma = new Dictionary<string, float>
        {
            { "teal_sailor",  0.670f },
            { "pink_gingham", 0.783f },
            { "lemon_print",  0.857f },
            { "orange_slice", 0.900f },
            { "ivory_lace",   0.886f },
            { "black_ribbon", 0.376f },
        };

        static readonly HashSet<string> BespokeMiniIds = new HashSet<string>
        {
            "teal_sailor", "pink_gingham", "lemon_print",
            "orange_slice", "ivory_lace", "black_ribbon",
        };

        static readonly HashSet<string> LemonMiniFamily = new HashSet<string>
        {
            "sunflower", "lemon_raincoat", "honey_amber", "fruit_mango",
            "macaron_lemon", "macaron_pistachio", "festival_matcha", "festival_lantern",
            "camel_cape", "maple_coat", "pine_velvet",
        };

        static readonly HashSet<string> IvoryMiniFamily = new HashSet<string>
        {
            "ivory_pearl", "snow_coat",
        };

        static readonly HashSet<string> DarkMiniFamily = new HashSet<string>
        {
            "black_gold", "night_gown",
        };

        static readonly int PropColor = Shader.PropertyToID("_Color");
        static readonly int PropTrimColor = Shader.PropertyToID("_TrimColor");
        static readonly int PropAccentColor = Shader.PropertyToID("_AccentColor");
        static readonly int PropUseMask = Shader.PropertyToID("_UseMaskTint");
        static readonly int PropHighlight = Shader.PropertyToID("_HighlightGlow");
        static readonly int PropOutlineW = Shader.PropertyToID("_OutlineWidth");
        static readonly int PropOutlineC = Shader.PropertyToID("_OutlineColor");
        static readonly int PropRecolorW = Shader.PropertyToID("_HairRecolorWeight");
        static readonly int PropBaseLuma = Shader.PropertyToID("_HairBaseLuma");
        static readonly int PropDyeCol = Shader.PropertyToID("_HairDyeColor");
        static readonly int PropShadowCol = Shader.PropertyToID("_HairShadowColor");
        static readonly int PropMode = Shader.PropertyToID("_Mode");
        static readonly int PropOpacity = Shader.PropertyToID("_Opacity");
        static readonly int PropPulse = Shader.PropertyToID("_Pulse");
        static readonly int PropRimColor = Shader.PropertyToID("_RimColor");

        static readonly Color CocoaOutline = new Color(0.31f, 0.16f, 0.18f, 1f);
        static readonly Color WarmGold = new Color(0.91f, 0.76f, 0.45f, 1f);
        static readonly Color CreamWood = new Color(0.84f, 0.64f, 0.50f, 1f);
        static readonly Color AlcoveInner = new Color(0.76f, 0.68f, 0.74f, 1f);
        static readonly Color GhostMint = new Color(0.36f, 0.92f, 0.74f, 0.72f);

        static readonly string[] ComboWords = { "好看！", "精彩！", "太好了！", "绝了！" };
        static readonly Color[] ComboColors =
        {
            new Color32(0xFF, 0x5A, 0x8A, 0xFF),
            new Color32(0xFF, 0xA8, 0x26, 0xFF),
            new Color32(0xA8, 0x6A, 0xFF, 0xFF),
            new Color32(0xFF, 0x45, 0x60, 0xFF),
        };

        public static Board3DStage Active { get; private set; }

        class ColumnRig
        {
            public Transform root;
            public Transform rackVisual;
            public MeshRenderer[] rackRenderers;
            public Transform rodTransform;
            public Vector3 rodRestLocalPos;
            public float rodDipCurrent;
            public float rodDipTarget;
            public float highlightCurrent;
            public float highlightTarget;
            public float denyShakeRemain;

            public GameObject dustCoverGo;
            public MeshRenderer[] dustCoverRenderers;
            public GameObject lockGroupGo;
            public Transform padlockTransform;
            public GameObject bubbleGroupGo;
            public Transform bubbleMiniDressRoot;
            public MeshFilter bubbleMiniMf;
            public MeshRenderer bubbleMiniMr;
            public GameObject solvedGlowGo;
        }

        class DressSlot3D
        {
            public Transform root;
            public Transform visualPivot;
            public MeshFilter dressMf;
            public MeshRenderer dressMr;
            public GameObject hangerGo;
            public GameObject parcelGo;
            public GameObject keyGo;
            public GameObject alarmGo;
            public Transform alarmTransform;

            public Vector3 baseLocalPos;
            public float baseScale = 1f;
            public float squashTimer;
            public float dominoDelay;
            public float dominoTimer;
            public bool isAlarmUrgent;
            public bool hasKey;
            public bool hasAlarm;
            public int alarmLeft = -1;
            public bool isWrapped;
            public bool visible;
        }

        // 外部协作
        GameHud hud;
        BoardFx fx2D;
        Board3DFx fx3D;
        Board3DInput input3D;
        SortBoard board;
        IReadOnlyList<ItemDef> palette;
        ItemDef mystery;

        public System.Action<int> OnColumnClicked;
        public System.Action<int, int> OnItemClicked;
        public System.Action OnHookClicked;

        public bool Busy { get; private set; }
        public SortBoard BoardLogic => board;
        public int ColumnCount => board != null ? board.ColumnCount : 0;
        public int ColumnHeight => board != null ? board.ColumnHeight : 0;

        bool pickMode;
        public bool PickMode
        {
            get => pickMode;
            set
            {
                pickMode = value;
                UpdatePickModeHighlights();
            }
        }

        // 3D 世界节点与着色器/材质缓存
        GameObject boardWorldRoot;
        Transform backdropRoot;
        Transform boardRoomTransform;
        Transform columnsParent;
        Transform slotsParent;
        Transform plinthAnchor;
        Transform tempHookAnchor;
        Transform hoverShadowTransform;
        MeshRenderer hoverShadowMr;

        Shader toonShader;
        Shader bubbleShader;
        MaterialPropertyBlock sharedMpb;

        readonly Dictionary<string, Mesh> lod1MeshCache = new Dictionary<string, Mesh>();
        readonly Dictionary<string, Material> dressMatByTex = new Dictionary<string, Material>();
        Mesh proceduralFallbackDressMesh;
        Material rackMat;
        Material goldMat;
        Material creamMat;
        Material alcoveBackMat;
        Material wallBgMat;
        Material wainscotMat;
        Material floorMat;
        Material boardRoomMat;
        Material parcelMat;
        Material lockMat;
        Material keyMat;
        Material alarmMat;
        Material plinthMat;
        Material tempHookMat;
        Material organzaMat;
        Material bubbleMat;
        Material ghostMat;

        readonly ColumnRig[] colRigs = new ColumnRig[MaxCols];
        readonly DressSlot3D[,] slotPool = new DressSlot3D[MaxCols, MaxRows];
        DressSlot3D heldSlot3D;
        DressSlot3D hookSlot3D;
        DressSlot3D flightSlot3D;
        Transform dropGhostRoot;
        MeshFilter dropGhostMf;
        MeshRenderer dropGhostMr;

        // UI 同步浮标（防尘罩剩余数 / 闹钟倒数 / L1 新手箭头 — 缓存上次数值避免 Update 逐帧拼串 GC！）
        RectTransform overlayLayer;
        readonly Text[] coverBadges = new Text[MaxCols];
        readonly Image[] coverBadgeBgs = new Image[MaxCols];
        readonly int[] lastCoverLeft = new int[MaxCols];
        readonly List<Image> alarmBadgeBgs = new List<Image>();
        readonly List<Text> alarmBadgeTexts = new List<Text>();
        readonly List<int> lastAlarmLeft = new List<int>();
        RectTransform guidePointer;
        Text guidePointerText;
        int guideColumn = -1;

        // 布局与状态参数
        float colPitch = RackBaseWidth;
        float rackScaleY = 1.0f;
        float rackVisualH = RackBaseHeight;
        float slotTopY = 4.74f;
        float slotStepY = 0.70f;
        float slotDressScale = 1.0f;
        float bottomPropScale = 1.0f;
        Vector3 heldRestWorldPos;
        Vector3 hookRestWorldPos;

        // 拖拽与连击运行态
        bool isDraggingHeld;
        bool debugDragActive;
        int hoverColumn = -1;
        Vector3 dragWorldPos;
        float dragSwayDeg;
        bool hasCustomFlightOrigin;
        Vector3 customFlightOrigin;

        float idleClock;
        int comboCount;
        float lastClearTime = -99f;
        bool stageVisible = true;
        bool built;

        public static Board3DStage Create(Transform host)
        {
            var existing = host.GetComponent<Board3DStage>();
            if (existing != null)
            {
                existing.EnsureBuilt();
                Active = existing;
                return existing;
            }
            var stage = host.gameObject.AddComponent<Board3DStage>();
            stage.EnsureBuilt();
            Active = stage;
            return stage;
        }

        public void AttachHud(GameHud nextHud)
        {
            hud = nextHud;
            if (hud != null)
            {
                hud.Set3DBoardChrome(true);
                EnsureOverlayLayer();
            }
        }

        public void AttachFx(BoardFx nextFx2D)
        {
            fx2D = nextFx2D;
        }

        public void SetStageVisible(bool visible)
        {
            stageVisible = visible;
            if (boardWorldRoot != null)
                boardWorldRoot.SetActive(visible);
            if (overlayLayer != null)
                overlayLayer.gameObject.SetActive(visible);
            if (input3D != null)
                input3D.enabled = visible;
            if (visible)
                Active = this;
        }

        void EnsureBuilt()
        {
            if (built) return;
            built = true;

            sharedMpb = new MaterialPropertyBlock();
            toonShader = Resources.Load<Shader>("Dress3D/Shaders/DressComicToon")
                ?? Shader.Find("DressSort/ComicToon3D")
                ?? Shader.Find("Standard");
            bubbleShader = Resources.Load<Shader>("Dress3D/Shaders/DressBubble3D")
                ?? Shader.Find("DressSort/Bubble3D")
                ?? toonShader;

            boardWorldRoot = new GameObject("Board3DWorldRoot");
            boardWorldRoot.transform.position = CameraDirector3D.BoardWorldOrigin;

            BuildSharedMaterials();
            BuildBackdrop();

            columnsParent = new GameObject("WardrobeColumns").transform;
            columnsParent.SetParent(boardWorldRoot.transform, false);
            slotsParent = new GameObject("HangingDresses").transform;
            slotsParent.SetParent(boardWorldRoot.transform, false);

            BuildColumnPool();
            BuildSlotPool();
            BuildBottomFixtures();
            BuildDropGhostAndShadow();

            fx3D = gameObject.GetComponent<Board3DFx>() ?? gameObject.AddComponent<Board3DFx>();
            fx3D.Initialize(boardWorldRoot.transform, toonShader, bubbleShader);

            input3D = gameObject.GetComponent<Board3DInput>() ?? gameObject.AddComponent<Board3DInput>();
            input3D.Bind(this);
        }

        void BuildSharedMaterials()
        {
            rackMat = MakeToonMat("Mat_RackCh1", TexRes + "rack_ch1_wardrobe", CreamWood, 0.16f, 18f, 0.14f, 0f);
            if (rackMat.mainTexture == null)
            {
                Texture2D alt = Resources.Load<Texture2D>(StagesRes + "rack_ch1_wardrobe");
                if (alt != null) rackMat.mainTexture = alt;
            }
            if (rackMat.mainTexture != null) rackMat.SetColor(PropColor, Color.white);

            goldMat = MakeToonMat("Mat_ChampagneGold", TexRes + "rack_ch1_wardrobe", WarmGold, 0.42f, 28f, 0.28f, 0f);
            if (goldMat.mainTexture != null) goldMat.SetColor(PropColor, Color.white);
            creamMat = MakeToonMat("Mat_CreamWood", null, CreamWood, 0.16f, 18f, 0.12f, 0f);
            alcoveBackMat = MakeToonMat("Mat_AlcoveBack", null, AlcoveInner, 0.08f, 12f, 0.06f, 0f);
            // L0 暖粉奶油精品屋环境墙（board_room_ch1.fbx 落盘后直接渲染完整 3D 精品屋环绕舞台！）
            boardRoomMat = MakeToonMat("Mat_BoardRoomCh1", TexRes + "board_room_ch1",
                Color.white, 0.10f, 14f, 0.08f, 0f);
            if (boardRoomMat.mainTexture == null)
            {
                Texture2D altRoom = Resources.Load<Texture2D>(StagesRes + "board_room_ch1");
                if (altRoom != null) boardRoomMat.mainTexture = altRoom;
            }
            wallBgMat = MakeToonMat("Mat_BoardWallBg", null, new Color32(0xEB, 0xD6, 0xCE, 0xFF), 0.05f, 10f, 0.04f, 0f);
            floorMat = MakeToonMat("Mat_BoardFloor", null, new Color32(0xD8, 0xB8, 0x9C, 0xFF), 0.14f, 18f, 0.08f, 0f);

            parcelMat = MakeToonMat("Mat_MechParcel", PropsRes + "prop_mystery_box",
                new Color(1.0f, 0.78f, 0.86f, 1f), 0.24f, 22f, 0.22f, 0.0022f);
            if (parcelMat.mainTexture != null) parcelMat.SetColor(PropColor, Color.white);

            lockMat = MakeToonMat("Mat_MechGoldLock", PropsRes + "prop_gold_lock",
                new Color(1.0f, 0.82f, 0.34f, 1f), 0.42f, 30f, 0.30f, 0.0024f);
            if (lockMat.mainTexture != null) lockMat.SetColor(PropColor, Color.white);

            keyMat = MakeToonMat("Mat_MechWingKey", PropsRes + "prop_wing_key",
                new Color(1.0f, 0.86f, 0.36f, 1f), 0.46f, 32f, 0.34f, 0.0024f);
            if (keyMat.mainTexture != null) keyMat.SetColor(PropColor, Color.white);

            alarmMat = MakeToonMat("Mat_MechRetroAlarm", PropsRes + "prop_retro_alarm",
                new Color(0.42f, 0.86f, 0.76f, 1f), 0.30f, 24f, 0.26f, 0.0022f);
            if (alarmMat.mainTexture != null) alarmMat.SetColor(PropColor, Color.white);

            plinthMat = MakeToonMat("Mat_HeldPlinth", TexRes + "rack_ch1_wardrobe",
                new Color(1.0f, 0.96f, 0.90f, 1f), 0.26f, 24f, 0.22f, 0f);
            if (plinthMat.mainTexture != null) plinthMat.SetColor(PropColor, Color.white);

            tempHookMat = MakeToonMat("Mat_TempHookStand", TexRes + "rack_ch1_wardrobe", WarmGold, 0.40f, 28f, 0.26f, 0f);
            if (tempHookMat.mainTexture != null) tempHookMat.SetColor(PropColor, Color.white);

            organzaMat = new Material(bubbleShader) { name = "Mat_OrganzaCover", enableInstancing = true };
            organzaMat.SetColor(PropColor, new Color(0.93f, 0.88f, 0.98f, 0.56f));
            organzaMat.SetColor(PropRimColor, new Color(1.0f, 0.97f, 1.0f, 1.0f));
            organzaMat.SetFloat(PropMode, 1.0f);
            organzaMat.SetFloat("_FresnelPow", 2.0f);
            organzaMat.SetFloat(PropOpacity, 1.0f);
            organzaMat.SetFloat("_Cull", 0.0f);

            bubbleMat = new Material(bubbleShader) { name = "Mat_ExclusiveBubble", enableInstancing = true };
            bubbleMat.SetColor(PropColor, new Color(0.86f, 0.94f, 1.0f, 0.20f));
            bubbleMat.SetColor(PropRimColor, new Color(1.0f, 0.80f, 0.96f, 1.0f));
            bubbleMat.SetFloat(PropMode, 0.0f);
            bubbleMat.SetFloat("_FresnelPow", 2.1f);
            bubbleMat.SetFloat(PropOpacity, 1.0f);
            bubbleMat.SetFloat("_Cull", 2.0f);

            ghostMat = new Material(bubbleShader) { name = "Mat_DropGhost", enableInstancing = true };
            ghostMat.SetColor(PropColor, GhostMint);
            ghostMat.SetColor(PropRimColor, new Color(1.0f, 0.95f, 0.65f, 1.0f));
            ghostMat.SetFloat(PropMode, 2.0f);
            ghostMat.SetFloat("_FresnelPow", 1.8f);
            ghostMat.SetFloat(PropOpacity, 0.85f);
            ghostMat.SetFloat("_Cull", 2.0f);
        }

        Material MakeToonMat(string name, string texPath, Color tint, float spec, float specPow, float rim, float outlineW)
        {
            var m = new Material(toonShader) { name = name, enableInstancing = true };
            if (!string.IsNullOrEmpty(texPath))
            {
                Texture2D t = Resources.Load<Texture2D>(texPath);
                if (t != null) m.mainTexture = t;
            }
            m.SetColor(PropColor, tint);
            m.SetColor(PropTrimColor, new Color(1.0f, 0.992f, 0.976f, 1f));
            m.SetColor(PropAccentColor, new Color(0.98f, 0.68f, 0.76f, 1f));
            m.SetFloat(PropUseMask, 0f);
            m.SetFloat("_SoftWrap", 1f);
            m.SetFloat("_UseVertexAO", 1f);
            m.SetFloat("_IsFace", 0.18f);
            m.SetFloat("_SpecStrength", spec);
            m.SetFloat("_SpecPower", specPow);
            m.SetFloat("_RimStrength", rim);
            m.SetFloat("_BounceStrength", 0.45f);
            m.SetFloat(PropOutlineW, outlineW);
            m.SetColor(PropOutlineC, CocoaOutline);
            m.SetVector("_LightDir", new Vector4(-0.34f, 0.70f, -0.64f, 0f));
            return m;
        }

        void BuildBackdrop()
        {
            backdropRoot = new GameObject("BoardBackdropL0").transform;
            backdropRoot.SetParent(boardWorldRoot.transform, false);

            // 优先加载真 3D 温馨精品屋环绕背景（Stages/board_room_ch1.fbx：两侧玫瑰丝绒窗帘 + 顶部串灯 + 暖木护墙板与地板！）
            GameObject roomPrefab = Resources.Load<GameObject>(StagesRes + "board_room_ch1");
            if (roomPrefab != null)
            {
                GameObject room = Instantiate(roomPrefab, backdropRoot, false);
                room.name = "BoardRoomCh1_3D";
                room.transform.localPosition = Vector3.zero;
                room.transform.localRotation = Quaternion.identity;
                room.transform.localScale = Vector3.one;
                ApplyMatToAll(room, boardRoomMat);
                boardRoomTransform = room.transform;
                return;
            }

            // 温馨暖调精品屋程序化兜底（board_room_ch1 落盘前依然温暖柔和，0 医院白/冷空洞！）
            wainscotMat = MakeToonMat("Mat_BoardWainscot", null, new Color32(0xDF, 0xC6, 0xB8, 0xFF), 0.08f, 12f, 0.05f, 0f);
            CreatePart(backdropRoot, "SoftBoutiqueWall", PrimitiveType.Cube,
                new Vector3(0f, 3.2f, 1.85f), new Vector3(28f, 32f, 0.2f), Vector3.zero, wallBgMat);
            CreatePart(backdropRoot, "SoftWainscot", PrimitiveType.Cube,
                new Vector3(0f, -2.8f, 1.60f), new Vector3(28f, 6.2f, 0.25f), Vector3.zero, wainscotMat);
            CreatePart(backdropRoot, "GoldTrimLine", PrimitiveType.Cube,
                new Vector3(0f, 0.28f, 1.44f), new Vector3(28f, 0.08f, 0.08f), Vector3.zero, goldMat);
            CreatePart(backdropRoot, "BoutiqueCounterFloor", PrimitiveType.Cube,
                new Vector3(0f, -4.6f, -1.2f), new Vector3(28f, 0.3f, 10f), Vector3.zero, floorMat);
        }

        void BuildColumnPool()
        {
            GameObject rackPrefab = Resources.Load<GameObject>(StagesRes + "rack_ch1_wardrobe");
            GameObject coverPrefab = Resources.Load<GameObject>(StagesRes + "mech_dust_cover");
            GameObject chainPrefab = Resources.Load<GameObject>(StagesRes + "mech_gold_chain");
            GameObject lockPrefab = Resources.Load<GameObject>(PropsRes + "prop_gold_lock");
            GameObject bubblePrefab = Resources.Load<GameObject>(StagesRes + "mech_bubble_orb");

            for (int c = 0; c < MaxCols; c++)
            {
                var rig = new ColumnRig();
                rig.root = new GameObject("WardrobeCol_" + c).transform;
                rig.root.SetParent(columnsParent, false);

                // 1. 模块化 3D 暖焦糖木精品衣柜格（宽 1.06, 高 5.45, 深 0.90, 底部 Y=0, 挂杆 Y=5.08）
                var rackHolder = new GameObject("RackVisual").transform;
                rackHolder.SetParent(rig.root, false);
                rig.rackVisual = rackHolder;

                if (rackPrefab != null)
                {
                    GameObject inst = Instantiate(rackPrefab, rackHolder, false);
                    inst.name = "RackCh1Mesh";
                    inst.transform.localPosition = Vector3.zero;
                    inst.transform.localRotation = Quaternion.identity;
                    inst.transform.localScale = Vector3.one;
                    var mrs = inst.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < mrs.Length; i++)
                        mrs[i].sharedMaterial = rackMat;
                    rig.rackRenderers = mrs;
                }
                else
                {
                    // 高颜值程序化 Ch.1 暖焦糖木 + 雾霾藕粉凹槽 + 香槟金精品衣柜兜底
                    var renderList = new List<MeshRenderer>(6);
                    renderList.Add(CreatePart(rackHolder, "AlcoveBack", PrimitiveType.Cube,
                        new Vector3(0f, RackBaseHeight * 0.5f, 0.39f), new Vector3(0.98f, RackBaseHeight - 0.14f, 0.12f), Vector3.zero, alcoveBackMat));
                    renderList.Add(CreatePart(rackHolder, "SideL", PrimitiveType.Cube,
                        new Vector3(-0.50f, RackBaseHeight * 0.5f, 0.02f), new Vector3(0.068f, RackBaseHeight, 0.86f), Vector3.zero, creamMat));
                    renderList.Add(CreatePart(rackHolder, "SideR", PrimitiveType.Cube,
                        new Vector3(0.50f, RackBaseHeight * 0.5f, 0.02f), new Vector3(0.068f, RackBaseHeight, 0.86f), Vector3.zero, creamMat));
                    renderList.Add(CreatePart(rackHolder, "TopCrown", PrimitiveType.Cube,
                        new Vector3(0f, RackBaseHeight - 0.07f, 0f), new Vector3(1.06f, 0.14f, 0.90f), Vector3.zero, creamMat));
                    renderList.Add(CreatePart(rackHolder, "TopGoldTrim", PrimitiveType.Cube,
                        new Vector3(0f, RackBaseHeight - 0.16f, -0.43f), new Vector3(1.04f, 0.055f, 0.04f), Vector3.zero, goldMat));
                    renderList.Add(CreatePart(rackHolder, "BasePlinth", PrimitiveType.Cube,
                        new Vector3(0f, 0.07f, 0f), new Vector3(1.06f, 0.14f, 0.90f), Vector3.zero, creamMat));
                    rig.rackRenderers = renderList.ToArray();
                }

                // 独立挂杆节点（当加载真实 rack_ch1_wardrobe.fbx 时不重复造圆柱以免重叠，改为驱动顶部挂衣弹性下压）
                var rodGo = new GameObject("HangingRod");
                rodGo.transform.SetParent(rig.root, false);
                rig.rodRestLocalPos = new Vector3(0f, RackRodBaseY, -0.04f);
                rodGo.transform.localPosition = rig.rodRestLocalPos;
                if (rackPrefab == null)
                {
                    CreatePart(rodGo.transform, "GoldBar", PrimitiveType.Cylinder,
                        Vector3.zero, new Vector3(0.052f, 0.49f, 0.052f), new Vector3(0f, 0f, 90f), goldMat);
                }
                rig.rodTransform = rodGo.transform;

                // 整列满款柔金底光条
                var glowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
                glowGo.name = "SolvedGlow";
                DestroyCollider(glowGo);
                glowGo.transform.SetParent(rig.root, false);
                glowGo.transform.localPosition = new Vector3(0f, RackBaseHeight * 0.5f, 0.24f);
                glowGo.transform.localScale = new Vector3(0.94f, RackBaseHeight * 0.93f, 1f);
                var glowMr = glowGo.GetComponent<MeshRenderer>();
                glowMr.sharedMaterial = ghostMat;
                sharedMpb.Clear();
                sharedMpb.SetColor(PropColor, new Color(1.0f, 0.90f, 0.50f, 0.34f));
                sharedMpb.SetColor(PropRimColor, new Color(1.0f, 0.96f, 0.72f, 0.8f));
                sharedMpb.SetFloat(PropMode, 2.0f);
                sharedMpb.SetFloat(PropOpacity, 0.72f);
                glowMr.SetPropertyBlock(sharedMpb);
                glowGo.SetActive(false);
                rig.solvedGlowGo = glowGo;

                // 2. 磨砂欧根纱防尘衣罩（L11）：mech_dust_cover 宽至 0.912，整体从列顶垂挂罩住饱满 1:1 挂裙不穿帮
                rig.dustCoverGo = new GameObject("DustCover3D");
                rig.dustCoverGo.transform.SetParent(rig.root, false);
                rig.dustCoverGo.transform.localPosition = new Vector3(0f, RackBaseHeight * 0.50f, -0.44f);
                if (coverPrefab != null)
                {
                    GameObject cov = Instantiate(coverPrefab, rig.dustCoverGo.transform, false);
                    cov.transform.localPosition = new Vector3(0f, 2.52f, 0f);
                    cov.transform.localRotation = Quaternion.identity;
                    NormalizeCoverScale(cov, 1.00f, 5.02f);
                    var cmrs = cov.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < cmrs.Length; i++) cmrs[i].sharedMaterial = organzaMat;
                    rig.dustCoverRenderers = cmrs;
                }
                else
                {
                    var covMr = CreatePart(rig.dustCoverGo.transform, "OrganzaCurtain", PrimitiveType.Cube,
                        Vector3.zero, new Vector3(0.98f, 4.98f, 0.22f), Vector3.zero, organzaMat);
                    CreatePart(rig.dustCoverGo.transform, "ZipperHeader", PrimitiveType.Cylinder,
                        new Vector3(0f, 2.50f, -0.10f), new Vector3(0.14f, 0.04f, 0.14f), new Vector3(90f, 0f, 0f), goldMat);
                    rig.dustCoverRenderers = new[] { covMr };
                }
                rig.dustCoverGo.SetActive(false);

                // 3. 3D 细金链 + 心形雕花金锁（L19，位于饱满裙摆前方 Z=-0.54 零穿插）
                rig.lockGroupGo = new GameObject("LockAndChain3D");
                rig.lockGroupGo.transform.SetParent(rig.root, false);
                rig.lockGroupGo.transform.localPosition = new Vector3(0f, RackBaseHeight * 0.50f, -0.54f);
                if (chainPrefab != null)
                {
                    GameObject ch1 = Instantiate(chainPrefab, rig.lockGroupGo.transform, false);
                    ch1.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                    ch1.transform.localRotation = Quaternion.Euler(0f, 0f, 18f);
                    ApplyMatToAll(ch1, goldMat);

                    GameObject ch2 = Instantiate(chainPrefab, rig.lockGroupGo.transform, false);
                    ch2.transform.localPosition = new Vector3(0f, -0.25f, 0f);
                    ch2.transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
                    ApplyMatToAll(ch2, goldMat);
                }
                else
                {
                    CreatePart(rig.lockGroupGo.transform, "ChainA", PrimitiveType.Cylinder,
                        new Vector3(0f, 0.08f, 0.02f), new Vector3(0.055f, 0.56f, 0.055f), new Vector3(0f, 0f, 68f), goldMat);
                    CreatePart(rig.lockGroupGo.transform, "ChainB", PrimitiveType.Cylinder,
                        new Vector3(0f, -0.08f, 0.02f), new Vector3(0.055f, 0.56f, 0.055f), new Vector3(0f, 0f, -68f), goldMat);
                }

                var padAnchor = new GameObject("PadlockAnchor").transform;
                padAnchor.SetParent(rig.lockGroupGo.transform, false);
                padAnchor.localPosition = new Vector3(0f, 0f, -0.08f);
                if (lockPrefab != null)
                {
                    GameObject lk = Instantiate(lockPrefab, padAnchor, false);
                    lk.transform.localPosition = new Vector3(0f, -0.28f, 0f);
                    lk.transform.localScale = Vector3.one * 0.72f;
                    ApplyMatToAll(lk, lockMat);
                }
                else
                {
                    CreatePart(padAnchor, "LockBody", PrimitiveType.Sphere,
                        new Vector3(0f, -0.06f, 0f), new Vector3(0.42f, 0.38f, 0.18f), Vector3.zero, lockMat);
                    CreatePart(padAnchor, "LockShackle", PrimitiveType.Cylinder,
                        new Vector3(0f, 0.16f, 0f), new Vector3(0.24f, 0.12f, 0.07f), new Vector3(90f, 0f, 0f), goldMat);
                    var gemMat = MakeToonMat("Mat_LockGem_" + c, null, new Color(1f, 0.42f, 0.64f, 1f), 0.5f, 34f, 0.3f, 0f);
                    CreatePart(padAnchor, "LockGem", PrimitiveType.Sphere,
                        new Vector3(0f, -0.05f, -0.09f), new Vector3(0.14f, 0.14f, 0.06f), Vector3.zero, gemMat);
                }
                rig.padlockTransform = padAnchor;
                rig.lockGroupGo.SetActive(false);

                // 4. 列顶 3D 虹彩透明泡泡 + 自转迷你目标裙（L14）
                rig.bubbleGroupGo = new GameObject("ExclusiveBubble3D");
                rig.bubbleGroupGo.transform.SetParent(rig.root, false);
                rig.bubbleGroupGo.transform.localPosition = new Vector3(0f, 5.75f, -0.20f);
                if (bubblePrefab != null)
                {
                    GameObject orb = Instantiate(bubblePrefab, rig.bubbleGroupGo.transform, false);
                    orb.transform.localScale = Vector3.one * 0.82f;
                    ApplyMatToAll(orb, bubbleMat);
                }
                else
                {
                    CreatePart(rig.bubbleGroupGo.transform, "BubbleOrb", PrimitiveType.Sphere,
                        Vector3.zero, Vector3.one * 0.80f, Vector3.zero, bubbleMat);
                }
                var miniPivot = new GameObject("MiniTargetDress").transform;
                miniPivot.SetParent(rig.bubbleGroupGo.transform, false);
                miniPivot.localPosition = new Vector3(0f, 0.22f, 0f);
                miniPivot.localScale = Vector3.one * 0.56f;
                var miniGo = new GameObject("MiniMesh", typeof(MeshFilter), typeof(MeshRenderer));
                miniGo.transform.SetParent(miniPivot, false);
                rig.bubbleMiniDressRoot = miniPivot;
                rig.bubbleMiniMf = miniGo.GetComponent<MeshFilter>();
                rig.bubbleMiniMr = miniGo.GetComponent<MeshRenderer>();
                rig.bubbleGroupGo.SetActive(false);

                rig.root.gameObject.SetActive(false);
                colRigs[c] = rig;
            }
        }

        void BuildSlotPool()
        {
            for (int c = 0; c < MaxCols; c++)
            {
                for (int r = 0; r < MaxRows; r++)
                {
                    slotPool[c, r] = CreateDressSlot("Slot_" + c + "_" + r, slotsParent);
                    slotPool[c, r].root.gameObject.SetActive(false);
                }
            }

            heldSlot3D = CreateDressSlot("HeldDress3D", boardWorldRoot.transform);
            hookSlot3D = CreateDressSlot("HookDress3D", boardWorldRoot.transform);
            flightSlot3D = CreateDressSlot("FlightDress3D", boardWorldRoot.transform);
            flightSlot3D.root.gameObject.SetActive(false);
        }

        DressSlot3D CreateDressSlot(string slotName, Transform parent)
        {
            var slot = new DressSlot3D();
            slot.root = new GameObject(slotName).transform;
            slot.root.SetParent(parent, false);

            slot.visualPivot = new GameObject("Pivot").transform;
            slot.visualPivot.SetParent(slot.root, false);

            var meshGo = new GameObject("DressLod1", typeof(MeshFilter), typeof(MeshRenderer));
            meshGo.transform.SetParent(slot.visualPivot, false);
            slot.dressMf = meshGo.GetComponent<MeshFilter>();
            slot.dressMr = meshGo.GetComponent<MeshRenderer>();
            slot.dressMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slot.dressMr.receiveShadows = false;

            // 3D 香槟金衣架（原点 (0,0,0) 在衣钩顶部，与 LOD1 裙领口严丝合缝）
            slot.hangerGo = BuildHangerInstance(slot.visualPivot);

            // 3D 包裹翻盖礼盒（L6）
            slot.parcelGo = BuildParcelInstance(slot.visualPivot);
            slot.parcelGo.SetActive(false);

            // 3D 翼形金钥匙挂件（L19）
            slot.keyGo = BuildKeyCharmInstance(slot.visualPivot);
            slot.keyGo.SetActive(false);

            // 3D 双铃复古小闹钟挂件（L23）
            slot.alarmGo = BuildAlarmCharmInstance(slot.visualPivot);
            slot.alarmTransform = slot.alarmGo.transform;
            slot.alarmGo.SetActive(false);

            return slot;
        }

        GameObject BuildHangerInstance(Transform parent)
        {
            GameObject prefab = Resources.Load<GameObject>(StagesRes + "hanger_ch1_gold");
            if (prefab != null)
            {
                GameObject h = Instantiate(prefab, parent, false);
                h.name = "HangerGold";
                h.transform.localPosition = Vector3.zero;
                h.transform.localRotation = Quaternion.identity;
                ApplyMatToAll(h, goldMat);
                return h;
            }
            var root = new GameObject("HangerGold_Fallback");
            root.transform.SetParent(parent, false);
            CreatePart(root.transform, "HookStem", PrimitiveType.Cylinder,
                new Vector3(0f, 0.06f, 0f), new Vector3(0.025f, 0.055f, 0.025f), Vector3.zero, goldMat);
            CreatePart(root.transform, "ArmL", PrimitiveType.Cylinder,
                new Vector3(-0.14f, -0.04f, 0f), new Vector3(0.024f, 0.16f, 0.024f), new Vector3(0f, 0f, 64f), goldMat);
            CreatePart(root.transform, "ArmR", PrimitiveType.Cylinder,
                new Vector3(0.14f, -0.04f, 0f), new Vector3(0.024f, 0.16f, 0.024f), new Vector3(0f, 0f, -64f), goldMat);
            return root;
        }

        GameObject BuildParcelInstance(Transform parent)
        {
            // 优先使用 HY3D prop_mystery_box（带完整独立贴图），否则使用 Blender mech_parcel_flap（共享 rack_ch1_wardrobe 贴图）
            GameObject mysteryPrefab = Resources.Load<GameObject>(PropsRes + "prop_mystery_box");
            if (mysteryPrefab != null)
            {
                GameObject p = Instantiate(mysteryPrefab, parent, false);
                p.name = "MysteryParcel3D";
                p.transform.localPosition = new Vector3(0f, -0.76f, -0.06f);
                p.transform.localRotation = Quaternion.identity;
                p.transform.localScale = Vector3.one * 0.86f;
                ApplyMatToAll(p, parcelMat);
                return p;
            }
            GameObject flapPrefab = Resources.Load<GameObject>(StagesRes + "mech_parcel_flap");
            if (flapPrefab != null)
            {
                GameObject p = Instantiate(flapPrefab, parent, false);
                p.name = "ParcelFlap3D";
                p.transform.localPosition = new Vector3(0f, -0.39f, -0.06f);
                p.transform.localRotation = Quaternion.identity;
                p.transform.localScale = Vector3.one * 0.95f;
                ApplyMatToAll(p, rackMat);
                return p;
            }
            var root = new GameObject("ParcelBox3D_Fallback");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0f, -0.39f, -0.05f);
            CreatePart(root.transform, "Box", PrimitiveType.Cube,
                Vector3.zero, new Vector3(0.62f, 0.62f, 0.36f), Vector3.zero, parcelMat);
            CreatePart(root.transform, "RibbonV", PrimitiveType.Cube,
                new Vector3(0f, 0f, -0.01f), new Vector3(0.12f, 0.64f, 0.38f), Vector3.zero, goldMat);
            CreatePart(root.transform, "RibbonH", PrimitiveType.Cube,
                new Vector3(0f, 0f, -0.01f), new Vector3(0.64f, 0.12f, 0.38f), Vector3.zero, goldMat);
            CreatePart(root.transform, "LidTop", PrimitiveType.Cube,
                new Vector3(0f, 0.32f, 0f), new Vector3(0.66f, 0.09f, 0.40f), Vector3.zero, creamMat);
            return root;
        }

        GameObject BuildKeyCharmInstance(Transform parent)
        {
            GameObject prefab = Resources.Load<GameObject>(PropsRes + "prop_wing_key");
            if (prefab != null)
            {
                GameObject k = Instantiate(prefab, parent, false);
                k.name = "KeyCharm3D";
                k.transform.localPosition = new Vector3(0.28f, -0.30f, -0.28f);
                k.transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
                k.transform.localScale = Vector3.one * 0.64f;
                ApplyMatToAll(k, keyMat);
                return k;
            }
            var root = new GameObject("KeyCharm3D_Fallback");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0.28f, -0.22f, -0.24f);
            root.transform.localRotation = Quaternion.Euler(0f, 0f, -18f);
            CreatePart(root.transform, "KeyHead", PrimitiveType.Sphere,
                new Vector3(0f, 0.08f, 0f), new Vector3(0.16f, 0.16f, 0.06f), Vector3.zero, keyMat);
            CreatePart(root.transform, "KeyShaft", PrimitiveType.Cylinder,
                new Vector3(0f, -0.07f, 0f), new Vector3(0.045f, 0.12f, 0.045f), Vector3.zero, keyMat);
            CreatePart(root.transform, "WingL", PrimitiveType.Cube,
                new Vector3(-0.12f, 0.09f, 0f), new Vector3(0.13f, 0.06f, 0.03f), new Vector3(0f, 0f, 18f), creamMat);
            CreatePart(root.transform, "WingR", PrimitiveType.Cube,
                new Vector3(0.12f, 0.09f, 0f), new Vector3(0.13f, 0.06f, 0.03f), new Vector3(0f, 0f, -18f), creamMat);
            return root;
        }

        GameObject BuildAlarmCharmInstance(Transform parent)
        {
            GameObject prefab = Resources.Load<GameObject>(PropsRes + "prop_retro_alarm");
            if (prefab != null)
            {
                GameObject a = Instantiate(prefab, parent, false);
                a.name = "AlarmCharm3D";
                a.transform.localPosition = new Vector3(0.28f, -0.54f, -0.28f);
                a.transform.localScale = Vector3.one * 0.62f;
                ApplyMatToAll(a, alarmMat);
                return a;
            }
            var root = new GameObject("AlarmCharm3D_Fallback");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = new Vector3(0.28f, -0.52f, -0.24f);
            CreatePart(root.transform, "ClockBody", PrimitiveType.Cylinder,
                Vector3.zero, new Vector3(0.28f, 0.06f, 0.28f), new Vector3(90f, 0f, 0f), alarmMat);
            CreatePart(root.transform, "ClockDial", PrimitiveType.Cylinder,
                new Vector3(0f, 0f, -0.04f), new Vector3(0.22f, 0.03f, 0.22f), new Vector3(90f, 0f, 0f), creamMat);
            CreatePart(root.transform, "BellL", PrimitiveType.Sphere,
                new Vector3(-0.12f, 0.14f, 0f), new Vector3(0.10f, 0.09f, 0.09f), Vector3.zero, goldMat);
            CreatePart(root.transform, "BellR", PrimitiveType.Sphere,
                new Vector3(0.12f, 0.14f, 0f), new Vector3(0.10f, 0.09f, 0.09f), Vector3.zero, goldMat);
            return root;
        }

        void BuildBottomFixtures()
        {
            // 1. 底部中央 3D 手持裙柔光展示圆台（plinth_held_dress）
            plinthAnchor = new GameObject("HeldPlinth3D").transform;
            plinthAnchor.SetParent(boardWorldRoot.transform, false);
            GameObject plinthPrefab = Resources.Load<GameObject>(StagesRes + "plinth_held_dress");
            if (plinthPrefab != null)
            {
                GameObject p = Instantiate(plinthPrefab, plinthAnchor, false);
                p.name = "PlinthMesh";
                ApplyMatToAll(p, plinthMat);
            }
            else
            {
                CreatePart(plinthAnchor, "PlinthBase", PrimitiveType.Cylinder,
                    new Vector3(0f, -0.14f, 0f), new Vector3(1.18f, 0.10f, 1.18f), Vector3.zero, creamMat);
                CreatePart(plinthAnchor, "PlinthRim", PrimitiveType.Cylinder,
                    new Vector3(0f, -0.05f, 0f), new Vector3(1.24f, 0.03f, 1.24f), Vector3.zero, goldMat);
                CreatePart(plinthAnchor, "PlinthTop", PrimitiveType.Cylinder,
                    new Vector3(0f, -0.02f, 0f), new Vector3(1.06f, 0.02f, 1.06f), Vector3.zero, plinthMat);
            }

            // 2. 底部右侧 3D 黄铜立式临时挂钩架（mech_temp_hook）
            tempHookAnchor = new GameObject("TempHookStand3D").transform;
            tempHookAnchor.SetParent(boardWorldRoot.transform, false);
            GameObject hookPrefab = Resources.Load<GameObject>(StagesRes + "mech_temp_hook");
            if (hookPrefab != null)
            {
                GameObject h = Instantiate(hookPrefab, tempHookAnchor, false);
                h.name = "TempHookMesh";
                ApplyMatToAll(h, tempHookMat);
            }
            else
            {
                CreatePart(tempHookAnchor, "StandBase", PrimitiveType.Cylinder,
                    new Vector3(0f, -0.10f, 0f), new Vector3(0.68f, 0.06f, 0.68f), Vector3.zero, creamMat);
                CreatePart(tempHookAnchor, "StandRim", PrimitiveType.Cylinder,
                    new Vector3(0f, -0.06f, 0f), new Vector3(0.72f, 0.02f, 0.72f), Vector3.zero, tempHookMat);
                CreatePart(tempHookAnchor, "StandPole", PrimitiveType.Cylinder,
                    new Vector3(0f, 0.48f, 0.08f), new Vector3(0.065f, 0.56f, 0.065f), Vector3.zero, tempHookMat);
                CreatePart(tempHookAnchor, "StandArm", PrimitiveType.Cylinder,
                    new Vector3(0f, 1.02f, -0.04f), new Vector3(0.055f, 0.16f, 0.055f), new Vector3(90f, 0f, 0f), tempHookMat);
                CreatePart(tempHookAnchor, "StandKnob", PrimitiveType.Sphere,
                    new Vector3(0f, 1.02f, -0.18f), Vector3.one * 0.11f, Vector3.zero, tempHookMat);
            }
        }

        void BuildDropGhostAndShadow()
        {
            dropGhostRoot = new GameObject("DropGhost3D").transform;
            dropGhostRoot.SetParent(boardWorldRoot.transform, false);
            var gGo = new GameObject("GhostMesh", typeof(MeshFilter), typeof(MeshRenderer));
            gGo.transform.SetParent(dropGhostRoot, false);
            dropGhostMf = gGo.GetComponent<MeshFilter>();
            dropGhostMr = gGo.GetComponent<MeshRenderer>();
            dropGhostMr.sharedMaterial = ghostMat;
            dropGhostRoot.gameObject.SetActive(false);

            // 拖拽时裙底实时软椭圆悬停投影
            var shadowGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            shadowGo.name = "DragHoverShadow3D";
            DestroyCollider(shadowGo);
            shadowGo.transform.SetParent(boardWorldRoot.transform, false);
            shadowGo.transform.localScale = new Vector3(0.72f, 0.28f, 1f);
            hoverShadowMr = shadowGo.GetComponent<MeshRenderer>();
            var shMat = new Material(bubbleShader) { name = "Mat_DragHoverShadow" };
            shMat.mainTexture = MakeSoftDiscTexture(64);
            shMat.SetColor(PropColor, new Color(0.24f, 0.12f, 0.18f, 0.36f));
            shMat.SetFloat(PropMode, 4.0f);
            shMat.SetFloat(PropOpacity, 1.0f);
            shMat.SetFloat("_Cull", 0.0f);
            shMat.renderQueue = 3010;
            hoverShadowMr.sharedMaterial = shMat;
            hoverShadowTransform = shadowGo.transform;
            shadowGo.SetActive(false);
        }

        void EnsureOverlayLayer()
        {
            if (hud == null) return;
            Transform host = hud.boardRoot != null ? (Transform)hud.boardRoot : hud.transform;
            if (overlayLayer != null && overlayLayer.parent == host) return;

            overlayLayer = UiKit.Stretch(host, "Board3DOverlayBadges");
            overlayLayer.SetAsLastSibling();

            for (int c = 0; c < MaxCols; c++)
            {
                Image bg = UiKit.Slice(overlayLayer, "CoverBadge_" + c, UiKit.Rounded,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(104f, 52f),
                    new Color32(0xFF, 0xE6, 0x9C, 0xFF));
                bg.raycastTarget = false;
                var outline = bg.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color32(0x4A, 0x26, 0x2C, 0xFF);
                outline.effectDistance = new Vector2(2f, -2f);
                Text txt = UiKit.Label(bg.transform, "Count", "1", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 2f), new Vector2(96f, 44f), 30, new Color32(0x4A, 0x26, 0x2C, 0xFF));
                txt.raycastTarget = false;
                bg.gameObject.SetActive(false);
                coverBadgeBgs[c] = bg;
                coverBadges[c] = txt;
                lastCoverLeft[c] = -1;
            }

            // L1 轻量新手浮标（不压盖衣柜）
            Image gBg = UiKit.Slice(overlayLayer, "GuideTag", UiKit.Rounded,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(176f, 54f),
                new Color32(0x24, 0xC7, 0x96, 0xFF));
            gBg.raycastTarget = false;
            guidePointerText = UiKit.Label(gBg.transform, "Text", "点这里放裙", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(168f, 44f), 26, Color.white);
            guidePointerText.raycastTarget = false;
            guidePointer = gBg.rectTransform;
            guidePointer.gameObject.SetActive(false);
        }

        // ============================================================ 数据绑定与布局

        public void Bind(SortBoard nextBoard, IReadOnlyList<ItemDef> nextPalette, ItemDef nextMystery)
        {
            EnsureBuilt();
            board = nextBoard;
            palette = nextPalette;
            mystery = nextMystery;

            Busy = false;
            isDraggingHeld = false;
            debugDragActive = false;
            hoverColumn = -1;
            comboCount = 0;
            lastClearTime = -99f;
            hasCustomFlightOrigin = false;
            fx3D?.ClearAll();

            if (board == null) return;

            CameraDirector3D.Instance?.SetBoardColumns(board.ColumnCount, board.ColumnHeight);
            ComputeLayoutMetrics();
            LayoutColumnsAndFixtures();
            Refresh();
            SetStageVisible(true);
        }

        void ComputeLayoutMetrics()
        {
            int cols = Mathf.Clamp(board.ColumnCount, 3, MaxCols);
            int rows = Mathf.Clamp(board.ColumnHeight, 3, MaxRows);

            colPitch = RackBaseWidth;
            rackScaleY = CameraDirector3D.Instance != null
                ? CameraDirector3D.Instance.BoardRackScaleY
                : (cols <= 5 ? 1f : Mathf.Lerp(1f, 1.32f, (cols - 5f) / 3f));
            rackVisualH = RackBaseHeight * rackScaleY;

            // 让每列 3~8 件饱满 1:1 混元 3D 挂裙（宽 0.86 / 高 0.78）在 1.06 宽暖木衣柜格内错落垂挂，
            // 顶排衣架紧贴黄铜挂杆，底摆稳居木底托上方且 0 裁切 0 重叠！
            float rodY = RackRodBaseY * rackScaleY;
            float topAnchorY = rodY - 0.04f;
            float bottomClearY = 0.22f * rackScaleY;
            float usableH = Mathf.Max(2.2f, topAnchorY - bottomClearY);

            slotDressScale = rows <= 3 ? 1.04f
                : (rows == 4 ? 1.02f
                : (rows == 5 ? 1.00f
                : (rows == 6 ? 0.98f
                : (rows == 7 ? 0.95f : 0.92f))));
            float dressH = PlumpDressBaseH * slotDressScale;
            float maxStep = rows <= 4 ? 1.04f : 0.95f;
            slotStepY = rows <= 1 ? 0f : Mathf.Min(maxStep, (usableH - dressH) / (rows - 1));
            float totalSpan = dressH + slotStepY * (rows - 1);
            slotTopY = topAnchorY - Mathf.Max(0f, (usableH - totalSpan) * 0.16f);

            float boardTotalH = CameraDirector3D.Instance != null ? CameraDirector3D.Instance.BoardTotalHeight : 10.8f;
            float boardTotalW = boardTotalH * CameraDirector3D.DesignAspect;
            bottomPropScale = Mathf.Clamp(boardTotalH / 10.8f, 0.92f, 1.48f);

            // 自适应缩放 3D 精品屋环境背景，确保 3~8 列衣柜底托严丝合缝坐落于焦糖木地台 Y=0，两侧丝绒窗帘 0 穿插！
            if (boardRoomTransform != null)
            {
                float roomScaleX = Mathf.Max(1.0f, (cols * colPitch + 0.60f) / 5.90f);
                float roomScaleY = Mathf.Max(1.0f, rackScaleY);
                boardRoomTransform.localScale = new Vector3(roomScaleX, roomScaleY, 1.0f);
            }

            // 物理级稳稳坐落于 board_room_ch1 柔粉编织地毯表面 (Y = -1.194 * rackScaleY, Z = -1.35)：
            // plinth_held_dress 顶面 y=0 / 金底 y=-0.18，mech_temp_hook 底面 y=0 / 鹅颈钩尖 (0, 1.00, -0.14)，0 浮空 0 穿地！
            float rugTopY = -1.194f * rackScaleY;
            float plinthLocalY = rugTopY + 0.18f * bottomPropScale;
            float hookStandLocalY = rugTopY;
            float plinthLocalX = -boardTotalW * 0.055f;
            float hookLocalX = boardTotalW * 0.285f;
            float fixtureZ = -1.35f;

            // 饱满 1:1 裙高 0.78 * 1.16 ≈ 0.905，抬升 0.96 令裙摆轻盈悬浮于大理石转台上方 ~5.5cm！
            heldRestWorldPos = boardWorldRoot.transform.TransformPoint(new Vector3(plinthLocalX, plinthLocalY + 0.96f * bottomPropScale, fixtureZ));
            // mech_temp_hook 鹅颈挂钩尖精确位于本地 (0, 1.00, -0.14)，让挂钩上的裙子领口严丝合缝挂在黄铜钩尖！
            hookRestWorldPos = boardWorldRoot.transform.TransformPoint(new Vector3(hookLocalX, hookStandLocalY + 1.00f * bottomPropScale, fixtureZ - 0.14f * bottomPropScale));

            if (plinthAnchor != null)
            {
                plinthAnchor.localPosition = new Vector3(plinthLocalX, plinthLocalY, fixtureZ);
                plinthAnchor.localScale = Vector3.one * bottomPropScale;
            }
            if (tempHookAnchor != null)
            {
                tempHookAnchor.localPosition = new Vector3(hookLocalX, hookStandLocalY, fixtureZ);
                tempHookAnchor.localScale = Vector3.one * bottomPropScale;
            }
        }

        void LayoutColumnsAndFixtures()
        {
            int cols = board.ColumnCount;
            for (int c = 0; c < MaxCols; c++)
            {
                ColumnRig rig = colRigs[c];
                bool active = c < cols;
                rig.root.gameObject.SetActive(active);
                if (!active) continue;

                float x = ColumnX(c);
                rig.root.localPosition = new Vector3(x, 0f, 0f);
                rig.rackVisual.localScale = new Vector3(1f, rackScaleY, 1f);
                rig.rodRestLocalPos = new Vector3(0f, RackRodBaseY * rackScaleY, -0.04f);
                rig.rodTransform.localPosition = rig.rodRestLocalPos;
                rig.rodDipCurrent = 0f;
                rig.rodDipTarget = 0f;
                rig.highlightCurrent = 0f;
                rig.highlightTarget = 0f;

                if (rig.solvedGlowGo != null)
                {
                    rig.solvedGlowGo.transform.localPosition = new Vector3(0f, rackVisualH * 0.5f, 0.24f);
                    rig.solvedGlowGo.transform.localScale = new Vector3(0.94f, rackVisualH * 0.93f, 1f);
                }
                if (rig.dustCoverGo != null)
                {
                    rig.dustCoverGo.transform.localPosition = new Vector3(0f, rackVisualH * 0.50f, -0.44f);
                    rig.dustCoverGo.transform.localScale = new Vector3(1f, rackScaleY, 1f);
                }
                if (rig.lockGroupGo != null)
                {
                    rig.lockGroupGo.transform.localPosition = new Vector3(0f, rackVisualH * 0.50f, -0.54f);
                }
                if (rig.bubbleGroupGo != null)
                {
                    rig.bubbleGroupGo.transform.localPosition = new Vector3(0f, rackVisualH + 0.44f, -0.22f);
                }
            }
        }

        float ColumnX(int col)
        {
            int cols = board != null ? board.ColumnCount : 5;
            return (col - (cols - 1) * 0.5f) * colPitch;
        }

        Vector3 SlotLocalPos(int col, int row)
        {
            // 饱满 1:1 混元裙厚约 0.52m（±0.26m），稳居木柜凹槽内 (z∈[-0.04, -0.22])：
            // 后背不擦碰背板 (+0.39)，前摆完全收于防尘罩 (-0.44) 与金链 (-0.54) 后方，0 穿模 0 Z-fighting！
            float x = ColumnX(col);
            float y = slotTopY - row * slotStepY;
            float z = -0.04f - row * 0.026f;
            return new Vector3(x, y, z);
        }

        public Vector3 SlotWorldPos(int col, int row) =>
            boardWorldRoot.transform.TransformPoint(SlotLocalPos(col, row));

        public Vector3 ColumnCenterWorld(int col) =>
            boardWorldRoot.transform.TransformPoint(new Vector3(ColumnX(col), rackVisualH * 0.5f, 0f));

        public Vector3 ColumnSealWorld(int col) =>
            boardWorldRoot.transform.TransformPoint(new Vector3(ColumnX(col), rackVisualH - 0.34f, -0.10f));

        // ============================================================ 全量状态同步

        public void Refresh()
        {
            if (board == null || !built) return;

            int cols = board.ColumnCount;
            for (int c = 0; c < MaxCols; c++)
            {
                bool activeCol = c < cols;
                if (!activeCol)
                {
                    for (int r = 0; r < MaxRows; r++)
                    {
                        slotPool[c, r].visible = false;
                        slotPool[c, r].root.gameObject.SetActive(false);
                    }
                    continue;
                }

                ColumnRig rig = colRigs[c];
                bool covered = board.IsCovered(c);
                bool locked = board.IsLocked(c);
                bool solved = !covered && board.IsColumnSolved(c);
                int targetType = board.TargetOf(c);

                if (rig.dustCoverGo != null) rig.dustCoverGo.SetActive(covered);
                if (rig.lockGroupGo != null) rig.lockGroupGo.SetActive(locked);
                if (rig.solvedGlowGo != null) rig.solvedGlowGo.SetActive(solved);

                // 专属列列顶 3D 虹彩泡泡 + 旋转目标迷你裙
                if (rig.bubbleGroupGo != null)
                {
                    bool showBubble = targetType >= 0 && !solved;
                    rig.bubbleGroupGo.SetActive(showBubble);
                    if (showBubble)
                    {
                        ItemDef targetItem = ItemForType(targetType);
                        ApplyDressVisualToMesh(rig.bubbleMiniMf, rig.bubbleMiniMr, targetItem, false, 0f, 0.0095f);
                    }
                }

                // 列完成 3D 金丝带印章
                fx3D?.SetColumnSeal(c, solved, ColumnSealWorld(c), false);

                // 填充列内挂裙槽位
                IReadOnlyList<int> items = board.Column(c);
                for (int r = 0; r < MaxRows; r++)
                {
                    DressSlot3D slot = slotPool[c, r];
                    if (r >= items.Count)
                    {
                        slot.visible = false;
                        slot.hasAlarm = false;
                        slot.alarmLeft = -1;
                        slot.root.gameObject.SetActive(false);
                        continue;
                    }

                    slot.visible = true;
                    slot.root.gameObject.SetActive(true);
                    slot.baseLocalPos = SlotLocalPos(c, r);
                    slot.baseScale = slotDressScale;
                    slot.root.localPosition = slot.baseLocalPos;
                    slot.root.localRotation = Quaternion.identity;
                    slot.root.localScale = Vector3.one * slot.baseScale;
                    slot.visualPivot.localScale = Vector3.one;
                    slot.visualPivot.localRotation = Quaternion.identity;

                    int typeIdx = items[r];
                    bool wrapped = board.IsWrapped(c, r);
                    bool hasKey = board.HasKey(c, r);
                    int alarmLeft = board.AlarmLeft(c, r);

                    ConfigureSlotVisual(slot, typeIdx, wrapped, hasKey, alarmLeft, showHanger: true);
                }
            }

            // 底部 3D 手持裙
            RefreshHeldAndHook();
            UpdatePickModeHighlights();
            SyncOverlayBadges();
        }

        void RefreshHeldAndHook()
        {
            if (board == null) return;
            bool hasHeld = board.Held != SortBoard.Empty;
            heldSlot3D.visible = hasHeld;
            heldSlot3D.root.gameObject.SetActive(hasHeld);
            if (hasHeld)
            {
                heldSlot3D.baseScale = 1.16f * bottomPropScale;
                if (!isDraggingHeld && !debugDragActive)
                {
                    heldSlot3D.root.position = heldRestWorldPos;
                    heldSlot3D.root.rotation = Quaternion.identity;
                    heldSlot3D.root.localScale = Vector3.one * heldSlot3D.baseScale;
                }
                ConfigureSlotVisual(heldSlot3D, board.Held, false, false, -1, showHanger: board.Held != board.MysteryIndex);
            }

            // 临时挂钩状态与挂件（有贴图时用白底亮色，未解锁轻柔偏灰银）
            bool hookUnlocked = board.HookUnlocked;
            if (tempHookMat != null)
            {
                Color unlockedTint = tempHookMat.mainTexture != null ? Color.white : WarmGold;
                Color lockedTint = tempHookMat.mainTexture != null
                    ? new Color(0.84f, 0.80f, 0.84f, 1f)
                    : new Color(0.76f, 0.72f, 0.74f, 1f);
                tempHookMat.SetColor(PropColor, hookUnlocked ? unlockedTint : lockedTint);
            }
            bool hasHook = board.Hook != SortBoard.Empty;
            hookSlot3D.visible = hasHook;
            hookSlot3D.root.gameObject.SetActive(hasHook);
            if (hasHook)
            {
                hookSlot3D.baseScale = 1.02f * bottomPropScale;
                hookSlot3D.root.position = hookRestWorldPos;
                hookSlot3D.root.rotation = Quaternion.identity;
                hookSlot3D.root.localScale = Vector3.one * hookSlot3D.baseScale;
                ConfigureSlotVisual(hookSlot3D, board.Hook, false, false, -1, showHanger: board.Hook != board.MysteryIndex);
            }
        }

        void ConfigureSlotVisual(DressSlot3D slot, int typeIdx, bool wrapped, bool hasKey, int alarmLeft, bool showHanger)
        {
            slot.isWrapped = wrapped;
            slot.hasKey = hasKey;
            slot.hasAlarm = alarmLeft >= 0;
            slot.alarmLeft = alarmLeft;
            slot.isAlarmUrgent = alarmLeft >= 0 && alarmLeft <= 3;

            bool isMystery = board != null && typeIdx == board.MysteryIndex;
            bool showBox = wrapped || isMystery;

            slot.dressMr.gameObject.SetActive(!showBox);
            if (slot.hangerGo != null) slot.hangerGo.SetActive(showHanger && !showBox);
            if (slot.parcelGo != null) slot.parcelGo.SetActive(showBox);
            if (slot.keyGo != null) slot.keyGo.SetActive(hasKey);
            if (slot.alarmGo != null) slot.alarmGo.SetActive(alarmLeft >= 0);

            if (!showBox)
            {
                ItemDef item = ItemForType(typeIdx);
                ApplyDressVisualToMesh(slot.dressMf, slot.dressMr, item, isMystery, 0f);
            }
        }

        ItemDef ItemForType(int typeIdx)
        {
            if (board != null && typeIdx == board.MysteryIndex) return mystery;
            if (palette != null && typeIdx >= 0 && typeIdx < palette.Count) return palette[typeIdx];
            return null;
        }

        /// <summary>
        /// Phase 0.5 饱满 1:1 混元 3D 棋盘挂裙渲染管线：
        /// 1. 6 件招牌混元裙（teal_sailor/pink_gingham/lemon_print/orange_slice/ivory_lace/black_ribbon）
        ///    100% 原始无损渲染 BoardModels/mini_* + Textures/dress_*（_HairRecolorWeight=0）+ 暖可可棕漫画外描边！
        /// 2. lolita_bell / pinafore_overall 走重塑后的饱满 1:1 BoardLod1 + 3 区顶点色精染；
        /// 3. 其余全部款式自动匹配同廓形饱满混元 mini_*，通过 GPU Instanced Alpha 遮罩只染主布料、雪白衣领与蝴蝶结 100% 原样保留！
        /// </summary>
        void ApplyDressVisualToMesh(MeshFilter mf, MeshRenderer mr, ItemDef item, bool isMystery, float highlightGlow,
            float outlineWidth = BoardDressOutlineWidth)
        {
            if (mf == null || mr == null) return;

            ResolveBoardDressVisual(item, out Mesh mesh, out string texPath, out bool useMaskTint,
                out Color fabricCol, out Color trimCol, out Color accentCol,
                out float recolorWeight, out float baseLuma, out Color dyeMain, out Color dyeShadow);

            mf.sharedMesh = mesh;
            mr.sharedMaterial = GetOrCreateInstancedDressMat(texPath);

            // 全参数走 MaterialPropertyBlock + UNITY_INSTANCING_BUFFER，64 件棋盘挂裙稳定合批至 5~8 DrawCalls！
            sharedMpb.Clear();
            sharedMpb.SetColor(PropColor, fabricCol);
            sharedMpb.SetColor(PropTrimColor, trimCol);
            sharedMpb.SetColor(PropAccentColor, accentCol);
            sharedMpb.SetFloat(PropUseMask, useMaskTint ? 1.0f : 0.0f);
            sharedMpb.SetFloat(PropRecolorW, recolorWeight);
            sharedMpb.SetFloat(PropBaseLuma, baseLuma);
            sharedMpb.SetColor(PropDyeCol, dyeMain);
            sharedMpb.SetColor(PropShadowCol, dyeShadow);
            sharedMpb.SetFloat(PropHighlight, highlightGlow);
            sharedMpb.SetFloat(PropOutlineW, outlineWidth);
            sharedMpb.SetColor(PropOutlineC, CocoaOutline);
            mr.SetPropertyBlock(sharedMpb);
        }

        void ResolveBoardDressVisual(
            ItemDef item,
            out Mesh mesh,
            out string texPath,
            out bool useMaskTint,
            out Color fabricCol,
            out Color trimCol,
            out Color accentCol,
            out float recolorWeight,
            out float baseLuma,
            out Color dyeMain,
            out Color dyeShadow)
        {
            string id = item != null && !string.IsNullOrEmpty(item.id) ? item.id : "teal_sailor";
            PaperDoll3DStage.ResolveDressStyle(item, out string archetypeKey, out bool sleeveless,
                out string lod1TexPath, out bool lod1UseMask, out Color lod1Fabric, out Color lod1Trim, out Color lod1Accent);

            trimCol = lod1Trim;
            accentCol = lod1Accent;
            recolorWeight = 0f;
            baseLuma = 0.72f;
            dyeMain = Color.white;
            dyeShadow = new Color(0.75f, 0.65f, 0.72f, 1f);

            // 1. 6 件招牌混元 3D 饱满 1:1 迷你裙：原模 + 原图 0 染色损耗，100% 还原玩家最爱的胖萌手办质感！
            if (BespokeMiniIds.Contains(id))
            {
                Mesh miniMesh = ResolveMiniMesh(id);
                string miniTexPath = TexRes + "dress_" + id;
                if (miniMesh != null && Resources.Load<Texture2D>(miniTexPath) != null)
                {
                    mesh = miniMesh;
                    texPath = miniTexPath;
                    useMaskTint = false;
                    fabricCol = Color.white;
                    baseLuma = MiniBaseLuma.TryGetValue(id, out float bl) ? bl : 0.72f;
                    return;
                }
            }

            // 2. 重塑为饱满 1:1 比例的洛丽塔钟形裙 & 学院背带裙：保留独特轮廓 + 3 区精染 + 可可漫画描边
            if (archetypeKey == "lolita_bell" || archetypeKey == "pinafore_overall")
            {
                Mesh plumpLod1 = LoadCachedMesh("lod1_" + archetypeKey, Lod1Res + "lod1_" + archetypeKey);
                if (plumpLod1 != null)
                {
                    mesh = plumpLod1;
                    texPath = lod1TexPath;
                    if (texPath != null && texPath.EndsWith("tpl_base_solid"))
                    {
                        string specialTex = archetypeKey == "lolita_bell"
                            ? TexRes + "tpl_p0_lolita"
                            : TexRes + "tpl_p0_pinafore";
                        if (Resources.Load<Texture2D>(specialTex) != null)
                            texPath = specialTex;
                    }
                    useMaskTint = lod1UseMask;
                    fabricCol = lod1Fabric;
                    return;
                }
            }

            // 3. 其余全衣柜款式：按廓形家族匹配最契合的饱满 1:1 混元 3D 迷你裙，Alpha 遮罩只染主布料、领结雪白如新！
            string miniFamily = PickMiniFamilyKey(id, archetypeKey, sleeveless);
            Mesh familyMesh = ResolveMiniMesh(miniFamily);
            string familyTexPath = TexRes + "dress_" + miniFamily;
            if (familyMesh != null && Resources.Load<Texture2D>(familyTexPath) != null)
            {
                mesh = familyMesh;
                texPath = familyTexPath;
                useMaskTint = false;
                fabricCol = Color.white;
                recolorWeight = 1.0f;
                baseLuma = MiniBaseLuma.TryGetValue(miniFamily, out float fbl) ? fbl : 0.72f;
                Color targetAccent = item != null ? item.accent : new Color(0.95f, 0.65f, 0.74f, 1f);
                ComputeCandyDyePair(targetAccent, out dyeMain, out dyeShadow);
                return;
            }

            // 4. 极端回退（若 BoardModels 暂未就绪）
            mesh = ResolveLod1Mesh(archetypeKey);
            texPath = lod1TexPath;
            useMaskTint = lod1UseMask;
            fabricCol = lod1Fabric;
        }

        Mesh ResolveBoardDressMesh(ItemDef item)
        {
            string id = item != null && !string.IsNullOrEmpty(item.id) ? item.id : "teal_sailor";
            if (BespokeMiniIds.Contains(id))
            {
                Mesh m = ResolveMiniMesh(id);
                if (m != null) return m;
            }
            PaperDoll3DStage.ResolveDressStyle(item, out string archetypeKey, out bool sleeveless,
                out _, out _, out _, out _, out _);
            if (archetypeKey == "lolita_bell" || archetypeKey == "pinafore_overall")
            {
                Mesh plumpLod1 = LoadCachedMesh("lod1_" + archetypeKey, Lod1Res + "lod1_" + archetypeKey);
                if (plumpLod1 != null) return plumpLod1;
            }
            string miniFamily = PickMiniFamilyKey(id, archetypeKey, sleeveless);
            Mesh fm = ResolveMiniMesh(miniFamily);
            return fm != null ? fm : ResolveLod1Mesh(archetypeKey);
        }

        static string PickMiniFamilyKey(string id, string archetypeKey, bool sleeveless)
        {
            if (BespokeMiniIds.Contains(id)) return id;
            if (archetypeKey == "sailor_puff") return "teal_sailor";
            if (DarkMiniFamily.Contains(id)) return "black_ribbon";
            if (IvoryMiniFamily.Contains(id)) return "ivory_lace";
            if (LemonMiniFamily.Contains(id)) return "lemon_print";
            if (sleeveless) return "orange_slice";
            return "pink_gingham";
        }

        static void ComputeCandyDyePair(Color accent, out Color dyeMain, out Color dyeShadow)
        {
            Color.RGBToHSV(accent, out float h, out float s, out float v);
            float sMain = s < 0.08f ? s : Mathf.Clamp(s * 1.08f, 0.24f, 0.92f);
            float vMain = v < 0.28f
                ? Mathf.Clamp(v * 1.18f, 0.22f, 0.38f)
                : Mathf.Clamp(Mathf.Lerp(v, 0.95f, 0.14f), 0.42f, 0.97f);
            dyeMain = Color.HSVToRGB(h, sMain, vMain);

            // 日系手办彩度暗部（轻微冷梅紫偏色，绝不发灰脏泥！）
            float hShift = (h < 0.16f || h > 0.88f) ? -0.022f : 0.022f;
            float hShd = Mathf.Repeat(h + hShift, 1f);
            float sShd = s < 0.08f ? Mathf.Max(s, 0.12f) : Mathf.Clamp(sMain * 1.14f, 0.26f, 0.95f);
            float vShd = Mathf.Clamp(vMain * 0.72f, 0.14f, 0.78f);
            dyeShadow = Color.HSVToRGB(hShd, sShd, vShd);
        }

        Material GetOrCreateInstancedDressMat(string texPath)
        {
            string key = string.IsNullOrEmpty(texPath) ? "__white" : texPath;
            if (dressMatByTex.TryGetValue(key, out Material cached) && cached != null)
                return cached;

            var mat = new Material(toonShader)
            {
                name = "Mat_BoardDress_" + key,
                enableInstancing = true,
            };
            Texture2D tex = !string.IsNullOrEmpty(texPath) ? Resources.Load<Texture2D>(texPath) : null;
            mat.mainTexture = tex != null ? tex : Texture2D.whiteTexture;
            mat.SetColor(PropColor, Color.white);
            mat.SetColor(PropTrimColor, new Color(1.0f, 0.992f, 0.976f, 1f));
            mat.SetColor(PropAccentColor, new Color(0.98f, 0.68f, 0.76f, 1f));
            mat.SetFloat(PropUseMask, 0f);
            mat.SetFloat(PropRecolorW, 0f);
            mat.SetFloat(PropBaseLuma, 0.72f);
            mat.SetColor(PropDyeCol, Color.white);
            mat.SetColor(PropShadowCol, new Color(0.75f, 0.65f, 0.72f, 1f));
            mat.SetFloat("_SoftWrap", 1f);
            mat.SetFloat("_UseVertexAO", 1f);
            mat.SetFloat("_IsFace", 0.12f);
            mat.SetFloat("_SpecStrength", 0.24f);
            mat.SetFloat("_SpecPower", 18f);
            mat.SetFloat("_RimStrength", 0.28f);
            mat.SetFloat("_BounceStrength", 0.52f);
            mat.SetFloat(PropOutlineW, BoardDressOutlineWidth);
            mat.SetColor(PropOutlineC, CocoaOutline);
            mat.SetVector("_LightDir", new Vector4(-0.34f, 0.68f, -0.64f, 0f));

            dressMatByTex[key] = mat;
            return mat;
        }

        Mesh ResolveMiniMesh(string miniKey)
        {
            return LoadCachedMesh("mini_" + miniKey, MiniRes + "mini_" + miniKey);
        }

        Mesh LoadCachedMesh(string cacheKey, string resPath)
        {
            if (lod1MeshCache.TryGetValue(cacheKey, out Mesh cached))
                return cached;
            Mesh found = LoadMeshFromPrefab(resPath);
            lod1MeshCache[cacheKey] = found;
            return found;
        }

        Mesh ResolveLod1Mesh(string archetypeKey)
        {
            string key = "lod1_fb_" + archetypeKey;
            if (lod1MeshCache.TryGetValue(key, out Mesh cached) && cached != null)
                return cached;

            Mesh found = LoadMeshFromPrefab(Lod1Res + "lod1_" + archetypeKey);
            if (found == null)
            {
                if (archetypeKey == "lolita_bell")
                    found = LoadMeshFromPrefab(Lod1Res + "lod1_tiered_cake");
                else if (archetypeKey == "pinafore_overall")
                    found = LoadMeshFromPrefab(Lod1Res + "lod1_sleeveless_a");
            }
            if (found == null)
                found = LoadMeshFromPrefab(Lod1Res + "lod1_peterpan_puff");
            if (found == null)
                found = LoadMeshFromPrefab(Lod1Res + "lod1_sailor_puff");
            if (found == null)
                found = GetProceduralFallbackDressMesh();

            lod1MeshCache[key] = found;
            return found;
        }

        static Mesh LoadMeshFromPrefab(string resPath)
        {
            GameObject prefab = Resources.Load<GameObject>(resPath);
            if (prefab == null) return null;
            var mf = prefab.GetComponentInChildren<MeshFilter>(true);
            return mf != null ? mf.sharedMesh : null;
        }

        /// <summary>若 LOD1 FBX 暂未就绪，构建 3 区顶点色（R=裙身/G=雪白圆领蕾丝边/B=腰部蝴蝶结）立体裙兜底网格。</summary>
        Mesh GetProceduralFallbackDressMesh()
        {
            if (proceduralFallbackDressMesh != null) return proceduralFallbackDressMesh;
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var tris = new List<int>();

            // 轮廓分段：挂点 (0,0,0) -> 领口(-0.06) -> 胸(-0.24) -> 腰(-0.36) -> 蓬蓬裙摆(-0.84)
            float[] ys = { -0.05f, -0.14f, -0.32f, -0.44f, -0.74f, -0.84f };
            float[] rx = { 0.11f,  0.22f,  0.16f,  0.24f,  0.34f,  0.35f };
            float[] rz = { 0.08f,  0.12f,  0.10f,  0.14f,  0.18f,  0.18f };
            const int segs = 16;

            for (int r = 0; r < ys.Length; r++)
            {
                float v = 1f - r / (float)(ys.Length - 1);
                Color zoneCol = (r == 0 || r == ys.Length - 1)
                    ? new Color(0f, 1f, 0f, 0.92f) // G = 领口与裙边白蕾丝
                    : (r == 2 ? new Color(0f, 0f, 1f, 0.90f) // B = 腰带/蝴蝶结撞色
                              : new Color(1f, 0f, 0f, Mathf.Lerp(0.95f, 0.78f, r / 5f))); // R = 主布料 + 柔和 AO
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float ang = u * Mathf.PI * 2f;
                    float pleat = r >= 3 ? (1f + 0.06f * Mathf.Sin(ang * 8f)) : 1f;
                    float x = Mathf.Sin(ang) * rx[r] * pleat;
                    float z = -Mathf.Cos(ang) * rz[r] * pleat;
                    verts.Add(new Vector3(x, ys[r], z));
                    norms.Add(new Vector3(x, 0.18f, z).normalized);
                    uvs.Add(new Vector2(u, v));
                    cols.Add(zoneCol);
                }
            }
            int stride = segs + 1;
            for (int r = 0; r < ys.Length - 1; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int a = r * stride + s;
                    int b = a + 1;
                    int c = (r + 1) * stride + s;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var m = new Mesh { name = "ProceduralFallbackLod1Dress" };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            proceduralFallbackDressMesh = m;
            return m;
        }

        // ============================================================ 6 拍物理爽感操作协程

        public void SetNextFlightOrigin(Vector3 worldPos)
        {
            hasCustomFlightOrigin = true;
            customFlightOrigin = worldPos;
        }

        public void PlayDealIn(float delay)
        {
            if (!Application.isPlaying || !gameObject.activeInHierarchy || board == null) return;
            StartCoroutine(DealInRoutine(delay));
        }

        IEnumerator DealInRoutine(float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            Sfx.Play(SfxId.DealIn);
            int cols = board.ColumnCount;
            for (int c = 0; c < cols; c++)
            {
                int count = board.CountIn(c);
                for (int r = 0; r < count; r++)
                {
                    slotPool[c, r].dominoDelay = c * 0.032f + r * 0.018f;
                    slotPool[c, r].dominoTimer = 0.22f;
                }
            }
        }

        public IEnumerator PlayColumn(int column)
        {
            if (board == null || !board.CanPlay(column)) yield break;
            Busy = true;

            int prevHeld = board.Held;
            int prevCount = board.CountIn(column);
            Vector3 bottomPosBefore = prevCount > 0 ? SlotWorldPos(column, prevCount - 1) : ColumnCenterWorld(column);

            // 执行纯逻辑状态推进（100% 保留 SortBoard.cs 核心玩法真源！）
            board.Play(column);
            SortBoard.PlayKind kind = board.LastPlayKind;

            Vector3 topTargetWorld = SlotWorldPos(column, 0);

            // Beat 1: 手持 3D 挂裙 0.18s 抛物线磁吸飞入列顶 + 优雅 180° 翻转
            if (kind != SortBoard.PlayKind.EjectToHand && prevHeld != SortBoard.Empty)
            {
                Vector3 fromWorld = hasCustomFlightOrigin ? customFlightOrigin : heldRestWorldPos;
                hasCustomFlightOrigin = false;

                heldSlot3D.root.gameObject.SetActive(false);
                flightSlot3D.root.gameObject.SetActive(true);
                ConfigureSlotVisual(flightSlot3D, prevHeld, false, false, -1, showHanger: prevHeld != board.MysteryIndex);

                Sfx.Play(SfxId.Whoosh);
                float elapsed = 0f;
                const float flyDur = 0.18f;
                Vector3 midWorld = (fromWorld + topTargetWorld) * 0.5f + new Vector3(0f, 0.95f, -1.25f);
                float startScale = 1.12f * bottomPropScale;
                float endScale = slotDressScale;

                while (elapsed < flyDur)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / flyDur);
                    float e = 1f - (1f - u) * (1f - u) * (1f - u);
                    float omt = 1f - e;
                    Vector3 p = omt * omt * fromWorld + 2f * omt * e * midWorld + e * e * topTargetWorld;
                    flightSlot3D.root.position = p;
                    flightSlot3D.root.rotation = Quaternion.Euler(-12f * Mathf.Sin(u * Mathf.PI), e * 360f, Mathf.Sin(u * Mathf.PI) * -10f);
                    flightSlot3D.root.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, e);
                    yield return null;
                }
                flightSlot3D.root.gameObject.SetActive(false);
            }
            else
            {
                hasCustomFlightOrigin = false;
            }

            // Beat 2: 落地挤压拉伸 (1.14x0.88) + 挂杆下压回弹 + 18ms 骨牌级联下沉！
            Sfx.Play(SfxId.Land);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            Refresh();

            if (column >= 0 && column < MaxCols)
                colRigs[column].rodDipCurrent = -0.10f;

            int newCount = board.CountIn(column);
            if (newCount > 0)
            {
                slotPool[column, 0].squashTimer = 0.22f;
                for (int r = 1; r < newCount; r++)
                {
                    slotPool[column, r].dominoDelay = r * 0.018f; // 18ms 骨牌波浪级联！
                    slotPool[column, r].dominoTimer = 0.18f;
                }
            }
            fx3D?.BurstSparkles(topTargetWorld, new Color(1f, 0.92f, 0.68f, 1f), 6);

            // Beat 3: 列底顶出裙划小弧线跃入底部 3D 手持圆台
            if (board.Held != SortBoard.Empty)
            {
                Vector3 ejectFrom = kind == SortBoard.PlayKind.FillAndReturnHook ? hookRestWorldPos : bottomPosBefore;
                Sfx.Play(SfxId.Drop);
                float elapsed = 0f;
                const float popDur = 0.15f;
                Vector3 mid = (ejectFrom + heldRestWorldPos) * 0.5f + new Vector3(0f, 0.55f, -0.95f);
                while (elapsed < popDur)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / popDur);
                    float e = 1f - (1f - u) * (1f - u);
                    float omt = 1f - e;
                    heldSlot3D.root.position = omt * omt * ejectFrom + 2f * omt * e * mid + e * e * heldRestWorldPos;
                    heldSlot3D.root.rotation = Quaternion.Euler(0f, (1f - e) * 180f, Mathf.Sin(u * Mathf.PI) * 10f);
                    heldSlot3D.root.localScale = Vector3.one * Mathf.Lerp(slotDressScale, heldSlot3D.baseScale, e);
                    yield return null;
                }
                heldSlot3D.root.position = heldRestWorldPos;
                heldSlot3D.root.rotation = Quaternion.identity;
                heldSlot3D.root.localScale = Vector3.one * heldSlot3D.baseScale;
                heldSlot3D.squashTimer = 0.18f;
            }

            // Beat 4 & 5: 机制响应（钥匙飞锁 / 防尘罩拉开 / 满列同款归类高潮 — 零阻塞！）
            if (board.LastUnlocked.Length > 0)
            {
                int unlockCol = board.LastUnlocked[0];
                Sfx.Play(SfxId.Unlock);
                Vector3 lockPos = colRigs[unlockCol].lockGroupGo.transform.position;
                StartCoroutine(fx3D.PlayKeyFlight(bottomPosBefore, lockPos, () =>
                {
                    if (colRigs[unlockCol].lockGroupGo != null)
                        colRigs[unlockCol].lockGroupGo.SetActive(false);
                }));
            }

            if (board.LastOpened.Length > 0)
            {
                Sfx.Play(SfxId.Cover);
                for (int i = 0; i < board.LastOpened.Length; i++)
                {
                    int oc = board.LastOpened[i];
                    fx3D?.BurstSparkles(ColumnCenterWorld(oc), new Color(0.92f, 0.84f, 1.0f, 1f), 14);
                }
            }

            if (board.IsColumnSolved(column))
                TriggerColumnClearCelebration(column);

            // 检查自动沉底是否顺带完成其它列
            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                for (int i = 0; i < board.LastSettles.Length; i++)
                {
                    int sc = board.LastSettles[i].Column;
                    int scCnt = board.CountIn(sc);
                    if (scCnt > 0) slotPool[sc, scCnt - 1].squashTimer = 0.20f;
                }
            }

            Busy = false;
        }

        void TriggerColumnClearCelebration(int col)
        {
            float now = Time.unscaledTime;
            comboCount = (now - lastClearTime <= 4.0f) ? Mathf.Min(comboCount + 1, 4) : 1;
            lastClearTime = now;

            Sfx.PlayClear(comboCount);
            WxBridge.Vibrate(WxBridge.Buzz.Medium);

            Vector3 center = ColumnCenterWorld(col);
            Vector3 sealPos = ColumnSealWorld(col);
            fx3D?.PlayColumnSweep(col, center, colPitch, rackVisualH);
            fx3D?.SetColumnSeal(col, true, sealPos, true);
            fx3D?.BurstConfetti(center + new Vector3(0f, 0.6f, 0f), 22 + comboCount * 4, 1.35f);
            fx3D?.PulseFever(comboCount);

            if (fx2D != null)
            {
                string word = comboCount >= 2
                    ? ComboWords[Mathf.Clamp(comboCount - 1, 0, ComboWords.Length - 1)] + " ×" + comboCount
                    : ComboWords[0];
                Color c = ComboColors[Mathf.Clamp(comboCount - 1, 0, ComboColors.Length - 1)];
                fx2D.FloatWord(WorldToUiPoint(center + new Vector3(0f, 1.2f, 0f)), word, c);
            }
        }

        public IEnumerator PlaySwap(int column, int row)
        {
            if (board == null || !board.CanSwap(column, row)) yield break;
            Busy = true;
            Sfx.Play(SfxId.Swap);

            Vector3 cellPos = SlotWorldPos(column, row);
            board.Swap(column, row);
            fx3D?.BurstSparkles(cellPos, new Color(1.0f, 0.62f, 0.78f, 1f), 12);
            fx3D?.BurstSparkles(heldRestWorldPos, new Color(0.45f, 0.90f, 0.85f, 1f), 10);

            yield return new WaitForSeconds(0.14f);
            Refresh();
            if (row >= 0 && row < board.CountIn(column))
                slotPool[column, row].squashTimer = 0.22f;
            heldSlot3D.squashTimer = 0.22f;

            if (board.IsColumnSolved(column))
                TriggerColumnClearCelebration(column);
            Busy = false;
        }

        public IEnumerator PlayHook()
        {
            if (board == null || !board.CanUseHook) yield break;
            Busy = true;
            Sfx.Play(SfxId.Place);
            board.UseHook();
            fx3D?.BurstSparkles(hookRestWorldPos, WarmGold, 10);
            yield return new WaitForSeconds(0.12f);
            Refresh();
            heldSlot3D.squashTimer = 0.18f;
            hookSlot3D.squashTimer = 0.18f;
            Busy = false;
        }

        public IEnumerator Finale(string bannerText)
        {
            Busy = true;
            Sfx.Play(SfxId.Finale);
            WxBridge.Vibrate(WxBridge.Buzz.Heavy);

            int cols = board != null ? board.ColumnCount : 5;
            for (int c = 0; c < cols; c++)
            {
                Vector3 center = ColumnCenterWorld(c);
                fx3D?.PlayColumnSweep(c, center, colPitch, rackVisualH);
                fx3D?.BurstConfetti(center + new Vector3(0f, 0.8f, 0f), 16, 1.45f);
            }
            if (fx2D != null && !string.IsNullOrEmpty(bannerText))
                StartCoroutine(fx2D.Splash(bannerText, ""));

            yield return new WaitForSeconds(0.85f);
            Busy = false;
        }

        public void Deny(int column)
        {
            if (column >= 0 && column < MaxCols)
                colRigs[column].denyShakeRemain = 0.26f;
        }

        public void ConfigureHints(int nextGuideCol, bool verbose)
        {
            guideColumn = nextGuideCol;
            if (guidePointer != null)
            {
                bool show = guideColumn >= 0 && board != null && guideColumn < board.ColumnCount && board.CanPlay(guideColumn);
                guidePointer.gameObject.SetActive(show);
                if (show && guidePointerText != null)
                    guidePointerText.text = verbose ? "点这里放裙" : "点这里";
            }
            SyncOverlayBadges();
        }

        // ============================================================ 双模交互支撑（供 Board3DInput 调用）

        public float GetDragPlaneZ() => CameraDirector3D.BoardWorldOrigin.z - 1.15f;

        public void BeginDragHeld(Vector3 worldPos)
        {
            if (board == null || board.Held == SortBoard.Empty || Busy) return;
            isDraggingHeld = true;
            dragWorldPos = worldPos;
            dragSwayDeg = 0f;
            Sfx.Play(SfxId.Lift);
            if (hoverShadowTransform != null)
                hoverShadowTransform.gameObject.SetActive(true);
        }

        public void UpdateDragHeld(Vector3 worldPos, float swayDeg, int nextHoverCol)
        {
            if (!isDraggingHeld) return;
            dragWorldPos = worldPos;
            dragSwayDeg = Mathf.Clamp(swayDeg, -18f, 18f);
            SetHoverColumn(nextHoverCol);
            ApplyDragVisuals();
        }

        public void EndDragHeld(int commitCol)
        {
            if (!isDraggingHeld) return;
            Vector3 releasePos = dragWorldPos;
            isDraggingHeld = false;
            SetHoverColumn(-1);
            if (hoverShadowTransform != null) hoverShadowTransform.gameObject.SetActive(false);
            if (dropGhostRoot != null) dropGhostRoot.gameObject.SetActive(false);

            if (commitCol >= 0 && board != null && board.CanPlay(commitCol))
            {
                SetNextFlightOrigin(releasePos);
                OnColumnClicked?.Invoke(commitCol);
                return;
            }

            // 未命中有效列，柔和回弹至底部 3D 手持圆台
            heldSlot3D.root.position = heldRestWorldPos;
            heldSlot3D.root.rotation = Quaternion.identity;
            heldSlot3D.root.localScale = Vector3.one * heldSlot3D.baseScale;
            heldSlot3D.squashTimer = 0.16f;
        }

        void SetHoverColumn(int col)
        {
            if (hoverColumn == col) return;
            hoverColumn = col;
            int cols = board != null ? board.ColumnCount : 0;
            for (int c = 0; c < cols; c++)
            {
                bool hit = c == hoverColumn && board != null && board.CanPlay(c);
                colRigs[c].rodDipTarget = hit ? -0.085f : 0f;
                colRigs[c].highlightTarget = hit ? 0.85f : (pickMode ? 0.42f : 0f);
            }

            bool showGhost = hoverColumn >= 0 && board != null && board.CanPlay(hoverColumn) && board.Held != SortBoard.Empty;
            if (dropGhostRoot != null)
            {
                dropGhostRoot.gameObject.SetActive(showGhost);
                if (showGhost)
                {
                    dropGhostRoot.position = SlotWorldPos(hoverColumn, 0) + new Vector3(0f, 0.04f, -0.18f);
                    dropGhostRoot.localScale = Vector3.one * (slotDressScale * 1.02f);
                    ItemDef heldItem = ItemForType(board.Held);
                    dropGhostMf.sharedMesh = ResolveBoardDressMesh(heldItem);
                }
            }
        }

        void ApplyDragVisuals()
        {
            if (heldSlot3D == null || !heldSlot3D.visible) return;
            heldSlot3D.root.position = dragWorldPos;
            heldSlot3D.root.rotation = Quaternion.Euler(-8f, dragSwayDeg * 0.55f, dragSwayDeg);
            heldSlot3D.root.localScale = Vector3.one * (heldSlot3D.baseScale * 1.08f);

            if (hoverShadowTransform != null && hoverShadowTransform.gameObject.activeSelf)
            {
                hoverShadowTransform.position = new Vector3(dragWorldPos.x, dragWorldPos.y - 0.84f * bottomPropScale, dragWorldPos.z + 0.45f);
            }
        }

        void UpdatePickModeHighlights()
        {
            int cols = board != null ? board.ColumnCount : 0;
            for (int c = 0; c < cols; c++)
            {
                bool avail = pickMode && board != null && !board.IsCovered(c) && !board.IsLocked(c);
                colRigs[c].highlightTarget = avail ? 0.45f : (c == hoverColumn ? 0.85f : 0f);
            }
        }

        public int GetNearestValidColumn(float worldX, float maxDist = -1f)
        {
            if (board == null) return -1;
            float limit = maxDist > 0f ? maxDist : colPitch * 0.85f;
            float bestDist = limit;
            int bestCol = -1;
            int cols = board.ColumnCount;
            for (int c = 0; c < cols; c++)
            {
                float cx = boardWorldRoot.transform.position.x + ColumnX(c);
                float d = Mathf.Abs(worldX - cx);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestCol = c;
                }
            }
            return bestCol;
        }

        public bool TryPickColumnOrCell(Ray ray, out int col, out int row)
        {
            col = -1;
            row = -1;
            if (board == null) return false;
            float planeZ = CameraDirector3D.BoardWorldOrigin.z - 0.16f;
            if (Mathf.Abs(ray.direction.z) < 0.0001f) return false;
            float t = (planeZ - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            Vector3 hit = ray.origin + ray.direction * t;
            Vector3 local = boardWorldRoot.transform.InverseTransformPoint(hit);

            // 检查垂直范围（衣柜底部 -0.25 到顶部 +0.65）
            if (local.y < -0.35f || local.y > rackVisualH + 0.75f) return false;

            col = GetNearestValidColumn(hit.x, colPitch * 0.56f);
            if (col < 0) return false;

            int count = board.CountIn(col);
            if (count <= 0)
            {
                row = -1;
                return true;
            }
            // 按 Y 匹配最近槽位（靠下的槽视觉上压在上面，优先命中下方）
            float bestYDist = float.MaxValue;
            for (int r = count - 1; r >= 0; r--)
            {
                float centerY = slotTopY - r * slotStepY - PlumpDressBaseH * 0.5f * slotDressScale;
                float d = Mathf.Abs(local.y - centerY);
                if (d < bestYDist)
                {
                    bestYDist = d;
                    row = r;
                }
            }
            return true;
        }

        public bool HitHeldPlinth(Ray ray)
        {
            if (board == null || board.Held == SortBoard.Empty) return false;
            float planeZ = heldRestWorldPos.z;
            if (Mathf.Abs(ray.direction.z) < 0.0001f) return false;
            float t = (planeZ - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            Vector3 hit = ray.origin + ray.direction * t;
            Vector3 center = heldRestWorldPos + new Vector3(0f, -0.45f * bottomPropScale, 0f);
            float dx = Mathf.Abs(hit.x - center.x);
            float dy = Mathf.Abs(hit.y - center.y);
            return dx <= 0.92f * bottomPropScale && dy <= 0.95f * bottomPropScale;
        }

        public bool HitTempHook(Ray ray)
        {
            if (board == null) return false;
            float planeZ = hookRestWorldPos.z;
            if (Mathf.Abs(ray.direction.z) < 0.0001f) return false;
            float t = (planeZ - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            Vector3 hit = ray.origin + ray.direction * t;
            Vector3 center = hookRestWorldPos + new Vector3(0f, -0.42f * bottomPropScale, 0f);
            float dx = Mathf.Abs(hit.x - center.x);
            float dy = Mathf.Abs(hit.y - center.y);
            return dx <= 0.78f * bottomPropScale && dy <= 0.95f * bottomPropScale;
        }

        // ============================================================ Phase 0 确定性调试与截图钩子

        /// <summary>Phase 0 验收钩子：定格手持裙拖拽悬停在 colIndex 上方（倾斜+阴影+挂杆下压+半透落位虚影）。colIndex&lt;0 清除。</summary>
        public void DebugSetDragPreview(int colIndex)
        {
            if (board == null || !built) return;
            if (colIndex < 0 || colIndex >= board.ColumnCount || board.Held == SortBoard.Empty)
            {
                debugDragActive = false;
                isDraggingHeld = false;
                SetHoverColumn(-1);
                if (hoverShadowTransform != null) hoverShadowTransform.gameObject.SetActive(false);
                if (dropGhostRoot != null) dropGhostRoot.gameObject.SetActive(false);
                RefreshHeldAndHook();
                FlushRackVisualPropsImmediate();
                return;
            }

            debugDragActive = true;
            isDraggingHeld = false;
            Vector3 targetTop = SlotWorldPos(colIndex, 0);
            dragWorldPos = targetTop + new Vector3(0.18f, 0.52f, -1.10f);
            dragSwayDeg = 13.5f;

            SetHoverColumn(colIndex);
            colRigs[colIndex].rodDipCurrent = -0.09f;
            colRigs[colIndex].rodTransform.localPosition = colRigs[colIndex].rodRestLocalPos + new Vector3(0f, -0.09f, 0f);
            colRigs[colIndex].highlightCurrent = 0.88f;

            if (hoverShadowTransform != null)
                hoverShadowTransform.gameObject.SetActive(true);
            ApplyDragVisuals();
            FlushRackVisualPropsImmediate();
        }

        /// <summary>Phase 0 验收钩子：在 colIndex 立刻定格呈现满列金色扫光 + 3D 金丝带印章 + 漫天 3D 彩纸爆发！</summary>
        public void DebugTriggerColumnClearFx(int colIndex)
        {
            if (board == null || !built) return;
            int col = Mathf.Clamp(colIndex, 0, Mathf.Max(0, board.ColumnCount - 1));
            Vector3 center = ColumnCenterWorld(col);
            Vector3 sealPos = ColumnSealWorld(col);
            if (colRigs[col].solvedGlowGo != null)
                colRigs[col].solvedGlowGo.SetActive(true);
            fx3D?.TriggerInstantClearSnapshot(col, center, sealPos, colPitch, rackVisualH);
        }

        public void RenderNow()
        {
            if (!built || board == null) return;
            FlushRackVisualPropsImmediate();
            SyncOverlayBadges();
        }

        void FlushRackVisualPropsImmediate()
        {
            int cols = board != null ? board.ColumnCount : 0;
            for (int c = 0; c < cols; c++)
            {
                ColumnRig rig = colRigs[c];
                if (rig.rackRenderers == null) continue;
                for (int i = 0; i < rig.rackRenderers.Length; i++)
                {
                    var mr = rig.rackRenderers[i];
                    if (mr == null) continue;
                    mr.GetPropertyBlock(sharedMpb);
                    sharedMpb.SetFloat(PropHighlight, rig.highlightCurrent);
                    mr.SetPropertyBlock(sharedMpb);
                }
            }
        }

        // ============================================================ UI 浮标与临时挂钩对齐

        void SyncOverlayBadges()
        {
            if (board == null || !stageVisible) return;
            Camera cam = CameraDirector3D.Instance != null ? CameraDirector3D.Instance.Camera : Camera.main;
            if (cam == null) return;

            // 1. 将 GameHud 临时挂钩标签胶囊精准对齐到 3D 黄铜挂钩架底托正下方，并强制 y >= 356 彻底避让底部道具坞！
            if (hud != null && hud.hookSlot != null && tempHookAnchor != null)
            {
                Vector3 hookBaseWorld = tempHookAnchor.position;
                Vector2 hookAnchored = WorldToBottomCenterAnchored(cam, hookBaseWorld, hud.hookSlot.parent as RectTransform);
                float safeY = Mathf.Max(hookAnchored.y + 68f, 356f);
                hud.PositionHookLabelAtScreenPoint(new Vector2(hookAnchored.x, safeY));
            }

            if (overlayLayer == null) return;

            // 2. 防尘罩剩余解锁列数浮标
            int cols = board.ColumnCount;
            for (int c = 0; c < MaxCols; c++)
            {
                if (coverBadgeBgs[c] == null) continue;
                bool show = c < cols && board.IsCovered(c);
                coverBadgeBgs[c].gameObject.SetActive(show);
                if (!show) continue;
                int leftCover = board.CoverLeft(c);
                if (lastCoverLeft[c] != leftCover)
                {
                    lastCoverLeft[c] = leftCover;
                    coverBadges[c].text = "还差" + leftCover;
                }
                Vector3 tagWorld = boardWorldRoot.transform.TransformPoint(new Vector3(ColumnX(c), rackVisualH * 0.56f, -0.52f));
                coverBadgeBgs[c].rectTransform.anchoredPosition = WorldToOverlayLocal(cam, tagWorld);
            }

            // 3. 闹钟剩余步数浮标（动态复用池 + 数值脏标记，Update 0 GC！）
            int usedAlarms = 0;
            for (int c = 0; c < cols; c++)
            {
                int cnt = board.CountIn(c);
                for (int r = 0; r < cnt; r++)
                {
                    int left = board.AlarmLeft(c, r);
                    if (left < 0) continue;
                    EnsureAlarmBadgeCount(usedAlarms + 1);
                    Image bg = alarmBadgeBgs[usedAlarms];
                    Text txt = alarmBadgeTexts[usedAlarms];
                    bg.gameObject.SetActive(true);
                    if (lastAlarmLeft[usedAlarms] != left)
                    {
                        lastAlarmLeft[usedAlarms] = left;
                        bool urgent = left <= 3;
                        // 透明底直接将可可棕倒数数字印在 3D 复古闹钟象牙白表盘内，100% 透出薄荷金双铃闹钟主体！
                        bg.color = urgent ? new Color(0.94f, 0.22f, 0.29f, 0.90f) : new Color(1f, 1f, 1f, 0f);
                        txt.text = left.ToString();
                        txt.color = urgent ? Color.white : new Color32(0x4A, 0x26, 0x2C, 0xFF);
                    }
                    // 对齐至 3D 复古闹钟空白表盘正中心（底枢轴 y=-0.54 + 表盘中心偏移 +0.16）
                    Vector3 alarmWorld = SlotWorldPos(c, r) + new Vector3(0.28f * slotDressScale, -0.38f * slotDressScale, -0.38f);
                    bg.rectTransform.anchoredPosition = WorldToOverlayLocal(cam, alarmWorld);
                    usedAlarms++;
                }
            }
            for (int i = usedAlarms; i < alarmBadgeBgs.Count; i++)
                alarmBadgeBgs[i].gameObject.SetActive(false);

            // 4. L1 新手引导胶囊浮标
            if (guidePointer != null && guidePointer.gameObject.activeSelf && guideColumn >= 0 && guideColumn < cols)
            {
                Vector3 tipWorld = boardWorldRoot.transform.TransformPoint(new Vector3(ColumnX(guideColumn), rackVisualH + 0.34f, -0.35f));
                float bob = Application.isPlaying ? Mathf.Sin(idleClock * 4.5f) * 8f : 0f;
                guidePointer.anchoredPosition = WorldToOverlayLocal(cam, tipWorld) + new Vector2(0f, bob);
            }
        }

        void EnsureAlarmBadgeCount(int need)
        {
            while (alarmBadgeBgs.Count < need)
            {
                Image bg = UiKit.Slice(overlayLayer, "AlarmBadge_" + alarmBadgeBgs.Count, UiKit.Circle,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f),
                    new Color(1f, 1f, 1f, 0f));
                bg.raycastTarget = false;
                Text txt = UiKit.Label(bg.transform, "N", "5", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 1f), new Vector2(46f, 40f), 26, new Color32(0x4A, 0x26, 0x2C, 0xFF));
                txt.raycastTarget = false;
                var txtOutline = txt.gameObject.AddComponent<Outline>();
                txtOutline.effectColor = new Color(1f, 0.99f, 0.96f, 0.92f);
                txtOutline.effectDistance = new Vector2(1.5f, -1.5f);
                bg.gameObject.SetActive(false);
                alarmBadgeBgs.Add(bg);
                alarmBadgeTexts.Add(txt);
                lastAlarmLeft.Add(-99);
            }
        }

        Vector2 WorldToOverlayLocal(Camera cam, Vector3 worldPos)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            Rect r = overlayLayer.rect;
            float w = r.width > 10f ? r.width : ScreenFit.CanvasW;
            float h = r.height > 10f ? r.height : ScreenFit.CanvasH;
            return new Vector2((vp.x - 0.5f) * w, (vp.y - 0.5f) * h);
        }

        Vector2 WorldToBottomCenterAnchored(Camera cam, Vector3 worldPos, RectTransform host)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldPos);
            float w = host != null && host.rect.width > 10f ? host.rect.width : ScreenFit.CanvasW;
            float h = host != null && host.rect.height > 10f ? host.rect.height : ScreenFit.CanvasH;
            return new Vector2((vp.x - 0.5f) * w, vp.y * h);
        }

        Vector3 WorldToUiPoint(Vector3 worldPos)
        {
            Camera cam = CameraDirector3D.Instance != null ? CameraDirector3D.Instance.Camera : Camera.main;
            if (cam == null || overlayLayer == null) return worldPos;
            Vector2 lp = WorldToOverlayLocal(cam, worldPos);
            return overlayLayer.TransformPoint(lp);
        }

        // ============================================================ 零 GC 实时微动与弹性弹簧 Update

        void Update()
        {
            if (!built || !stageVisible || board == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            idleClock += dt;

            int cols = board.ColumnCount;
            for (int c = 0; c < cols; c++)
            {
                ColumnRig rig = colRigs[c];

                // 挂杆与顶排挂裙弹性下压回弹（视觉可感知的物理垂压手感）
                rig.rodDipCurrent = Mathf.Lerp(rig.rodDipCurrent, rig.rodDipTarget, dt * 16f);
                if (rig.rodTransform != null)
                    rig.rodTransform.localPosition = rig.rodRestLocalPos + new Vector3(0f, rig.rodDipCurrent, 0f);
                if (rig.rackVisual != null)
                    rig.rackVisual.localScale = new Vector3(1f, rackScaleY * (1f + rig.rodDipCurrent * 0.06f), 1f);

                // 列柜高亮平滑过渡
                float prevH = rig.highlightCurrent;
                rig.highlightCurrent = Mathf.Lerp(rig.highlightCurrent, rig.highlightTarget, dt * 14f);
                if (Mathf.Abs(rig.highlightCurrent - prevH) > 0.002f && rig.rackRenderers != null)
                {
                    for (int i = 0; i < rig.rackRenderers.Length; i++)
                    {
                        var mr = rig.rackRenderers[i];
                        if (mr == null) continue;
                        mr.GetPropertyBlock(sharedMpb);
                        sharedMpb.SetFloat(PropHighlight, rig.highlightCurrent);
                        mr.SetPropertyBlock(sharedMpb);
                    }
                }

                // 不可点击拒绝微抖
                if (rig.denyShakeRemain > 0f)
                {
                    rig.denyShakeRemain = Mathf.Max(0f, rig.denyShakeRemain - dt);
                    float u = rig.denyShakeRemain / 0.26f;
                    float sx = Mathf.Sin(u * Mathf.PI * 6f) * 0.09f * u;
                    rig.root.localPosition = new Vector3(ColumnX(c) + sx, 0f, 0f);
                }
                else
                {
                    rig.root.localPosition = new Vector3(ColumnX(c), 0f, 0f);
                }

                // 专属列泡泡浮动 + 迷你裙温柔自转
                if (rig.bubbleGroupGo != null && rig.bubbleGroupGo.activeSelf)
                {
                    float bob = Mathf.Sin(idleClock * 2.1f + c * 1.1f) * 0.06f;
                    rig.bubbleGroupGo.transform.localPosition = new Vector3(0f, rackVisualH + 0.44f + bob, -0.22f);
                    if (rig.bubbleMiniDressRoot != null)
                        rig.bubbleMiniDressRoot.localRotation = Quaternion.Euler(0f, idleClock * 42f + c * 40f, 0f);
                }

                // 金锁轻微垂摆
                if (rig.lockGroupGo != null && rig.lockGroupGo.activeSelf && rig.padlockTransform != null)
                {
                    rig.padlockTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(idleClock * 2.4f + c) * 4.5f);
                }

                // 列内挂裙挤压回弹 + 18ms 骨牌波浪 + 钥匙/闹钟动态表现
                int cnt = board.CountIn(c);
                for (int r = 0; r < cnt; r++)
                {
                    DressSlot3D slot = slotPool[c, r];
                    if (!slot.visible) continue;
                    UpdateSlotSpring(slot, dt, c, r, rig.rodDipCurrent);
                }
            }

            // 底部 3D 手持裙轻晃展示
            if (heldSlot3D != null && heldSlot3D.visible && !isDraggingHeld && !debugDragActive && !Busy)
            {
                float hoverY = Mathf.Sin(idleClock * 2.4f) * 0.045f * bottomPropScale;
                float swayYaw = Mathf.Sin(idleClock * 1.7f) * 14f;
                heldSlot3D.root.position = heldRestWorldPos + new Vector3(0f, hoverY, 0f);
                heldSlot3D.root.rotation = Quaternion.Euler(-6f, swayYaw, 0f);
                UpdateSlotSpring(heldSlot3D, dt, 0, 0);
            }

            if (hookSlot3D != null && hookSlot3D.visible)
            {
                hookSlot3D.root.rotation = Quaternion.Euler(0f, Mathf.Sin(idleClock * 1.8f + 1.2f) * 6f, 0f);
                UpdateSlotSpring(hookSlot3D, dt, 1, 0);
            }

            SyncOverlayBadges();
        }

        void UpdateSlotSpring(DressSlot3D slot, float dt, int c, int r, float rodDipOffset = 0f)
        {
            float sx = 1f;
            float sy = 1f;
            float yOff = rodDipOffset * (1f / (1f + r * 0.45f));

            // 面积守恒挤压拉伸（1.14x 宽 / 0.88x 高 -> 弹性回正）
            if (slot.squashTimer > 0f)
            {
                slot.squashTimer = Mathf.Max(0f, slot.squashTimer - dt);
                float u = 1f - slot.squashTimer / 0.22f;
                float wave = Mathf.Sin(u * Mathf.PI * 2.2f) * (1f - u);
                sx = 1f + 0.14f * wave;
                sy = 1f - 0.12f * wave;
            }

            // 18ms 骨牌级联下沉微弹
            if (slot.dominoDelay > 0f)
            {
                slot.dominoDelay = Mathf.Max(0f, slot.dominoDelay - dt);
            }
            else if (slot.dominoTimer > 0f)
            {
                slot.dominoTimer = Mathf.Max(0f, slot.dominoTimer - dt);
                float u = 1f - slot.dominoTimer / 0.18f;
                yOff = -Mathf.Sin(u * Mathf.PI) * 0.085f;
                sx *= 1f + Mathf.Sin(u * Mathf.PI) * 0.06f;
                sy *= 1f - Mathf.Sin(u * Mathf.PI) * 0.05f;
            }

            slot.visualPivot.localScale = new Vector3(sx, sy, sx);
            slot.visualPivot.localPosition = new Vector3(0f, yOff, 0f);

            // 限时闹钟 <=3 步急促摇晃报警
            if (slot.hasAlarm && slot.alarmTransform != null)
            {
                if (slot.isAlarmUrgent)
                {
                    float j = Mathf.Sin(idleClock * 28f + c * 3f + r) * 14f;
                    float s = 1f + 0.10f * Mathf.Abs(Mathf.Sin(idleClock * 10f));
                    slot.alarmTransform.localRotation = Quaternion.Euler(0f, 0f, j);
                    slot.alarmTransform.localScale = Vector3.one * (0.62f * s);
                }
                else
                {
                    slot.alarmTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(idleClock * 3f + r) * 3f);
                }
            }
        }

        // ============================================================ 工具方法与清理

        static MeshRenderer CreatePart(Transform parent, string name, PrimitiveType type,
            Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            DestroyCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return mr;
        }

        static void ApplyMatToAll(GameObject go, Material mat)
        {
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        static void NormalizeCoverScale(GameObject go, float targetW, float targetH)
        {
            var mfs = go.GetComponentsInChildren<MeshFilter>(true);
            if (mfs.Length == 0 || mfs[0].sharedMesh == null) return;
            Bounds b = mfs[0].sharedMesh.bounds;
            float sx = b.size.x > 0.01f ? targetW / b.size.x : 1f;
            float sy = b.size.y > 0.01f ? targetH / b.size.y : 1f;
            go.transform.localScale = new Vector3(sx, sy, Mathf.Min(sx, 1.2f));
        }

        static Texture2D MakeSoftDiscTexture(int size)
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
                    a = a * a * (3f - 2f * a);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c == null) return;
            if (Application.isPlaying) Destroy(c);
            else DestroyImmediate(c);
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
            if (boardWorldRoot != null)
            {
                if (Application.isPlaying) Destroy(boardWorldRoot);
                else DestroyImmediate(boardWorldRoot);
            }
            foreach (var kv in dressMatByTex)
                SafeDestroy(kv.Value);
            dressMatByTex.Clear();
            SafeDestroy(rackMat);
            SafeDestroy(goldMat);
            SafeDestroy(creamMat);
            SafeDestroy(alcoveBackMat);
            // 清理全部临时材质
            SafeDestroy(boardRoomMat);
            SafeDestroy(wallBgMat);
            SafeDestroy(wainscotMat);
            SafeDestroy(floorMat);
            SafeDestroy(parcelMat);
            SafeDestroy(lockMat);
            SafeDestroy(keyMat);
            SafeDestroy(alarmMat);
            SafeDestroy(plinthMat);
            SafeDestroy(tempHookMat);
            SafeDestroy(organzaMat);
            SafeDestroy(bubbleMat);
            SafeDestroy(ghostMat);
            SafeDestroy(proceduralFallbackDressMesh);
        }

        static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
