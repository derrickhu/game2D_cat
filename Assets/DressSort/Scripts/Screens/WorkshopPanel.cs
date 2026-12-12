using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 工坊：按页签列出拿到的图纸，每张写着要哪些材料、现在有多少，够了就能做。
    /// 图纸卡随存档运行时生成。
    /// </summary>
    public class WorkshopPanel : Panel
    {
        static readonly ItemSlot[] Slots = { ItemSlot.Dress, ItemSlot.Hair, ItemSlot.Wings };

        WorkshopHud hud;
        int tab;
        CraftCelebrate celebrate;
        readonly List<RectTransform> cards = new List<RectTransform>();
        Coroutine toastRoutine;
        GameObject gmLayer;
        Text[] gmMatCounts;
        RectTransform gmPrints;

        protected override void Build()
        {
            hud = WorkshopHud.Assemble(root, app.Database);
            if (hud == null)
            {
                Debug.LogError("[一裙又一裙] 工坊页装配失败");
                return;
            }
            var rect = (RectTransform)hud.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            hud.ApplyTabs();
            Sfx.BindClick(hud.playButton, PlayNext);
            hud.Wire(() => app.Show(ScreenId.Home), OnTab);
            EnsureGmButton();
        }

        public void RefreshGm() => EnsureGmButton();

        void PlayNext()
        {
            LevelDef next = app.NextLevel;
            if (next == null || app.StartLevel(next)) return;
            app.OfferEnergyAd = true;
            app.Show(ScreenId.Home);
        }

        public override void OnShow()
        {
            var backdrop = transform.Find("Backdrop")?.GetComponent<Image>();
            if (backdrop != null)
            {
                backdrop.sprite = Ui3DKits.GetSprite("loom_room") ?? app.Database.craftBg;
                backdrop.color = Color.white;
            }
            RefreshGm();
            if (hud == null) return;
            tab = app.OpenPrintTab ? SlotIndex(app.PendingPrintSlot) : FirstTabWithPrints();
            app.OpenPrintTab = false;
            hud.ShowToast("");
            Refresh();
        }

        public override void OnHide()
        {
            DismissCelebrate();
            CloseGm();
            StopAllCoroutines();
            toastRoutine = null;
        }

        void OnTab(int index)
        {
            tab = index;
            Refresh();
            if (gmLayer != null)
                RebuildPrints();
        }

        int SlotIndex(ItemSlot slot)
        {
            for (int i = 0; i < Slots.Length; i++)
                if (Slots[i] == slot) return i;
            return 0;
        }

        /// <summary>有图纸的页签优先。都没有就停在裙子页。</summary>
        int FirstTabWithPrints()
        {
            for (int i = 0; i < Slots.Length; i++)
            {
                if (app.Wardrobe.Blueprints(Slots[i]).Count > 0) return i;
            }
            return 0;
        }

        void Refresh()
        {
            hud.SetTab(tab);
            hud.SetStock(app.Wardrobe);
            foreach (RectTransform card in cards)
                UiKit.Discard(card);
            cards.Clear();

            List<ItemDef> list = app.Wardrobe.Blueprints(Slots[tab]);
            int craftable = 0;
            int totalPrints = 0;
            for (int s = 0; s < Slots.Length; s++)
            {
                List<ItemDef> sl = app.Wardrobe.Blueprints(Slots[s]);
                totalPrints += sl.Count;
                for (int k = 0; k < sl.Count; k++)
                {
                    if (!app.Wardrobe.IsUnlocked(sl[k]) && app.Wardrobe.CanCraft(sl[k]))
                        craftable++;
                }
            }
            hud.SetSummary("已收图纸 " + totalPrints + " 张    可制作 " + craftable + " 件");
            string message = app.NextLevel == null ? "还没有图纸" :
                "还没有" + WorkshopHud.TabNames[tab] + "图纸\n继续闯关，收集图纸与材料";
            hud.SetEmpty(list.Count == 0 ? message : "", app.NextLevel != null);

            hud.content.anchorMin = hud.content.anchorMax = new Vector2(.5f, list.Count <= 2 ? .5f : 1);
            hud.content.pivot = hud.content.anchorMin;
            for (int i = 0; i < list.Count; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = list.Count == 1 ? 0f : (col - 0.5f) * (WorkshopHud.CardW + WorkshopHud.GapX);
                float y = -12f - WorkshopHud.CardH * 0.5f - row * (WorkshopHud.CardH + WorkshopHud.GapY);
                var card = BuildCard(list[i], new Vector2(x, y));
                if (list.Count == 1) card.localScale = Vector3.one * 1.24f;
                cards.Add(card);
            }
            int rows = (list.Count + 1) / 2;
            hud.content.sizeDelta = new Vector2(hud.content.sizeDelta.x,
                24f + rows * (WorkshopHud.CardH + WorkshopHud.GapY));
            hud.content.anchoredPosition = Vector2.zero;
        }

        RectTransform BuildCard(ItemDef item, Vector2 at)
        {
            var size = new Vector2(WorkshopHud.CardW, WorkshopHud.CardH);
            Image face = UiKit.Icon(hud.content, "Card_" + item.id, hud.cardSprite,
                new Vector2(.5f,1), at, size);
            face.preserveAspect = false;
            face.raycastTarget = false;
            Ui3DKits.AddSoftShadow(face, new Vector2(0,-5));
            RectTransform card = face.rectTransform;

            bool owned = app.Wardrobe.IsUnlocked(item);
            Image icon = UiKit.Icon(card, "Icon", item.ResolveIcon(), new Vector2(0.5f, 1f),
                new Vector2(0f, -138f), new Vector2(198f, 198f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            WardrobeStyleCatalog.BindItemIconZeroFlash(icon, item);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -4f), new Color(0.29f, 0.15f, 0.17f, 0.25f));

            if (owned)
            {
                Image badge = UiKit.Rect(card, "OwnedBadge", new Vector2(1f, 1f),
                    new Vector2(-80f, -64f), new Vector2(118f, 44f)).gameObject.AddComponent<Image>();
                badge.raycastTarget = false;
                Ui3DKits.ApplySprite(badge, "lobby_gold", new Vector2(118f, 44f), null, preserveAspect: false);
                Ui3DKits.MakeText(badge.transform, "Text", "已有", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 2f), new Vector2(106f, 36f), Ui3DKits.T4, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            }

            Text name = Ui3DKits.MakeText(card, "Name", item.displayName, new Vector2(0.5f, 1f),
                new Vector2(0f, -264f), new Vector2(WorkshopHud.CardW - 44f, 48f), Ui3DKits.T2,
                Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = Ui3DKits.T4;
            name.resizeTextMaxSize = Ui3DKits.T2;

            int[] need = CraftCatalog.RecipeOf(item.id) ?? new int[CraftCatalog.MatCount];
            int shown = 0;
            int kinds = 0;
            foreach (int amount in need)
                if (amount > 0) kinds++;
            int rows = (kinds + 1) / 2;
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                if (need[m] <= 0) continue;
                int col = shown % 2;
                int row = shown / 2;
                float x = col == 0 ? (shown == kinds - 1 ? 0 : -98f) : 98f;
                float y = -406f + ((rows - 1) * .5f - row) * 72f;

                var chip = UiKit.Rect(card, "Chip_" + m, new Vector2(.5f,1),
                    new Vector2(x,y), new Vector2(194,72)).gameObject.AddComponent<Image>();
                Ui3DKits.ApplySprite(chip, "lobby_ink", chip.rectTransform.sizeDelta);
                chip.raycastTarget = false;

                Image matIco = UiKit.Icon(chip.transform, "Need_" + m, CraftView.MatIcon(app.Database, m),
                    new Vector2(0f, 0.5f), new Vector2(36f, 4f), new Vector2(62f, 62f));
                matIco.preserveAspect = true;
                matIco.raycastTarget = false;

                int have = app.Wardrobe.MaterialCount((CraftMat)m);
                bool enough = owned || have >= need[m];
                Ui3DKits.MakeText(chip.transform, "Have_" + m,
                    (owned ? need[m] : Mathf.Min(have, 999)) + "/" + need[m],
                    new Vector2(0.5f, 0.5f), new Vector2(27f, 4f), new Vector2(120f, 44f),
                    30, enough ? Color.white : new Color32(255, 202, 105, 255),
                    TextAnchor.MiddleCenter, withOutline: false);
                shown++;
            }

            bool ready = app.Wardrobe.CanCraft(item);
            string caption = owned ? "试穿" : ready ? "制作" : "材料不足";
            string btnKey = owned ? "lobby_pink" : ready ? "lobby_lime" : "lobby_lilac";
            Color ink = (owned || ready) ? Color.white : new Color32(68,46,116,255);
            Button button = Ui3DKits.MakeJellyButton(card, "Action", btnKey, caption,
                new Vector2(0.5f, 0f), new Vector2(0f, 101f), new Vector2(326f, 94f),
                37, ink, outlineText: owned || ready, pressedScale: 0.93f,
                onClick: () => OnCard(item, card));
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -5f));
            if (ready && !owned)
                button.gameObject.AddComponent<Ui3DBreathe>();
            return card;
        }

        void OnCard(ItemDef item, RectTransform card)
        {
            if (app.Wardrobe.IsUnlocked(item))
            {
                Sfx.Play(SfxId.Equip);
                app.Wardrobe.Equip(item);
                app.Show(ScreenId.DressUp);
                return;
            }
            if (!app.Wardrobe.Craft(item))
            {
                Sfx.Play(SfxId.Deny);
                Toast("还差一些材料，继续闯关攒一攒");
                return;
            }
            Sfx.Play(SfxId.Craft);
            Analytics.WorkshopCraft(item.id, item.slot.ToString());
            Refresh();
            DismissCelebrate();
            celebrate = CraftCelebrate.Show(root, item, app.Database, () => WearNow(item), DismissCelebrate);
        }

        void WearNow(ItemDef item)
        {
            DismissCelebrate();
            Sfx.Play(SfxId.Equip);
            app.Wardrobe.Equip(item);
            app.Show(ScreenId.DressUp);
        }

        void DismissCelebrate()
        {
            if (celebrate == null) return;
            celebrate.Close();
            celebrate = null;
        }

        void Toast(string message)
        {
            if (toastRoutine != null)
                StopCoroutine(toastRoutine);
            toastRoutine = StartCoroutine(ToastRoutine(message));
        }

        IEnumerator ToastRoutine(string message)
        {
            hud.ShowToast(message);
            yield return new WaitForSeconds(1.8f);
            hud.ShowToast("");
            toastRoutine = null;
        }

        void EnsureGmButton()
        {
            if (hud == null) return;
            bool show = WxBridge.AllowGm;
            Transform existing = hud.transform.Find("Btn_GM");
            if (existing != null)
            {
                existing.gameObject.SetActive(show);
                return;
            }
            // 位于微信胶囊下方右侧安全位，仅开发调试态显示
            Button button = Ui3DKits.MakeJellyButton(hud.transform, "Btn_GM", "lobby_ink", "GM",
                new Vector2(1f, 1f), new Vector2(-92f, -124f), new Vector2(132f, 58f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: true, pressedScale: 0.92f, onClick: OpenGm);
            button.gameObject.SetActive(show);
        }

        void OpenGm()
        {
            if (!WxBridge.AllowGm || gmLayer != null) return;
            RectTransform board = Ui3DKits.MakeModalShell(root, "GmGrant", "发放",
                new Vector2(920f, 1460f), "lobby_gold",
                out Button closeBtn, out _, out _, out _, out _);
            Sfx.BindClick(closeBtn, CloseGm);
            gmLayer = board.parent.gameObject;
            gmLayer.transform.SetAsLastSibling();

            gmMatCounts = new Text[CraftCatalog.MatCount];
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                int index = m;
                int col = m % 4;
                int row = m / 4;
                float x = -318f + col * 212f;
                float y = 556f - row * 124f;
                Ui3DKits.MakeText(board, "Mat_" + m, CraftCatalog.MatNames[m], new Vector2(0.5f, 0.5f),
                    new Vector2(x - 32f, y + 24f), new Vector2(132f, 38f), Ui3DKits.T4, Ui3DKits.Cocoa,
                    TextAnchor.MiddleCenter, withOutline: false);
                gmMatCounts[m] = Ui3DKits.MakeText(board, "Have_" + m, "", new Vector2(0.5f, 0.5f),
                    new Vector2(x - 32f, y - 14f), new Vector2(132f, 36f), Ui3DKits.T4, new Color32(68,46,116,255),
                    TextAnchor.MiddleCenter, withOutline: false);
                Ui3DKits.MakeJellyButton(board, "Add_" + m, Ui3DKits.Keys.BtnMint, "+10", new Vector2(0.5f, 0.5f),
                    new Vector2(x + 58f, y + 4f), new Vector2(86f, 58f), Ui3DKits.T4, Color.white,
                    outlineText: true, pressedScale: 0.92f, onClick: () => GiveMat(index));
            }
            PaintMats();

            for (int i = 0; i < WorkshopHud.TabNames.Length; i++)
            {
                int index = i;
                Ui3DKits.MakeJellyButton(board, "GmTab_" + i, Ui3DKits.Keys.PanelCream, WorkshopHud.TabNames[i],
                    new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 210f, 306f), new Vector2(188f, 62f),
                    Ui3DKits.T4, Ui3DKits.Cocoa, outlineText: false, pressedScale: 0.93f, onClick: () => OnTab(index));
            }
            Ui3DKits.MakeJellyButton(board, "GiveAll", Ui3DKits.Keys.BtnMint, "发放本页全部", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 224f), new Vector2(440f, 68f), Ui3DKits.T3, Color.white,
                outlineText: true, pressedScale: 0.93f, onClick: GivePage);

            var vpGo = new GameObject("Prints", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(board, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = new Vector2(0.5f, 0.5f);
            vp.anchorMax = new Vector2(0.5f, 0.5f);
            vp.pivot = new Vector2(0.5f, 1f);
            vp.sizeDelta = new Vector2(840f, 680f);
            vp.anchoredPosition = new Vector2(0f, 166f);
            var hit = vpGo.GetComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.01f);
            hit.raycastTarget = true;

            gmPrints = UiKit.Rect(vp, "Rows", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(840f, 0f));
            gmPrints.pivot = new Vector2(0.5f, 1f);
            var scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = gmPrints;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            RebuildPrints();

            Ui3DKits.MakeJellyButton(board, "GmClose", Ui3DKits.Keys.BtnCocoa, "关闭", new Vector2(0.5f, 0.5f),
                new Vector2(0f, -636f), new Vector2(280f, 76f), Ui3DKits.T2, Ui3DKits.CreamLight,
                outlineText: true, pressedScale: 0.93f, onClick: CloseGm);
        }

        void PaintMats()
        {
            if (gmMatCounts == null) return;
            for (int m = 0; m < gmMatCounts.Length; m++)
            {
                if (gmMatCounts[m] != null)
                    gmMatCounts[m].text = app.Wardrobe.MaterialCount((CraftMat)m).ToString();
            }
        }

        List<ItemDef> Craftables()
        {
            var list = new List<ItemDef>();
            foreach (ItemDef item in app.Database.ItemsInSlot(Slots[tab]))
            {
                if (item != null && CraftCatalog.RecipeOf(item.id) != null)
                    list.Add(item);
            }
            return list;
        }

        void RebuildPrints()
        {
            if (gmPrints == null) return;
            for (int i = gmPrints.childCount - 1; i >= 0; i--)
                UiKit.Discard(gmPrints.GetChild(i));
            List<ItemDef> list = Craftables();
            const float rowH = 76f;
            hud.content.anchorMin = hud.content.anchorMax = new Vector2(.5f, list.Count <= 2 ? .5f : 1);
            hud.content.pivot = hud.content.anchorMin;
            for (int i = 0; i < list.Count; i++)
            {
                ItemDef item = list[i];
                float y = -12f - rowH * 0.5f - i * rowH;
                UiKit.Label(gmPrints, "Name", item.displayName, new Vector2(0f, 1f),
                    new Vector2(220f, y), new Vector2(400f, 64f), 30, Palette.Ink, TextAnchor.MiddleLeft);
                if (app.Wardrobe.HasBlueprint(item))
                {
                    UiKit.Label(gmPrints, "Owned", "已有", new Vector2(1f, 1f),
                        new Vector2(-110f, y), new Vector2(160f, 56f), 28, Palette.Caption);
                }
                else
                {
                    UiKit.Button(gmPrints, "发放", new Vector2(1f, 1f),
                        new Vector2(-110f, y), new Vector2(160f, 56f), Chip.Pink, 28, () => GivePrint(item));
                }
            }
            gmPrints.sizeDelta = new Vector2(880f, Mathf.Max(24f, 24f + list.Count * rowH));
            gmPrints.anchoredPosition = Vector2.zero;
        }

        void GiveMat(int index)
        {
            app.Wardrobe.AddMaterial((CraftMat)index, 10);
            PaintMats();
            hud.SetStock(app.Wardrobe);
            Refresh();
        }

        void GivePrint(ItemDef item)
        {
            if (!app.Wardrobe.AddBlueprint(item)) return;
            Refresh();
            RebuildPrints();
            Toast("拿到图纸「" + item.displayName + "」");
        }

        void GivePage()
        {
            int added = app.Wardrobe.GrantBlueprints(Craftables());
            Refresh();
            RebuildPrints();
            Toast(added == 0 ? "本页图纸都有了" : "发放了 " + added + " 张图纸");
        }

        void CloseGm()
        {
            if (gmLayer == null) return;
            UiKit.Discard(gmLayer.transform);
            gmLayer = null;
            gmMatCounts = null;
            gmPrints = null;
        }
    }
}
