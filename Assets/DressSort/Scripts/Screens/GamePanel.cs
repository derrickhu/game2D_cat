using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class GamePanel : Panel
    {
        GameHud hud;
        Button recordButton;
        Text recordLabel;
        bool recordOn;
        const string RecordPref = "dresssort_tt.record";
        BoardView board;
        BoardFx fx;
        SortBoard logic;
        LevelDef level;

        public BoardView Board => board;
        public BoardView Stage3D => board;

        public void DebugSetDragPreview(int colIndex) => board?.DebugSetDragPreview(colIndex);
        public void DebugTriggerColumnClearFx(int colIndex) => board?.DebugTriggerColumnClearFx(colIndex);

        const int MaxStepsAds = 2;

        int shuffleSerial;
        int dealSerial;
        int stepsAdCount;
        bool alarmAdUsed;
        bool toolAdBusy;
        FailureSheet failure;
        bool failOpen => failure != null;
        EnergyAdPopup energyPopup;
        bool leaving;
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
            Sfx.BindClick(hud.stepsAdButton, OnStepsAd);
            Sfx.BindSilent(hud.hookButton, OnHookClicked);
            hud.Wire(OnSwap, OnUndo, OnShuffle,
                () => { if (InputBlocked || board.Busy) return; CancelInput(); CancelSwap(); hud.ShowPause(true); },
                () => hud.ShowPause(false),
                OnFailHome,
                OnClearNow);

            if (DouyinBridge.IsDouyin)
            {
                recordButton = Ui3DKits.MakeJellyButton(hud.gear.transform.parent, "RecordToggle",
                    "soft_bar_blue", "录制", new Vector2(.5f,1), Vector2.zero,
                    new Vector2(174,78), 34, Color.white, onClick: ToggleRecording);
                recordLabel = recordButton.GetComponentInChildren<Text>();
                recordButton.transform.SetSiblingIndex(hud.gear.transform.GetSiblingIndex() + 1);
            }
            board = BoardView.Create(hud.boardRoot);
            board.AttachHud(hud);
            board.AllowIdle = () => guide == null && !InputBlocked && !app.RewardOverGame;
            fx = BoardFx.Create(hud.transform, app.Database);
            board.AttachFx(fx);
            board.OnColumnClicked = OnColumnClicked;
            board.OnItemClicked = OnSwapPick;
            Board3DStage.Active?.SetStageVisible(false);
        }

        internal void ShowResetStatus() => hud.ShowToast(CloudSync.ResetStatus);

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
                app.HeroStage.ShowOutfit(app.Wardrobe.EquippedDress, app.Wardrobe.EquippedWings, app.Wardrobe.EquippedHair, app.Wardrobe.EquippedShoes);
            level = app.CurrentLevel;
            if (level == null || !level.IsValid)
            {
                if (hud != null)
                    hud.ShowToast("这一关的配置不完整");
                return;
            }
            if (recordButton != null)
            {
                DouyinBridge.ResetVideo();
                recordButton.gameObject.SetActive(!app.GmPlay);
                if (!app.GmPlay && PlayerPrefs.GetInt(RecordPref, 1) != 0 && !DouyinBridge.IsRecording)
                    DouyinBridge.StartRecord();
            }
            TrackLevelStart();
            stepsAdCount = 0;
            alarmAdUsed = false;
            shuffleSerial = 0;
            Deal(level.seed, true);
        }

        void ToggleRecording()
        {
            if (app.GmPlay || app.RewardOverGame || leaving || clearing) return;
            bool enabled = !DouyinBridge.IsRecording;
            PlayerPrefs.SetInt(RecordPref, enabled ? 1 : 0);
            if (enabled) DouyinBridge.StartRecord();
            else DouyinBridge.StopRecord();
        }

        public override void OnHide()
        {
            if (DouyinBridge.IsRecording) DouyinBridge.StopRecord();
            HideGuide();
            dealSerial++;
            hud?.ResetButtons();
            toolAdBusy = false;
            CloseLesson();
            CloseFail();
            CancelSwap();
            CancelInput();
        }

        public SortBoard Logic => logic;
        internal RectTransform CollectedButton(int index) => hud.CollectedButton(index);
        internal RectTransform WinGiftSlot => logic != null && logic.IsWin() ? hud.holdSlot : null;

#if UNITY_EDITOR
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
            UpdateHud(false);
        }

#endif
        void Deal(int seed, bool intro = false)
        {
            HideGuide();
            CloseLesson();
            finished = false;
            clearing = false;
            queuedColumn = -1;
            dealSerial++;
            toolAdBusy = false;
            leaving = false;
            CloseFail();
            if (fx != null)
            {
                fx.Clear();
                fx.ClearBanners();
            }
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
            if (guide != null && (board.Busy || column != TutorialColumn())) return;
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
                        hud.ShowToast("闹钟响了");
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
            if (recordButton != null && !app.GmPlay)
            {
                ((RectTransform)recordButton.transform).anchoredPosition =
                    hud.gear.rectTransform.anchoredPosition + Vector2.right * 172;
                if (recordOn != DouyinBridge.IsRecording)
                {
                    recordOn = DouyinBridge.IsRecording;
                    recordLabel.text = recordOn ? "停止录制" : "录制";
                }
            }
            if (guide != null)
            {
                if (app.Wardrobe.FirstOutfit != FirstOutfitStep.Sort) HideGuide();
                else if (guide.gameObject.activeSelf == board.Busy) guide.gameObject.SetActive(!board.Busy);
            }
            if (leaving || failOpen || clearing || logic == null || !finished || logic.IsWin()) return;
            if (hud != null && hud.pauseLayer != null && hud.pauseLayer.gameObject.activeSelf) return;
            if (logic.OutOfMoves || logic.AlarmRang)
                PresentFail();
        }

        void PresentFail()
        {
            if (leaving || failOpen || hud == null || logic == null || clearing || logic.IsWin()) return;
            bool alarm = logic.AlarmRang;
            if (!alarm && !logic.OutOfMoves) return;
            finished = true;
            CancelInput();
            CancelSwap();
            hud.ShowPause(false);
            hud.ShowToast("");
            hud.SetStepsAd(false);
            bool offer = alarm ? !alarmAdUsed : stepsAdCount < MaxStepsAds;
            string reason = alarm ? "闹钟响了" : "步数用完了";
            string action = alarm ? "看广告复活 +5步" : "看广告 +" + NextStepsGrant + "步";
            string detail = alarm ? "拆掉闹钟，保留当前进度" :
                "第 " + level.index + " 关   ·   还差 " + (logic.ColumnCount - logic.SolvedCount) + " 列";
            if (!offer) detail = alarm ? "本局复活次数已用完" : "本局加步次数已用完";
            string retry = app.GmPlay ? "重新开始" : "重试   消耗 " + WardrobeService.EnergyPerLevel + " 体力";
            failure = FailureSheet.Open(transform, reason, detail, offer ? action : null,
                OnStepsAd, retry, OnRestart, "返回首页", OnFailHome, alarm ? SfxId.Alarm : SfxId.Stuck);
        }

        void CloseFail()
        {
            if (energyPopup != null) energyPopup.Close(false);
            energyPopup = null;
            if (failure != null) failure.Close();
            failure = null;
        }

        void OnFailHome()
        {
            if (leaving || toolAdBusy || energyPopup != null) return;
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
            if (!GmAccess.Levels || clearing || level == null || logic == null) return;
            CancelInput();
            HideGuide();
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
            if (!GmAccess.Levels) { app.Show(ScreenId.Home); yield break; }
            Complete();
        }

        IEnumerator PlayFinale()
        {
            if (DouyinBridge.IsRecording) DouyinBridge.RecordClip(3, 1);
            // Material stages always open the reward page. Show the title only once.
            bool onBoard = CraftCatalog.IsGiftLevel(level.index) && level.reward == null &&
                (level.blueprint == null || app.Wardrobe.HasBlueprint(level.blueprint));
            return board.Finale("整理完成！", onBoard);
        }

        void Complete()
        {
            if (app.RewardOverGame || (app.GmPlay && !GmAccess.Levels)) return;
            HideGuide();
            if (DouyinBridge.IsRecording) DouyinBridge.StopRecord();
            Analytics.LevelClear();
            app.PendingLevel = level;
            // GM 选关只预览，发放道具走单独的授权指令。
            bool freshPrint = false;
            if (!app.GmPlay && level.blueprint != null && !app.Wardrobe.IsUnlocked(level.blueprint))
            {
                freshPrint = app.Wardrobe.AddBlueprint(level.blueprint);
                app.PendingPrintSlot = level.blueprint.slot;
                app.OpenPrintTab = true;
            }
            int earnedButtons = 0;
            app.PendingMaterials = app.GmPlay
                ? CraftCatalog.MaterialsFor(level.index)
                : app.Wardrobe.ReportCleared(level.index, out earnedButtons);
            app.PendingButtons = earnedButtons;
            if (!app.GmPlay) RankService.Submit(app.Wardrobe.LevelsCleared);
            app.PendingNewPrint = freshPrint;
            app.Show(ScreenId.Reward);
        }

        void OnUndo()
        {
            CancelInput();
            if (!ToolsOpen) return;
            if (!logic.CanUndo)
            {
                Sfx.Play(SfxId.Deny);
                hud.ShowToast("没有可撤回的步骤");
                return;
            }
            CancelSwap();
            WatchTool("tool_undo", ApplyUndo);
        }

        void ToolApplied()
        {
            if (!app.GmPlay) app.Wardrobe.ReportToolUsed();
        }

        void ApplyUndo()
        {
            if (!logic.CanUndo) return;
            logic.Undo();
            ToolApplied();
            board.Refresh();
            finished = logic.OutOfMoves || logic.AlarmRang;
            CloseFail();
            UpdateHud();
            Sfx.Play(SfxId.Undo);
            hud.ShowToast("已撤回一步");
        }

        void OnShuffle()
        {
            CancelInput();
            if (!ToolsOpen) return;
            if (logic == null || !logic.CanShuffleUnsolved())
            {
                Sfx.Play(SfxId.Deny);
                hud.ShowToast("没有还能打乱的列");
                return;
            }
            CancelSwap();
            WatchTool("tool_shuffle", DoShuffle);
        }

        void DoShuffle()
        {
            shuffleSerial++;
            if (!logic.ShuffleUnsolved(level.seed + shuffleSerial * 104729)) return;
            ToolApplied();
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
            if (!ToolsOpen) return;
            if (board.PickMode)
            {
                CancelSwap();
                Sfx.Play(SfxId.Tap);
                hud.ShowToast("");
                return;
            }
            board.PickMode = true;
            hud.SetSwapArmed(true);
            Sfx.Play(SfxId.Tap);
            hud.ShowToast("选一件衣服，看完视频后交换");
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
            if (!ToolsOpen) return;
            if (!board.PickMode) return;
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
            CancelSwap();
            WatchTool("tool_swap", () => StartCoroutine(SwapRoutine(column, row)));
        }

        int NextStepsGrant => stepsAdCount == 0 ? 5 : 8;

        void OnHookClicked()
        {
            CancelInput();
            if (!ToolsOpen || (logic.Held == SortBoard.Empty && logic.Hook == SortBoard.Empty)) return;
            CancelSwap();
            WatchTool("temp_hook", () =>
            {
                logic.UnlockHook();
                Sfx.Play(SfxId.Unlock);
                if (fx != null && hud.hookSlot != null)
                    fx.Sparkles(hud.hookSlot.position, 8, 360f, 48f);
                StartCoroutine(HookUseRoutine());
            });
        }

        IEnumerator HookUseRoutine()
        {
            bool wasEmptyHook = logic.Hook == SortBoard.Empty;
            bool wasEmptyHand = logic.Held == SortBoard.Empty;
            yield return board.PlayHook(ToolApplied);
            UpdateHud();
            if (wasEmptyHook)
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
            if (toolAdBusy || energyPopup != null || logic == null || clearing || leaving || board.Busy || logic.IsWin()) return;
            if (!failOpen && InputBlocked) return;
            bool isAlarm = logic.AlarmRang;
            if (isAlarm && alarmAdUsed) return;
            if (!isAlarm && (stepsAdCount >= MaxStepsAds || logic.MoveLimit - logic.Steps > 5)) return;

            int ticket = dealSerial;
            int grant = isAlarm ? 5 : NextStepsGrant;
            toolAdBusy = true;
            if (failOpen) failure.SetBusy(true);
            string scene = isAlarm ? "alarm_revive" : "steps";
            Analytics.AdRequest(scene, WxBridge.ToolAdUnitId);
            WxBridge.ShowRewarded(WxBridge.ToolAdUnitId, () =>
            {
                if (ticket != dealSerial || logic == null || hud == null) return;
                toolAdBusy = false;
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
                if (ticket != dealSerial || hud == null) return;
                toolAdBusy = false;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.ToolAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.ToolAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                string msg = earlyClose ? "广告没看完" : "广告暂未准备好";
                if (failOpen)
                    failure.ShowError(msg);
                else
                    hud.ShowToast(msg);
            });
        }

        // The selection is validated before opening the video. No credit survives a new deal.
        void WatchTool(string scene, System.Action apply)
        {
            if (!ToolsOpen) return;
            int ticket = dealSerial;
            toolAdBusy = true;
            Analytics.AdRequest(scene, WxBridge.ToolAdUnitId);
            WxBridge.ShowRewarded(WxBridge.ToolAdUnitId, () =>
            {
                if (ticket != dealSerial || hud == null) return;
                toolAdBusy = false;
                Analytics.AdShow(scene, WxBridge.ToolAdUnitId);
                Analytics.AdClose(scene, WxBridge.ToolAdUnitId, true);
                if (ToolsOpen) apply();
            }, earlyClose =>
            {
                if (ticket != dealSerial || hud == null) return;
                toolAdBusy = false;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.ToolAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.ToolAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                hud.ShowToast(earlyClose ? "视频未看完，道具未使用" : "广告暂未准备好，请稍后再试");
            });
        }

        void FlySteps(int count = 5)
        {
            if (hud == null) return;
            Button from = failOpen ? failure.RescueButton : hud.stepsAdButton;
            Sprite sprite = app.Database != null ? app.Database.btnGameSteps : null;
            Vector3 world = from != null ? from.transform.position : hud.transform.position;
            Vector3 aim = hud.stepsPlate != null ? hud.stepsPlate.transform.position : world;
            RewardFly.Play(hud, new[]
            {
                new RewardFly.Bit { sprite = sprite, count = count, world = world, aimed = true, aim = aim },
            }, app.Database);
        }

        IEnumerator SwapRoutine(int column, int row)
        {
            yield return board.PlaySwap(column, row, ToolApplied);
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
            if (!isActiveAndEnabled || !failOpen || !finished || leaving || toolAdBusy || clearing ||
                energyPopup != null || board.Busy || logic == null || logic.IsWin() ||
                (!logic.OutOfMoves && !logic.AlarmRang)) return;

            if (!app.GmPlay && !app.Wardrobe.TryEnterLevel(level))
            {
                int ticket = dealSerial;
                energyPopup = PopupView.Open<EnergyAdPopup>("EnergyAdPopup", (RectTransform)transform, app, null);
                if (energyPopup != null)
                    energyPopup.Follow = () =>
                    {
                        energyPopup = null;
                        if (ticket == dealSerial) OnRestart();
                    };
                return;
            }
            Analytics.LevelFail(logic.AlarmRang ? "alarm" : "out_of_moves", LevelProgress());
            CloseFail();
            OnShow();
        }

        void UpdateHud(bool animate = true)
        {
            if (hud == null || level == null || logic == null) return;
            if (hud.levelLabel != null)
                hud.levelLabel.text = (app.GmPlay ? "GM 第 " : "第 ") + level.index + " 关";
            int left = Mathf.Max(0, logic.MoveLimit - logic.Steps);
            hud.SetSteps(left, animate && Application.isPlaying);
            hud.SyncButtons(logic, animate);
            hud.PaintHook(app.Database, logic.Hook != SortBoard.Empty, logic.Held == SortBoard.Empty);
            bool offerSteps = !failOpen && stepsAdCount < MaxStepsAds && left > 0 && left <= 5
                && !logic.IsWin() && !logic.AlarmRang;
            if (offerSteps)
                hud.SetStepsAdCaption("看广告 +" + NextStepsGrant + "步");
            hud.SetStepsAd(offerSteps);
            if (board == null) return;
            int column = TutorialColumn();
            if (column < 0)
            {
                HideGuide();
                return;
            }

            string side = column == 0 ? "左边" : column == logic.ColumnCount - 1 ? "右边" : "中间";
            string title, tip;
            switch (logic.Steps)
            {
                case 0:
                    title = "点" + side + "这一列";
                    tip = "挂上手里的红裙，接住最下面的黄裙";
                    break;
                case 1:
                    title = "把黄裙挂一起";
                    tip = "同款挂满一列，就能点亮一颗纽扣";
                    break;
                case 2:
                    title = "轮到绿裙啦";
                    tip = "点" + side + "一列，凑齐三件绿裙";
                    break;
                default:
                    title = "最后一件红裙";
                    tip = "挂好红裙，拿到下面的礼盒吧！";
                    break;
            }
            GuideAction(board.LaneTarget(column), title, tip, pause: hud.gear.rectTransform,
                move: logic.Steps + 1, total: logic.Recipe.Count);
        }

        int TutorialColumn()
        {
            if (app.GmPlay || level.index != 1 || app.Wardrobe.FirstOutfit != FirstOutfitStep.Sort
                || logic.IsWin() || logic.Recipe == null || logic.Steps >= logic.Recipe.Count) return -1;
            int column = logic.Recipe[logic.Steps];
            return logic.CanPlay(column) ? column : -1;
        }

        bool ToolsOpen => guide == null && logic != null && !InputBlocked && board != null && !board.Busy
            && !logic.IsWin() && !logic.AlarmRang && !logic.OutOfMoves;

        string StuckText()
        {
            return stepsAdCount >= MaxStepsAds
                ? "本局加步次数已用完"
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
