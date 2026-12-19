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
        Studio,
        Ribbon,
    }

    /// <summary>
    /// 所有页面都是同一个 Canvas 下的面板，靠显示隐藏切换，没有场景加载，
    /// 这样在微信小游戏上不会有切页面的卡顿。
    /// </summary>
    public abstract class Panel : MonoBehaviour
    {
        protected App app;
        protected RectTransform root;
        protected FirstOutfitGuide guide;

        protected void HideGuide()
        {
            if (guide != null) guide.Close();
            guide = null;
        }

        protected void GuideAction(RectTransform target, string title, string detail,
            ScrollRect scroll = null, RectTransform pause = null, int move = 0, int total = 0)
        {
            if (target == null) { HideGuide(); return; }
            if (guide == null) guide = FirstOutfitGuide.Create((RectTransform)transform, () =>
            {
                app.Wardrobe.SkipFirstOutfit();
                HideGuide();
            }, scroll, pause);
            guide.Point(target, title, detail, move, total);
        }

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

        public LevelDef CurrentLevel { get; set; }

        /// <summary>从首页 GM 指定进来的。不扣体力，通关不写进度。</summary>
        public bool GmPlay { get; private set; }

        /// <summary>刚通关那一关掉的材料，奖励页要显示。</summary>
        public int[] PendingMaterials { get; set; }

        /// <summary>刚通关时实际入账的纽扣。仅供本次结算展示。</summary>
        public int PendingButtons { get; set; }

        /// <summary>这关的图纸是新到手的。已经有的图纸不再当新奖励展示。</summary>
        public bool PendingNewPrint { get; set; }

        /// <summary>刚拿到的图纸在哪个页签。工坊打开时跳过去。</summary>
        public ItemSlot PendingPrintSlot { get; set; }
        public ItemDef PendingPrint { get; set; }

        public bool OpenPrintTab { get; set; }

        /// <summary>回到首页时要提示的一句话，首页显示后清空。</summary>
        public string Notice { get; set; }

        /// <summary>体力不够回到首页时，弹出看广告恢复体力。</summary>
        public bool OfferEnergyAd { get; set; }
        public bool ShowPackLimitOnReturn { get; set; }

        readonly Dictionary<ScreenId, Panel> panels = new Dictionary<ScreenId, Panel>();
        readonly Dictionary<ScreenId, RectTransform> safeRoots = new Dictionary<ScreenId, RectTransform>();
        ScreenId current = ScreenId.Home;
        Canvas canvas;
        Camera activeCamera;
        CameraDirector3D cameraDirector;
        HeroStageSingleton heroStage;
        Image pageCover;
        RectTransform cloudKitten, cloudSparkA, cloudSparkB;
        CanvasGroup cloudGroup;
        Material skyMaterial;
        static readonly int CloudRevealId = Shader.PropertyToID("_Reveal");
        Coroutine pageTransition;
        int pageTransitionSeq;
        CanvasGroup gameInput;
        public bool RewardOverGame { get; private set; }
        bool firstShow = true;

        public Camera ActiveCamera => activeCamera != null ? activeCamera : Camera.main;
        public CameraDirector3D CameraDirector => cameraDirector;
        public HeroStageSingleton HeroStage => heroStage;

        bool booted;
        LoadingScreenView launch;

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
                launch = LoadingScreenView.Open(captureCamera);
                Sfx.Install();
                Analytics.Ensure();
                CloudSync.Imported += OnCloudImported;
                float waiting = Time.realtimeSinceStartup;
                CloudSync.Startup(() =>
                {
                    if (this == null) return;
                    float building = Time.realtimeSinceStartup;
                    FinishBoot(captureCamera);
                    Debug.Log($"[LaunchScene] {current} save={(building - waiting) * 1000:F0}ms build={(Time.realtimeSinceStartup - building) * 1000:F0}ms");
                });
                return;
            }
            FinishBoot(captureCamera);
        }

        void FinishBoot(Camera captureCamera)
        {
            if (Application.isPlaying)
            {
                GmAccess.Changed += RefreshGm;
                CloudSync.WipedRemotely += OnRemoteWipe;
            }
            BindChrome(database);
            UiKit.Skin = database;
            ClearBuiltUi();
            BuildCanvas(captureCamera);
            if (Application.isPlaying && captureCamera == null)
            {
                ResolveEdition();
                if (launch != null) launch.SceneReady();
                return;
            }
            EnterWardrobe(false);
        }

        void ResolveEdition()
        {
            bool reconnect = CloudSync.NeedsReconnect;
            if (!reconnect && !WardrobeService.IsLegacy2D(WardrobeService.RawLocal))
            {
                EnterWardrobe(true);
                return;
            }

            // Don't construct a wardrobe or a home panel until the player consents.
            // Both normally write starter rewards, daily state and recovered energy.
            PopupView.Open<EditionWelcomePopup>("EditionWelcome", (RectTransform)canvas.transform, this, () =>
            {
                if (reconnect) ResolveEdition();
                else
                {
                    EnterWardrobe(true);
                    CloudSync.FlushNow("3d-welcome");
                }
            });
        }

        void EnterWardrobe(bool live)
        {
            Wardrobe = new WardrobeService(database);
            // In play mode create just the destination. Offline capture tools also
            // inspect inactive panels before Show, so keep their eager setup.
            if (!Application.isPlaying)
                foreach (ScreenId id in System.Enum.GetValues(typeof(ScreenId))) EnsurePanel(id);
            BuildPageCover();

            // 纯新手首次进游戏直接进第 1 关交互引导，减少首屏冷流失；编辑器离线截图仍走首页
            var step = live ? Wardrobe.FirstOutfit : FirstOutfitStep.None;
            if (live && !Wardrobe.HasEnteredTutorial)
            {
                Wardrobe.MarkTutorialEntered();
                LevelDef first = LevelAt(1);
                if (!StartLevel(first)) Show(ScreenId.Home);
            }
            else if (step == FirstOutfitStep.Make) OpenFirstWorkshop();
            else if (step == FirstOutfitStep.Wear || step == FirstOutfitStep.Save) Show(ScreenId.DressUp);
            else Show(ScreenId.Home); // 首关中途退出后由玩家决定是否再次付体力进入。

            if (Application.isPlaying && !Application.isEditor)
                StartCoroutine(SettleGm());
        }

        void OnRemoteWipe()
        {
            if (Wardrobe == null) return;
            Wardrobe.Reload();
            RestartFresh();
        }

        public void RestartFresh()
        {
            if (pageTransition != null) StopCoroutine(pageTransition);
            pageTransition = null;
            pageTransitionSeq++;
            if (pageCover != null) pageCover.gameObject.SetActive(false);
            PendingLevel = CurrentLevel = null;
            PendingPrint = null;
            PendingPrintSlot = ItemSlot.Dress;
            Notice = null;
            PendingMaterials = null;
            PendingButtons = 0;
            PendingNewPrint = OpenPrintTab = OfferEnergyAd = ShowPackLimitOnReturn = false;
            GmPlay = false;
            if (Wardrobe.HasEnteredTutorial) { ApplyShow(ScreenId.Home); return; }
            Wardrobe.MarkTutorialEntered();
            CurrentLevel = LevelAt(1);
            if (CurrentLevel != null && Wardrobe.TryEnterLevel(CurrentLevel))
            {
                ApplyShow(ScreenId.Game);
                PanelOf<GamePanel>(ScreenId.Game).ShowResetStatus();
            }
            else ApplyShow(ScreenId.Home);
        }

        void OnCloudImported()
        {
            if (Wardrobe == null) return;
            Wardrobe.Reload();
            // A late save is a data refresh, not navigation. In particular, never cancel
            // an in-flight switch, replay the cloud cover or enter a paid run again.
            if (current == ScreenId.Home || current == ScreenId.DressUp || current == ScreenId.Workshop || current == ScreenId.Studio)
                panels[current].OnShow();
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
            if (GmPlay && !GmAccess.Levels)
            {
                // Cancel even a pending covered navigation, keeping GmPlay until Game.OnHide.
                Notice = "选关权限已结束";
                Navigate(ScreenId.Home);
            }
            if (panels.TryGetValue(ScreenId.Home, out var home)) ((HomePanel)home).RefreshGm();
            if (panels.TryGetValue(ScreenId.Workshop, out var workshop)) ((WorkshopPanel)workshop).RefreshGm();
            if (panels.TryGetValue(ScreenId.Game, out var game)) ((GamePanel)game).RefreshGm();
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
            }

            {
                const string dressup = ui + "DressUp/";
                db.dressupBtnCream = LoadUiSprite(dressup + "btn_cream");
                db.dressupBtnPeach = LoadUiSprite(dressup + "btn_peach");
                db.dressupSave = LoadUiSprite(dressup + "btn_save");
                db.dressupCard = LoadUiSprite(dressup + "card");
                db.dressupCardOn = LoadUiSprite(dressup + "card_on");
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
            }

            if (db.socialBoardStar == null || db.socialClose == null)
            {
                const string social = ui + "Social/";
                if (db.socialBoardStar == null) db.socialBoardStar = LoadUiSprite(social + "board_rank");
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
            if (db.boardPuff == null || db.boardBurst == null)
            {
                db.boardPuff = LoadUiSprite(ui + "Game/fx_puff");
                db.boardBurst = LoadUiSprite(ui + "Game/fx_burst");
            }
            if (db.mysteryItem == null)
                db.mysteryItem = UnityEditor.AssetDatabase.LoadAssetAtPath<ItemDef>(
                    "Assets/DressSort/Data/Items/mystery.asset");
            if (db.packCheck == null)
            {
                db.packLock = LoadUiSprite(ui + "Pack/lock");
                db.packAd = LoadUiSprite(ui + "Pack/ad");
                db.packCheck = LoadUiSprite(ui + "Pack/check");
            }
            if (db.boardHangers == null || db.boardHangers.Count < GameDatabase.BoardThemes.Length
                || db.boardRods == null || db.boardRods.Count < GameDatabase.BoardThemes.Length)
            {
                db.boardHangers = new List<Sprite>();
                db.boardRods = new List<Sprite>();
                foreach (string theme in GameDatabase.BoardThemes)
                {
                    bool shop = theme == "shop";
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

            if (db.uiBtnTeal != null)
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
            if (Application.isPlaying) GmAccess.Tick();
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

        void EnsurePanel(ScreenId id)
        {
            if (panels.ContainsKey(id) || canvas == null) return;
            switch (id)
            {
                case ScreenId.Home: Add<HomePanel>(id); break;
                case ScreenId.Game:
                    Add<GamePanel>(id);
                    gameInput = panels[id].gameObject.AddComponent<CanvasGroup>();
                    break;
                case ScreenId.Reward: Add<RewardPanel>(id); break;
                case ScreenId.DressUp: Add<DressUpPanel>(id); break;
                case ScreenId.Pack: Add<PackPanel>(id); break;
                case ScreenId.Workshop: Add<WorkshopPanel>(id); break;
                case ScreenId.Studio: Add<StudioPanel>(id); break;
                case ScreenId.Ribbon: Add<RibbonPanel>(id); break;
            }
            // A panel created at the midpoint of a transition belongs below the cover.
            if (pageCover != null) pageCover.transform.SetAsLastSibling();
        }

        void Add<T>(ScreenId id) where T : Panel
        {
            RectTransform frame = UiKit.Stretch(canvas.transform, id.ToString());

            // 3D 页面（Home / DressUp / Game）不铺不透明 2D Backdrop，让真 3D 精品屋与 3D 衣柜直通透显！
            if (!Is3DScreen(id) && id != ScreenId.Ribbon)
                UiKit.Backdrop(frame, Ui3DKits.GetSprite(id == ScreenId.Studio ? "cloud_sky" : "lobby_day"));

            RectTransform safe = UiKit.Stretch(frame, "Safe");
            ScreenFit.ApplySafeArea(safe);
            safeRoots[id] = safe;

            var panel = frame.gameObject.AddComponent<T>();
            panel.Init(this, safe);
            frame.gameObject.SetActive(false);
            panels[id] = panel;
        }

        void BuildPageCover()
        {
            RectTransform frame = UiKit.Stretch(canvas.transform, "PageLoading");
            pageCover = frame.gameObject.AddComponent<Image>();
            pageCover.sprite = Ui3DKits.GetSprite("cloud_sky");
            pageCover.raycastTarget = true;
            // The centre becomes opaque first. The scene swap only happens behind a fully opaque sky.
            Shader shader = Resources.Load<Shader>("Dress3D/Shaders/CloudReveal");
            if (shader != null && shader.isSupported)
            {
                skyMaterial = new Material(shader) { name = "Cloud reveal" };
                pageCover.material = skyMaterial;
            }

            var center = Vector2.one * .5f;
            var kitten = UiKit.Icon(frame, "CloudKitten", Ui3DKits.GetSprite("cloud_kitten") ??
                Ui3DKits.GetSprite("lobby_cat"), center, Vector2.zero, new Vector2(574, 500));
            cloudKitten = kitten.rectTransform;
            cloudGroup = kitten.gameObject.AddComponent<CanvasGroup>();
            cloudGroup.blocksRaycasts = false;
            Sprite star = Ui3DKits.GetSprite("stage_spark");
            cloudSparkA = UiKit.Icon(cloudKitten, "GlintLeft", star, center,
                new Vector2(-266, 155), Vector2.one * 76).rectTransform;
            cloudSparkB = UiKit.Icon(cloudKitten, "GlintRight", star, center,
                new Vector2(272, 30), Vector2.one * 57).rectTransform;
            frame.SetAsLastSibling();
            frame.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            GmAccess.Changed -= RefreshGm;
            CloudSync.WipedRemotely -= OnRemoteWipe;
            CloudSync.Imported -= OnCloudImported;
            if (launch != null) launch.HideImmediate();
            if (skyMaterial == null) return;
            if (Application.isPlaying) Destroy(skyMaterial);
            else DestroyImmediate(skyMaterial);
        }

        public void DebugShowPageCover(float progress)
        {
            if (pageCover == null) return;
            bool show = progress > 0f && progress < 1f;
            pageCover.gameObject.SetActive(show);
            if (!show) return;
            pageCover.transform.SetAsLastSibling();
            ApplyCloudCover(progress);
        }

        // Both halves share one continuous path, including the frame in which the panels switch.
        void ApplyCloudCover(float phase)
        {
            float reveal = Mathf.InverseLerp(.5f, 1f, phase);
            float sky = Mathf.Clamp01(phase / .39f);
            if (skyMaterial != null)
                skyMaterial.SetFloat(CloudRevealId, reveal);
            else
                sky *= 1f - Mathf.SmoothStep(0f, 1f, reveal);
            pageCover.color = new Color(1, 1, 1, sky);
            float enter = Mathf.InverseLerp(.07f, .50f, phase);
            // Lift off with the first cells so the centre is clear when the dresses land.
            float leave = Mathf.InverseLerp(0f, .32f, reveal);
            float rise = Ease.OutCubic(enter);
            float fly = leave * leave;
            cloudGroup.alpha = Mathf.SmoothStep(0f, 1f, enter * 2.25f)
                             * Mathf.SmoothStep(1f, 0f, leave);
            cloudKitten.anchoredPosition = new Vector2(-78f * (1f - rise) + 40f * fly,
                -138f * (1f - rise) + 35f * Mathf.Sin(phase * Mathf.PI) + 120f * fly);
            cloudKitten.localScale = Vector3.one * (.68f + .32f * Ease.OutBack(enter, 1.6f) - .28f * fly);
            cloudKitten.localRotation = Quaternion.Euler(0, 0, 9f * (1f - rise) - 7f * fly
                - 3.5f * Mathf.Sin(phase * Mathf.PI * 2f));
            cloudSparkA.localScale = Vector3.one * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.13f, .66f, phase));
            cloudSparkB.localScale = Vector3.one * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.31f, .84f, phase));
        }

        public bool PageCovered => pageCover != null && pageCover.gameObject.activeInHierarchy;

        public void OpenFirstWorkshop()
        {
            PendingPrint = Wardrobe.FirstDress;
            PendingPrintSlot = ItemSlot.Dress;
            OpenPrintTab = true;
            Show(ScreenId.Workshop);
        }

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
            if (id == ScreenId.Game && Application.isPlaying)
            {
                StartLevel(CurrentLevel);
                return;
            }
            Navigate(id);
        }

        void Navigate(ScreenId id)
        {
            // A repeated navigation event must never redeal a live board.
            if (!firstShow && current == id && !RewardOverGame &&
                (id == ScreenId.Game || id == ScreenId.Pack || id == ScreenId.Ribbon)) return;
            // 通关时保留棋盘、相机和音乐。只有离开关卡才走整页切换。
            if (current == ScreenId.Game && id == ScreenId.Reward)
            {
                if (RewardOverGame) return;
                EnsurePanel(id);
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

            if (!firstShow && id == ScreenId.Home && current == id && pageTransition == null)
            {
                panels[id].OnShow();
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
            const float coverDur = 0.24f;
            for (float t = 0f; t < coverDur; t += Time.unscaledDeltaTime)
            {
                if (seq != pageTransitionSeq) yield break;
                ApplyCloudCover(.5f * t / coverDur);
                yield return null;
            }
            if (seq != pageTransitionSeq) yield break;
            ApplyCloudCover(.5f);
            ApplyShow(id);
            yield return null;
            if (seq != pageTransitionSeq) yield break;
            const float revealDur = 0.40f;
            for (float t = 0f; t < revealDur; t += Time.unscaledDeltaTime)
            {
                if (seq != pageTransitionSeq) yield break;
                ApplyCloudCover(.5f + .5f * t / revealDur);
                yield return null;
            }
            if (seq != pageTransitionSeq) yield break;
            ApplyCloudCover(1f);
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

            EnsurePanel(id);
            current = id;
            bool instantCam = !Application.isPlaying;
            // Both puzzles use the same real boutique, character and kitten above the cabinet.
            var stage = id == ScreenId.Ribbon ? ScreenId.Game : id;
            cameraDirector?.SetTarget(stage, instantCam);
            heroStage?.SetScreen(stage, instantCam);

            BgmId bgm = BgmId.Lobby;
            if (id == ScreenId.Game || id == ScreenId.Ribbon)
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
                if (Is3DScreen(id) || id == ScreenId.Ribbon)
                    heroStage?.SharedDollStage?.ShowRibbon(Wardrobe.RibbonWorn);
            }
            if (!Application.isPlaying)
                FlushRender3D();
        }

        /// <summary>材料结算点「下一关」。体力不够或全部通关就回首页。</summary>
        public void ContinueAfterClear()
        {
            if (!RewardOverGame || pageTransition != null) return;
            LevelDef next = NextLevel;
            if (next == null)
            {
                Notice = "全部 " + LevelCount + " 关都通关啦";
                Show(ScreenId.Home);
                return;
            }
            if (!EnterLevel(next))
            {
                Notice = "体力不够了";
                OfferEnergyAd = true;
                Show(ScreenId.Home);
            }
        }

        public bool StartLevel(LevelDef level)
        {
            if (pageTransition != null || current == ScreenId.Game) return false;
            return EnterLevel(level);
        }

        bool EnterLevel(LevelDef level)
        {
            if (!Wardrobe.TryEnterLevel(level)) return false;
            GmPlay = false;
            CurrentLevel = level;
            Navigate(ScreenId.Game);
            return true;
        }

        /// <summary>指定关卡直接开玩。不扣体力，通关也不推进存档。仅限有选关权限的账号或开发工具。</summary>
        public void StartGm(LevelDef level)
        {
            if (!GmAccess.Levels || level == null) return;
            GmPlay = true;
            CurrentLevel = level;
            Navigate(ScreenId.Game);
        }

        public T PanelOf<T>(ScreenId id) where T : Panel
        {
            // ShowFitting sets the pending outfit before navigating to DressUp.
            EnsurePanel(id);
            return panels.TryGetValue(id, out Panel panel) ? panel as T : null;
        }

        public LevelDef LevelAt(int index) => LevelCatalog.Get(database, index);

        public int LevelCount => LevelCatalog.Count;

        /// <summary>每关只玩一次，永远接着打下一关。全部通关返回 null。</summary>
        public LevelDef NextLevel => LevelAt(Wardrobe.LevelsCleared + 1);

    }
}
