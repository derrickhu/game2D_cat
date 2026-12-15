using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GamePanel : Panel
    {
        GameHud hud;
        BoardView board;
        BoardFx fx;
        SortBoard logic;
        LevelDef level;

        public BoardView Board => board;
        public BoardView Stage3D => board;

        public void DebugSetDragPreview(int colIndex) => board?.DebugSetDragPreview(colIndex);
        public void DebugTriggerColumnClearFx(int colIndex) => board?.DebugTriggerColumnClearFx(colIndex);

        const int MaxStepsAds = 2;

        int shufflesLeft;
        int swapsLeft;
        int shuffleSerial;
        int dealSerial;
        int stepsAdCount;
        bool alarmAdUsed;
        bool toolAdBusy;
        bool failOpen;
        bool failShown;
        bool leaving;
        bool failWired;
        bool finished;
        bool clearing;
        int queuedColumn = -1;
        bool InputBlocked => lessonLayer != null || finished || clearing || leaving || failOpen || toolAdBusy
            || (hud.pauseLayer != null && hud.pauseLayer.gameObject.activeSelf);

        void CancelInput()
        {
            queuedColumn = -1;
            if (board == null) return;
            board.ClearPreview();
            board.CancelDragIfActive();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) CancelInput();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelInput();
        }

        protected override void Build()
        {
            Image frameBg = transform.Find("Backdrop") != null
                ? transform.Find("Backdrop").GetComponent<Image>()
                : null;
            if (frameBg != null)
                frameBg.enabled = false;

            hud = GameHud.Assemble((RectTransform)transform, app.Database);

            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 关卡创建 GameHud 失败");
                return;
            }

            Stretch(hud.transform as RectTransform);
            hud.transform.SetAsFirstSibling();
            if (hud.topBar != null)
                hud.topBar.SetParent(root, false);
            if (hud.pauseLayer != null)
                hud.pauseLayer.SetParent(transform, false);
            if (app.Database != null)
            {
                hud.sparkleSprite = app.Database.rewardSparkle;
                hud.BindMechanics(app.Database);
            }
            hud.EnsureClear(app.Database);
            hud.EnsureStepsAd(app.Database);
            EnsureFailReady();
            Sfx.BindClick(hud.stepsAdButton, OnStepsAd);
            Sfx.BindSilent(hud.hookButton, OnHookClicked);
            hud.Wire(OnSwap, OnUndo, OnShuffle,
                () => { CancelInput(); CancelSwap(); CloseFail(); hud.ShowPause(true); },
                () => hud.ShowPause(false),
                OnRestart,
                OnFailHome,
                OnClearNow);

            board = BoardView.Create(hud.boardRoot);
            board.AttachHud(hud);
            board.AllowIdle = () => !InputBlocked && !app.RewardOverGame;
            fx = BoardFx.Create(hud.transform, app.Database);
            board.AttachFx(fx);
            board.OnColumnClicked = OnColumnClicked;
            board.OnItemClicked = OnSwapPick;
            Board3DStage.Active?.SetStageVisible(false);
        }

        public void RefreshGm()
        {
            if (hud != null) hud.RefreshGm();
        }

        static void Stretch(RectTransform rect)
        {
            if (rect == null) return;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public override void OnShow()
        {
            Board3DStage.Active?.SetStageVisible(false);
            if (app != null && app.HeroStage != null && app.Wardrobe != null)
                app.HeroStage.ShowOutfit(app.Wardrobe.EquippedDress, app.Wardrobe.EquippedWings, app.Wardrobe.EquippedHair);
            level = app.CurrentLevel;
            if (level == null || !level.IsValid)
            {
                if (hud != null)
                    hud.ShowToast("这一关的配置不完整");
                return;
            }
            TrackLevelStart();
            stepsAdCount = 0;
            alarmAdUsed = false;
            shuffleSerial = 0;
            Deal(level.seed, true);
        }

        public override void OnHide()
        {
            CloseLesson();
            CloseFail();
            CancelSwap();
            CancelInput();
        }

        public SortBoard Logic => logic;
        internal RectTransform WinGiftSlot => logic != null && logic.IsWin() ? hud.holdSlot : null;

        public void DealWithSeed(int seed)
        {
            level = app.CurrentLevel;
            Deal(seed);
        }

        public void StepImmediate(int column)
        {
            if (!logic.CanPlay(column)) return;
            logic.Play(column);
            board.Refresh();
            UpdateHud();
        }

        /// <summary>intro：新进一关才放难关开场，洗牌和重开只重新发牌。</summary>
        void Deal(int seed, bool intro = false)
        {
            CloseLesson();
            finished = false;
            clearing = false;
            queuedColumn = -1;
            dealSerial++;
            failShown = false;
            leaving = false;
            CloseFail();
            if (fx != null)
            {
                fx.Clear();
                fx.ClearBanners();
            }
            SyncTools();
            if (board != null)
                board.PickMode = false;
            if (hud != null)
            {
                hud.RefreshGm();
                hud.SetSwapArmed(false);
                hud.ShowPause(false);
            }

            logic = new SortBoard(level.columns, level.columnHeight, level.columns, level.moveLimit);
            logic.SetCovers(level.dustCovers);
            logic.SetLocks(level.locks);
            logic.SetTargets(level.targets);
            logic.Deal(level.scrambleMoves, seed, level.parcels, level.alarms);

            int wardrobeTheme = hud != null ? hud.ApplyWardrobeTheme(level.index) : 0;
            board.SetWardrobeTheme(wardrobeTheme);
            board.Bind(logic, level.palette, level.mystery, app.Database.iconCheck);
            UpdateHud(false);
            if (hud != null)
                hud.ShowToast(LevelCatalog.IntroFor(level), false);

            if (!Application.isPlaying || !isActiveAndEnabled) return;
            if (intro && LevelCatalog.IsHard(level)) Sfx.Play(SfxId.HardLevel);
            board.PlayDealIn(app.PageCovered ? .065f : 0f);
            if (intro) ShowLesson();
        }

        void OnColumnClicked(int column)
        {
            if (InputBlocked || logic == null) return;
            hud?.ShowToast(null);
            if (board.Busy)
            {
                if (board.CanBufferTap && logic.CanPlay(column)) queuedColumn = column;
                return;
            }
            if (!logic.CanPlay(column))
            {
                Sfx.Play(SfxId.Deny);
                board.Deny(column);
                if (hud != null)
                {
                    if (logic.IsCovered(column))
                        hud.ShowToast("再叠好 " + logic.CoverLeft(column) + " 列，防尘罩就拉开");
                    else if (logic.IsLocked(column))
                        hud.ShowToast("锁着呢，先把带钥匙的那件顶出来");
                    else if (logic.IsColumnSolved(column))
                        hud.ShowToast("这列已经叠好了");
                    else if (logic.AlarmRang)
                        hud.ShowToast("闹钟响了，撤回一步或者重新开始");
                    else if (logic.OutOfMoves)
                        hud.ShowToast(StuckText());
                    else
                        hud.ShowToast("手里没有可放的");
                }
                return;
            }
            if (logic.Steps == 0 && hud != null)
                hud.ShowToast("");
            StartCoroutine(PlayRoutine(column));
        }

        IEnumerator PlayRoutine(int column)
        {
            int serial = dealSerial;
            queuedColumn = -1;
            int solvedBefore = logic != null ? logic.SolvedCount : 0;
            yield return board.PlayColumn(column);
            if (serial != dealSerial || clearing || leaving) yield break;
            if (logic != null && logic.SolvedCount > solvedBefore)
            {
                app?.HeroStage?.PlayGameCheer();
                hud?.PopHeroHeart();
            }
            int next = queuedColumn;
            queuedColumn = -1;
            UpdateHud();
            if (logic.LastUnlocked.Length > 0)
                hud.ShowToast("钥匙打开了一把锁");
            else if (logic.LastAlarmOff)
            {
                Sfx.Play(SfxId.AlarmOff);
                hud.ShowToast("闹钟关掉了");
            }
            else if (logic.LastOpened.Length > 0)
                hud.ShowToast("防尘罩拉开了");
            else if (level != null && level.index == 1 && logic.Steps == 1)
                hud.ShowToast("把同款挂满一列，就能收进衣袋", true);
            else if (level != null && level.index == 1 && logic.Steps == 2)
                hud.ShowToast("");
            else if (logic.LastPlayKind == SortBoard.PlayKind.EjectToHand)
                hud.ShowToast("已取出列底裙子，随时可点挂钩互换");
            else if (logic.LastPlayKind == SortBoard.PlayKind.FillAndReturnHook)
                hud.ShowToast("补齐这一列，挂钩上的衣服回手里啦");

            if (logic.IsWin())
            {
                finished = true;
                hud.ShowToast("");
                yield return PlayFinale();
                Complete();
                yield break;
            }

            if (logic.AlarmRang)
            {
                finished = true;
                PresentFail();
                yield break;
            }

            if (logic.OutOfMoves)
            {
                finished = true;
                PresentFail();
                yield break;
            }
            if (next >= 0 && !InputBlocked && !board.PickMode && logic.CanPlay(next))
                OnColumnClicked(next);
        }

        void Update()
        {
            if (leaving || failOpen || clearing || logic == null || !finished || logic.IsWin()) return;
            if (hud != null && hud.pauseLayer != null && hud.pauseLayer.gameObject.activeSelf) return;
            if (logic.OutOfMoves || logic.AlarmRang)
                PresentFail();
        }

        void EnsureFailReady()
        {
            if (hud == null) return;
            hud.EnsureFail(app != null ? app.Database : null);
            if (hud.failLayer != null && hud.failLayer.parent != transform)
            {
                hud.failLayer.SetParent(transform, false);
                Stretch(hud.failLayer);
            }
            if (failWired) return;
            failWired = true;
            Sfx.BindClick(hud.failAdButton, OnStepsAd);
            Sfx.BindClick(hud.failRestartButton, OnRestart);
            Sfx.BindClick(hud.failHomeButton, OnFailHome);
        }

        void PresentFail()
        {
            if (leaving || failOpen || hud == null || logic == null || clearing || logic.IsWin()) return;
            EnsureFailReady();
            failOpen = true;
            CancelSwap();
            hud.ShowToast("");
            bool first = !failShown;
            failShown = true;
            if (first)
                WxBridge.Vibrate(WxBridge.Buzz.Heavy);
            if (logic.AlarmRang)
            {
                if (first)
                    Sfx.PlaySting(SfxId.Alarm);
                bool canReviveAlarm = !alarmAdUsed;
                hud.SetFailAdCaption("拆掉闹钟 +5步");
                hud.ShowFail("闹钟响了",
                    canReviveAlarm ? "看广告拆掉闹钟，再加 5 步继续" : "重新开始，或者回到首页",
                    canReviveAlarm);
                return;
            }
            if (first)
                Sfx.PlaySting(SfxId.Stuck);
            bool ad = stepsAdCount < MaxStepsAds;
            int grant = NextStepsGrant;
            hud.SetFailAdCaption("看广告 +" + grant + "步");
            hud.ShowFail("步数用完了",
                ad ? "看广告，再加 " + grant + " 步继续" : "这关加步次数已用完",
                ad);
        }

        void CloseFail()
        {
            failOpen = false;
            Sfx.StopSting();
            if (hud != null)
                hud.HideFail();
        }

        void OnFailHome()
        {
            leaving = true;
            if (hud != null)
                hud.ShowPause(false);
            bool failed = finished && logic != null && !logic.IsWin();
            string reason = logic != null && logic.AlarmRang ? "alarm" : "out_of_moves";
            CloseFail();
            if (level != null && !finished)
                Analytics.LevelFail("quit_to_home", LevelProgress());
            else if (level != null && failed)
                Analytics.LevelFail(reason, LevelProgress());
            app.Show(ScreenId.Home);
        }

        void OnClearNow()
        {
            CancelInput();
            if (!WxBridge.AllowGm || clearing || level == null || logic == null) return;
            clearing = true;
            finished = true;
            CloseFail();
            CancelSwap();
            if (hud != null)
            {
                hud.ShowPause(false);
                hud.ShowToast("");
            }
            StartCoroutine(ClearNowRoutine());
        }

        IEnumerator ClearNowRoutine()
        {
            if (board != null)
            {
                board.StopAllCoroutines();
                yield return PlayFinale();
            }
            Complete();
        }

        IEnumerator PlayFinale()
        {
            // Material stages always open the reward page. Show the title only once.
            bool onBoard = CraftCatalog.IsGiftLevel(level.index) && level.reward == null &&
                (level.blueprint == null || app.Wardrobe.HasBlueprint(level.blueprint));
            return board.Finale("整理完成！", onBoard);
        }

        void Complete()
        {
            int spare = Mathf.Max(0, level.moveLimit - logic.Steps);
            int stars = 1 + Mathf.Clamp(spare / Mathf.Max(1, level.moveLimit / 3), 0, 2);
            Analytics.LevelClear(stars);
            app.PendingLevel = level;
            app.PendingStars = stars;
            // 图纸要进工坊，GM 也入库。关卡进度仍然不写。
            bool freshPrint = false;
            if (level.blueprint != null)
            {
                freshPrint = app.Wardrobe.AddBlueprint(level.blueprint);
                app.PendingPrintSlot = level.blueprint.slot;
                app.OpenPrintTab = true;
            }
            int[] mats = CraftCatalog.MaterialsFor(level.index, app.Wardrobe.Shortage());
            if (!app.GmPlay)
            {
                app.Wardrobe.ReportCleared(level.index, stars);
                RankService.Submit(app.Wardrobe.LevelsCleared);
                app.Wardrobe.AddMaterials(mats);
            }
            app.PendingMaterials = mats;
            app.PendingNewPrint = freshPrint;
            if (level.reward != null || freshPrint || CraftCatalog.Any(mats))
            {
                app.Show(ScreenId.Reward);
                return;
            }
            if (app.GmPlay)
            {
                LevelDef gmNext = app.LevelAt(level.index + 1);
                if (gmNext == null)
                {
                    app.Notice = "GM 第 " + level.index + " 关过了";
                    app.Show(ScreenId.Home);
                    return;
                }
                app.CurrentLevel = gmNext;
                level = gmNext;
                TrackLevelStart();
                Deal(level.seed, true);
                return;
            }
            GoNext(mats);
        }

        /// <summary>过关直接接下一关，不回选关页。体力不够或全部通关就回首页。</summary>
        void GoNext(int[] gained)
        {
            string got = CraftCatalog.Any(gained) ? "获得 " + CraftCatalog.Describe(gained) + "\n" : "";
            LevelDef next = app.NextLevel;
            if (next == null)
            {
                app.Notice = got + "全部 " + app.LevelCount + " 关都通关啦";
                app.Show(ScreenId.Home);
                return;
            }
            if (!app.Wardrobe.SpendEnergy())
            {
                app.Notice = got + "体力不够了";
                app.OfferEnergyAd = true;
                app.Show(ScreenId.Home);
                return;
            }
            app.CurrentLevel = next;
            level = next;
            TrackLevelStart();
            Deal(level.seed, true);
            CraftView.ShowGain(this, root, app.Database, gained);
        }

        void OnUndo()
        {
            CancelInput();
            if (board.Busy) return;
            if (!logic.CanUndo)
            {
                Sfx.Play(SfxId.Deny);
                hud.ShowToast("没有可撤回的步骤");
                return;
            }
            CancelSwap();
            logic.Undo();
            board.Refresh();
            finished = logic.OutOfMoves || logic.AlarmRang;
            CloseFail();
            if (!finished)
                failShown = false;
            UpdateHud();
            Sfx.Play(SfxId.Undo);
            hud.ShowToast("已撤回一步");
        }

        void OnShuffle()
        {
            CancelInput();
            if (board.Busy || !ToolsOpen) return;
            if (logic == null || !logic.CanShuffleUnsolved())
            {
                Sfx.Play(SfxId.Deny);
                hud.ShowToast("没有还能打乱的列");
                return;
            }
            if (shufflesLeft <= 0)
            {
                OfferToolAd(false);
                return;
            }
            DoShuffle();
        }

        void DoShuffle()
        {
            if (logic == null || !logic.CanShuffleUnsolved())
            {
                SyncTools();
                UpdateHud();
                hud.ShowToast("没有还能打乱的列");
                return;
            }
            if (app.Wardrobe == null || !app.Wardrobe.TrySpendShuffle())
            {
                SyncTools();
                UpdateHud();
                return;
            }
            shuffleSerial++;
            logic.ShuffleUnsolved(level.seed + shuffleSerial * 104729);
            board.Refresh();
            UpdateHud();
            Sfx.Play(SfxId.Shuffle);
            hud.ShowToast("没排好的列打乱了");
            if (logic.IsWin())
            {
                finished = true;
                hud.ShowToast("");
                StartCoroutine(ShuffleWin());
            }
        }

        IEnumerator ShuffleWin()
        {
            yield return PlayFinale();
            Complete();
        }

        void OnSwap()
        {
            CancelInput();
            if (board.Busy || !ToolsOpen) return;
            if (board.PickMode)
            {
                CancelSwap();
                Sfx.Play(SfxId.Tap);
                hud.ShowToast("");
                return;
            }
            if (swapsLeft <= 0)
            {
                OfferToolAd(true);
                return;
            }
            board.PickMode = true;
            hud.SetSwapArmed(true);
            Sfx.Play(SfxId.Tap);
            hud.ShowToast("点架上任意一件，和手里这件交换");
        }

        void CancelSwap()
        {
            if (board != null)
                board.PickMode = false;
            if (hud != null)
                hud.SetSwapArmed(false);
        }

        void OnSwapPick(int column, int row)
        {
            if (board.Busy || !ToolsOpen) return;
            if (!logic.CanSwap(column, row))
            {
                Sfx.Play(SfxId.Deny);
                if (logic.IsCovered(column))
                    hud.ShowToast("防尘罩还没拉开");
                else if (logic.IsLocked(column))
                    hud.ShowToast("这列还锁着");
                else if (logic.HasKey(column, row) || logic.AlarmLeft(column, row) >= 0)
                    hud.ShowToast("挂钥匙和闹钟的要靠顶出来，换不了");
                else if (logic.IsWrapped(column, row))
                    hud.ShowToast("包裹还没拆开，换不了");
                else
                    hud.ShowToast(row < 0 ? "这列是空的" : "两件一样，换了没变化");
                return;
            }
            if (app.Wardrobe == null || !app.Wardrobe.TrySpendSwap())
            {
                CancelSwap();
                SyncTools();
                UpdateHud();
                hud.ShowToast("交换次数用完了");
                return;
            }
            CancelSwap();
            SyncTools();
            StartCoroutine(SwapRoutine(column, row));
        }

        int NextStepsGrant => stepsAdCount == 0 ? 5 : 8;

        void OnHookClicked()
        {
            CancelInput();
            if (board == null || board.Busy || logic == null || clearing || finished || logic.IsWin() || logic.AlarmRang) return;
            CancelSwap();
            if (!logic.HookUnlocked)
            {
                if (toolAdBusy) return;
                int ticket = dealSerial;
                toolAdBusy = true;
                const string scene = "temp_hook";
                Analytics.AdRequest(scene, WxBridge.ToolAdUnitId);
                WxBridge.ShowRewarded(WxBridge.ToolAdUnitId, () =>
                {
                    toolAdBusy = false;
                    if (ticket != dealSerial || logic == null || hud == null) return;
                    logic.UnlockHook();
                    Analytics.AdShow(scene, WxBridge.ToolAdUnitId);
                    Analytics.AdClose(scene, WxBridge.ToolAdUnitId, true);
                    Sfx.Play(SfxId.Unlock);
                    if (fx != null && hud.hookSlot != null)
                        fx.Sparkles(hud.hookSlot.position, 8, 360f, 48f);
                    UpdateHud();
                    if (logic.CanUseHook && !board.Busy)
                        StartCoroutine(HookUseRoutine(true));
                    else
                        hud.ShowToast("本局临时挂钩已解锁！随时暂存或互换");
                }, earlyClose =>
                {
                    toolAdBusy = false;
                    if (ticket != dealSerial || hud == null) return;
                    if (earlyClose) Analytics.AdClose(scene, WxBridge.ToolAdUnitId, false);
                    else Analytics.AdError(scene, WxBridge.ToolAdUnitId, "load_or_show_failed");
                    Sfx.Play(SfxId.Deny);
                    hud.ShowToast(earlyClose ? "看完视频即可解锁本局挂钩" : "广告暂未准备好，稍后再试");
                });
                return;
            }

            if (!logic.CanUseHook)
            {
                Sfx.Play(SfxId.Deny);
                return;
            }
            StartCoroutine(HookUseRoutine(false));
        }

        IEnumerator HookUseRoutine(bool justUnlocked)
        {
            bool wasEmptyHook = logic.Hook == SortBoard.Empty;
            bool wasEmptyHand = logic.Held == SortBoard.Empty;
            yield return board.PlayHook();
            UpdateHud();
            if (justUnlocked && wasEmptyHook)
                hud.ShowToast("挂钩已解锁并暂存！点任意一列取出列底那件");
            else if (wasEmptyHook)
                hud.ShowToast("已挂上临时挂钩，点任意一列取出列底那件");
            else if (wasEmptyHand)
                hud.ShowToast("已从挂钩取回手里");
            else
                hud.ShowToast("已与临时挂钩互换（不耗步数）");

            if (logic.IsWin())
            {
                finished = true;
                hud.ShowToast("");
                yield return PlayFinale();
                Complete();
            }
        }

        void OnStepsAd()
        {
            CancelInput();
            if (toolAdBusy || logic == null || clearing || logic.IsWin()) return;
            bool isAlarm = logic.AlarmRang;
            if (isAlarm && alarmAdUsed) return;
            if (!isAlarm && (stepsAdCount >= MaxStepsAds || logic.MoveLimit - logic.Steps > 5)) return;

            int ticket = dealSerial;
            int grant = isAlarm ? 5 : NextStepsGrant;
            toolAdBusy = true;
            if (hud != null && hud.failAdButton != null)
                hud.failAdButton.interactable = false;
            string scene = isAlarm ? "alarm_revive" : "steps";
            Analytics.AdRequest(scene, WxBridge.ToolAdUnitId);
            WxBridge.ShowRewarded(WxBridge.ToolAdUnitId, () =>
            {
                toolAdBusy = false;
                if (ticket != dealSerial || logic == null || hud == null) return;
                if (isAlarm)
                {
                    alarmAdUsed = true;
                    logic.DisarmAlarmsAndGrantMoves(grant);
                    Sfx.Play(SfxId.AlarmOff);
                    board.Refresh();
                    hud.ShowToast("闹钟已拆除，再加 " + grant + " 步！");
                }
                else
                {
                    stepsAdCount++;
                    logic.GrantMoves(grant);
                }
                FlySteps(grant);
                CloseFail();
                if (!logic.OutOfMoves && !logic.IsWin() && !logic.AlarmRang)
                    finished = false;
                Analytics.AdShow(scene, WxBridge.ToolAdUnitId);
                Analytics.AdClose(scene, WxBridge.ToolAdUnitId, true);
                UpdateHud();
            }, earlyClose =>
            {
                toolAdBusy = false;
                if (ticket != dealSerial || hud == null) return;
                if (hud.failAdButton != null)
                    hud.failAdButton.interactable = true;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.ToolAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.ToolAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                string msg = earlyClose ? "广告没看完" : "广告暂未准备好";
                if (failOpen)
                    hud.ShowFail(isAlarm ? "闹钟响了" : "步数用完了", msg, true);
                else
                    hud.ShowToast(msg);
            });
        }

        void OfferToolAd(bool swap)
        {
            if (toolAdBusy || !ToolsOpen) return;
            toolAdBusy = true;
            string scene = swap ? "tool_swap" : "tool_shuffle";
            Analytics.AdRequest(scene, WxBridge.ToolAdUnitId);
            WxBridge.ShowRewarded(WxBridge.ToolAdUnitId, () =>
            {
                toolAdBusy = false;
                if (app.Wardrobe != null)
                {
                    if (swap)
                        app.Wardrobe.GrantSwap();
                    else
                        app.Wardrobe.GrantShuffle();
                }
                SyncTools();
                UpdateHud();
                Analytics.AdShow(scene, WxBridge.ToolAdUnitId);
                Analytics.AdClose(scene, WxBridge.ToolAdUnitId, true);
                FlyTool(swap);
                if (!ToolsOpen || board == null) return;
                if (swap)
                {
                    board.PickMode = true;
                    hud.SetSwapArmed(true);
                    hud.ShowToast("点一件和手里的换");
                    return;
                }
                if (!board.Busy)
                    DoShuffle();
            }, earlyClose =>
            {
                toolAdBusy = false;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.ToolAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.ToolAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                hud.ShowToast(earlyClose ? "广告没看完" : "广告暂未准备好");
            });
        }

        void FlySteps(int count = 5)
        {
            if (hud == null) return;
            Button from = hud.failAdButton != null && hud.failAdButton.gameObject.activeInHierarchy
                ? hud.failAdButton
                : hud.stepsAdButton;
            Sprite sprite = app.Database != null ? app.Database.btnGameSteps : null;
            Vector3 world = from != null ? from.transform.position : hud.transform.position;
            Vector3 aim = hud.stepsPlate != null ? hud.stepsPlate.transform.position : world;
            RewardFly.Play(hud, new[]
            {
                new RewardFly.Bit { sprite = sprite, count = count, world = world, aimed = true, aim = aim },
            }, app.Database);
        }

        void FlyTool(bool swap)
        {
            if (hud == null) return;
            Button button = swap ? hud.swapButton : hud.shuffleButton;
            Image image = button != null ? button.targetGraphic as Image : null;
            Sprite sprite = image != null ? image.sprite : null;
            if (sprite == null && app.Database != null)
                sprite = swap ? app.Database.btnGameSwap : app.Database.btnGameShuffle;
            Vector3 world = button != null ? button.transform.position : hud.transform.position;
            RewardFly.Play(hud, new[]
            {
                new RewardFly.Bit { sprite = sprite, count = 1, world = world },
            }, app.Database);
        }

        IEnumerator SwapRoutine(int column, int row)
        {
            yield return board.PlaySwap(column, row);
            UpdateHud();
            hud.ShowToast(logic.LastOpened.Length > 0 ? "交换成功，防尘罩拉开了" : "交换成功");
            if (logic.IsWin())
            {
                finished = true;
                hud.ShowToast("");
                yield return PlayFinale();
                Complete();
            }
        }

        void OnRestart()
        {
            CancelInput();
            if (board.Busy) return;
            hud.ShowPause(false);
            if (level != null && logic != null && !logic.IsWin())
            {
                if (!finished)
                    Analytics.LevelFail("restart", LevelProgress());
                else if (logic.OutOfMoves || logic.AlarmRang)
                    Analytics.LevelFail(logic.AlarmRang ? "alarm" : "out_of_moves", LevelProgress());
            }
            TrackLevelStart();
            stepsAdCount = 0;
            alarmAdUsed = false;
            shuffleSerial = 0;
            Deal(level.seed);
            Sfx.Play(SfxId.Shuffle);
            hud.ShowToast("重新开始");
        }

        void UpdateHud(bool animate = true)
        {
            if (hud == null || level == null || logic == null) return;
            if (hud.levelLabel != null)
                hud.levelLabel.text = (app.GmPlay ? "GM 第 " : "第 ") + level.index + " 关";
            int left = Mathf.Max(0, logic.MoveLimit - logic.Steps);
            hud.SetSteps(left, animate && Application.isPlaying);
            hud.SetProgress(logic.SolvedCount, logic.ColumnCount);
            hud.SetCounts(swapsLeft, shufflesLeft);
            hud.PaintHook(app.Database, logic.HookUnlocked, logic.Hook != SortBoard.Empty, logic.Held == SortBoard.Empty);
            bool offerSteps = !failOpen && stepsAdCount < MaxStepsAds && left > 0 && left <= 5
                && !logic.IsWin() && !logic.AlarmRang;
            if (offerSteps)
                hud.SetStepsAdCaption("看广告 +" + NextStepsGrant + "步");
            hud.SetStepsAd(offerSteps);
            if (board != null)
                board.ConfigureHints(PickGuideColumn());
        }

        int PickGuideColumn()
        {
            if (level == null || logic == null || level.index != 1 || logic.Steps >= 2 || logic.IsWin())
                return -1;
            if (logic.Steps == 0 && logic.Recipe != null && logic.Recipe.Count > 0 && logic.CanPlay(logic.Recipe[0]))
                return logic.Recipe[0];
            int held = logic.Held;
            if (held >= 0 && held != logic.MysteryIndex)
            {
                for (int c = 0; c < logic.ColumnCount; c++)
                {
                    if (!logic.CanPlay(c)) continue;
                    var col = logic.Column(c);
                    if (col.Count > 0 && col[0] == held)
                        return c;
                }
            }
            for (int c = 0; c < logic.ColumnCount; c++)
            {
                if (logic.CanPlay(c)) return c;
            }
            return -1;
        }

        void SyncTools()
        {
            swapsLeft = app != null && app.Wardrobe != null ? app.Wardrobe.SwapsToday : 0;
            shufflesLeft = app != null && app.Wardrobe != null ? app.Wardrobe.ShufflesToday : 0;
        }

        bool ToolsOpen => logic != null && !clearing && !logic.IsWin() && !logic.AlarmRang;

        string StuckText()
        {
            return stepsAdCount >= MaxStepsAds
                ? "步数用完了，撤回或者重新开始"
                : "步数用完了，点步数下的广告加 " + NextStepsGrant + " 步";
        }

        void TrackLevelStart()
        {
            if (level == null) return;
            Analytics.LevelStart(level.index, "第" + level.index + "关");
        }

        float LevelProgress()
        {
            if (level == null || level.moveLimit <= 0 || logic == null) return 0f;
            return Mathf.Clamp01((float)logic.Steps / level.moveLimit);
        }
    }
}
