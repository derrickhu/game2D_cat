using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 棋盘的渲染与动画。只负责把 SortBoard 的状态画出来，规则判断都在 SortBoard 里。
    ///
    /// 列底是下一件回手的裙子。几何与点击共用 StageLayout。
    /// </summary>
    public partial class BoardView : MonoBehaviour
    {

        enum EaseKind
        {
            OutCubic,
            OutBack,
            OutQuad,
        }

        struct Motion
        {
            public RectTransform rect;
            public Vector2 from;
            public Vector2 to;
            public Vector2 sizeFrom;
            public Vector2 sizeTo;
            public float delay;
            public float duration;
            public float arc;
            public bool scale;
            public EaseKind ease;
            public float tilt;
            /// <summary>飞到一半时顺着飞行方向拉长一点。</summary>
            public bool stretch;
            /// <summary>走到这个进度算「落地」，触发 onLand。默认 1。</summary>
            public float landAt;
            public System.Action onLand;
        }

        public static BoardView Active { get; private set; }

        StageLayout layout;
        GameHud hud;
        SortBoard board;
        IReadOnlyList<ItemDef> palette;
        ItemDef mystery;
        Sprite solvedMark;

        RectTransform root;
        RectTransform holdRoot;
        RectTransform hookRoot;
        readonly List<RectTransform> laneRoots = new List<RectTransform>();
        readonly List<List<Image>> laneItems = new List<List<Image>>();
        readonly List<Image> laneWashes = new List<Image>();
        readonly List<Image> laneChecks = new List<Image>();
        readonly List<RectTransform> urgentAlarms = new List<RectTransform>();
        Image heldItem;
        Image hookItem;
        RectTransform guideTag;
        Text guideText;
        int guideColumn = -1;
        Image exitArrow;
        int previewColumn = -1;
        public bool CanBufferTap { get; private set; }
        bool shifting;

        // 双模交互（点列直入 + 长按手持裙平滑拖拽）零 GC 状态与视觉池
        Image dragShadow;
        Image inletArrow;
        bool isDraggingHeld;
        bool debugDragActive;
        int dragHoverColumn = -1;
        Vector2 dragTargetAnchored;
        float dragLastX;
        float dragVelX;
        float dragAngle;
        float dragAngleVel;
        Coroutine returnHeldRoutine;
        bool hasKeyFlightOrigin;
        Vector3 keyFlightOriginWorld;
        static Sprite s_softOvalSprite;

        readonly List<Image> laneBacks = new List<Image>();
        readonly List<LaneTap> laneTaps = new List<LaneTap>();
        readonly List<Image> coverViews = new List<Image>();
        readonly List<Text> coverCounts = new List<Text>();
        readonly List<Image> lockViews = new List<Image>();
        readonly List<Image> padlocks = new List<Image>();
        readonly List<Image> bubbles = new List<Image>();

        static readonly Color ParcelFallback = new Color32(0xC9, 0x9A, 0x6B, 0xFF);
        static readonly Color CoverFallback = new Color32(0xC9, 0xB6, 0xE4, 0xFF);
        static readonly Color CoverInk = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        static readonly Color LockWash = new Color(1f, .75f, .39f, .22f);
        static readonly Color KeyFallback = new Color32(0xF2, 0xC2, 0x3A, 0xFF);
        static readonly Color AlarmFallback = new Color32(0xF0, 0x5A, 0x5E, 0xFF);
        static readonly Color AlarmUrgent = new Color32(0xE8, 0x2E, 0x3A, 0xFF);

        static readonly Color LaneIdleBlue     = new Color(0.32f, 0.50f, 0.80f, 0.44f);
        static readonly Color LaneIdleLavender = new Color(0.56f, 0.59f, 0.88f, 0.48f);
        static readonly Color LanePick         = new Color(0.22f, 0.62f, 0.96f, 0.42f);
        static readonly Color LanePress        = new Color(1.00f, 0.94f, 0.66f, 0.54f);
        static readonly Color LaneDragHover    = new Color(1.00f, 0.86f, 0.48f, 0.52f);
        int wardrobeTheme;
        Color LaneIdle => wardrobeTheme == 1 ? LaneIdleLavender : LaneIdleBlue;

        public void SetWardrobeTheme(int theme)
        {
            wardrobeTheme = theme == 1 ? 1 : 0;
            for (int i = 0; i < laneBacks.Count; i++)
            {
                if (laneBacks[i] != null && !pickMode)
                    laneBacks[i].color = LaneIdle;
            }
        }
        BoardFx fx;
        int moveCount;
        int lastClearMove = -99;
        int combo;
        readonly List<float> pressValue = new List<float>();
        int pressedColumn = -1;
        float idleClock;
        Coroutine denyRoutine;
        readonly List<RectTransform> denyRects = new List<RectTransform>();
        readonly List<Vector2> denyHomes = new List<Vector2>();
        readonly Dictionary<RectTransform, Coroutine> squishes = new Dictionary<RectTransform, Coroutine>();

        bool busy;
        public bool Busy
        {
            get => busy;
            private set
            {
                if (value) StopSway();
                busy = value;
            }
        }

        public void AttachFx(BoardFx next) => fx = next;
        public System.Action<int> OnColumnClicked;

        /// <summary>「交换」选格模式：点列时回调具体是哪一格。</summary>
        public System.Action<int, int> OnItemClicked;
        bool pickMode;

        /// <summary>记下按下的位置，Button 抬起时据此换算点中的是哪一格。</summary>
        class LaneTap : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler,
            UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerExitHandler
        {
            public Vector2 screen;
            public Camera eventCamera;
            public BoardView owner;
            public int column;

            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData data)
            {
                screen = data.position;
                eventCamera = data.pressEventCamera;
                if (owner == null || owner.Busy || owner.pickMode || owner.isDraggingHeld) return;
                if (owner.returnHeldRoutine != null) owner.CancelDragIfActive();
                owner.pressedColumn = column;
                owner.Preview(column);
            }

            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData data) => Release();
            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData data) => Release();

            void Release()
            {
                if (owner == null || owner.pressedColumn != column) return;
                owner.pressedColumn = -1;
                owner.Preview(-1);
            }
        }

        /// <summary>手持裙拖拽代理：支持按住底部 2.5D 手持裙自由拖至任意有效列，抬手松放即磁吸飞入。</summary>
        class HeldDragHandler : MonoBehaviour,
            UnityEngine.EventSystems.IPointerDownHandler,
            UnityEngine.EventSystems.IBeginDragHandler,
            UnityEngine.EventSystems.IDragHandler,
            UnityEngine.EventSystems.IEndDragHandler
        {
            public BoardView owner;

            public void OnPointerDown(UnityEngine.EventSystems.PointerEventData data) { }

            public void OnBeginDrag(UnityEngine.EventSystems.PointerEventData data)
            {
                owner?.BeginDragHeld(data);
            }

            public void OnDrag(UnityEngine.EventSystems.PointerEventData data)
            {
                owner?.DragHeld(data);
            }

            public void OnEndDrag(UnityEngine.EventSystems.PointerEventData data)
            {
                owner?.EndDragHeld(data);
            }
        }

        public bool PickMode
        {
            get => pickMode;
            set
            {
                if (pickMode == value) return;
                ClearPreview();
                pickMode = value;
                if (board != null)
                {
                    ResetCelebration();
                    SnapSolvedChrome();
                    SnapGuide();
                }
                for (int i = 0; i < laneBacks.Count; i++)
                {
                    if (laneBacks[i] != null)
                        laneBacks[i].color = value ? LanePick : LaneIdle;
                }
            }
        }

        public static BoardView Create(Transform parent)
        {
            var existing = parent.GetComponent<BoardView>();
            if (existing != null)
            {
                existing.root = parent as RectTransform;
                Active = existing;
                return existing;
            }

            var view = parent.gameObject.AddComponent<BoardView>();
            view.root = parent as RectTransform;
            Active = view;
            return view;
        }

        public void RenderNow()
        {
            if (board == null || Busy || isDraggingHeld || !isActiveAndEnabled) return;
            Vector3 next = new Vector3(ScreenFit.CanvasH, ScreenFit.TopPad, ScreenFit.BottomPad);
            if ((next - viewport).sqrMagnitude < .25f) return;
            ApplyLayout();
            BuildLanes();
            Refresh();
        }

        Vector3 viewport;

        void ApplyLayout()
        {
            viewport = new Vector3(ScreenFit.CanvasH, ScreenFit.TopPad, ScreenFit.BottomPad);
            layout = new StageLayout(board.ColumnCount, board.ColumnHeight,
                viewport.x - viewport.y - viewport.z);
            if (hud != null) hud.SetStageLayout(layout);
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        public void AttachHud(GameHud next)
        {
            hud = next;
            if (hud != null && hud.boardRoot != null)
                root = hud.boardRoot;
        }

        int bindSerial;

        public void Bind(SortBoard board, IReadOnlyList<ItemDef> palette, ItemDef mystery,
            Sprite solvedMark = null)
        {
            Active = this;
            StopSway();
            int myBind = ++bindSerial;
            refreshPending = false;
            StopAllCoroutines();
            CanBufferTap = shifting = false;
            Busy = false;
            CancelDragIfActive();
            ResetCelebration();
            this.board = board;
            this.palette = palette;
            this.mystery = mystery;
            this.solvedMark = solvedMark;
            ApplyLayout();
            moveCount = 0;
            lastClearMove = -99;
            combo = 0;
            BuildLanes();
            Refresh();

            // 预热本关可能出现的 Wave-2 ArtCdn 2.5D 烘焙裙包（微信端冷启动异步拉齐后静默无损刷新）
            if (palette != null && palette.Count > 0)
            {
                List<string> cdnIds = null;
                for (int i = 0; i < palette.Count; i++)
                {
                    ItemDef item = palette[i];
                    if (item == null || string.IsNullOrEmpty(item.id)) continue;
                    if (!WardrobeStyleCatalog.IsResourcesBoard25D(item.id)
                        && ArtPackLoader.TryGetBoard25DSpriteCached(item.id) == null)
                    {
                        if (cdnIds == null) cdnIds = new List<string>(palette.Count);
                        cdnIds.Add(item.id);
                    }
                }
                if (cdnIds != null && cdnIds.Count > 0)
                {
                    ArtPackLoader.PrewarmBoard25DForItems(cdnIds, () =>
                    {
                        if (this == null || myBind != bindSerial || this.board == null) return;
                        RefreshWave2SpritesInPlace();
                    });
                }
            }
        }

        bool refreshPending;

        void RefreshWave2SpritesInPlace()
        {
            if (board == null || palette == null) return;
            // The model may already have auto-rotated while the views are still travelling.
            if (Busy)
            {
                refreshPending = true;
                return;
            }
            refreshPending = false;
            for (int c = 0; c < laneItems.Count && c < board.ColumnCount; c++)
            {
                List<Image> views = laneItems[c];
                IReadOnlyList<int> col = board.Column(c);
                for (int r = 0; r < views.Count && r < col.Count; r++)
                {
                    Image v = views[r];
                    if (v == null || v.name == "Parcel") continue;
                    Sprite sp = SpriteFor(col[r]);
                    if (sp != null) { v.sprite = sp; v.color = Color.white; }
                }
            }
            if (heldItem != null && board.Held != SortBoard.Empty)
            {
                Sprite sp = SpriteFor(board.Held);
                if (sp != null) { heldItem.sprite = sp; heldItem.color = Color.white; }
            }
            if (hookItem != null && board.Hook != SortBoard.Empty)
            {
                Sprite sp = SpriteFor(board.Hook);
                if (sp != null) { hookItem.sprite = sp; hookItem.color = Color.white; }
            }
            for (int c = 0; c < pouches.Count; c++)
                if (pouches[c].gameObject.activeSelf && !Folding(c)) SetPacked(c, true);
            for (int c = 0; c < bubbles.Count && c < board.ColumnCount; c++)
            {
                if (bubbles[c] == null) continue;
                int target = board.TargetOf(c);
                if (target < 0) continue;
                Transform iconT = bubbles[c].transform.Find("Icon");
                Image icon = iconT != null ? iconT.GetComponent<Image>() : null;
                Sprite sp = SpriteFor(target);
                if (icon != null && sp != null) { icon.sprite = sp; icon.color = Color.white; }
            }
        }

        float LaneHeight => layout.Step * (board.ColumnHeight - 1) + layout.Size;

        void BuildLanes()
        {
            ClearPreview();
            ResetCelebration();
            foreach (var pouch in pouches) UiKit.Discard(pouch);
            pouches.Clear();
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                for (int i = views.Count - 1; i >= 0; i--)
                    UiKit.Discard(views[i]);
            }
            UiKit.Discard(heldItem);
            heldItem = null;
            UiKit.Discard(hookItem);
            hookItem = null;
            UiKit.Discard(guideTag);
            guideTag = null;
            guideText = null;
            for (int i = laneWashes.Count - 1; i >= 0; i--)
                UiKit.Discard(laneWashes[i]);
            for (int i = laneChecks.Count - 1; i >= 0; i--)
                UiKit.Discard(laneChecks[i]);
            for (int i = laneBacks.Count - 1; i >= 0; i--)
                UiKit.Discard(laneBacks[i]);
            for (int i = laneRoots.Count - 1; i >= 0; i--)
                UiKit.Discard(laneRoots[i]);
            for (int i = coverViews.Count - 1; i >= 0; i--)
                UiKit.Discard(coverViews[i]);
            for (int i = lockViews.Count - 1; i >= 0; i--)
                UiKit.Discard(lockViews[i]);
            for (int i = padlocks.Count - 1; i >= 0; i--)
                UiKit.Discard(padlocks[i]);
            for (int i = bubbles.Count - 1; i >= 0; i--)
                UiKit.Discard(bubbles[i]);
            lockViews.Clear();
            padlocks.Clear();
            bubbles.Clear();
            laneRoots.Clear();
            laneItems.Clear();
            laneWashes.Clear();
            laneChecks.Clear();
            laneBacks.Clear();
            laneTaps.Clear();
            pressValue.Clear();
            pressedColumn = -1;
            coverViews.Clear();
            coverCounts.Clear();

            for (int c = 0; c < board.ColumnCount; c++)
            {
                float x = layout.X(c);
                float hangerTop = -layout.RailY;
                float hangerH = StageLayout.PinHeight;
                float washTop = hangerTop - 46f;
                float washBottom = hangerTop - hangerH - LaneHeight - 12f;
                float washH = Mathf.Max(80f, washTop - washBottom);
                float laneHeight = hangerH + LaneHeight;

                Sprite grooveSp = Ui3DKits.GetSprite("lane_groove", false) ?? UiKit.Rounded;
                Image back = UiKit.Slice(root, "LaneBack_" + c, grooveSp,
                    new Vector2(0.5f, 1f), new Vector2(x, (washTop + washBottom) * 0.5f),
                    new Vector2(layout.LaneWidth, washH + 6f), pickMode ? LanePick : LaneIdle);
                back.pixelsPerUnitMultiplier = grooveSp != UiKit.Rounded ? 1.0f : 0.4f;
                back.raycastTarget = false;
                back.transform.SetSiblingIndex(0);
                // 顶部极简柔白下指小箭头（对标海外头部进出方向直觉提示，零干扰、零文字）
                Sprite chevSp = Ui3DKits.GetSprite("lane_chevron", false);
                if (chevSp != null)
                {
                    Image chev = UiKit.Icon(back.transform, "DirChevron", chevSp,
                        new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(22f, 16f));
                    chev.color = new Color(1f, 1f, 1f, 0.42f);
                    chev.raycastTarget = false;
                }
                laneBacks.Add(back);
                Image wash = UiKit.Slice(root, "Wash_" + c, UiKit.Rounded, new Vector2(.5f, 1f),
                    new Vector2(x, (washTop + washBottom) * .5f), new Vector2(layout.LaneWidth, washH), Color.clear);
                wash.transform.SetSiblingIndex(back.transform.GetSiblingIndex() + 1);
                laneWashes.Add(wash);

                Sprite checkSprite = hud != null && hud.checkSolved != null
                    ? hud.checkSolved
                    : solvedMark;
                if (checkSprite != null)
                {
                    Image check = UiKit.Icon(root, "Check_" + c, checkSprite, new Vector2(0.5f, 1f),
                        new Vector2(x, hangerTop - 10f), Vector2.one * 67f);
                    check.preserveAspect = true;
                    check.raycastTarget = false;
                    check.transform.localScale = Vector3.zero;
                    laneChecks.Add(check);
                }
                else
                    laneChecks.Add(null);

                int index = c;
                Button hit = UiKit.HitArea(root, "Lane_" + c, new Vector2(0.5f, 1f),
                    new Vector2(x, hangerTop - laneHeight * 0.5f),
                    new Vector2(layout.Pitch, laneHeight),
                    () => OnLaneClicked(index));
                LaneTap tap = hit.gameObject.AddComponent<LaneTap>();
                tap.owner = this;
                tap.column = c;
                laneTaps.Add(tap);
                pressValue.Add(0f);
                laneRoots.Add(hit.transform as RectTransform);
                laneItems.Add(new List<Image>());
                AddPouch(c);
                BuildCover(c, x, washTop, washBottom);
                BuildLock(c, x, washTop, washBottom);
                BuildBubble(c, x, hangerTop, hangerH);
            }

            holdRoot = hud != null && hud.holdSlot != null ? hud.holdSlot : holdRoot;
            if (holdRoot == null)
                holdRoot = UiKit.Rect(root, "Hold", new Vector2(0.5f, 0f),
                    new Vector2(-56f, 400f), new Vector2(200f, 200f));
            hookRoot = hud != null && hud.hookSlot != null ? hud.hookSlot : null;

            EnsureDragVisuals();
        }

        public void ConfigureHints(int guideCol)
        {
            if (guideColumn >= 0 && guideColumn < laneBacks.Count && !pickMode && previewColumn != guideColumn)
                laneBacks[guideColumn].color = LaneIdle;
            guideColumn = guideCol;
            SnapGuide();
        }

        /// <summary>防尘罩盖住整列，吊牌上写还差几列。不点它，点击照样落到下面的列热区。</summary>
        void BuildCover(int column, float x, float top, float bottom)
        {
            if (board.CoverNeed(column) <= 0)
            {
                coverViews.Add(null);
                coverCounts.Add(null);
                return;
            }

            Sprite sprite = hud != null ? hud.coverSprite : null;
            float w = layout.LaneWidth;
            float h = top - bottom + 20f;
            Image cover = UiKit.Slice(root, "Cover_" + column, sprite != null ? sprite : UiKit.Rounded,
                new Vector2(0.5f, 1f), new Vector2(x, (top + bottom) * 0.5f), new Vector2(w, h),
                sprite != null ? Color.white : CoverFallback);
            cover.raycastTarget = false;

            Sprite tagSprite = hud != null ? hud.tagSprite : null;
            float tagSize = Mathf.Min(112f, w * 0.86f);
            Image tag = UiKit.Icon(cover.transform, "Tag", tagSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, h * 0.12f), new Vector2(tagSize, tagSize));
            if (tagSprite == null)
            {
                tag.sprite = UiKit.Circle;
                tag.color = new Color32(0xFF, 0xF4, 0xDC, 0xFF);
            }
            // 吊牌图上方是绳子，圆牌的圆心在图中心偏下。
            Text count = UiKit.Label(tag.transform, "Count", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, tagSprite != null ? -tagSize * 0.13f : 0f), new Vector2(tagSize, tagSize),
                Mathf.RoundToInt(tagSize * 0.42f), CoverInk);
            coverViews.Add(cover);
            coverCounts.Add(count);
        }

        /// <summary>锁住的列底色换成蜂蜜色，衣架上挂一把锁。</summary>
        void BuildLock(int column, float x, float top, float bottom)
        {
            if (!board.HasLock(column))
            {
                lockViews.Add(null);
                padlocks.Add(null);
                return;
            }

            float w = layout.LaneWidth;
            Image wash = UiKit.Slice(root, "Lock_" + column, UiKit.Rounded, new Vector2(0.5f, 1f),
                new Vector2(x, (top + bottom) * 0.5f), new Vector2(w, top - bottom + 6f), LockWash);
            wash.pixelsPerUnitMultiplier = 0.4f;
            wash.raycastTarget = false;
            wash.transform.SetSiblingIndex(laneBacks[column].transform.GetSiblingIndex() + 1);

            Sprite sprite = Ui3DKits.GetSprite("atelier_lock");
            float size = Mathf.Min(114f, w * 0.90f);
            Image padlock = UiKit.Icon(root, "Padlock_" + column, sprite, new Vector2(0.5f, 1f),
                new Vector2(x, top + 30f), new Vector2(size, size));
            padlock.preserveAspect = true;
            padlock.raycastTarget = false;
            if (sprite == null)
            {
                padlock.sprite = UiKit.Circle;
                padlock.color = KeyFallback;
            }
            lockViews.Add(wash);
            padlocks.Add(padlock);
        }

        /// <summary>专属列的衣架上挂一个气泡，里面是这列认的那款。</summary>
        void BuildBubble(int column, float x, float hangerTop, float hangerH)
        {
            int type = board.TargetOf(column);
            if (type < 0)
            {
                bubbles.Add(null);
                return;
            }
            float size = Mathf.Min(104f, layout.Pitch * .82f);
            Sprite sprite = hud != null ? hud.bubbleSprite : null;
            Image bubble = UiKit.Icon(root, "Bubble_" + column, sprite != null ? sprite : UiKit.Circle,
                new Vector2(0.5f, 1f), new Vector2(x, hangerTop - hangerH * 0.5f + 4f),
                new Vector2(size, size));
            bubble.preserveAspect = true;
            bubble.raycastTarget = false;
            Sprite targetSp = SpriteFor(type);
            Image icon = UiKit.Icon(bubble.transform, "Icon", targetSp, new Vector2(0.5f, 0.5f),
                new Vector2(0f, size * 0.085f), new Vector2(size * 0.62f, size * 0.62f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            if (targetSp == null && palette != null && type >= 0 && type < palette.Count && palette[type] != null)
                ArtPackLoader.BindBoard25DSprite(icon, palette[type].id, palette[type].icon);
            bubbles.Add(bubble);
        }

        void SnapLocks()
        {
            for (int c = 0; c < bubbles.Count; c++)
            {
                if (bubbles[c] != null)
                    bubbles[c].rectTransform.SetAsLastSibling();
            }
            for (int c = 0; c < lockViews.Count; c++)
            {
                bool on = board.IsLocked(c);
                if (lockViews[c] != null)
                {
                    lockViews[c].gameObject.SetActive(on);
                    if (on)
                        lockViews[c].color = LockWash;
                }
                if (padlocks[c] != null)
                {
                    padlocks[c].gameObject.SetActive(on);
                    if (on)
                    {
                        padlocks[c].rectTransform.localScale = Vector3.one;
                        Color col = padlocks[c].color;
                        col.a = 1f;
                        padlocks[c].color = col;
                        padlocks[c].rectTransform.SetAsLastSibling();
                    }
                }
            }
        }

        IEnumerator OpenLocks()
        {
            int[] opened = board.LastUnlocked;
            if (opened == null || opened.Length == 0)
            {
                hasKeyFlightOrigin = false;
                yield break;
            }
            Sfx.Play(SfxId.Unlock);

            // 飞空金翼钥匙动画：从刚顶出的钥匙裙弧线飞向锁芯，抵达爆星解锁！
            if (hasKeyFlightOrigin && opened.Length > 0 && opened[0] >= 0 && opened[0] < padlocks.Count && padlocks[opened[0]] != null)
            {
                Sprite keySp = Ui3DKits.GetSprite("atelier_key");
                if (keySp != null && root != null)
                {
                    Image flyKey = UiKit.Icon(root, "FlyingWingKey", keySp, new Vector2(0.5f, 0.5f),
                        Vector2.zero, new Vector2(96f, 96f));
                    flyKey.preserveAspect = true;
                    flyKey.raycastTarget = false;
                    flyKey.rectTransform.SetAsLastSibling();
                    Vector3 startW = keyFlightOriginWorld;
                    Vector3 endW = padlocks[opened[0]].rectTransform.position;
                    Vector3 midW = (startW + endW) * 0.5f + new Vector3(0f, 140f, 0f);
                    float kt = 0f;
                    const float keyDur = 0.26f;
                    while (kt < keyDur && flyKey != null)
                    {
                        kt += Time.deltaTime;
                        float u = Mathf.Clamp01(kt / keyDur);
                        float e = 1f - (1f - u) * (1f - u) * (1f - u);
                        float om = 1f - e;
                        flyKey.rectTransform.position = om * om * startW + 2f * om * e * midW + e * e * endW;
                        flyKey.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-24f, 18f, e));
                        flyKey.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(u * Mathf.PI) * 0.25f);
                        yield return null;
                    }
                    if (fx != null)
                        fx.Sparkles(endW, 8, 420f, 50f);
                    UiKit.Discard(flyKey);
                }
            }
            hasKeyFlightOrigin = false;

            var images = new List<Image>();
            for (int i = 0; i < opened.Length; i++)
            {
                int c = opened[i];
                if (c < 0 || c >= padlocks.Count) continue;
                if (padlocks[c] != null) images.Add(padlocks[c]);
                if (lockViews[c] != null) images.Add(lockViews[c]);
            }
            var alphas = new List<float>();
            for (int i = 0; i < images.Count; i++)
                alphas.Add(images[i].color.a);

            float t = 0f;
            const float duration = 0.36f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                for (int i = 0; i < images.Count; i++)
                {
                    if (images[i].name.StartsWith("Padlock"))
                        images[i].rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(k * Mathf.PI) * 0.35f);
                    Color col = images[i].color;
                    col.a = alphas[i] * (1f - k * k);
                    images[i].color = col;
                }
                yield return null;
            }
            for (int i = 0; i < images.Count; i++)
                images[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// 钥匙挂在裙子左边，闹钟挂在右边并写着还剩几步，跟着裙子一起移动。
        /// 裙子下半截会被下一件压住，所以都挂在上半截。
        /// </summary>
        void SnapBadges()
        {
            urgentAlarms.Clear();
            float size = layout.Size;
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                for (int r = 0; r < views.Count; r++)
                {
                    Image view = views[r];
                    if (view == null) continue;
                    SetKey(view, board.HasKey(c, r), size);
                    SetAlarm(view, board.AlarmLeft(c, r), size);
                }
            }
            if (heldItem != null)
            {
                SetKey(heldItem, false, size);
                SetAlarm(heldItem, -1, size);
            }
        }

        void SetKey(Image view, bool on, float size)
        {
            Transform found = view.transform.Find("Key");
            if (!on)
            {
                if (found != null) found.gameObject.SetActive(false);
                return;
            }
            Image key = found != null ? found.GetComponent<Image>() : null;
            Sprite sprite = Ui3DKits.GetSprite("atelier_key");
            if (key == null)
            {
                key = UiKit.Icon(view.transform, "Key", sprite != null ? sprite : UiKit.Circle,
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
                key.preserveAspect = true;
                key.raycastTarget = false;
                if (sprite == null) key.color = KeyFallback;
            }
            else if (sprite != null)
            {
                key.sprite = sprite;
                key.color = Color.white;
            }
            key.gameObject.SetActive(true);
            bool dense = size < 120f;
            float keySize = size * (dense ? 0.50f : 0.56f);
            key.rectTransform.anchoredPosition = new Vector2(size * (dense ? -0.23f : -0.27f), size * 0.13f);
            key.rectTransform.sizeDelta = new Vector2(keySize, keySize);
        }

        void SetAlarm(Image view, int left, float size)
        {
            Transform found = view.transform.Find("Alarm");
            if (left < 0)
            {
                if (found != null) found.gameObject.SetActive(false);
                return;
            }
            Image alarm = found != null ? found.GetComponent<Image>() : null;
            Sprite sprite = Ui3DKits.GetSprite("atelier_alarm");
            if (alarm == null)
            {
                alarm = UiKit.Icon(view.transform, "Alarm", sprite != null ? sprite : UiKit.Circle,
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
                alarm.preserveAspect = true;
                alarm.raycastTarget = false;
                if (sprite == null) alarm.color = AlarmFallback;
                Text label = UiKit.Label(alarm.transform, "Count", "", new Vector2(0.5f, 0.5f),
                    Vector2.zero, Vector2.one, 30, Color.white);
                label.raycastTarget = false;
                var rim = label.gameObject.AddComponent<Outline>();
                rim.effectColor = new Color(1f, 0.98f, 0.93f, 0.92f);
                rim.effectDistance = new Vector2(1.6f, -1.6f);
            }
            else if (sprite != null)
            {
                alarm.sprite = sprite;
                alarm.color = Color.white;
            }
            alarm.gameObject.SetActive(true);
            bool dense = size < 120f;
            float s = size * (dense ? 0.59f : 0.66f);
            alarm.rectTransform.anchoredPosition = new Vector2(size * (dense ? 0.20f : 0.23f), size * 0.10f);
            alarm.rectTransform.sizeDelta = new Vector2(s, s);
            alarm.rectTransform.localRotation = Quaternion.identity;
            // 闹钟上方是双铃，象牙白表盘圆心位于中心略偏下
            bool art = sprite != null;
            Text count = alarm.transform.Find("Count").GetComponent<Text>();
            RectTransform cr = count.rectTransform;
            cr.anchoredPosition = art ? new Vector2(0f, -s * 0.06f) : Vector2.zero;
            cr.sizeDelta = new Vector2(s, s);
            count.fontSize = Mathf.RoundToInt(s * 0.36f);
            count.text = Mathf.Max(0, left).ToString();
            count.color = left <= 3 ? AlarmUrgent : CoverInk;
            if (left <= 3)
                urgentAlarms.Add(alarm.rectTransform);
            if (left <= 0)
                StartCoroutine(PopReveal(alarm.rectTransform));
        }

        void SnapCovers()
        {
            for (int c = 0; c < coverViews.Count; c++)
            {
                Image cover = coverViews[c];
                if (cover == null) continue;
                bool on = board.IsCovered(c);
                if (cover.gameObject.activeSelf != on)
                    cover.gameObject.SetActive(on);
                if (!on) continue;
                RectTransform rect = cover.rectTransform;
                rect.localScale = Vector3.one;
                cover.color = hud != null && hud.coverSprite != null ? Color.white : CoverFallback;
                if (coverCounts[c] != null)
                    coverCounts[c].text = board.CoverLeft(c).ToString();
                rect.SetAsLastSibling();
            }
        }

        IEnumerator OpenCovers()
        {
            int[] opened = board.LastOpened;
            if (opened == null || opened.Length == 0) yield break;
            Sfx.Play(SfxId.Cover);
            var rects = new List<RectTransform>();
            var images = new List<Image>();
            var starts = new List<Vector2>();
            for (int i = 0; i < opened.Length; i++)
            {
                int c = opened[i];
                if (c < 0 || c >= coverViews.Count || coverViews[c] == null) continue;
                if (coverCounts[c] != null)
                    coverCounts[c].text = "0";
                rects.Add(coverViews[c].rectTransform);
                images.Add(coverViews[c]);
                starts.Add(coverViews[c].rectTransform.anchoredPosition);
            }

            float t = 0f;
            const float duration = 0.42f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float e = k * k;
                for (int i = 0; i < rects.Count; i++)
                {
                    rects[i].anchoredPosition = starts[i] + new Vector2(0f, e * 260f);
                    rects[i].localScale = new Vector3(1f, 1f - e * 0.6f, 1f);
                    Color col = images[i].color;
                    col.a = 1f - e;
                    images[i].color = col;
                }
                yield return null;
            }
            for (int i = 0; i < rects.Count; i++)
            {
                rects[i].anchoredPosition = starts[i];
                rects[i].localScale = Vector3.one;
                rects[i].gameObject.SetActive(false);
            }
        }

        /// <summary>包裹格子换成包裹图；刚拆开的弹一下。</summary>
        void SnapParcels(bool animate)
        {
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                IReadOnlyList<int> types = board.Column(c);
                for (int r = 0; r < views.Count && r < types.Count; r++)
                {
                    Image view = views[r];
                    if (view == null) continue;
                    bool wrapped = board.IsWrapped(c, r);
                    bool wasWrapped = view.name == "Parcel";
                    if (wrapped)
                    {
                        Sprite parcel = Ui3DKits.GetSprite("berry_gift");
                        view.sprite = parcel != null ? parcel : UiKit.Rounded;
                        view.color = parcel != null ? Color.white : ParcelFallback;
                        view.name = "Parcel";
                        continue;
                    }
                    if (!wasWrapped) continue;
                    view.sprite = SpriteFor(types[r]);
                    view.color = Color.white;
                    view.name = "Item";
                    if (animate && !board.IsColumnSolved(c))
                        StartCoroutine(PopReveal(view.rectTransform));
                }
            }
        }

        IEnumerator PopReveal(RectTransform rect)
        {
            float t = 0f;
            const float duration = 0.26f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                rect.localScale = Vector3.one * (1f + Mathf.Sin(k * Mathf.PI) * 0.2f);
                yield return null;
            }
            if (rect != null)
                rect.localScale = Vector3.one;
        }

        void OnLaneClicked(int column)
        {
            if (isDraggingHeld) return;
            if (!pickMode || OnItemClicked == null)
            {
                OnColumnClicked?.Invoke(column);
                return;
            }
            OnItemClicked(column, RowAt(column));
        }

        int RowAt(int column)
        {
            int count = board.CountIn(column);
            if (count == 0 || column >= laneTaps.Count || laneTaps[column] == null) return -1;
            LaneTap tap = laneTaps[column];
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, tap.screen,
                    tap.eventCamera, out Vector2 local))
                return count - 1;

            Rect r = root.rect;
            float y = local.y - r.yMax;
            return layout.RowAt(SlotPosition(column, 0).y - y, count);
        }

        Vector2 SlotPosition(int column, int row)
        {
            float first = -layout.RailY - StageLayout.PinHeight - layout.Size * .5f;
            return new Vector2(layout.X(column), first - row * layout.Step);
        }

        // ------------------------------------------------------------ 渲染

        Sprite SpriteFor(int type)
        {
            if (type == board.MysteryIndex)
                return Ui3DKits.GetSprite("berry_gift");
            return type >= 0 && type < palette.Count ? palette[type].ResolveIcon() : null;
        }

        Image SpawnItem(Transform parent, int type, float size)
        {
            Sprite sp = SpriteFor(type);
            var image = UiKit.Icon(parent, "Item", sp, new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(size, size));
            image.preserveAspect = true;
            image.raycastTarget = false;
            var shadow = image.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color32(28, 42, 86, 82);
            shadow.effectDistance = new Vector2(0f, -6f);
            if (sp == null && board != null && type != board.MysteryIndex
                && palette != null && type >= 0 && type < palette.Count && palette[type] != null)
            {
                ArtPackLoader.BindBoard25DSprite(image, palette[type].id, palette[type].icon);
            }
            return image;
        }

        /// <summary>整盘重画，用在发牌、洗牌、撤回之后。</summary>
        public void Refresh()
        {
            StopSway();
            ClearPreview();
            CancelDragIfActive();
            ResetCelebration();
            StopDeny();
            foreach (Coroutine running in squishes.Values)
                if (running != null) StopCoroutine(running);
            squishes.Clear();
            for (int c = 0; c < board.ColumnCount; c++)
            {
                List<Image> views = laneItems[c];
                for (int i = views.Count - 1; i >= 0; i--)
                    UiKit.Discard(views[i]);
                views.Clear();

                IReadOnlyList<int> column = board.Column(c);
                for (int r = 0; r < column.Count; r++)
                {
                    Image item = SpawnItem(laneRoots[c].parent, column[r], layout.Size);
                    PlaceOnBoard(item.rectTransform, SlotPosition(c, r));
                    views.Add(item);
                }
                ApplySiblingOrder(c);
            }

            UiKit.Discard(heldItem);
            heldItem = null;
            UiKit.Discard(hookItem);
            hookItem = null;
            if (board.Held != SortBoard.Empty)
            {
                heldItem = SpawnItem(holdRoot, board.Held, layout.HeldSize);
                PlaceHold(heldItem.rectTransform);
                AttachHeldDragHandler(heldItem);
            }
            if (board.Hook != SortBoard.Empty && hookRoot != null)
            {
                hookItem = SpawnHookItem(board.Hook);
            }

            SnapParcels(false);
            SnapBadges();
            SnapSolvedChrome();
            SnapCovers();
            SnapLocks();
            SnapGuide();
        }

        Image SpawnHookItem(int type)
        {
            if (hookRoot == null) return null;
            Image item = SpawnItem(hookRoot, type, 122f);
            RectTransform rt = item.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, 16f);
            if (hud != null && hud.hookAdPill != null)
                hud.hookAdPill.transform.SetAsLastSibling();
            return item;
        }

        // Click and drag share the same inlet and outlet. Never reveal a parcel's contents.
        void Preview(int c)
        {
            if (c >= 0) StopSway();
            if (previewColumn >= 0 && previewColumn < laneItems.Count)
            {
                var list = laneItems[previewColumn];
                if (list.Count > 0)
                    list[list.Count - 1].rectTransform.anchoredPosition = SlotPosition(previewColumn, list.Count - 1);
                laneBacks[previewColumn].color = LaneIdle;
            }
            previewColumn = -1;
            if (exitArrow != null) exitArrow.gameObject.SetActive(false);
            if (inletArrow != null) inletArrow.gameObject.SetActive(false);
            if (c < 0 || Busy || pickMode || board == null || !board.CanPlay(c)) return;
            previewColumn = c;
            var views = laneItems[c];
            laneBacks[c].color = isDraggingHeld ? LaneDragHover : LanePress;
            if (board.Held != SortBoard.Empty)
            {
                inletArrow.rectTransform.anchoredPosition = new Vector2(layout.X(c), -layout.RailY - 49f);
                inletArrow.rectTransform.sizeDelta = new Vector2(58f, 33f);
                inletArrow.gameObject.SetActive(true);
                inletArrow.transform.SetAsLastSibling();
            }
            bool fromHook = views.Count < board.ColumnHeight && board.Held != SortBoard.Empty && board.Hook != SortBoard.Empty;
            if ((fromHook && hookRoot == null) || (!fromHook && views.Count == 0)) return;
            Vector2 origin;
            if (fromHook)
                origin = (Vector2)root.InverseTransformPoint(hookRoot.position) - Vector2.up * root.rect.yMax + Vector2.left * 130f;
            else
            {
                var last = views[views.Count - 1].rectTransform;
                last.anchoredPosition = SlotPosition(c, views.Count - 1) + Vector2.down * (layout.Size * .055f);
                origin = last.anchoredPosition + Vector2.down * (layout.Size * .52f + 16f);
            }
            exitArrow.rectTransform.anchoredPosition = origin;
            exitArrow.rectTransform.localRotation = Quaternion.Euler(0, 0, fromHook ? -90f : 0);
            exitArrow.gameObject.SetActive(true);
            exitArrow.transform.SetAsLastSibling();
        }

        public void ClearPreview()
        {
            pressedColumn = -1;
            Preview(-1);
        }

        void SnapGuide()
        {
            if (board == null || pickMode || guideColumn < 0 || guideColumn >= board.ColumnCount || board.IsWin())
            {
                if (guideTag != null) guideTag.gameObject.SetActive(false);
                return;
            }
            Sprite bubble = UiKit.Skin != null ? UiKit.Skin.gameGuidePointer : null;
            if (guideTag == null)
            {
                Image pill;
                if (bubble != null)
                {
                    pill = UiKit.Icon(root, "GuidePointer", bubble, new Vector2(0.5f, 1f),
                        Vector2.zero, new Vector2(206f, 88f));
                    pill.preserveAspect = true;
                }
                else
                {
                    Sprite fallback = UiKit.Skin != null ? UiKit.Skin.dressupBtnPeach : null;
                    pill = UiKit.Slice(root, "GuidePointer", fallback, new Vector2(0.5f, 1f),
                        Vector2.zero, new Vector2(196f, 64f), Color.white);
                }
                pill.raycastTarget = false;
                guideTag = pill.rectTransform;
                guideText = UiKit.Label(guideTag, "Text", "点这列", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, bubble != null ? 9f : 2f), new Vector2(180f, 52f), 29, Color.white);
                var sh = guideText.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color32(0x4A, 0x18, 0x28, 0xCC);
                sh.effectDistance = new Vector2(0f, -2.5f);
            }
            float x = layout.X(guideColumn);
            float y = -layout.RailY + 52f;
            guideTag.gameObject.SetActive(true);
            guideTag.anchoredPosition = new Vector2(x, y);
            guideTag.SetAsLastSibling();
        }

        void PlaceOnBoard(RectTransform rect, Vector2 position)
        {
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
        }

        void PlaceHold(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
        }

        void ApplySiblingOrder(int column)
        {
            List<Image> views = laneItems[column];
            for (int r = 0; r < views.Count; r++)
            {
                if (views[r] != null)
                    views[r].rectTransform.SetAsLastSibling();
            }
            if (column < laneChecks.Count && laneChecks[column] != null)
                laneChecks[column].transform.SetAsLastSibling();
        }

        void Update()
        {
            RenderNow();
            if (refreshPending && !Busy) RefreshWave2SpritesInPlace();
            TickCelebration();
            UpdatePress();
            UpdateDragSpring();
            UpdateIdleHeld();
            UpdateSway();
            UpdateUrgentAlarms();
            if (guideTag != null && guideTag.gameObject.activeSelf && !Busy && board != null && guideColumn >= 0 && guideColumn < board.ColumnCount)
            {
                float x = layout.X(guideColumn);
                float baseY = -layout.RailY + 52f;
                float bob = Mathf.Sin(Time.time * 6.2f) * 8f;
                guideTag.anchoredPosition = new Vector2(x, baseY + bob);
                if (guideColumn < laneBacks.Count && laneBacks[guideColumn] != null && !pickMode
                    && pressedColumn != guideColumn && dragHoverColumn != guideColumn)
                {
                    float glow = 0.5f + 0.5f * Mathf.Sin(Time.time * 5.0f);
                    laneBacks[guideColumn].color = Color.Lerp(LaneIdle, new Color(1f, 0.94f, 0.68f, 0.82f), glow * .26f);
                }
            }
        }

        void UpdateUrgentAlarms()
        {
            if (urgentAlarms.Count == 0) return;
            float t = Time.time;
            for (int i = 0; i < urgentAlarms.Count; i++)
            {
                RectTransform rt = urgentAlarms[i];
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                float j = Mathf.Sin(t * 28f + i * 2.1f) * 10f;
                float s = 1f + 0.07f * Mathf.Abs(Mathf.Sin(t * 10f + i));
                rt.localRotation = Quaternion.Euler(0f, 0f, j);
                rt.localScale = new Vector3(s, s, 1f);
            }
        }

        /// <summary>手指按住或拖拽悬停在哪列，那列底色亮一下、衣架往下沉一点；松手弹回。</summary>
        void UpdatePress()
        {
            float dt = Time.deltaTime;
            for (int c = 0; c < pressValue.Count; c++)
            {
                bool hovered = (c == dragHoverColumn) && (isDraggingHeld || debugDragActive);
                float target = c == previewColumn ? 1f : 0f;
                float before = pressValue[c];
                if (Mathf.Approximately(before, target)) continue;
                float now = Mathf.MoveTowards(before, target, dt * (target > before ? 16f : 8f));
                pressValue[c] = now;
                if (c < laneBacks.Count && laneBacks[c] != null && !pickMode)
                    laneBacks[c].color = Color.Lerp(LaneIdle, hovered ? LaneDragHover : LanePress, now);
                Image hanger = hud != null ? hud.Hanger(c) : null;
                if (hanger != null)
                    hanger.rectTransform.localScale = new Vector3(1f + now * 0.08f, 1f - now * 0.12f, 1f);
            }
        }

        // A short ripple along one visible run. Never mutate cell positions or the puzzle RNG.
        public System.Func<bool> AllowIdle;
        readonly RectTransform[] swaying = new RectTransform[3];
        int swayCount, swayCursor;
        float swayTime, swayDelay = 2.8f;

        void OnDisable() => StopSway();

        void StopSway()
        {
            for (int i = 0; i < swayCount; ++i)
            {
                if (swaying[i] != null) swaying[i].localRotation = Quaternion.identity;
                swaying[i] = null;
            }
            swayCount = 0;
            swayTime = 0;
            swayDelay = 2.8f;
        }

        void UpdateSway()
        {
            if (board == null || Busy || pickMode || previewColumn >= 0 || isDraggingHeld ||
                debugDragActive || denyRoutine != null || returnHeldRoutine != null ||
                captionOwner != null || (AllowIdle != null && !AllowIdle()))
            {
                StopSway();
                return;
            }
            if (swayCount == 0)
            {
                swayDelay -= Time.deltaTime;
                if (swayDelay > 0) return;
                for (int n = 0; n < laneItems.Count && swayCount == 0; n++)
                {
                    int c = (swayCursor + n) % laneItems.Count;
                    if (board.IsLocked(c) || board.IsCovered(c) || board.IsColumnSolved(c)) continue;
                    var items = laneItems[c];
                    var types = board.Column(c);
                    int run = 0;
                    for (int r = 0; r < items.Count && r < types.Count; r++)
                    {
                        if (types[r] == board.MysteryIndex || board.IsWrapped(c, r) || board.HasKey(c, r)
                            || board.AlarmLeft(c, r) >= 0 || !items[r].gameObject.activeInHierarchy)
                        {
                            run = 0;
                            continue;
                        }
                        run = run > 0 && types[r] == types[r - 1] ? run + 1 : 1;
                        if (run < 2) continue;
                        swayCount = run;
                        for (int i = 0; i < run; i++) swaying[i] = items[r - run + 1 + i].rectTransform;
                        swayCursor = (c + 1) % laneItems.Count;
                        if (run == swaying.Length) break;
                    }
                }
                if (swayCount == 0) { swayDelay = 4; return; }
            }
            swayTime += Time.deltaTime;
            for (int i = 0; i < swayCount; i++)
            {
                float t = Mathf.Clamp01((swayTime - .095f * i) / .73f);
                float angle = 7f * Mathf.Sin(Mathf.PI * t) * Mathf.Sin(2 * Mathf.PI * t);
                swaying[i].localRotation = Quaternion.Euler(0, 0, angle);
            }
            if (swayTime > .93f)
            {
                StopSway();
                swayDelay = 4.6f + .39f * (swayCursor % 4);
            }
        }

        void UpdateIdleHeld()
        {
            if (heldItem == null || Busy || denyRoutine != null || isDraggingHeld || debugDragActive || returnHeldRoutine != null)
                return;
            idleClock += Time.deltaTime;
            RectTransform rect = heldItem.rectTransform;
            rect.anchoredPosition = new Vector2(0f, Mathf.Sin(idleClock * 2.6f) * 7f);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(idleClock * 1.7f) * 3f);
        }

        // ------------------------------------------------------------ 双模拖拽（长按手持裙拖至任意列）+ 确定性调试钩子

        void EnsureDragVisuals()
        {
            if (root == null) return;
            if (dragShadow == null)
            {
                dragShadow = UiKit.Icon(root, "DragDropShadow", GetSoftOvalSprite(),
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(layout.Size * 1.05f, layout.Size * 0.36f));
                dragShadow.color = new Color(0.24f, 0.12f, 0.16f, 0.34f);
                dragShadow.raycastTarget = false;
                dragShadow.gameObject.SetActive(false);
            }
            if (exitArrow == null)
            {
                exitArrow = UiKit.Icon(root, "NextOut", Ui3DKits.GetSprite("stage_arrow"),
                    new Vector2(.5f, 1f), Vector2.zero, new Vector2(66, 38));
                exitArrow.gameObject.SetActive(false);
            }
            if (inletArrow == null)
            {
                inletArrow = UiKit.Icon(root, "Inlet", Ui3DKits.GetSprite("stage_arrow"),
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(layout.Size, layout.Size));
                inletArrow.preserveAspect = true;
                inletArrow.color = Color.white;
                inletArrow.raycastTarget = false;
                inletArrow.gameObject.SetActive(false);
            }
        }

        static Sprite GetSoftOvalSprite()
        {
            if (s_softOvalSprite != null) return s_softOvalSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    px[y * sz + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s_softOvalSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return s_softOvalSprite;
        }

        void AttachHeldDragHandler(Image item)
        {
            if (item == null) return;
            item.raycastTarget = true;
            var handler = item.GetComponent<HeldDragHandler>();
            if (handler == null)
                handler = item.gameObject.AddComponent<HeldDragHandler>();
            handler.owner = this;
            handler.enabled = true;
        }

        static void DetachHeldDragHandler(Image item)
        {
            if (item == null) return;
            item.raycastTarget = false;
            var handler = item.GetComponent<HeldDragHandler>();
            if (handler != null)
                handler.enabled = false;
        }

        void BeginDragHeld(UnityEngine.EventSystems.PointerEventData data)
        {
            if (Busy || pickMode || board == null || board.Held == SortBoard.Empty || heldItem == null || root == null)
                return;
            ClearPreview();
            StopSquish(heldItem.rectTransform);
            if (returnHeldRoutine != null)
            {
                StopCoroutine(returnHeldRoutine);
                returnHeldRoutine = null;
            }
            StopDeny();
            debugDragActive = false;
            isDraggingHeld = true;
            dragHoverColumn = -1;
            dragAngle = 0f;
            dragAngleVel = 0f;
            dragVelX = 0f;

            Sfx.Play(SfxId.FabricLift);
            EnsureDragVisuals();

            Vector3 world = heldItem.rectTransform.position;
            heldItem.rectTransform.SetParent(root, false);
            PlaceOnBoard(heldItem.rectTransform, Vector2.zero);
            heldItem.rectTransform.position = world;
            heldItem.rectTransform.localScale = Vector3.one * 1.08f;

            dragTargetAnchored = ScreenToBoardAnchored(data.position, data.pressEventCamera) + new Vector2(0f, 28f);
            dragLastX = dragTargetAnchored.x;

            if (dragShadow != null)
            {
                dragShadow.rectTransform.sizeDelta = new Vector2(layout.Size * 1.08f, layout.Size * 0.36f);
                dragShadow.rectTransform.anchoredPosition = heldItem.rectTransform.anchoredPosition + new Vector2(0f, -layout.Size * 0.44f);
                dragShadow.gameObject.SetActive(true);
                dragShadow.rectTransform.SetAsLastSibling();
            }
            heldItem.rectTransform.SetAsLastSibling();
            SetDragHoverColumn(FindHoverColumn(dragTargetAnchored));
        }

        void DragHeld(UnityEngine.EventSystems.PointerEventData data)
        {
            if (!isDraggingHeld || heldItem == null || root == null) return;
            Vector2 next = ScreenToBoardAnchored(data.position, data.pressEventCamera) + new Vector2(0f, 28f);
            float dt = Mathf.Max(0.008f, Time.deltaTime);
            float rawVel = (next.x - dragLastX) / dt;
            dragVelX = Mathf.Lerp(dragVelX, rawVel, 0.42f);
            dragLastX = next.x;
            dragTargetAnchored = next;
            SetDragHoverColumn(FindHoverColumn(next));
        }

        void EndDragHeld(UnityEngine.EventSystems.PointerEventData data)
        {
            if (!isDraggingHeld) return;
            int commitCol = dragHoverColumn;
            isDraggingHeld = false;
            SetDragHoverColumn(-1);
            if (dragShadow != null) dragShadow.gameObject.SetActive(false);
            if (inletArrow != null) inletArrow.gameObject.SetActive(false);

            if (commitCol >= 0 && board != null && board.CanPlay(commitCol))
            {
                if (heldItem != null)
                {
                    heldItem.rectTransform.sizeDelta *= heldItem.rectTransform.localScale.x;
                    heldItem.rectTransform.localRotation = Quaternion.identity;
                    heldItem.rectTransform.localScale = Vector3.one;
                }
                OnColumnClicked?.Invoke(commitCol);
                // A modal may have opened between pointer-down and pointer-up.
                if (Busy || heldItem == null) return;
                heldItem.rectTransform.sizeDelta = Vector2.one * layout.HeldSize;
            }
            else if (commitCol >= 0)
                OnColumnClicked?.Invoke(commitCol);

            if (heldItem != null && holdRoot != null)
            {
                Vector3 world = heldItem.rectTransform.position;
                heldItem.rectTransform.SetParent(holdRoot, false);
                PlaceHold(heldItem.rectTransform);
                heldItem.rectTransform.position = world;
                if (Application.isPlaying && isActiveAndEnabled)
                    returnHeldRoutine = StartCoroutine(ReturnHeldSpringRoutine());
                else
                {
                    heldItem.rectTransform.anchoredPosition = Vector2.zero;
                    heldItem.rectTransform.localRotation = Quaternion.identity;
                    heldItem.rectTransform.localScale = Vector3.one;
                }
            }
        }

        public void CancelDragIfActive()
        {
            if (!isDraggingHeld && !debugDragActive && returnHeldRoutine == null) return;
            if (returnHeldRoutine != null)
            {
                StopCoroutine(returnHeldRoutine);
                returnHeldRoutine = null;
            }
            isDraggingHeld = false;
            debugDragActive = false;
            SetDragHoverColumn(-1);
            if (dragShadow != null) dragShadow.gameObject.SetActive(false);
            if (inletArrow != null) inletArrow.gameObject.SetActive(false);
            if (heldItem != null && holdRoot != null)
            {
                heldItem.rectTransform.SetParent(holdRoot, false);
                PlaceHold(heldItem.rectTransform);
                heldItem.rectTransform.localRotation = Quaternion.identity;
                heldItem.rectTransform.localScale = Vector3.one;
                AttachHeldDragHandler(heldItem);
            }
        }

        IEnumerator ReturnHeldSpringRoutine()
        {
            if (heldItem == null)
            {
                returnHeldRoutine = null;
                yield break;
            }
            RectTransform rt = heldItem.rectTransform;
            Vector2 from = rt.anchoredPosition;
            Quaternion fromRot = rt.localRotation;
            Vector3 fromScale = rt.localScale;
            float t = 0f;
            const float dur = 0.20f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                float e = SampleEase(EaseKind.OutBack, k);
                rt.anchoredPosition = Vector2.LerpUnclamped(from, Vector2.zero, e);
                rt.localRotation = Quaternion.Slerp(fromRot, Quaternion.identity, k);
                rt.localScale = Vector3.Lerp(fromScale, Vector3.one, k);
                yield return null;
            }
            if (rt != null)
            {
                rt.anchoredPosition = Vector2.zero;
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one;
                Squish(rt, 0.12f, 0.22f);
            }
            returnHeldRoutine = null;
        }

        void UpdateDragSpring()
        {
            if (!isDraggingHeld || heldItem == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            RectTransform rt = heldItem.rectTransform;
            Vector2 aim = dragTargetAnchored;
            if (dragHoverColumn >= 0 && board.CanPlay(dragHoverColumn))
                aim.x = Mathf.Lerp(aim.x, layout.X(dragHoverColumn), .32f);
            float follow = 1f - Mathf.Exp(-44f * dt);
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, aim, follow);
            float scale = previewColumn >= 0 ? layout.Size / layout.HeldSize * 1.04f : 1.04f;
            rt.localScale = Vector3.Lerp(rt.localScale, Vector3.one * scale, follow);

            // 二阶弹簧倾斜（±10°），手指横移时裙摆自然顺势摆动！
            dragVelX = Mathf.Lerp(dragVelX, 0f, dt * 10f);
            float targetAngle = Mathf.Clamp(-dragVelX * .011f, -9f, 9f);
            float accel = (targetAngle - dragAngle) * 180f - dragAngleVel * 18f;
            dragAngleVel += accel * dt;
            dragAngle = Mathf.Clamp(dragAngle + dragAngleVel * dt, -10f, 10f);
            rt.localRotation = Quaternion.Euler(0f, 0f, dragAngle);

            if (dragShadow != null && dragShadow.gameObject.activeSelf)
                dragShadow.rectTransform.anchoredPosition = rt.anchoredPosition + new Vector2(0f, -layout.Size * 0.44f);
        }

        Vector2 ScreenToBoardAnchored(Vector2 screenPos, Camera eventCam)
        {
            if (root == null) return Vector2.zero;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPos, eventCam, out Vector2 local))
                return Vector2.zero;
            return new Vector2(local.x, local.y - root.rect.yMax);
        }

        int FindHoverColumn(Vector2 boardAnchored)
        {
            if (board == null || board.ColumnCount <= 0) return -1;
            float bottomLimit = SlotPosition(0, board.ColumnHeight - 1).y - layout.Size * .8f;
            if (boardAnchored.y < bottomLimit || boardAnchored.y > -layout.RailY + 60f) return -1;
            return layout.ColumnAt(boardAnchored.x);
        }

        void SetDragHoverColumn(int col)
        {
            if (dragHoverColumn == col) return;
            int prev = dragHoverColumn;
            dragHoverColumn = col;

            if (prev >= 0 && prev < laneBacks.Count && laneBacks[prev] != null && !pickMode)
            {
                laneBacks[prev].color = LaneIdle;
                Image ph = hud != null ? hud.Hanger(prev) : null;
                if (ph != null) ph.rectTransform.localScale = Vector3.one;
            }

            bool valid = col >= 0 && board != null && col < board.ColumnCount && board.CanPlay(col);
            if (valid && col < laneBacks.Count && laneBacks[col] != null)
            {
                laneBacks[col].color = LaneDragHover;
                Image h = hud != null ? hud.Hanger(col) : null;
                if (h != null) h.rectTransform.localScale = new Vector3(1.08f, 0.88f, 1f);
            }

            Preview(col);
            if (isDraggingHeld && heldItem != null)
            {
                heldItem.transform.SetAsLastSibling();
                inletArrow.transform.SetAsLastSibling();
                exitArrow.transform.SetAsLastSibling();
            }
        }

        /// <summary>Phase 0.6 确定性验收钩子：定格手持 2.5D 裙拖拽悬停于 colIndex 上方（倾斜、软投影与挂入回手双箭头）。</summary>
        public void DebugSetDragPreview(int colIndex)
        {
            if (board == null || root == null) return;
            if (colIndex < 0 || colIndex >= board.ColumnCount || heldItem == null || board.Held == SortBoard.Empty)
            {
                CancelDragIfActive();
                return;
            }

            isDraggingHeld = false;
            debugDragActive = true;
            EnsureDragVisuals();

            Vector2 targetTop = SlotPosition(colIndex, 0);
            Vector2 dragPos = targetTop + new Vector2(layout.Size * .10f, -layout.Size * .61f);

            heldItem.rectTransform.SetParent(root, false);
            PlaceOnBoard(heldItem.rectTransform, dragPos);
            heldItem.rectTransform.sizeDelta = Vector2.one * layout.HeldSize;
            heldItem.rectTransform.localScale = Vector3.one * (layout.Size / layout.HeldSize * 1.04f);
            heldItem.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 8f);

            SetDragHoverColumn(colIndex);
            if (colIndex < pressValue.Count) pressValue[colIndex] = 1f;
            if (colIndex < laneBacks.Count && laneBacks[colIndex] != null)
                laneBacks[colIndex].color = LaneDragHover;
            Image hanger = hud != null ? hud.Hanger(colIndex) : null;
            if (hanger != null)
                hanger.rectTransform.localScale = new Vector3(1.08f, 0.88f, 1f);

            if (dragShadow != null)
            {
                dragShadow.rectTransform.sizeDelta = new Vector2(layout.Size * 1.08f, layout.Size * 0.36f);
                dragShadow.rectTransform.anchoredPosition = dragPos + new Vector2(0f, -layout.Size * 0.44f);
                dragShadow.gameObject.SetActive(true);
                dragShadow.rectTransform.SetAsLastSibling();
            }
            heldItem.rectTransform.SetAsLastSibling();
        }


        // ------------------------------------------------------------ 小动作

        void Squish(RectTransform rect, float amount, float duration = 0.34f, float delay = 0f)
        {
            if (rect == null) return;
            if (squishes.TryGetValue(rect, out Coroutine running) && running != null)
                StopCoroutine(running);
            squishes[rect] = StartCoroutine(SquishRoutine(rect, amount, duration, delay));
        }

        IEnumerator SquishRoutine(RectTransform rect, float amount, float duration, float delay)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            float t = 0f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float s = Ease.Spring(t / duration, 2.2f, 4.5f) * amount;
                rect.localScale = new Vector3(1f + s, 1f - s, 1f);
                yield return null;
            }
            if (rect != null)
            {
                rect.localScale = Vector3.one;
                squishes.Remove(rect);
            }
        }

        void StopSquish(RectTransform rect)
        {
            if (rect == null) return;
            if (squishes.TryGetValue(rect, out Coroutine running) && running != null)
                StopCoroutine(running);
            squishes.Remove(rect);
            rect.localScale = Vector3.one;
        }

        IEnumerator Hop(RectTransform rect, Vector2 home, float delay, float height, float grow, float duration)
        {
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            StopSquish(rect);
            float t = 0f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float up = Mathf.Sin(k * Mathf.PI);
                rect.anchoredPosition = home + new Vector2(0f, up * height);
                // 起跳前压扁、空中拉长、落地再压一下
                float s = k < 0.15f ? -k / 0.15f * 0.12f : k > 0.85f ? (k - 0.85f) / 0.15f * 0.1f : -up * 0.08f;
                rect.localScale = new Vector3((1f + up * grow) * (1f - s), (1f + up * grow) * (1f + s), 1f);
                yield return null;
            }
            if (rect != null)
            {
                rect.anchoredPosition = home;
                Squish(rect, 0.1f, 0.24f);
            }
        }


        Vector3 WorldOf(RectTransform parentSpace, Vector2 anchored)
        {
            Rect r = parentSpace.rect;
            Vector2 local = new Vector2(anchored.x, r.yMax + anchored.y);
            return parentSpace.TransformPoint(local);
        }

        void StopDeny()
        {
            if (denyRoutine != null)
            {
                StopCoroutine(denyRoutine);
                denyRoutine = null;
            }
            for (int i = 0; i < denyRects.Count; i++)
            {
                if (denyRects[i] == null) continue;
                denyRects[i].anchoredPosition = denyHomes[i];
                denyRects[i].localRotation = Quaternion.identity;
            }
            denyRects.Clear();
            denyHomes.Clear();
        }

        /// <summary>点了不能放的列：那列左右甩两下，手里那件摇头。</summary>
        public void Deny(int column)
        {
            if (Busy) return;
            StopDeny();
            if (column >= 0 && column < laneItems.Count)
            {
                if (pouches[column].gameObject.activeSelf)
                    denyRects.Add(pouches[column].rectTransform);
                else if (!board.IsCovered(column) && !board.IsLocked(column) && !Folding(column))
                    foreach (Image view in laneItems[column])
                        if (view != null) denyRects.Add(view.rectTransform);
                if (column < padlocks.Count && padlocks[column] != null && padlocks[column].gameObject.activeSelf)
                    denyRects.Add(padlocks[column].rectTransform);
                if (column < coverViews.Count && coverViews[column] != null && coverViews[column].gameObject.activeSelf)
                    denyRects.Add(coverViews[column].rectTransform);
            }
            foreach (RectTransform rect in denyRects)
                denyHomes.Add(rect.anchoredPosition);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            denyRoutine = StartCoroutine(DenyRoutine());
        }

        IEnumerator DenyRoutine()
        {
            float t = 0f;
            const float duration = 0.34f;
            RectTransform held = heldItem != null ? heldItem.rectTransform : null;
            while (t < duration)
            {
                t += Time.deltaTime;
                float fall = 1f - Mathf.Clamp01(t / duration);
                float wave = Mathf.Sin(t * 58f) * fall;
                for (int i = 0; i < denyRects.Count; i++)
                {
                    if (denyRects[i] == null) continue;
                    denyRects[i].anchoredPosition = denyHomes[i] + new Vector2(wave * 13f, 0f);
                }
                if (held != null)
                    held.localRotation = Quaternion.Euler(0f, 0f, wave * 14f);
                yield return null;
            }
            if (held != null)
                held.localRotation = Quaternion.identity;
            denyRoutine = null;
            StopDeny();
        }

        void SnapSolvedChrome()
        {
            for (int c = 0; c < board.ColumnCount; c++)
            {
                bool on = board.IsColumnSolved(c) && !board.IsCovered(c) && !board.IsLocked(c);
                if (!Folding(c)) SetPacked(c, on && !pickMode);
                if (bubbles[c] != null) bubbles[c].gameObject.SetActive(!on || pickMode);
                if (c < laneChecks.Count && laneChecks[c] != null)
                    laneChecks[c].transform.localScale = on ? Vector3.one : Vector3.zero;
                Image hanger = hud != null ? hud.Hanger(c) : null;
                if (hanger != null)
                    hanger.color = Color.white;
            }
        }

        // ------------------------------------------------------------ 动画

        public Coroutine PlayColumn(int column)
        {
            return StartCoroutine(PlayRoutine(column));
        }

        IEnumerator PlayRoutine(int column)
        {
            ClearPreview();
            ConfigureHints(-1);
            if (returnHeldRoutine != null) CancelDragIfActive();
            StopDeny();
            Busy = true;

            Vector2 itemSize = new Vector2(layout.Size, layout.Size);
            Vector2 holdSize = Vector2.one * layout.HeldSize;
            List<Image> views = laneItems[column];

            // 子分支 1：刚把衣服挂上挂钩、手里为空，点列只把列底那件顶到手里
            if (board.Held == SortBoard.Empty)
            {
                if (views.Count == 0)
                {
                    Busy = false;
                    yield break;
                }
                Sfx.Play(SfxId.Whoosh);
                moveCount++;
                int ejectIdx = views.Count - 1;
                Image ejected = views[ejectIdx];
                hasKeyFlightOrigin = board.HasKey(column, ejectIdx);
                keyFlightOriginWorld = ejected.rectTransform.position;
                views.RemoveAt(ejectIdx);
                board.Play(column);

                ejected.rectTransform.SetParent(holdRoot, true);
                ejected.rectTransform.SetAsLastSibling();
                Vector3 w = ejected.rectTransform.position;
                ejected.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                ejected.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                ejected.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                ejected.rectTransform.position = w;
                ejected.rectTransform.sizeDelta = itemSize;
                RectTransform ejRect = ejected.rectTransform;
                yield return RunMotions(new List<Motion>
                {
                    new Motion
                    {
                        rect = ejRect,
                        from = ejRect.anchoredPosition,
                        to = Vector2.zero,
                        sizeFrom = itemSize,
                        sizeTo = holdSize,
                        duration = 0.28f,
                        arc = -34f,
                        scale = true,
                        ease = EaseKind.OutCubic,
                        tilt = 8f,
                        stretch = true,
                        landAt = 0.82f,
                        onLand = () =>
                        {
                            Sfx.Play(SfxId.HandCatch);
                            Squish(ejRect, 0.26f, 0.36f);
                        },
                    },
                });
                idleClock = 0f;
                heldItem = ejected;
                AttachHeldDragHandler(heldItem);
                if (board.LastSettles != null && board.LastSettles.Length > 0)
                {
                    StartCoroutine(PulseHold());
                    yield return AnimateReadySettles();
                }
                SnapParcels(true);
                SnapBadges();
                if (board.LastUnlocked.Length > 0) yield return OpenLocks();
                if (board.LastOpened.Length > 0) yield return OpenCovers();
                SnapSolvedChrome();
                SnapCovers();
                SnapLocks();
                SnapGuide();
                Busy = false;
                yield break;
            }

            // 子分支 2：点的是少 1 件的列，手里补进列顶凑满，同时挂钩上的那件飞回手里
            if (views.Count < board.ColumnHeight && board.Hook != SortBoard.Empty)
            {
                Image fillIn = heldItem;
                if (fillIn == null)
                {
                    Busy = false;
                    yield break;
                }
                DetachHeldDragHandler(fillIn);
                if (fillIn.transform.parent == root) holdSize = fillIn.rectTransform.sizeDelta;
                else Sfx.Play(SfxId.FabricLift);
                heldItem = null;
                moveCount++;

                Vector3 fillWorld = fillIn.rectTransform.position;
                fillIn.rectTransform.SetParent(laneRoots[column].parent, false);
                PlaceOnBoard(fillIn.rectTransform, SlotPosition(column, 0));
                fillIn.rectTransform.position = fillWorld;
                fillIn.rectTransform.sizeDelta = holdSize;
                views.Insert(0, fillIn);
                ApplySiblingOrder(column);
                fillIn.rectTransform.SetAsLastSibling();

                Image fromHook = hookItem;
                hookItem = null;
                if (fromHook == null)
                    fromHook = SpawnItem(holdRoot, board.Hook, 122f);

                board.Play(column);

                var fillMotions = new List<Motion>();
                Vector2 topSlot = SlotPosition(column, 0);
                RectTransform fillRect = fillIn.rectTransform;
                fillMotions.Add(new Motion
                {
                    rect = fillRect,
                    from = fillRect.anchoredPosition,
                    to = topSlot,
                    sizeFrom = holdSize,
                    sizeTo = itemSize,
                    duration = 0.28f,
                    arc = 40f,
                    scale = true,
                    ease = EaseKind.OutBack,
                    tilt = -8f,
                    stretch = true,
                    landAt = 0.75f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.HangerClip);
                        if (!board.IsColumnSolved(column)) WxBridge.Vibrate(WxBridge.Buzz.Light);
                        Squish(fillRect, 0.22f, 0.34f);
                    },
                });
                for (int r = 1; r < views.Count; r++)
                {
                    RectTransform rRect = views[r].rectTransform;
                    fillMotions.Add(new Motion
                    {
                        rect = rRect,
                        from = rRect.anchoredPosition,
                        to = SlotPosition(column, r),
                        delay = 0.105f + r * 0.010f,
                        duration = 0.15f,
                        ease = EaseKind.OutBack,
                    });
                }

                Vector3 hw = fromHook.rectTransform.position;
                fromHook.rectTransform.SetParent(holdRoot, true);
                fromHook.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                fromHook.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                fromHook.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                fromHook.rectTransform.position = hw;
                RectTransform fhRect = fromHook.rectTransform;
                fillMotions.Add(new Motion
                {
                    rect = fhRect,
                    from = fhRect.anchoredPosition,
                    to = Vector2.zero,
                    sizeFrom = new Vector2(122f, 122f),
                    sizeTo = holdSize,
                    delay = 0.12f,
                    duration = 0.26f,
                    arc = 36f,
                    scale = true,
                    ease = EaseKind.OutCubic,
                    landAt = 0.85f,
                    onLand = () => Sfx.Play(SfxId.HandCatch),
                });

                yield return RunMotions(fillMotions);
                idleClock = 0f;
                heldItem = fromHook;
                AttachHeldDragHandler(heldItem);
                if (board.LastSettles != null && board.LastSettles.Length > 0)
                {
                    StartCoroutine(PulseHold());
                    yield return AnimateReadySettles();
                }
                SnapParcels(true);
                SnapBadges();
                if (board.IsColumnSolved(column))
                    Celebrate(column);
                if (board.LastOpened.Length > 0) yield return OpenCovers();
                SnapSolvedChrome();
                SnapCovers();
                SnapLocks();
                SnapGuide();
                Busy = false;
                yield break;
            }

            Image incoming = heldItem;
            if (incoming == null)
            {
                Busy = false;
                yield break;
            }
            shifting = true;
            StopSquish(incoming.rectTransform);
            bool dragged = incoming.transform.parent == root;
            if (dragged) holdSize = incoming.rectTransform.sizeDelta;
            DetachHeldDragHandler(incoming);
            if (!dragged) Sfx.Play(SfxId.FabricLift);
            heldItem = null;
            moveCount++;

            Vector3 incomingWorld = incoming.rectTransform.position;
            incoming.rectTransform.SetParent(laneRoots[column].parent, false);
            PlaceOnBoard(incoming.rectTransform, SlotPosition(column, 0));
            incoming.rectTransform.position = incomingWorld;
            incoming.rectTransform.sizeDelta = holdSize;
            incoming.rectTransform.SetAsLastSibling();
            views.Insert(0, incoming);

            int outIdx = views.Count - 1;
            Image outgoing = views[outIdx];
            // 注意 views 已 Insert(0, incoming)，原列底索引是 outIdx - 1
            hasKeyFlightOrigin = board.HasKey(column, Mathf.Max(0, outIdx - 1));
            keyFlightOriginWorld = outgoing.rectTransform.position;
            views.RemoveAt(outIdx);
            ApplySiblingOrder(column);
            incoming.rectTransform.SetAsLastSibling();

            board.Play(column);

            var motions = new List<Motion>();

            Vector2 landing = SlotPosition(column, 0);
            RectTransform incomingRect = incoming.rectTransform;
            Image targetHanger = hud != null ? hud.Hanger(column) : null;
            bool near = dragged && Vector2.Distance(incomingRect.anchoredPosition, landing) < layout.Size;
            bool completes = board.IsColumnSolved(column);
            float spinSign = landing.x >= incomingRect.anchoredPosition.x ? -1f : 1f;
            motions.Add(new Motion
            {
                rect = incomingRect,
                from = incomingRect.anchoredPosition,
                to = landing,
                sizeFrom = holdSize,
                sizeTo = itemSize,
                delay = 0f,
                duration = near ? .105f : .17f,
                arc = near ? 9f : 48f,
                scale = true,
                ease = EaseKind.OutQuad,
                tilt = -8f * spinSign,
                stretch = true,
                landAt = 0.88f,
                onLand = () =>
                {
                    Sfx.Play(SfxId.HangerClip);
                    if (fx != null)
                    {
                        fx.RingWave(incomingRect.position, layout.Size * 1.1f, new Color(1, .91f, .54f, .68f), .19f);
                        fx.Puff(incomingRect.position, layout.Size * 0.88f);
                    }
                    if (!completes) WxBridge.Vibrate(WxBridge.Buzz.Light);
                    Squish(incomingRect, .11f, .21f);
                    if (targetHanger != null)
                        Squish(targetHanger.rectTransform, 0.10f, 0.22f);
                },
            });

            for (int r = 1; r < views.Count; r++)
            {
                RectTransform rect = views[r].rectTransform;
                float ripple = Mathf.Lerp(0.075f, 0.035f, r / Mathf.Max(1f, views.Count - 1f));
                motions.Add(new Motion
                {
                    rect = rect,
                    from = rect.anchoredPosition,
                    to = SlotPosition(column, r),
                    delay = (near ? .02f : .063f) + r * .013f,
                    duration = .115f,
                    arc = 0f,
                    ease = EaseKind.OutBack,
                    onLand = () => Squish(rect, ripple, 0.26f),
                });
            }

            outgoing.rectTransform.SetParent(holdRoot, true);
            outgoing.rectTransform.SetAsLastSibling();
            Vector3 world = outgoing.rectTransform.position;
            outgoing.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            outgoing.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            outgoing.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            outgoing.rectTransform.position = world;
            outgoing.rectTransform.sizeDelta = itemSize;
            RectTransform outgoingRect = outgoing.rectTransform;
            motions.Add(new Motion
            {
                rect = outgoingRect,
                from = outgoingRect.anchoredPosition,
                to = Vector2.zero,
                sizeFrom = itemSize,
                sizeTo = holdSize,
                delay = near ? .05f : .088f,
                duration = .16f,
                arc = 42f,
                scale = true,
                ease = EaseKind.OutCubic,
                tilt = 8f * spinSign,
                stretch = true,
                landAt = 0.82f,
                onLand = () =>
                {
                    if (!completes)
                    {
                        Sfx.Play(SfxId.HandCatch);
                        if (fx != null) fx.Sparkles(holdRoot.position, 3, layout.Size * .85f, 28f);
                    }
                    Squish(outgoingRect, .08f, .15f);
                },
            });

            yield return RunMotions(motions);
            idleClock = 0f;

            heldItem = outgoing;
            AttachHeldDragHandler(heldItem);
            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                StartCoroutine(PulseHold());
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();

            shifting = CanBufferTap = false;
            if (board.IsColumnSolved(column))
                Celebrate(column);
            if (board.LastUnlocked.Length > 0) yield return OpenLocks();
            if (board.LastOpened.Length > 0) yield return OpenCovers();

            SnapSolvedChrome();
            SnapCovers();
            SnapLocks();
            SnapGuide();
            Busy = false;
        }

        public Coroutine PlayHook()
        {
            return StartCoroutine(HookRoutine());
        }

        IEnumerator HookRoutine()
        {
            if (board == null || !board.CanUseHook || hookRoot == null) yield break;
            StopDeny();
            ClearPreview();
            Busy = true;
            Sfx.Play(SfxId.Swap);

            Vector2 holdSize = Vector2.one * layout.HeldSize;
            Vector2 hookSize = new Vector2(122f, 122f);
            var motions = new List<Motion>();

            Image prevHeld = heldItem;
            Image prevHook = hookItem;
            heldItem = null;
            hookItem = null;

            board.UseHook();

            if (prevHeld != null)
            {
                DetachHeldDragHandler(prevHeld);
                Vector3 w = prevHeld.rectTransform.position;
                prevHeld.rectTransform.SetParent(hookRoot, true);
                prevHeld.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                prevHeld.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                prevHeld.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                prevHeld.rectTransform.position = w;
                if (hud != null && hud.hookAdPill != null)
                    hud.hookAdPill.transform.SetAsLastSibling();
                RectTransform r = prevHeld.rectTransform;
                motions.Add(new Motion
                {
                    rect = r,
                    from = r.anchoredPosition,
                    to = new Vector2(0f, 16f),
                    sizeFrom = holdSize,
                    sizeTo = hookSize,
                    duration = 0.24f,
                    arc = 42f,
                    scale = true,
                    ease = EaseKind.OutBack,
                });
                hookItem = prevHeld;
            }

            if (prevHook != null)
            {
                Vector3 w = prevHook.rectTransform.position;
                prevHook.rectTransform.SetParent(holdRoot, true);
                prevHook.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
                prevHook.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                prevHook.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                prevHook.rectTransform.position = w;
                RectTransform r = prevHook.rectTransform;
                motions.Add(new Motion
                {
                    rect = r,
                    from = r.anchoredPosition,
                    to = Vector2.zero,
                    sizeFrom = hookSize,
                    sizeTo = holdSize,
                    duration = 0.24f,
                    arc = 42f,
                    scale = true,
                    ease = EaseKind.OutCubic,
                });
                heldItem = prevHook;
                AttachHeldDragHandler(heldItem);
            }

            if (motions.Count > 0)
                yield return RunMotions(motions);
            idleClock = 0f;

            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                StartCoroutine(PulseHold());
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();
            SnapSolvedChrome();
            SnapCovers();
            SnapLocks();
            SnapGuide();
            Busy = false;
        }

        public Coroutine PlaySwap(int column, int row)
        {
            return StartCoroutine(SwapRoutine(column, row));
        }

        IEnumerator SwapRoutine(int column, int row)
        {
            ClearPreview();
            ConfigureHints(-1);
            SetPacked(column, false);
            Busy = true;
            List<Image> views = laneItems[column];
            Image incoming = heldItem;
            if (incoming == null || row < 0 || row >= views.Count)
            {
                Busy = false;
                yield break;
            }
            StopDeny();
            DetachHeldDragHandler(incoming);
            Image outgoing = views[row];
            heldItem = null;
            moveCount++;
            Sfx.Play(SfxId.Swap);
            Sfx.Play(SfxId.Whoosh);

            board.Swap(column, row);

            Vector2 itemSize = new Vector2(layout.Size, layout.Size);
            Vector2 holdSize = Vector2.one * layout.HeldSize;

            Vector3 world = incoming.rectTransform.position;
            incoming.rectTransform.SetParent(laneRoots[column].parent, false);
            PlaceOnBoard(incoming.rectTransform, SlotPosition(column, row));
            incoming.rectTransform.position = world;
            views[row] = incoming;
            ApplySiblingOrder(column);

            world = outgoing.rectTransform.position;
            outgoing.rectTransform.SetParent(holdRoot, true);
            PlaceHold(outgoing.rectTransform);
            outgoing.rectTransform.position = world;
            outgoing.rectTransform.SetAsLastSibling();

            RectTransform inRect = incoming.rectTransform;
            RectTransform outRect = outgoing.rectTransform;
            Vector2 slot = SlotPosition(column, row);
            var motions = new List<Motion>
            {
                new Motion
                {
                    rect = inRect,
                    from = inRect.anchoredPosition,
                    to = slot,
                    sizeFrom = holdSize,
                    sizeTo = itemSize,
                    duration = 0.32f,
                    arc = 60f,
                    scale = true,
                    ease = EaseKind.OutBack,
                    tilt = 8f,
                    stretch = true,
                    landAt = 0.88f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.HangerClip);
                        WxBridge.Vibrate(WxBridge.Buzz.Light);
                        Squish(inRect, 0.24f, 0.36f);
                        if (fx != null) fx.Puff(WorldOf(root, slot), layout.Size);
                    },
                },
                new Motion
                {
                    rect = outRect,
                    from = outRect.anchoredPosition,
                    to = Vector2.zero,
                    sizeFrom = itemSize,
                    sizeTo = holdSize,
                    delay = 0.04f,
                    duration = 0.32f,
                    arc = 60f,
                    scale = true,
                    ease = EaseKind.OutCubic,
                    tilt = -8f,
                    stretch = true,
                    landAt = 0.82f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.HandCatch);
                        Squish(outRect, 0.11f, 0.21f);
                        if (fx != null)
                            fx.RingWave(holdRoot.position, layout.Size * 1.4f, new Color(1f, 1f, 1f, 0.8f), 0.32f);
                    },
                },
            };
            yield return RunMotions(motions);
            idleClock = 0f;

            heldItem = outgoing;
            AttachHeldDragHandler(heldItem);
            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                StartCoroutine(PulseHold());
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();
            if (board.IsColumnSolved(column))
                Celebrate(column);
            if (board.LastOpened.Length > 0) yield return OpenCovers();

            SnapSolvedChrome();
            SnapCovers();
            SnapLocks();
            Busy = false;
        }

        IEnumerator PulseHold()
        {
            if (heldItem == null) yield break;
            RectTransform rect = heldItem.rectTransform;
            StopSquish(rect);
            float t = 0f;
            const float duration = .12f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float pulse = 1f + Mathf.Sin(k * Mathf.PI) * .07f;
                rect.localScale = Vector3.one * pulse;
                yield return null;
            }
            rect.localScale = Vector3.one;
        }

        IEnumerator AnimateReadySettles()
        {
            SortBoard.Settle[] settles = board.LastSettles;
            if (settles == null || settles.Length == 0) yield break;

            var motions = new List<Motion>();
            for (int i = 0; i < settles.Length; i++)
            {
                SortBoard.Settle settle = settles[i];
                CollectSettleMotions(settle.Column, settle.FromIndex, motions);
                StartCoroutine(FlashLane(settle.Column));
            }

            if (motions.Count == 0) yield break;
            yield return RunMotions(motions, true);
        }

        void CollectSettleMotions(int column, int oddIndex, List<Motion> motions)
        {
            if (column < 0 || column >= laneItems.Count) return;
            List<Image> views = laneItems[column];
            if (oddIndex < 0 || oddIndex >= views.Count) return;

            Image odd = views[oddIndex];
            views.RemoveAt(oddIndex);
            views.Add(odd);
            ApplySiblingOrder(column);
            odd.rectTransform.SetAsLastSibling();

            for (int r = oddIndex; r < views.Count; r++)
            {
                bool isOdd = r == views.Count - 1;
                RectTransform rect = views[r].rectTransform;
                Vector2 to = SlotPosition(column, r);
                motions.Add(new Motion
                {
                    rect = rect,
                    from = rect.anchoredPosition,
                    to = to,
                    delay = isOdd ? 0f : .012f + r * .004f,
                    duration = isOdd ? .155f : .106f,
                    arc = isOdd ? Mathf.Min(52f, layout.Pitch * .32f) : 0f,
                    ease = isOdd ? EaseKind.OutBack : EaseKind.OutQuad,
                    tilt = isOdd ? 8f : 0f,
                    landAt = isOdd ? 0.75f : 1f,
                    onLand = isOdd
                        ? (System.Action)(() =>
                        {
                            Sfx.Play(SfxId.HangerClip);
                            Squish(rect, .09f, .18f);
                            if (fx != null) fx.Puff(WorldOf(root, to), layout.Size * 0.8f);
                        })
                        : () => Squish(rect, 0.08f, 0.24f),
                });
            }
        }

        IEnumerator FlashLane(int column)
        {
            if (column < 0 || column >= laneWashes.Count) yield break;
            Image wash = laneWashes[column];
            if (wash == null || board.IsColumnSolved(column)) yield break;

            Color peek = new Color(.53f, .9f, 1f, .27f);
            Color clear = new Color(1f, 1f, 1f, 0f);
            float t = 0f;
            const float duration = 0.42f;
            while (t < duration && wash != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                wash.color = Color.Lerp(peek, clear, k);
                yield return null;
            }
            if (wash != null) wash.color = clear;
        }

        /// <summary>开局从上往下依次落位，最后手持裙弹出。</summary>
        public Coroutine PlayDealIn(float startDelay = 0f)
        {
            StopDeny();
            return StartCoroutine(DealInRoutine(startDelay));
        }

        IEnumerator DealInRoutine(float startDelay)
        {
            Busy = true;
            // One timeline for the entire rack. Even a slow frame samples the same pose.
            int columns = laneItems.Count;
            float lead = columns > 1 ? .15f / (columns - 1) : 0f;
            float rowDelay = .135f / Mathf.Max(1, board.ColumnHeight - 1);
            bool started = false, caught = false;
            for (float time = -startDelay; ; time += Time.deltaTime)
            {
                if (!started && time >= 0f)
                {
                    started = true;
                    Sfx.Play(SfxId.Rail);
                }
                for (int c = 0; c < columns; c++)
                {
                    float side = (c * 2f + 1 - columns) / Mathf.Max(1, columns - 1);
                    float local = time - c * lead;
                    var hanger = hud != null ? hud.Hanger(c) : null;
                    if (hanger != null)
                    {
                        float h = Mathf.Clamp01(local / .42f);
                        hanger.rectTransform.localRotation = Quaternion.Euler(0, 0,
                            6f * Mathf.Sin(h * Mathf.PI * 2) * (1 - h));
                    }
                    var items = laneItems[c];
                    for (int r = 0; r < items.Count; r++)
                    {
                        if (items[r] == null) continue;
                        var rect = items[r].rectTransform;
                        float t = Mathf.Clamp01((local - r * rowDelay) / .36f);
                        float fall = 1 - Ease.OutBack(t, 1.5f);
                        float hit = Mathf.Sin(Mathf.PI * Mathf.Clamp01((t - .34f) / .48f));
                        float size = Ease.OutBack(Mathf.Clamp01(t / .78f), 1.12f);
                        float swing = Mathf.Sin(2 * Mathf.PI * t) * (1 - t);
                        rect.anchoredPosition = SlotPosition(c, r) +
                            layout.Size * new Vector2(-.12f * side * fall + .035f * swing, .72f * fall);
                        rect.localScale = new Vector3(size * (1 + .055f * hit), size * (1 - .075f * hit), 1);
                        rect.localRotation = Quaternion.Euler(0, 0, (side * 6 - 5) * swing);
                    }
                }
                if (heldItem != null)
                {
                    float k = Mathf.Clamp01((time - .34f) / .31f);
                    heldItem.rectTransform.localScale = Vector3.one * Ease.OutBack(k, 1.85f);
                    if (!caught && k >= .52f)
                    {
                        caught = true;
                        Sfx.Play(SfxId.HandCatch);
                        if (fx != null && holdRoot != null) fx.Sparkles(holdRoot.position, 6, 260f, 40f);
                    }
                }
                if (time >= .65f) break;
                yield return null;
            }
            Busy = false;
        }

        /// <summary>
        /// 全部叠好后的收尾：每列从左到右依次跳一下、勾再弹一次，
        /// 然后礼炮彩纸、大横幅和过关和弦一起上。
        /// </summary>
        public IEnumerator Finale(string banner, bool showBanner = true)
        {
            Busy = true;
            yield return new WaitForSeconds(.74f);
            for (int c = 0; c < laneItems.Count; c++)
            {
                if (pouches[c].gameObject.activeSelf)
                    Squish(pouches[c].rectTransform, .09f, .23f);
                Image check = c < laneChecks.Count ? laneChecks[c] : null;
                if (check != null)
                {
                    StartCoroutine(PopReveal(check.rectTransform));
                    if (fx != null)
                        fx.Sparkles(check.rectTransform.position, 5, 300f, 40f);
                }
                yield return new WaitForSeconds(.045f);
            }

            ResetCelebration();
            Sfx.Play(SfxId.Finale);
            WxBridge.Vibrate(WxBridge.Buzz.Heavy);
            if (!showBanner)
            {
                Busy = false;
                yield break;
            }
            Sfx.Play(SfxId.Confetti);
            if (fx != null)
            {
                Rect area = fx.Layer.rect;
                Vector3 left = fx.Layer.TransformPoint(new Vector3(area.xMin + 40f, area.yMin + 260f, 0f));
                Vector3 right = fx.Layer.TransformPoint(new Vector3(area.xMax - 40f, area.yMin + 260f, 0f));
                fx.Confetti(left, 20, 2000f, 0.25f, 68f);
                fx.Confetti(right, 20, 2000f, 0.25f, 112f);
                ResetCelebration();
                yield return fx.Banner(banner, .68f, Ui3DKits.GetSprite("soft_ribbon"));
            }
            else
                yield return new WaitForSeconds(1f);
            Busy = false;
        }

        IEnumerator RunMotions(List<Motion> motions, bool settling = false)
        {
            float longest = 0f;
            for (int i = 0; i < motions.Count; i++)
                longest = Mathf.Max(longest, motions[i].delay + motions[i].duration);

            // Only a normal shift may accept another tap, and only during its last motion.
            bool buffer = shifting && (settling || board.LastSettles.Length == 0)
                && board.LastUnlocked.Length == 0 && board.LastOpened.Length == 0
                && !board.IsWin() && !board.OutOfMoves && !board.AlarmRang;
            var landed = new bool[motions.Count];
            float trailTime = 0f;
            float t = 0f;
            while (t < longest)
            {
                t += Time.deltaTime;
                CanBufferTap = buffer && longest - t <= .09f;
                for (int i = 0; i < motions.Count; i++)
                {
                    Motion m = motions[i];
                    ApplyMotion(m, t);
                    if (i == 0 && shifting && !settling && fx != null && t >= trailTime &&
                        t < m.duration * .86f && m.rect != null && (m.to - m.from).sqrMagnitude > 42000f)
                    {
                        fx.Silk(m.rect.position, layout.Size * .44f, true);
                        trailTime = t + .022f;
                    }
                    float k = m.duration <= 0f ? 1f : (t - m.delay) / m.duration;
                    float landAt = m.landAt > 0f ? m.landAt : 1f;
                    if (!landed[i] && k >= landAt)
                    {
                        landed[i] = true;
                        m.onLand?.Invoke();
                    }
                }
                if (t < longest) yield return null;
            }

            for (int i = 0; i < motions.Count; i++)
            {
                Motion m = motions[i];
                if (m.rect == null) continue;
                if (!landed[i])
                    m.onLand?.Invoke();
                m.rect.anchoredPosition = m.to;
                if (m.scale)
                    m.rect.sizeDelta = m.sizeTo;
                if (Mathf.Abs(m.tilt) > 0.01f)
                    m.rect.localRotation = Quaternion.identity;
                if ((m.stretch || Mathf.Abs(m.tilt) > 0.01f) && !squishes.ContainsKey(m.rect))
                    m.rect.localScale = Vector3.one;
            }
        }

        static void ApplyMotion(Motion m, float time)
        {
            if (m.rect == null) return;
            float local = time - m.delay;
            if (local < 0f) return;
            float k = m.duration <= 0f ? 1f : Mathf.Clamp01(local / m.duration);
            float e = SampleEase(m.ease, k);
            float landAt = m.landAt > 0f ? m.landAt : 1f;
            float stretch = (m.stretch && k < landAt) ? Mathf.Sin(k / landAt * Mathf.PI) * 0.065f : 0f;

            if (k < landAt && (m.stretch || m.tilt != 0f))
            {
                float bank = Mathf.Sin(k / landAt * Mathf.PI) * m.tilt;
                m.rect.localRotation = Quaternion.Euler(0f, 0f, bank);
                m.rect.localScale = new Vector3(1f - stretch * .45f, 1f + stretch, 1f);
            }
            else if (m.tilt != 0f)
                m.rect.localRotation = Quaternion.identity;
            Vector2 p = Vector2.LerpUnclamped(m.from, m.to, e);
            if (Mathf.Abs(m.arc) > 0.01f)
            {
                Vector2 dir = m.to - m.from;
                Vector2 n = new Vector2(-dir.y, dir.x);
                if (n.sqrMagnitude > 0.01f)
                    n.Normalize();
                p += n * (Mathf.Sin(k * Mathf.PI) * m.arc);
            }
            m.rect.anchoredPosition = p;
            if (m.scale)
                m.rect.sizeDelta = Vector2.Lerp(m.sizeFrom, m.sizeTo, e);
        }

        static float SampleEase(EaseKind ease, float k)
        {
            if (ease == EaseKind.OutBack)
            {
                const float s = 1.35f;
                k -= 1f;
                return k * k * ((s + 1f) * k + s) + 1f;
            }
            if (ease == EaseKind.OutQuad)
                return 1f - (1f - k) * (1f - k);
            return 1f - Mathf.Pow(1f - k, 3f);
        }
    }
}
