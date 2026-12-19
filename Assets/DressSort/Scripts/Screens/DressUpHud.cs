using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 装扮抽屉。裙子和翅膀每行四件，发型每行三张带配色名称的独立卡片。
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
        const int HairColumns = 3;
        const float HairCardW = 280f, HairCardH = 268f;

        public static readonly ItemSlot[] TabOrder =
        {
            ItemSlot.Dress, ItemSlot.Hair, ItemSlot.Wings, ItemSlot.Shoes, ItemSlot.Headwear,
        };

        static readonly string[] TabNames = { "裙子", "发型·发色", "翅膀", "鞋子", "头饰" };
        static readonly Color Cocoa = Ui3DKits.HudInk;

        public RectTransform topBar;
        public Button backButton;
        public RectTransform dollSlot;
        public Image panel;
        public Image[] tabPills = new Image[TabOrder.Length];
        public Text[] tabLabels = new Text[TabOrder.Length];
        public Button[] tabButtons = new Button[TabOrder.Length];
        public ScrollRect scroll;
        public RectTransform content;
        public Image[] faces = new Image[MaxSlots];
        public Image[] selected = new Image[MaxSlots];
        public Image[] icons = new Image[MaxSlots];
        public Button[] cardButtons = new Button[MaxSlots];
        Image[] wornMarks = System.Array.Empty<Image>();
        UnityAction<int> cardHandler;
        public Button saveButton;
        public Text saveLabel;

        public Sprite cardSprite;
        public Sprite cardLockSprite;
        public Sprite lockIconSprite;

        sealed class HairLabel
        {
            public RectTransform root;
            public Text style, color;
            public Image swatch;
        }

        readonly HairLabel[] hairLabels = new HairLabel[MaxSlots];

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
                new Color32(0x97, 0xAE, 0xFE, 0xFF));
            handle.raycastTarget = false;

            // 1. 三枚3D 分类分段胶囊（裙子 / 发型 / 翅膀）
            tabPills = new Image[TabOrder.Length];
            tabLabels = new Text[TabOrder.Length];
            tabButtons = new Button[TabOrder.Length];
            const float tabY = 782f - BasePanelH * 0.5f;
            for (int i = 0; i < TabOrder.Length; i++)
            {
                float x = (i - 2f) * 197f;
                Button tabBtn = Ui3DKits.MakeJellyButton(drawerInner, "Tab_" + i, "atelier_tab_track",
                    TabNames[i], new Vector2(0.5f, 0.5f), new Vector2(x, tabY),
                    new Vector2(188f, 88f), i == 1 ? 29 : 36, Cocoa, outlineText: false, pressedScale: 0.94f);
                Ui3DKits.AddSoftShadow(tabBtn.targetGraphic, new Vector2(0f, -4f));
                tabButtons[i] = tabBtn;
                tabPills[i] = tabBtn.targetGraphic as Image;
                tabLabels[i] = tabBtn.GetComponentInChildren<Text>();
            }

            // 2. 共享滚动网格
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
            lockIconSprite = Ui3DKits.WardrobeLock
                ?? (db != null && db.gameLock != null ? db.gameLock : (db != null ? db.iconLock : null));
            faces = new Image[0];
            selected = new Image[0];
            icons = new Image[0];
            cardButtons = new Button[0];
            EnsureCards(16);
            LayoutCards(12);
            BuildEmptyHint(vp);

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

            topBar = UiKit.Stretch(transform, "TopBar");
            backButton = Ui3DKits.MakeJellyButton(topBar, "Back", "lobby_blue", "返回",
                new Vector2(0f, 1f), new Vector2(103f, -58f), new Vector2(166f, 82f), 34, Color.white);

            lockIconSprite = Ui3DKits.WardrobeLock ?? (db != null ? db.gameLock ?? db.iconLock : null);
            ShowTab(ItemSlot.Dress);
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

        void BuildEmptyHint(RectTransform parent)
        {
            emptyHintRoot = UiKit.Rect(parent, "EmptyHint", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 12f), new Vector2(760f, 260f));
            Image card = Ui3DKits.MakeCreamCard(emptyHintRoot, "Box", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(740f, 248f), slotStyle: false);
            Ui3DKits.ApplySprite(card, "atelier_card", card.rectTransform.sizeDelta);
            card.color = new Color32(0xF3, 0xF6, 0xFF, 0xF5);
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

        public void ShowNewHair(bool fresh)
        {
            Ui3DKits.ApplyBadge(tabButtons[1].transform, fresh, fresh ? "新" : null, new Vector2(80f, 27f));
        }

        public void LayoutCards(int count, bool hair = false)
        {
            if (content == null) return;
            count = Mathf.Clamp(count, 0, MaxSlots);
            EnsureCards(count);
            int columns = hair ? HairColumns : Columns;
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)columns));
            bool singleRow = hair && rows == 1;
            float width = hair ? HairCardW : CardW;
            float height = singleRow ? 340f : hair ? HairCardH : CardH;
            float padding = singleRow ? (scroll.viewport.sizeDelta.y - height) * .5f : 11f;
            scroll.StopMovement();
            content.sizeDelta = new Vector2(content.sizeDelta.x, padding * 2f + rows * height + (rows - 1) * GapY);
            content.anchoredPosition = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                var cell = (RectTransform)cardButtons[i].transform;
                float x = (i % columns - ((singleRow ? count : columns) - 1) * .5f) * (width + GapX);
                float y = -padding - height * .5f - i / columns * (height + GapY);
                cell.anchoredPosition = new Vector2(x, y);
                cell.sizeDelta = faces[i].rectTransform.sizeDelta = new Vector2(width, height);
                selected[i].rectTransform.sizeDelta = cell.sizeDelta + Vector2.one * 10f;
                icons[i].rectTransform.sizeDelta = Vector2.one * (hair ? height - 136f : CardH - 32f);
                icons[i].rectTransform.anchoredPosition = Vector2.up * (hair ? 45f : 3f);
                wornMarks[i].rectTransform.anchoredPosition = hair
                    ? new Vector2(width * .5f - 32f, height * .5f - 32f)
                    : new Vector2(CardW * .5f - 18f, -CardH * .5f + 21f);
                if (hair && hairLabels[i] == null) hairLabels[i] = BuildHairLabel(cell);
                if (hairLabels[i] != null) hairLabels[i].root.gameObject.SetActive(hair);
            }
        }

        static HairLabel BuildHairLabel(RectTransform cell)
        {
            var root = UiKit.Stretch(cell, "HairLabel");
            var bottom = new Vector2(.5f, 0f);
            var style = Ui3DKits.MakeText(root, "Style", "", bottom, Vector2.up * 92f,
                new Vector2(250f, 42f), 30, Cocoa);
            var rim = UiKit.Slice(root, "Rim", Ui3DKits.FallbackPill, bottom, Vector2.up * 47f,
                new Vector2(182f, 54f), Color.white);
            rim.raycastTarget = false;
            var center = Vector2.one * .5f;
            var swatch = UiKit.Slice(rim.transform, "Swatch", Ui3DKits.FallbackPill, center, Vector2.zero,
                new Vector2(174f, 46f), Color.white);
            swatch.raycastTarget = false;
            var color = Ui3DKits.MakeText(swatch.transform, "Color", "", center, Vector2.up,
                new Vector2(146f, 44f), 32, Color.white, withOutline: true, outlineColor: Cocoa);
            return new HairLabel { root = root, style = style, swatch = swatch, color = color };
        }

        void EnsureCards(int count)
        {
            count = Mathf.Clamp(count, 0, MaxSlots);
            if (faces != null && count <= faces.Length) return;
            int old = faces == null ? 0 : faces.Length;
            System.Array.Resize(ref faces, count);
            System.Array.Resize(ref selected, count);
            System.Array.Resize(ref wornMarks, count);
            System.Array.Resize(ref icons, count);
            System.Array.Resize(ref cardButtons, count);
            for (int i = old; i < count; i++)
                CreateCard(i);
            if (cardHandler != null)
                BindCards();
        }

        void CreateCard(int i)
        {
            RectTransform cell = UiKit.Rect(content, "Card_" + i, new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(CardW, CardH));
            var hit = cell.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            hit.raycastTarget = true;

            // 莓粉色选中边框
            selected[i] = UiKit.Rect(cell, "Selected", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CardW + 10f, CardH + 10f)).gameObject.AddComponent<Image>();
            selected[i].raycastTarget = false;
            Ui3DKits.ApplySprite(selected[i], "atelier_card", new Vector2(CardW + 10f, CardH + 10f),
                null, preserveAspect: false);
            selected[i].color = SelectionPink;
            selected[i].gameObject.SetActive(false);

            faces[i] = Ui3DKits.MakeCreamCard(cell, "Face", new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(CardW, CardH), slotStyle: true);
            Ui3DKits.ApplySprite(faces[i], "lobby_slot", faces[i].rectTransform.sizeDelta);
            faces[i].raycastTarget = false;

            icons[i] = UiKit.Icon(cell, "Icon", null, new Vector2(0.5f, 0.5f), new Vector2(0f, 3f),
                Vector2.one * (CardH - 32f));
            icons[i].preserveAspect = true;
            icons[i].raycastTarget = false;
            Ui3DKits.AddSoftShadow(icons[i], new Vector2(0, -3f), new Color(0.14f, 0.12f, 0.32f, .23f));
            var tick = UiKit.Icon(cell, "Worn", Ui3DKits.GetSprite("stage_done"), Vector2.one * .5f,
                new Vector2(CardW * .5f - 18f, -CardH * .5f + 21f), Vector2.one * 56f);
            tick.raycastTarget = false;
            tick.gameObject.SetActive(false);
            wornMarks[i] = tick;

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
                        new Vector2(188f, 88f), null, preserveAspect: false);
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
        static readonly Color SelectionPink = new Color32(255, 72, 143, 255);
        static readonly Color PreviewTint = new Color32(226, 230, 249, 228);

        public void PaintCardItem(int index, ItemDef item, bool unlocked, bool activeMark, bool empty, bool fresh = false)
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
                ? new Color32(0xFF, 0xF5, 0xFF, 0xFF)
                : (unlocked ? Color.white : new Color(0.92f, 0.89f, 0.92f, 0.92f));
            selected[index].gameObject.SetActive(activeMark);
            wornMarks[index].gameObject.SetActive(activeMark && unlocked);
            icons[index].rectTransform.localScale = Vector3.one * (activeMark ? 1.04f : 1f);

            icons[index].enabled = true;
            Color stateTint = unlocked
                ? Color.white
                : (activeMark ? new Color(0.94f, 0.91f, 0.96f, 0.95f) : PreviewTint);
            WardrobeStyleCatalog.BindItemIconZeroFlash(icons[index], item, stateTint);

            var label = hairLabels[index];
            if (label != null && item.slot == ItemSlot.Hair && WardrobeStyleCatalog.TryGetHairDye(item.id, out var dye))
            {
                label.style.text = WardrobeStyleCatalog.HairGroups[dye.groupIndex].displayName;
                label.color.text = WardrobeStyleCatalog.HairColorName(item, dye.beadIndex);
                label.swatch.color = dye.useOriginalTex ? WardrobeStyleCatalog.HairBeads[dye.beadIndex].swatchColor : dye.dyeMain;
                var size = faces[index].rectTransform.sizeDelta;
                Ui3DKits.ApplyBadge(label.root, fresh, fresh ? "新" : null,
                    new Vector2(46f - size.x * .5f, size.y * .5f - 30f));
            }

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
                ? new Color32(0xFF, 0xF5, 0xFF, 0xFF)
                : (unlocked ? Color.white : new Color(0.92f, 0.89f, 0.92f, 0.92f));
            selected[index].gameObject.SetActive(activeMark);
            wornMarks[index].gameObject.SetActive(activeMark && unlocked);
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
            Sfx.BindSilent(saveButton, onSave);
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
