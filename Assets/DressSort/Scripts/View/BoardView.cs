using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 棋盘的渲染与动画。只负责把 SortBoard 的状态画出来，规则判断都在 SortBoard 里。
    ///
    /// 叠放约定：同一列里越靠下的越靠前，所以最下面那件（下一个会被顶出来的）
    /// 压在它上面那件的裙摆之上，视觉上就能看出"下一个出来的是它"。
    /// </summary>
    public class BoardView : MonoBehaviour
    {
        public struct Layout
        {
            public float itemSize;
            public float overlap;
        }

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
            /// <summary>飞行途中转的总角度，360 就是翻一整圈。</summary>
            public float spin;
            /// <summary>飞到一半时顺着飞行方向拉长一点。</summary>
            public bool stretch;
            /// <summary>飞的时候身后留几道残影。</summary>
            public bool trail;
            /// <summary>走到这个进度算「落地」，触发 onLand。默认 1。</summary>
            public float landAt;
            public System.Action onLand;
        }

        public static BoardView Active { get; private set; }

        Layout layout;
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
        readonly List<List<Image>> laneSparkles = new List<List<Image>>();
        readonly List<RectTransform> urgentAlarms = new List<RectTransform>();
        float sparkleClock;
        Image heldItem;
        Image hookItem;
        RectTransform guideTag;
        Text guideText;
        int guideColumn = -1;
        bool verboseEjectHint;

        // 双模交互（点列直入 + 长按手持裙平滑拖拽）零 GC 状态与视觉池
        Image dragShadow;
        Image dragGhost;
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
        readonly List<GameObject> debugFxObjects = new List<GameObject>();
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
        static readonly Color LockWash = new Color(1f, 0.82f, 0.28f, 0.42f);
        static readonly Color KeyFallback = new Color32(0xF2, 0xC2, 0x3A, 0xFF);
        static readonly Color AlarmFallback = new Color32(0xF0, 0x5A, 0x5E, 0xFF);
        static readonly Color AlarmUrgent = new Color32(0xE8, 0x2E, 0x3A, 0xFF);

        static readonly Color SolvedWash = new Color(1f, 1f, 1f, 0.34f);
        static readonly Color LaneIdle = new Color(1f, 1f, 1f, 0.34f);
        static readonly Color LanePick = new Color(1f, 0.82f, 0.86f, 0.78f);
        static readonly Color LanePress = new Color(1f, 1f, 1f, 0.72f);
        static readonly Color LaneDragHover = new Color(0.84f, 0.99f, 0.91f, 0.82f);
        static readonly Color MintRing = new Color32(0x7F, 0xE0, 0xB8, 0xFF);
        static readonly Color GoldRing = new Color32(0xFF, 0xD3, 0x4E, 0xFF);

        static readonly string[] ComboWords = { "好看！", "精彩！", "太好了！", "绝了！" };
        static readonly Color[] ComboColors =
        {
            new Color32(0xFF, 0x7A, 0x9C, 0xFF),
            new Color32(0xFF, 0xA2, 0x3A, 0xFF),
            new Color32(0xB0, 0x6C, 0xFF, 0xFF),
            new Color32(0xFF, 0x4D, 0x5E, 0xFF),
        };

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

        public bool Busy { get; private set; }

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
                if (owner != null) owner.pressedColumn = column;
            }

            public void OnPointerUp(UnityEngine.EventSystems.PointerEventData data) => Release();
            public void OnPointerExit(UnityEngine.EventSystems.PointerEventData data) => Release();

            void Release()
            {
                if (owner != null && owner.pressedColumn == column) owner.pressedColumn = -1;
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
                pickMode = value;
                for (int i = 0; i < laneBacks.Count; i++)
                {
                    if (laneBacks[i] != null)
                        laneBacks[i].color = value ? LanePick : LaneIdle;
                }
            }
        }

        public static BoardView Create(Transform parent, Layout layout)
        {
            var existing = parent.GetComponent<BoardView>();
            if (existing != null)
            {
                existing.layout = layout;
                existing.root = parent as RectTransform;
                Active = existing;
                return existing;
            }

            var view = parent.gameObject.AddComponent<BoardView>();
            view.root = parent as RectTransform;
            view.layout = layout;
            Active = view;
            return view;
        }

        public void RenderNow()
        {
            // 供 App.FlushRender3D 离线双分辨率截图同步调用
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
            int myBind = ++bindSerial;
            CancelDragIfActive();
            ClearDebugFx();
            this.board = board;
            this.palette = palette;
            this.mystery = mystery;
            this.solvedMark = solvedMark;
            if (board != null)
            {
                float pitch = 920f / Mathf.Max(1, board.ColumnCount);
                // 对齐动物收纳那类竖列：棋子明显小于列距，列间留出缝。列多时宁可挨紧也别缩太小。
                float size = Mathf.Max(pitch * 0.74f, Mathf.Min(120f, pitch * 0.95f));
                float tallest = MaxStackHeight / (layout.overlap * (board.ColumnHeight - 1) + 1f);
                layout.itemSize = Mathf.Min(152f, size, tallest);
            }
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

        void RefreshWave2SpritesInPlace()
        {
            if (board == null || palette == null) return;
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

        /// <summary>挂杆下面到手里那件上沿之间，留给一整列的高度。</summary>
        const float MaxStackHeight = 780f;

        float LaneHeight => layout.itemSize * layout.overlap * (board.ColumnHeight - 1)
            + layout.itemSize;

        void BuildLanes()
        {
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
            laneSparkles.Clear();
            laneBacks.Clear();
            laneTaps.Clear();
            pressValue.Clear();
            pressedColumn = -1;
            coverViews.Clear();
            coverCounts.Clear();

            for (int c = 0; c < board.ColumnCount; c++)
            {
                Image hanger = hud != null ? hud.Hanger(c) : null;
                float x = hanger != null ? hanger.rectTransform.anchoredPosition.x : LaneXFallback(c);
                float hangerTop = hanger != null ? hanger.rectTransform.anchoredPosition.y : -GameHud.RodFromTop;
                float hangerH = hanger != null ? hanger.rectTransform.sizeDelta.y : GameHud.HangerHeight;
                float washTop = hangerTop - GameHud.RodClearance;
                float washBottom = hangerTop - hangerH - LaneHeight - 12f;
                float washH = Mathf.Max(80f, washTop - washBottom);
                float laneHeight = hangerH + LaneHeight;

                Image back = UiKit.Slice(root, "LaneBack_" + c, UiKit.Rounded,
                    new Vector2(0.5f, 1f), new Vector2(x, (washTop + washBottom) * 0.5f),
                    new Vector2(layout.itemSize + 18f, washH + 6f), pickMode ? LanePick : LaneIdle);
                back.pixelsPerUnitMultiplier = 0.4f;
                back.raycastTarget = false;
                back.transform.SetSiblingIndex(0);
                laneBacks.Add(back);

                Sprite washSprite = hud != null ? hud.laneSolved : null;
                if (washSprite != null)
                {
                    Image wash = UiKit.Slice(root, "Wash_" + c, washSprite, new Vector2(0.5f, 1f),
                        new Vector2(x, (washTop + washBottom) * 0.5f),
                        new Vector2(layout.itemSize + 12f, washH),
                        new Color(1f, 1f, 1f, 0f));
                    wash.raycastTarget = false;
                    wash.transform.SetSiblingIndex(back.transform.GetSiblingIndex() + 1);
                    laneWashes.Add(wash);
                }
                else
                    laneWashes.Add(null);

                Sprite checkSprite = hud != null && hud.checkSolved != null
                    ? hud.checkSolved
                    : solvedMark;
                if (checkSprite != null)
                {
                    Image check = UiKit.Icon(root, "Check_" + c, checkSprite, new Vector2(0.5f, 1f),
                        new Vector2(x, washTop + 8f), new Vector2(96f, 96f));
                    check.preserveAspect = true;
                    check.raycastTarget = false;
                    check.transform.localScale = Vector3.zero;
                    laneChecks.Add(check);
                }
                else
                    laneChecks.Add(null);
                laneSparkles.Add(new List<Image>());

                int index = c;
                Button hit = UiKit.HitArea(root, "Lane_" + c, new Vector2(0.5f, 1f),
                    new Vector2(x, hangerTop - laneHeight * 0.5f),
                    new Vector2(Mathf.Max(GameHud.HangerWidth, layout.itemSize) + 12f, laneHeight),
                    () => OnLaneClicked(index));
                LaneTap tap = hit.gameObject.AddComponent<LaneTap>();
                tap.owner = this;
                tap.column = c;
                laneTaps.Add(tap);
                pressValue.Add(0f);
                laneRoots.Add(hit.transform as RectTransform);
                laneItems.Add(new List<Image>());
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

        public void ConfigureHints(int guideCol, bool showVerboseEject)
        {
            guideColumn = guideCol;
            verboseEjectHint = showVerboseEject;
            SnapBottomHints();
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
            float w = layout.itemSize + 24f;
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

            float w = layout.itemSize + 18f;
            Image wash = UiKit.Slice(root, "Lock_" + column, UiKit.Rounded, new Vector2(0.5f, 1f),
                new Vector2(x, (top + bottom) * 0.5f), new Vector2(w, top - bottom + 6f), LockWash);
            wash.pixelsPerUnitMultiplier = 0.4f;
            wash.raycastTarget = false;
            wash.transform.SetSiblingIndex(laneBacks[column].transform.GetSiblingIndex() + 1);

            Sprite sprite = BoardDress25DCache.ResolveProp("prop_gold_lock", hud != null ? hud.lockSprite : null);
            float size = Mathf.Min(114f, w * 0.90f);
            Image padlock = UiKit.Icon(root, "Padlock_" + column, sprite, new Vector2(0.5f, 1f),
                new Vector2(x, top - size * 0.42f), new Vector2(size, size));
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

            float pitch = 920f / Mathf.Max(1, board.ColumnCount);
            float size = Mathf.Min(116f, pitch * 0.86f);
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
                Sprite keySp = BoardDress25DCache.ResolveProp("prop_wing_key", hud != null ? hud.keySprite : null);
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
            float size = layout.itemSize;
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
            Sprite sprite = BoardDress25DCache.ResolveProp("prop_wing_key", hud != null ? hud.keySprite : null);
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
            key.rectTransform.anchoredPosition = new Vector2(-size * 0.27f, size * 0.13f);
            key.rectTransform.sizeDelta = new Vector2(size * 0.56f, size * 0.56f);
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
            Sprite sprite = BoardDress25DCache.ResolveProp("prop_retro_alarm", hud != null ? hud.alarmSprite : null);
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
            float s = size * 0.66f;
            alarm.rectTransform.anchoredPosition = new Vector2(size * 0.23f, size * 0.10f);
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
                        Sprite parcel = BoardDress25DCache.ResolveProp("prop_mystery_box", hud != null ? hud.parcelSprite : null);
                        view.sprite = parcel != null ? parcel : UiKit.Rounded;
                        view.color = parcel != null ? Color.white : ParcelFallback;
                        view.name = "Parcel";
                        continue;
                    }
                    if (!wasWrapped) continue;
                    view.sprite = SpriteFor(types[r]);
                    view.color = Color.white;
                    view.name = "Item";
                    if (animate)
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
            if (!pickMode || OnItemClicked == null)
            {
                OnColumnClicked?.Invoke(column);
                return;
            }
            OnItemClicked(column, RowAt(column));
        }

        /// <summary>
        /// 同列越靠下的压在上面，所以第 r 件露出来的只有它顶边往下一个叠放步长那一截，
        /// 最下面那件整件可点。
        /// </summary>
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
            float stackTop = SlotPosition(column, 0).y + layout.itemSize * 0.5f;
            float step = layout.itemSize * layout.overlap;
            int row = Mathf.FloorToInt((stackTop - y) / step);
            return Mathf.Clamp(row, 0, count - 1);
        }

        float LaneXFallback(int column)
        {
            float pitch = 920f / Mathf.Max(1, board.ColumnCount);
            return (column - (board.ColumnCount - 1) * 0.5f) * pitch;
        }

        Vector2 SlotPosition(int column, int row)
        {
            Image hanger = hud != null ? hud.Hanger(column) : null;
            float x = hanger != null ? hanger.rectTransform.anchoredPosition.x : LaneXFallback(column);
            float stackTop = hanger != null
                ? hanger.rectTransform.anchoredPosition.y - hanger.rectTransform.sizeDelta.y
                : -GameHud.RodFromTop - GameHud.HangerHeight;
            float step = layout.itemSize * layout.overlap;
            return new Vector2(x, stackTop - layout.itemSize * 0.5f - row * step);
        }

        // ------------------------------------------------------------ 渲染

        Sprite SpriteFor(int type)
        {
            if (type == board.MysteryIndex)
                return BoardDress25DCache.ResolveProp("prop_mystery_box", mystery != null ? mystery.ResolveIcon() : null);
            return type >= 0 && type < palette.Count ? palette[type].ResolveIcon() : null;
        }

        Image SpawnItem(Transform parent, int type, float size)
        {
            Sprite sp = SpriteFor(type);
            var image = UiKit.Icon(parent, "Item", sp, new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(size, size));
            image.preserveAspect = true;
            image.raycastTarget = false;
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
            CancelDragIfActive();
            ClearDebugFx();
            StopDeny();
            foreach (Coroutine running in squishes.Values)
                if (running != null) StopCoroutine(running);
            squishes.Clear();
            for (int c = 0; c < board.ColumnCount; c++)
            {
                HideSparkles(c);
                List<Image> views = laneItems[c];
                for (int i = views.Count - 1; i >= 0; i--)
                    UiKit.Discard(views[i]);
                views.Clear();

                IReadOnlyList<int> column = board.Column(c);
                for (int r = 0; r < column.Count; r++)
                {
                    Image item = SpawnItem(laneRoots[c].parent, column[r], layout.itemSize);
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
                heldItem = SpawnItem(holdRoot, board.Held, layout.itemSize * 1.15f);
                PlaceHold(heldItem.rectTransform);
                AttachHeldDragHandler(heldItem);
            }
            if (board.Hook != SortBoard.Empty && hookRoot != null)
            {
                hookItem = SpawnHookItem(board.Hook);
            }

            SnapParcels(false);
            SnapBadges();
            SnapBottomHints();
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

        /// <summary>每列最下面那件挂一个轻巧的「顶出」小角标，新手一眼看清点这列会换哪件出来。</summary>
        void SnapBottomHints()
        {
            if (board == null) return;
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                bool showCol = !board.IsColumnSolved(c) && !board.IsCovered(c) && !board.IsLocked(c) && views.Count > 0;
                for (int r = 0; r < views.Count; r++)
                {
                    Image view = views[r];
                    if (view == null) continue;
                    SetBottomHint(view, showCol && r == views.Count - 1);
                }
            }
            if (heldItem != null) SetBottomHint(heldItem, false);
            if (hookItem != null) SetBottomHint(hookItem, false);
        }

        void SetBottomHint(Image view, bool on)
        {
            Transform found = view.transform.Find("NextOut");
            // 仅在前 2 关新手引导阶段展示底部「顶出」小铭牌，常规关卡保持裙摆干净不遮挡
            if (!on || !verboseEjectHint)
            {
                if (found != null) found.gameObject.SetActive(false);
                return;
            }
            Image pill = found != null ? found.GetComponent<Image>() : null;
            Text txt;
            Sprite plate = UiKit.Skin != null
                ? (UiKit.Skin.rewardPlate != null ? UiKit.Skin.rewardPlate : UiKit.Skin.dressupBtnCream)
                : null;
            if (pill == null)
            {
                pill = UiKit.Slice(view.transform, "NextOut", plate, new Vector2(0.5f, 0f),
                    new Vector2(0f, 4f), new Vector2(98f, 36f), Color.white);
                pill.raycastTarget = false;
                txt = UiKit.Label(pill.transform, "Text", "↓顶出", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 2f), new Vector2(90f, 30f), 19, new Color32(0x4A, 0x26, 0x2C, 0xFF));
                txt.raycastTarget = false;
            }
            else
            {
                txt = pill.transform.Find("Text")?.GetComponent<Text>();
                if (plate != null) UiKit.FitPill(pill, plate, 36f);
            }
            pill.gameObject.SetActive(true);
            pill.rectTransform.sizeDelta = new Vector2(98f, 36f);
            pill.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            if (txt != null)
            {
                txt.text = "↓顶出";
                txt.fontSize = 18;
            }
        }

        void SnapGuide()
        {
            if (board == null || guideColumn < 0 || guideColumn >= board.ColumnCount || board.IsWin())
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
            Image hanger = hud != null ? hud.Hanger(guideColumn) : null;
            float x = hanger != null ? hanger.rectTransform.anchoredPosition.x : LaneXFallback(guideColumn);
            float y = hanger != null ? hanger.rectTransform.anchoredPosition.y - 32f : -GameHud.RodFromTop - 32f;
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

        void ShowSparkles(int column)
        {
            if (column < 0 || column >= laneSparkles.Count) return;
            if (laneSparkles[column].Count > 0) return;
            Sprite sprite = hud != null ? hud.sparkleSprite : null;
            if (sprite == null || column >= laneItems.Count) return;
            List<Image> views = laneItems[column];
            if (views.Count == 0) return;

            int count = Mathf.Min(4, views.Count);
            for (int i = 0; i < count; i++)
            {
                Image host = views[Mathf.Min(views.Count - 1, i * views.Count / count)];
                float size = Random.Range(34f, 56f);
                Image spark = UiKit.Icon(host.transform, "Twinkle", sprite, new Vector2(0.5f, 0.5f),
                    new Vector2(Random.Range(-26f, 26f), Random.Range(-34f, 30f)),
                    new Vector2(size, size));
                spark.raycastTarget = false;
                spark.color = new Color(1f, 1f, 1f, 0f);
                laneSparkles[column].Add(spark);
            }
        }

        void HideSparkles(int column)
        {
            if (column < 0 || column >= laneSparkles.Count) return;
            List<Image> list = laneSparkles[column];
            for (int i = list.Count - 1; i >= 0; i--)
                UiKit.Discard(list[i]);
            list.Clear();
        }

        void Update()
        {
            UpdatePress();
            UpdateDragSpring();
            UpdateIdleHeld();
            UpdateUrgentAlarms();
            if (guideTag != null && guideTag.gameObject.activeSelf && board != null && guideColumn >= 0 && guideColumn < board.ColumnCount)
            {
                Image hanger = hud != null ? hud.Hanger(guideColumn) : null;
                float x = hanger != null ? hanger.rectTransform.anchoredPosition.x : LaneXFallback(guideColumn);
                float baseY = hanger != null ? hanger.rectTransform.anchoredPosition.y - 32f : -GameHud.RodFromTop - 32f;
                float bob = Mathf.Sin(Time.time * 6.2f) * 8f;
                guideTag.anchoredPosition = new Vector2(x, baseY + bob);
                if (guideColumn < laneBacks.Count && laneBacks[guideColumn] != null && !pickMode
                    && pressedColumn != guideColumn && dragHoverColumn != guideColumn)
                {
                    float glow = 0.5f + 0.5f * Mathf.Sin(Time.time * 5.0f);
                    laneBacks[guideColumn].color = Color.Lerp(LaneIdle, new Color(1f, 0.94f, 0.68f, 0.82f), glow * 0.7f);
                }
            }
            if (laneSparkles.Count == 0) return;
            sparkleClock += Time.deltaTime;
            for (int c = 0; c < laneSparkles.Count; c++)
            {
                List<Image> list = laneSparkles[c];
                for (int i = 0; i < list.Count; i++)
                {
                    Image spark = list[i];
                    if (spark == null) continue;
                    float wave = Mathf.Sin(sparkleClock * 2.6f + i * 1.8f + c * 0.7f);
                    float glow = wave > 0f ? wave * wave : 0f;
                    spark.color = new Color(1f, 1f, 1f, glow);
                    spark.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.15f, glow);
                    spark.rectTransform.localRotation = Quaternion.Euler(0f, 0f, sparkleClock * 50f + i * 40f);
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
                float target = ((c == pressedColumn && !pickMode) || hovered) ? 1f : 0f;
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
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(layout.itemSize * 1.05f, layout.itemSize * 0.36f));
                dragShadow.color = new Color(0.24f, 0.12f, 0.16f, 0.34f);
                dragShadow.raycastTarget = false;
                dragShadow.gameObject.SetActive(false);
            }
            if (dragGhost == null)
            {
                dragGhost = UiKit.Icon(root, "DragDropGhost", null,
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(layout.itemSize, layout.itemSize));
                dragGhost.preserveAspect = true;
                dragGhost.color = new Color(1f, 1f, 1f, 0.46f);
                dragGhost.raycastTarget = false;
                dragGhost.gameObject.SetActive(false);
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
            if (returnHeldRoutine != null)
            {
                StopCoroutine(returnHeldRoutine);
                returnHeldRoutine = null;
            }
            StopDeny();
            ClearDebugFx();
            debugDragActive = false;
            isDraggingHeld = true;
            dragHoverColumn = -1;
            dragAngle = 0f;
            dragAngleVel = 0f;
            dragVelX = 0f;

            Sfx.Play(SfxId.Lift);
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
                dragShadow.rectTransform.sizeDelta = new Vector2(layout.itemSize * 1.08f, layout.itemSize * 0.36f);
                dragShadow.rectTransform.anchoredPosition = heldItem.rectTransform.anchoredPosition + new Vector2(0f, -layout.itemSize * 0.44f);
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
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);

            if (commitCol >= 0 && board != null && board.CanPlay(commitCol))
            {
                if (heldItem != null)
                {
                    heldItem.rectTransform.localRotation = Quaternion.identity;
                    heldItem.rectTransform.localScale = Vector3.one;
                }
                OnColumnClicked?.Invoke(commitCol);
                return;
            }

            if (commitCol >= 0)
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
            if (returnHeldRoutine != null)
            {
                StopCoroutine(returnHeldRoutine);
                returnHeldRoutine = null;
            }
            if (!isDraggingHeld && !debugDragActive) return;
            isDraggingHeld = false;
            debugDragActive = false;
            SetDragHoverColumn(-1);
            if (dragShadow != null) dragShadow.gameObject.SetActive(false);
            if (dragGhost != null) dragGhost.gameObject.SetActive(false);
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
            rt.anchoredPosition = Vector2.Lerp(rt.anchoredPosition, dragTargetAnchored, Mathf.Clamp01(dt * 28f));

            // 二阶弹簧倾斜（±16°），手指横移时裙摆自然顺势摆动！
            dragVelX = Mathf.Lerp(dragVelX, 0f, dt * 10f);
            float targetAngle = Mathf.Clamp(-dragVelX * 0.014f, -16f, 16f);
            float accel = (targetAngle - dragAngle) * 180f - dragAngleVel * 18f;
            dragAngleVel += accel * dt;
            dragAngle = Mathf.Clamp(dragAngle + dragAngleVel * dt, -18f, 18f);
            rt.localRotation = Quaternion.Euler(0f, 0f, dragAngle);

            if (dragShadow != null && dragShadow.gameObject.activeSelf)
                dragShadow.rectTransform.anchoredPosition = rt.anchoredPosition + new Vector2(0f, -layout.itemSize * 0.44f);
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
            float bottomLimit = SlotPosition(0, Mathf.Max(0, board.ColumnHeight - 1)).y - layout.itemSize * 1.15f;
            if (boardAnchored.y < bottomLimit) return -1;

            float pitch = 920f / Mathf.Max(1, board.ColumnCount);
            float bestDist = pitch * 0.62f;
            int bestCol = -1;
            for (int c = 0; c < board.ColumnCount; c++)
            {
                Image hanger = hud != null ? hud.Hanger(c) : null;
                float cx = hanger != null ? hanger.rectTransform.anchoredPosition.x : LaneXFallback(c);
                float d = Mathf.Abs(boardAnchored.x - cx);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestCol = c;
                }
            }
            return bestCol;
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

            if (dragGhost != null)
            {
                if (valid && heldItem != null && heldItem.sprite != null)
                {
                    dragGhost.sprite = heldItem.sprite;
                    dragGhost.rectTransform.sizeDelta = new Vector2(layout.itemSize, layout.itemSize);
                    dragGhost.rectTransform.anchoredPosition = SlotPosition(col, 0);
                    dragGhost.gameObject.SetActive(true);
                    dragGhost.rectTransform.SetAsLastSibling();
                    if (dragShadow != null && dragShadow.gameObject.activeSelf)
                        dragShadow.rectTransform.SetAsLastSibling();
                    if (heldItem != null)
                        heldItem.rectTransform.SetAsLastSibling();
                }
                else
                {
                    dragGhost.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>Phase 0.6 确定性验收钩子：定格手持 2.5D 裙拖拽悬停于 colIndex 上方（倾斜+软投影+目标列高亮+落位虚影）。</summary>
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
            Vector2 dragPos = targetTop + new Vector2(36f, 68f);

            heldItem.rectTransform.SetParent(root, false);
            PlaceOnBoard(heldItem.rectTransform, dragPos);
            heldItem.rectTransform.sizeDelta = new Vector2(layout.itemSize * 1.15f, layout.itemSize * 1.15f);
            heldItem.rectTransform.localScale = Vector3.one * 1.08f;
            heldItem.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 13.5f);

            SetDragHoverColumn(colIndex);
            if (colIndex < pressValue.Count) pressValue[colIndex] = 1f;
            if (colIndex < laneBacks.Count && laneBacks[colIndex] != null)
                laneBacks[colIndex].color = LaneDragHover;
            Image hanger = hud != null ? hud.Hanger(colIndex) : null;
            if (hanger != null)
                hanger.rectTransform.localScale = new Vector3(1.08f, 0.88f, 1f);

            if (dragShadow != null)
            {
                dragShadow.rectTransform.sizeDelta = new Vector2(layout.itemSize * 1.08f, layout.itemSize * 0.36f);
                dragShadow.rectTransform.anchoredPosition = dragPos + new Vector2(0f, -layout.itemSize * 0.44f);
                dragShadow.gameObject.SetActive(true);
                dragShadow.rectTransform.SetAsLastSibling();
            }
            heldItem.rectTransform.SetAsLastSibling();
        }

        /// <summary>Phase 0.6 确定性验收钩子：在 colIndex 立刻定格呈现满列金光柱 + 满列勾印章 + 漫天彩纸星爆 + 夸奖字！</summary>
        public void DebugTriggerColumnClearFx(int colIndex)
        {
            ClearDebugFx();
            if (board == null || root == null || colIndex < 0) return;
            int col = Mathf.Clamp(colIndex, 0, Mathf.Max(0, board.ColumnCount - 1));

            Image wash = col < laneWashes.Count ? laneWashes[col] : null;
            if (wash != null)
            {
                wash.color = new Color(1f, 0.96f, 0.78f, 0.58f);
                RectTransform w = wash.rectTransform;
                Image pillar = UiKit.Slice(root, "DebugClearPillar", UiKit.Rounded, w.anchorMin, w.anchoredPosition,
                    new Vector2(w.sizeDelta.x * 1.12f, w.sizeDelta.y), new Color(1f, 0.95f, 0.70f, 0.42f));
                pillar.pixelsPerUnitMultiplier = 0.4f;
                pillar.raycastTarget = false;
                pillar.rectTransform.SetAsLastSibling();
                debugFxObjects.Add(pillar.gameObject);
            }

            Image check = col < laneChecks.Count ? laneChecks[col] : null;
            if (check != null)
            {
                check.transform.localScale = Vector3.one;
                check.transform.localRotation = Quaternion.identity;
                check.transform.SetAsLastSibling();
            }

            List<Image> views = col < laneItems.Count ? laneItems[col] : null;
            Vector2 top = SlotPosition(col, 0);
            Vector2 bottom = SlotPosition(col, views != null && views.Count > 0 ? views.Count - 1 : 0);
            Vector2 middle = (top + bottom) * 0.5f;

            // 确定性漫天彩纸与闪星快照（零协程依赖，EditMode 截图 100% 稳定可见）
            Color[] confettiCols =
            {
                new Color32(0xFF, 0x62, 0x94, 0xFF),
                new Color32(0xFF, 0xCA, 0x3A, 0xFF),
                new Color32(0x4E, 0xD6, 0xB8, 0xFF),
                new Color32(0xA8, 0x7A, 0xFF, 0xFF),
                new Color32(0xFF, 0x8F, 0x52, 0xFF),
            };
            Sprite sparkSp = hud != null ? hud.sparkleSprite : null;
            for (int i = 0; i < 18; i++)
            {
                float ang = (i / 18f) * Mathf.PI * 2f + 0.25f;
                float rad = 64f + (i % 3) * 58f;
                Vector2 pos = top + new Vector2(Mathf.Cos(ang) * rad * 1.15f, Mathf.Sin(ang) * rad * 0.85f - (i % 4) * 42f);
                bool isSpark = sparkSp != null && i % 3 == 0;
                Image bit = UiKit.Icon(root, "DebugConfetti_" + i, isSpark ? sparkSp : UiKit.Rounded,
                    new Vector2(0.5f, 1f), pos, isSpark ? new Vector2(44f, 44f) : new Vector2(22f, 12f));
                bit.color = isSpark ? Color.white : confettiCols[i % confettiCols.Length];
                bit.raycastTarget = false;
                bit.rectTransform.localRotation = Quaternion.Euler(0f, 0f, i * 37f);
                bit.rectTransform.SetAsLastSibling();
                debugFxObjects.Add(bit.gameObject);
            }

            Text praise = UiKit.Label(root, "DebugPraiseWord", ComboWords[0], new Vector2(0.5f, 1f),
                middle + new Vector2(0f, 32f), new Vector2(280f, 96f), 54, ComboColors[0]);
            praise.raycastTarget = false;
            var ol = praise.gameObject.AddComponent<Outline>();
            ol.effectColor = Color.white;
            ol.effectDistance = new Vector2(3f, -3f);
            var sh = praise.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.28f, 0.12f, 0.18f, 0.45f);
            sh.effectDistance = new Vector2(0f, -4f);
            praise.rectTransform.SetAsLastSibling();
            debugFxObjects.Add(praise.gameObject);
        }

        void ClearDebugFx()
        {
            for (int i = debugFxObjects.Count - 1; i >= 0; i--)
            {
                if (debugFxObjects[i] != null)
                    UiKit.Discard(debugFxObjects[i].transform);
            }
            debugFxObjects.Clear();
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

        void SpawnGhost(Image source)
        {
            if (source == null || source.sprite == null) return;
            RectTransform from = source.rectTransform;
            Image ghost = UiKit.Icon(from.parent, "Ghost", source.sprite, from.anchorMin,
                from.anchoredPosition, from.sizeDelta);
            ghost.preserveAspect = true;
            RectTransform rect = ghost.rectTransform;
            rect.anchorMax = from.anchorMax;
            rect.pivot = from.pivot;
            rect.anchoredPosition = from.anchoredPosition;
            rect.localRotation = from.localRotation;
            rect.localScale = from.localScale;
            rect.SetSiblingIndex(Mathf.Max(0, from.GetSiblingIndex()));
            StartCoroutine(FadeGhost(ghost));
        }

        IEnumerator FadeGhost(Image ghost)
        {
            float t = 0f;
            const float life = 0.18f;
            while (t < life && ghost != null)
            {
                t += Time.deltaTime;
                float k = t / life;
                ghost.color = new Color(1f, 0.92f, 0.96f, 0.42f * (1f - k));
                ghost.rectTransform.localScale *= 1f - Time.deltaTime * 1.2f;
                yield return null;
            }
            UiKit.Discard(ghost);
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
                bool on = board.IsColumnSolved(c);
                if (c < laneWashes.Count && laneWashes[c] != null)
                    laneWashes[c].color = on ? SolvedWash : new Color(1f, 1f, 1f, 0f);
                if (on)
                    ShowSparkles(c);
                else
                    HideSparkles(c);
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
            StopDeny();
            Busy = true;

            Vector2 itemSize = new Vector2(layout.itemSize, layout.itemSize);
            Vector2 holdSize = itemSize * 1.15f;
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
                SetBottomHint(ejected, false);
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
                        spin = -360f,
                        stretch = true,
                        trail = true,
                        landAt = 0.82f,
                        onLand = () =>
                        {
                            Sfx.Play(SfxId.Drop);
                            Squish(ejRect, 0.26f, 0.36f);
                        },
                    },
                });
                idleClock = 0f;
                heldItem = ejected;
                AttachHeldDragHandler(heldItem);
                if (board.LastSettles != null && board.LastSettles.Length > 0)
                {
                    yield return PulseHold();
                    yield return AnimateReadySettles();
                }
                SnapParcels(true);
                SnapBadges();
                SnapBottomHints();
                yield return OpenLocks();
                yield return OpenCovers();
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
                Sfx.Play(SfxId.Lift);
                Sfx.Play(SfxId.Whoosh);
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
                    spin = 360f,
                    stretch = true,
                    trail = true,
                    landAt = 0.75f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.Land);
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
                        delay = 0.14f + r * 0.02f,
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
                    onLand = () => Sfx.Play(SfxId.Drop),
                });

                yield return RunMotions(fillMotions);
                idleClock = 0f;
                heldItem = fromHook;
                AttachHeldDragHandler(heldItem);
                if (board.LastSettles != null && board.LastSettles.Length > 0)
                {
                    yield return PulseHold();
                    yield return AnimateReadySettles();
                }
                SnapParcels(true);
                SnapBadges();
                SnapBottomHints();
                if (board.IsColumnSolved(column))
                    yield return Celebrate(column);
                yield return OpenCovers();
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
            DetachHeldDragHandler(incoming);
            Sfx.Play(SfxId.Lift);
            Sfx.Play(SfxId.Whoosh);
            heldItem = null;
            moveCount++;

            Vector3 incomingWorld = incoming.rectTransform.position;
            incoming.rectTransform.SetParent(laneRoots[column].parent, false);
            PlaceOnBoard(incoming.rectTransform, SlotPosition(column, 0));
            incoming.rectTransform.position = incomingWorld;
            incoming.rectTransform.sizeDelta = new Vector2(layout.itemSize * 1.18f, layout.itemSize * 1.18f);
            incoming.rectTransform.SetAsLastSibling();
            views.Insert(0, incoming);

            int outIdx = views.Count - 1;
            Image outgoing = views[outIdx];
            // 注意 views 已 Insert(0, incoming)，原列底索引是 outIdx - 1
            hasKeyFlightOrigin = board.HasKey(column, Mathf.Max(0, outIdx - 1));
            keyFlightOriginWorld = outgoing.rectTransform.position;
            views.RemoveAt(outIdx);
            SetBottomHint(outgoing, false);
            ApplySiblingOrder(column);
            incoming.rectTransform.SetAsLastSibling();

            board.Play(column);

            var motions = new List<Motion>();

            Vector2 landing = SlotPosition(column, 0);
            RectTransform incomingRect = incoming.rectTransform;
            Image targetHanger = hud != null ? hud.Hanger(column) : null;
            float spinSign = landing.x >= incomingRect.anchoredPosition.x ? -1f : 1f;
            motions.Add(new Motion
            {
                rect = incomingRect,
                from = incomingRect.anchoredPosition,
                to = landing,
                sizeFrom = holdSize,
                sizeTo = itemSize,
                delay = 0f,
                duration = 0.24f,
                arc = 42f,
                scale = true,
                ease = EaseKind.OutBack,
                spin = 360f * spinSign,
                stretch = true,
                trail = true,
                landAt = 0.72f,
                onLand = () =>
                {
                    Sfx.Play(SfxId.Land);
                    WxBridge.Vibrate(WxBridge.Buzz.Light);
                    Squish(incomingRect, 0.14f, 0.30f);
                    if (targetHanger != null)
                        Squish(targetHanger.rectTransform, 0.10f, 0.22f);
                    if (fx != null)
                        fx.Puff(WorldOf(root, landing + new Vector2(0f, -layout.itemSize * 0.3f)), layout.itemSize);
                },
            });

            for (int r = 1; r < views.Count; r++)
            {
                RectTransform rect = views[r].rectTransform;
                float ripple = Mathf.Lerp(0.14f, 0.06f, r / Mathf.Max(1f, views.Count - 1f));
                motions.Add(new Motion
                {
                    rect = rect,
                    from = rect.anchoredPosition,
                    to = SlotPosition(column, r),
                    delay = 0.14f + r * 0.018f,
                    duration = 0.15f,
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
                delay = 0.16f,
                duration = 0.3f,
                arc = -38f,
                scale = true,
                ease = EaseKind.OutCubic,
                spin = -360f * spinSign,
                stretch = true,
                trail = true,
                landAt = 0.82f,
                onLand = () =>
                {
                    Sfx.Play(SfxId.Drop);
                    Squish(outgoingRect, 0.28f, 0.4f);
                    if (fx != null)
                    {
                        fx.RingWave(holdRoot.position, layout.itemSize * 1.4f, new Color(1f, 1f, 1f, 0.8f), 0.32f);
                        fx.Puff(holdRoot.TransformPoint(new Vector3(0f, -layout.itemSize * 0.45f, 0f)),
                            layout.itemSize * 0.8f);
                    }
                },
            });

            yield return RunMotions(motions);
            idleClock = 0f;

            heldItem = outgoing;
            AttachHeldDragHandler(heldItem);
            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                yield return PulseHold();
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();
            SnapBottomHints();

            if (board.IsColumnSolved(column))
                yield return Celebrate(column);
            yield return OpenLocks();
            yield return OpenCovers();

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
            Busy = true;
            Sfx.Play(SfxId.Swap);

            Vector2 holdSize = new Vector2(layout.itemSize * 1.15f, layout.itemSize * 1.15f);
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
                yield return PulseHold();
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();
            SnapBottomHints();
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

            Vector2 itemSize = new Vector2(layout.itemSize, layout.itemSize);
            Vector2 holdSize = itemSize * 1.15f;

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
                    spin = -360f,
                    stretch = true,
                    trail = true,
                    landAt = 0.72f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.Land);
                        WxBridge.Vibrate(WxBridge.Buzz.Light);
                        Squish(inRect, 0.24f, 0.36f);
                        if (fx != null) fx.Puff(WorldOf(root, slot), layout.itemSize);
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
                    spin = 360f,
                    stretch = true,
                    trail = true,
                    landAt = 0.82f,
                    onLand = () =>
                    {
                        Sfx.Play(SfxId.Drop);
                        Squish(outRect, 0.28f, 0.4f);
                        if (fx != null)
                            fx.RingWave(holdRoot.position, layout.itemSize * 1.4f, new Color(1f, 1f, 1f, 0.8f), 0.32f);
                    },
                },
            };
            yield return RunMotions(motions);
            idleClock = 0f;

            heldItem = outgoing;
            AttachHeldDragHandler(heldItem);
            if (board.LastSettles != null && board.LastSettles.Length > 0)
            {
                yield return PulseHold();
                yield return AnimateReadySettles();
            }
            SnapParcels(true);
            SnapBadges();
            if (board.IsColumnSolved(column))
                yield return Celebrate(column);
            yield return OpenCovers();

            SnapSolvedChrome();
            SnapCovers();
            SnapLocks();
            Busy = false;
        }

        IEnumerator PulseHold()
        {
            if (heldItem == null) yield break;
            RectTransform rect = heldItem.rectTransform;
            float t = 0f;
            const float duration = 0.18f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float pulse = 1f + Mathf.Sin(k * Mathf.PI) * 0.12f;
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
            yield return RunMotions(motions);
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

            for (int r = 0; r < views.Count; r++)
            {
                bool isOdd = r == views.Count - 1;
                RectTransform rect = views[r].rectTransform;
                Vector2 to = SlotPosition(column, r);
                motions.Add(new Motion
                {
                    rect = rect,
                    from = rect.anchoredPosition,
                    to = to,
                    delay = isOdd ? 0f : 0.04f + r * 0.018f,
                    duration = isOdd ? 0.34f : 0.2f,
                    arc = isOdd ? 58f : 0f,
                    ease = isOdd ? EaseKind.OutBack : EaseKind.OutQuad,
                    spin = isOdd ? 360f : 0f,
                    trail = isOdd,
                    landAt = isOdd ? 0.75f : 1f,
                    onLand = isOdd
                        ? (System.Action)(() =>
                        {
                            Sfx.Play(SfxId.Land);
                            Squish(rect, 0.22f, 0.34f);
                            if (fx != null) fx.Puff(WorldOf(root, to), layout.itemSize * 0.8f);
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

            Color peek = new Color(1f, 1f, 1f, 0.55f);
            Color clear = new Color(1f, 1f, 1f, 0f);
            float t = 0f;
            const float duration = 0.42f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                wash.color = Color.Lerp(peek, clear, k);
                yield return null;
            }
            wash.color = clear;
        }

        /// <summary>
        /// 一列叠好：光柱冲上去、整列自下而上跳一遍、勾带着星爆和光环弹出来、彩纸喷一把、飘夸奖字。
        /// 两步之内接着又叠好一列算连击，和弦一档比一档高、字越夸越大。
        /// </summary>
        IEnumerator Celebrate(int column)
        {
            combo = moveCount - lastClearMove <= 2 ? combo + 1 : 1;
            lastClearMove = moveCount;
            Sfx.PlayClear(combo);
            WxBridge.Vibrate(WxBridge.Buzz.Medium);

            Image wash = column < laneWashes.Count ? laneWashes[column] : null;
            Image check = column < laneChecks.Count ? laneChecks[column] : null;
            List<Image> views = laneItems[column];
            Vector2 top = SlotPosition(column, 0);
            Vector2 bottom = SlotPosition(column, Mathf.Max(0, views.Count - 1));
            Vector2 middle = (top + bottom) * 0.5f;

            if (check != null)
                check.transform.localScale = Vector3.zero;

            Image pillar = null;
            if (wash != null)
            {
                RectTransform w = wash.rectTransform;
                pillar = UiKit.Slice(root, "Pillar", UiKit.Rounded, w.anchorMin, w.anchoredPosition,
                    w.sizeDelta, new Color(1f, 1f, 1f, 0f));
                pillar.pixelsPerUnitMultiplier = 0.4f;
                pillar.rectTransform.pivot = new Vector2(0.5f, 0f);
                pillar.rectTransform.anchoredPosition = w.anchoredPosition - new Vector2(0f, w.sizeDelta.y * 0.5f);
                pillar.rectTransform.SetAsLastSibling();
            }

            if (fx != null)
            {
                fx.Shake(root, 7f + combo * 2f, 0.22f);
                fx.Confetti(WorldOf(root, top), 14 + combo * 4, 1050f + combo * 80f, 0.7f);
                fx.Sparkles(WorldOf(root, middle), 6, 380f, 48f);
                int word = Mathf.Clamp(combo, 1, ComboWords.Length) - 1;
                string text = combo >= 2 ? ComboWords[word] + " ×" + combo : ComboWords[word];
                fx.FloatWord(WorldOf(root, middle + new Vector2(0f, 24f)), text, ComboColors[word],
                    46 + Mathf.Min(combo, 4) * 4);
            }

            const float wave = 0.045f;
            for (int i = views.Count - 1; i >= 0; i--)
            {
                if (views[i] == null) continue;
                int order = views.Count - 1 - i;
                StartCoroutine(Hop(views[i].rectTransform, SlotPosition(column, i), order * wave, 30f, 0.12f, 0.24f));
            }

            float checkAt = 0.1f + views.Count * wave * 0.5f;
            bool checkPopped = false;
            float t = 0f;
            float duration = Mathf.Max(0.5f, checkAt + 0.32f);
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                if (wash != null)
                {
                    float a = t < 0.12f ? Mathf.Lerp(0f, 0.95f, t / 0.12f) : Mathf.Lerp(0.95f, SolvedWash.a, (t - 0.12f) / 0.3f);
                    wash.color = new Color(1f, 1f, 1f, a);
                }
                if (pillar != null)
                {
                    float rise = Ease.OutCubic(Mathf.Clamp01(t / 0.22f));
                    float fade = 1f - Mathf.Clamp01((t - 0.14f) / 0.3f);
                    pillar.rectTransform.localScale = new Vector3(1f + rise * 0.18f, Mathf.Max(0.01f, rise), 1f);
                    pillar.color = new Color(1f, 1f, 0.92f, 0.7f * fade);
                }
                if (check != null && t >= checkAt)
                {
                    if (!checkPopped)
                    {
                        checkPopped = true;
                        if (fx != null)
                        {
                            Vector3 at = check.rectTransform.position;
                            fx.Burst(at, 250f, 0.36f);
                            fx.RingWave(at, 220f, MintRing, 0.42f);
                            fx.Sparkles(at, 8, 520f, 52f);
                        }
                    }
                    float c = Mathf.Clamp01((t - checkAt) / 0.3f);
                    check.transform.localScale = Vector3.one * Mathf.Max(0f, Ease.OutBack(c, 3.2f));
                    check.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(-35f, 0f, Ease.OutCubic(c)));
                }
                yield return null;
            }

            if (pillar != null)
                UiKit.Discard(pillar);
            if (wash != null)
                wash.color = SolvedWash;
            if (check != null)
            {
                check.transform.localScale = Vector3.one;
                check.transform.localRotation = Quaternion.identity;
                check.transform.SetAsLastSibling();
            }
            if (fx == null)
                BurstSparks(column);
        }

        /// <summary>开局发牌：每列从上往下掉进来，底下那件先到；最后手里那件弹出来。</summary>
        public Coroutine PlayDealIn(float startDelay = 0f)
        {
            StopDeny();
            return StartCoroutine(DealInRoutine(startDelay));
        }

        IEnumerator DealInRoutine(float startDelay)
        {
            Busy = true;
            float longest = startDelay;
            var routines = new List<Coroutine>();
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                for (int r = views.Count - 1; r >= 0; r--)
                {
                    if (views[r] == null) continue;
                    float delay = startDelay + c * 0.04f + (views.Count - 1 - r) * 0.03f;
                    longest = Mathf.Max(longest, delay + 0.3f);
                    routines.Add(StartCoroutine(DropIn(views[r], SlotPosition(c, r), delay)));
                }
            }
            if (startDelay > 0f)
                StartCoroutine(PlayLater(SfxId.DealIn, startDelay));
            else
                Sfx.Play(SfxId.DealIn);
            if (heldItem != null)
            {
                RectTransform held = heldItem.rectTransform;
                held.localScale = Vector3.zero;
                float t = 0f;
                float wait = Mathf.Max(0.1f, longest - 0.12f);
                while (t < wait)
                {
                    t += Time.deltaTime;
                    yield return null;
                }
                t = 0f;
                while (t < 0.3f && held != null)
                {
                    t += Time.deltaTime;
                    held.localScale = Vector3.one * Mathf.Max(0f, Ease.OutBack(t / 0.3f, 2.6f));
                    yield return null;
                }
                if (held != null) held.localScale = Vector3.one;
                if (fx != null && holdRoot != null)
                    fx.Sparkles(holdRoot.position, 6, 300f, 44f);
            }
            for (int i = 0; i < routines.Count; i++)
                yield return routines[i];
            Busy = false;
        }

        IEnumerator PlayLater(SfxId id, float delay)
        {
            yield return new WaitForSeconds(delay);
            Sfx.Play(id);
        }

        IEnumerator DropIn(Image view, Vector2 home, float delay)
        {
            RectTransform rect = view.rectTransform;
            Color full = view.color;
            full.a = 1f;
            Color hidden = full;
            hidden.a = 0f;
            view.color = hidden;
            rect.anchoredPosition = home + new Vector2(0f, 420f);
            if (delay > 0f)
                yield return new WaitForSeconds(delay);
            float t = 0f;
            const float duration = 0.3f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                rect.anchoredPosition = home + new Vector2(0f, (1f - k * k) * 420f);
                view.color = Color.Lerp(hidden, full, k * 3f);
                yield return null;
            }
            if (rect == null) yield break;
            rect.anchoredPosition = home;
            view.color = full;
            Squish(rect, 0.18f, 0.3f);
        }

        /// <summary>
        /// 全部叠好后的收尾：每列从左到右依次跳一下、勾再弹一次，
        /// 然后礼炮彩纸、大横幅和过关和弦一起上。
        /// </summary>
        public IEnumerator Finale(string banner)
        {
            Busy = true;
            yield return new WaitForSeconds(0.12f);
            for (int c = 0; c < laneItems.Count; c++)
            {
                List<Image> views = laneItems[c];
                if (views.Count == 0) continue;
                for (int r = 0; r < views.Count; r++)
                {
                    if (views[r] != null)
                        StartCoroutine(Hop(views[r].rectTransform, SlotPosition(c, r), (views.Count - 1 - r) * 0.02f, 34f, 0.1f, 0.26f));
                }
                Image check = c < laneChecks.Count ? laneChecks[c] : null;
                if (check != null)
                {
                    StartCoroutine(PopReveal(check.rectTransform));
                    if (fx != null)
                        fx.Sparkles(check.rectTransform.position, 5, 300f, 40f);
                }
                Sfx.Play(SfxId.Land);
                yield return new WaitForSeconds(0.07f);
            }

            Sfx.Play(SfxId.Finale);
            Sfx.Play(SfxId.Confetti);
            WxBridge.Vibrate(WxBridge.Buzz.Heavy);
            if (fx != null)
            {
                Rect area = fx.Layer.rect;
                fx.Shake(root, 12f, 0.3f);
                Vector3 left = fx.Layer.TransformPoint(new Vector3(area.xMin + 40f, area.yMin + 260f, 0f));
                Vector3 right = fx.Layer.TransformPoint(new Vector3(area.xMax - 40f, area.yMin + 260f, 0f));
                fx.Confetti(left, 34, 2000f, 0.25f, 68f);
                fx.Confetti(right, 34, 2000f, 0.25f, 112f);
                StartCoroutine(fx.ConfettiRain(40, 0.9f));
                yield return fx.Banner(banner, 0.75f);
            }
            else
                yield return new WaitForSeconds(1f);
            Busy = false;
        }

        void BurstSparks(int column)
        {
            Vector2 origin = SlotPosition(column, 0);
            for (int i = 0; i < 6; i++)
            {
                float angle = (i / 6f) * Mathf.PI * 2f - Mathf.PI * 0.5f;
                Image spark = UiKit.Slice(root, "Spark", UiKit.Circle, new Vector2(0.5f, 1f),
                    origin, new Vector2(14f, 14f), new Color(1f, 0.92f, 0.45f, 1f));
                spark.raycastTarget = false;
                StartCoroutine(FlySpark(spark.rectTransform, origin,
                    origin + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 70f));
            }
        }

        IEnumerator FlySpark(RectTransform rect, Vector2 from, Vector2 to)
        {
            float t = 0f;
            Image image = rect.GetComponent<Image>();
            while (t < 0.32f)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / 0.32f);
                rect.anchoredPosition = Vector2.Lerp(from, to, 1f - Mathf.Pow(1f - k, 2f));
                float fade = 1f - k;
                if (image != null)
                    image.color = new Color(1f, 0.92f, 0.45f, fade);
                rect.localScale = Vector3.one * (1.1f - k * 0.8f);
                yield return null;
            }
            UiKit.Discard(rect);
        }

        IEnumerator RunMotions(List<Motion> motions)
        {
            float longest = 0f;
            for (int i = 0; i < motions.Count; i++)
                longest = Mathf.Max(longest, motions[i].delay + motions[i].duration);

            var landed = new bool[motions.Count];
            var ghostClock = new float[motions.Count];
            float t = 0f;
            while (t < longest)
            {
                t += Time.deltaTime;
                for (int i = 0; i < motions.Count; i++)
                {
                    Motion m = motions[i];
                    ApplyMotion(m, t);
                    float k = m.duration <= 0f ? 1f : (t - m.delay) / m.duration;
                    float landAt = m.landAt > 0f ? m.landAt : 1f;
                    if (m.trail && k > 0.05f && k < landAt)
                    {
                        ghostClock[i] -= Time.deltaTime;
                        if (ghostClock[i] <= 0f)
                        {
                            ghostClock[i] = 0.028f;
                            SpawnGhost(m.rect != null ? m.rect.GetComponent<Image>() : null);
                        }
                    }
                    if (!landed[i] && k >= landAt)
                    {
                        landed[i] = true;
                        m.onLand?.Invoke();
                    }
                }
                yield return null;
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
                if (Mathf.Abs(m.spin) > 0.01f)
                    m.rect.localRotation = Quaternion.identity;
                if ((m.stretch || Mathf.Abs(m.spin) > 0.01f) && !squishes.ContainsKey(m.rect))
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
            float stretch = (m.stretch && k < landAt) ? Mathf.Sin(k / landAt * Mathf.PI) * 0.14f : 0f;

            if (Mathf.Abs(m.spin) > 0.01f)
            {
                // 3D Y 轴余弦卡片翻面感 + 轻盈飞行倾角（保留 2.5D 柔雾黏土烘焙裙的立体美感，绝不上下倒转！）
                float flipCos = Mathf.Cos(e * Mathf.PI * 2f);
                float flipScaleX = Mathf.Lerp(0.28f, 1.0f, Mathf.Abs(flipCos));
                float bankZ = Mathf.Sin(k * Mathf.PI) * -14f * Mathf.Sign(m.spin);
                m.rect.localRotation = Quaternion.Euler(0f, 0f, bankZ);
                m.rect.localScale = new Vector3(flipScaleX * (1f - stretch * 0.45f), 1f + stretch, 1f);
            }
            else if (m.stretch && k < landAt)
            {
                m.rect.localScale = new Vector3(1f - stretch, 1f + stretch, 1f);
            }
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
