using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 梦幻裁缝工坊：
    /// - 智能排序：只展示待制作图纸，优先材料已齐的款式，其余按完成度降序；
    /// - 单图纸新手首进态：宽幅高定主角陈列卡 + 小猫裁缝师引导卡（告别单卡孤零零拉伸与大面积空屏）；
    /// - 多图纸精品目录态：双列珍珠白高定陈列卡（内凹薰衣草展台 + 单/双行马卡龙色材料胶囊 + 明确缺失材料提示）。
    /// </summary>
    public class WorkshopPanel : Panel
    {
        static readonly ItemSlot[] Slots = { ItemSlot.Dress, ItemSlot.Hair, ItemSlot.Wings, ItemSlot.Shoes };

        WorkshopHud hud;
        int tab;
        CraftCelebrate celebrate;
        RectTransform firstAction;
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
            hud.Wire(() => app.Show(ScreenId.Home), OnTab, OnStockTap);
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

        void OnStockTap(int matIndex)
        {
            if (matIndex < 0 || matIndex >= CraftCatalog.MatCount) return;
            int have = app.Wardrobe.MaterialCount((CraftMat)matIndex);
            string matName = CraftCatalog.MatNames[matIndex];
            int cap = CraftCatalog.Capacity(matIndex);
            Toast(matName + " " + have + "/" + cap + (have >= cap ? " · 库存已满，先去制作吧" : " · 闯关或活动可获得"));
        }

        public override void OnShow()
        {
            var backdrop = transform.Find("Backdrop")?.GetComponent<Image>();
            if (backdrop != null)
            {
                backdrop.sprite = Ui3DKits.GetSprite("lobby_day") ?? app.Database.craftBg;
                backdrop.color = Color.white;
            }
            RefreshGm();
            if (hud == null) return;
            hud.ShowToast("");
            HideGuide();
            firstAction = null;
            Refresh(opening: true);
            if (firstAction != null)
                GuideAction(firstAction, "做第一条裙子", "点「立即制作」，用布匹和染料做裙子", hud.scroll);
            app.OpenPrintTab = false;
            app.PendingPrint = null;
        }

        public override void OnHide()
        {
            HideGuide();
            DismissCelebrate();
            CloseGm();
            StopAllCoroutines();
            if (hud != null)
                foreach (var icon in hud.stockIcons)
                    if (icon != null)
                    {
                        icon.transform.localScale = Vector3.one;
                        icon.transform.localRotation = Quaternion.identity;
                    }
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

        float CompletionRatio(ItemDef item)
        {
            int[] need = CraftCatalog.RecipeOf(item.id);
            if (need == null) return 0f;
            int totalNeed = 0, totalMet = 0;
            for (int m = 0; m < need.Length && m < CraftCatalog.MatCount; m++)
            {
                if (need[m] <= 0) continue;
                totalNeed += need[m];
                totalMet += Mathf.Min(need[m], app.Wardrobe.MaterialCount((CraftMat)m));
            }
            return totalNeed > 0 ? (float)totalMet / totalNeed : 0f;
        }

        void Refresh(bool opening = false)
        {
            hud.SetStock(app.Wardrobe);
            foreach (RectTransform card in cards)
                UiKit.Discard(card);
            cards.Clear();

            // 卡片、计数、红点和默认页签共用同一批待制作图纸。
            var pending = new List<ItemDef>[Slots.Length];
            var tabReady = new bool[Slots.Length];
            int pendingCount = 0, craftable = 0;
            for (int s = 0; s < Slots.Length; s++)
            {
                pending[s] = app.Wardrobe.Blueprints(Slots[s], includeCompleted: false);
                pendingCount += pending[s].Count;
                foreach (ItemDef item in pending[s])
                {
                    if (!app.Wardrobe.CanCraft(item)) continue;
                    craftable++;
                    tabReady[s] = true;
                }
            }

            if (opening)
            {
                int requested = app.OpenPrintTab ? SlotIndex(app.PendingPrintSlot) : -1;
                if (requested >= 0 && pending[requested].Count > 0)
                    tab = requested;
                else
                {
                    tab = System.Array.IndexOf(tabReady, true);
                    if (tab < 0) tab = Mathf.Max(0, System.Array.FindIndex(pending, items => items.Count > 0));
                }
            }
            hud.SetTab(tab);
            hud.SetSummaryCounts(pendingCount, craftable);
            hud.SetTabReadyDots(tabReady, tab);

            List<ItemDef> list = pending[tab];
            var focus = opening && app.OpenPrintTab ? app.PendingPrint : null;
            list.Sort((a, b) =>
            {
                if (a != b && focus != null)
                {
                    if (a == focus) return -1;
                    if (b == focus) return 1;
                }
                bool readyA = app.Wardrobe.CanCraft(a), readyB = app.Wardrobe.CanCraft(b);
                if (readyA != readyB) return readyA ? -1 : 1;
                if (!readyA)
                {
                    int cmp = CompletionRatio(b).CompareTo(CompletionRatio(a));
                    if (cmp != 0) return cmp;
                }
                return string.CompareOrdinal(a.id, b.id);
            });

            string emptyMsg = "";
            if (list.Count == 0)
            {
                emptyMsg = "暂无待制作的" + WorkshopHud.TabNames[tab] + "图纸";
                if (Slots[tab]==ItemSlot.Shoes) emptyMsg += "\n去扭蛋收集图纸碎片";
                else if (app.NextLevel != null) emptyMsg += "\n继续闯关，收集图纸与材料";
            }
            hud.SetEmpty(emptyMsg, app.NextLevel != null);

            hud.content.anchorMin = new Vector2(0.5f, 1f);
            hud.content.anchorMax = new Vector2(0.5f, 1f);
            hud.content.pivot = new Vector2(0.5f, 1f);

            if (list.Count == 1)
            {
                // 单图纸高光态：宽幅主角陈列卡 + 下一批真实关卡图纸预告 + 小猫裁缝工坊引导卡（16:9 / 21:9 皆零空洞！）
                float cursorY = -18f;
                cards.Add(BuildHeroSingleCard(list[0], new Vector2(0f, cursorY - WorkshopHud.HeroCardH * 0.5f)));
                cursorY -= WorkshopHud.HeroCardH + 20f;

                List<UpcomingPrint> upcoming = CollectUpcomingPrints(Slots[tab], 2);
                if (upcoming.Count > 0)
                {
                    const float headerH = 38f;
                    const float previewH = 266f;
                    Text hdr = Ui3DKits.MakeText(hud.content, "UpcomingHeader",
                        Slots[tab] == ItemSlot.Hair ? "即将解锁 · 更多发型和发色" : "即将解锁 · 更多" + WorkshopHud.TabNames[tab] + "图纸",
                        new Vector2(0.5f, 1f), new Vector2(0f, cursorY - headerH * 0.5f),
                        new Vector2(880f, headerH), 28, WorkshopHud.CocoaInk,
                        TextAnchor.MiddleLeft, withOutline: false);
                    cards.Add(hdr.rectTransform);
                    cursorY -= headerH + 10f;

                    for (int u = 0; u < upcoming.Count; u++)
                    {
                        float ux = upcoming.Count == 1 ? 0f : (u - 0.5f) * (WorkshopHud.CardW + WorkshopHud.GapX);
                        cards.Add(BuildUpcomingPreviewCard(upcoming[u].item, upcoming[u].level,
                            new Vector2(ux, cursorY - previewH * 0.5f), previewH));
                    }
                    cursorY -= previewH + 20f;
                }

                if (app.NextLevel != null)
                {
                    cards.Add(BuildAtelierGuideCard(new Vector2(0f, cursorY - WorkshopHud.GuideCardH * 0.5f)));
                    cursorY -= WorkshopHud.GuideCardH + 20f;
                }
                hud.content.sizeDelta = new Vector2(hud.content.sizeDelta.x, Mathf.Abs(cursorY) + 12f);
                hud.content.anchoredPosition = Vector2.zero;
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = (col - 0.5f) * (WorkshopHud.CardW + WorkshopHud.GapX);
                float y = -16f - WorkshopHud.CardH * 0.5f - row * (WorkshopHud.CardH + WorkshopHud.GapY);
                cards.Add(BuildCard(list[i], new Vector2(x, y)));
            }
            int rows = (list.Count + 1) / 2;
            hud.content.sizeDelta = new Vector2(hud.content.sizeDelta.x,
                32f + rows * (WorkshopHud.CardH + WorkshopHud.GapY));
            hud.content.anchoredPosition = Vector2.zero;
        }

        void AddHairBadge(Image niche, ItemDef item)
        {
            if (item.slot != ItemSlot.Hair) return;
            bool color = app.Wardrobe.IsNewHairColor(item);
            var badge = UiKit.Icon(niche.transform, "HairKind", null, Vector2.up,
                new Vector2(64f, -30f), new Vector2(116f, 46f));
            badge.raycastTarget = false;
            Ui3DKits.ApplySprite(badge, color ? "soft_bar_rose" : "soft_bar_blue", badge.rectTransform.sizeDelta);
            Ui3DKits.MakeText(badge.transform, "Text", app.Wardrobe.HairRewardKind(item),
                Vector2.one * .5f, Vector2.up, new Vector2(110f, 42f), 27, Color.white,
                withOutline: true, outlineColor: color ? Ui3DKits.StrokeBerry : WorkshopHud.CocoaInk);
        }

        RectTransform BuildHeroSingleCard(ItemDef item, Vector2 at)
        {
            var size = new Vector2(WorkshopHud.HeroCardW, WorkshopHud.HeroCardH);
            Image face = UiKit.Icon(hud.content, "HeroCard_" + item.id, hud.cardSprite,
                new Vector2(0.5f, 1f), at, size);
            Ui3DKits.ApplySprite(face, "atelier_card", size);
            face.raycastTarget = false;
            Ui3DKits.AddSoftShadow(face, new Vector2(0f, -6f), new Color(0.32f, 0.18f, 0.28f, 0.18f));
            RectTransform card = face.rectTransform;

            bool ready = app.Wardrobe.CanCraft(item);

            // 左侧独立柔薰衣草展示台（250×250 大图高清呈现）
            Image niche = UiKit.Icon(card, "Niche", null, new Vector2(0.5f, 0.5f),
                new Vector2(-264f, 2f), new Vector2(316f, 336f));
            Ui3DKits.ApplySprite(niche, "atelier_niche", new Vector2(316f, 336f));
            niche.raycastTarget = false;

            Image icon = UiKit.Icon(niche.transform, "Icon", null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 4f), new Vector2(256f, 256f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            StudioArt.Pattern(icon,item);
            AddHairBadge(niche, item);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -6f), new Color(0.29f, 0.15f, 0.17f, 0.26f));

            // 右侧信息与制作区（左对齐清晰视觉动线）
            const float infoLeft = -78f;
            Text name = Ui3DKits.MakeText(card, "Name", WardrobeStyleCatalog.ItemName(item), new Vector2(0.5f, 0.5f),
                new Vector2(infoLeft + 190f, 124f), new Vector2(380f, 48f), 36,
                WorkshopHud.CocoaInk, TextAnchor.MiddleLeft, withOutline: false);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 28;
            name.resizeTextMaxSize = 36;

            if (ready)
            {
                Image badge = UiKit.Icon(card, "StatusBadge", null, new Vector2(1f, 1f),
                    new Vector2(-84f, -58f), new Vector2(114f, 42f));
                badge.raycastTarget = false;
                Ui3DKits.ApplySprite(badge, "atelier_badge_ready",
                    new Vector2(114f, 42f));
                Ui3DKits.MakeText(badge.transform, "Text", "可制作", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 1f), new Vector2(104f, 34f), 26, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true,
                    outlineColor: new Color32(0x0D, 0x6A, 0x3D, 0xF0));
            }

            // 精致香槟细分割线
            Image divider = UiKit.Icon(card, "Divider", UiKit.SoftRect, new Vector2(0.5f, 0.5f),
                new Vector2(infoLeft + 244f, 88f), new Vector2(488f, 3f));
            divider.color = new Color32(0xB6, 0xC6, 0xF4, 0xFF);
            divider.raycastTarget = false;

            Ui3DKits.MakeText(card, "MatCaption", StudioCatalog.Index(item.id) >= 0 ? "扭蛋限定 · 所需材料" : "所需材料", new Vector2(0.5f, 0.5f),
                new Vector2(infoLeft + 244f, 58f), new Vector2(488f, 34f), 26,
                WorkshopHud.PlumMuted, TextAnchor.MiddleLeft, withOutline: false);

            BuildIngredientChips(card, item,
                centerX: infoLeft + 244f, centerY: -8f, maxWidth: 492f, singleHero: true);

            string caption = !ready ? "材料不足" : item.slot == ItemSlot.Hair ? "制作" + app.Wardrobe.HairRewardKind(item) : "立即制作";
            string btnKey = ready ? "soft_bar_lime" : "soft_bar_slate";
            Color ink = Color.white;
            Button button = Ui3DKits.MakeJellyButton(card, "Action", btnKey, caption,
                new Vector2(0.5f, 0f), new Vector2(infoLeft + 244f, 70f), new Vector2(488f, 84f),
                34, ink, outlineText: true, pressedScale: 0.94f);
            BindCraft(button, item, card);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -5f));
            if (ready)
                button.gameObject.AddComponent<Ui3DBreathe>();
            return card;
        }

        RectTransform BuildAtelierGuideCard(Vector2 at)
        {
            var size = new Vector2(WorkshopHud.HeroCardW, WorkshopHud.GuideCardH);
            Image face = UiKit.Icon(hud.content, "AtelierGuideCard", hud.cardSprite,
                new Vector2(0.5f, 1f), at, size);
            Ui3DKits.ApplySprite(face, "atelier_card", size);
            face.raycastTarget = false;
            Ui3DKits.AddSoftShadow(face, new Vector2(0f, -5f), new Color(0.32f, 0.18f, 0.28f, 0.15f));
            RectTransform card = face.rectTransform;

            // 左侧小猫裁缝师吉祥物（复用高清 3D loom_kitten）
            Image kitten = UiKit.Icon(card, "Kitten", Ui3DKits.GetSprite("loom_kitten"),
                new Vector2(0.5f, 0.5f), new Vector2(-246f, 0f), new Vector2(360f, 240f));
            kitten.preserveAspect = true;
            kitten.raycastTarget = false;
            Ui3DKits.AddSoftShadow(kitten, new Vector2(0f, -4f), new Color(0.32f, 0.18f, 0.26f, 0.16f));

            const float textX = 166f;
            Ui3DKits.MakeText(card, "GuideTitle", "更多高定图纸待解锁", new Vector2(0.5f, 0.5f),
                new Vector2(textX, 74f), new Vector2(436f, 46f), 32,
                WorkshopHud.CocoaInk, TextAnchor.MiddleCenter, withOutline: false);

            Ui3DKits.MakeText(card, "GuideSub", Slots[tab]==ItemSlot.Shoes ? "在扭蛋中收集更多鞋子图纸" : "闯关收集精美图纸与染色材料", new Vector2(0.5f, 0.5f),
                new Vector2(textX, 24f), new Vector2(436f, 38f), 26,
                WorkshopHud.PlumMuted, TextAnchor.MiddleCenter, withOutline: false);

            Button goBtn = Ui3DKits.MakeJellyButton(card, "GuidePlay", "soft_bar_lime", Slots[tab]==ItemSlot.Shoes?"去扭蛋":"继续闯关",
                new Vector2(0.5f, 0.5f), new Vector2(textX, -68f), new Vector2(348f, 82f),
                34, Color.white, outlineText: true, pressedScale: 0.94f, onClick: ()=>{if(Slots[tab]==ItemSlot.Shoes)app.Show(ScreenId.Studio);else PlayNext();});
            Ui3DKits.AddSoftShadow(goBtn.targetGraphic, new Vector2(0f, -5f));
            return card;
        }

        RectTransform BuildCard(ItemDef item, Vector2 at)
        {
            var size = new Vector2(WorkshopHud.CardW, WorkshopHud.CardH);
            Image face = UiKit.Icon(hud.content, "Card_" + item.id, hud.cardSprite,
                new Vector2(0.5f, 1f), at, size);
            Ui3DKits.ApplySprite(face, "atelier_card", size);
            face.raycastTarget = false;
            Ui3DKits.AddSoftShadow(face, new Vector2(0f, -5f), new Color(0.32f, 0.18f, 0.28f, 0.16f));
            RectTransform card = face.rectTransform;

            bool ready = app.Wardrobe.CanCraft(item);

            // 1. 顶部柔薰衣草内凹展台（完全约束在卡片内部，徽章绝不飘出卡外！）
            Image niche = UiKit.Icon(card, "Niche", null, new Vector2(0.5f, 1f),
                new Vector2(0f, -120f), new Vector2(402f, 204f));
            Ui3DKits.ApplySprite(niche, "atelier_niche", new Vector2(402f, 204f));
            niche.raycastTarget = false;

            Image icon = UiKit.Icon(niche.transform, "Icon", null, new Vector2(0.5f, 0.5f),
                new Vector2(ready ? -12f : 0f, 1f), Vector2.one * 164f);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            StudioArt.Pattern(icon,item);
            AddHairBadge(niche, item);
            Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -4f), new Color(0.29f, 0.15f, 0.17f, 0.24f));

            if (ready)
            {
                Image badge = UiKit.Icon(niche.transform, "StatusBadge", null, new Vector2(1f, 1f),
                    new Vector2(-66f, -30f), new Vector2(114f, 40f));
                badge.raycastTarget = false;
                Ui3DKits.ApplySprite(badge, "atelier_badge_ready",
                    new Vector2(114f, 40f));
                Ui3DKits.MakeText(badge.transform, "Text", "可制作", new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 1f), new Vector2(102f, 34f), 26, Color.white,
                    TextAnchor.MiddleCenter, withOutline: true,
                    outlineColor: new Color32(0x0D, 0x6A, 0x3D, 0xF0));
            }

            // 2. 服饰名称（高可读深可可色，与展台/配方留足呼吸间距）
            Text name = Ui3DKits.MakeText(card, "Name", WardrobeStyleCatalog.ItemName(item), new Vector2(0.5f, 1f),
                new Vector2(0f, -252f), new Vector2(WorkshopHud.CardW - 44f, 44f), 30,
                WorkshopHud.CocoaInk, TextAnchor.MiddleCenter, withOutline: false);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 26;
            name.resizeTextMaxSize = 30;

            // 3. 精致马卡龙配色材料胶囊（自动适配 1~5 种材料，清爽不杂乱！）
            BuildIngredientChips(card, item,
                centerX: 0f, centerY: -344f, maxWidth: 404f, singleHero: false);

            // 4. 底部高光泽 3D 行动钮
            string caption = !ready ? "材料不足" : item.slot == ItemSlot.Hair ? "制作" + app.Wardrobe.HairRewardKind(item) : "制作";
            string btnKey = ready ? "soft_bar_lime" : "soft_bar_slate";
            Color ink = Color.white;
            Button button = Ui3DKits.MakeJellyButton(card, "Action", btnKey, caption,
                new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(370f, 82f),
                36, ink, outlineText: true, pressedScale: 0.93f);
            BindCraft(button, item, card);
            Ui3DKits.AddSoftShadow(button.targetGraphic, new Vector2(0f, -4f));
            if (ready)
                button.gameObject.AddComponent<Ui3DBreathe>();
            return card;
        }

        void BuildIngredientChips(RectTransform card, ItemDef item,
            float centerX, float centerY, float maxWidth, bool singleHero)
        {
            int[] need = CraftCatalog.RecipeOf(item.id);
            if (need == null) return;
            var mats = new List<int>(5);
            for (int m = 0; m < CraftCatalog.MatCount && m < need.Length; m++)
            {
                if (need[m] > 0) mats.Add(m);
            }
            int kinds = mats.Count;
            if (kinds == 0) return;

            bool twoRows = kinds >= 4;
            int topCount = twoRows ? (kinds == 4 ? 2 : 3) : kinds;
            int botCount = twoRows ? kinds - topCount : 0;
            float chipH = twoRows ? 50f : (singleHero ? 60f : 56f);
            float rowGap = 8f;
            float colGap = kinds == 3 || kinds == 5 ? 8f : 12f;

            Vector2 anchor = singleHero ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 1f);

            for (int idx = 0; idx < kinds; idx++)
            {
                bool inBot = twoRows && idx >= topCount;
                int rowCount = inBot ? botCount : topCount;
                int col = inBot ? (idx - topCount) : idx;
                float chipW = rowCount == 3
                    ? Mathf.Floor((maxWidth - colGap * 2f) / 3f)
                    : Mathf.Min(singleHero ? 166f : 186f, Mathf.Floor((maxWidth - colGap * Mathf.Max(0, rowCount - 1)) / Mathf.Max(1, rowCount)));

                float x = centerX + (col - (rowCount - 1) * 0.5f) * (chipW + colGap);
                float y = twoRows
                    ? centerY + (inBot ? -(chipH * 0.5f + rowGap * 0.5f) : (chipH * 0.5f + rowGap * 0.5f))
                    : centerY;

                int m = mats[idx];
                int have = app.Wardrobe.MaterialCount((CraftMat)m);
                bool enough = have >= need[m];

                var chip = UiKit.Rect(card, "Chip_" + m, anchor,
                    new Vector2(x, y), new Vector2(chipW, chipH)).gameObject.AddComponent<Image>();
                Ui3DKits.ApplySprite(chip, enough ? "atelier_chip_ok" : "atelier_chip_need",
                    new Vector2(chipW, chipH));
                chip.raycastTarget = false;
                chip.enabled = !enough;

                float icoSize = rowCount == 3 ? 38f : (twoRows ? 40f : 44f);
                Image matIco = UiKit.Icon(chip.transform, "Need_" + m, CraftView.MatIcon(app.Database, m),
                    new Vector2(0f, 0.5f), new Vector2(icoSize * 0.5f + 8f, 1f), new Vector2(icoSize, icoSize));
                matIco.preserveAspect = true;
                matIco.raycastTarget = false;

                string numText = Mathf.Min(have, 999) + "/" + need[m];
                float textW = chipW - icoSize - 16f;
                Text numLbl = Ui3DKits.MakeText(chip.transform, "Have_" + m, numText,
                    new Vector2(0f, 0.5f), new Vector2(icoSize + 10f + textW * 0.5f, 1f),
                    new Vector2(textW, chipH - 4f), 30,
                    enough ? Ui3DKits.HudInk : WorkshopHud.CoralShort,
                    TextAnchor.MiddleCenter, withOutline: false);
                numLbl.resizeTextForBestFit = true;
                numLbl.resizeTextMinSize = 21;
                numLbl.resizeTextMaxSize = 26;
            }
        }

        IEnumerator IndicateShortage(RectTransform icon)
        {
            for (float t = 0; t < 1; t += Time.deltaTime / .48f)
            {
                icon.localScale = Vector3.one * (1 + .32f * Mathf.Sin(t * Mathf.PI));
                icon.localRotation = Quaternion.Euler(0, 0, 14 * Mathf.Sin(t * 4 * Mathf.PI) * (1 - t));
                yield return null;
            }
            icon.localScale = Vector3.one;
            icon.localRotation = Quaternion.identity;
        }

        string DescribeShortage(ItemDef item)
        {
            int[] need = CraftCatalog.RecipeOf(item.id);
            if (need == null) return "还差一些材料，继续闯关收集吧";
            for (int m = 0; m < need.Length && m < CraftCatalog.MatCount; m++)
            {
                if (need[m] <= 0) continue;
                int have = app.Wardrobe.MaterialCount((CraftMat)m);
                if (have < need[m])
                {
                    if (hud.stockIcons[m] != null)
                        StartCoroutine(IndicateShortage(hud.stockIcons[m].rectTransform));
                    int lv = CraftCatalog.NextMaterialLevel(app.Wardrobe.LevelsCleared, (CraftMat)m, out int amount);
                    string gap = CraftCatalog.MatNames[m] + "还差 " + (need[m] - have) + " 份";
                    return lv > 0 ? gap + " · 第 " + lv + " 关可得 " + amount + " 份" : gap + " · 活动可获得";
                }
            }
            return "还差一些材料，继续闯关收集吧";
        }

        void BindCraft(Button button, ItemDef item, RectTransform card)
        {
            if (!app.GmPlay && app.Wardrobe.FirstOutfit == FirstOutfitStep.Make && item == app.Wardrobe.FirstDress)
                firstAction = (RectTransform)button.transform;
            Sfx.BindSilent(button, () => OnCard(item, card));
        }

        void OnCard(ItemDef item, RectTransform card)
        {
            bool guided = guide != null && item == app.Wardrobe.FirstDress;
            // 防止被移除的旧卡片再次触发制作或跳转。
            if (app.Wardrobe.IsUnlocked(item)) return;
            if (!app.Wardrobe.Craft(item, out var newPattern))
            {
                Sfx.Play(SfxId.Deny);
                WxBridge.Vibrate(WxBridge.Buzz.Light);
                Toast(DescribeShortage(item));
                return;
            }
            Sfx.Play(SfxId.Sew);
            WxBridge.Vibrate(WxBridge.Buzz.Light);
            HideGuide();
            Analytics.WorkshopCraft(item.id, item.slot.ToString());
            Refresh();
            DismissCelebrate();
            celebrate = CraftCelebrate.Show(root, item, app.Database, hud.stockIcons, () => WearNow(item),
                () =>
                {
                    if (guided) app.Wardrobe.SkipFirstOutfit();
                    DismissCelebrate();
                }, newPattern, app.Wardrobe.IsNewHairColor(item), guided);
        }

        void WearNow(ItemDef item)
        {
            DismissCelebrate();
            if (item == app.Wardrobe.FirstDress && app.Wardrobe.FirstOutfit == FirstOutfitStep.Wear)
                app.Show(ScreenId.DressUp);
            else app.ShowFitting(item);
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

        struct UpcomingPrint
        {
            public ItemDef item;
            public int level;
        }

        List<UpcomingPrint> CollectUpcomingPrints(ItemSlot slot, int maxCount)
        {
            var result = new List<UpcomingPrint>(maxCount);
            if(slot == ItemSlot.Shoes) return result;
            CraftCatalog.Kind wantKind = slot == ItemSlot.Dress ? CraftCatalog.Kind.DressBlueprint
                : slot == ItemSlot.Hair ? CraftCatalog.Kind.HairBlueprint
                : CraftCatalog.Kind.WingBlueprint;
            for (int lv = app.Wardrobe.LevelsCleared + 1; lv <= LevelCatalog.Count && result.Count < maxCount; lv++)
            {
                CraftCatalog.LevelReward rw = CraftCatalog.RewardFor(lv);
                if (rw.kind != wantKind || string.IsNullOrEmpty(rw.itemId)) continue;
                ItemDef def = app.Database.Find(rw.itemId);
                if (def == null || app.Wardrobe.HasBlueprint(def) || app.Wardrobe.IsUnlocked(def)) continue;
                result.Add(new UpcomingPrint { item = def, level = lv });
            }
            return result;
        }

        RectTransform BuildUpcomingPreviewCard(ItemDef item, int unlockLevel, Vector2 at, float cardH)
        {
            var size = new Vector2(WorkshopHud.CardW, cardH);
            Image face = UiKit.Icon(hud.content, "Upcoming_" + item.id, hud.cardSprite,
                new Vector2(0.5f, 1f), at, size);
            Ui3DKits.ApplySprite(face, "atelier_card", size);
            face.color = new Color(1f, 0.99f, 1f, 0.94f);
            face.raycastTarget = true;
            Ui3DKits.AddSoftShadow(face, new Vector2(0f, -4f), new Color(0.32f, 0.18f, 0.28f, 0.12f));
            RectTransform card = face.rectTransform;

            var btn = face.gameObject.AddComponent<Button>();
            btn.targetGraphic = face;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, 0.96f);
            Sfx.BindClick(btn, () => Toast("通关第 " + unlockLevel + " 关可获「" + WardrobeStyleCatalog.ItemName(item) + "」图纸"));

            // 左侧柔雾预览展台 + 右侧名称与真实解锁关卡徽标
            Image niche = UiKit.Icon(card, "Niche", null, new Vector2(0.5f, 0.5f),
                new Vector2(-114f, 0f), new Vector2(174f, 206f));
            Ui3DKits.ApplySprite(niche, "atelier_niche", new Vector2(174f, 206f));
            niche.raycastTarget = false;

            Image icon = UiKit.Icon(niche.transform, "Icon", null, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(146f, 146f));
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            StudioArt.Pattern(icon,item);

            const float rightX = 96f;
            Text name = Ui3DKits.MakeText(card, "Name", WardrobeStyleCatalog.ItemName(item), new Vector2(0.5f, 0.5f),
                new Vector2(rightX, 42f), new Vector2(204f, 44f), 28,
                WorkshopHud.CocoaInk, TextAnchor.MiddleCenter, withOutline: false);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 24;
            name.resizeTextMaxSize = 28;

            Image lvPill = UiKit.Icon(card, "UnlockPill", null, new Vector2(0.5f, 0.5f),
                new Vector2(rightX, -28f), new Vector2(188f, 48f));
            Ui3DKits.ApplySprite(lvPill, "atelier_tab_track", new Vector2(188f, 48f));
            lvPill.raycastTarget = false;
            Ui3DKits.MakeText(lvPill.transform, "Text", "第 " + unlockLevel + " 关解锁",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 1f), new Vector2(176f, 38f), 26,
                WorkshopHud.PlumMuted, TextAnchor.MiddleCenter, withOutline: false);

            return card;
        }

        void EnsureGmButton()
        {
            if (hud == null) return;
            bool show = GmAccess.Grants;
            if (!show) CloseGm();
            Transform existing = hud.transform.Find("Btn_GM");
            if (existing != null)
            {
                existing.gameObject.SetActive(show);
                return;
            }
            // 位于顶栏右侧静默角落，仅具备发放权限时显示
            Button button = Ui3DKits.MakeJellyButton(hud.transform, "Btn_GM", "lobby_ink", "GM",
                new Vector2(1f, 1f), new Vector2(-105f, -97f), new Vector2(136f, 72f),
                Ui3DKits.T4, Ui3DKits.CreamLight, outlineText: true, pressedScale: 0.92f, onClick: OpenGm);
            button.gameObject.SetActive(show);
        }

        void OpenGm()
        {
            if (!GmAccess.Grants || gmLayer != null) return;
            RectTransform board = Ui3DKits.MakeModalShell(root.parent ?? root, "GmGrant", "发放",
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
                    new Vector2(x - 32f, y - 14f), new Vector2(132f, 36f), Ui3DKits.T4, new Color32(68, 46, 116, 255),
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
                    new Vector2(0.5f, 0.5f), new Vector2((i - 1.5f) * 205f, 306f), new Vector2(188f, 62f),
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
            foreach (ItemDef item in HomePanel.GmItems(app.Database,Slots[tab]))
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
            for (int i = 0; i < list.Count; i++)
            {
                ItemDef item = list[i];
                float y = -12f - rowH * 0.5f - i * rowH;
                UiKit.Label(gmPrints, "Name", WardrobeStyleCatalog.ItemName(item), new Vector2(0f, 1f),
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
            if (!GmAccess.Grants || gmLayer == null) return;
            app.Wardrobe.AddMaterial((CraftMat)index, 10);
            PaintMats();
            hud.SetStock(app.Wardrobe);
            Refresh();
        }

        void GivePrint(ItemDef item)
        {
            if (!GmAccess.Grants || gmLayer == null) return;
            if (!app.Wardrobe.AddBlueprint(item)) return;
            Refresh();
            RebuildPrints();
            Toast("拿到图纸「" + WardrobeStyleCatalog.ItemName(item) + "」");
        }

        void GivePage()
        {
            if (!GmAccess.Grants || gmLayer == null) return;
            int added = app.Wardrobe.GrantBlueprints(Craftables());
            Refresh();
            RebuildPrints();
            Toast(added == 0 ? "本页图纸都有了" : "发放了 " + added + " 张图纸");
        }

        void CloseGm()
        {
            if (gmLayer == null) return;
            gmLayer.SetActive(false);
            UiKit.Discard(gmLayer.transform);
            gmLayer = null;
            gmMatCounts = null;
            gmPrints = null;
        }
    }
}
