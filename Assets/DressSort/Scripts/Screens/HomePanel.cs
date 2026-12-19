using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public partial class HomePanel : Panel
    {
        HomeHud hud;
        PaperDoll doll;
        Coroutine toastRoutine;
        PackLimitPopup packLimit;
        static readonly ItemSlot[] GmSlots = { ItemSlot.Dress, ItemSlot.Hair, ItemSlot.Wings, ItemSlot.Shoes };
        static readonly string[] GmSlotNames = { "裙子", "发型", "翅膀", "鞋子" };

        GameObject gmLayer;
        GameObject gmUnlock;
        RectTransform gmRows;
        Text gmNumber;
        int gmPick = 1;
        int gmSlot;

        protected override void Build()
        {
            // Phase 0 全 3D 休闲 UI：直接走 HomeHud.Assemble 构建最新 3D 透明 HUD（跳过旧版 2D HomeScreen.prefab）
            hud = HomeHud.Assemble(root, app.Database);

            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 首页创建 HomeHud 失败");
                return;
            }

            hud.ApplyChromeLayout();
            hud.Wire(OnStart, () => app.Show(ScreenId.DressUp), OnEnergyPlus, TapVersion, OpenGm, OnSide);
            hud.RefreshGm();

            if (root.parent is RectTransform frame)
                hud.BindStage(frame);

            if (hud.dollSlot != null)
            {
                doll = PaperDoll.CreateFill(hud.dollSlot, ScreenId.Home, true);
            }
            else
            {
                doll = PaperDoll.Create(root, new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(640f, 780f), ScreenId.Home, true);
            }
            doll.TapAction = hud.OnDollTapped;
        }

        public void RefreshGm()
        {
            if (hud != null) hud.RefreshGm();
            if (gmLayer != null && accessAtOpen != AccessMask && !wiping) CloseGm();
        }

        int badgeDay;
        float nextDayCheck;

        void Update()
        {
            if (Time.unscaledTime < nextDayCheck) return;
            nextDayCheck = Time.unscaledTime + 1f;
            if (badgeDay != 0 && badgeDay != WardrobeService.TaskDay) OnShow();
        }

        public override void OnShow()
        {
            if (DouyinBridge.IsDouyin)
            {
                DouyinBridge.StateChanged -= RefreshDouyin;
                DouyinBridge.StateChanged += RefreshDouyin;
                RefreshDouyin();
            }
            badgeDay = WardrobeService.TaskDay;
            RefreshGm();
            if (doll != null)
                doll.Show(app.Wardrobe.EquippedDress, app.Wardrobe.EquippedWings,
                    app.Wardrobe.EquippedHair, app.Wardrobe.EquippedShoes);
            if (hud != null)
            {
                hud.SetEnergy(app.Wardrobe.RecoverEnergy(), WardrobeService.MaxEnergy);
                hud.SetButtonBalance(app.Wardrobe.ButtonBalance);
                if(app.Wardrobe.Pulls==0)hud.HighlightStudio();
            }
            if (hud != null && hud.progressLabel != null)
                hud.progressLabel.text = $"{app.Wardrobe.UnlockedCount} / {app.Wardrobe.TotalCount}";
            if (hud != null)
            {
                LevelDef next = app.NextLevel;
                hud.SetStartCaption(next != null ? "第" + next.index + "关" : "已通关");
                hud.EnsureShare(app.Database);
                WardrobeService w = app.Wardrobe;
                hud.SetSideBadge("checkin", !w.CheckedInToday);
                hud.SetSideBadge("quest", w.AnyTaskReady);
                hud.SetSideBadge("workshop", w.AnyCraftReady);
                int packLeft = w.PackPlaysLeft;
                string badge = w.HasPackInProgress ? "继续" : packLeft > 0
                    ? packLeft + "/" + WardrobeService.PackPlaysPerDay : w.CanWatchForPack ? "加赛" : null;
                hud.SetSideBadge("event", badge != null, badge);
                hud.SetSideBadge("circle", false);
                hud.SetSideBadge("rank", false);
            }
            if (!string.IsNullOrEmpty(app.Notice))
            {
                Toast(app.Notice);
                app.Notice = null;
            }
            if (app.OfferEnergyAd)
            {
                app.OfferEnergyAd = false;
                OpenEnergy(null);
            }
            // A day rollover or imported save may have changed the offer while it was visible.
            if (packLimit != null && !packLimit.IsCurrent) packLimit.Close(false);
            if (app.ShowPackLimitOnReturn)
            {
                app.ShowPackLimitOnReturn = false;
                if (!app.Wardrobe.HasPackInProgress && app.Wardrobe.PackPlaysLeft == 0)
                    OpenPackLimit();
            }
        }

        void RefreshDouyin()
        {
            if (!hud || !app) return;
            hud.SyncDouyinEntries();
            hud.SetSideBadge("sidebar", app.Wardrobe.CanClaimDouyin(true));
            hud.SetSideBadge("desktop", app.Wardrobe.CanClaimDouyin(false));
        }

        void OnDestroy() => DouyinBridge.StateChanged -= RefreshDouyin;

        public override void OnHide()
        {
            DouyinBridge.StateChanged -= RefreshDouyin;
            CloseGm();
            taps.Reset();
            if (diagnostic != null) diagnostic.Close();
            if (hud != null) hud.ResetStudioIcon();
            if (packLimit != null) packLimit.Close(false);
            packLimit = null;
        }

        void OpenPackLimit()
        {
            if (packLimit == null)
                packLimit = PopupView.Open<PackLimitPopup>("PackLimit", (RectTransform)transform, app, OnShow);
        }

        void OnStart()
        {
            if (app.PageCovered) return;
            LevelDef next = app.NextLevel;
            if (next == null)
            {
                Toast("全部 " + app.LevelCount + " 关都通关啦");
                return;
            }
            if (app.Wardrobe.RecoverEnergy() < WardrobeService.EnergyPerLevel)
            {
                OpenEnergy(() => app.StartLevel(next));
                return;
            }
            if (!app.StartLevel(next))
                OpenEnergy(() => app.StartLevel(next));
        }

        void OnEnergyPlus()
        {
            OpenEnergy(null);
        }

        void OpenEnergy(Action follow)
        {
            RectTransform layer = root.parent as RectTransform ?? root;
            EnergyAdPopup popup = PopupView.Open<EnergyAdPopup>("EnergyAdPopup", layer, app, OnShow);
            if (popup != null)
                popup.Follow = follow;
        }

        void ShiftGm(int step)
        {
            if (!GmAccess.Levels || wiping) return;
            gmPick = Mathf.Clamp(gmPick + step, 1, app.LevelCount);
            PaintGmNumber();
        }

        void PaintGmNumber()
        {
            if (gmNumber != null)
                gmNumber.text = "第 " + gmPick + " 关";
        }

        void EnterGm()
        {
            if (!GmAccess.Levels || wiping) return;
            LevelDef level = app.LevelAt(gmPick);
            if (level == null)
            {
                Toast("没有第 " + gmPick + " 关");
                return;
            }
            CloseGm();
            app.StartGm(level);
        }

        void OpenWorkshop()
        {
            if (!GmAccess.Grants || wiping) return;
            app.Wardrobe.UnlockWorkshop();
            CloseGm();
            app.Show(ScreenId.Workshop);
        }

        void OpenUnlock()
        {
            if (!GmAccess.Grants || wiping) return;
            if (gmUnlock != null || gmLayer == null) return;
            RectTransform layer = root.parent as RectTransform ?? root;
            var go = new GameObject("GmUnlock", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(layer, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetAsLastSibling();
            var dim = go.GetComponent<Image>();
            dim.sprite = UiKit.SoftRect;
            dim.type = Image.Type.Sliced;
            dim.color = new Color(0.2f, 0.12f, 0.14f, 0.45f);
            dim.raycastTarget = true;
            gmUnlock = go;

            var sheet = Ui3DKits.MakeModalShell(rect,"ItemsPanel","解锁装扮",new Vector2(900,1340),
                "lobby_blue",out Button xButton,out _,out _,out _,out _);
            Sfx.BindClick(xButton,CloseUnlock);
            var board = sheet.GetComponent<Image>();
            for (int i = 0; i < GmSlotNames.Length; i++)
            {
                int index = i;
                UiKit.Button(board.transform, GmSlotNames[i], new Vector2(0.5f, 1f),
                    new Vector2((i - 1.5f) * 195f, -150f), new Vector2(183f, 66f), Chip.White, 28,
                    () => ShowUnlockSlot(index));
            }
            UiKit.Button(board.transform, "本页全解锁", new Vector2(0.5f, 1f),
                new Vector2(0f, -230f), new Vector2(360f, 64f), Chip.Pink, 28, UnlockPage);

            var vpGo = new GameObject("Items", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(board.transform, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = new Vector2(0.5f, 1f);
            vp.anchorMax = new Vector2(0.5f, 1f);
            vp.pivot = new Vector2(0.5f, 1f);
            vp.sizeDelta = new Vector2(780f, 860f);
            vp.anchoredPosition = new Vector2(0f, -280f);
            var hit = vpGo.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.01f);
            hit.raycastTarget = true;

            gmRows = UiKit.Rect(vp, "Rows", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(780f, 0f));
            gmRows.pivot = new Vector2(0.5f, 1f);
            var scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = gmRows;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            UiKit.Button(board.transform, "关闭", new Vector2(0.5f, 0f),
                new Vector2(0f, 48f), new Vector2(280f, 72f), Chip.White, 32, CloseUnlock);
            ShowUnlockSlot(gmSlot);
        }

        void ShowUnlockSlot(int index)
        {
            if (!GmAccess.Grants || wiping) return;
            gmSlot = Mathf.Clamp(index, 0, GmSlots.Length - 1);
            RebuildUnlockRows();
        }

        void RebuildUnlockRows()
        {
            if (gmRows == null) return;
            for (int i = gmRows.childCount - 1; i >= 0; i--)
                UiKit.Discard(gmRows.GetChild(i));
            List<ItemDef> list = GmItems(app.Database,GmSlots[gmSlot]);
            const float rowH = 76f;
            for (int i = 0; i < list.Count; i++)
            {
                ItemDef item = list[i];
                float y = -12f - rowH * 0.5f - i * rowH;
                UiKit.Label(gmRows, "Name", item.displayName, new Vector2(0f, 1f),
                    new Vector2(220f, y), new Vector2(420f, 64f), 30, Palette.Ink, TextAnchor.MiddleLeft);
                if (app.Wardrobe.IsUnlocked(item))
                {
                    UiKit.Label(gmRows, "Owned", "已有", new Vector2(1f, 1f),
                        new Vector2(-110f, y), new Vector2(160f, 56f), 28, Palette.Caption);
                }
                else
                {
                    UiKit.Button(gmRows, "解锁", new Vector2(1f, 1f),
                        new Vector2(-110f, y), new Vector2(160f, 56f), Chip.Teal, 28, () => UnlockOne(item));
                }
            }
            gmRows.sizeDelta = new Vector2(780f, Mathf.Max(24f, 24f + list.Count * rowH));
            gmRows.anchoredPosition = Vector2.zero;
        }

        void UnlockOne(ItemDef item)
        {
            if (!GmAccess.Grants || wiping || !gmUnlock) return;
            if (item == null || !app.Wardrobe.Unlock(item)) return;
            PaintUnlockCount();
            RebuildUnlockRows();
            gmStatus.text = "已解锁「" + item.displayName + "」";
        }

        void UnlockPage()
        {
            if (!GmAccess.Grants || wiping || !gmUnlock) return;
            int added = app.Wardrobe.GrantUnlocked(GmItems(app.Database,GmSlots[gmSlot]));
            PaintUnlockCount();
            RebuildUnlockRows();
            gmStatus.text = added == 0 ? "本页都已解锁" : "解锁了 " + added + " 件";
        }

        void PaintUnlockCount()
        {
            var w = app.Wardrobe;
            if (hud != null)
            {
                if (hud.progressLabel != null) hud.progressLabel.text = $"{w.UnlockedCount} / {w.TotalCount}";
                hud.SetSideBadge("workshop", w.AnyCraftReady);
            }
            if (!allOutfits) return;
            bool complete = w.UnlockedCount == w.TotalCount;
            allOutfits.interactable = !complete;
            Ui3DKits.ApplySprite((Image)allOutfits.targetGraphic, complete ? "soft_bar_slate" : "soft_bar_blue",
                ((RectTransform)allOutfits.transform).rect.size);
            allOutfits.GetComponentInChildren<Text>().text = complete
                ? $"已拥有全部装扮  {w.UnlockedCount}/{w.TotalCount}" : "一键拥有全部装扮";
        }

        void CloseUnlock()
        {
            if (gmUnlock == null) return;
            UiKit.Discard(gmUnlock.transform);
            gmUnlock = null;
            gmRows = null;
        }

        void CloseGm()
        {
            CloseUnlock();
            if (gmLayer != null) gmLayer.SetActive(false);
            if (gmLayer == null) return;
            if (Application.isPlaying)
                Destroy(gmLayer);
            else
                DestroyImmediate(gmLayer);
            gmLayer = null;
            allOutfits = null;
            gmNumber = null;
        }

        internal RectTransform ButtonTarget => hud?.ButtonTarget;

        public void OpenQuests() => OnSide("quest", "每日任务");

        public void GoDaily(TaskCatalog.Goal goal)
        {
            switch (goal)
            {
                case TaskCatalog.Goal.Clear:
                case TaskCatalog.Goal.Tool: OnStart(); break;
                case TaskCatalog.Goal.Pack:
                case TaskCatalog.Goal.Dispatch: OnSide("event", "活动"); break;
                case TaskCatalog.Goal.Dress: app.Show(ScreenId.DressUp); break;
                case TaskCatalog.Goal.CheckIn: OnSide("checkin", "签到"); break;
            }
        }

        void OnSide(string id, string title)
        {
            RectTransform layer = root.parent as RectTransform ?? root;
            switch (id)
            {
                case "studio": app.Show(ScreenId.Studio); break;
                case "checkin":
                    PopupView.Open<CheckInPopup>("CheckInPopup", layer, app, OnShow);
                    break;
                case "rank":
                    if (DouyinBridge.IsDouyin)
                    {
                        if (!DouyinBridge.ShowRank()) Toast("当前客户端暂时无法打开排行榜");
                        break;
                    }
                    PopupView.Open<RankPopup>("RankPopup", layer, app, OnShow);
                    break;
                case "sidebar":
                    if (DouyinBridge.IsDouyin && DouyinBridge.SidebarSupported)
                        PopupView.Open<SidebarPopup>("Sidebar", layer, app, OnShow);
                    break;
                case "desktop":
                    if (DouyinBridge.IsDouyin)
                        PopupView.Open<DesktopPopup>("Desktop", layer, app, OnShow);
                    break;
                case "circle":
                    if (DouyinBridge.IsDouyin) break;
                    PopupView.Open<ClubPopup>("ClubPopup", layer, app, OnShow);
                    break;
                case "event":
                    if (app.PageCovered || packLimit != null) break;
                    if (!app.Wardrobe.HasPackInProgress && app.Wardrobe.PackPlaysLeft <= 0)
                        OpenPackLimit();
                    else
                        app.Show(ScreenId.Pack);
                    break;
                case "workshop":
                    if (app.Wardrobe.WorkshopOpen)
                        app.Show(ScreenId.Workshop);
                    else
                        Toast("通关第 " + CraftCatalog.WorkshopLevel + " 关后开放工坊");
                    break;
                case "quest":
                    PopupView.Open<QuestPopup>("QuestPopup", layer, app, OnShow);
                    break;
                default:
                    Toast(title + " 即将开放");
                    break;
            }
        }

        void Toast(string message)
        {
            if (hud == null) return;
            if (toastRoutine != null)
                StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(ToastRoutine(message));
        }

        IEnumerator ToastRoutine(string message)
        {
            hud.ShowToast(message);
            yield return new WaitForSeconds(1.4f);
            hud.ShowToast("");
            toastRoutine = null;
        }
    }
}
