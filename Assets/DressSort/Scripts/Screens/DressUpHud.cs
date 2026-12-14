using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 3D 休闲风试衣间装扮页 HUD（Royal Match / 潮流盲盒展示台质感）：
    /// - 上半屏 55% 全透明，透出实时 3D 精品屋与 3D 换装人偶；
    /// - 顶栏左上返回 + 星级胶囊（严格避让微信右上胶囊），次排左「换舞台」右「拍大片」；
    /// - 下半屏 45% 紫色 3D 抽屉：3D 分段页签 + 120 裙 / 24 翅 4 列网格 + 标志性【双排 3D 选发器】（上排 12 尊雕塑 3D 头模卡 + 下排 7 颗3D 发色糖珠）+ 底部玫瑰/薄荷 3D 行动按钮！
    /// 保留全部历史公共字段与方法签名以 100% 兼容 DressUpPanel / DressUpPrefabBuilder。
    /// </summary>
    public class DressUpHud : MonoBehaviour
    {
        public const int Columns = 4;
        public const int MaxSlots = 160;
        public const float CardW = 204f;
        public const float CardH = 178f;
        public const float GapX = 20f;
        public const float GapY = 16f;

        const float BasePanelH = 856f;
        const float HairCardW = 222f;
        const float HairCardH = 200f;
        const float HairGapX = 16f;
        const float HairGapY = 14f;

        public static readonly ItemSlot[] TabOrder =
        {
            ItemSlot.Dress, ItemSlot.Hair, ItemSlot.Wings,
        };

        static readonly string[] TabNames = { "裙子", "发型", "翅膀" };
        static readonly Color Cocoa = new Color32(0x4E, 0x2E, 0x2B, 0xFF);

        public Image backdrop;
        public RectTransform topBar;
        public Button backButton;
        public Text starLabel;
        public RectTransform dollSlot;
        public Image panel;
        public Image[] tabPills = new Image[3];
        public Text[] tabLabels = new Text[3];
        public Button[] tabButtons = new Button[3];
        public ScrollRect scroll;
        public RectTransform content;
        public Image[] faces = new Image[MaxSlots];
        public Image[] selected = new Image[MaxSlots];
        public Image[] icons = new Image[MaxSlots];
        public Button[] cardButtons = new Button[MaxSlots];
        UnityAction<int> cardHandler;
        public Button saveButton;
        public Text saveLabel;
        public Button stageButton;
        public Text stageLabel;
        public Button showcaseButton;
        public Text showcaseLabel;

        public Sprite cardSprite;
        public Sprite cardLockSprite;
        public Sprite lockIconSprite;

        // Phase 1 双排 3D 选发器（12 尊雕塑头模卡 + 7 颗高光泽发色糖珠）
        public RectTransform hairDualRoot;
        public ScrollRect hairGroupScroll;
        public RectTransform hairGroupContent;
        public Image[] hairGroupFaces;
        public Image[] hairGroupSelected;
        public Image[] hairGroupIcons;
        public Text[] hairGroupNames;
        public Image[] hairGroupLocks;
        public Button[] hairGroupButtons;

        public Button[] hairBeadButtons;
        public Image[] hairBeadRings;
        public Image[] hairBeadRims;
        public Image[] hairBeadFills;
        public Image[] hairBeadGlosses;
        public Image[] hairBeadLocks;
        public Text[] hairBeadLabels;

        RectTransform emptyHintRoot;
        Text emptyHintLabel;
        RectTransform drawerInner;
        float currentBottomPad;

        public static DressUpHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("DressUpScreen", typeof(RectTransform), typeof(DressUpHud));
            go.transform.SetParent(parent, false);
            Stretch((RectTransform)go.transform);
            var hud = go.GetComponent<DressUpHud>();
            hud.BuildChildren(db);
            return hud;
        }

        public float DrawerBottomPad => currentBottomPad;
        public RectTransform DrawerInner => drawerInner != null ? drawerInner : (panel != null ? panel.rectTransform : null);

        void BuildChildren(GameDatabase db)
        {
            // 保留 backdrop 引用（默认隐藏以透出 Mode B 真 3D 精品屋）
            backdrop = UiKit.Icon(transform, "Backdrop", db != null ? db.dressupBg : null,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 1920f));
            Stretch(backdrop.rectTransform);
            backdrop.preserveAspect = false;
            backdrop.raycastTarget = false;
            backdrop.gameObject.SetActive(false);

            // 3D 人偶展示区锚点（稳立于底部衣柜抽屉上方）
            dollSlot = UiKit.Rect(transform, "DollSlot", new Vector2(0.5f, 0f),
                new Vector2(0f, 920f + 380f), new Vector2(620f, 778f));

            // 底部 45% 紫色 3D 抽屉
            currentBottomPad = Mathf.Max(0f, ScreenFit.BottomPad * 0.72f);
            float panelH = BasePanelH + currentBottomPad;
            panel = Ui3DKits.MakeCreamCard(transform, "Panel", new Vector2(0.5f, 0f),
                new Vector2(0f, panelH * 0.5f - 18f), new Vector2(1064f, panelH + 36f), slotStyle: false);
            Ui3DKits.ApplySprite(panel, "lobby_panel", panel.rectTransform.sizeDelta);
            panel.raycastTarget = true;
            Ui3DKits.AddSoftShadow(panel, new Vector2(0f, 8f), new Color(0.28f, 0.14f, 0.18f, 0.24f));

            // 内部布局锚点容器（自动上移 currentBottomPad，安全避让底部 Home Indicator）
            drawerInner = UiKit.Rect(panel.transform, "DrawerInner", new Vector2(0.5f, 0f),
                new Vector2(0f, currentBottomPad + 18f + BasePanelH * 0.5f), new Vector2(1040f, BasePanelH));

            // 顶部小装饰拉手条（暖橡木焦糖色）
            Image handle = UiKit.Slice(drawerInner, "Handle", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(118f, 10f),
                new Color32(0xD8, 0xAD, 0x7A, 0xFF));
            handle.raycastTarget = false;

            // 1. 三枚3D 分类分段胶囊（裙子 / 发型 / 翅膀）
            tabPills = new Image[3];
            tabLabels = new Text[3];
            tabButtons = new Button[3];
            const float tabY = 782f - BasePanelH * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * 320f;
                Button tabBtn = Ui3DKits.MakeJellyButton(drawerInner, "Tab_" + i, "atelier_tab_track",
                    TabNames[i], new Vector2(0.5f, 0.5f), new Vector2(x, tabY),
                    new Vector2(298f, 88f), 36, Cocoa, outlineText: false, pressedScale: 0.94f);
                Ui3DKits.AddSoftShadow(tabBtn.targetGraphic, new Vector2(0f, -4f));
                tabButtons[i] = tabBtn;
                tabPills[i] = tabBtn.targetGraphic as Image;
                tabLabels[i] = tabBtn.GetComponentInChildren<Text>();
            }

            // 2. 常规 4 列滚动网格（裙子 120 件 / 翅膀 24 件）
            const float viewBottom = 134f;
            const float viewTop = 726f;
            float viewW = Columns * CardW + (Columns - 1) * GapX + 28f;

            var vpGo = new GameObject("Shelf", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(drawerInner, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = new Vector2(0.5f, 0f);
            vp.anchorMax = new Vector2(0.5f, 0f);
            vp.pivot = new Vector2(0.5f, 0f);
            vp.sizeDelta = new Vector2(viewW, viewTop - viewBottom);
            vp.anchoredPosition = new Vector2(0f, viewBottom);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            content = UiKit.Rect(vp, "Cards", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(viewW, 0f));
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 32f;

            cardSprite = Ui3DKits.GetSprite("lobby_slot", false) ?? (db != null ? db.dressupCard : null);
            cardLockSprite = cardSprite;
            lockIconSprite = Resources.Load<Sprite>("Dress3D/Board25D/prop_gold_lock")
                ?? (db != null && db.gameLock != null ? db.gameLock : (db != null ? db.iconLock : null));
            faces = new Image[0];
            selected = new Image[0];
            icons = new Image[0];
            cardButtons = new Button[0];
            EnsureCards(16);
            LayoutCards(12);
            BuildEmptyHint(vp);

            // 3. 旗舰【双排 3D 选发器】（仅在发型页签显示：上排已拥有 3D 头模 + 下排 7 颗发色糖珠）
            BuildHairDualSelector(viewBottom, viewTop);

            // 4. 底部3D 保存 / 获取途径 CTA
            saveButton = Ui3DKits.MakeJellyButton(drawerInner, "Save", "lobby_lime", "保存搭配",
                new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(540f, 114f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.93f);
            Ui3DKits.AddSoftShadow(saveButton.targetGraphic, new Vector2(0f, -6f));
            saveButton.gameObject.AddComponent<Ui3DBreathe>();
            saveLabel = saveButton.GetComponentInChildren<Text>();
            if (saveLabel != null)
            {
                saveLabel.resizeTextForBestFit = true;
                saveLabel.resizeTextMinSize = Ui3DKits.T4;
                saveLabel.resizeTextMaxSize = Ui3DKits.T1;
                Ui3DKits.AddSoftShadow(saveLabel, new Vector2(0f, -2.5f), Ui3DKits.CocoaShadow);
            }

            // 5. 顶栏（严格左上排布：返回钮 + 星级胶囊 <= 420px，右侧 60% 完整留白给微信胶囊！）
            topBar = UiKit.Stretch(transform, "TopBar");
            backButton = Ui3DKits.MakeJellyButton(topBar, "Back", "lobby_blue", "返回",
                new Vector2(0f, 1f), new Vector2(103f, -58f), new Vector2(166f, 82f), 34, Color.white);

            Image starPill = Ui3DKits.MakeHudPill(topBar, "StarChip", new Vector2(0f, 1f),
                new Vector2(314f, -58f), new Vector2(226f, 78f), "lobby_star",
                "0", Ui3DKits.T2, out starLabel, out _, Ui3DKits.HudInk, "hud_currency_tray");
            Ui3DKits.AddSoftShadow(starPill, new Vector2(0f, -5f), new Color(0.28f, 0.22f, 0.16f, 0.26f));

            EnsureTopExtras(db);
            ShowTab(ItemSlot.Dress);
        }

        void BuildHairDualSelector(float viewBottom, float viewTop)
        {
            float totalH = viewTop - viewBottom;
            hairDualRoot = UiKit.Rect(drawerInner, "HairDualRoot", new Vector2(0.5f, 0f),
                new Vector2(0f, viewBottom + totalH * 0.5f), new Vector2(996f, totalH));

            // 下排：7 颗 3D 高光泽糖果发色珠托盘（150px 高，固定停靠底边，零毫秒换发色）
            const float beadBarH = 148f;
            Image beadBar = Ui3DKits.MakeCreamCard(hairDualRoot, "HairBeadBar", new Vector2(0.5f, 0f),
                new Vector2(0f, beadBarH * 0.5f), new Vector2(986f, beadBarH), slotStyle: false);
            Ui3DKits.ApplySprite(beadBar, "lobby_slot", beadBar.rectTransform.sizeDelta);
            beadBar.raycastTarget = true;
            Ui3DKits.AddSoftShadow(beadBar, new Vector2(0f, -4f));

            Image beadWell = UiKit.Slice(beadBar.transform, "BeadWell", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(948f, 118f),
                Color.clear);
            beadWell.raycastTarget = false;

            int beadCount = WardrobeStyleCatalog.HairBeads.Length;
            hairBeadButtons = new Button[beadCount];
            hairBeadRings = new Image[beadCount];
            hairBeadRims = new Image[beadCount];
            hairBeadFills = new Image[beadCount];
            hairBeadGlosses = new Image[beadCount];
            hairBeadLocks = new Image[beadCount];
            hairBeadLabels = new Text[beadCount];

            const float beadPitch = 132f;
            for (int b = 0; b < beadCount; b++)
            {
                var bead = WardrobeStyleCatalog.HairBeads[b];
                float x = (b - (beadCount - 1) * 0.5f) * beadPitch;
                Button btn = Ui3DKits.MakeColorBead(beadBar.transform, "Bead_" + b,
                    new Vector2(0.5f, 0.5f), new Vector2(x, 20f), 66f, bead.swatchColor,
                    out Image ring, out Image fill, out Image lockImg);
                Text lbl = Ui3DKits.MakeText(beadBar.transform, "BeadName_" + b, bead.displayName,
                    new Vector2(0.5f, 0f), new Vector2(x, 32f), new Vector2(124f, 36f),
                    Ui3DKits.T4, Cocoa, TextAnchor.MiddleCenter, withOutline: false);
                hairBeadButtons[b] = btn;
                hairBeadRings[b] = ring;
                Transform rimT = btn.transform.Find("Rim");
                hairBeadRims[b] = rimT != null ? rimT.GetComponent<Image>() : null;
                hairBeadFills[b] = fill;
                Transform glossT = btn.transform.Find("Gloss");
                hairBeadGlosses[b] = glossT != null ? glossT.GetComponent<Image>() : null;
                hairBeadLocks[b] = lockImg;
                hairBeadLabels[b] = lbl;
            }

            // 上排：12 尊雕塑 3D 头模画廊（4 列 × 3 排，可流畅上下滑选）
            float groupVpH = totalH - beadBarH - 12f;
            float groupVpW = Columns * HairCardW + (Columns - 1) * HairGapX + 24f;
            var vpGo = new GameObject("HairGroups", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(hairDualRoot, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = new Vector2(0.5f, 1f);
            vp.anchorMax = new Vector2(0.5f, 1f);
            vp.pivot = new Vector2(0.5f, 1f);
            vp.anchoredPosition = Vector2.zero;
            vp.sizeDelta = new Vector2(groupVpW, groupVpH);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            int groupCount = WardrobeStyleCatalog.HairGroups.Length;
            int rows = Mathf.CeilToInt(groupCount / (float)Columns);
            float contentH = 18f + rows * HairCardH + (rows - 1) * HairGapY;
            hairGroupContent = UiKit.Rect(vp, "GroupCards", new Vector2(0.5f, 1f), Vector2.zero,
                new Vector2(groupVpW, contentH));
            hairGroupContent.pivot = new Vector2(0.5f, 1f);
            hairGroupContent.anchoredPosition = Vector2.zero;

            hairGroupScroll = vpGo.GetComponent<ScrollRect>();
            hairGroupScroll.content = hairGroupContent;
            hairGroupScroll.viewport = vp;
            hairGroupScroll.horizontal = false;
            hairGroupScroll.vertical = true;
            hairGroupScroll.movementType = ScrollRect.MovementType.Elastic;
            hairGroupScroll.scrollSensitivity = 32f;

            hairGroupFaces = new Image[groupCount];
            hairGroupSelected = new Image[groupCount];
            hairGroupIcons = new Image[groupCount];
            hairGroupNames = new Text[groupCount];
            hairGroupLocks = new Image[groupCount];
            hairGroupButtons = new Button[groupCount];

            for (int g = 0; g < groupCount; g++)
            {
                int col = g % Columns;
                int row = g / Columns;
                float x = (col - (Columns - 1) * 0.5f) * (HairCardW + HairGapX);
                float y = -8f - HairCardH * 0.5f - row * (HairCardH + HairGapY);

                RectTransform cell = UiKit.Rect(hairGroupContent, "Head_" + g, new Vector2(0.5f, 1f),
                    new Vector2(x, y), new Vector2(HairCardW, HairCardH));
                var hit = cell.gameObject.AddComponent<Image>();
                hit.color = new Color(1f, 1f, 1f, 0f);
                hit.raycastTarget = true;

                // 选中耀金光晕外框
                Image sel = UiKit.Rect(cell, "Selected", new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(HairCardW + 10f, HairCardH + 10f)).gameObject.AddComponent<Image>();
                sel.raycastTarget = false;
                Ui3DKits.ApplySprite(sel, "lobby_gold", new Vector2(HairCardW + 10f, HairCardH + 10f),
                    null, preserveAspect: false);
                sel.gameObject.SetActive(false);
                hairGroupSelected[g] = sel;

                Image face = Ui3DKits.MakeCreamCard(cell, "Face", new Vector2(0.5f, 0.5f), Vector2.zero,
                    new Vector2(HairCardW, HairCardH), slotStyle: true);
                Ui3DKits.ApplySprite(face, "lobby_slot", face.rectTransform.sizeDelta);
                face.raycastTarget = false;
                hairGroupFaces[g] = face;

                Image ico = UiKit.Icon(cell, "Icon", null, new Vector2(0.5f, 0.5f), new Vector2(0f, 24f),
                    new Vector2(122f, 122f));
                ico.preserveAspect = true;
                ico.raycastTarget = false;
                hairGroupIcons[g] = ico;

                Text nameLbl = Ui3DKits.MakeText(cell, "Name", WardrobeStyleCatalog.HairGroups[g].displayName,
                    new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(HairCardW - 26f, 36f),
                    Ui3DKits.T4, Cocoa, TextAnchor.MiddleCenter, withOutline: false);
                nameLbl.resizeTextForBestFit = true;
                nameLbl.resizeTextMinSize = Ui3DKits.MinFontSize;
                nameLbl.resizeTextMaxSize = Ui3DKits.T4;
                hairGroupNames[g] = nameLbl;

                Image lockImg = UiKit.Icon(cell, "Lock", lockIconSprite ?? Ui3DKits.FallbackCircle,
                    new Vector2(1f, 1f), new Vector2(-28f, -28f), new Vector2(36f, 36f));
                lockImg.preserveAspect = true;
                lockImg.raycastTarget = false;
                lockImg.gameObject.SetActive(false);
                hairGroupLocks[g] = lockImg;

                Button btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                Ui3DPressSquish.Attach(btn, 0.93f);
                hairGroupButtons[g] = btn;
            }

            hairDualRoot.gameObject.SetActive(false);
        }

        public void ApplyResponsiveChrome()
        {
            currentBottomPad = Mathf.Max(0f, ScreenFit.BottomPad * 0.72f);
            float panelH = BasePanelH + currentBottomPad;
            if (panel != null)
            {
                panel.rectTransform.anchoredPosition = new Vector2(0f, panelH * 0.5f - 18f);
                panel.rectTransform.sizeDelta = new Vector2(1064f, panelH + 36f);
            }
            if (drawerInner != null)
                drawerInner.anchoredPosition = new Vector2(0f, currentBottomPad + 18f + BasePanelH * 0.5f);
            if (dollSlot != null)
                dollSlot.anchoredPosition = new Vector2(0f, panelH + 360f);
        }

        public void SetHairDualMode(bool active)
        {
            if (scroll != null)
                scroll.gameObject.SetActive(!active);
            if (hairDualRoot != null)
                hairDualRoot.gameObject.SetActive(active);
        }

        public void WireHairDual(UnityAction<int> onHeadGroup, UnityAction<int> onColorBead)
        {
            if (hairGroupButtons != null)
            {
                for (int i = 0; i < hairGroupButtons.Length; i++)
                {
                    int idx = i;
                    Sfx.BindSilent(hairGroupButtons[i], () => onHeadGroup?.Invoke(idx));
                }
            }
            if (hairBeadButtons != null)
            {
                for (int i = 0; i < hairBeadButtons.Length; i++)
                {
                    int idx = i;
                    Sfx.BindSilent(hairBeadButtons[i], () => onColorBead?.Invoke(idx));
                }
            }
        }

        void BuildEmptyHint(RectTransform parent)
        {
            emptyHintRoot = UiKit.Rect(parent, "EmptyHint", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 12f), new Vector2(760f, 260f));
            Image card = Ui3DKits.MakeCreamCard(emptyHintRoot, "Box", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(740f, 248f), slotStyle: false);
            Ui3DKits.ApplySprite(card, "atelier_card", card.rectTransform.sizeDelta);
            card.color = new Color32(0xFF, 0xF9, 0xF0, 0xF5);
            card.raycastTarget = false;

            Sprite giftSp = Ui3DKits.GetSprite("berry_gift", false);
            if (giftSp != null)
            {
                Image ico = UiKit.Icon(card.transform, "Icon", giftSp, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 52f), new Vector2(82f, 82f));
                ico.preserveAspect = true;
                ico.raycastTarget = false;
            }

            emptyHintLabel = Ui3DKits.MakeText(card.transform, "Text",
                "暂未收集到该类装扮\n闯关获得图纸，去工坊制作解锁",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -44f), new Vector2(680f, 96f),
                Ui3DKits.T3, Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            emptyHintLabel.lineSpacing = 1.22f;
            emptyHintLabel.raycastTarget = false;
            emptyHintRoot.gameObject.SetActive(false);
        }

        public void SetEmptyHint(bool show, string message = null)
        {
            if (emptyHintRoot == null) return;
            emptyHintRoot.gameObject.SetActive(show);
            if (show && emptyHintLabel != null && !string.IsNullOrEmpty(message))
                emptyHintLabel.text = message;
            if (show) emptyHintRoot.SetAsLastSibling();
        }

        public void LayoutHairGroups(int visibleCount)
        {
            if (hairGroupContent == null || hairGroupFaces == null) return;
            int count = Mathf.Clamp(visibleCount, 0, hairGroupFaces.Length);
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)Columns));
            float contentH = 18f + rows * HairCardH + (rows - 1) * HairGapY;
            hairGroupContent.sizeDelta = new Vector2(hairGroupContent.sizeDelta.x, contentH);
            hairGroupContent.anchoredPosition = Vector2.zero;
            for (int g = 0; g < hairGroupFaces.Length; g++)
            {
                if (hairGroupFaces[g] != null)
                    hairGroupFaces[g].transform.parent.gameObject.SetActive(g < count);
            }
        }

        public void PaintHairGroup(int slotIndex, Sprite immediateFallback, string headModelId,
            bool isArtCdn, string displayName, bool anyUnlocked, bool isSelected)
        {
            if (hairGroupFaces == null || slotIndex < 0 || slotIndex >= hairGroupFaces.Length) return;
            hairGroupFaces[slotIndex].transform.parent.gameObject.SetActive(true);
            if (hairGroupSelected[slotIndex] != null)
                hairGroupSelected[slotIndex].gameObject.SetActive(isSelected);
            if (hairGroupFaces[slotIndex] != null)
                hairGroupFaces[slotIndex].color = isSelected
                    ? new Color32(0xFF, 0xF5, 0xB4, 0xFF)
                    : (anyUnlocked ? Color.white : new Color(0.92f, 0.89f, 0.92f, 0.92f));
            if (hairGroupNames[slotIndex] != null)
            {
                hairGroupNames[slotIndex].text = displayName;
                hairGroupNames[slotIndex].color = anyUnlocked || isSelected ? Cocoa : Ui3DKits.CocoaMuted;
            }
            if (hairGroupLocks[slotIndex] != null)
                hairGroupLocks[slotIndex].gameObject.SetActive(!anyUnlocked);

            Image ico = hairGroupIcons[slotIndex];
            if (ico != null)
            {
                ico.enabled = true;
                ico.color = anyUnlocked
                    ? Color.white
                    : (isSelected ? new Color(0.95f, 0.93f, 0.97f, 0.95f) : PreviewTint);
                ArtPackLoader.BindHeadIcon(ico, headModelId, immediateFallback);
            }
        }

        static readonly Color LockedBeadFill = new Color32(0xB8, 0xAC, 0xA4, 0xFF);
        static readonly Color LockedBeadRim = new Color32(0xDF, 0xD4, 0xCA, 0xFF);
        static readonly Color LockedBeadLabel = new Color32(0x9A, 0x86, 0x7C, 0xFF);

        public void PaintHairBead(int beadIndex, bool unlocked, bool isSelected)
        {
            if (hairBeadRings == null || beadIndex < 0 || beadIndex >= hairBeadRings.Length) return;
            bool active = unlocked && isSelected;
            if (hairBeadRings[beadIndex] != null)
                hairBeadRings[beadIndex].gameObject.SetActive(active);
            if (hairBeadFills != null && beadIndex < hairBeadFills.Length && hairBeadFills[beadIndex] != null)
            {
                Color realColor = beadIndex < WardrobeStyleCatalog.HairBeads.Length
                    ? WardrobeStyleCatalog.HairBeads[beadIndex].swatchColor
                    : Color.white;
                hairBeadFills[beadIndex].color = unlocked ? realColor : LockedBeadFill;
            }
            if (hairBeadRims != null && beadIndex < hairBeadRims.Length && hairBeadRims[beadIndex] != null)
                hairBeadRims[beadIndex].color = unlocked ? Ui3DKits.CreamLight : LockedBeadRim;
            if (hairBeadGlosses != null && beadIndex < hairBeadGlosses.Length && hairBeadGlosses[beadIndex] != null)
                hairBeadGlosses[beadIndex].color = new Color(1f, 1f, 1f, unlocked ? 0.55f : 0.22f);
            if (hairBeadLocks[beadIndex] != null)
                hairBeadLocks[beadIndex].gameObject.SetActive(!unlocked);
            if (hairBeadLabels[beadIndex] != null)
                hairBeadLabels[beadIndex].color = active
                    ? new Color32(0xB8, 0x2A, 0x5A, 0xFF)
                    : (unlocked ? Cocoa : LockedBeadLabel);
            if (hairBeadButtons[beadIndex] != null)
            {
                hairBeadButtons[beadIndex].interactable = unlocked;
                var squish = hairBeadButtons[beadIndex].GetComponent<Ui3DPressSquish>();
                if (squish != null) squish.RestScale = active ? 1.10f : 1f;
            }
        }

        public void EnsureTopExtras(GameDatabase db)
        {
            if (lockIconSprite == null && db != null)
                lockIconSprite = Resources.Load<Sprite>("Dress3D/Board25D/prop_gold_lock")
                    ?? (db.gameLock != null ? db.gameLock : db.iconLock);
            if (saveLabel == null && saveButton != null)
                saveLabel = saveButton.GetComponentInChildren<Text>();

            Transform host = topBar != null ? (Transform)topBar : transform;
            if (stageButton == null)
            {
                Transform existing = host.Find("StageBtn");
                if (existing != null) stageButton = existing.GetComponent<Button>();
                if (stageButton == null)
                {
                    // 次排左：高光泽耀金「换舞台」（避让顶部返回与星级胶囊）
                    stageButton = Ui3DKits.MakeJellyButton(host, "StageBtn", "lobby_gold", "舞台·秀台",
                        new Vector2(0f, 1f), new Vector2(138f, -152f), new Vector2(228f, 72f),
                        Ui3DKits.T4, Color.white, outlineText: true, pressedScale: 0.92f);
                    Ui3DKits.AddSoftShadow(stageButton.targetGraphic, new Vector2(0f, -5f));
                    stageLabel = stageButton.GetComponentInChildren<Text>();
                    if (stageLabel != null)
                    {
                        stageLabel.resizeTextForBestFit = true;
                        stageLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
                        stageLabel.resizeTextMaxSize = Ui3DKits.T4;
                    }
                }
            }
            if (stageLabel == null && stageButton != null)
                stageLabel = stageButton.GetComponentInChildren<Text>();

            if (showcaseButton == null)
            {
                Transform existing = host.Find("ShowcaseBtn");
                if (existing != null) showcaseButton = existing.GetComponent<Button>();
                if (showcaseButton == null)
                {
                    // 次排右：高光泽玫瑰粉「拍大片」（位于微信胶囊正下方安全位 y = -152）
                    showcaseButton = Ui3DKits.MakeJellyButton(host, "ShowcaseBtn", "lobby_pink", "拍大片",
                        new Vector2(1f, 1f), new Vector2(-132f, -152f), new Vector2(216f, 72f),
                        Ui3DKits.T3, Color.white, outlineText: true, pressedScale: 0.92f);
                    Ui3DKits.AddSoftShadow(showcaseButton.targetGraphic, new Vector2(0f, -5f));
                    showcaseLabel = showcaseButton.GetComponentInChildren<Text>();
                }
            }
            if (showcaseLabel == null && showcaseButton != null)
                showcaseLabel = showcaseButton.GetComponentInChildren<Text>();
        }

        public void SetShowcaseBadge(bool showDot)
        {
            if (showcaseButton == null) return;
            Ui3DKits.ApplyBadge(showcaseButton.transform, showDot, showDot ? "送礼" : null,
                new Vector2(82f, 34f));
        }

        public void SetSaveJelly(string text, string spriteKey, float width, int fontSize, bool darkInk = false)
        {
            if (saveButton == null) return;
            if (saveLabel == null)
                saveLabel = saveButton.GetComponentInChildren<Text>();
            RectTransform rt = saveButton.transform as RectTransform;
            if (rt != null)
                rt.sizeDelta = new Vector2(width, 114f);
            Image img = saveButton.targetGraphic as Image;
            if (img != null)
                Ui3DKits.ApplySprite(img, spriteKey, new Vector2(width, 114f), null, preserveAspect: false);
            if (saveLabel != null)
            {
                saveLabel.text = text;
                saveLabel.fontSize = Mathf.Max(Ui3DKits.MinFontSize, fontSize);
                saveLabel.fontStyle = FontStyle.Normal;
                saveLabel.color = darkInk ? Cocoa : Color.white;
                Ui3DKits.StripLegacyTextEffects(saveLabel);
                var fx = saveLabel.GetComponent<CrispCandyText>();
                if (!darkInk)
                {
                    Ui3DKits.ResolveCandyTextStyle(spriteKey, out Color st, out Color gb);
                    float r = Mathf.Clamp(saveLabel.fontSize * 0.068f, 2.1f, 3.5f);
                    Ui3DKits.ApplyCandyText(saveLabel, st, r,
                        useGradient: true, topColor: Color.white, bottomColor: gb,
                        bottomLip: 1.14f, shadowAlpha: 0.24f);
                }
                else if (fx != null)
                {
                    fx.enabled = false;
                }
                saveLabel.rectTransform.sizeDelta = new Vector2(width - 42f, 74f);
                saveLabel.resizeTextForBestFit = true;
                saveLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
                saveLabel.resizeTextMaxSize = Mathf.Max(Ui3DKits.MinFontSize, fontSize);
            }
        }

        public void SetSaveCaption(string text, Sprite pill, float width, int fontSize, bool darkInk = false)
        {
            string key = darkInk ? "lobby_blue" : "lobby_lime";
            SetSaveJelly(text, key, width, fontSize, darkInk: false);
        }

        public int SlotCount => faces == null ? 0 : faces.Length;

        public void LayoutCards(int count)
        {
            if (content == null) return;
            EnsureCards(count);
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)Columns));
            content.sizeDelta = new Vector2(content.sizeDelta.x, 22f + rows * CardH + (rows - 1) * GapY);
            content.anchoredPosition = Vector2.zero;
        }

        void EnsureCards(int count)
        {
            count = Mathf.Clamp(count, 0, MaxSlots);
            if (faces != null && count <= faces.Length) return;
            int old = faces == null ? 0 : faces.Length;
            System.Array.Resize(ref faces, count);
            System.Array.Resize(ref selected, count);
            System.Array.Resize(ref icons, count);
            System.Array.Resize(ref cardButtons, count);
            for (int i = old; i < count; i++)
                CreateCard(i);
            if (cardHandler != null)
                BindCards();
        }

        void CreateCard(int i)
        {
            int col = i % Columns;
            int row = i / Columns;
            float x = (col - (Columns - 1) * 0.5f) * (CardW + GapX);
            float y = -10f - CardH * 0.5f - row * (CardH + GapY);
            RectTransform cell = UiKit.Rect(content, "Card_" + i, new Vector2(0.5f, 1f),
                new Vector2(x, y), new Vector2(CardW, CardH));
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            // 选中耀金光晕外框
            selected[i] = UiKit.Rect(cell, "Selected", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CardW + 10f, CardH + 10f)).gameObject.AddComponent<Image>();
            selected[i].raycastTarget = false;
            Ui3DKits.ApplySprite(selected[i], "lobby_gold", new Vector2(CardW + 10f, CardH + 10f),
                null, preserveAspect: false);
            selected[i].gameObject.SetActive(false);

            faces[i] = Ui3DKits.MakeCreamCard(cell, "Face", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CardW, CardH), slotStyle: true);
            Ui3DKits.ApplySprite(faces[i], "lobby_slot", faces[i].rectTransform.sizeDelta);
            faces[i].raycastTarget = false;

            icons[i] = UiKit.Icon(cell, "Icon", null, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f),
                new Vector2(CardW - 34f, CardH - 16f));
            icons[i].preserveAspect = true;
            icons[i].raycastTarget = false;

            var btn = cell.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            Ui3DPressSquish.Attach(btn, 0.93f);
            cardButtons[i] = btn;
        }

        public void ShowTab(ItemSlot slot)
        {
            for (int i = 0; i < tabPills.Length; i++)
            {
                bool on = TabOrder[i] == slot;
                if (tabPills[i] != null)
                {
                    Ui3DKits.ApplySprite(tabPills[i], on ? "lobby_pink" : "atelier_tab_track",
                        new Vector2(298f, 88f), null, preserveAspect: false);
                }
                if (tabLabels[i] != null)
                {
                    tabLabels[i].color = on ? Color.white : Cocoa;
                    Ui3DKits.StripLegacyTextEffects(tabLabels[i]);
                    var fx = tabLabels[i].GetComponent<CrispCandyText>();
                    if (on)
                    {
                        Ui3DKits.ApplyCandyText(tabLabels[i], Ui3DKits.StrokeBerry, 2.3f,
                            useGradient: true, topColor: Color.white, bottomColor: new Color32(0xFF, 0xF1, 0xE2, 0xFF),
                            bottomLip: 1.08f, shadowAlpha: 0.22f);
                    }
                    else if (fx != null)
                    {
                        fx.enabled = false;
                    }
                }
            }
        }

        /// <summary>Phase 1 零白闪多源卡片绘制（自动兼容 Starter 与 Wave-2 ArtCdn 棚拍图）。</summary>
        static readonly Color PreviewTint = new Color32(236, 226, 218, 228);

        public void PaintCardItem(int index, ItemDef item, bool unlocked, bool activeMark, bool empty)
        {
            if (faces == null || index < 0 || index >= faces.Length || faces[index] == null) return;
            GameObject cell = faces[index].transform.parent.gameObject;
            if (empty || item == null)
            {
                cell.SetActive(false);
                return;
            }

            cell.SetActive(true);
            faces[index].enabled = true;
            faces[index].color = activeMark
                ? new Color32(0xFF, 0xF5, 0xB4, 0xFF)
                : (unlocked ? Color.white : new Color(0.92f, 0.89f, 0.92f, 0.92f));
            selected[index].gameObject.SetActive(activeMark);
            icons[index].rectTransform.localScale = Vector3.one * (activeMark ? 1.08f : 1f);

            icons[index].enabled = true;
            Color stateTint = unlocked
                ? Color.white
                : (activeMark ? new Color(0.94f, 0.91f, 0.96f, 0.95f) : PreviewTint);
            WardrobeStyleCatalog.BindItemIconZeroFlash(icons[index], item, stateTint);

            ApplyLockBadge(cell.transform, !unlocked);
        }

        public void PaintCard(int index, Sprite icon, bool unlocked, bool activeMark, bool empty)
        {
            if (faces == null || index < 0 || index >= faces.Length || faces[index] == null) return;
            GameObject cell = faces[index].transform.parent.gameObject;
            if (empty)
            {
                cell.SetActive(false);
                return;
            }

            cell.SetActive(true);
            faces[index].enabled = true;
            faces[index].color = activeMark
                ? new Color32(0xFF, 0xF5, 0xB4, 0xFF)
                : (unlocked ? Color.white : new Color(0.92f, 0.89f, 0.92f, 0.92f));
            selected[index].gameObject.SetActive(activeMark);
            icons[index].rectTransform.localScale = Vector3.one * (activeMark ? 1.08f : 1f);
            icons[index].enabled = icon != null;
            icons[index].sprite = icon;
            icons[index].color = unlocked
                ? Color.white
                : (activeMark ? new Color(0.94f, 0.91f, 0.96f, 0.95f) : PreviewTint);

            ApplyLockBadge(cell.transform, !unlocked);
        }

        void ApplyLockBadge(Transform cell, bool locked)
        {
            Transform lockT = cell.Find("LockBadge");
            if (!locked)
            {
                if (lockT != null) lockT.gameObject.SetActive(false);
                return;
            }
            Image lockImg = lockT != null ? lockT.GetComponent<Image>() : null;
            if (lockImg == null)
            {
                Sprite ls = lockIconSprite != null ? lockIconSprite : Ui3DKits.FallbackCircle;
                lockImg = UiKit.Icon(cell, "LockBadge", ls, new Vector2(1f, 0f),
                    new Vector2(-30f, 32f), new Vector2(52f, 52f));
                lockImg.preserveAspect = true;
                lockImg.raycastTarget = false;
            }
            lockImg.gameObject.SetActive(true);
            lockImg.transform.SetAsLastSibling();
        }

        public void Wire(UnityAction onBack, UnityAction onSave, UnityAction<ItemSlot> onTab,
            UnityAction<int> onCard)
        {
            Sfx.BindClick(backButton, onBack);
            Sfx.BindClick(saveButton, onSave);
            for (int i = 0; i < tabButtons.Length; i++)
            {
                ItemSlot slot = TabOrder[i];
                Sfx.BindClick(tabButtons[i], () => onTab?.Invoke(slot));
            }
            cardHandler = onCard;
            BindCards();
        }

        void BindCards()
        {
            for (int i = 0; i < cardButtons.Length; i++)
            {
                int index = i;
                Sfx.BindSilent(cardButtons[i], () => cardHandler?.Invoke(index));
            }
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
