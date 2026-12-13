using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 3D 休闲风试衣间装扮页：
    /// 1. 120 连衣裙 / 24 翅膀 4 列零白闪画廊 + 标志性【双排 3D 选发器】（12 尊雕塑头模 × 7 颗高光泽发色糖珠 = 84 款发型，支持 0ms 瞬时换色与试穿预览）；
    /// 2. 累计星星解锁 5 大舞台背景并与首页真 3D 精品屋实时同步；
    /// 3. 穿搭大片海报预览与转发分享（每日首次分享送随机道具 ×1 + 蕾丝 ×1）。
    /// </summary>
    public class DressUpPanel : Panel
    {
        static readonly int[] StageDisplayOrder = { 4, 0, 1, 3, 2 };

        DressUpHud hud;
        PaperDoll doll;
        ItemSlot activeSlot = ItemSlot.Dress;
        readonly List<ItemDef> shown = new List<ItemDef>();
        readonly List<WardrobeStyleCatalog.HairStyleGroup> shownHairGroups = new List<WardrobeStyleCatalog.HairStyleGroup>();

        ItemDef previewDress;
        ItemDef previewHair;
        ItemDef previewWings;
        ItemDef previewLocked;

        int activeHairGroup;
        int activeHairBead;

        Button resetPreviewButton;
        GameObject stageModal;
        Text stageSubLabel;
        GameObject showcaseModal;
        bool shareBusy;

        protected override void Build()
        {
            Transform frameBg = transform.Find("Backdrop");
            if (frameBg != null)
                frameBg.gameObject.SetActive(false);

            // 直接装配代码化 3D 试衣间 HUD，绕过旧 2D DressUpScreen 预制体
            hud = DressUpHud.Assemble((RectTransform)transform, app.Database);
            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 装扮页装配失败");
                return;
            }

            var rect = (RectTransform)hud.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.SetAsFirstSibling();

            if (hud.topBar != null)
                hud.topBar.SetParent(root, false);

            // 全 3D 精品屋：保持 2D 幕布隐藏，完整透出与首页共享的真 3D 精品屋平滑推镜！
            if (hud.backdrop != null)
                hud.backdrop.gameObject.SetActive(false);

            hud.EnsureTopExtras(app.Database);
            Sfx.BindClick(hud.stageButton, OpenStageModal);
            Sfx.BindClick(hud.showcaseButton, OpenShowcaseModal);

            doll = PaperDoll.CreateFill(hud.dollSlot, ScreenId.DressUp, true);
            hud.dollSlot.SetAsLastSibling();
            hud.Wire(OnBack, OnSaveOrJump, SwitchTo, OnPick);
            hud.WireHairDual(OnPickHairGroup, OnPickHairBead);
            EnsureResetButton();
        }

        void EnsureResetButton()
        {
            if (hud == null || hud.DrawerInner == null || resetPreviewButton != null) return;
            resetPreviewButton = Ui3DKits.MakeJellyButton(hud.DrawerInner, "ResetPreview",
                "lobby_lilac", "还原穿搭", new Vector2(0.5f, 0f),
                new Vector2(364f, 70f), new Vector2(228f, 92f), Ui3DKits.T3, Ui3DKits.CreamLight,
                outlineText: true, pressedScale: 0.92f, onClick: ResetPreview);
            Ui3DKits.AddSoftShadow(resetPreviewButton.targetGraphic, new Vector2(0f, -5f));
            resetPreviewButton.gameObject.SetActive(false);
        }

        public ItemDef PendingFitting { private get; set; }

        public override void OnShow()
        {
            if (hud == null) return;
            CloseModals();
            hud.ApplyResponsiveChrome();
            ArtPackLoader.PrewarmUiIcons();
            ResetToEquipped();
            RefreshTopChrome();
            var fitting = PendingFitting;
            PendingFitting = null;
            SwitchTo(fitting != null ? fitting.slot : activeSlot);
            if (fitting != null && Application.isPlaying) StartCoroutine(ShowFitting(fitting));
        }

        System.Collections.IEnumerator ShowFitting(ItemDef item)
        {
            while (app.PageCovered) yield return null;
            Sfx.Fitting(item.slot);
            if (doll != null) doll.Pop(item.slot);
        }

        public override void OnHide()
        {
            CloseModals();
        }

        void ResetToEquipped()
        {
            previewDress = app.Wardrobe.EquippedDress;
            previewHair = app.Wardrobe.EquippedHair;
            previewWings = app.Wardrobe.EquippedWings;
            previewLocked = null;
            SyncHairSelectionFromItem(previewHair);
        }

        void SyncHairSelectionFromItem(ItemDef hair)
        {
            var group = WardrobeStyleCatalog.FindHairGroupByItemId(hair != null ? hair.id : null, out int beadIdx);
            activeHairGroup = group != null ? group.index : 0;
            activeHairBead = Mathf.Clamp(beadIdx, 0, WardrobeStyleCatalog.HairBeads.Length - 1);
        }

        void RefreshTopChrome()
        {
            if (hud == null) return;
            if (hud.starLabel != null)
                hud.starLabel.text = app.Wardrobe.Stars.ToString();
            int bgIdx = app.Wardrobe.EquippedBg;
            string bgName = bgIdx >= 0 && bgIdx < GameDatabase.UiBgNames.Length
                ? GameDatabase.UiBgNames[bgIdx]
                : "秀台";
            if (hud.stageLabel != null)
                hud.stageLabel.text = "舞台·" + bgName;
            if (hud.backdrop != null)
                hud.backdrop.gameObject.SetActive(false);
            if (app != null && app.HeroStage != null)
                app.HeroStage.SetRoomSkin(bgIdx);
            hud.SetShowcaseBadge(app.Wardrobe.ShareReady);
            UpdateSaveButton();
        }

        void SwitchTo(ItemSlot slot)
        {
            activeSlot = slot;
            hud.ShowTab(slot);

            if (slot == ItemSlot.Hair)
            {
                hud.SetEmptyHint(false);
                hud.SetHairDualMode(true);
                SyncHairSelectionFromItem(previewHair ?? app.Wardrobe.EquippedHair);
                PaintHairDual();
                Redraw();
                return;
            }

            hud.SetHairDualMode(false);
            shown.Clear();
            foreach (ItemDef item in app.Database.ItemsInSlot(slot))
            {
                if (item == null || item.id == "mystery") continue;
                // 只展示已拥有的装扮，未拥有装扮全部隐藏保留神秘感
                if (app.Wardrobe.IsUnlocked(item))
                    shown.Add(item);
            }
            hud.LayoutCards(shown.Count);
            PaintCards();
            string emptyMsg = slot == ItemSlot.Wings
                ? "暂未收集到翅膀\n闯关获得图纸，去工坊制作解锁"
                : "暂未收集到裙子\n闯关获得图纸，去工坊制作解锁";
            hud.SetEmptyHint(shown.Count == 0, emptyMsg);
            Redraw();
        }

        ItemDef CurrentInSlot(ItemSlot slot)
        {
            if (slot == ItemSlot.Dress) return previewDress;
            if (slot == ItemSlot.Hair) return previewHair;
            return previewWings;
        }

        void PaintCards()
        {
            if (activeSlot == ItemSlot.Hair)
            {
                PaintHairDual();
                return;
            }
            ItemDef activeItem = CurrentInSlot(activeSlot);
            for (int i = 0; i < hud.SlotCount; i++)
            {
                ItemDef item = i < shown.Count ? shown[i] : null;
                if (item == null)
                {
                    hud.PaintCardItem(i, null, false, false, true);
                    continue;
                }
                bool unlocked = app.Wardrobe.IsUnlocked(item);
                bool isPicked = activeItem == item;
                hud.PaintCardItem(i, item, unlocked, isPicked, false);
            }
        }

        // ------------------------------------------------------------ 双排 3D 选发器（仅展示已拥有头模 × 7 糖果发色珠；未拥有发色置灰禁选）

        void PaintHairDual()
        {
            var groups = WardrobeStyleCatalog.HairGroups;
            var beads = WardrobeStyleCatalog.HairBeads;

            shownHairGroups.Clear();
            for (int g = 0; g < groups.Length; g++)
            {
                var group = groups[g];
                bool anyUnlocked = false;
                for (int b = 0; b < group.variantIds.Length; b++)
                {
                    ItemDef v = app.Database.Find(group.variantIds[b]);
                    if (v != null && app.Wardrobe.IsUnlocked(v))
                    {
                        anyUnlocked = true;
                        break;
                    }
                }
                if (anyUnlocked)
                    shownHairGroups.Add(group);
            }

            hud.LayoutHairGroups(shownHairGroups.Count);

            // 确保当前选中头模一定属于已拥有头模列表
            WardrobeStyleCatalog.HairStyleGroup currentGroup = null;
            for (int i = 0; i < shownHairGroups.Count; i++)
            {
                if (shownHairGroups[i].index == activeHairGroup)
                {
                    currentGroup = shownHairGroups[i];
                    break;
                }
            }
            if (currentGroup == null && shownHairGroups.Count > 0)
            {
                currentGroup = shownHairGroups[0];
                activeHairGroup = currentGroup.index;
            }

            for (int i = 0; i < shownHairGroups.Count; i++)
            {
                var group = shownHairGroups[i];
                // 首发 2 款头模走 Resources/Dress3D/Board25D 0ms 3D 棚拍头像；其余 10 款走 ArtCdn 零白闪 3D 头像
                Sprite fallback = !group.isArtCdn
                    ? Resources.Load<Sprite>("Dress3D/Board25D/head_" + group.headModelId + "_icon")
                    : null;
                hud.PaintHairGroup(i, fallback, group.headModelId, group.isArtCdn,
                    group.displayName, true, currentGroup != null && group.index == currentGroup.index);
            }

            for (int b = 0; b < beads.Length; b++)
            {
                ItemDef variant = currentGroup != null
                    ? WardrobeStyleCatalog.FindHairItem(app.Database, currentGroup.headModelId, b)
                    : null;
                bool unlocked = variant != null && app.Wardrobe.IsUnlocked(variant);
                hud.PaintHairBead(b, unlocked, unlocked && b == activeHairBead);
            }
        }

        void OnPickHairGroup(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= shownHairGroups.Count) return;
            var group = shownHairGroups[slotIndex];
            activeHairGroup = group.index;

            // 若当前发色在该头模未拥有，自动切换至该头模首个已拥有发色
            int chosenBead = activeHairBead;
            ItemDef candidate = WardrobeStyleCatalog.FindHairItem(app.Database, group.headModelId, chosenBead);
            if (candidate == null || !app.Wardrobe.IsUnlocked(candidate))
            {
                candidate = null;
                for (int b = 0; b < group.variantIds.Length; b++)
                {
                    ItemDef v = app.Database.Find(group.variantIds[b]);
                    if (v != null && app.Wardrobe.IsUnlocked(v))
                    {
                        chosenBead = b;
                        candidate = v;
                        break;
                    }
                }
            }
            if (candidate == null) return;
            activeHairBead = chosenBead;
            ApplyHairPick(candidate);
        }

        void OnPickHairBead(int beadIndex)
        {
            var groups = WardrobeStyleCatalog.HairGroups;
            if (beadIndex < 0 || beadIndex >= WardrobeStyleCatalog.HairBeads.Length) return;
            var group = groups[Mathf.Clamp(activeHairGroup, 0, groups.Length - 1)];
            ItemDef candidate = WardrobeStyleCatalog.FindHairItem(app.Database, group.headModelId, beadIndex);
            // 未拥有的发色置灰且彻底不可选中
            if (candidate == null || !app.Wardrobe.IsUnlocked(candidate)) return;
            activeHairBead = beadIndex;
            ApplyHairPick(candidate);
        }

        void ApplyHairPick(ItemDef item)
        {
            if (item == null || !app.Wardrobe.IsUnlocked(item)) return;
            Sfx.Fitting(item.slot);
            previewHair = item;
            app.Wardrobe.Equip(item);
            Analytics.DressUpEquip(item.id, item.slot.ToString());
            RecomputeLockedPreview();
            PaintHairDual();
            UpdateSaveButton();
            Redraw();
            if (doll != null)
                doll.Pop(item.slot);
        }

        // ------------------------------------------------------------ 裙子与翅膀点选

        void OnPick(int index)
        {
            if (index < 0 || index >= shown.Count) return;
            ItemDef item = shown[index];
            if (item == null || !app.Wardrobe.IsUnlocked(item)) return;

            Sfx.Fitting(item.slot);

            if (activeSlot == ItemSlot.Wings && previewWings == item)
            {
                previewWings = null;
                app.Wardrobe.Unequip(ItemSlot.Wings);
                RecomputeLockedPreview();
            }
            else
            {
                if (activeSlot == ItemSlot.Dress) previewDress = item;
                else if (activeSlot == ItemSlot.Hair) previewHair = item;
                else previewWings = item;

                app.Wardrobe.Equip(item);
                Analytics.DressUpEquip(item.id, item.slot.ToString());
                RecomputeLockedPreview();
            }

            PaintCards();
            UpdateSaveButton();
            Redraw();
            if (doll != null)
                doll.Pop(item.slot);
        }

        void RecomputeLockedPreview(ItemDef preferred = null)
        {
            if (preferred != null && !app.Wardrobe.IsUnlocked(preferred))
            {
                previewLocked = preferred;
                return;
            }
            if (previewDress != null && !app.Wardrobe.IsUnlocked(previewDress)) { previewLocked = previewDress; return; }
            if (previewHair != null && !app.Wardrobe.IsUnlocked(previewHair)) { previewLocked = previewHair; return; }
            if (previewWings != null && !app.Wardrobe.IsUnlocked(previewWings)) { previewLocked = previewWings; return; }
            previewLocked = null;
        }

        void ResetPreview()
        {
            Sfx.Play(SfxId.Tap);
            ResetToEquipped();
            PaintCards();
            UpdateSaveButton();
            Redraw();
            if (doll != null) doll.Pop();
        }

        void UpdateSaveButton()
        {
            if (hud == null) return;
            if (previewLocked == null)
            {
                hud.SetSaveJelly("保存搭配", "lobby_lime", 540f, 47, darkInk: false);
                if (resetPreviewButton != null)
                    resetPreviewButton.gameObject.SetActive(false);
                if (hud.saveButton != null)
                    ((RectTransform)hud.saveButton.transform).anchoredPosition = new Vector2(0f, 70f);
                return;
            }

            string desc = app.Wardrobe.DescribeSource(previewLocked, out _);
            hud.SetSaveJelly(desc, "lobby_blue", 650f, Ui3DKits.T3, darkInk: false);
            if (hud.saveButton != null)
                ((RectTransform)hud.saveButton.transform).anchoredPosition = new Vector2(-118f, 70f);
            if (resetPreviewButton != null)
            {
                resetPreviewButton.gameObject.SetActive(true);
                resetPreviewButton.transform.SetAsLastSibling();
            }
        }

        void OnBack()
        {
            app.Show(ScreenId.Home);
        }

        void OnSaveOrJump()
        {
            if (previewLocked == null)
            {
                app.Show(ScreenId.Home);
                return;
            }
            app.Wardrobe.DescribeSource(previewLocked, out WardrobeService.SourceJump jump);
            ItemSlot lockedSlot = previewLocked.slot;
            switch (jump)
            {
                case WardrobeService.SourceJump.Workshop:
                    if (app.Wardrobe.WorkshopOpen)
                    {
                        app.PendingPrintSlot = lockedSlot;
                        app.OpenPrintTab = true;
                        app.Show(ScreenId.Workshop);
                    }
                    else
                    {
                        GoPlayNext();
                    }
                    break;
                case WardrobeService.SourceJump.Quest:
                    app.Show(ScreenId.Home);
                    PopupView.Open<QuestPopup>("QuestPopup", app.PanelOf<HomePanel>(ScreenId.Home).transform as RectTransform, app, null);
                    break;
                case WardrobeService.SourceJump.CheckIn:
                    app.Show(ScreenId.Home);
                    PopupView.Open<CheckInPopup>("CheckInPopup", app.PanelOf<HomePanel>(ScreenId.Home).transform as RectTransform, app, null);
                    break;
                default:
                    GoPlayNext();
                    break;
            }
        }

        void GoPlayNext()
        {
            LevelDef next = app.NextLevel;
            if (next != null && app.StartLevel(next))
                return;
            app.OfferEnergyAd = next != null;
            app.Show(ScreenId.Home);
        }

        void Redraw()
        {
            if (doll != null)
                doll.Show(previewDress ?? app.Wardrobe.EquippedDress,
                    previewWings,
                    previewHair ?? app.Wardrobe.EquippedHair);
        }

        // ------------------------------------------------------------ 星光舞台切换弹窗（3D 休闲风）

        void OpenStageModal()
        {
            if (stageModal != null) return;
            CloseModals();

            var boardSize = new Vector2(900f, 1210f);
            RectTransform b = Ui3DKits.MakeModalShell(transform, "StageModal", "星光舞台",
                boardSize, Ui3DKits.Keys.BtnGold,
                out Button closeBtn, out _, out _, out _, out _);
            Sfx.BindClick(closeBtn, CloseModals);
            stageModal = b.parent.gameObject;
            stageModal.transform.SetAsLastSibling();

            // 累计星级副标题胶囊
            Image subPill = UiKit.Slice(b, "SubPill", Ui3DKits.FallbackPill, new Vector2(0.5f, 1f),
                new Vector2(0f, -112f), new Vector2(740f, 54f), new Color32(0xF8, 0xE6, 0xD8, 0xFF));
            subPill.raycastTarget = false;
            stageSubLabel = Ui3DKits.MakeText(subPill.transform, "Sub",
                "当前累计 ★ " + app.Wardrobe.Stars + " · 闯关集星免费解锁新舞台",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 1f), new Vector2(710f, 44f),
                Ui3DKits.T4, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            stageSubLabel.resizeTextForBestFit = true;
            stageSubLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            stageSubLabel.resizeTextMaxSize = Ui3DKits.T4;

            for (int n = 0; n < StageDisplayOrder.Length; n++)
            {
                int bgIndex = StageDisplayOrder[n];
                float x = n < 3 ? (n - 1) * 268f : (n == 3 ? -138f : 138f);
                float y = n < 3 ? -388f : -864f;
                BuildStageCard(b, bgIndex, new Vector2(x, y));
            }
        }

        void BuildStageCard(RectTransform parent, int bgIndex, Vector2 offset)
        {
            bool unlocked = app.Wardrobe.IsStageUnlocked(bgIndex);
            bool active = app.Wardrobe.EquippedBg == bgIndex;
            int goal = WardrobeService.StageStarGoal(bgIndex);
            string name = bgIndex >= 0 && bgIndex < GameDatabase.UiBgNames.Length ? GameDatabase.UiBgNames[bgIndex] : "舞台";
            Sprite preview = app.Database.uiBgs != null && bgIndex < app.Database.uiBgs.Count ? app.Database.uiBgs[bgIndex] : app.Database.uiBg;

            Image card = Ui3DKits.MakeCreamCard(parent, "Stage_" + bgIndex, new Vector2(0.5f, 1f),
                offset, new Vector2(248f, 446f), slotStyle: true);
            card.color = active ? new Color32(0xFF, 0xF4, 0xDC, 0xFF) : Color.white;
            card.raycastTarget = true;
            Ui3DKits.AddSoftShadow(card, new Vector2(0f, -5f));

            var thumbFrame = UiKit.Slice(card.transform, "ThumbFrame", UiKit.Rounded,
                new Vector2(0.5f, 1f), new Vector2(0f, -158f), new Vector2(204f, 272f),
                new Color32(0xFF, 0xF8, 0xF0, 0xFF));
            var mask = thumbFrame.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = true;

            Image thumb = UiKit.Icon(thumbFrame.rectTransform, "Thumb", preview, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(204f, 362f));
            thumb.preserveAspect = true;
            var fitter = thumb.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = preview != null && preview.rect.height > 0f
                ? preview.rect.width / preview.rect.height
                : 9f / 16f;
            thumb.color = unlocked ? Color.white : new Color(0.68f, 0.64f, 0.72f, 0.85f);

            if (!unlocked)
            {
                Sprite lockSp = Resources.Load<Sprite>("Dress3D/Board25D/prop_gold_lock") ?? app.Database.gameLock;
                if (lockSp != null)
                {
                    Image lockBadge = UiKit.Icon(thumbFrame.rectTransform, "Lock", lockSp,
                        new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(68f, 68f));
                    lockBadge.preserveAspect = true;
                    lockBadge.raycastTarget = false;
                }
            }

            Ui3DKits.MakeText(card.transform, "Name", name, new Vector2(0.5f, 0f),
                new Vector2(0f, 114f), new Vector2(212f, 40f), Ui3DKits.T4, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);

            string status = active ? "使用中" : unlocked ? "切换" : ("★ " + goal + " 解锁");
            string btnKey = active ? Ui3DKits.Keys.BtnRose : unlocked ? Ui3DKits.Keys.BtnMint : Ui3DKits.Keys.PanelCream;
            Color btnInk = (active || unlocked) ? Color.white : Ui3DKits.CocoaMuted;
            Button btn = Ui3DKits.MakeJellyButton(card.transform, "PickBtn", btnKey, status,
                new Vector2(0.5f, 0f), new Vector2(0f, 52f), new Vector2(204f, 62f),
                Ui3DKits.T4, btnInk, outlineText: active || unlocked, pressedScale: 0.92f,
                onClick: () => OnPickStage(bgIndex));
            Text btnTxt = btn.GetComponentInChildren<Text>();
            if (btnTxt != null)
            {
                btnTxt.resizeTextForBestFit = true;
                btnTxt.resizeTextMinSize = Ui3DKits.MinFontSize;
                btnTxt.resizeTextMaxSize = Ui3DKits.T4;
            }
        }

        void OnPickStage(int bgIndex)
        {
            if (!app.Wardrobe.IsStageUnlocked(bgIndex))
            {
                Sfx.Play(SfxId.Deny);
                int need = Mathf.Max(1, WardrobeService.StageStarGoal(bgIndex) - app.Wardrobe.Stars);
                if (stageSubLabel != null)
                    stageSubLabel.text = "再攒 " + need + " 颗 ★ 即可解锁「" + GameDatabase.UiBgNames[bgIndex] + "」";
                return;
            }
            Sfx.Play(SfxId.Equip);
            app.Wardrobe.EquipStage(bgIndex);
            app.SetBackground(bgIndex);
            Analytics.StageSelect(GameDatabase.UiBgNames[bgIndex], bgIndex);
            CloseModals();
            RefreshTopChrome();
        }

        // ------------------------------------------------------------ 穿搭大片分享弹窗（3D 休闲风）

        void OpenShowcaseModal()
        {
            if (showcaseModal != null) return;
            CloseModals();

            var boardSize = new Vector2(880f, 1260f);
            RectTransform f = Ui3DKits.MakeModalShell(transform, "ShowcaseModal", "穿搭大片",
                boardSize, Ui3DKits.Keys.BtnRose,
                out Button closeBtn, out _, out _, out _, out _);
            Sfx.BindClick(closeBtn, CloseModals);
            showcaseModal = f.parent.gameObject;
            showcaseModal.transform.SetAsLastSibling();

            // 暖瓷相纸外框 + 9:16 竖图裁切画幅
            Image photoCard = Ui3DKits.MakeCreamCard(f, "PhotoFrame", new Vector2(0.5f, 1f),
                new Vector2(0f, -500f), new Vector2(688f, 772f), slotStyle: true);
            Ui3DKits.AddSoftShadow(photoCard, new Vector2(0f, -6f));

            var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(RectMask2D));
            photoGo.transform.SetParent(photoCard.transform, false);
            var photo = (RectTransform)photoGo.transform;
            photo.anchorMin = photo.anchorMax = new Vector2(0.5f, 0.5f);
            photo.pivot = new Vector2(0.5f, 0.5f);
            photo.anchoredPosition = new Vector2(0f, 4f);
            photo.sizeDelta = new Vector2(632f, 718f);

            Sprite activeBgSprite = app.Database.ActiveBg != null ? app.Database.ActiveBg : app.Database.dressupBg;
            Image bgImg = UiKit.Icon(photo, "Bg", activeBgSprite, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(632f, 1124f));
            bgImg.preserveAspect = true;
            var bgFitter = bgImg.gameObject.AddComponent<AspectRatioFitter>();
            bgFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            bgFitter.aspectRatio = activeBgSprite != null && activeBgSprite.rect.height > 0f
                ? activeBgSprite.rect.width / activeBgSprite.rect.height
                : 9f / 16f;

            PaperDoll shotDoll = PaperDoll.Create(photo, new Vector2(0.5f, 0f), new Vector2(0f, 336f),
                new Vector2(476f, 595f), ScreenId.DressUp, false);
            shotDoll.Show(app.Wardrobe.EquippedDress, app.Wardrobe.EquippedWings, app.Wardrobe.EquippedHair);

            int bgIdx = app.Wardrobe.EquippedBg;
            string bgName = bgIdx >= 0 && bgIdx < GameDatabase.UiBgNames.Length ? GameDatabase.UiBgNames[bgIdx] : "秀台";
            Image tagPill = Ui3DKits.MakeCreamCard(photo, "Tag", new Vector2(0.5f, 1f),
                new Vector2(0f, -44f), new Vector2(456f, 62f), slotStyle: false);
            Ui3DKits.MakeText(tagPill.transform, "Text",
                "一裙又一裙 · " + bgName + "大片", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(424f, 48f), Ui3DKits.T4, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);

            ItemDef wornDress = app.Wardrobe.EquippedDress;
            string dressTitle = wornDress != null ? wornDress.displayName : "甜心穿搭";
            Text cap = Ui3DKits.MakeText(f, "Caption",
                "「" + dressTitle + "」 · 已收集 " + app.Wardrobe.UnlockedCount + " 件美衣",
                new Vector2(0.5f, 0f), new Vector2(0f, 224f), new Vector2(760f, 50f),
                Ui3DKits.T3, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            cap.resizeTextForBestFit = true;
            cap.resizeTextMinSize = Ui3DKits.T4;
            cap.resizeTextMaxSize = Ui3DKits.T3;

            bool bonusReady = app.Wardrobe.ShareReady;
            string shareText = bonusReady ? "转发秀穿搭（送随机×1+蕾丝×1）" : "转发给好友炫耀";
            Button shareBtn = Ui3DKits.MakeJellyButton(f, "ShareBtn", Ui3DKits.Keys.BtnMint, shareText,
                new Vector2(0.5f, 0f), new Vector2(0f, 118f), new Vector2(648f, 102f),
                Ui3DKits.T3, Color.white, outlineText: true, pressedScale: 0.93f, onClick: OnShareShowcase);
            Ui3DKits.AddSoftShadow(shareBtn.targetGraphic, new Vector2(0f, -6f));
            shareBtn.gameObject.AddComponent<Ui3DBreathe>();
            Text shTxt = shareBtn.GetComponentInChildren<Text>();
            if (shTxt != null)
            {
                shTxt.resizeTextForBestFit = true;
                shTxt.resizeTextMinSize = Ui3DKits.MinFontSize;
                shTxt.resizeTextMaxSize = Ui3DKits.T3;
            }
        }

        void OnShareShowcase()
        {
            if (shareBusy) return;
            shareBusy = true;
            ItemDef wornDress = app.Wardrobe.EquippedDress;
            string title = wornDress != null
                ? "我在《一裙又一裙》换上了「" + wornDress.displayName + "」，快来帮我搭一套！"
                : "就差这一件裙子，你来收尾！";
            ShareCard card = ShareCards.Pick();
            WxBridge.Share(title, card.image, () =>
            {
                shareBusy = false;
                if (this == null || app == null || app.Wardrobe == null) return;
                bool granted = app.Wardrobe.ClaimShowcaseShare();
                CloseModals();
                RefreshTopChrome();
                if (granted)
                {
                    Sprite shuffleIcon = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoShuffle, false) ?? app.Database.btnGameShuffle;
                    Sprite laceIcon = CraftView.MatIcon(app.Database, (int)CraftMat.Lace);
                    RewardFly.Play(this, new[]
                    {
                        new RewardFly.Bit { sprite = shuffleIcon, count = 1, world = transform.position, nudge = -64f },
                        new RewardFly.Bit { sprite = laceIcon, count = 1, world = transform.position, nudge = 64f },
                    }, app.Database);
                }
            }, "dressup_showcase");
        }

        void CloseModals()
        {
            if (stageModal != null)
            {
                UiKit.Discard(stageModal.transform);
                stageModal = null;
                stageSubLabel = null;
            }
            if (showcaseModal != null)
            {
                // 销毁大片弹窗前先将全局唯一人偶剥离并归位到试衣间舞台！
                if (HeroStageSingleton.Instance != null)
                    HeroStageSingleton.Instance.DetachIfOwner(showcaseModal.transform);
                UiKit.Discard(showcaseModal.transform);
                showcaseModal = null;
                if (gameObject.activeInHierarchy && doll != null)
                    Redraw();
            }
            shareBusy = false;
        }
    }
}
