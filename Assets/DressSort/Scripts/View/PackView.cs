using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 将 PackBoard 的顶端连续同款叠到目标箱，整箱打包送上专车。
    /// 视图只反映棋盘的合法操作和固定款式，不参与出货、解锁或奖励计算。
    /// </summary>
    public class PackView : MonoBehaviour
    {
        PackHud hud;
        BoardFx fx;
        PackBoard board;
        Sprite[] folds;
        RectTransform transit;
        readonly List<Image>[] items = new List<Image>[PackBoard.ColumnCount];
        readonly bool[] laneWasReady = new bool[PackBoard.ColumnCount];
        readonly bool[] laneWasOpen = new bool[PackBoard.ColumnCount];
        bool painted;
        int readyStreak;

        public bool Busy { get; private set; }

        /// <summary>这一下没倒成时的提示。</summary>
        public string Blocked { get; private set; }

        public static PackView Attach(PackHud hud, BoardFx fx)
        {
            var view = hud.gameObject.AddComponent<PackView>();
            view.hud = hud;
            view.fx = fx;
            view.transit = UiKit.Stretch(hud.fxLayer, "Transit");
            for (int i = 0; i < view.items.Length; i++)
                view.items[i] = new List<Image>();
            return view;
        }

        // The panel owns the intro and refill coroutines. Leaving cancels them before
        // their last frame, so the previous run must not block the next OnShow.
        void OnDisable()
        {
            Busy = false;
            if (!transit) return;
            // Discard unfinished flights when the panel is disabled during a transition.
            for (int i = transit.childCount - 1; i >= 0; --i) UiKit.Discard(transit.GetChild(i));
        }

        public void Bind(PackBoard next, ItemDef[] dresses)
        {
            StopAllCoroutines();
            Busy = false;
            board = next;
            folds = new Sprite[dresses.Length];
            for (int i = 0; i < dresses.Length; ++i)
                folds[i] = Ui3DKits.GetSprite("parcel_fold_" + dresses[i].id) ?? dresses[i].ResolveIcon();
            painted = false;
            readyStreak = 0;
            for (int i = 0; i < laneWasReady.Length; i++)
            {
                laneWasReady[i] = false;
                laneWasOpen[i] = false;
            }
            for (int c = 0; c < items.Length; c++)
            {
                ClearStack(c);
                if (hud.lanes[c] != null) hud.lanes[c].rectTransform.localScale = Vector3.one;
                hud.readyMarks[c].rectTransform.localScale = Vector3.one;
            }
            PaintLanes(false);
        }

        void Update()
        {
            if (board == null || Busy) return;
            ApplyLift();
        }

        public Sprite SpriteFor(int type)
        {
            return folds != null && type >= 0 && type < folds.Length ? folds[type] : hud.Mystery;
        }

        // ------------------------------------------------------------ 画面

        void ClearStack(int c)
        {
            RectTransform stack = hud.stacks[c];
            if (stack != null)
            {
                for (int i = stack.childCount - 1; i >= 0; i--)
                    UiKit.Discard(stack.GetChild(i));
            }
            items[c].Clear();
        }

        public void Refresh(bool celebrate = true)
        {
            if (board == null) return;
            for (int c = 0; c < items.Length; c++)
            {
                // Row zero is the top. Paint bottom first so each fold overlaps the one below it.
                var pile = items[c];
                var cells = board.Column(c);
                int count = board.IsOpen(c) ? cells.Count : 0;
                while (pile.Count > count)
                {
                    UiKit.Discard(pile[pile.Count - 1]);
                    pile.RemoveAt(pile.Count - 1);
                }
                while (pile.Count < count)
                {
                    var piece = UiKit.Icon(hud.stacks[c], "Fold", null, new Vector2(.5f, 0f),
                        Vector2.zero, PackHud.FoldSize);
                    Ui3DKits.AddSoftShadow(piece, Vector2.down * 5, new Color32(47, 40, 54, 80));
                    pile.Add(piece);
                }
                for (int row = count - 1; row >= 0; --row)
                {
                    var piece = pile[row];
                    piece.sprite = cells[row].Revealed ? SpriteFor(cells[row].Type) : hud.Mystery;
                    var rect = piece.rectTransform;
                    if (rect.GetSiblingIndex() != count - 1 - row) rect.SetSiblingIndex(count - 1 - row);
                    Place(rect, row, count);
                }
            }
            PaintLanes(celebrate);
            ApplyLift();
        }

        static void Place(RectTransform rect, int row, int count)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = PackHud.FoldSize;
            rect.anchoredPosition = PackHud.SlotPosition(row, count);
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }

        void PaintLanes(bool celebrate)
        {
            int newlyReady = 0;
            for (int c = 0; c < PackBoard.ColumnCount; c++)
            {
                bool open = board.IsOpen(c);
                bool ready = board.IsFullUniform(c);
                bool selected = open && c == board.Selected;
                bool receive = board.Selected >= 0 && board.CanMove(board.Selected, c);
                hud.PaintLane(c, open, board.IsAdColumn(c), ready, selected, board.Column(c).Count, receive);
                bool justReady = ready && !laneWasReady[c];
                bool justOpened = open && painted && !laneWasOpen[c];
                laneWasReady[c] = ready;
                laneWasOpen[c] = open;
                if (justReady && celebrate)
                {
                    newlyReady++;
                    StartCoroutine(PopReady(c, readyStreak + newlyReady));
                }
                if (justOpened && celebrate)
                    StartCoroutine(PopUnlock(c));
            }
            if (newlyReady > 0) readyStreak += newlyReady;
            if (!board.CanBoard) readyStreak = 0;
            painted = true;
        }

        void ApplyLift()
        {
            int column = board.Selected;
            if (column < 0 || column >= items.Length) return;
            int count = board.LiftCount(column);
            int total = board.Column(column).Count;
            float bob = Mathf.Sin(Time.unscaledTime * 5f) * 4f;
            List<Image> stack = items[column];
            for (int i = 0; i < count && i < stack.Count; i++)
            {
                if (stack[i] == null) continue;
                RectTransform rect = stack[i].rectTransform;
                Vector2 pos = PackHud.SlotPosition(i, total);
                pos.y += 39f + bob;
                rect.anchoredPosition = pos;
                rect.localScale = Vector3.one * 1.045f;
                rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 4f + i * .3f) * 2f);
            }
        }

        void SettleColumn(int column)
        {
            if (column < 0 || column >= items.Length) return;
            int total = items[column].Count;
            for (int i = 0; i < total; i++)
            {
                if (items[column][i] != null)
                    Place(items[column][i].rectTransform, i, total);
            }
        }

        // ------------------------------------------------------------ 点列

        public IEnumerator PlayTap(int column)
        {
            Blocked = null;
            if (board == null || Busy) yield break;
            int source = board.Selected;
            int pour = source >= 0 && source != column ? board.PourCount(source, column) : 0;

            if (pour <= 0)
            {
                if (source >= 0 && source != column && board.TopsMatch(source, column))
                {
                    Blocked = board.Column(column).Count >= PackBoard.ColumnHeight ? "这箱已经满了" : "混装箱只能往外搬";
                    Sfx.Play(SfxId.Deny);
                    fx.Shake(hud.lanes[column].rectTransform, 9f, 0.22f);
                    yield break;
                }
                int before = board.Selected;
                board.Tap(column);
                if (before >= 0) SettleColumn(before);
                if (board.Selected >= 0)
                {
                    Sfx.Play(SfxId.FabricLift);
                    WxBridge.Vibrate(WxBridge.Buzz.Light);
                }
                else if (before >= 0)
                {
                    Sfx.Play(SfxId.HandCatch);
                }
                else if (board.IsOpen(column) && board.Column(column).Count == 0)
                {
                    Sfx.Play(SfxId.Deny);
                }
                PaintLanes(true);
                ApplyLift();
                if (board.Selected >= 0) hud.ShowHint(null);
                yield break;
            }

            Busy = true;
            Sfx.Play(SfxId.Whoosh);
            bool[][] snap = SnapshotRevealed();
            var moving = new List<Image>();
            var origins = new List<Vector3>();
            for (int i = 0; i < pour && i < items[source].Count; i++)
            {
                moving.Add(items[source][i]);
                origins.Add(items[source][i].rectTransform.position);
            }
            board.Tap(column);

            // Fly above the neighbouring stacks in either direction, even when moving left.
            RectTransform layer = transit;
            int destCount = board.Column(column).Count;
            var starts = new Vector2[moving.Count];
            var goals = new Vector2[moving.Count];
            for (int i = moving.Count - 1; i >= 0; --i)
            {
                RectTransform rect = moving[i].rectTransform;
                rect.SetParent(layer, false);
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                starts[i] = layer.InverseTransformPoint(origins[i]);
                goals[i] = layer.InverseTransformPoint(hud.SlotWorld(column, destCount - 1 - i));
                rect.anchoredPosition = starts[i];
            }
            hud.PaintLane(source, true, false, false, false, board.Column(source).Count, false);
            float offset = PackHud.LaneX(column) - PackHud.LaneX(source);
            float span = Mathf.Abs(offset);
            float duration = 0.16f + span / 5600f;
            float arc = 70f + span * 0.12f;
            const float gap = 0.024f;
            float total = duration + gap * Mathf.Max(0, moving.Count - 1);
            float dir = Mathf.Sign(offset);
            var landed = new bool[moving.Count];
            float t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;
                for (int i = moving.Count - 1; i >= 0; i--)
                {
                    float u = (t - (moving.Count - 1 - i) * gap) / duration;
                    if (u < 0f) continue;
                    RectTransform rect = moving[i].rectTransform;
                    if (u >= 1f)
                    {
                        if (!landed[i])
                        {
                            landed[i] = true;
                            // The last piece (index zero) settles the whole stack.
                            // Sparse intermediate contacts avoid an eight-voice burst.
                            if (i == 0) Sfx.Play(SfxId.Land);
                            else if (i >= 2 && (moving.Count - 1 - i) % 3 == 0) Sfx.Play(SfxId.Hop);
                            rect.anchoredPosition = goals[i];
                            rect.localRotation = Quaternion.identity;
                            StartCoroutine(Squish(rect));
                        }
                        continue;
                    }
                    float e = Ease.OutCubic(u);
                    Vector2 pos = Vector2.Lerp(starts[i], goals[i], e);
                    pos.y += Mathf.Sin(u * Mathf.PI) * arc;
                    rect.anchoredPosition = pos;
                    rect.localRotation = Quaternion.Euler(0f, 0f, -dir * Mathf.Sin(u * Mathf.PI) * 14f);
                    rect.localScale = Vector3.one * (1.08f + Mathf.Sin(u * Mathf.PI) * 0.06f);
                }
                yield return null;
            }
            for (int i = 0; i < moving.Count; i++)
            {
                if (landed[i]) continue;
                moving[i].rectTransform.anchoredPosition = goals[i];
                moving[i].rectTransform.localRotation = Quaternion.identity;
                StartCoroutine(Squish(moving[i].rectTransform));
            }
            if (!landed[0]) Sfx.Play(SfxId.Land);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            fx.Puff(moving[moving.Count - 1].rectTransform.TransformPoint(Vector3.down * 40f), 90f);
            yield return new WaitForSeconds(.08f);
            items[source].RemoveRange(0, moving.Count);
            items[column].InsertRange(0, moving);
            foreach (var piece in moving)
                piece.rectTransform.SetParent(hud.stacks[column], false);

            Refresh();
            yield return PlayFlips(snap, source, column, pour);
            Busy = false;
        }

        bool[][] SnapshotRevealed()
        {
            var snap = new bool[PackBoard.ColumnCount][];
            for (int c = 0; c < snap.Length; c++)
            {
                IReadOnlyList<PackBoard.Cell> column = board.Column(c);
                snap[c] = new bool[column.Count];
                for (int i = 0; i < column.Count; i++)
                    snap[c][i] = column[i].Revealed;
            }
            return snap;
        }

        IEnumerator PlayFlips(bool[][] snap, int source, int dest, int pour)
        {
            var popping = new List<RectTransform>();
            CollectFlips(popping, source, pour, snap);
            CollectFlips(popping, dest, -pour, snap);
            if (popping.Count == 0) yield break;
            Sfx.Play(SfxId.Cover);
            for (int i = 0; i < popping.Count; i++)
                fx.Sparkles(popping[i].position, 4, 220f, 36f);
            yield return Flip(popping);
        }

        void CollectFlips(List<RectTransform> popping, int column, int shift, bool[][] snap)
        {
            if (column < 0 || column >= items.Length || snap[column] == null) return;
            IReadOnlyList<PackBoard.Cell> cells = board.Column(column);
            for (int i = 0; i < cells.Count && i < items[column].Count; i++)
            {
                int oldIndex = i + shift;
                if (oldIndex < 0 || oldIndex >= snap[column].Length) continue;
                if (snap[column][oldIndex] || !cells[i].Revealed) continue;
                if (items[column][i] != null) popping.Add(items[column][i].rectTransform);
            }
        }

        static IEnumerator Flip(List<RectTransform> popping)
        {
            float t = 0f;
            const float duration = 0.22f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float sx = k < 0.7f ? Mathf.Lerp(0.05f, 1.15f, k / 0.7f) : Mathf.Lerp(1.15f, 1f, (k - 0.7f) / 0.3f);
                for (int i = 0; i < popping.Count; i++)
                {
                    if (popping[i] != null) popping[i].localScale = new Vector3(sx, 1f, 1f);
                }
                yield return null;
            }
            for (int i = 0; i < popping.Count; i++)
            {
                if (popping[i] != null) popping[i].localScale = Vector3.one;
            }
        }

        static IEnumerator Squish(RectTransform rect)
        {
            float t = 0f;
            const float duration = 0.2f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float y = 1f - Ease.Spring(k, 2.2f, 4f) * 0.22f;
                float x = 1f + (1f - y) * 0.6f;
                rect.localScale = new Vector3(x, y, 1f);
                yield return null;
            }
            if (rect != null) rect.localScale = Vector3.one;
        }

        // ------------------------------------------------------------ 排满、解锁

        IEnumerator PopReady(int column, int streak)
        {
            RectTransform lane = hud.lanes[column].rectTransform;
            Sfx.PlayClear(streak);
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            Vector3 top = lane.TransformPoint(new Vector3(0f, lane.rect.height * 0.5f - 60f, 0f));
            fx.Flash(lane.position, 420f, new Color(0.7f, 1f, 0.7f, 0.65f));
            fx.RingWave(top, 220f, new Color(0.5f, 0.95f, 0.5f, 1f));
            fx.Sparkles(top, 10, 420f);
            if (streak >= 2)
                fx.FloatWord(hud.boxes[column].rectTransform.TransformPoint(Vector3.up * 55f),
                    "连装" + streak + "箱！", new Color32(26, 128, 111, 255), 44);

            Image mark = hud.readyMarks[column];
            if (mark != null) mark.rectTransform.localScale = Vector3.zero;
            List<Image> stack = items[column];
            int n = stack.Count;
            float t = 0f;
            const float duration = 0.6f;
            while (t < duration)
            {
                t += Time.deltaTime;
                for (int i = 0; i < n && i < stack.Count; i++)
                {
                    if (stack[i] == null) continue;
                    float local = (t - (n - 1 - i) * 0.035f) / 0.22f;
                    float hop = local > 0f && local < 1f ? Mathf.Sin(local * Mathf.PI) * 26f : 0f;
                    stack[i].rectTransform.anchoredPosition = PackHud.SlotPosition(i, n) + new Vector2(0f, hop);
                }
                if (mark != null)
                {
                    float m = Mathf.Clamp01((t - 0.25f) / 0.3f);
                    mark.rectTransform.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(m, 2.6f));
                }
                lane.localScale = new Vector3(1f, 1f + Mathf.Sin(Mathf.Clamp01(t / 0.3f) * Mathf.PI) * 0.03f, 1f);
                yield return null;
            }
            lane.localScale = Vector3.one;
            if (mark != null) mark.rectTransform.localScale = Vector3.one;
            for (int i = 0; i < n && i < stack.Count; i++)
            {
                if (stack[i] != null) stack[i].rectTransform.anchoredPosition = PackHud.SlotPosition(i, n);
            }
        }

        IEnumerator PopUnlock(int column)
        {
            RectTransform lane = hud.lanes[column].rectTransform;
            Sfx.Play(SfxId.Unlock);
            fx.Burst(hud.boxes[column].transform.position, 170f);
            fx.Sparkles(hud.boxes[column].transform.position, 9, 270f);
            fx.FloatWord(hud.boxes[column].rectTransform.TransformPoint(Vector3.up * 100f), "新箱子", new Color32(0xFF, 0x9E, 0x3D, 0xFF), 44);
            float t = 0f;
            const float duration = 0.4f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                lane.localScale = Vector3.one * (1f + Ease.Spring(k, 2f, 4f) * -0.12f);
                yield return null;
            }
            lane.localScale = Vector3.one;
        }

        // ------------------------------------------------------------ 上车

        /// <summary>
        /// 同款收进箱子，整箱飞进车窗。坐满一辆时先开走，onCarDone 里弹奖励，回来后开进下一辆。
        /// </summary>
        public IEnumerator PlayBoard(List<PackBoard.Boarding> list, System.Func<int, IEnumerator> onCarDone)
        {
            if (list == null || list.Count == 0) yield break;
            Busy = true;
            StopAllCoroutines();
            // A quick boarding can interrupt PopReady on a different, waiting pair.
            for (int c = 0; c < items.Length; c++)
            {
                hud.readyMarks[c].rectTransform.localScale = Vector3.one;
                hud.lanes[c].rectTransform.localScale = Vector3.one;
                SettleColumn(c);
            }
            for (int i = 0; i < list.Count; i++)
            {
                PackBoard.Boarding b = list[i];
                yield return FlyToSeat(b, i > 0 && !list[i - 1].CarDone);
                hud.SetProgress(b.Car, b.Seat + 1, PackBoard.SeatsOf(b.Car));
                if (!b.CarDone) continue;

                yield return new WaitForSeconds(0.25f);
                yield return DriveAway(b.Car);
                hud.SetProgress(b.Car + 1, 0, b.Won ? 0 : PackBoard.SeatsOf(b.Car + 1));
                if (onCarDone != null) yield return onCarDone(b.Car);
                if (b.Won) break;
                hud.ShowCar(b.Car + 1);
                if (board.IsDaily)
                {
                    hud.ShowOrder(board, SpriteFor(board.PriorityType));
                    yield return PlayIntro();
                    readyStreak = 0;
                    yield break;
                }
                // Keep any remaining full columns visible for their flight into the next car.
                yield return DriveIn();
            }
            readyStreak = 0;
            Refresh();
            Busy = false;
        }

        IEnumerator FlyToSeat(PackBoard.Boarding b, bool followsSeat)
        {
            int c = b.Column;
            var lane = hud.lanes[c].rectTransform;
            lane.localScale = Vector3.one;
            hud.readyMarks[c].enabled = false;
            var pile = items[c];
            var bin = hud.boxes[c].rectTransform;
            var seat = hud.SeatRect(b.Seat);
            var target = hud.SeatWorld(b.Seat);
            var icon = SpriteFor(b.Type);
            var layer = transit;

            // Gather the stack into the mouth, bottom fold first. The front lip stays in front.
            // An immediate second parcel starts on the previous seat's impact.
            // In that case only sound its clasp as the last fold slips inside.
            if (!followsSeat) Sfx.Play(SfxId.Pack);
            const float gather = .24f;
            for (float t = 0; t < gather; t += Time.deltaTime)
            {
                if (followsSeat && t >= .14f)
                {
                    Sfx.Play(SfxId.HangerClip);
                    followsSeat = false;
                }
                for (int i = 0; i < pile.Count; i++)
                {
                    float u = Mathf.Clamp01((t - .013f * (pile.Count - 1 - i)) / .14f);
                    var rect = pile[i].rectTransform;
                    rect.anchoredPosition = Vector2.Lerp(PackHud.SlotPosition(i, pile.Count), Vector2.up * 53, u * u);
                    rect.localScale = new Vector3(1f - .25f * u, 1f - .86f * u, 1f);
                }
                yield return null;
            }
            ClearStack(c);
            var start = (Vector2)layer.InverseTransformPoint(bin.position);
            var end = (Vector2)layer.InverseTransformPoint(target);
            var parcel = UiKit.Icon(layer, "Parcel", hud.boxes[c].sprite, Vector2.one * .5f, start, bin.sizeDelta);
            UiKit.Icon(parcel.transform, "Contents", icon, Vector2.one * .5f, Vector2.up * 53, PackHud.FoldSize * .86f);
            var lip = UiKit.Icon(parcel.transform, "Front", parcel.sprite, Vector2.one * .5f, Vector2.zero, bin.sizeDelta);
            lip.type = Image.Type.Filled;
            lip.fillMethod = Image.FillMethod.Vertical;
            lip.fillOrigin = (int)Image.OriginVertical.Bottom;
            lip.fillAmount = .75f;
            UiKit.Icon(parcel.transform, "Sealed", hud.Check, Vector2.one * .5f, Vector2.down * 15, Vector2.one * 59);
            hud.PaintLane(c, true, false, false, false, 0, false);
            fx.Sparkles(bin.position, 5, 165, 30);
            Sfx.Play(SfxId.Whoosh);
            const float flight = .38f;
            for (float t = 0; t < flight; t += Time.deltaTime)
            {
                float u = t / flight;
                float ease = u * u * (3f - 2f * u);
                float arch = Mathf.Sin(u * Mathf.PI);
                var rect = parcel.rectTransform;
                rect.anchoredPosition = Vector2.Lerp(start, end, ease) + Vector2.up * (118f * arch);
                rect.localScale = Vector3.one * Mathf.Lerp(1f, seat.rect.width / bin.rect.width * .83f, ease);
                rect.localRotation = Quaternion.Euler(0, 0, -Mathf.Sign(end.x - start.x) * arch * 11);
                yield return null;
            }
            UiKit.Discard(parcel);
            hud.SetSeat(b.Seat, icon);
            Sfx.Play(SfxId.Seat);
            WxBridge.Vibrate(WxBridge.Buzz.Medium);
            fx.Sparkles(target, 8, 250f, 38f);
            StartCoroutine(Pop(seat, 1.28f));
            StartCoroutine(CarBump());
            laneWasReady[c] = false;
        }

        static IEnumerator Pop(RectTransform rect, float peak)
        {
            float t = 0f;
            const float duration = 0.3f;
            while (t < duration && rect != null)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                rect.localScale = Vector3.one * (1f + (peak - 1f) * Ease.Spring(k, 1.6f, 3.5f) * (1f - k * 0.2f));
                yield return null;
            }
            if (rect != null) rect.localScale = Vector3.one;
        }

        IEnumerator CarBump()
        {
            RectTransform car = hud.carRoot;
            float t = 0f;
            const float duration = 0.32f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float s = Ease.Spring(k, 2.4f, 5f) * 0.07f;
                car.localScale = new Vector3(1f + s, 1f - s, 1f);
                yield return null;
            }
            car.localScale = Vector3.one;
        }

        IEnumerator DriveAway(int car)
        {
            RectTransform root = hud.carRoot;
            Sfx.PlaySting(SfxId.CarDepart);
            WxBridge.Vibrate(WxBridge.Buzz.Heavy);
            fx.FloatWord(root.TransformPoint(Vector3.up * (root.rect.height * .78f)), "满载出发！",
                new Color32(0xFF, 0x5D, 0x73, 0xFF), 56);
            fx.Confetti(root.TransformPoint(Vector3.up * (root.rect.height * .6f)), 26, 1300f, 0.8f);
            Vector2 home = root.anchoredPosition;
            float t = 0f;
            while (t < 0.28f)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / 0.28f);
                float s = Mathf.Sin(k * Mathf.PI) * 0.08f;
                root.localScale = new Vector3(1f - s * 0.5f, 1f + s, 1f);
                root.anchoredPosition = home + new Vector2(Mathf.Sin(k * Mathf.PI * 6f) * 4f, 0f);
                yield return null;
            }
            root.localScale = Vector3.one;
            float away = -(ScreenFit.DesignW * 0.5f + hud.CarWidth * 0.6f + 80f);
            t = 0f;
            float puffEvery = 0.06f, nextPuff = 0f;
            const float duration = 0.75f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                float e = k * k * k;
                root.anchoredPosition = new Vector2(Mathf.Lerp(home.x, away, e), home.y + Mathf.Sin(k * 30f) * 2f);
                root.localRotation = Quaternion.Euler(0f, 0f, -2.5f * (1f - k));
                if (t >= nextPuff)
                {
                    nextPuff += puffEvery;
                    Vector3 rear = root.TransformPoint(new Vector3(root.rect.width * 0.5f, root.rect.height * 0.12f, 0f));
                    fx.Puff(rear, 110f);
                }
                yield return null;
            }
            root.localRotation = Quaternion.identity;
            root.anchoredPosition = new Vector2(away, home.y);
            RectTransform node = hud.Node(car);
            if (node != null)
            {
                fx.Burst(node.position, 180f);
                fx.Sparkles(node.position, 8, 320f, 40f);
                StartCoroutine(Pop(node, 1.5f));
            }
            yield return new WaitForSeconds(0.25f);
        }

        IEnumerator DriveIn()
        {
            RectTransform root = hud.carRoot;
            float y = root.anchoredPosition.y;
            float from = ScreenFit.DesignW * 0.5f + hud.CarWidth * 0.6f + 80f;
            root.anchoredPosition = new Vector2(from, y);
            for (int i = 0; i < hud.seats.Length; i++)
            {
                if (hud.seats[i] != null) hud.seats[i].rectTransform.localScale = Vector3.zero;
            }
            Sfx.PlaySting(SfxId.CarArrive);
            float t = 0f;
            const float duration = 0.42f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                root.anchoredPosition = new Vector2(Mathf.LerpUnclamped(from, 0f, Ease.OutBack(k, 1.1f)), y);
                root.localRotation = Quaternion.Euler(0f, 0f, (1f - k) * 3f * Mathf.Sin(k * Mathf.PI));
                yield return null;
            }
            root.anchoredPosition = new Vector2(0f, y);
            root.localRotation = Quaternion.identity;
            StartCoroutine(CarBump());
            int seats = PackBoard.SeatsOf(board.Car);
            for (int i = 0; i < seats && i < hud.seats.Length; i++)
            {
                RectTransform seat = hud.seats[i].rectTransform;
                StartCoroutine(PopFromZero(seat, i * 0.04f));
            }
            yield return new WaitForSeconds(0.04f * seats + 0.15f);
        }

        static IEnumerator PopFromZero(RectTransform rect, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            float t = 0f;
            while (t < 0.26f && rect != null)
            {
                t += Time.deltaTime;
                rect.localScale = Vector3.one * Mathf.Max(0.01f, Ease.OutBack(t / 0.26f, 2.4f));
                yield return null;
            }
            if (rect != null) rect.localScale = Vector3.one;
        }

        /// <summary>开局：车开进来，场上的衣服从门里一件件弹进列。</summary>
        public IEnumerator PlayIntro()
        {
            Busy = true;
            for (int c = 0; c < items.Length; c++)
            {
                ClearStack(c);
                hud.PaintLane(c, board.IsOpen(c), board.IsAdColumn(c), false, false, 0, false);
                laneWasReady[c] = false;
            }
            yield return DriveIn();
            var counts = new int[PackBoard.ColumnCount];
            // 列与列交错着落，看起来像一把撒下去。
            var order = new List<PackBoard.Drop>();
            bool any = true;
            for (int depth = 0; any; depth++)
            {
                any = false;
                for (int c = 0; c < PackBoard.ColumnCount; c++)
                {
                    IReadOnlyList<PackBoard.Cell> column = board.Column(c);
                    int row = column.Count - 1 - depth;
                    if (row < 0) continue;
                    any = true;
                    order.Add(new PackBoard.Drop { Column = c, Type = column[row].Type });
                }
            }
            Sfx.Play(SfxId.DealIn);
            yield return Rain(order, counts, 0.021f, true);
            Refresh(false);
            Busy = false;
        }

        // ------------------------------------------------------------ 补充、收回

        public IEnumerator PlayRefill(List<PackBoard.Drop> drops)
        {
            if (drops == null || drops.Count == 0) yield break;
            Busy = true;
            SettleAll();
            var counts = new int[PackBoard.ColumnCount];
            for (int c = 0; c < counts.Length; c++)
                counts[c] = items[c].Count;
            Sfx.Play(SfxId.Gate);
            yield return new WaitForSeconds(0.12f);
            yield return Rain(drops, counts, 0.04f);
            Refresh();
            var flips = new List<RectTransform>();
            for (int c = 0; c < PackBoard.ColumnCount; c++)
            {
                IReadOnlyList<PackBoard.Cell> column = board.Column(c);
                int added = CountAdded(drops, c);
                for (int row = 0; row < added && row < items[c].Count; row++)
                {
                    if (column[row].Revealed && items[c][row] != null)
                        flips.Add(items[c][row].rectTransform);
                }
            }
            if (flips.Count > 0)
            {
                Sfx.Play(SfxId.Cover);
                yield return Flip(flips);
            }
            Busy = false;
        }

        static int CountAdded(List<PackBoard.Drop> drops, int column)
        {
            int n = 0;
            for (int i = 0; i < drops.Count; i++)
            {
                if (drops[i].Column == column) n++;
            }
            return n;
        }

        void SettleAll()
        {
            for (int c = 0; c < items.Length; c++)
                SettleColumn(c);
        }

        /// <summary>按顺序从门口弹出，先往上抛再落进列顶，落地小弹一下。counts 是每列现有件数，会被改写。</summary>
        IEnumerator Rain(List<PackBoard.Drop> drops, int[] counts, float interval, bool intro = false)
        {
            RectTransform layer = transit;
            Vector2 mouth = layer.InverseTransformPoint(hud.DropOrigin);
            var landedCounts = (int[])counts.Clone();
            var flyers = new List<RectTransform>();
            var goals = new List<Vector2>();
            for (int i = 0; i < drops.Count; i++)
            {
                int c = drops[i].Column;
                int fromBottom = counts[c]++;
                Vector2 goal = layer.InverseTransformPoint(hud.SlotWorld(c, fromBottom));
                int row = board.Column(c).Count - 1 - fromBottom;
                var cell = board.Column(c)[row];
                bool shown = intro && cell.Revealed;
                Image img = UiKit.Icon(layer, "Drop", shown ? SpriteFor(cell.Type) : hud.Mystery, new Vector2(0.5f, 0.5f), mouth,
                    PackHud.FoldSize);
                img.rectTransform.localScale = Vector3.zero;
                flyers.Add(img.rectTransform);
                goals.Add(goal);
            }

            const float flight = 0.34f;
            const float bounce = 0.14f;
            float total = interval * Mathf.Max(0, drops.Count - 1) + flight + bounce;
            var landed = new bool[drops.Count];
            float t = 0f;
            while (t < total)
            {
                t += Time.deltaTime;
                for (int i = 0; i < flyers.Count; i++)
                {
                    float u = (t - i * interval) / flight;
                    if (u < 0f) continue;
                    RectTransform rect = flyers[i];
                    if (u < 1f)
                    {
                        // 往上抛一点再落：横向匀速，竖向抛物线
                        Vector2 a = mouth;
                        a.x = Mathf.Lerp(mouth.x, goals[i].x, intro ? 1f : .60f);
                        Vector2 b = goals[i];
                        float x = Mathf.Lerp(a.x, b.x, u);
                        float apex = Mathf.Max(a.y, b.y) + 30f;
                        float y = (1f - u) * (1f - u) * a.y + 2f * (1f - u) * u * apex + u * u * b.y;
                        rect.anchoredPosition = new Vector2(x, y);
                        rect.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(u * 2f));
                        rect.localRotation = Quaternion.Euler(0f, 0f, (1f - u) * 16f * (i % 2 == 0 ? 1f : -1f));
                        continue;
                    }
                    if (!landed[i])
                    {
                        landed[i] = true;
                        int c = drops[i].Column;
                        hud.ShowCount(c, ++landedCounts[c]);
                        rect.localRotation = Quaternion.identity;
                        if (i % 2 == 0 || i == flyers.Count - 1) Sfx.Play(SfxId.Hop);
                        if (i % 4 == 0) fx.Puff(rect.TransformPoint(Vector3.down * 40f), 70f);
                    }
                    float v = Mathf.Clamp01((u - 1f) * flight / bounce);
                    float hop = Mathf.Sin(v * Mathf.PI) * 18f;
                    rect.anchoredPosition = goals[i] + new Vector2(0f, hop);
                    float sq = 1f - Mathf.Sin(v * Mathf.PI) * 0.12f;
                    rect.localScale = new Vector3(2f - sq, sq, 1f);
                }
                yield return null;
            }
            for (int i = flyers.Count - 1; i >= 0; i--)
                UiKit.Discard(flyers[i]);
        }

        /// <summary>看广告收回：顶上的衣服飞回门里。</summary>
        public IEnumerator PlayRevive(List<PackBoard.Drop> taken)
        {
            Busy = true;
            RectTransform layer = transit;
            Vector2 mouth = layer.InverseTransformPoint(hud.DropOrigin);
            var flyers = new List<RectTransform>();
            var starts = new List<Vector2>();
            var used = new int[PackBoard.ColumnCount];
            for (int i = 0; i < taken.Count; i++)
            {
                int c = taken[i].Column;
                int row = used[c]++;
                if (row >= items[c].Count || items[c][row] == null) continue;
                RectTransform rect = items[c][row].rectTransform;
                rect.SetParent(layer, true);
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                flyers.Add(rect);
                starts.Add(rect.anchoredPosition);
            }
            for (int c = 0; c < used.Length; c++)
                if (used[c] > 0) items[c].RemoveRange(0, used[c]);
            Sfx.Play(SfxId.Whoosh);
            float t = 0f;
            const float flight = 0.4f;
            const float gap = 0.03f;
            float total = flight + gap * Mathf.Max(0, flyers.Count - 1);
            while (t < total)
            {
                t += Time.deltaTime;
                for (int i = 0; i < flyers.Count; i++)
                {
                    float u = Mathf.Clamp01((t - i * gap) / flight);
                    float e = u * u;
                    Vector2 pos = Vector2.Lerp(starts[i], mouth, e);
                    pos.y += Mathf.Sin(u * Mathf.PI) * 100f;
                    flyers[i].anchoredPosition = pos;
                    flyers[i].localScale = Vector3.one * Mathf.Lerp(1f, 0.3f, e);
                }
                yield return null;
            }
            for (int i = flyers.Count - 1; i >= 0; i--)
                UiKit.Discard(flyers[i]);
            Sfx.Play(SfxId.Gate);
            Refresh();
            Busy = false;
        }

        /// <summary>彩纸雨接入结算弹窗，标题只出现一次。</summary>
        public IEnumerator PlayFinale()
        {
            Busy = true;
            Sfx.Play(SfxId.Win);
            StartCoroutine(fx.ConfettiRain(80, 1.6f));
            yield return new WaitForSeconds(.45f);
            Busy = false;
        }
    }
}
