using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>专车收纳台。整列可点击，衣物从箱口向上堆叠。</summary>
    public class PackHud : MonoBehaviour
    {
        const float ButtonY = 100f;
        const float TrackY = 253f;
        const float CarFloor = 322f;
        const float LanePitch = 148f;
        // Leave a dedicated spot for the temporary box. The six permanent boxes never move.
        public static float LaneX(int column)
        {
            int slot = column == PackBoard.AdColumn ? 0 : column + 1;
            return (slot - (PackBoard.ColumnCount - 1) * .5f) * LanePitch;
        }
        public const float Item = 134f;
        const float FoldHeight = 98f;
        const float StackPad = 68f;
        static float Available => ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad;
        // Put the box feet on the counter, independent of the canvas and safe-area aspect ratio.
        static float BoxBase => 765f + Mathf.Clamp((Available - 1880f) * .27f, -30f, 92f);
        public static float Step => Mathf.Clamp((Available - BoxBase - 312f - StackPad - FoldHeight - 74f)
            / (PackBoard.ColumnHeight - 1), 38f, 87f);
        static float LaneH => StackPad + FoldHeight + (PackBoard.ColumnHeight - 1) * Step + 74f;
        public static Vector2 FoldSize => new Vector2(Item, FoldHeight);
        static readonly Vector2 Bottom = new Vector2(.5f, 0);
        static readonly Vector2 BoxSize = new Vector2(146f, 104f);
        static readonly Color Ink = new Color32(42, 76, 78, 255);
        RectTransform awning, wall, street;
        readonly Sprite[] boxSkins = new Sprite[4]; // cream, selected, receiving/packed, locked
        readonly Image[] rims = new Image[PackBoard.ColumnCount];
        readonly Image[] targets = new Image[PackBoard.ColumnCount];
        readonly Text[] tags = new Text[PackBoard.ColumnCount];
        Text title, stepLabel, boardCaption, refillCaption;
        Image stepBadge, urgentFold;
        Sprite stepNormal, stepAlert;
        bool daily, lowSteps;
        readonly string[] preview = new string[PackBoard.CarCount];
        readonly Image[] materialIcons = new Image[PackBoard.CarCount];

        /// <summary>每辆车窗户那一排在贴图里的位置（左、下、右、上，按宽高归一）。双层车两排。</summary>
        static readonly Vector4[][] SeatBands =
        {
            new[] { new Vector4(.34f,.47f,.925f,.78f) },
            new[] { new Vector4(.194f,.47f,.95f,.795f) },
            new[] { new Vector4(.185f,.46f,.949f,.78f) },
            new[] { new Vector4(.185f,.55f,.949f,.70f), new Vector4(.185f,.35f,.949f,.50f) }
        };
        static readonly Vector4[] DriverWindows =
        {
            new Vector4(.17f,.48f,.30f,.77f),
            new Vector4(.09f,.47f,.166f,.79f),
            new Vector4(.08f,.47f,.155f,.78f),
            new Vector4(.08f,.41f,.155f,.67f)
        };
        static readonly float[] CarHeights = { 337f, 325f, 310f, 386f };
        const float CarMaxW = 980f;

        GameDatabase db;
        Sprite seatSprite;
        Sprite[] carSprites = new Sprite[PackBoard.CarCount];

        public Sprite Mystery { get; private set; }
        public Sprite Check { get; private set; }

        public RectTransform topBar;
        public Button backButton;
        Button rulesButton;

        // 补货和收回沿用同一个出入口，位置跟随安全区内的顶栏。
        public Vector3 DropOrigin => rulesButton.transform.TransformPoint(Vector3.down * 136f);

        public Image[] lanes = new Image[PackBoard.ColumnCount];
        public RectTransform[] stacks = new RectTransform[PackBoard.ColumnCount];
        public Image[] boxes = new Image[PackBoard.ColumnCount];
        readonly Image[] lockIcons = new Image[PackBoard.ColumnCount];
        public Image[] adBadges = new Image[PackBoard.ColumnCount];
        public Image[] readyMarks = new Image[PackBoard.ColumnCount];

        public RectTransform carRoot;
        public Image carBody;
        public Image driver;
        public Image[] seats = new Image[PackBoard.MaxSeats];
        public Image[] seatIcons = new Image[PackBoard.MaxSeats];
        public Image[] seatChecks = new Image[PackBoard.MaxSeats];
        public RectTransform track;
        public Image trackFill;
        public Image[] nodes = new Image[PackBoard.CarCount];
        public Image[] nodeChecks = new Image[PackBoard.CarCount];
        const float TrackW = 796f;

        public Button boardButton;
        public Button refillButton;
        bool boardHot;

        CanvasGroup hintBox;
        Image hintIcon;
        Text hintLabel;
        Coroutine hintRoutine;

        public RectTransform popupLayer;
        public RectTransform fxLayer;

        public static PackHud Assemble(RectTransform parent, RectTransform safe, GameDatabase db)
        {
            var go = new GameObject("PackScreen", typeof(RectTransform), typeof(PackHud));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var hud = go.GetComponent<PackHud>();
            hud.Build(db, safe);
            return hud;
        }

        static Sprite Res(string name) => Resources.Load<Sprite>("Pack/" + name);

        void Build(GameDatabase database, RectTransform safe)
        {
            db = database;
            Mystery = Ui3DKits.GetSprite("parcel_mystery");
            Check = Ui3DKits.GetSprite("stage_done") ?? db.packCheck;
            for (int i = 0; i < boxSkins.Length; i++)
                boxSkins[i] = Ui3DKits.GetSprite("parcel_bin_" + i);
            seatSprite = boxSkins[0];
            for (int i = 0; i < carSprites.Length; i++)
                carSprites[i] = Ui3DKits.GetSprite("berry_bus_" + i) ?? Res("car_" + i);

            BuildBackdrop();
            BuildLanes();
            BuildCar();
            BuildTrack();
            BuildButtons();
            BuildTop(safe);
            BuildHint();

            fxLayer = UiKit.Stretch(transform, "FxHost");
            popupLayer = UiKit.Stretch(transform.parent, "PackPopups");
        }

        // ------------------------------------------------------------ 背景

        void BuildBackdrop()
        {
            // Three slices of one background. Only the quiet wall needs to absorb extra height.
            wall = UiKit.Backdrop(transform, Ui3DKits.GetSprite("parcel_wall")).rectTransform;
            awning = UiKit.Backdrop(transform, Ui3DKits.GetSprite("parcel_awning")).rectTransform;
            awning.anchorMin = Vector2.up;
            street = UiKit.Backdrop(transform, Ui3DKits.GetSprite("parcel_street")).rectTransform;
            street.anchorMax = Vector2.right;
        }

        public void ShowOrder(PackBoard b, Sprite priority)
        {
            daily = b.IsDaily && !b.Won;
            stepBadge.gameObject.SetActive(daily);
            bool priorityDue = b.NeedsPriority;
            urgentFold.enabled = priorityDue;
            Vector2 at = boardCaption.rectTransform.anchoredPosition;
            boardCaption.rectTransform.anchoredPosition = new Vector2(priorityDue ? 55 : 0, at.y);
            if (!daily)
            {
                title.text = "衣橱专车";
                boardCaption.text = "上车";
                refillCaption.text = "补充";
                return;
            }

            lowSteps = b.StepsLeft <= 5;
            stepBadge.sprite = lowSteps ? stepAlert : stepNormal;
            stepBadge.rectTransform.localScale = Vector3.one;
            stepLabel.text = "剩 " + b.StepsLeft + " 步";
            refillCaption.text = b.DeliveredAll ? "已补完" : b.CanRefill ? "补 " + b.RefillAmount + " 件" : "补充";
            switch (b.Rule)
            {
                case PackRule.Gentle: title.text = "轻巧专车"; break;
                case PackRule.Pair: title.text = "双箱专车"; break;
                case PackRule.Priority: title.text = "急件专车"; break;
                case PackRule.Pure: title.text = "分色专车"; break;
                default: title.text = "衣橱专车"; break;
            }
            if (priorityDue) urgentFold.sprite = priority;
            boardCaption.text = priorityDue && !b.CanBoard ? "先送"
                : b.Rule == PackRule.Pair && b.ReadyCount == 1 ? "还差 1 箱" : "上车";
        }

        void FitBackdrop()
        {
            float header = ScreenFit.TopPad + 431f;
            float shelf = ScreenFit.BottomPad + BoxBase + 62f;
            awning.offsetMin = Vector2.down * header;
            street.offsetMax = Vector2.up * shelf;
            wall.offsetMax = Vector2.down * (header - 1f);
            wall.offsetMin = Vector2.up * (shelf - 1f);
        }

        void BuildLanes()
        {
            var padlock = Ui3DKits.GetSprite("atelier_lock") ?? db.packLock;
            var video = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoAdPlay) ?? db.packAd;
            var arrow = Ui3DKits.GetSprite("stage_arrow");
            for (int i = 0; i < lanes.Length; i++)
            {
                // Keep the whole stack tappable, including the gap above an empty box.
                Image lane = UiKit.Icon(transform, "Lane_" + i, null, Bottom, Vector2.zero, Vector2.zero);
                lane.raycastTarget = true;
                lane.color = Color.clear;
                lane.preserveAspect = false;
                var button = lane.gameObject.AddComponent<Button>();
                button.targetGraphic = lane;
                button.transition = Selectable.Transition.None;
                lanes[i] = lane;
                var slot = lane.transform;
                Vector2 foot = Vector2.up * (BoxSize.y * .5f);
                boxes[i] = UiKit.Icon(slot, "Bin", boxSkins[0], Bottom, foot, BoxSize);
                Ui3DKits.AddSoftShadow(boxes[i], Vector2.down * 7, new Color32(106, 53, 27, 76));
                stacks[i] = UiKit.Stretch(slot, "Stack");
                // Use the identical sprite twice so the clothes disappear behind the actual front lip.
                var rim = UiKit.Icon(slot, "Front", boxSkins[0], Bottom, foot, BoxSize);
                rim.type = Image.Type.Filled;
                rim.fillMethod = Image.FillMethod.Vertical;
                rim.fillOrigin = (int)Image.OriginVertical.Bottom;
                rim.fillAmount = .75f;
                rims[i] = rim;
                tags[i] = Ui3DKits.MakeText(slot, "Tag", "", Bottom, Vector2.up * 36,
                    new Vector2(105, 48), 32, Ink, TextAnchor.MiddleCenter, withOutline: false);
                lockIcons[i] = UiKit.Icon(slot, "Lock", padlock, Bottom, Vector2.up * 135, Vector2.one * 97);
                adBadges[i] = UiKit.Icon(slot, "Ad", video, Bottom, Vector2.up * 135, Vector2.one * 85);
                targets[i] = UiKit.Icon(slot, "CanStack", arrow, Bottom, Vector2.zero, new Vector2(70, 42));
                readyMarks[i] = UiKit.Icon(slot, "Ready", Check, Bottom, Vector2.up * (LaneH - 39), Vector2.one * 70);
            }
            PlaceLanes();
        }

        void PlaceLanes()
        {
            for (int i = 0; i < lanes.Length; i++)
            {
                float x = LaneX(i);
                lanes[i].rectTransform.sizeDelta = new Vector2(LanePitch, LaneH);
                lanes[i].rectTransform.anchoredPosition = new Vector2(x, ScreenFit.BottomPad + BoxBase + LaneH * .5f);
                readyMarks[i].rectTransform.anchoredPosition = Vector2.up * (LaneH - 39);
            }
        }

        public static Vector2 SlotPosition(int row, int count)
        {
            int fromBottom = Mathf.Max(0, count - 1 - row);
            return Vector2.up * (StackPad + FoldHeight * .5f + fromBottom * Step);
        }

        public Vector3 SlotWorld(int column, int fromBottom)
        {
            RectTransform stack = stacks[column];
            return stack.TransformPoint(SlotPosition(0, fromBottom + 1) - Vector2.up * (stack.rect.height * .5f));
        }

        public void ShowCount(int column, int count)
        {
            tags[column].text = count + "/" + PackBoard.ColumnHeight;
        }

        public void PaintLane(int column, bool open, bool ad, bool ready, bool selected, int count, bool canReceive)
        {
            var skin = boxSkins[!open ? 3 : selected ? 1 : ready || canReceive ? 2 : 0];
            boxes[column].sprite = rims[column].sprite = skin;
            lockIcons[column].enabled = !open && !ad;
            adBadges[column].enabled = !open && ad;
            if (open) ShowCount(column, count);
            else tags[column].text = ad ? "临时箱" : column == PackBoard.SecondUnlock ? "2辆后" : "1辆后";
            // A blank patch of wall above a locked bin must never start a video.
            lanes[column].raycastPadding = open ? Vector4.zero : new Vector4(0, 0, 0, LaneH - 198f);
            readyMarks[column].enabled = ready;
            targets[column].enabled = canReceive;
            if (canReceive)
                targets[column].rectTransform.anchoredPosition = Vector2.up * (count == 0
                    ? 153f : SlotPosition(0, count).y + FoldHeight * .5f + 39f);
        }

        void BuildCar()
        {
            carRoot = UiKit.Rect(transform, "Car", new Vector2(0.5f, 0f), new Vector2(0f, CarFloor), new Vector2(600f, 300f));
            carRoot.pivot = new Vector2(0.5f, 0f);
            Image shadow = UiKit.Icon(carRoot, "Shadow", UiKit.Circle, new Vector2(0.5f, 0f), new Vector2(0f, 6f),
                new Vector2(560f, 36f));
            shadow.preserveAspect = false;
            shadow.color = new Color(0.3f, 0.22f, 0.24f, 0.25f);
            carBody = UiKit.Icon(carRoot, "Body", carSprites[0], new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600f, 300f));
            carBody.preserveAspect = false;
            carBody.rectTransform.anchorMin = Vector2.zero;
            carBody.rectTransform.anchorMax = Vector2.one;
            carBody.rectTransform.offsetMin = Vector2.zero;
            carBody.rectTransform.offsetMax = Vector2.zero;
            Sprite keySprite = Ui3DKits.GetSprite("lobby_cat");
            driver = UiKit.Icon(carBody.transform, "Driver", keySprite, new Vector2(0f, 0f),
                Vector2.zero, new Vector2(60f, 60f));
            for (int i = 0; i < seats.Length; i++)
            {
                seats[i] = UiKit.Icon(carBody.transform, "Seat_" + i, seatSprite, new Vector2(0f, 0f), Vector2.zero,
                    new Vector2(80f, 80f));
                seatIcons[i] = UiKit.Icon(seats[i].transform, "Dress", null, new Vector2(0.5f, 0.5f), new Vector2(0f, 2f),
                    new Vector2(70f, 70f));
                seatIcons[i].enabled = false;
                seatChecks[i] = UiKit.Icon(seats[i].transform, "Ok", Check, new Vector2(1f, 0f), new Vector2(-4f, 6f),
                    new Vector2(34f, 36f));
                seatChecks[i].enabled = false;
            }
        }

        /// <summary>换成第 car 辆车，座位按窗户那一排均分。</summary>
        public void ShowCar(int car)
        {
            car = Mathf.Clamp(car, 0, PackBoard.CarCount - 1);
            Sprite sprite = carSprites[car];
            float h = CarHeights[car];
            float w = sprite != null ? h * sprite.rect.width / sprite.rect.height : h * 2f;
            if (w > CarMaxW)
            {
                h *= CarMaxW / w;
                w = CarMaxW;
            }
            carRoot.sizeDelta = new Vector2(w, h);
            carRoot.anchoredPosition = new Vector2(0f, CarFloor + ScreenFit.BottomPad);
            carRoot.localScale = Vector3.one;
            carRoot.localRotation = Quaternion.identity;
            carBody.sprite = sprite;
            Transform shadow = carRoot.Find("Shadow");
            if (shadow != null) ((RectTransform)shadow).sizeDelta = new Vector2(w * 0.92f, 36f);

            Vector4 dw = DriverWindows[car];
            if (driver != null)
            {
                float kh = Mathf.Min((dw.w - dw.y) * h, (dw.z - dw.x) * w);
                driver.rectTransform.sizeDelta = new Vector2(kh * 0.96f, kh * 0.96f);
                driver.rectTransform.anchoredPosition = new Vector2((dw.x + dw.z) * 0.5f * w, (dw.y + dw.w) * 0.5f * h);
            }

            int count = PackBoard.SeatsOf(car);
            Vector4[] bands = SeatBands[car];
            int perRow = Mathf.CeilToInt(count / (float)bands.Length);
            int index = 0;
            for (int b = 0; b < bands.Length; b++)
            {
                Vector4 band = bands[b];
                float bw = (band.z - band.x) * w;
                float bh = (band.w - band.y) * h;
                int n = Mathf.Min(perRow, count - index);
                float size = Mathf.Min(bw / n * 0.9f, bh * 1.04f);
                float gap = bw / n;
                for (int k = 0; k < n; k++, index++)
                {
                    RectTransform seat = seats[index].rectTransform;
                    seat.gameObject.SetActive(true);
                    seat.sizeDelta = new Vector2(size, size);
                    seat.anchoredPosition = new Vector2(band.x * w + gap * (k + 0.5f), (band.y + band.w) * 0.5f * h);
                    seat.localScale = Vector3.one;
                    seatIcons[index].rectTransform.sizeDelta = new Vector2(size * 0.86f, size * 0.86f);
                    seatChecks[index].rectTransform.sizeDelta = new Vector2(size * 0.44f, size * 0.47f);
                    SetSeat(index, null);
                }
            }
            for (; index < seats.Length; index++)
                seats[index].gameObject.SetActive(false);
        }

        public void SetSeat(int index, Sprite dress)
        {
            if (index < 0 || index >= seats.Length || seats[index] == null) return;
            seats[index].color = new Color(1f, 1f, 1f, dress == null ? .55f : 0f);
            seatIcons[index].sprite = dress;
            seatIcons[index].enabled = dress != null;
            seatChecks[index].enabled = dress != null;
        }

        public Vector3 SeatWorld(int index)
        {
            if (index < 0 || index >= seats.Length || seats[index] == null) return carRoot.position;
            return seats[index].transform.position;
        }

        public RectTransform SeatRect(int index) =>
            index >= 0 && index < seats.Length && seats[index] != null ? seats[index].rectTransform : null;

        public float CarWidth => carRoot != null ? carRoot.sizeDelta.x : 600f;

        // ------------------------------------------------------------ 进度条

        void BuildTrack()
        {
            Image line = UiKit.Icon(transform, "Track", Ui3DKits.GetSprite("soft_counter"), new Vector2(.5f, 0f),
                new Vector2(0f, TrackY), new Vector2(TrackW, 30));
            line.preserveAspect = false;
            line.color = new Color32(235, 179, 116, 255);
            track = line.rectTransform;
            trackFill = UiKit.Icon(track, "Fill", Ui3DKits.GetSprite("atelier_badge_ready"), new Vector2(0f, .5f),
                Vector2.zero, Vector2.zero);
            trackFill.preserveAspect = false;
            trackFill.rectTransform.pivot = new Vector2(0f, .5f);
            for (int i = 0; i < nodes.Length; i++)
            {
                var node = UiKit.Icon(track, "Stop_" + i, Ui3DKits.GetSprite("lobby_tile"), new Vector2(0f, .5f),
                    new Vector2(NodeX(i), 0f), Vector2.one * 112f);
                nodes[i] = node;
                materialIcons[i] = UiKit.Icon(node.transform, "Material", null, Vector2.one * .5f, Vector2.up * 4, Vector2.one * 88f);
                nodeChecks[i] = UiKit.Icon(node.transform, "Check", Check, new Vector2(1, 1),
                    new Vector2(-12f, -12f), Vector2.one * 54f);
                nodeChecks[i].enabled = false;
            }
        }

        static float NodeX(int i) => 40f + i * (TrackW - 80f) / (PackBoard.CarCount - 1);

        /// <summary>done 辆已送走，当前这辆坐了 seats / total。</summary>
        public void SetProgress(int done, int seatsFilled, int seatsTotal)
        {
            bool finished = done >= nodes.Length;
            float progress = finished ? 1f : (done + seatsFilled / (float)Mathf.Max(1, seatsTotal)) / nodes.Length;
            trackFill.rectTransform.sizeDelta = new Vector2(TrackW * progress, 20f);
            for (int i = 0; i < nodes.Length; i++)
            {
                bool past = i < done, active = i == done;
                nodes[i].sprite = active ? selectedTile : normalTile;
                nodes[i].color = past ? new Color32(182, 249, 214, 255) : Color.white;
                nodes[i].rectTransform.localScale = Vector3.one * (active ? 1.12f : 1f);
                nodeChecks[i].enabled = past;
            }
        }

        Sprite selectedTile, normalTile;
        public RectTransform Node(int i) => i >= 0 && i < nodes.Length && nodes[i] != null ? nodes[i].rectTransform : null;

        // ------------------------------------------------------------ 按钮和提示

        void BuildButtons()
        {
            boardButton = ActionButton("上车", "soft_bar_lime", -238f, Color.white);
            refillButton = ActionButton("补充", "soft_bar_rose", 238f, Color.white);
            boardCaption = boardButton.GetComponentInChildren<Text>();
            refillCaption = refillButton.GetComponentInChildren<Text>();
            urgentFold = UiKit.Icon(boardButton.transform, "Priority", Mystery, Vector2.one * .5f,
                new Vector2(-67, 7), new Vector2(107, 82));
            urgentFold.raycastTarget = false;
            urgentFold.enabled = false;
        }

        Button ActionButton(string caption, string spriteKey, float x, Color ink)
        {
            Button button = Ui3DKits.MakeJellyButton(transform, "Btn_" + caption, spriteKey, caption,
                new Vector2(0.5f, 0f), new Vector2(x, ButtonY), new Vector2(418f, 136f),
                50, ink, outlineText: true, pressedScale: 0.92f);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -6f));
            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
                Ui3DKits.AddSoftShadow(label, new Vector2(0f, -3f), Ui3DKits.CocoaShadow);
            return button;
        }

        void BuildTop(RectTransform safe)
        {
            topBar = UiKit.Stretch(safe != null ? safe : (RectTransform)transform, "PackTop");
            const float y = -70f;
            var sideSize = new Vector2(216, 96);
            backButton = Ui3DKits.MakeJellyButton(topBar, "Back", "soft_counter", "返回",
                new Vector2(0, 1), new Vector2(134, y), sideSize, 38, Ink, outlineText: false);
            rulesButton = Ui3DKits.MakeJellyButton(topBar, "TitlePlaque", "soft_bar_rose", "衣橱专车",
                new Vector2(.5f, 1f), new Vector2(0, y), new Vector2(396, 116), 51, Color.white);
            title = rulesButton.GetComponentInChildren<Text>();

            stepNormal = Ui3DKits.GetSprite("soft_bar_blue");
            stepAlert = Ui3DKits.GetSprite("soft_bar_rose");
            stepBadge = UiKit.Icon(topBar, "Budget", stepNormal, Vector2.one, new Vector2(-134, y), sideSize);
            stepBadge.preserveAspect = false;
            stepLabel = Ui3DKits.MakeText(stepBadge.transform, "Steps", "", Vector2.one * .5f, Vector2.up * 5f,
                new Vector2(192, 64), 38, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.AddSoftShadow(stepLabel, Vector2.down * 3);
        }

        void BuildHint()
        {
            var center = Vector2.one * .5f;
            var size = new Vector2(652, 152);
            var frame = UiKit.Icon(topBar, "HintBox", null, new Vector2(.5f, 1), Vector2.down * 223f, size);
            Ui3DKits.ApplySprite(frame, "salon_frame", size);
            Ui3DKits.AddSoftShadow(frame, Vector2.down * 6, new Color32(25, 46, 90, 80));
            hintBox = frame.gameObject.AddComponent<CanvasGroup>();
            hintBox.blocksRaycasts = false;
            hintIcon = UiKit.Icon(frame.transform, "Icon", null, center, new Vector2(-246, 4), Vector2.one * 104);
            hintLabel = Ui3DKits.MakeText(frame.transform, "Message", "", center, new Vector2(54, 4),
                new Vector2(458, 98), 37, Ink, TextAnchor.MiddleCenter, withOutline: false);
            hintLabel.resizeTextForBestFit = true;
            hintLabel.resizeTextMinSize = 30;
            hintLabel.resizeTextMaxSize = 37;
            hintBox.gameObject.SetActive(false);
        }

        public void SetRewards(int used, WardrobeService inventory)
        {
            selectedTile = Ui3DKits.GetSprite("soft_mango");
            normalTile = Ui3DKits.GetSprite("lobby_tile");
            for (int i = 0; i < nodes.Length; i++)
            {
                int[] mats = CraftCatalog.PackMaterials(used, i);
                int m = Mathf.Max(0, System.Array.FindIndex(mats, count => count > 0));
                string status = inventory.PackStageClaimed(i) ? "已领取" : !inventory.Fits(mats) ? "已满" : "×" + mats[m];
                preview[i] = CraftCatalog.MatNames[m].Replace("染料", "") + " " + status;
                materialIcons[i].sprite = CraftView.MatIcon(db, m);
            }
        }

        /// <summary>按当前屏幕高度和安全区摆位置。每次进页面调一次。</summary>
        public void Fit()
        {
            ShowHint(null);
            FitBackdrop();
            PlaceLanes();
            float pad = ScreenFit.BottomPad;
            if (boardButton != null) ((RectTransform)boardButton.transform).anchoredPosition = new Vector2(-238f, ButtonY + pad);
            if (refillButton != null) ((RectTransform)refillButton.transform).anchoredPosition = new Vector2(238f, ButtonY + pad);
            if (track != null) track.anchoredPosition = new Vector2(0f, TrackY + pad);
            if (carRoot != null) carRoot.anchoredPosition = new Vector2(carRoot.anchoredPosition.x, CarFloor + pad);
            if (popupLayer != null) popupLayer.SetAsLastSibling();
        }

        public void SetActions(bool canBoard, bool canRefill)
        {
            boardHot = canBoard;
            Tint(boardButton, canBoard);
            Tint(refillButton, canRefill);
        }

        static void Tint(Button button, bool on)
        {
            if (button == null) return;
            var image = button.targetGraphic as Image;
            if (image != null) image.color = on ? Color.white : new Color(.78f, .83f, .79f, .9f);
        }

        void LateUpdate()
        {
            if (daily && lowSteps)
                stepBadge.rectTransform.localScale = Vector3.one * (1f + .045f * Mathf.Sin(Time.unscaledTime * 7f));
            if (boardButton != null)
            {
                var squish = boardButton.GetComponent<Ui3DPressSquish>();
                if (squish != null)
                    squish.RestScale = boardHot ? 1.035f + Mathf.Sin(Time.unscaledTime * 5.6f) * 0.04f : 1f;
            }
        }

        public void ShowHint(string message, float hold = 1.8f, Sprite icon = null)
        {
            if (hintRoutine != null) StopCoroutine(hintRoutine);
            hintRoutine = null;
            bool show = isActiveAndEnabled && !string.IsNullOrEmpty(message);
            hintBox.gameObject.SetActive(show);
            if (!show) return;
            hintLabel.text = message;
            hintIcon.sprite = icon != null ? icon : Ui3DKits.GetSprite("lobby_cat");
            hintRoutine = StartCoroutine(AnimateHint(hold));
        }

        IEnumerator AnimateHint(float hold)
        {
            hintBox.alpha = 1f;
            for (float t = 0; t < .17f; t += Time.unscaledDeltaTime)
            {
                hintBox.transform.localScale = Vector3.one * (.8f + .2f * Ease.OutBack(t / .17f, 1.8f));
                yield return null;
            }
            hintBox.transform.localScale = Vector3.one;
            yield return new WaitForSecondsRealtime(hold);
            for (float t = 0; t < .18f; t += Time.unscaledDeltaTime)
            {
                hintBox.alpha = 1 - t / .18f;
                yield return null;
            }
            hintBox.gameObject.SetActive(false);
            hintRoutine = null;
        }

        public void Wire(UnityAction onBack, UnityAction onRules, UnityAction onBoard, UnityAction onRefill,
            UnityAction<int> onLane)
        {
            Sfx.BindClick(backButton, onBack);
            Sfx.BindClick(rulesButton, onRules);
            Sfx.BindSilent(boardButton, onBoard);
            Sfx.BindSilent(refillButton, onRefill);
            for (int i = 0; i < lanes.Length; i++)
            {
                int index = i;
                Button button = lanes[i] != null ? lanes[i].GetComponent<Button>() : null;
                Sfx.BindSilent(button, () => onLane?.Invoke(index));
            }
        }

        // ------------------------------------------------------------ 弹窗

        public void ConfirmExit(UnityAction resume, UnityAction leave)
        {
            var center = Vector2.one * .5f;
            var card = Ui3DKits.MakeModalShell(popupLayer, "ConfirmExit", "退出本局？",
                new Vector2(818, 620), "modal_ribbon_rose", out var close, out _, out _, out _, out _);
            UiKit.Icon(card, "Van", Ui3DKits.GetSprite("lobby_event"), center, Vector2.up * 124, Vector2.one * 198);
            Ui3DKits.MakeText(card, "Warning", "退出会用掉这次机会\n已领取的奖励会保留", center,
                Vector2.down * 47, new Vector2(752, 136), 42, Ink, TextAnchor.MiddleCenter, withOutline: false);
            var exit = Ui3DKits.MakeJellyButton(card, "Leave", "soft_bar_blue", "退出本局",
                center, new Vector2(-196, -201), new Vector2(342, 128), 47, Color.white);
            var stay = Ui3DKits.MakeJellyButton(card, "Stay", "soft_bar_lime", "继续整理",
                center, new Vector2(179, -201), new Vector2(376, 128), 47, Color.white);
            bool closed = false;
            void Choose(UnityAction choice)
            {
                if (closed) return;
                closed = true;
                UiKit.Discard(card.parent);
                choice();
            }
            Sfx.BindClick(close, () => Choose(resume));
            Sfx.BindClick(stay, () => Choose(resume));
            Sfx.BindClick(exit, () => Choose(leave));
        }

        public struct PopupItem
        {
            public Sprite Icon;
            public int Count;
            public string Name;
            public bool Full;
        }

        public Vector3 RewardOrigin { get; private set; }

        // 单车开箱和整趟回顾共用领取流程，卡关救援仍单独展示。
        public IEnumerator Popup(string title, string sub, List<PopupItem> items, string primary, UnityAction onPrimary,
            string ad, UnityAction onAd, int car)
        {
            RectTransform layer = UiKit.Stretch(popupLayer, "Popup");
            layer.SetAsLastSibling();
            Image dim = layer.gameObject.AddComponent<Image>();
            dim.color = new Color(0.06f, 0.07f, 0.23f, 0f);
            dim.raycastTarget = true;

            yield return Results(layer, dim, title, sub, items, primary, onPrimary, ad, onAd, car);
        }

        IEnumerator Results(RectTransform layer, Image dim, string title, string sub, List<PopupItem> items,
            string primary, UnityAction onPrimary, string secondary, UnityAction onSecondary, int car)
        {
            bool summary = car < 0;
            bool closed = false, skip = false;
            var tap = layer.gameObject.AddComponent<Button>();
            tap.targetGraphic = dim;
            tap.transition = Selectable.Transition.None;
            tap.onClick.AddListener(() => skip = true);
            var center = Vector2.one * .5f;
            var boardSize = new Vector2(982, 1670);
            var card = UiKit.Rect(layer, "Card", center, Vector2.zero, boardSize);
            Ui3DKits.FitBoardToSafeArea(card, boardSize, 0);
            var confetti = BoardFx.Create(layer, db);
            confetti.transform.SetAsFirstSibling();
            var show = new RewardShow(card, 168, -102, summary ? 477 : 315);
            var crest = UiKit.Icon(card, "Crest", summary ? Ui3DKits.GetSprite("cloud_kitten") : carSprites[car],
                center, Vector2.up * 659, summary ? new Vector2(302, 258) : new Vector2(353, 210));
            // 巴士长度不一，以车轮落在缎带上的位置为准。
            float crestY = summary ? 667 : 581 + 176.5f * carSprites[car].rect.height / carSprites[car].rect.width;
            show.Banner.SetAsLastSibling();
            show.Header(title, 483);

            int total = 0;
            var prizes = new RectTransform[items.Count];
            var rest = new Vector2[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (!item.Full) total += item.Count;
                float x = i - (items.Count - 1) * .5f;
                rest[i] = new Vector2(230 * x, summary ? 181 - 29 * Mathf.Abs(x) : 172);
                if (summary)
                {
                    prizes[i] = UiKit.Rect(card, "Receipt_" + i, center, rest[i], Vector2.one * 214);
                    CraftView.BuildReward(prizes[i], item.Icon, item.Full ? 0 : item.Count);
                }
                else
                {
                    var hero = UiKit.Icon(card, "Hero", item.Icon, center, rest[i], Vector2.one * 349);
                    prizes[i] = hero.rectTransform;
                    Ui3DKits.AddSoftShadow(hero, Vector2.down * 10, new Color32(27, 19, 53, 128));
                    if (item.Full) hero.color = new Color(.76f, .76f, .85f, 1);
                }
            }

            string caption = summary ? (total > 0 ? "共收下 " + total + " 件材料" : "材料库存已满")
                : items[0].Name + (items[0].Full ? " · 已满" : " ×" + items[0].Count);
            var details = UiKit.Rect(card, "Details", center, Vector2.down * 293, new Vector2(945, 184));
            var line = Ui3DKits.MakeText(details, "Count", caption, center, Vector2.up * 40,
                new Vector2(938, 93), 62, new Color32(255, 233, 144, 255), withOutline: false);
            Ui3DKits.AddSoftShadow(line, Vector2.down * 4);
            bool upcoming = !summary && car + 1 < nodes.Length;
            if (!summary) sub = upcoming ? "下一车  " + preview[car + 1] : "全部送达！";
            var hint = Ui3DKits.MakeBodyText(details, "Sub", sub, center, new Vector2(upcoming ? 46 : 0, -49),
                new Vector2(908, 70), 42, Color.white);
            if (upcoming)
                UiKit.Icon(details, "Next", materialIcons[car + 1].sprite, center,
                    new Vector2(-hint.preferredWidth * .5f, -49), Vector2.one * 79);
            var main = Ui3DKits.MakeJellyButton(card, "Btn_" + primary, "soft_bar_lime", primary,
                center, Vector2.down * 519, new Vector2(714, 176), 65, Color.white);
            var side = string.IsNullOrEmpty(secondary) ? null : PopupButton(card, secondary,
                Vector2.down * 702, summary ? "soft_bar_blue" : "soft_bar_mango", Color.white, !summary);
            void Choose(UnityAction onClick)
            {
                if (closed) return;
                closed = true;
                RewardOrigin = prizes[0].position;
                onClick?.Invoke();
            }
            Sfx.BindClick(main, () => Choose(onPrimary));
            if (side != null) Sfx.BindClick(side, () => Choose(onSecondary));
            float speed = summary ? 1.12f : 1.62f;
            float t = 0, last = 0;
            var start = Vector2.down * 467;
            while (!closed && t < RewardShow.Ready)
            {
                t = skip ? RewardShow.Ready : Mathf.Min(RewardShow.Ready, t + Time.deltaTime * speed);
                dim.color = RewardShow.Shade(t);
                show.Pose(t, start, summary);
                float pop = RewardShow.Pop((t - .08f) / .33f);
                crest.rectTransform.localScale = Vector3.one * pop;
                crest.rectTransform.anchoredPosition = new Vector2(summary ? 0 : 355 * (1 - pop), 496 + (crestY - 496) * pop);
                if (!summary && !skip && last < RewardShow.Land && t >= RewardShow.Land) Sfx.Play(SfxId.GiftLand);
                if (last < RewardShow.Open && t >= RewardShow.Open)
                {
                    Sfx.Play(summary ? SfxId.Confetti : SfxId.StageReward);
                    WxBridge.Vibrate(summary ? WxBridge.Buzz.Medium : WxBridge.Buzz.Light);
                    confetti.Confetti(card.position, summary ? 40 : 21, 1860, 1.38f);
                }
                if (summary && !skip) RewardShow.Chime(last, t, prizes.Length, .75f);
                for (int i = 0; i < prizes.Length; i++) show.Prize(prizes[i], rest[i], t, i);
                details.localScale = Vector3.one * RewardShow.Pop((t - .82f) / .21f);
                RewardHud.Enter(main, (t - .91f) / .24f);
                if (side != null) RewardHud.Enter(side, (t - 1f) / .22f);
                last = t;
                yield return null;
            }
            if (!closed) main.gameObject.AddComponent<Ui3DBreathe>();
            while (!closed)
            {
                t += Time.deltaTime;
                show.Idle(t);
                for (int i = 0; i < prizes.Length; i++)
                    prizes[i].anchoredPosition = rest[i] + Vector2.up * (7 * Mathf.Sin(2.3f * t + i * .79f));
                yield return null;
            }
            var fade = layer.gameObject.AddComponent<CanvasGroup>();
            var scale = card.localScale;
            for (float exit = 0; exit < .16f; exit += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0, 1, exit / .16f);
                card.localScale = scale * (1 - .145f * k);
                fade.alpha = 1 - k;
                yield return null;
            }
            UiKit.Discard(layer);
        }

        Button PopupButton(RectTransform parent, string caption, Vector2 at, string spriteKey, Color ink, bool adBadge, bool large = false)
        {
            Button button = Ui3DKits.MakeJellyButton(parent, "Btn_" + caption, spriteKey, caption,
                new Vector2(0.5f, 0.5f), at, large ? new Vector2(606f, 154f) : new Vector2(516f, 130f), 50, ink,
                outlineText: true, pressedScale: 0.92f);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -6f));
            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = Ui3DKits.T3;
                label.resizeTextMaxSize = large ? 54 : 44;
                if (adBadge)
                {
                    Sprite adSp = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoAdPlay, false);
                    if (adSp != null)
                    {
                        Image ico = UiKit.Icon(button.transform, "AdIcon", adSp, new Vector2(0f, 0.5f),
                            new Vector2(large ? 139f : 104f, 4f), new Vector2(66f, 66f));
                        ico.preserveAspect = true;
                        ico.raycastTarget = false;
                        label.rectTransform.anchoredPosition = new Vector2(32f, 4f);
                        label.rectTransform.sizeDelta = new Vector2(270f, 80f);
                    }
                }
            }
            return button;
        }

    }
}
