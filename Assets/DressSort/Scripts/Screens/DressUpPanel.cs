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

            hud.EnsureTopExtras(app.Database);
            Sfx.BindClick(hud.stageButton, OpenStageModal);
            Sfx.BindClick(hud.showcaseButton, OpenShowcaseModal);

            doll = PaperDoll.CreateFill(hud.dollSlot);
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
            if (hud.backdrop != null && app.Database.ActiveBg != null)
                hud.backdrop.sprite = app.Database.ActiveBg;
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

            var boardSize = new Vector2(940f, 1380f);
            Sprite boardSprite = app.Database.socialBoardStar != null ? app.Database.socialBoardStar : app.Database.dressupCard;
            Image board = UiKit.Slice(go.transform, "Board", boardSprite,
                new Vector2(0.5f, 0.5f), new Vector2(0f, -34f), boardSize, Color.white);
            board.raycastTarget = true;
            RectTransform b = board.rectTransform;

            float top = boardSize.y * 0.5f;
            Sprite ribbonSprite = app.Database.socialRibbonPink != null ? app.Database.socialRibbonPink : app.Database.rewardRibbon;
            Image ribbon = UiKit.Icon(b, "TitleRibbon", ribbonSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, top + 10f), new Vector2(700f, 172f));
            ribbon.preserveAspect = true;
            Text title = UiKit.Label(ribbon.transform, "Title", "星光舞台", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 16f), new Vector2(520f, 90f), 54, Color.white);
            var titleShadow = title.gameObject.AddComponent<Shadow>();
            titleShadow.effectColor = new Color(0.28f, 0.10f, 0.22f, 0.65f);
            titleShadow.effectDistance = new Vector2(0f, -4f);

            AttachModalClose(b, boardSize, top);

            UiKit.Label(b, "Sub", "当前累计 ★ " + app.Wardrobe.Stars + " · 闯关集星免费解锁新舞台",
                new Vector2(0.5f, 1f), new Vector2(0f, -156f), new Vector2(740f, 44f), 28, SubInk);

            for (int n = 0; n < StageDisplayOrder.Length; n++)
            {
                int bgIndex = StageDisplayOrder[n];
                int col = n % 2;
                int row = n / 2;
                float x = n == 4 ? 0f : (col == 0 ? -194f : 194f);
                float y = -346f - row * 324f;
                BuildStageCard(b, bgIndex, new Vector2(x, y));
            }
        }

        void AttachModalClose(RectTransform board, Vector2 boardSize, float top)
        {
            if (app.Database.socialClose != null)
            {
                Image x = UiKit.Icon(board, "Close", app.Database.socialClose, new Vector2(0.5f, 0.5f),
                    new Vector2(boardSize.x * 0.5f - 40f, top - 36f), new Vector2(104f, 111f));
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
                new Vector2(0.5f, 1f), offset, new Vector2(364f, 298f),
                active ? new Color32(0xFF, 0xEE, 0xF2, 0xFF) : Color.white);
            card.raycastTarget = true;

            var thumbMaskGo = new GameObject("ThumbMask", typeof(RectTransform), typeof(RectMask2D));
            thumbMaskGo.transform.SetParent(card.transform, false);
            var thumbMask = (RectTransform)thumbMaskGo.transform;
            thumbMask.anchorMin = thumbMask.anchorMax = new Vector2(0.5f, 1f);
            thumbMask.pivot = new Vector2(0.5f, 0.5f);
            thumbMask.anchoredPosition = new Vector2(0f, -100f);
            thumbMask.sizeDelta = new Vector2(314f, 154f);

            Image thumb = UiKit.Icon(thumbMask, "Thumb", preview, new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(314f, 172f));
            thumb.preserveAspect = false;
            thumb.color = unlocked ? Color.white : new Color(0.68f, 0.65f, 0.72f, 0.82f);

            Text title = UiKit.Label(card.transform, "Name", name, new Vector2(0.5f, 0f),
                new Vector2(-78f, 58f), new Vector2(168f, 44f), 29, Cocoa, TextAnchor.MiddleLeft);

            string status = active ? "使用中" : unlocked ? "切换" : ("需 " + goal + " ★");
            Sprite pill = active ? app.Database.dressupBtnPeach
                : unlocked ? app.Database.craftBtnMint
                : app.Database.dressupBtnCream;
            Button btn = UiKit.Button(card.transform, status, new Vector2(0.5f, 0f),
                new Vector2(88f, 58f), new Vector2(146f, 60f), pill,
                Cocoa, 25, () => OnPickStage(bgIndex));
            UiKit.FitPill(btn.targetGraphic as Image, pill, 60f);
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

            var boardSize = new Vector2(920f, 1380f);
            Sprite boardSprite = app.Database.socialBoardBlue != null ? app.Database.socialBoardBlue : app.Database.dressupCard;
            Image frame = UiKit.Slice(go.transform, "Board", boardSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, -34f), boardSize, Color.white);
            frame.raycastTarget = true;
            RectTransform f = frame.rectTransform;

            float top = boardSize.y * 0.5f;
            Sprite ribbonSprite = app.Database.socialRibbonRose != null ? app.Database.socialRibbonRose : app.Database.rewardRibbon;
            Image ribbon = UiKit.Icon(f, "TitleRibbon", ribbonSprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, top + 10f), new Vector2(700f, 172f));
            ribbon.preserveAspect = true;
            Text rTitle = UiKit.Label(ribbon.transform, "Title", "穿搭大片", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 16f), new Vector2(520f, 90f), 54, Color.white);
            var rShadow = rTitle.gameObject.AddComponent<Shadow>();
            rShadow.effectColor = new Color(0.28f, 0.08f, 0.16f, 0.70f);
            rShadow.effectDistance = new Vector2(0f, -4f);

            AttachModalClose(f, boardSize, top);

            // 相纸外框（使用衣柜手绘奶油描边卡框）+ 画幅裁切区
            Image photoCard = UiKit.Slice(f, "PhotoFrame", app.Database.dressupCard, new Vector2(0.5f, 1f),
                new Vector2(0f, -568f), new Vector2(716f, 848f), Color.white);
            var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            photoGo.transform.SetParent(photoCard.transform, false);
            var photo = (RectTransform)photoGo.transform;
            photo.anchorMin = photo.anchorMax = new Vector2(0.5f, 0.5f);
            photo.pivot = new Vector2(0.5f, 0.5f);
            photo.anchoredPosition = new Vector2(0f, 4f);
            photo.sizeDelta = new Vector2(666f, 796f);
            var bgImg = photoGo.GetComponent<Image>();
            bgImg.sprite = app.Database.ActiveBg != null ? app.Database.ActiveBg : app.Database.dressupBg;
            bgImg.preserveAspect = false;

            PaperDoll shotDoll = PaperDoll.Create(photo, new Vector2(0.5f, 0f), new Vector2(0f, 360f), new Vector2(500f, 625f));
            shotDoll.Show(app.Wardrobe.EquippedDress, app.Wardrobe.EquippedWings, app.Wardrobe.EquippedHair);

            Sprite tagSprite = app.Database.rewardPlate != null ? app.Database.rewardPlate : app.Database.dressupBtnCream;
            Image badge = UiKit.Slice(photo, "Tag", tagSprite, new Vector2(0.5f, 1f),
                new Vector2(0f, -46f), new Vector2(460f, 66f), Color.white);
            UiKit.FitPill(badge, tagSprite, 66f);
            int bgIdx = app.Wardrobe.EquippedBg;
            string bgName = bgIdx >= 0 && bgIdx < GameDatabase.UiBgNames.Length ? GameDatabase.UiBgNames[bgIdx] : "秀台";
            UiKit.Label(badge.transform, "Text",
                "一裙又一裙 · " + bgName + "大片", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 3f), new Vector2(430f, 52f), 27, Cocoa);

            ItemDef wornDress = app.Wardrobe.EquippedDress;
            string dressTitle = wornDress != null ? wornDress.displayName : "甜心穿搭";
            UiKit.Label(f, "Caption",
                "「" + dressTitle + "」 · 已收集 " + app.Wardrobe.UnlockedCount + " 件美衣",
                new Vector2(0.5f, 0f), new Vector2(0f, 256f), new Vector2(720f, 50f), 30, Cocoa);

            bool bonusReady = app.Wardrobe.ShareReady;
            string shareText = bonusReady ? "转发秀穿搭（送随机×1+蕾丝×1）" : "转发给好友炫耀";
            Sprite shareFace = app.Database.craftBtnMint != null ? app.Database.craftBtnMint : app.Database.dressupSave;
            Color shareInk = app.Database.craftBtnMint != null ? Cocoa : Color.white;
            Button shareBtn = UiKit.Button(f, shareText, new Vector2(0.5f, 0f),
                new Vector2(0f, 148f), new Vector2(640f, 108f), shareFace, shareInk, 30, OnShareShowcase);
            UiKit.FitPill(shareBtn.targetGraphic as Image, shareFace, 108f);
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
                UiKit.Discard(showcaseModal.transform);
                showcaseModal = null;
            }
            shareBusy = false;
        }
    }
}
