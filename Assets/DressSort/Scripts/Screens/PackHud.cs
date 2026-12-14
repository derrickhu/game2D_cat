using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>衣橱专车活动。补给区和车队之间放置七条分拣槽。</summary>
    public class PackHud : MonoBehaviour
    {
        public const float LaneW = 136f;
        // On taller displays spread the eight dresses without changing the hit columns.
        public static float LaneH => 596f + (Step - 60f) * (PackBoard.ColumnHeight - 1);
        public const float LanePitch = 148f;
        public const float Item = 104f;
        public static float Step => 60f + Mathf.Clamp(
            (ScreenFit.CanvasH - ScreenFit.DesignH - ScreenFit.TopPad - ScreenFit.BottomPad) * .10f, 0, 36);
        public const float StackPad = 14f;
        const float ButtonY = 100f;
        const float TrackY = 240f;
        const float CarFloor = 300f;
        const int QueueShown = 3;

        static readonly Color LaneIdle = new Color32(255, 250, 242, 215);
        static readonly Color LaneSelected = new Color32(255, 226, 132, 255);
        static readonly Color LaneReady = new Color32(142, 238, 198, 255);
        static readonly Color LaneLocked = new Color32(174, 152, 138, 215);
        static readonly Color LaneAd = new Color32(116, 218, 212, 240);
        static readonly Color NodeIdle = new Color32(255, 246, 232, 255);
        RectTransform well;
        Text loadLabel;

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
        static readonly float[] CarHeights = { 362f, 325f, 310f, 386f };
        const float CarMaxW = 980f;

        GameDatabase db;
        Sprite seatSprite;
        Sprite laneSprite;
        Sprite[] carSprites = new Sprite[PackBoard.CarCount];

        public Sprite Mystery { get; private set; }
        public Sprite Check { get; private set; }
        public Sprite Crown { get; private set; }

        public RectTransform topBar;
        public Button backButton;
        public Button restartButton;

        public RectTransform machine;
        public Image washer;
        public Image gate;
        public Image[] queue = new Image[QueueShown];

        public Image[] lanes = new Image[PackBoard.ColumnCount];
        public RectTransform[] stacks = new RectTransform[PackBoard.ColumnCount];
        public Image[] chevrons = new Image[PackBoard.ColumnCount];
        public Image[] lockIcons = new Image[PackBoard.ColumnCount];
        public Text[] lockLabels = new Text[PackBoard.ColumnCount];
        public Image[] adBadges = new Image[PackBoard.ColumnCount];
        public Image[] readyMarks = new Image[PackBoard.ColumnCount];

        public RectTransform carRoot;
        public Image carBody;
        public Image driverKey;
        public Image[] seats = new Image[PackBoard.MaxSeats];
        public Image[] seatIcons = new Image[PackBoard.MaxSeats];
        public Image[] seatChecks = new Image[PackBoard.MaxSeats];
        public RectTransform track;
        public Image trackFill;
        public Image[] nodes = new Image[PackBoard.CarCount];
        public Image[] nodeCars = new Image[PackBoard.CarCount];
        public Image[] nodeChecks = new Image[PackBoard.CarCount];
        const float TrackW = 720f;

        public Button boardButton;
        public Button refillButton;
        bool boardHot;

        public Image toastPlate;
        public Text toastLabel;
        public Text playsLabel;
        Coroutine toastRoutine;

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
            Mystery = Ui3DKits.GetSprite("berry_gift") ?? Resources.Load<Sprite>("Dress3D/Board25D/prop_mystery_box") ?? Res("mystery");
            Crown = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoCrown, false) ?? Res("crown");
            Check = Ui3DKits.GetSprite("stage_done") ?? db.packCheck;
            seatSprite = Res("seat");
            laneSprite = Res("lane");
            for (int i = 0; i < carSprites.Length; i++)
                carSprites[i] = Ui3DKits.GetSprite("berry_bus_" + i) ?? Res("car_" + i);

            BuildBackdrop();
            BuildMachine();
            BuildLanes();
            BuildCar();
            BuildTrack();
            BuildButtons();
            BuildToast();
            BuildTop(safe);

            fxLayer = UiKit.Stretch(transform, "FxHost");
            popupLayer = UiKit.Stretch(transform, "Popups");
        }

        // ------------------------------------------------------------ 背景

        void BuildBackdrop()
        {
            UiKit.Backdrop(transform, Ui3DKits.GetSprite("berry_bg"));
            var wellImg = UiKit.Backdrop(transform, Ui3DKits.GetSprite("atelier_niche"));
            wellImg.type = Image.Type.Sliced;
            wellImg.preserveAspect = false;
            wellImg.pixelsPerUnitMultiplier = 0.72f;
            wellImg.color = Color.white;
            well = wellImg.rectTransform;
        }

        void BuildMachine()
        {
            machine = UiKit.Rect(transform, "Supply", new Vector2(.5f, 1f), Vector2.zero, new Vector2(840, 144));
            gate = UiKit.Icon(machine, "Queue", Ui3DKits.GetSprite("soft_counter"), Vector2.one * .5f,
                Vector2.zero, new Vector2(394, 132));
            gate.preserveAspect = false;
            for (int i = 0; i < queue.Length; i++)
                queue[i] = UiKit.Icon(gate.transform, "Queue_" + i, Mystery, new Vector2(.5f, 0f),
                    QueueSlot(i), Vector2.one * 108);
            washer = UiKit.Icon(machine, "Van", Ui3DKits.GetSprite("lobby_event"), Vector2.one * .5f,
                new Vector2(-316, 0), new Vector2(186, 150));
            loadLabel = Ui3DKits.MakeText(machine, "Load", "", Vector2.one * .5f, new Vector2(329, 0),
                new Vector2(244, 90), 40, Ui3DKits.Cocoa, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: Ui3DKits.CreamOutline);
        }

        public Vector2 QueueSlot(int i) => new Vector2((i - 1) * 111, 70);

        /// <summary>补充的衣服从门底下出来。</summary>
        public Vector3 GateMouth()
        {
            if (gate == null) return transform.position;
            return gate.rectTransform.TransformPoint(new Vector3(-111, -35, 0));
        }

        float LaneCenterFromTop()
        {
            float height = Mathf.Max(ScreenFit.CanvasH, ScreenFit.DesignH);
            return (ScreenFit.TopPad + 422 + height - ScreenFit.BottomPad - 738) * .5f;
        }

        void FitMachine()
        {
            float center = LaneCenterFromTop();
            float top = ScreenFit.TopPad + 160;
            machine.anchoredPosition = new Vector2(0, -(top + center - LaneH * .5f - 56) * .5f);
            well.offsetMax = new Vector2(-9, -top);
            well.offsetMin = new Vector2(9, ScreenFit.BottomPad + 270);
        }

        void BuildLanes()
        {
            Sprite lockSprite = Ui3DKits.GetSprite("atelier_lock") ?? Resources.Load<Sprite>("Dress3D/Board25D/prop_gold_lock") ?? (db != null ? db.packLock : null);
            Sprite adSprite = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoAdPlay, false) ?? (db != null ? db.packAd : null);
            for (int i = 0; i < PackBoard.ColumnCount; i++)
            {
                Image face = UiKit.Icon(transform, "Lane_" + i, laneSprite != null ? laneSprite : Ui3DKits.GetSprite(Ui3DKits.Keys.CardSlot, false) ?? UiKit.Rounded,
                    new Vector2(0.5f, 1f), Vector2.zero, new Vector2(LaneW, LaneH));
                face.preserveAspect = false;
                face.type = Image.Type.Sliced;
                face.color = LaneIdle;
                face.raycastTarget = true;
                var button = face.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                button.transition = Selectable.Transition.None;
                lanes[i] = face;

                chevrons[i] = UiKit.Icon(face.transform, "Chevron", Res("chevron"), new Vector2(0.5f, 1f),
                    new Vector2(0f, -26f), new Vector2(54f, 36f));
                stacks[i] = UiKit.Stretch(face.transform, "Stack");

                lockIcons[i] = UiKit.Icon(face.transform, "Lock", lockSprite, new Vector2(0.5f, .5f),
                    new Vector2(0f, 108f), new Vector2(80f, 84f));
                lockIcons[i].preserveAspect = true;
                lockLabels[i] = Ui3DKits.MakeText(face.transform, "LockText", "", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, -30f), new Vector2(LaneW, 180f), 34, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
                lockLabels[i].lineSpacing = 0.92f;
                adBadges[i] = UiKit.Icon(face.transform, "Ad", adSprite, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 108f), new Vector2(68f, 68f));
                adBadges[i].preserveAspect = true;
                readyMarks[i] = UiKit.Icon(face.transform, "Ready", Check, new Vector2(0.5f, 1f),
                    new Vector2(0f, -36f), new Vector2(76f, 82f));
                readyMarks[i].enabled = false;
                lockIcons[i].gameObject.SetActive(false);
                lockLabels[i].gameObject.SetActive(false);
                adBadges[i].gameObject.SetActive(false);
            }
            PlaceLanes();
        }

        void PlaceLanes()
        {
            float center = LaneCenterFromTop();
            for (int i = 0; i < lanes.Length; i++)
            {
                if (lanes[i] == null) continue;
                float x = (i - (PackBoard.ColumnCount - 1) * 0.5f) * LanePitch;
                lanes[i].rectTransform.sizeDelta = new Vector2(LaneW, LaneH);
                lanes[i].rectTransform.anchoredPosition = new Vector2(x, -center);
            }
        }

        /// <summary>第 row 件（从顶上数）在列里的本地位置，列一共 count 件。</summary>
        public static Vector2 SlotPosition(int row, int count)
        {
            int fromBottom = Mathf.Max(0, count - 1 - row);
            return new Vector2(0f, StackPad + Item * 0.5f + fromBottom * Step);
        }

        /// <summary>列顶上第 depth 个空位（0 是紧贴着现有衣服那一格）的世界坐标。</summary>
        public Vector3 SlotWorld(int column, int fromBottom)
        {
            RectTransform stack = stacks[column];
            var local = new Vector2(0f, StackPad + Item * 0.5f + fromBottom * Step);
            Vector2 pivotOffset = new Vector2(0f, -stack.rect.height * 0.5f);
            return stack.TransformPoint(local + pivotOffset);
        }

        public void PaintLane(int column, bool open, bool ad, bool ready, bool selected, string lockText)
        {
            Image face = lanes[column];
            if (face == null) return;
            face.color = !open ? (ad ? LaneAd : LaneLocked)
                : ready ? LaneReady
                : selected ? LaneSelected
                : LaneIdle;
            if (chevrons[column] != null) chevrons[column].gameObject.SetActive(open && !ready);
            if (lockIcons[column] != null) lockIcons[column].gameObject.SetActive(!open && !ad);
            if (adBadges[column] != null) adBadges[column].gameObject.SetActive(!open && ad);
            if (lockLabels[column] != null)
            {
                lockLabels[column].gameObject.SetActive(!open);
                lockLabels[column].text = ad ? "临时\n解锁" : lockText?.Replace("辆车后解锁", "辆后\n解锁");
                lockLabels[column].rectTransform.anchoredPosition = new Vector2(0f, -16f);
            }
            if (readyMarks[column] != null) readyMarks[column].enabled = ready;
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
            Sprite keySprite = Resources.Load<Sprite>("Dress3D/Board25D/prop_wing_key") ?? (db != null ? db.gameKey : null);
            driverKey = UiKit.Icon(carBody.transform, "Key", keySprite, new Vector2(0f, 0f),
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
            if (driverKey != null)
            {
                float kh = (dw.w - dw.y) * h;
                driverKey.rectTransform.sizeDelta = new Vector2(kh * 0.82f, kh * 0.82f);
                driverKey.rectTransform.anchoredPosition = new Vector2((dw.x + dw.z) * 0.5f * w, (dw.y + dw.w) * 0.5f * h);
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
            Image line = UiKit.Icon(transform, "Track", UiKit.Rounded, new Vector2(0.5f, 0f),
                new Vector2(0f, TrackY), new Vector2(TrackW, 22f));
            line.type = Image.Type.Sliced;
            line.preserveAspect = false;
            line.color = new Color32(186, 138, 92, 255);
            var lineRim = line.gameObject.AddComponent<Outline>();
            lineRim.effectColor = new Color(0.45f, 0.28f, 0.18f, 0.55f);
            lineRim.effectDistance = new Vector2(2f, -2f);
            track = line.rectTransform;

            trackFill = UiKit.Icon(track, "Fill", UiKit.Rounded, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 14f));
            trackFill.type = Image.Type.Sliced;
            trackFill.preserveAspect = false;
            trackFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            trackFill.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            trackFill.color = new Color32(64, 204, 194, 255);

            for (int i = 0; i < nodes.Length; i++)
            {
                Image node = UiKit.Icon(track, "Node_" + i, Ui3DKits.GetSprite("berry_cream"), new Vector2(0f, 0.5f),
                    new Vector2(NodeX(i), 0f), new Vector2(136f, 96f));
                node.preserveAspect = false;
                node.color = NodeIdle;
                var rim = node.gameObject.AddComponent<Outline>();
                rim.effectColor = new Color(0.54f, 0.36f, 0.24f, 0.55f);
                rim.effectDistance = new Vector2(2f, -2f);
                nodes[i] = node;
                Sprite car = carSprites[i];
                float cw = 108f;
                float ch = car != null ? cw * car.rect.height / car.rect.width : 33f;
                nodeCars[i] = UiKit.Icon(node.transform, "Car", car, new Vector2(0.5f, 0.5f), new Vector2(0f, 2f),
                    new Vector2(cw, Mathf.Min(ch, 60f)));
                nodeChecks[i] = UiKit.Icon(node.transform, "Check", Check, new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(70f, 76f));
                nodeChecks[i].enabled = false;
            }
        }

        static float NodeX(int i) => 40f + i * (TrackW - 80f) / (PackBoard.CarCount - 1);

        /// <summary>done 辆已送走，当前这辆坐了 seats / total。</summary>
        public void SetProgress(int done, int seatsFilled, int seatsTotal)
        {
            loadLabel.text = done >= PackBoard.CarCount ? "已送达" : $"上车 {seatsFilled}/{seatsTotal}";
            float k = done >= PackBoard.CarCount ? 1f
                : Mathf.Clamp01((done + (seatsTotal > 0 ? seatsFilled / (float)seatsTotal : 0f)) / (PackBoard.CarCount - 1));
            float x = Mathf.Lerp(0f, NodeX(PackBoard.CarCount - 1) - 4f, k);
            if (trackFill != null) trackFill.rectTransform.sizeDelta = new Vector2(x, 14f);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] == null) continue;
                bool past = i < done;
                bool current = i == done;
                nodes[i].color = past ? new Color(0.72f, 0.93f, 0.68f, 1f) : current ? Color.white : NodeIdle;
                nodes[i].rectTransform.localScale = Vector3.one * (current ? 1.12f : 1f);
                if (nodeChecks[i] != null) nodeChecks[i].enabled = past;
                if (nodeCars[i] != null)
                    nodeCars[i].color = past ? new Color(1f, 1f, 1f, 0.35f) : current ? Color.white : Color.white;
            }
        }

        public RectTransform Node(int i) => i >= 0 && i < nodes.Length && nodes[i] != null ? nodes[i].rectTransform : null;

        // ------------------------------------------------------------ 按钮和提示

        void BuildButtons()
        {
            boardButton = ActionButton("上车", "soft_bar_lime", -238f, Color.white);
            refillButton = ActionButton("补充", "soft_bar_blue", 238f, Color.white);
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

        void BuildToast()
        {
            toastPlate = UiKit.Icon(transform, "Toast", Ui3DKits.GetSprite("soft_counter"),
                new Vector2(.5f, 1f), Vector2.zero, new Vector2(640f, 72f));
            toastPlate.preserveAspect = false;
            Ui3DKits.AddSoftShadow(toastPlate, new Vector2(0f, -5f));
            toastLabel = Ui3DKits.MakeText(toastPlate.transform, "Text", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(608f, 56f), Ui3DKits.T3, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastPlate.gameObject.SetActive(false);
        }

        void BuildTop(RectTransform safe)
        {
            topBar = UiKit.Stretch(safe != null ? safe : (RectTransform)transform, "PackTop");
            backButton = Ui3DKits.MakeJellyButton(topBar, "Back", "soft_bar_blue", "返回",
                new Vector2(0,1), new Vector2(127,-70), new Vector2(206,96), 38, Color.white);
            restartButton = Ui3DKits.MakeJellyButton(topBar, "Restart", "soft_bar_slate", "重开",
                Vector2.one, new Vector2(-127,-70), new Vector2(206,96), 38, Color.white);
            Image plaque = UiKit.Icon(topBar, "TitlePlaque", Ui3DKits.GetSprite("sunlit_level_plaque"),
                new Vector2(.5f, 1f), new Vector2(0f, -68f), new Vector2(408f, 114f));
            plaque.preserveAspect = false;
            plaque.raycastTarget = false;
            Ui3DKits.AddSoftShadow(plaque, new Vector2(0f, -5f), new Color(0.38f, 0.22f, 0.18f, 0.22f));
            Ui3DKits.MakeText(plaque.transform, "Title", "衣橱专车", new Vector2(.5f, .5f), new Vector2(0, 14),
                new Vector2(360, 62), 46, Ui3DKits.Cocoa, TextAnchor.MiddleCenter,
                withOutline: true, outlineColor: Ui3DKits.CreamOutline);
            playsLabel = Ui3DKits.MakeText(plaque.transform, "Today", "", new Vector2(.5f, .5f), new Vector2(0, -28),
                new Vector2(340, 38), 26, Ui3DKits.CocoaSoft, TextAnchor.MiddleCenter, withOutline: false);
        }

        public void SetPlays(int used, int total)
        {
            if (playsLabel == null) return;
            playsLabel.text = "今日 " + Mathf.Max(0, used) + "/" + total;
        }

        /// <summary>按当前屏幕高度和安全区摆位置。每次进页面调一次。</summary>
        public void Fit()
        {
            queueBusy = false;
            foreach (var gift in queue) gift.color = Color.white;
            washer.rectTransform.localRotation = Quaternion.identity;
            ShowToast(null);
            FitMachine();
            PlaceLanes();
            float pad = ScreenFit.BottomPad;
            if (boardButton != null) ((RectTransform)boardButton.transform).anchoredPosition = new Vector2(-238f, ButtonY + pad);
            if (refillButton != null) ((RectTransform)refillButton.transform).anchoredPosition = new Vector2(238f, ButtonY + pad);
            if (track != null) track.anchoredPosition = new Vector2(0f, TrackY + pad);
            if (carRoot != null) carRoot.anchoredPosition = new Vector2(carRoot.anchoredPosition.x, CarFloor + pad);
            if (toastPlate != null)
                toastPlate.rectTransform.anchoredPosition = new Vector2(0f, -(LaneCenterFromTop() - LaneH * 0.5f) + 46f);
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
            if (image != null) image.color = on ? Color.white : new Color(0.76f, 0.72f, 0.74f, 0.94f);
        }

        void LateUpdate()
        {
            if (boardButton != null)
            {
                var squish = boardButton.GetComponent<Ui3DPressSquish>();
                if (squish != null)
                    squish.RestScale = boardHot ? 1.035f + Mathf.Sin(Time.unscaledTime * 5.6f) * 0.04f : 1f;
            }
            if (gate != null && queue != null)
            {
                for (int i = 0; i < queue.Length; i++)
                {
                    if (queue[i] == null || queueBusy) continue;
                    Vector2 slot = QueueSlot(i);
                    slot.y += Mathf.Sin(Time.unscaledTime * 2.2f + i * 1.3f) * 3f;
                    queue[i].rectTransform.anchoredPosition = slot;
                }
            }
        }

        bool queueBusy;

        /// <summary>门里排队的问号往下挪一格，最下面那件掉出门口。</summary>
        public IEnumerator FeedQueue(float duration)
        {
            if (queue == null || queue.Length == 0) yield break;
            queueBusy = true;
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Ease.OutCubic(t / duration);
                for (int i = 0; i < queue.Length; i++)
                {
                    if (queue[i] == null) continue;
                    Vector2 from = QueueSlot(i);
                    Vector2 to = QueueSlot(i - 1);
                    queue[i].rectTransform.anchoredPosition = Vector2.Lerp(from, to, k);
                    if (i == 0)
                    {
                        Color c = queue[i].color;
                        c.a = 1f - k;
                        queue[i].color = c;
                    }
                }
                yield return null;
            }
            for (int i = 0; i < queue.Length; i++)
            {
                if (queue[i] == null) continue;
                queue[i].rectTransform.anchoredPosition = QueueSlot(i);
                queue[i].color = Color.white;
            }
            queueBusy = false;
        }

        public void ShowToast(string message, float hold = 2.2f)
        {
            if (toastPlate == null) return;
            if (toastRoutine != null) StopCoroutine(toastRoutine);
            toastRoutine = null;
            bool show = !string.IsNullOrEmpty(message);
            toastPlate.gameObject.SetActive(show);
            if (!show || !isActiveAndEnabled) return;
            toastLabel.text = message;
            float w = Mathf.Clamp(toastLabel.preferredWidth + 64f, 260f, 980f);
            toastPlate.rectTransform.sizeDelta = new Vector2(w, 64f);
            toastLabel.rectTransform.sizeDelta = new Vector2(w - 24f, 60f);
            toastRoutine = StartCoroutine(ToastRoutine(hold));
        }

        IEnumerator ToastRoutine(float hold)
        {
            RectTransform rect = toastPlate.rectTransform;
            float t = 0f;
            toastPlate.color = Color.white;
            toastLabel.color = Ui3DKits.Cocoa;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                rect.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(t / 0.2f, 2.4f));
                yield return null;
            }
            rect.localScale = Vector3.one;
            yield return new WaitForSeconds(hold);
            t = 0f;
            while (t < 0.25f)
            {
                t += Time.deltaTime;
                float a = 1f - t / 0.25f;
                toastPlate.color = new Color(1f, 1f, 1f, a);
                toastLabel.color = new Color(1, 1, 1, a);
                yield return null;
            }
            toastPlate.gameObject.SetActive(false);
            toastRoutine = null;
        }

        public void Wire(UnityAction onBack, UnityAction onRestart, UnityAction onBoard, UnityAction onRefill,
            UnityAction<int> onLane)
        {
            Sfx.BindClick(backButton, onBack);
            Sfx.BindClick(restartButton, onRestart);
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

        public struct PopupItem
        {
            public Sprite Icon;
            public int Count;
        }

        /// <summary>
        /// 3D 休闲风活动结算/救援弹窗：暖瓷奶油 3D 面板 + 顶部丝带标题 + 旋转金芒 + 奖励槽 + 高光泽 3D 果冻按钮。
        /// 任一按钮按下都先关掉弹窗再回调。
        /// </summary>
        public IEnumerator Popup(string title, string sub, List<PopupItem> items, string primary, UnityAction onPrimary,
            string ad, UnityAction onAd, bool rays)
        {
            RectTransform layer = UiKit.Stretch(popupLayer, "Popup");
            layer.SetAsLastSibling();
            Image dim = layer.gameObject.AddComponent<Image>();
            dim.color = new Color(0.06f, 0.07f, 0.23f, 0f);
            dim.raycastTarget = true;

            var boardSize = new Vector2(860f, 680f);
            RectTransform card = UiKit.Rect(layer, "Card", new Vector2(0.5f, 0.5f), Vector2.zero, boardSize);
            Image glow = null;
            if (rays && db != null && db.rewardRays != null)
            {
                glow = UiKit.Icon(card, "Rays", db.rewardRays, new Vector2(0.5f, 0.5f), new Vector2(0f, 40f),
                    new Vector2(1060f, 1060f));
                glow.color = new Color(1f, 0.93f, 0.6f, 0.72f);
                glow.raycastTarget = false;
            }

            Image plate = Ui3DKits.MakeCreamCard(card, "Plate", new Vector2(0.5f, 0.5f), Vector2.zero,
                boardSize, slotStyle: false);
            plate.raycastTarget = true;
            Ui3DKits.AddSoftShadow(plate, new Vector2(0f, -10f));

            string ribKey = rays ? "soft_bar_mango" : "soft_bar_rose";
            Image ribbon = UiKit.Rect(card, "Ribbon", new Vector2(0.5f, 0.5f),
                new Vector2(0f, boardSize.y * 0.5f - 2f), new Vector2(560f, 106f)).gameObject.AddComponent<Image>();
            ribbon.raycastTarget = false;
            Ui3DKits.ApplySprite(ribbon, ribKey, new Vector2(560f, 106f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(ribbon, new Vector2(0f, -6f));

            Text head = Ui3DKits.MakeText(ribbon.transform, "Title", title, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 6f), new Vector2(520f, 76f), Ui3DKits.T0, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            head.resizeTextForBestFit = true;
            head.resizeTextMinSize = Ui3DKits.T2;
            head.resizeTextMaxSize = Ui3DKits.T0;

            Text subLabel = Ui3DKits.MakeText(card, "Sub", sub ?? "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 174f), new Vector2(760f, 68f), Ui3DKits.T2, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            subLabel.resizeTextForBestFit = true;
            subLabel.resizeTextMinSize = Ui3DKits.T4;
            subLabel.resizeTextMaxSize = Ui3DKits.T2;

            var pops = new List<RectTransform>();
            int n = items != null ? items.Count : 0;
            if (n > 0)
            {
                float pitch = n > 3 ? 172f : 206f;
                for (int i = 0; i < n; i++)
                {
                    float x = (i - (n - 1) * 0.5f) * pitch;
                    Image slot = Ui3DKits.MakeCreamCard(card, "Item_" + i, new Vector2(0.5f, 0.5f),
                        new Vector2(x, 8f), new Vector2(156f, 168f), slotStyle: true);
                    Ui3DKits.AddSoftShadow(slot, new Vector2(0f, -4f));
                    Image ico = UiKit.Icon(slot.transform, "Icon", items[i].Icon, new Vector2(0.5f, 0.5f),
                        new Vector2(0f, 16f), new Vector2(102f, 102f));
                    ico.preserveAspect = true;
                    ico.raycastTarget = false;
                    Ui3DKits.MakeText(slot.transform, "Count", "×" + items[i].Count, new Vector2(0.5f, 0f),
                        new Vector2(0f, 26f), new Vector2(142f, 44f), Ui3DKits.T2, Ui3DKits.Cocoa,
                        TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CreamOutline);
                    slot.rectTransform.localScale = Vector3.zero;
                    pops.Add(slot.rectTransform);
                }
            }
            else
            {
                // 无材料列表（例如全送达或堵车救援）时展示 3D 甜心配送车摆件，消除中部空白感
                Image van = Ui3DKits.MakeHeroPropAccent(card, "HeroVan", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 12f), new Vector2(210f, 176f),
                    "prop_delivery_van", ArtPackLoader.PackPropsMeta, Ui3DKits.Keys.IcoEvent);
                van.rectTransform.localScale = Vector3.zero;
                pops.Add(van.rectTransform);
            }

            bool closed = false;
            UnityAction close = () => { closed = true; };
            float by = -210f;
            Button main = null, side = null;
            if (!string.IsNullOrEmpty(ad))
            {
                side = PopupButton(card, ad, new Vector2(-190f, by), "soft_bar_blue", Color.white, true);
                main = PopupButton(card, primary, new Vector2(190f, by), "soft_bar_lime", Color.white, false);
                Sfx.BindClick(side, () =>
                {
                    close();
                    onAd?.Invoke();
                });
            }
            else
            {
                main = PopupButton(card, primary, new Vector2(0f, by), "soft_bar_lime", Color.white, false);
            }
            Sfx.BindClick(main, () =>
            {
                close();
                onPrimary?.Invoke();
            });

            Ui3DKits.FitBoardToSafeArea(card, boardSize, 76f);
            Vector3 targetScale = card.localScale;
            card.localScale = Vector3.zero;
            float t = 0f;
            while (t < 0.30f)
            {
                t += Time.deltaTime;
                float k = t / 0.30f;
                dim.color = new Color(0.06f, 0.07f, 0.23f, 0.62f * Mathf.Clamp01(k * 1.6f));
                card.localScale = targetScale * Mathf.Max(0.01f, Ease.OutBack(k, 1.9f));
                yield return null;
            }
            card.localScale = targetScale;
            for (int i = 0; i < pops.Count; i++)
                StartCoroutine(PopIn(pops[i], i * 0.09f));

            var mainSquish = main != null ? main.GetComponent<Ui3DPressSquish>() : null;
            while (!closed)
            {
                if (glow != null) glow.rectTransform.Rotate(0f, 0f, -24f * Time.deltaTime);
                if (mainSquish != null)
                    mainSquish.RestScale = 1f + Mathf.Sin(Time.unscaledTime * 4.8f) * 0.03f;
                yield return null;
            }

            t = 0f;
            while (t < 0.16f)
            {
                t += Time.deltaTime;
                float k = 1f - t / 0.16f;
                card.localScale = targetScale * Mathf.Max(0.01f, k);
                dim.color = new Color(0.06f, 0.07f, 0.23f, 0.62f * k);
                yield return null;
            }
            UiKit.Discard(layer);
        }

        Button PopupButton(RectTransform parent, string caption, Vector2 at, string spriteKey, Color ink, bool adBadge)
        {
            Button button = Ui3DKits.MakeJellyButton(parent, "Btn_" + caption, spriteKey, caption,
                new Vector2(0.5f, 0.5f), at, new Vector2(344f, 102f), Ui3DKits.T1, ink,
                outlineText: true, pressedScale: 0.92f);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -6f));
            Text label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = Ui3DKits.T3;
                label.resizeTextMaxSize = Ui3DKits.T1;
                if (adBadge)
                {
                    Sprite adSp = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoAdPlay, false);
                    if (adSp != null)
                    {
                        Image ico = UiKit.Icon(button.transform, "AdIcon", adSp, new Vector2(0f, 0.5f),
                            new Vector2(54f, 4f), new Vector2(54f, 54f));
                        ico.preserveAspect = true;
                        ico.raycastTarget = false;
                        label.rectTransform.anchoredPosition = new Vector2(24f, 4f);
                        label.rectTransform.sizeDelta = new Vector2(246f, 70f);
                    }
                }
            }
            return button;
        }

        static IEnumerator PopIn(RectTransform rect, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            Sfx.Play(SfxId.Hop);
            float t = 0f;
            while (t < 0.3f && rect != null)
            {
                t += Time.deltaTime;
                rect.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(t / 0.3f, 2.6f));
                yield return null;
            }
            if (rect != null) rect.localScale = Vector3.one;
        }
    }
}
