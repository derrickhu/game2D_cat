using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace DressSort
{
    /// <summary>
    /// 活动页「衣橱专车」。每周固定排期，每辆车有独立规则和步数。
    /// 临时箱、领奖翻倍、卡关加步和腾箱都需要完整观看视频。每天两局，不扣体力。
    /// </summary>
    public class PackPanel : Panel
    {
        PackHud hud;
        PackView view;
        BoardFx fx;
        PackBoard board;
        ItemDef[] palette = new ItemDef[0];
        bool popupOpen;
        int runId;
        bool adBusy;
        long ticket;
        bool CurrentTrip => ticket == app.Wardrobe.PackTicket;

        void SaveFirstAction()
        {
            if (!app.Wardrobe.DailyDone((int)TaskCatalog.Goal.Pack)) SaveTrip();
        }

        void SaveTrip() => app.Wardrobe.SavePackCheckpoint(ticket, board);

        void OnApplicationPause(bool paused)
        {
            if (paused && board != null && isActiveAndEnabled) SaveTrip();
        }

        protected override void Build()
        {
            Transform frameBg = transform.Find("Backdrop");
            if (frameBg != null)
                frameBg.gameObject.SetActive(false);

            hud = PackHud.Assemble((RectTransform)transform, root, app.Database);
            hud.transform.SetAsFirstSibling();
            fx = BoardFx.Create(hud.fxLayer, app.Database);
            view = PackView.Attach(hud, fx);
            hud.Wire(OnBack, OnRules, OnBoard, OnRefill, OnLane);
        }

        public override void OnShow()
        {
            if (hud == null) return;
            hud.Fit();
            BeginTrip();
        }

        public override void OnHide()
        {
            Sfx.StopSting();
            SaveTrip();
            runId++;
            adBusy = false;
            StopAllCoroutines();
            ClearPopups();
            if (fx != null) fx.Clear();
        }

        void ClearPopups()
        {
            popupOpen = false;
            if (hud == null || hud.popupLayer == null) return;
            for (int i = hud.popupLayer.childCount - 1; i >= 0; i--)
                UiKit.Discard(hud.popupLayer.GetChild(i));
        }

        bool Locked => board == null || view.Busy || popupOpen || adBusy;

        void OnBack()
        {
            if (adBusy || popupOpen || view.Busy) return;
            if (board == null || !CurrentTrip || !app.Wardrobe.HasPackInProgress)
            {
                app.Show(ScreenId.Home);
                return;
            }
            SaveTrip();
            hud.ShowHint(null);
            popupOpen = true;
            hud.ConfirmExit(() => popupOpen = false, EndTrip);
        }

        void EndTrip()
        {
            runId++;
            board = null;
            if (!app.Wardrobe.EndPack(ticket)) { Expired(); return; }
            ReturnHome();
        }

        void ReturnHome()
        {
            app.ShowPackLimitOnReturn = app.Wardrobe.PackPlaysLeft == 0 && !app.Wardrobe.HasPackInProgress;
            app.Show(ScreenId.Home);
        }

        void BeginTrip()
        {
            if (adBusy || view.Busy) return;
            bool restore = app.Wardrobe.HasPackInProgress;
            if (!restore && app.Wardrobe.PackPlaysLeft == 0) { ReturnHome(); return; }
            int trip = app.Wardrobe.PackTrip + (restore ? 0 : 1);
            if (trip < 1 || trip > PackOrder.BonusTrip) { Expired(); return; }
            string saved = app.Wardrobe.PackCheckpoint;
            palette = PickPalette(trip);
            if (palette.Length == 0)
            {
                Sfx.Play(SfxId.Deny);
                hud.ShowHint("还没有可以整理的衣服");
                return;
            }
            if (!restore && !app.Wardrobe.TryBeginPack())
            {
                ReturnHome();
                return;
            }
            ticket = app.Wardrobe.PackTicket;
            int played = app.Wardrobe.PackTrip;
            hud.SetRewards(played, app.Wardrobe);
            if (!restore)
                Analytics.PackStart(played);
            StopAllCoroutines();
            runId++;
            ClearPopups();
            fx.Clear();
            fx.ClearBanners();
            hud.ShowHint(null);
            board = PackBoard.RestoreDaily(palette.Length, System.DateTime.Now.DayOfWeek, played, saved);
            if (!restore) SaveTrip();
            hud.ShowCar(board.Car);
            hud.SetProgress(board.Car, board.SeatsFilled, board.CurrentSeats);
            view.Bind(board, palette);
            if (restore && board.Checkpoint.Length > 2)
            {
                view.Refresh(false);
                for (int i = 0; i < board.SeatsFilled; i++)
                    hud.SetSeat(i, view.SpriteFor(board.SeatType(i)));
                RefreshChrome();
                hud.ShowHint("已继续上次的进度");
                Notice();
            }
            else
            {
                RefreshChrome();
                StartCoroutine(IntroRoutine());
            }
        }

        void Expired()
        {
            app.Notice = "活动进度已更新，请重新进入";
            app.Show(ScreenId.Home);
        }

        IEnumerator IntroRoutine()
        {
            yield return view.PlayIntro();
            RefreshChrome();
        }

        // 规则按需查看。急件优先款也会直接显示在上车按钮上。
        void OnRules()
        {
            if (Locked || board.Won) return;
            string rule;
            switch (board.Rule)
            {
                case PackRule.Gentle: rule = "一次最多搬 3 件，满 8 件上车"; break;
                case PackRule.Pair:
                    rule = board.ReadyCount == 1 ? "再装满一箱才能上车" : "满 8 件一箱，两箱一起上车";
                    break;
                case PackRule.Pure: rule = "混装箱只出不进，可搬到空箱"; break;
                case PackRule.Priority when board.NeedsPriority:
                    rule = board.CanBoard ? "急件装好了，点「上车」" : "先装满这款，再送其他款";
                    break;
                default: rule = "同款叠满 8 件就能上车"; break;
            }
            hud.ShowHint(rule, 2.6f, board.NeedsPriority ? view.SpriteFor(board.PriorityType) : null);
        }

        // ------------------------------------------------------------ 点列

        void OnLane(int column)
        {
            if (Locked || board.Won) return;
            if (!CurrentTrip) { Expired(); return; }
            if (board.OutOfSteps) { Sfx.Play(SfxId.Deny); hud.ShowHint("步数用完了，先上车"); return; }
            if (!board.IsOpen(column))
            {
                fx.Shake(hud.lanes[column].rectTransform, 8f, 0.2f);
                if (board.IsAdColumn(column))
                {
                    WatchAd("pack_column", () =>
                    {
                        if (board == null || !board.UnlockAd()) return;
                        SaveTrip();
                        view.Refresh();
                        RefreshChrome();
                        hud.ShowHint("加了一个空箱，放哪款都可以");
                    });
                    return;
                }
                Sfx.Play(SfxId.Deny);
                hud.ShowHint(column == PackBoard.SecondUnlock ? "送走 2 辆车后解锁" : "送走 1 辆车后解锁");
                return;
            }
            if (board.Selected < 0 && board.IsFullUniform(column))
            {
                Sfx.Play(SfxId.Tap);
                if (board.CanBoard) hud.ShowHint("这箱装好了，点「上车」");
                else OnRules();
                return;
            }
            StartCoroutine(MoveRoutine(column));
        }

        IEnumerator MoveRoutine(int column)
        {
            int run = runId;
            int moves = board.Moves;
            yield return view.PlayTap(column);
            if (run != runId) yield break;
            if (board.Moves > moves) SaveFirstAction();
            if (!string.IsNullOrEmpty(view.Blocked))
                hud.ShowHint(view.Blocked);
            RefreshChrome();
            Notice();
        }

        // ------------------------------------------------------------ 上车

        void OnBoard()
        {
            if (Locked || board.Won) return;
            if (!CurrentTrip) { Expired(); return; }
            if (!board.CanBoard)
            {
                Sfx.Play(SfxId.Deny);
                fx.Shake((RectTransform)hud.boardButton.transform, 8f, 0.2f);
                OnRules();
                return;
            }
            hud.ShowHint(null);
            bool adWasOpen = board.IsOpen(PackBoard.AdColumn);
            // A pause between departure and settlement must not lose this completed column.
            SaveTrip();
            List<PackBoard.Boarding> list = board.BoardAll();
            bool adClosed = adWasOpen && !board.IsOpen(PackBoard.AdColumn);
            if (list.Count > 0) SaveFirstAction();
            StartCoroutine(BoardRoutine(list, adClosed));
        }

        IEnumerator BoardRoutine(List<PackBoard.Boarding> list, bool adClosed)
        {
            int run = runId;
            // BoardAll has already advanced the model. Let each landing advance the HUD.
            hud.SetActions(false, false);
            yield return view.PlayBoard(list, CarReward);
            if (run != runId) yield break;
            RefreshChrome();
            if (board.Won)
            {
                yield return view.PlayFinale();
                if (!CurrentTrip) { Expired(); yield break; }
                int left = app.Wardrobe.PackPlaysLeft;
                var summary = new List<PackHud.PopupItem>();
                for (int car = 0; car < PackBoard.CarCount; car++)
                {
                    int count = app.Wardrobe.PackCredit(car);
                    foreach (var item in StageItems(app.Wardrobe.PackReward(car)))
                        summary.Add(new PackHud.PopupItem { Icon = item.Icon, Name = item.Name, Count = item.Count * count, Full = count == 0 });
                }
                string remaining = left > 0 ? "今天还能免费玩 " + left + " 次"
                    : app.Wardrobe.CanWatchForPack ? "看完广告还能再玩 1 次" : "今天的挑战次数已用完";
                yield return Ask("全部送达！", remaining, summary, "回首页", ReturnHome, null, null);
                yield break;
            }
            if (board.Car > 0 && list.Exists(b => b.CarDone))
            {
                string unlock = board.Car == 1 ? "第 5 个箱子已解锁" : board.Car == 2 ? "第 6 个箱子已解锁" : "";
                if (adClosed)
                    unlock = string.IsNullOrEmpty(unlock) ? "临时箱已收回" : unlock + "，临时箱已收回";
                if (!string.IsNullOrEmpty(unlock)) hud.ShowHint(unlock, 1.15f);
            }
            Notice();
        }

        /// <summary>一辆车坐满开走后弹奖励。看广告翻倍，没看完按单倍。</summary>
        IEnumerator CarReward(int car)
        {
            bool last = car >= PackBoard.CarCount - 1;
            string title = last ? "满载而归！" : "第 " + (car + 1) + " 辆车出发！";
            if (!CurrentTrip) { Expired(); yield break; }
            int[] mats = app.Wardrobe.PackReward(car);
            var items = StageItems(mats);
            if (app.Wardrobe.PackStageClaimed(car))
            {
                SaveTrip();
                hud.ShowHint("这辆车的奖励已领取");
                yield return new WaitForSeconds(.42f);
                yield break;
            }
            Analytics.PackCarClear(car + 1, last);
            if (!app.Wardrobe.Fits(mats))
            {
                app.Wardrobe.ClaimPackStage(car, 1);
                SaveTrip();
                yield return Ask(title, null, items, "继续", null, null, null, car: car);
                yield break;
            }
            int times = 1;
            yield return Ask(title, null, items, "领取", () =>
            {
                if (!CurrentTrip || !app.Wardrobe.ClaimPackStage(car, 1)) times = 0;
            }, app.Wardrobe.Fits(mats, 2) ? "双倍领取" : null, () =>
            {
                WatchAd("pack_double", () =>
                {
                    if (app.Wardrobe.ClaimPackStage(car, 2)) times = 2;
                    else if (!app.Wardrobe.ClaimPackStage(car, 1)) times = 0;
                }, () =>
                {
                    if (!app.Wardrobe.ClaimPackStage(car, 1)) times = 0;
                    hud.ShowHint("广告没看完，先领了单倍");
                });
            }, car: car);
            if (!CurrentTrip) { Expired(); yield break; }
            SaveTrip();
            int credited = times > 0 ? app.Wardrobe.PackCredit(car) : 0;
            if (credited > 0) FlyStage(items, credited, car);
        }

        List<PackHud.PopupItem> StageItems(int[] mats)
        {
            var list = new List<PackHud.PopupItem>();
            GameDatabase db = app.Database;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] <= 0) continue;
                Sprite icon = CraftView.MatIcon(db, m);
                list.Add(new PackHud.PopupItem { Icon = icon, Count = mats[m], Name = CraftCatalog.MatNames[m], Full = !app.Wardrobe.Fits(mats) });
            }
            return list;
        }

        void FlyStage(List<PackHud.PopupItem> items, int times, int car)
        {
            if (items == null || items.Count == 0) return;
            var bits = new RewardFly.Bit[items.Count];
            Vector3 origin = hud.RewardOrigin;
            for (int i = 0; i < items.Count; i++)
            {
                bits[i] = new RewardFly.Bit
                {
                    sprite = items[i].Icon,
                    count = items[i].Count * Mathf.Max(1, times),
                    world = origin,
                    aimed = true,
                    aim = hud.Node(car).position,
                    nudge = (i - (items.Count - 1) * 0.5f) * 96f,
                };
            }
            RewardFly.Play(this, bits, app.Database);
        }

        // ------------------------------------------------------------ 补充

        void OnRefill()
        {
            if (Locked || board.Won) return;
            if (!CurrentTrip) { Expired(); return; }
            if (!board.CanRefill)
            {
                Sfx.Play(SfxId.Deny);
                fx.Shake((RectTransform)hud.refillButton.transform, 8f, 0.2f);
                hud.ShowHint(board.OutOfSteps ? "步数用完了，先上车" : board.DeliveredAll
                    ? "本车已补完，整理剩下的衣服" : "箱子都满了，先移一移");
                return;
            }
            hud.ShowHint(null);
            List<PackBoard.Drop> drops = board.Refill();
            if (drops.Count > 0) SaveFirstAction();
            StartCoroutine(RefillRoutine(drops));
        }

        IEnumerator RefillRoutine(List<PackBoard.Drop> drops)
        {
            int run = runId;
            RefreshChrome();
            yield return view.PlayRefill(drops);
            if (run != runId) yield break;
            RefreshChrome();
            Notice();
        }

        // ------------------------------------------------------------ 堵住

        void Notice()
        {
            if (board == null || board.Won || popupOpen || !board.IsStuck) return;
            // 微信可能在救援弹窗或广告期间回收游戏，断点必须停在卡住的这一步。
            SaveTrip();
            StartCoroutine(StuckRoutine());
        }

        IEnumerator StuckRoutine()
        {
            popupOpen = true;
            yield return new WaitForSeconds(.30f);
            if (!CurrentTrip) { Expired(); yield break; }
            bool steps = board.CanExtend;
            bool blocked = board.SpaceBlocked;
            bool addBin = blocked && !board.IsOpen(PackBoard.AdColumn);
            string title = board.OutOfSteps ? "步数用完了" : "箱子满了";
            string space = addBin ? "加一个空箱" : "收起箱顶的衣服";
            string help = steps ? "增加 " + PackBoard.BonusSteps + " 步" + (blocked ? "，再" + space : "") : space;
            string scene = steps ? blocked ? "pack_steps_space" : "pack_steps"
                : addBin ? "pack_revive_column" : "pack_revive_take";
            string action = steps ? "看广告 +" + PackBoard.BonusSteps + "步" : "看广告复活";
            bool rescued = false;
            List<PackBoard.Drop> taken = null;
            int run = runId;
            Analytics.PackBlocked(board, scene);
            hud.ShowHint(null);
            int left = app.Wardrobe.PackPlaysLeft;
            FailureSheet sheet = null;
            bool CanChoose() => run == runId && !adBusy && !rescued && board != null && board.IsStuck;
            void Retry()
            {
                if (!CanChoose() || view.Busy || app.Wardrobe.PackPlaysLeft <= 0) return;
                if (!CurrentTrip || !app.Wardrobe.EndPack(ticket)) { Expired(); return; }
                sheet.Close();
                BeginTrip();
            }
            void Rescue()
            {
                if (!CanChoose()) return;
                sheet.SetBusy(true);
                WatchAd(scene, () =>
                {
                    if (steps) board.Extend();
                    if (addBin) board.UnlockAd();
                    else if (blocked) taken = board.Revive();
                    SaveTrip();
                    rescued = true;
                }, () => sheet.ShowError("未获得救援，请看完广告"));
            }
            string progress = blocked ? help : "还差 " + (board.CurrentSeats - board.SeatsFilled) + " 箱";
            sheet = FailureSheet.Open(hud.popupLayer, title, "第 " + (board.Car + 1) + " 辆车   ·   " + progress,
                action, Rescue, left > 0 ? "再玩一局   剩 " + left + " 次" : null, Retry,
                "结束本局", () => { if (CanChoose()) EndTrip(); }, SfxId.PackStuck);
            while (!rescued && run == runId) yield return null;
            if (run != runId) yield break;
            sheet.Close();
            if (taken != null) yield return view.PlayRevive(taken);
            else view.Refresh();
            popupOpen = false;
            Sfx.Play(SfxId.Hop);
            hud.ShowHint("已" + help, 1.5f);
            RefreshChrome();
            Notice();
        }

        // ------------------------------------------------------------ 公共

        IEnumerator Ask(string title, string sub, List<PackHud.PopupItem> items, string primary, UnityAction onPrimary,
            string ad, UnityAction onAd, int car = -1)
        {
            popupOpen = true;
            hud.ShowHint(null);
            yield return hud.Popup(title, sub, items, primary, onPrimary, ad, onAd, car);
            // The popup closes faster than the WeChat video. Wait for the actual callback.
            while (adBusy) yield return null;
            popupOpen = false;
        }

        void WatchAd(string scene, System.Action success, System.Action fail = null)
        {
            if (adBusy) return;
            if (!CurrentTrip) { Expired(); return; }
            int requestRun = runId;
            adBusy = true;
            string unit = WxBridge.ActivityAdUnitId;
            bool tracked = !string.IsNullOrEmpty(unit);
            if (tracked) Analytics.AdRequest(scene, unit);
            WxBridge.ShowRewarded(unit, () =>
            {
                if (requestRun != runId) return;
                adBusy = false;
                if (!CurrentTrip) { Expired(); return; }
                if (tracked)
                {
                    Analytics.AdShow(scene, unit);
                    Analytics.AdClose(scene, unit, true);
                }
                success?.Invoke();
            }, earlyClose =>
            {
                if (requestRun != runId) return;
                adBusy = false;
                if (!CurrentTrip) { Expired(); return; }
                if (tracked)
                {
                    if (earlyClose) Analytics.AdClose(scene, unit, false);
                    else Analytics.AdError(scene, unit, "load_or_show_failed");
                }
                Sfx.Play(SfxId.Deny);
                if (fail != null) fail();
                else hud.ShowHint(earlyClose ? "广告没看完" : "广告暂未准备好");
            });
        }

        void RefreshChrome()
        {
            if (hud == null || board == null) return;
            hud.ShowOrder(board, view.SpriteFor(board.PriorityType));
            bool idle = !view.Busy;
            hud.SetActions(board.CanBoard && idle, board.CanRefill && idle);
            if (!view.Busy)
                hud.SetProgress(board.Car, board.SeatsFilled, board.CurrentSeats);
        }

        void Update()
        {
            if (board == null || hud == null) return;
            bool idle = !Locked;
            hud.SetActions(idle && board.CanBoard, idle && board.CanRefill);
        }

        // Explicit, synchronously available styles keep both trips independent of wardrobe/catalog order.
        static readonly string[][] TripDresses =
        {
            new[] { "teal_sailor", "strawberry", "honey_bow", "grape_school", "black_ribbon" },
            new[] { "cherry_red", "sky_dot", "matcha_pinafore", "ivory_lace", "navy_stripe" }
        };

        ItemDef[] PickPalette(int trip)
        {
            string[] ids = TripDresses[PackOrder.Theme(trip) - 1];
            var picked = new ItemDef[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                picked[i] = app.Database.Find(ids[i]);
                if (picked[i] == null) return System.Array.Empty<ItemDef>();
            }
            return picked;
        }
    }
}
