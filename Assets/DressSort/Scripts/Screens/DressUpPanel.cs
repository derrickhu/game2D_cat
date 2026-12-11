using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 试衣间装扮页：
    /// 1. 全图鉴展示（已拥有置顶 + 未解锁剪影锁态支持点击上身试穿预览与一键跳转获取途径）；
    /// 2. 累计星星解锁 5 大舞台背景（秀台 / 更衣室 / 精品店 / 花园 / 云台）并与首页同步；
    /// 3. 穿搭大片海报预览与转发分享（每日首次分享送随机道具 ×1 + 蕾丝 ×1）。
    /// </summary>
    public class DressUpPanel : Panel
    {
        static readonly int[] StageDisplayOrder = { 4, 0, 1, 3, 2 };
        static readonly Color Cocoa = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        static readonly Color SubInk = new Color32(0x8A, 0x4A, 0x5E, 0xFF);

        DressUpHud hud;
        PaperDoll doll;
        ItemSlot activeSlot = ItemSlot.Dress;
        readonly List<ItemDef> shown = new List<ItemDef>();

        ItemDef previewDress;
        ItemDef previewHair;
        ItemDef previewWings;
        ItemDef previewLocked;

        Button resetPreviewButton;
        GameObject stageModal;
        GameObject showcaseModal;
        bool shareBusy;

        protected override void Build()
        {
            Transform frameBg = transform.Find("Backdrop");
            if (frameBg != null)
                frameBg.gameObject.SetActive(false);

            GameObject prefab = Resources.Load<GameObject>("Prefabs/DressUpScreen");
            hud = prefab != null
                ? Instantiate(prefab, transform).GetComponent<DressUpHud>()
                : DressUpHud.Assemble((RectTransform)transform, app.Database);
            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 装扮预制没有 DressUpHud，先跑「重建装扮预制」");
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

            // Phase 0 全 3D 精品屋：隐藏旧 2D 幕布，透出与首页共享的真 3D 精品屋平滑推镜！
            if (hud.backdrop != null)
                hud.backdrop.gameObject.SetActive(false);

            hud.EnsureTopExtras(app.Database);
            Sfx.BindClick(hud.stageButton, OpenStageModal);
            Sfx.BindClick(hud.showcaseButton, OpenShowcaseModal);

            doll = PaperDoll.CreateFill(hud.dollSlot, ScreenId.DressUp, true);
            hud.dollSlot.SetAsLastSibling();
            hud.Wire(OnBack, OnSaveOrJump, SwitchTo, OnPick);
            EnsureResetButton();
        }

        void EnsureResetButton()
        {
            if (hud == null || hud.panel == null || resetPreviewButton != null) return;
            Sprite cream = app.Database != null && app.Database.dressupBtnCream != null
                ? app.Database.dressupBtnCream
                : UiKit.Rounded;
            resetPreviewButton = UiKit.Button(hud.panel.transform, "还原穿搭", new Vector2(0.5f, 0f),
                new Vector2(360f, 102f - 430f), new Vector2(204f, 88f), cream, Cocoa, 28, ResetPreview);
            RectTransform rt = resetPreviewButton.transform as RectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(370f, 102f);
            UiKit.FitPill(resetPreviewButton.targetGraphic as Image, cream, 88f);
            resetPreviewButton.gameObject.SetActive(false);
        }

        public override void OnShow()
        {
            if (hud == null) return;
            CloseModals();
            ResetToEquipped();
            RefreshTopChrome();
            SwitchTo(activeSlot);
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

            shown.Clear();
            var lockedList = new List<ItemDef>();
            foreach (ItemDef item in app.Database.ItemsInSlot(slot))
            {
                if (item == null || item.id == "mystery") continue;
                if (app.Wardrobe.IsUnlocked(item))
                    shown.Add(item);
                else
                    lockedList.Add(item);
            }
            shown.AddRange(lockedList);
            hud.LayoutCards(shown.Count);
            PaintCards();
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
            ItemDef activeItem = CurrentInSlot(activeSlot);
            for (int i = 0; i < hud.SlotCount; i++)
            {
                ItemDef item = i < shown.Count ? shown[i] : null;
                if (item == null)
                {
                    hud.PaintCard(i, null, false, false, true);
                    continue;
                }
                bool unlocked = app.Wardrobe.IsUnlocked(item);
                bool isPicked = activeItem == item;
                Sprite icon = slotIcon(item);
                hud.PaintCard(i, icon, unlocked, isPicked, false);
            }
        }

        static Sprite slotIcon(ItemDef item)
        {
            if (item == null) return null;
            return item.ResolveIcon() != null ? item.ResolveIcon() : item.worn;
        }

        void OnPick(int index)
        {
            if (index < 0 || index >= shown.Count) return;
            ItemDef item = shown[index];
            if (item == null) return;

            bool unlocked = app.Wardrobe.IsUnlocked(item);
            Sfx.Play(unlocked ? SfxId.Equip : SfxId.Tap);

            if (activeSlot == ItemSlot.Wings && previewWings == item)
            {
                previewWings = null;
                if (unlocked) app.Wardrobe.Unequip(ItemSlot.Wings);
                RecomputeLockedPreview();
            }
            else
            {
                if (activeSlot == ItemSlot.Dress) previewDress = item;
                else if (activeSlot == ItemSlot.Hair) previewHair = item;
                else previewWings = item;

                if (unlocked)
                {
                    app.Wardrobe.Equip(item);
                    Analytics.DressUpEquip(item.id, item.slot.ToString());
                }
                RecomputeLockedPreview(unlocked ? null : item);
            }

            PaintCards();
            UpdateSaveButton();
            Redraw();
            if (doll != null)
                doll.Pop();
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
                hud.SetSaveCaption("保存搭配", app.Database.dressupSave, 440f, 42, false);
                if (resetPreviewButton != null)
                    resetPreviewButton.gameObject.SetActive(false);
                if (hud.saveButton != null)
                    ((RectTransform)hud.saveButton.transform).anchoredPosition = new Vector2(0f, 102f - 430f);
                return;
            }

            string desc = app.Wardrobe.DescribeSource(previewLocked, out _);
            Sprite pill = app.Database.craftBtnMint != null ? app.Database.craftBtnMint : app.Database.dressupSave;
            hud.SetSaveCaption(desc, pill, 640f, 30, app.Database.craftBtnMint != null);
            if (hud.saveButton != null)
                ((RectTransform)hud.saveButton.transform).anchoredPosition = new Vector2(-104f, 102f - 430f);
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

        // ------------------------------------------------------------ 星光舞台切换弹窗

        void FitModalBoard(RectTransform board, Vector2 boardSize, float topOverflow = 96f)
        {
            float availW = Mathf.Max(640f, ScreenFit.CanvasW - 36f);
            float availH = Mathf.Max(900f, ScreenFit.CanvasH - ScreenFit.TopPad - ScreenFit.BottomPad - 24f);
            float totalW = boardSize.x + 28f;
            float totalH = boardSize.y + topOverflow + 24f;
            float scale = Mathf.Min(1f, availW / totalW, availH / totalH);
            board.localScale = new Vector3(scale, scale, 1f);
            board.anchoredPosition = new Vector2(0f, -topOverflow * 0.45f * scale);
        }

        void OpenStageModal()
        {
            if (stageModal != null) return;
            CloseModals();
            var go = new GameObject("StageModal", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var modalRect = (RectTransform)go.transform;
            modalRect.anchorMin = Vector2.zero;
            modalRect.anchorMax = Vector2.one;
            modalRect.offsetMin = Vector2.zero;
            modalRect.offsetMax = Vector2.zero;
            modalRect.SetAsLastSibling();
            var dim = go.GetComponent<Image>();
            dim.color = new Color(0.16f, 0.08f, 0.14f, 0.62f);
            dim.raycastTarget = true;
            stageModal = go;

            var boardSize = new Vector2(880f, 1200f);
            Sprite boardSprite = app.Database.socialBoardStage != null ? app.Database.socialBoardStage
                : (app.Database.socialBoardStar != null ? app.Database.socialBoardStar : app.Database.dressupCard);
            Image board = UiKit.Slice(go.transform, "Board", boardSprite,
                new Vector2(0.5f, 0.5f), Vector2.zero, boardSize, Color.white);
            board.raycastTarget = true;
            RectTransform b = board.rectTransform;
            FitModalBoard(b, boardSize, 92f);

            float top = boardSize.y * 0.5f;
            Sprite ribbonSprite = app.Database.socialRibbonPink != null ? app.Database.socialRibbonPink : app.Database.rewardRibbon;
            Image ribbon = UiKit.Icon(b, "TitleRibbon", ribbonSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, top + 6f), new Vector2(640f, 158f));
            ribbon.preserveAspect = true;
            Text title = UiKit.Label(ribbon.transform, "Title", "星光舞台", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 14f), new Vector2(480f, 84f), 50, Color.white);
            var titleShadow = title.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0.28f, 0.10f, 0.22f, 0.65f);
            titleShadow.effectDistance = new Vector2(0f, -4f);

            AttachModalClose(b, boardSize, top);

            UiKit.Label(b, "Sub", "当前累计 ★ " + app.Wardrobe.Stars + " · 闯关集星免费解锁新舞台",
                new Vector2(0.5f, 1f), new Vector2(0f, -138f), new Vector2(720f, 44f), 27, SubInk);

            // 上排 3 张 + 下排 2 张竖版舞台画廊卡（与 9:16 竖图比例一致，不裁剪不变形）
            for (int n = 0; n < StageDisplayOrder.Length; n++)
            {
                int bgIndex = StageDisplayOrder[n];
                float x;
                float y;
                if (n < 3)
                {
                    x = (n - 1) * 262f;
                    y = -396f;
                }
                else
                {
                    x = (n == 3 ? -136f : 136f);
                    y = -850f;
                }
                BuildStageCard(b, bgIndex, new Vector2(x, y));
            }
        }

        void AttachModalClose(RectTransform board, Vector2 boardSize, float top)
        {
            if (app.Database.socialClose != null)
            {
                Image x = UiKit.Icon(board, "Close", app.Database.socialClose, new Vector2(0.5f, 0.5f),
                    new Vector2(boardSize.x * 0.5f - 36f, top - 34f), new Vector2(96f, 102f));
                x.raycastTarget = true;
                var closeBtn = x.gameObject.AddComponent<Button>();
                closeBtn.targetGraphic = x;
                closeBtn.onClick.AddListener(() => Sfx.Play(SfxId.Tap));
                closeBtn.onClick.AddListener(CloseModals);
                PressScale.Attach(closeBtn, 0.90f);
                return;
            }
            Button fallback = UiKit.Button(board, "关闭", new Vector2(0.5f, 0f),
                new Vector2(0f, 68f), new Vector2(280f, 88f), app.Database.dressupBtnCream, Cocoa, 32, CloseModals);
            UiKit.FitPill(fallback.targetGraphic as Image, app.Database.dressupBtnCream, 88f);
        }

        void BuildStageCard(RectTransform parent, int bgIndex, Vector2 offset)
        {
            bool unlocked = app.Wardrobe.IsStageUnlocked(bgIndex);
            bool active = app.Wardrobe.EquippedBg == bgIndex;
            int goal = WardrobeService.StageStarGoal(bgIndex);
            string name = bgIndex >= 0 && bgIndex < GameDatabase.UiBgNames.Length ? GameDatabase.UiBgNames[bgIndex] : "舞台";
            Sprite preview = app.Database.uiBgs != null && bgIndex < app.Database.uiBgs.Count ? app.Database.uiBgs[bgIndex] : app.Database.uiBg;

            Sprite frameSprite = unlocked ? app.Database.dressupCard : app.Database.dressupCardLock;
            Image card = UiKit.Slice(parent, "Stage_" + bgIndex, frameSprite,
                new Vector2(0.5f, 1f), offset, new Vector2(244f, 434f),
                active ? new Color32(0xFF, 0xEC, 0xF2, 0xFF) : Color.white);
            card.raycastTarget = true;

            // 竖版圆角预览窗（按原图 9:16 比例等比铺满，绝不压扁变形）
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
            thumb.color = unlocked ? Color.white : new Color(0.66f, 0.63f, 0.72f, 0.85f);

            if (!unlocked && app.Database.gameLock != null)
            {
                Image lockBadge = UiKit.Icon(thumbFrame.rectTransform, "Lock", app.Database.gameLock,
                    new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(68f, 68f));
                lockBadge.preserveAspect = true;
            }

            UiKit.Label(card.transform, "Name", name, new Vector2(0.5f, 0f),
                new Vector2(0f, 108f), new Vector2(204f, 40f), 27, Cocoa, TextAnchor.MiddleCenter);

            string status = active ? "使用中" : unlocked ? "切换" : ("★ " + goal + " 解锁");
            Sprite pill = active ? app.Database.dressupBtnPeach
                : unlocked ? app.Database.craftBtnMint
                : app.Database.dressupBtnCream;
            Button btn = UiKit.Button(card.transform, status, new Vector2(0.5f, 0f),
                new Vector2(0f, 52f), new Vector2(188f, 56f), pill,
                Cocoa, 24, () => OnPickStage(bgIndex));
            UiKit.FitPill(btn.targetGraphic as Image, pill, 56f);
        }

        void OnPickStage(int bgIndex)
        {
            if (!app.Wardrobe.IsStageUnlocked(bgIndex))
            {
                Sfx.Play(SfxId.Deny);
                int need = Mathf.Max(1, WardrobeService.StageStarGoal(bgIndex) - app.Wardrobe.Stars);
                if (stageModal != null)
                {
                    Text sub = stageModal.transform.Find("Board/Sub")?.GetComponent<Text>();
                    if (sub != null) sub.text = "再攒 " + need + " 颗 ★ 即可解锁「" + GameDatabase.UiBgNames[bgIndex] + "」！";
                }
                return;
            }
            Sfx.Play(SfxId.Equip);
            app.Wardrobe.EquipStage(bgIndex);
            app.SetBackground(bgIndex);
            Analytics.StageSelect(GameDatabase.UiBgNames[bgIndex], bgIndex);
            CloseModals();
            RefreshTopChrome();
        }

        // ------------------------------------------------------------ 穿搭大片分享弹窗

        void OpenShowcaseModal()
        {
            if (showcaseModal != null) return;
            CloseModals();
            var go = new GameObject("ShowcaseModal", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var modalRect = (RectTransform)go.transform;
            modalRect.anchorMin = Vector2.zero;
            modalRect.anchorMax = Vector2.one;
            modalRect.offsetMin = Vector2.zero;
            modalRect.offsetMax = Vector2.zero;
            modalRect.SetAsLastSibling();
            var dim = go.GetComponent<Image>();
            dim.color = new Color(0.14f, 0.07f, 0.12f, 0.68f);
            dim.raycastTarget = true;
            showcaseModal = go;

            var boardSize = new Vector2(880f, 1280f);
            Sprite boardSprite = app.Database.socialBoardBlue != null ? app.Database.socialBoardBlue : app.Database.dressupCard;
            Image frame = UiKit.Slice(go.transform, "Board", boardSprite, new Vector2(0.5f, 0.5f),
                Vector2.zero, boardSize, Color.white);
            frame.raycastTarget = true;
            RectTransform f = frame.rectTransform;
            FitModalBoard(f, boardSize, 92f);

            float top = boardSize.y * 0.5f;
            Sprite ribbonSprite = app.Database.socialRibbonRose != null ? app.Database.socialRibbonRose : app.Database.rewardRibbon;
            Image ribbon = UiKit.Icon(f, "TitleRibbon", ribbonSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, top + 6f), new Vector2(640f, 158f));
            ribbon.preserveAspect = true;
            Text rTitle = UiKit.Label(ribbon.transform, "Title", "穿搭大片", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 14f), new Vector2(480f, 84f), 50, Color.white);
            var rShadow = rTitle.gameObject.AddComponent<Shadow>();
            rShadow.effectColor = new Color(0.28f, 0.08f, 0.16f, 0.70f);
            rShadow.effectDistance = new Vector2(0f, -4f);

            AttachModalClose(f, boardSize, top);

            // 相纸外框（使用衣柜手绘奶油描边卡框）+ 画幅裁切区（保持 9:16 竖图比例不变形）
            Image photoCard = UiKit.Slice(f, "PhotoFrame", app.Database.dressupCard, new Vector2(0.5f, 1f),
                new Vector2(0f, -518f), new Vector2(680f, 780f), Color.white);
            var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(RectMask2D));
            photoGo.transform.SetParent(photoCard.transform, false);
            var photo = (RectTransform)photoGo.transform;
            photo.anchorMin = photo.anchorMax = new Vector2(0.5f, 0.5f);
            photo.pivot = new Vector2(0.5f, 0.5f);
            photo.anchoredPosition = new Vector2(0f, 4f);
            photo.sizeDelta = new Vector2(632f, 730f);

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

            Sprite tagSprite = app.Database.rewardPlate != null ? app.Database.rewardPlate : app.Database.dressupBtnCream;
            Image badge = UiKit.Slice(photo, "Tag", tagSprite, new Vector2(0.5f, 1f),
                new Vector2(0f, -44f), new Vector2(440f, 62f), Color.white);
            UiKit.FitPill(badge, tagSprite, 62f);
            int bgIdx = app.Wardrobe.EquippedBg;
            string bgName = bgIdx >= 0 && bgIdx < GameDatabase.UiBgNames.Length ? GameDatabase.UiBgNames[bgIdx] : "秀台";
            UiKit.Label(badge.transform, "Text",
                "一裙又一裙 · " + bgName + "大片", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 3f), new Vector2(410f, 50f), 26, Cocoa);

            ItemDef wornDress = app.Wardrobe.EquippedDress;
            string dressTitle = wornDress != null ? wornDress.displayName : "甜心穿搭";
            UiKit.Label(f, "Caption",
                "「" + dressTitle + "」 · 已收集 " + app.Wardrobe.UnlockedCount + " 件美衣",
                new Vector2(0.5f, 0f), new Vector2(0f, 232f), new Vector2(690f, 48f), 29, Cocoa);

            bool bonusReady = app.Wardrobe.ShareReady;
            string shareText = bonusReady ? "转发秀穿搭（送随机×1+蕾丝×1）" : "转发给好友炫耀";
            Sprite shareFace = app.Database.craftBtnMint != null ? app.Database.craftBtnMint : app.Database.dressupSave;
            Color shareInk = app.Database.craftBtnMint != null ? Cocoa : Color.white;
            Button shareBtn = UiKit.Button(f, shareText, new Vector2(0.5f, 0f),
                new Vector2(0f, 130f), new Vector2(616f, 102f), shareFace, shareInk, 29, OnShareShowcase);
            UiKit.FitPill(shareBtn.targetGraphic as Image, shareFace, 102f);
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
                    Sprite shuffleIcon = app.Database.btnGameShuffle;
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
