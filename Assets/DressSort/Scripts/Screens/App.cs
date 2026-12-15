using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public enum ScreenId
    {
        Home,
        Game,
        Reward,
        DressUp,
        Pack,
        Workshop,
    }

    /// <summary>
    /// 所有页面都是同一个 Canvas 下的面板，靠显示隐藏切换，没有场景加载，
    /// 这样在微信小游戏上不会有切页面的卡顿。
    /// </summary>
    public abstract class Panel : MonoBehaviour
    {
        protected App app;
        protected RectTransform root;

        public void Init(App owner, RectTransform frame)
        {
            app = owner;
            root = frame;
            Build();
        }

        protected abstract void Build();

        public virtual void OnShow() { }

        public virtual void OnHide() { }
    }

    public class App : MonoBehaviour
    {
        [SerializeField] GameDatabase database;

        public GameDatabase Database => database;
        public WardrobeService Wardrobe { get; private set; }

        /// <summary>刚通关的那一关，Reward 页要用。</summary>
        public LevelDef PendingLevel { get; set; }
        public int PendingStars { get; set; }

        public LevelDef CurrentLevel { get; set; }

        /// <summary>从首页 GM 指定进来的。不扣体力，通关不写进度。</summary>
        public bool GmPlay { get; private set; }

        /// <summary>刚通关那一关掉的材料，奖励页要显示。</summary>
        public int[] PendingMaterials { get; set; }

        /// <summary>这关的图纸是新到手的。已经有的图纸不再当新奖励展示。</summary>
        public bool PendingNewPrint { get; set; }

        /// <summary>刚拿到的图纸在哪个页签。工坊打开时跳过去。</summary>
        public ItemSlot PendingPrintSlot { get; set; }

        public bool OpenPrintTab { get; set; }

        /// <summary>回到首页时要提示的一句话，首页显示后清空。</summary>
        public string Notice { get; set; }

        /// <summary>体力不够回到首页时，弹出看广告恢复体力。</summary>
        public bool OfferEnergyAd { get; set; }

        readonly Dictionary<ScreenId, Panel> panels = new Dictionary<ScreenId, Panel>();
        readonly Dictionary<ScreenId, RectTransform> safeRoots = new Dictionary<ScreenId, RectTransform>();
        ScreenId current = ScreenId.Home;
        Canvas canvas;
        Camera activeCamera;
        CameraDirector3D cameraDirector;
        HeroStageSingleton heroStage;
        Image pageCover;
        CanvasGroup pageCoverGroup;
        RectTransform pageCoverSheen;
        RectTransform pageCoverEmblem;
        RectTransform pageCoverHanger;
        RectTransform pageCoverSparkA;
        RectTransform pageCoverSparkB;
        Coroutine pageTransition;
        int pageTransitionSeq;
        CanvasGroup gameInput;
        public bool RewardOverGame { get; private set; }
        bool firstShow = true;

        public Camera ActiveCamera => activeCamera != null ? activeCamera : Camera.main;
        public CameraDirector3D CameraDirector => cameraDirector;
        public HeroStageSingleton HeroStage => heroStage;

        bool booted;

        void Awake()
        {
            if (Application.isPlaying)
                Boot(null, null);
        }

        /// <summary>
        /// 建界面。传入相机时 Canvas 走 ScreenSpaceCamera，
        /// 这样编辑器脚本不进播放模式也能把界面渲到 RenderTexture 上截图验证。
        /// </summary>
        public void Boot(Camera captureCamera, GameDatabase overrideDatabase)
        {
            if (booted) return;
            if (overrideDatabase != null)
                database = overrideDatabase;

            if (database == null)
            {
                Debug.LogError("[一裙又一裙] 没有接上 GameDatabase，先跑菜单里的「重建资源与场景」");
                enabled = false;
                return;
            }

            booted = true;
            if (Application.isPlaying)
            {
                Sfx.Install();
                CdnPortraits.Warm();
                Analytics.Ensure();
                CloudSync.Imported += OnCloudImported;
                CloudSync.Startup(() => FinishBoot(captureCamera));
                return;
            }
            FinishBoot(captureCamera);
        }

        void FinishBoot(Camera captureCamera)
        {
            BindChrome(database);
            UiKit.Skin = database;
            Wardrobe = new WardrobeService(database);
            database.SelectBg(Wardrobe.EquippedBg);
            ClearBuiltUi();
            BuildCanvas(captureCamera);
            BuildPanels();
            BuildPageCover();

            // 纯新手首次进游戏直接进第 1 关交互引导，减少首屏冷流失；编辑器离线截图仍走首页
            if (Application.isPlaying && captureCamera == null && !Wardrobe.HasEnteredTutorial)
            {
                Wardrobe.MarkTutorialEntered();
                LevelDef first = LevelAt(1);
                if (first != null && Wardrobe.SpendEnergy())
                {
                    CurrentLevel = first;
                    Show(ScreenId.Game);
                }
                else
                {
                    Show(ScreenId.Home);
                }
            }
            else
            {
                Show(ScreenId.Home);
            }

            if (Application.isPlaying && !Application.isEditor)
                StartCoroutine(SettleGm());
#if UNITY_EDITOR
            if (Application.isPlaying && captureCamera == null)
                StartCoroutine(PlayBootSplash());
#endif
        }

        void OnCloudImported()
        {
            if (Wardrobe == null) return;
            Wardrobe.Reload();
            SetBackground(Wardrobe.EquippedBg);
            // 局内（主线关 / 领奖 / 活动专车）收到延迟云存档恢复时不得重进当前页，
            // 否则活动页会二次触发 TryBeginPack()，轻则白扣每日次数，重则当场被踢回首页。
            if (current != ScreenId.Game && current != ScreenId.Reward && current != ScreenId.Pack)
                Show(current);
        }

        public void SetDatabase(GameDatabase value) => database = value;

        /// <summary>
        /// 微信 SDK 可能比界面晚几帧才给得出 platform。
        /// 没读到之前按钮保持隐藏，读到开发者工具后再打开。
        /// </summary>
        IEnumerator SettleGm()
        {
            int frames = 0;
            while (!WxBridge.GmSettled && frames < 120)
            {
                frames++;
                yield return null;
            }
            RefreshGm();
        }

        void RefreshGm()
        {
            PanelOf<HomePanel>(ScreenId.Home)?.RefreshGm();
            PanelOf<WorkshopPanel>(ScreenId.Workshop)?.RefreshGm();
            PanelOf<GamePanel>(ScreenId.Game)?.RefreshGm();
        }

        static void BindChrome(GameDatabase db)
        {
            if (db == null) return;
#if UNITY_EDITOR
            const string ui = "Assets/DressSort/Art/Ui/";
            if (db.uiBtnTeal == null)
            {
                db.uiBtnTeal = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "btn_teal.png");
                db.uiBtnPink = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "btn_pink.png");
                db.uiBtnWhite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "btn_white.png");
                db.uiCard = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "card.png");
                db.uiCardOn = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "card_on.png");
                db.uiLane = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(ui + "lane.png");
            }

            if (db.uiBgs == null || db.uiBgs.Count == 0 || db.uiBg == null || db.uiBg.name == "bg")
            {
                db.uiBgs = new List<Sprite>
                {
                    LoadUiSprite(ui + "Bgs/bg_room"),
                    LoadUiSprite(ui + "Bgs/bg_boutique"),
                    LoadUiSprite(ui + "Bgs/bg_sky"),
                    LoadUiSprite(ui + "Bgs/bg_garden"),
                    LoadUiSprite(ui + "Bgs/bg_stage"),
                };
                db.uiBgIndex = 4;
                db.uiBg = db.uiBgs[4] != null ? db.uiBgs[4] : LoadUiSprite(ui + "bg");
            }

            if (db.pageLoading == null)
                db.pageLoading = LoadUiSprite("Assets/DressSort/Art/Loading/page_yellow");

            {
                const string dressup = ui + "DressUp/";
                db.dressupTray = LoadUiSprite(dressup + "tray");
                db.dressupBtnCream = LoadUiSprite(dressup + "btn_cream");
                db.dressupBtnPeach = LoadUiSprite(dressup + "btn_peach");
                db.dressupSave = LoadUiSprite(dressup + "btn_save");
                db.dressupCard = LoadUiSprite(dressup + "card");
                db.dressupCardOn = LoadUiSprite(dressup + "card_on");
                db.dressupCardLock = LoadUiSprite(dressup + "card_lock");
            }

            {
                const string home = "Assets/DressSort/Art/Ui/Home/";
                if (db.btnHomeStart == null)
                {
                    db.btnHomeStart = LoadUiSprite(home + "btn_home_start");
                    db.btnHomeDress = LoadUiSprite(home + "btn_home_dress");
                    db.iconHomeCircle = LoadUiSprite(home + "icon_home_circle");
                    db.iconHomeRank = LoadUiSprite(home + "icon_home_rank");
                    db.iconHomeCheckin = LoadUiSprite(home + "icon_home_checkin");
                    db.iconHomeWorkshop = LoadUiSprite(home + "icon_home_workshop");
                    db.iconHomeQuest = LoadUiSprite(home + "icon_home_quest");
                    db.iconHomeEvent = LoadUiSprite(home + "icon_home_event");
                }
                if (db.iconHomeEnergy == null)
                    db.iconHomeEnergy = LoadUiSprite(home + "icon_home_energy");
                if (db.labelHomeCircle == null)
                {
                    db.labelHomeCircle = LoadUiSprite(home + "label_home_circle");
                    db.labelHomeRank = LoadUiSprite(home + "label_home_rank");
                    db.labelHomeCheckin = LoadUiSprite(home + "label_home_checkin");
                    db.labelHomeWorkshop = LoadUiSprite(home + "label_home_workshop");
                    db.labelHomeQuest = LoadUiSprite(home + "label_home_quest");
                    db.labelHomeEvent = LoadUiSprite(home + "label_home_event");
                }
                if (db.homeRedDot == null)
                    db.homeRedDot = LoadUiSprite(home + "red_dot");
            }

            if (db.socialBoardStar == null || db.socialClose == null || db.socialBoardStage == null)
            {
                const string social = ui + "Social/";
                if (db.socialBoardStar == null) db.socialBoardStar = LoadUiSprite(social + "board_rank");
                if (db.socialBoardStage == null) db.socialBoardStage = LoadUiSprite(social + "board_stage");
                if (db.socialBoardBlue == null) db.socialBoardBlue = LoadUiSprite(social + "board_club");
                if (db.socialRibbonPink == null) db.socialRibbonPink = LoadUiSprite(social + "ribbon_rank");
                if (db.socialRibbonRose == null) db.socialRibbonRose = LoadUiSprite(social + "ribbon_checkin");
                if (db.socialClose == null) db.socialClose = LoadUiSprite(social + "social_close");
                if (db.socialRowMine == null) db.socialRowMine = LoadUiSprite(social + "rank_row_mine");
                UnityEditor.EditorUtility.SetDirty(db);
            }

            if (db.btnGameUndo == null || db.btnGameGear == null)
            {
                db.btnGameUndo = LoadUiSprite(ui + "Game/btn_undo");
                db.btnGameShuffle = LoadUiSprite(ui + "Game/btn_shuffle");
                db.btnGameBack = LoadUiSprite(ui + "Game/btn_back");
                db.btnGameSteps = LoadUiSprite(ui + "DressUp/tab_track");
                db.btnGameGear = LoadUiSprite(ui + "Game/btn_gear");
            }
            if (db.btnGameSwap == null)
            {
                db.btnGameSwap = LoadUiSprite(ui + "Game/btn_swap");
                db.gameBadge = LoadUiSprite(ui + "Game/badge");
                db.gameRod = LoadUiSprite(ui + "Game/rod");
                db.gamePauseBoard = LoadUiSprite(ui + "Game/pause_board");
            }
            if (db.gameParcel == null)
            {
                db.gameParcel = LoadUiSprite(ui + "Game/parcel");
                db.gameDustCover = LoadUiSprite(ui + "Game/dust_cover");
                db.gameCoverTag = LoadUiSprite(ui + "Game/cover_tag");
            }
            if (db.gameLock == null)
            {
                db.gameLock = LoadUiSprite(ui + "Game/lock");
                db.gameKey = LoadUiSprite(ui + "Game/key");
                db.gameBubble = LoadUiSprite(ui + "Game/bubble");
            }
            if (db.gameAlarm == null)
                db.gameAlarm = LoadUiSprite(ui + "Game/alarm");
            if (db.gameGuidePointer == null)
                db.gameGuidePointer = LoadUiSprite(ui + "Game/guide_pointer");
            if (db.boardPuff == null || db.boardBurst == null)
            {
                db.boardPuff = LoadUiSprite(ui + "Game/fx_puff");
                db.boardBurst = LoadUiSprite(ui + "Game/fx_burst");
            }
            if (db.mysteryItem == null)
                db.mysteryItem = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDef>(
                    "Assets/DressSort/Data/Items/mystery.asset");
            if (db.packBtn == null || db.packCheck == null)
            {
                db.packBtn = LoadUiSprite(ui + "Pack/btn_pack");
                db.packRefill = LoadUiSprite(ui + "Pack/btn_refill");
                db.packLock = LoadUiSprite(ui + "Pack/lock");
                db.packAd = LoadUiSprite(ui + "Pack/ad");
                db.packCheck = LoadUiSprite(ui + "Pack/check");
            }
            if (db.boardBgs == null || db.boardBgs.Count < GameDatabase.BoardThemes.Length
                || db.boardRods == null || db.boardRods.Count < GameDatabase.BoardThemes.Length)
            {
                db.boardBgs = new List<Sprite>();
                db.boardHangers = new List<Sprite>();
                db.boardRods = new List<Sprite>();
                foreach (string theme in GameDatabase.BoardThemes)
                {
                    bool shop = theme == "shop";
                    db.boardBgs.Add(LoadUiSprite(ui + "Bgs/" + (shop ? "bg_shop" : "board_" + theme)));
                    db.boardHangers.Add(LoadUiSprite(ui + "Game/hanger_" + (shop ? "closet" : theme)));
                    db.boardRods.Add(LoadUiSprite(ui + "Game/" + (shop ? "rod" : "rod_" + theme)));
                }
                db.boardBgBand = 20;
                if (db.iconHanger == null)
                    db.iconHanger = LoadUiSprite(ui + "Game/hanger_closet");
            }

            if (db.craftMats == null || db.craftMats.Count < CraftCatalog.MatCount || db.craftMats[0] == null)
            {
                db.craftMats = new List<Sprite>();
                foreach (string key in CraftCatalog.MatKeys)
                    db.craftMats.Add(LoadUiSprite(ui + "Workshop/mat_" + key));
                db.craftCard = LoadUiSprite(ui + "Workshop/card");
                db.craftBg = LoadUiSprite(ui + "Workshop/bg_workshop");
            }
            if (db.rewardGiftClosed == null || db.craftBtnMint == null)
                BindRewardArt(db, ui);
            if (db.adBtn == null)
            {
                db.adBtn = LoadUiSprite(ui + "Social/btn_green");
                if (db.adBtn != null)
                    UnityEditor.EditorUtility.SetDirty(db);
            }

            if (db.uiBtnTeal != null || db.uiBg != null)
                UnityEditor.EditorUtility.SetDirty(db);
#endif
        }

#if UNITY_EDITOR
        public static readonly string[] RewardConfettiNames =
        {
            "fx_strip_gold", "fx_strip_red", "fx_strip_mint", "fx_curl_gold", "fx_curl_pink",
            "fx_curl_blue", "fx_dot", "fx_star", "fx_heart", "fx_square",
        };

        public static void BindRewardArt(GameDatabase db, string ui = "Assets/DressSort/Art/Ui/")
        {
            string reward = ui + "Reward/";
            db.craftBtnMint = LoadUiSprite(ui + "Workshop/btn_mint");
            db.adBtn = LoadUiSprite(ui + "Social/btn_green");
            db.rewardBg = LoadUiSprite(reward + "bg_reward");
            db.rewardGiftClosed = LoadUiSprite(reward + "gift_closed");
            db.rewardGiftBase = LoadUiSprite(reward + "gift_base");
            db.rewardGiftLid = LoadUiSprite(reward + "gift_lid");
            db.rewardRays = LoadUiSprite(reward + "rays");
            db.rewardBtn = LoadUiSprite(reward + "btn_gold");
            db.rewardRibbon = LoadUiSprite(reward + "ribbon");
            db.rewardPlate = LoadUiSprite(reward + "plate");
            db.rewardPopper = LoadUiSprite(reward + "fx_popper");
            db.rewardSparkle = LoadUiSprite(reward + "fx_sparkle");
            db.rewardConfetti = new List<Sprite>();
            foreach (string name in RewardConfettiNames)
                db.rewardConfetti.Add(LoadUiSprite(reward + name));
            UnityEditor.EditorUtility.SetDirty(db);
        }

        static Sprite LoadUiSprite(string pathNoExt)
        {
            var sprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(pathNoExt + ".jpg");
            return sprite != null
                ? sprite
                : UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(pathNoExt + ".png");
        }
#endif

        void ClearBuiltUi()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (Application.isPlaying)
                    Destroy(child.gameObject);
                else
                    DestroyImmediate(child.gameObject);
            }
            if (canvas != null)
                canvas = null;
            panels.Clear();
            safeRoots.Clear();
        }

        void BuildCanvas(Camera captureCamera)
        {
            var go = new GameObject("UI", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);

            activeCamera = captureCamera != null ? captureCamera : Camera.main;
            cameraDirector = CameraDirector3D.Attach(activeCamera);
            activeCamera = cameraDirector != null ? cameraDirector.Camera : activeCamera;
            heroStage = HeroStageSingleton.Ensure(transform);

            canvas = go.GetComponent<Canvas>();
            if (captureCamera != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = captureCamera;
                // planeDistance 紧贴近裁剪面（0.6m），保证 3D 精品屋与 3D 棋盘（均 > 2m）稳稳在 UI 之下，0 穿插裁切！
                canvas.planeDistance = 0.6f;
            }
            else
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }

            ScreenFit.Apply(activeCamera, canvas);

            var es = FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem",
                    typeof(UnityEngine.EventSystems.EventSystem),
                    typeof(UnityEngine.EventSystems.StandaloneInputModule));
                es = esGo.GetComponent<UnityEngine.EventSystems.EventSystem>();
            }
            // 按屏宽 3.2% 自适应 pixelDragThreshold，防止 3x Retina 真机轻点误判为拖拽
            es.pixelDragThreshold = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.032f), 12, 48);
            WxBridge.OverrideTouch(es.gameObject);
            if (WxBridge.IsMiniGame)
                WxBridge.ShowShareMenu();
        }

        void LateUpdate()
        {
            if (!booted || canvas == null) return;
            ScreenFit.Apply(ActiveCamera, canvas);
            foreach (var pair in safeRoots)
                ScreenFit.ApplySafeArea(pair.Value);
        }

        /// <summary>同步 3D 相机、精品屋/人偶、3D 棋盘与 UI 安全区，供编辑器双分辨率截图一键冲刷帧状态。</summary>
        public void FlushRender3D()
        {
            if (canvas == null) return;
            ScreenFit.Apply(ActiveCamera, canvas);
            foreach (var pair in safeRoots)
                ScreenFit.ApplySafeArea(pair.Value);
            Canvas.ForceUpdateCanvases();
            cameraDirector?.ApplyNow();
            heroStage?.RenderNow();
            Board3DStage.Active?.RenderNow();
            BoardView.Active?.RenderNow();
            Canvas.ForceUpdateCanvases();
        }

        // Home / DressUp / Game 全部直通 3D 阳光精品屋舞台（Game 顶部 23% 实时露出 3D 主角+小猫互动舞台！）
        static bool Is3DScreen(ScreenId id) =>
            id == ScreenId.Home || id == ScreenId.DressUp || id == ScreenId.Game;

        void BuildPanels()
        {
            Add<HomePanel>(ScreenId.Home);
            Add<GamePanel>(ScreenId.Game);
            gameInput = panels[ScreenId.Game].gameObject.AddComponent<CanvasGroup>();
            Add<RewardPanel>(ScreenId.Reward);
            Add<DressUpPanel>(ScreenId.DressUp);
            Add<PackPanel>(ScreenId.Pack);
            Add<WorkshopPanel>(ScreenId.Workshop);
        }

        void Add<T>(ScreenId id) where T : Panel
        {
            RectTransform frame = UiKit.Stretch(canvas.transform, id.ToString());

            // 3D 页面（Home / DressUp / Game）不铺不透明 2D Backdrop，让真 3D 精品屋与 3D 衣柜直通透显！
            if (!Is3DScreen(id))
                UiKit.Backdrop(frame, database.ActiveBg);

            RectTransform safe = UiKit.Stretch(frame, "Safe");
            ScreenFit.ApplySafeArea(safe);
            safeRoots[id] = safe;

            var panel = frame.gameObject.AddComponent<T>();
            panel.Init(this, safe);
            frame.gameObject.SetActive(false);
            panels[id] = panel;
        }

#if UNITY_EDITOR
        IEnumerator PlayBootSplash()
        {
            string path = System.IO.Path.GetFullPath("Assets/DressSort/Art/Loading/loading.mp4");
            if (!System.IO.File.Exists(path) || canvas == null)
                yield break;

            RectTransform frame = UiKit.Stretch(canvas.transform, "BootSplash");
            frame.SetAsLastSibling();
            var raw = frame.gameObject.AddComponent<RawImage>();
            raw.color = Color.white;
            raw.raycastTarget = true;

            var player = frame.gameObject.AddComponent<UnityEngine.Video.VideoPlayer>();
            player.playOnAwake = false;
            player.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
            player.audioOutputMode = UnityEngine.Video.VideoAudioOutputMode.None;
            player.isLooping = false;
            player.url = "file://" + path;
            var rt = new RenderTexture(720, 1280, 0);
            player.targetTexture = rt;
            raw.texture = rt;
            player.Prepare();
            float wait = 0f;
            while (!player.isPrepared && wait < 2f)
            {
                wait += Time.unscaledDeltaTime;
                yield return null;
            }

            if (player.isPrepared)
            {
                player.Play();
                while (player.isPlaying)
                    yield return null;
            }

            player.Stop();
            if (rt != null)
                rt.Release();
            if (Application.isPlaying)
                Destroy(frame.gameObject);
            else
                DestroyImmediate(frame.gameObject);
        }
#endif

        static Sprite BuildSunlitVeilSprite()
        {
            const int w = 96, h = 192;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color[w * h];
            Color centerCol = new Color32(0xFF, 0xFC, 0xF5, 0xFF); // 暖阳奶白高光芯
            Color midCol = new Color32(0xFB, 0xEF, 0xDF, 0xFF);    // 柔暖香槟奶油
            Color edgeCol = new Color32(0xF3, 0xDD, 0xCE, 0xFF);   // 轻柔桃杏暖晕
            for (int y = 0; y < h; y++)
            {
                float ny = (y + 0.5f) / h;
                for (int x = 0; x < w; x++)
                {
                    float nx = (x + 0.5f) / w;
                    // 左上略偏暖阳主光源（统一全游左上 35° 光照方向）
                    float dx = (nx - 0.42f) * 1.15f;
                    float dy = (ny - 0.62f) * 0.95f;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) * 1.12f);
                    Color c = r < 0.52f
                        ? Color.Lerp(centerCol, midCol, Mathf.SmoothStep(0f, 1f, r / 0.52f))
                        : Color.Lerp(midCol, edgeCol, Mathf.SmoothStep(0f, 1f, (r - 0.52f) / 0.48f));
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
        }

        void BuildPageCover()
        {
            RectTransform frame = UiKit.Stretch(canvas.transform, "PageLoading");
            pageCover = frame.gameObject.AddComponent<Image>();
            pageCover.sprite = BuildSunlitVeilSprite();
            pageCover.type = Image.Type.Simple;
            pageCover.preserveAspect = false;
            pageCover.color = Color.white;
            pageCover.raycastTarget = true;

            pageCoverGroup = frame.gameObject.AddComponent<CanvasGroup>();
            pageCoverGroup.alpha = 0f;
            pageCoverGroup.blocksRaycasts = true;
            pageCoverGroup.interactable = false;

            // 1. 柔滑暖阳丝缎扫光带（随转场轻柔滑过，营造更衣室日光纱帘质感）
            Image sheen = UiKit.Icon(frame, "SunlitSheen", BoardFx.Glow, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1720f, 680f));
            sheen.preserveAspect = false;
            sheen.raycastTarget = false;
            sheen.color = new Color(1f, 0.985f, 0.93f, 0.44f);
            sheen.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -24f);
            pageCoverSheen = sheen.rectTransform;

            // 2. 中心精品屋圆章 + 3D 鎏金小衣架轻摆（100% 契合《一裙又一裙》暖阳更衣室主题）
            pageCoverEmblem = UiKit.Rect(frame, "BoutiqueEmblem", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(360f, 360f));

            Image aura = UiKit.Icon(pageCoverEmblem, "Aura", BoardFx.Glow, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(390f, 390f));
            aura.raycastTarget = false;
            aura.color = new Color(1f, 0.87f, 0.64f, 0.42f);

            Image shadow = UiKit.Icon(pageCoverEmblem, "DiscShadow", UiKit.Circle, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -12f), new Vector2(216f, 216f));
            shadow.raycastTarget = false;
            shadow.color = new Color(0.66f, 0.48f, 0.37f, 0.16f);

            Image disc = UiKit.Icon(pageCoverEmblem, "Disc", UiKit.Circle, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(210f, 210f));
            disc.raycastTarget = false;
            disc.color = new Color32(0xFF, 0xFC, 0xF6, 0xFF);

            Image rim = UiKit.Icon(pageCoverEmblem, "Rim", BoardFx.Ring, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(194f, 194f));
            rim.raycastTarget = false;
            rim.color = new Color32(0xEC, 0xCA, 0x90, 0xB4);

            Sprite hangerSp = Ui3DKits.GetSprite("atelier_hanger", false)
                ?? Ui3DKits.GetSprite("lobby_star", false)
                ?? database.pageLoading;
            Image hanger = UiKit.Icon(pageCoverEmblem, "Hanger", hangerSp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(142f, 102f));
            hanger.preserveAspect = true;
            hanger.raycastTarget = false;
            pageCoverHanger = hanger.rectTransform;

            Sprite sparkSp = Ui3DKits.GetSprite("stage_spark", false) ?? BoardFx.Glow;
            Image sparkA = UiKit.Icon(pageCoverEmblem, "SparkA", sparkSp, new Vector2(0.5f, 0.5f),
                new Vector2(86f, 70f), new Vector2(44f, 44f));
            sparkA.raycastTarget = false;
            sparkA.color = new Color32(0xFF, 0xD2, 0x6E, 0xE6);
            pageCoverSparkA = sparkA.rectTransform;

            Image sparkB = UiKit.Icon(pageCoverEmblem, "SparkB", sparkSp, new Vector2(0.5f, 0.5f),
                new Vector2(-88f, -58f), new Vector2(30f, 30f));
            sparkB.raycastTarget = false;
            sparkB.color = new Color32(0xFF, 0xBD, 0x8E, 0xDC);
            pageCoverSparkB = sparkB.rectTransform;

            frame.SetAsLastSibling();
            frame.gameObject.SetActive(false);
        }

        public void DebugShowPageCover(float progress)
        {
            if (pageCover == null || pageCoverGroup == null) return;
            bool show = progress > 0.001f && progress < 0.999f;
            pageCover.gameObject.SetActive(show);
            if (!show) return;
            pageCover.transform.SetAsLastSibling();
            bool covering = progress <= 0.5f;
            float u = covering ? progress * 2f : (progress - 0.5f) * 2f;
            ApplySunlitVeil(covering, u);
        }

        void ApplySunlitVeil(bool covering, float u)
        {
            if (pageCoverGroup == null) return;
            u = Mathf.Clamp01(u);
            float alpha = covering ? Ease.OutCubic(u) : (1f - Mathf.SmoothStep(0f, 1f, u));
            pageCoverGroup.alpha = alpha;

            // 全局 0..1 连续丝缎滑光与小衣架柔和轻摆
            float phase = covering ? u * 0.5f : 0.5f + u * 0.5f;
            if (pageCoverSheen != null)
            {
                float sp = Mathf.SmoothStep(0f, 1f, phase);
                float sx = Mathf.Lerp(-380f, 380f, sp);
                float sy = Mathf.Lerp(170f, -170f, sp);
                pageCoverSheen.anchoredPosition = new Vector2(sx, sy);
            }
            if (pageCoverEmblem != null)
            {
                float scale = covering
                    ? Mathf.Lerp(0.86f, 1.0f, Ease.OutBack(u, 1.15f))
                    : Mathf.Lerp(1.0f, 1.07f, Ease.OutQuad(u));
                float y = covering
                    ? Mathf.Lerp(-24f, 0f, Ease.OutCubic(u))
                    : Mathf.Lerp(0f, 20f, Ease.OutQuad(u));
                pageCoverEmblem.localScale = Vector3.one * scale;
                pageCoverEmblem.anchoredPosition = new Vector2(0f, y);
            }
            if (pageCoverHanger != null)
            {
                float tilt = Mathf.Sin(phase * Mathf.PI * 2f) * 6.5f;
                pageCoverHanger.localRotation = Quaternion.Euler(0f, 0f, tilt);
            }
            if (pageCoverSparkA != null)
            {
                float pulseA = 0.72f + 0.34f * Mathf.Sin(phase * Mathf.PI);
                pageCoverSparkA.localScale = Vector3.one * pulseA;
                pageCoverSparkA.localRotation = Quaternion.Euler(0f, 0f, phase * 38f);
            }
            if (pageCoverSparkB != null)
            {
                float pulseB = 0.65f + 0.38f * Mathf.Sin((phase + 0.25f) * Mathf.PI);
                pageCoverSparkB.localScale = Vector3.one * pulseB;
                pageCoverSparkB.localRotation = Quaternion.Euler(0f, 0f, -phase * 32f);
            }
        }

        public bool PageCovered => pageCover != null && pageCover.gameObject.activeInHierarchy;

        public void ShowFitting(ItemDef item)
        {
            Wardrobe.Equip(item);
            PanelOf<DressUpPanel>(ScreenId.DressUp).PendingFitting = item;
            Show(ScreenId.DressUp);
        }

        void DismissReward()
        {
            if (!RewardOverGame) return;
            var reward = panels[ScreenId.Reward];
            reward.OnHide();
            reward.gameObject.SetActive(false);
            RewardOverGame = false;
            gameInput.interactable = gameInput.blocksRaycasts = true;
        }

        public void Show(ScreenId id)
        {
            // 通关时保留棋盘、相机和音乐。只有离开关卡才走整页切换。
            if (current == ScreenId.Game && id == ScreenId.Reward)
            {
                if (RewardOverGame) return;
                RewardOverGame = true;
                gameInput.interactable = gameInput.blocksRaycasts = false;
                var reward = panels[id];
                reward.gameObject.SetActive(true);
                reward.OnShow();
                return;
            }
            if (RewardOverGame && id == ScreenId.Game)
            {
                DismissReward();
                panels[ScreenId.Game].OnShow();
                return;
            }

            // 首页 ↔ 换装间共享同一座 3D 精品屋平滑推镜（0.35s Cubic Ease-Out），绝不闪黄幕/黑屏！
            bool smoothBoutiqueSwap = (current == ScreenId.Home && id == ScreenId.DressUp)
                || (current == ScreenId.DressUp && id == ScreenId.Home);

            if (pageTransition != null)
            {
                StopCoroutine(pageTransition);
                pageTransition = null;
                pageCover.gameObject.SetActive(false);
            }
            pageTransitionSeq++;
            if (firstShow || smoothBoutiqueSwap || pageCover == null || !Application.isPlaying)
            {
                firstShow = false;
                ApplyShow(id);
                return;
            }

            pageTransition = StartCoroutine(ShowCovered(id, pageTransitionSeq));
        }

        IEnumerator ShowCovered(ScreenId id, int seq)
        {
            pageCover.gameObject.SetActive(true);
            pageCover.transform.SetAsLastSibling();
            const float coverDur = 0.18f;
            for (float t = 0f; t < coverDur; t += Time.unscaledDeltaTime)
            {
                if (seq != pageTransitionSeq) yield break;
                ApplySunlitVeil(true, t / coverDur);
                yield return null;
            }
            if (seq != pageTransitionSeq) yield break;
            ApplySunlitVeil(true, 1f);
            ApplyShow(id);
            yield return null;
            if (seq != pageTransitionSeq) yield break;
            const float revealDur = 0.22f;
            for (float t = 0f; t < revealDur; t += Time.unscaledDeltaTime)
            {
                if (seq != pageTransitionSeq) yield break;
                ApplySunlitVeil(false, t / revealDur);
                yield return null;
            }
            if (seq != pageTransitionSeq) yield break;
            ApplySunlitVeil(false, 1f);
            pageCover.gameObject.SetActive(false);
            pageTransition = null;
        }

        void ApplyShow(ScreenId id)
        {
            DismissReward();
            // 领奖页还算这一局。GM 开盒预览时不能在这里把标记清掉，否则收下就变正常关。
            if (id != ScreenId.Game && id != ScreenId.Reward)
                GmPlay = false;
            if (panels.TryGetValue(current, out Panel previous) && previous != null)
            {
                previous.OnHide();
                previous.gameObject.SetActive(false);
            }

            current = id;
            bool instantCam = !Application.isPlaying;
            cameraDirector?.SetTarget(id, instantCam);
            heroStage?.SetScreen(id, instantCam);
            if (Wardrobe != null)
                heroStage?.SetRoomSkin(Wardrobe.EquippedBg);

            BgmId bgm = BgmId.Lobby;
            if (id == ScreenId.Game)
                bgm = BgmId.Play;
            else if (id == ScreenId.Pack)
                bgm = BgmId.Event;
            else if (id == ScreenId.Reward)
                bgm = BgmId.None;
            Sfx.SetBgm(bgm);
            if (panels.TryGetValue(id, out Panel next) && next != null)
            {
                next.gameObject.SetActive(true);
                next.OnShow();
            }
            if (!Application.isPlaying)
                FlushRender3D();
        }

        /// <summary>材料结算点「下一关」。体力不够或全部通关就回首页。</summary>
        public void ContinueAfterClear()
        {
            LevelDef next = NextLevel;
            if (next == null)
            {
                Notice = "全部 " + LevelCount + " 关都通关啦";
                Show(ScreenId.Home);
                return;
            }
            if (!Wardrobe.SpendEnergy())
            {
                Notice = "体力不够了";
                OfferEnergyAd = true;
                Show(ScreenId.Home);
                return;
            }
            CurrentLevel = next;
            Show(ScreenId.Game);
        }

        public bool StartLevel(LevelDef level)
        {
            if (level == null) return false;
            GmPlay = false;
            if (!Wardrobe.SpendEnergy())
                return false;
            CurrentLevel = level;
            Show(ScreenId.Game);
            return true;
        }

        /// <summary>指定关卡直接开玩。不扣体力，通关也不推进存档。真机上直接拒绝。</summary>
        public void StartGm(LevelDef level)
        {
            if (!WxBridge.AllowGm || level == null) return;
            GmPlay = true;
            CurrentLevel = level;
            Show(ScreenId.Game);
        }

        public T PanelOf<T>(ScreenId id) where T : Panel =>
            panels.TryGetValue(id, out Panel panel) ? panel as T : null;

        public LevelDef LevelAt(int index) => LevelCatalog.Get(database, index, Wardrobe);

        public int LevelCount => LevelCatalog.Count;

        /// <summary>每关只玩一次，永远接着打下一关。全部通关返回 null。</summary>
        public LevelDef NextLevel => LevelAt(Wardrobe.LevelsCleared + 1);

        /// <summary>切换全页背景（同时驱动 3D 精品屋舞台主题配色）。</summary>
        public void SetBackground(int index)
        {
            database.SelectBg(index);
            heroStage?.SetRoomSkin(index);
            Sprite bg = database.ActiveBg;
            foreach (var pair in panels)
            {
                Transform backdrop = pair.Value.transform.Find("Backdrop");
                if (backdrop == null) continue;
                var image = backdrop.GetComponent<Image>();
                if (image != null)
                    image.sprite = bg;
            }
        }
    }
}
