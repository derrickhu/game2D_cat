using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 3D 休闲风试衣间装扮页：
    /// 120 条裙子、36 件背饰与 12 组发型，每组 7 种发色。
    /// </summary>
    public class DressUpPanel : Panel
    {

        DressUpHud hud;
        PaperDoll doll;
        ItemSlot activeSlot = ItemSlot.Dress;
        readonly List<ItemDef> shown = new List<ItemDef>();

        ItemDef previewDress;
        ItemDef previewHair;
        ItemDef previewWings, previewShoes;
        ItemDef previewLocked;

        Button resetPreviewButton;
        RectTransform headwear;
        Text ribbonStatus, wearLabel;
        bool previewRibbon;

        protected override void Build()
        {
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

            doll = PaperDoll.CreateFill(hud.dollSlot, ScreenId.DressUp, true);
            // 透明的人物旋转区域会延伸到衣柜上沿，分类和卡片应优先接收触控。
            hud.dollSlot.SetAsFirstSibling();
            hud.Wire(OnBack, OnSaveOrJump, SwitchTo, OnPick);
            EnsureResetButton();
        }

        void EnsureResetButton()
        {
            if (hud == null || hud.DrawerInner == null || resetPreviewButton != null) return;
            resetPreviewButton = Ui3DKits.MakeJellyButton(hud.DrawerInner, "ResetPreview",
                "lobby_lilac", "还原穿搭", new Vector2(0.5f, 0f),
                new Vector2(364f, 70f), new Vector2(228f, 92f), Ui3DKits.T3, Ui3DKits.CreamLight,
                outlineText: true, pressedScale: 0.92f);
            Sfx.BindSilent(resetPreviewButton, ResetPreview);
            Ui3DKits.AddSoftShadow(resetPreviewButton.targetGraphic, new Vector2(0f, -5f));
            resetPreviewButton.gameObject.SetActive(false);
        }

        public ItemDef PendingFitting { private get; set; }

        public override void OnShow()
        {
            if (hud == null) return;
            hud.ApplyResponsiveChrome();
            ResetToEquipped();
            UpdateSaveButton();
            var fitting = PendingFitting;
            PendingFitting = null;
            var step = app.Wardrobe.FirstOutfit;
            bool guided = step == FirstOutfitStep.Wear || step == FirstOutfitStep.Save;
            SwitchTo(guided ? ItemSlot.Dress : fitting != null ? fitting.slot : activeSlot);
            RefreshGuide();
            if (fitting != null && Application.isPlaying) StartCoroutine(ShowFitting(fitting));
        }

        public override void OnHide() => HideGuide();

        void RefreshGuide()
        {
            var step = app.Wardrobe.FirstOutfit;
            if (!app.GmPlay && activeSlot == ItemSlot.Dress && step == FirstOutfitStep.Wear)
            {
                var dress = app.Wardrobe.FirstDress;
                int index = shown.IndexOf(dress);
                if (index >= 0 && index < hud.cardButtons.Length)
                {
                    GuideAction((RectTransform)hud.cardButtons[index].transform, "试试新裙子",
                        "点一下" + dress.displayName + "，给女孩换上吧", hud.scroll);
                }
                else HideGuide();
            }
            else if (!app.GmPlay && step == FirstOutfitStep.Save)
                GuideAction((RectTransform)hud.saveButton.transform, "真合身！", "保存搭配，穿着新裙子回家吧", hud.scroll);
            else HideGuide();
            if (guide != null) guide.ShadePanel = hud.DrawerInner;
        }

        System.Collections.IEnumerator ShowFitting(ItemDef item)
        {
            while (app.PageCovered) yield return null;
            Sfx.Fitting(item.slot);
            if (doll != null) doll.Pop(item.slot);
        }

        void ResetToEquipped()
        {
            previewDress = app.Wardrobe.EquippedDress;
            previewHair = app.Wardrobe.EquippedHair;
            previewWings = app.Wardrobe.EquippedWings;
            previewShoes = app.Wardrobe.EquippedShoes;
            previewLocked = null;
            previewRibbon = app.Wardrobe.RibbonWorn;
        }

        void ShowHeadwear()
        {
            if (headwear == null)
            {
                var mid = new Vector2(.5f,.5f);
                headwear = UiKit.Rect(hud.DrawerInner,"Headwear",mid,Vector2.zero,new Vector2(938,548));
                var tile = Ui3DKits.MakeJellyButton(headwear,"TryClip","lobby_slot","",mid,
                    new Vector2(-256,52),new Vector2(356,334),32,Color.white,onClick:ToggleClip);
                UiKit.Icon(tile.transform,"Cherry",RibbonClip.Icon,mid,Vector2.zero,new Vector2(315,273));
                Ui3DKits.MakeText(headwear,"Name","樱桃缎带发卡",mid,new Vector2(175,165),new Vector2(456,68),53,Ui3DKits.Cocoa);
                ribbonStatus=Ui3DKits.MakeText(headwear,"Progress","",mid,new Vector2(175,79),new Vector2(566,67),36,Ui3DKits.CocoaSoft);
                var wear=Ui3DKits.MakeJellyButton(headwear,"Try","lobby_pink","试戴",mid,new Vector2(175,-30),
                    new Vector2(328,109),42,Color.white,onClick:ToggleClip);
                wearLabel=wear.GetComponentInChildren<Text>();
                Ui3DKits.MakeJellyButton(headwear,"Bonus","lobby_blue","挑战 · 蜜糖小蜂",mid,
                    new Vector2(0,-205),new Vector2(498,102),37,Color.white,onClick:()=>OpenRibbon(2));
            }
            headwear.gameObject.SetActive(true);
            var wardrobe = app.Wardrobe;
            ribbonStatus.text = wardrobe.OwnsRibbon ? "已收集" : "抽彩带解锁    " + wardrobe.RibbonPages + " / 2";
            wearLabel.text = previewRibbon ? "摘下" : wardrobe.OwnsRibbon ? "戴上" : "试戴";
            if (!wardrobe.OwnsRibbon)
                hud.SetSaveJelly(wardrobe.RibbonPages == 0 ? "开始抽彩带" : "继续抽彩带","lobby_lime",540,47);
        }

        void ToggleClip()
        {
            previewRibbon = !previewRibbon;
            if (app.Wardrobe.OwnsRibbon) app.Wardrobe.WearRibbon(previewRibbon);
            app.HeroStage?.SharedDollStage?.ShowRibbon(previewRibbon);
            Sfx.Play(previewRibbon ? SfxId.Pin : SfxId.TakeOff);
            ShowHeadwear();
        }

        void OpenRibbon(int page)
        {
            app.HeroStage?.SharedDollStage?.ShowRibbon(app.Wardrobe.RibbonWorn);
            app.PanelOf<RibbonPanel>(ScreenId.Ribbon).OpenChart(page);
        }

        void SwitchTo(ItemSlot slot)
        {
            activeSlot = slot;
            hud.ShowTab(slot);

            bool clips = slot == ItemSlot.Headwear;
            hud.scroll.gameObject.SetActive(!clips);
            if (headwear != null) headwear.gameObject.SetActive(clips);
            shown.Clear();
            previewRibbon = app.Wardrobe.RibbonWorn;
            UpdateSaveButton();
            if (clips)
            {
                ShowHeadwear();
                Redraw();
                return;
            }
            if (slot == ItemSlot.Hair)
                shown.AddRange(app.Wardrobe.OwnedHairNewestFirst());
            else
                foreach (var item in app.Database.ItemsInSlot(slot))
                    if (item != null && item.id != "mystery" && app.Wardrobe.IsUnlocked(item))
                        shown.Add(item);

            if (slot == ItemSlot.Dress && app.Wardrobe.FirstOutfit == FirstOutfitStep.Wear
                && shown.IndexOf(app.Wardrobe.FirstDress) >= DressUpHud.Columns)
            {
                shown.Remove(app.Wardrobe.FirstDress);
                shown.Insert(0, app.Wardrobe.FirstDress);
            }
            if (slot == ItemSlot.Wings || slot == ItemSlot.Shoes)
                for (int i=0;i<StudioCatalog.Count;i++)
                {
                    var item=StudioCatalog.Find(i);
                    if(item.slot==slot && app.Wardrobe.IsUnlocked(item)) shown.Add(item);
                }
            hud.LayoutCards(shown.Count, slot == ItemSlot.Hair);
            PaintCards();
            string emptyMsg = slot == ItemSlot.Shoes ? "还没有新鞋子\n去扭蛋收集图纸碎片" : slot == ItemSlot.Hair ? "暂未收集到发型" : slot == ItemSlot.Wings
                ? "暂未收集到翅膀\n闯关获得图纸，去工坊制作解锁"
                : "暂未收集到裙子\n闯关获得图纸，去工坊制作解锁";
            hud.SetEmptyHint(shown.Count == 0, emptyMsg);
            Redraw();
        }

        ItemDef CurrentInSlot(ItemSlot slot)
        {
            if (slot == ItemSlot.Dress) return previewDress;
            if (slot == ItemSlot.Hair) return previewHair;
            return slot == ItemSlot.Shoes ? previewShoes : previewWings;
        }

        void PaintCards()
        {
            hud.ShowNewHair(app.Wardrobe.HasNewHair);
            var current = CurrentInSlot(activeSlot);
            for (int i = 0; i < hud.SlotCount; i++)
            {
                var item = i < shown.Count ? shown[i] : null;
                hud.PaintCardItem(i, item, true, current == item, item == null, app.Wardrobe.IsNewHair(item));
            }
        }

        void OnPick(int index)
        {
            if (index < 0 || index >= shown.Count) return;
            ItemDef item = shown[index];
            if (item == null || !app.Wardrobe.IsUnlocked(item)) return;

            bool takeOff = (activeSlot == ItemSlot.Wings || activeSlot == ItemSlot.Shoes)
                && CurrentInSlot(activeSlot) == item;
            var previous = previewHair;
            bool dye = item.slot == ItemSlot.Hair && previous != null && item != previous &&
                WardrobeStyleCatalog.FindHairGroupByItemId(item.id, out _) ==
                WardrobeStyleCatalog.FindHairGroupByItemId(previous.id, out _);
            Sfx.Fitting(item.slot, removing: takeOff, dye: dye);

            if (takeOff)
            {
                if(activeSlot == ItemSlot.Shoes) previewShoes = null;
                else previewWings = null;
                app.Wardrobe.Unequip(activeSlot);
                RecomputeLockedPreview();
            }
            else
            {
                if (activeSlot == ItemSlot.Dress) previewDress = item;
                else if (activeSlot == ItemSlot.Hair) previewHair = item;
                else if (activeSlot == ItemSlot.Shoes) previewShoes = item;
                else previewWings = item;

                app.Wardrobe.Equip(item);
                Analytics.DressUpEquip(item.id, item.slot.ToString());
                RecomputeLockedPreview();
            }

            if (activeSlot == ItemSlot.Hair)
            {
                // 换色过程中保持顺序和滚动位置，只更新这两张卡。
                if (previous != item && previous != null)
                    hud.PaintCardItem(shown.IndexOf(previous), previous, true, false, false);
                hud.PaintCardItem(index, item, true, true, false);
                hud.ShowNewHair(app.Wardrobe.HasNewHair);
            }
            else PaintCards();
            UpdateSaveButton();
            Redraw();
            if (guide != null) RefreshGuide();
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
            Sfx.Play(SfxId.Undo);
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
            if (activeSlot == ItemSlot.Headwear && !app.Wardrobe.OwnsRibbon)
            {
                OpenRibbon(app.Wardrobe.RibbonPages);
                return;
            }
            if (previewLocked == null)
            {
                app.Wardrobe.ReportOutfitSaved();
                Sfx.Play(SfxId.SaveLook);
                app.Show(ScreenId.Home);
                return;
            }
            Sfx.Play(SfxId.Tap);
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
                    previewHair ?? app.Wardrobe.EquippedHair, previewShoes);
            app.HeroStage?.SharedDollStage?.ShowRibbon(previewRibbon);
        }

    }
}
