using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 梦幻裁缝工坊 HUD（对标 Royal Match / Gossip Harbor 高定精品屋布局）：
    /// - 顶栏极简对齐装扮页（左侧糖果蓝返回 + 居中香槟金缝纫工坊牌匾，严格避让微信右上胶囊）；
    /// - 主体一体化「香槟奶油主陈列柜」：顶置一体分段书签页签（带可制作翡翠提示点）+ 轻盈收集摘要带 +
    ///   内凹柔薰衣草展示井（滚动严丝合缝裁剪，零悬空断头）+ 底部紧凑 1×8 交互式材料百宝带。
    /// 完整保留全部历史公共字段与方法签名以 100% 兼容 WorkshopPanel / WorkshopPrefabBuilder。
    /// </summary>
    public class WorkshopHud : MonoBehaviour
    {
        public const float CardW = 442f;
        public const float CardH = 520f;
        public const float GapX = 20f;
        public const float GapY = 20f;

        public const float HeroCardW = 904f;
        public const float HeroCardH = 396f;
        public const float GuideCardH = 316f;

        const float TopBarY = -56f;
        const float CabinetTopInset = 118f;
        const float CabinetBottomInset = 18f;
        const float CabinetW = 1012f;

        const float TabTrackY = -66f;
        const float TabW = 296f;
        const float TabH = 72f;
        const float TabPitch = 304f;

        const float SummaryY = -138f;
        const float WellTopInset = 168f;
        const float WellBottomInset = 212f;
        const float WellW = 944f;

        public static readonly string[] TabNames = { "裙子", "发型", "翅膀" };

        public static readonly Color CocoaInk = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        public static readonly Color PlumMuted = new Color32(0x7B, 0x5A, 0x74, 0xFF);
        public static readonly Color PlumDim = new Color32(0xB4, 0xA2, 0xBA, 0xFF);
        public static readonly Color MintOk = new Color32(0x18, 0x86, 0x52, 0xFF);
        public static readonly Color CoralShort = new Color32(0xD6, 0x3E, 0x55, 0xFF);

        public Button backButton;
        public Button[] tabButtons = new Button[3];
        public Image[] tabFaces = new Image[3];
        public Text[] tabLabels = new Text[3];
        public Sprite[] tabOn = new Sprite[3];
        public Sprite[] tabOff = new Sprite[3];
        public ScrollRect scroll;
        public RectTransform content;
        public Text emptyLabel;
        public Image[] stockIcons = new Image[CraftCatalog.MatCount];
        public Text[] stockLabels = new Text[CraftCatalog.MatCount];
        public Text toastLabel;
        public Sprite cardSprite;
        public Button playButton;

        RectTransform cabinet;
        RectTransform emptyState;
        Text summaryTotalLabel;
        Text summaryReadyLabel;
        Image summaryReadyBadge;
        Image[] tabDots = new Image[3];
        Button[] stockButtons = new Button[CraftCatalog.MatCount];
        Image toastPlate;
        UnityAction<int> stockTapHandler;

        static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

        static Image Art(Transform parent, string name, string key, Vector2 anchor, Vector2 at, Vector2 size,
            bool preserveAspect = false)
        {
            Image image = UiKit.Icon(parent, name, null, anchor, at, size);
            Ui3DKits.ApplySprite(image, key, size, null, preserveAspect: preserveAspect);
            image.raycastTarget = false;
            return image;
        }

        public static WorkshopHud Assemble(RectTransform parent, GameDatabase db)
        {
            var go = new GameObject("WorkshopScreen", typeof(RectTransform), typeof(WorkshopHud));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var hud = go.GetComponent<WorkshopHud>();
            hud.BuildChildren(db);
            return hud;
        }

        void BuildChildren(GameDatabase db)
        {
            cardSprite = Ui3DKits.GetSprite("atelier_card") ?? Ui3DKits.GetSprite("panel_cream");

            // 1. 极简精品顶栏（与装扮页返回钮 100% 统一视觉语言，右侧自然留空避让微信胶囊）
            backButton = Ui3DKits.MakeJellyButton(transform, "Back", "lobby_blue", "返回",
                new Vector2(0f, 1f), new Vector2(108f, TopBarY), new Vector2(164f, 78f),
                32, Color.white, outlineText: true, pressedScale: 0.93f);
            Ui3DKits.AddSoftShadow(backButton.targetGraphic, new Vector2(0f, -4f));

            Image titlePlaque = Art(transform, "Title", "atelier_header_plaque", new Vector2(0.5f, 1f),
                new Vector2(0f, TopBarY), new Vector2(368f, 88f));
            Ui3DKits.AddSoftShadow(titlePlaque, new Vector2(0f, -5f), new Color(0.38f, 0.22f, 0.28f, 0.26f));
            Art(titlePlaque.transform, "Machine", "lobby_workshop", Center,
                new Vector2(-114f, 6f), new Vector2(84f, 84f), preserveAspect: true);
            Ui3DKits.MakeText(titlePlaque.transform, "Title", "图纸工坊", Center,
                new Vector2(34f, 4f), new Vector2(230f, 64f), 40, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: new Color32(0x6D, 0x38, 0x22, 0xF5));

            // 2. 主体一体化香槟奶油陈列柜（上下自适应伸缩，左右保留 34px 透出两侧法式布卷木架）
            var cabGo = new GameObject("AtelierCabinet", typeof(RectTransform), typeof(Image));
            cabGo.transform.SetParent(transform, false);
            cabinet = (RectTransform)cabGo.transform;
            cabinet.anchorMin = new Vector2(0.5f, 0f);
            cabinet.anchorMax = new Vector2(0.5f, 1f);
            cabinet.pivot = Center;
            cabinet.sizeDelta = new Vector2(CabinetW, 0f);
            cabinet.offsetMin = new Vector2(-CabinetW * 0.5f, CabinetBottomInset);
            cabinet.offsetMax = new Vector2(CabinetW * 0.5f, -CabinetTopInset);
            var cabImg = cabGo.GetComponent<Image>();
            Ui3DKits.ApplySprite(cabImg, "atelier_board", new Vector2(CabinetW, 1480f));
            cabImg.raycastTarget = false;
            Ui3DKits.AddSoftShadow(cabImg, new Vector2(0f, -8f), new Color(0.32f, 0.18f, 0.28f, 0.20f));

            // 2a. 一体化凹槽分段页签栏（裙子 / 发型 / 翅膀）
            Image tabTrack = Art(cabinet, "TabTrack", "atelier_tab_track", new Vector2(0.5f, 1f),
                new Vector2(0f, TabTrackY), new Vector2(936f, 86f));
            for (int i = 0; i < TabNames.Length; i++)
            {
                var btnGo = new GameObject("Tab_" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                btnGo.transform.SetParent(tabTrack.transform, false);
                var rt = (RectTransform)btnGo.transform;
                Ui3DKits.Place(rt, Center, new Vector2((i - 1) * TabPitch, 0f), new Vector2(TabW, TabH));
                var face = btnGo.GetComponent<Image>();
                face.raycastTarget = true;
                var btn = btnGo.GetComponent<Button>();
                btn.targetGraphic = face;
                btn.transition = Selectable.Transition.None;
                Ui3DPressSquish.Attach(btn, 0.95f);

                Text lbl = Ui3DKits.MakeText(btnGo.transform, "Label", TabNames[i], Center,
                    new Vector2(0f, 2f), new Vector2(TabW - 36f, TabH - 12f), 34, PlumMuted,
                    TextAnchor.MiddleCenter, withOutline: false);

                // 右上角翡翠可制作提示点（仅在非当前选中页签且该类目有可制作图纸时亮起，遵守单焦点红点克制）
                Image dot = UiKit.Icon(btnGo.transform, "ReadyDot", Ui3DKits.FallbackCircle,
                    new Vector2(1f, 1f), new Vector2(-24f, -15f), new Vector2(18f, 18f));
                dot.color = new Color32(0x1E, 0xC8, 0x7A, 0xFF);
                dot.raycastTarget = false;
                var dotOl = dot.gameObject.AddComponent<Outline>();
                dotOl.effectColor = Color.white;
                dotOl.effectDistance = new Vector2(2f, -2f);
                dot.gameObject.SetActive(false);

                tabButtons[i] = btn;
                tabFaces[i] = face;
                tabLabels[i] = lbl;
                tabDots[i] = dot;
            }
            ApplyTabs();

            // 2b. 轻盈收集摘要带（左：已收图纸总数 / 右：可制作徽章）
            summaryTotalLabel = Ui3DKits.MakeText(cabinet, "SummaryTotal", "已收图纸 0 张",
                new Vector2(0f, 1f), new Vector2(216f, SummaryY), new Vector2(360f, 44f),
                28, PlumMuted, TextAnchor.MiddleLeft, withOutline: false);

            summaryReadyBadge = Art(cabinet, "SummaryReadyBadge", "atelier_chip_ok",
                new Vector2(1f, 1f), new Vector2(-132f, SummaryY), new Vector2(196f, 46f));
            summaryReadyLabel = Ui3DKits.MakeText(summaryReadyBadge.transform, "Text", "可制作 0 件",
                Center, new Vector2(0f, 1f), new Vector2(184f, 40f), 26, MintOk,
                TextAnchor.MiddleCenter, withOutline: false);

            // 2c. 内凹柔薰衣草展示井（内嵌带圆角裁剪的 ScrollRect，卡片滚动零穿帮）
            var wellGo = new GameObject("ShowcaseWell", typeof(RectTransform), typeof(Image));
            wellGo.transform.SetParent(cabinet, false);
            var wellRt = (RectTransform)wellGo.transform;
            wellRt.anchorMin = new Vector2(0.5f, 0f);
            wellRt.anchorMax = new Vector2(0.5f, 1f);
            wellRt.pivot = Center;
            wellRt.offsetMin = new Vector2(-WellW * 0.5f, WellBottomInset);
            wellRt.offsetMax = new Vector2(WellW * 0.5f, -WellTopInset);
            var wellImg = wellGo.GetComponent<Image>();
            Ui3DKits.ApplySprite(wellImg, "atelier_niche", new Vector2(WellW, 1100f));
            wellImg.raycastTarget = false;

            var vpGo = new GameObject("List", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(wellRt, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = Vector2.zero;
            vp.anchorMax = Vector2.one;
            vp.offsetMin = new Vector2(10f, 12f);
            vp.offsetMax = new Vector2(-10f, -12f);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.004f);

            float contentW = WellW - 20f;
            content = UiKit.Rect(vp, "Cards", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(contentW, 0f));
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 32f;

            // 空页签状态（小猫裁缝师温馨陈列）
            emptyState = UiKit.Rect(vp, "EmptyState", new Vector2(0.5f, 0.52f), Vector2.zero, new Vector2(840f, 760f));
            Image kitten = Art(emptyState, "Sewing", "loom_kitten", Center,
                new Vector2(0f, 92f), new Vector2(620f, 412f), preserveAspect: true);
            Ui3DKits.AddSoftShadow(kitten, new Vector2(0f, -6f), new Color(0.32f, 0.18f, 0.26f, 0.18f));
            emptyLabel = Ui3DKits.MakeText(emptyState, "Empty", "", Center,
                new Vector2(0f, -156f), new Vector2(760f, 108f), 32, CocoaInk,
                TextAnchor.MiddleCenter, withOutline: false);
            playButton = Ui3DKits.MakeJellyButton(emptyState, "Play", "lobby_lime", "继续闯关",
                Center, new Vector2(0f, -286f), new Vector2(420f, 98f), 38, Color.white,
                outlineText: true, pressedScale: 0.93f);
            Ui3DKits.AddSoftShadow(playButton.targetGraphic, new Vector2(0f, -5f));

            // 2d. 底部一体紧凑 1×8 交互式材料百宝带（仅占 176px 高度，点击任意材料可看名称与来源提示！）
            BuildStock(db);

            // 3. 悬浮暖色提示胶囊（居中浮于材料带正上方）
            toastPlate = Art(cabinet, "ToastPlate", "lobby_ink", new Vector2(0.5f, 0f),
                new Vector2(0f, WellBottomInset + 36f), new Vector2(740f, 74f));
            Ui3DKits.AddSoftShadow(toastPlate, new Vector2(0f, -5f));
            toastLabel = Ui3DKits.MakeText(toastPlate.transform, "Toast", "", Center,
                new Vector2(0f, 2f), new Vector2(692f, 54f), 28, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            toastLabel.resizeTextMaxSize = 28;
            toastPlate.gameObject.SetActive(false);
        }

        public void SetEmpty(string message, bool canPlay)
        {
            bool empty = !string.IsNullOrEmpty(message);
            emptyState.gameObject.SetActive(empty);
            emptyLabel.text = message;
            playButton.gameObject.SetActive(canPlay);
            scroll.StopMovement();
            scroll.vertical = !empty;
        }

        void LateUpdate()
        {
            if (emptyState != null && emptyState.gameObject.activeSelf && scroll != null && scroll.viewport != null)
            {
                float h = scroll.viewport.rect.height;
                if (h > 100f)
                    emptyState.localScale = Vector3.one * Mathf.Clamp(h / 820f, 0.72f, 1.05f);
            }
        }

        void BuildStock(GameDatabase db)
        {
            // 底部一体化内凹材料百宝带（与主展示井同色同系，彻底消除旧版大紫砖割裂感！）
            Image tray = Art(cabinet, "Stock", "atelier_niche", new Vector2(0.5f, 0f),
                new Vector2(0f, 100f), new Vector2(WellW, 158f));

            // 顶边正中精致小铭签「材料库存」
            Image capTag = Art(tray.transform, "CaptionTag", "atelier_card", new Vector2(0.5f, 1f),
                new Vector2(0f, 4f), new Vector2(182f, 40f));
            Ui3DKits.MakeText(capTag.transform, "Caption", "材料库存", Center,
                new Vector2(0f, 1f), new Vector2(168f, 34f), 26, PlumMuted,
                TextAnchor.MiddleCenter, withOutline: false);

            // 8 枚高光泽 3D 材料珠宝格单行优雅排列（每格 108×110，零挤字、零“莓红染料”碰框！）
            const float slotW = 108f;
            const float slotH = 110f;
            const float pitch = 113f;
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                int idx = m;
                float x = (m - 3.5f) * pitch;
                var cellGo = new GameObject("Slot_" + m, typeof(RectTransform), typeof(Image), typeof(Button));
                cellGo.transform.SetParent(tray.transform, false);
                var cellRt = (RectTransform)cellGo.transform;
                Ui3DKits.Place(cellRt, Center, new Vector2(x, -8f), new Vector2(slotW, slotH));
                var cellImg = cellGo.GetComponent<Image>();
                Ui3DKits.ApplySprite(cellImg, "atelier_mat_slot", new Vector2(slotW, slotH));
                cellImg.raycastTarget = true;

                var btn = cellGo.GetComponent<Button>();
                btn.targetGraphic = cellImg;
                btn.transition = Selectable.Transition.None;
                Ui3DPressSquish.Attach(btn, 0.92f);
                Sfx.BindClick(btn, () => stockTapHandler?.Invoke(idx));
                stockButtons[m] = btn;

                var icon = UiKit.Icon(cellGo.transform, "Icon_" + m, CraftView.MatIcon(db, m), Center,
                    new Vector2(0f, 18f), new Vector2(60f, 60f));
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                stockIcons[m] = icon;

                var count = Ui3DKits.MakeText(cellGo.transform, "Count_" + m, "0", Center,
                    new Vector2(0f, -33f), new Vector2(96f, 36f), 28, CocoaInk,
                    TextAnchor.MiddleCenter, withOutline: false);
                count.resizeTextForBestFit = true;
                count.resizeTextMinSize = 24;
                count.resizeTextMaxSize = 28;
                stockLabels[m] = count;
            }
        }

        public void SetSummary(string text)
        {
            if (summaryTotalLabel != null && !string.IsNullOrEmpty(text))
                summaryTotalLabel.text = text;
        }

        public void SetSummaryCounts(int totalPrints, int craftableCount)
        {
            if (summaryTotalLabel != null)
                summaryTotalLabel.text = "已收图纸 " + totalPrints + " 张";
            if (summaryReadyLabel != null)
            {
                summaryReadyLabel.text = craftableCount > 0
                    ? "可制作 " + craftableCount + " 件"
                    : "可制作 0 件";
                summaryReadyLabel.color = craftableCount > 0 ? Color.white : PlumMuted;
            }
            if (summaryReadyBadge != null)
            {
                if (craftableCount > 0)
                    Ui3DKits.ApplySprite(summaryReadyBadge, "atelier_badge_ready", new Vector2(196f, 46f));
                else
                    Ui3DKits.ApplySprite(summaryReadyBadge, "atelier_niche", new Vector2(196f, 46f));
            }
        }

        public void SetTabReadyDots(bool[] hasReady, int activeTab = -1)
        {
            if (tabDots == null || hasReady == null) return;
            for (int i = 0; i < tabDots.Length && i < hasReady.Length; i++)
            {
                if (tabDots[i] != null)
                    tabDots[i].gameObject.SetActive(hasReady[i] && i != activeTab);
            }
        }

        public void ApplyTabs()
        {
            Sprite onSp = Ui3DKits.GetSprite("lobby_pink", false);
            if (tabFaces == null) return;
            if (tabOn == null || tabOn.Length != tabFaces.Length)
                tabOn = new Sprite[tabFaces.Length];
            if (tabOff == null || tabOff.Length != tabFaces.Length)
                tabOff = new Sprite[tabFaces.Length];
            for (int i = 0; i < tabFaces.Length; i++)
            {
                if (tabFaces[i] == null) continue;
                tabOn[i] = onSp;
                tabOff[i] = null;
                RectTransform rect = tabFaces[i].rectTransform;
                rect.anchorMin = Center;
                rect.anchorMax = Center;
                rect.pivot = Center;
                rect.sizeDelta = new Vector2(TabW, TabH);
                rect.anchoredPosition = new Vector2((i - 1) * TabPitch, 0f);
                rect.localScale = Vector3.one;
                Text label = tabLabels != null && i < tabLabels.Length ? tabLabels[i] : null;
                if (label == null) continue;
                label.fontStyle = FontStyle.Normal;
                label.fontSize = 34;
                label.alignment = TextAnchor.MiddleCenter;
                label.rectTransform.anchoredPosition = new Vector2(0f, 2f);
                label.rectTransform.sizeDelta = new Vector2(TabW - 36f, TabH - 12f);
            }
        }

        public void SetTab(int index)
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool on = i == index;
                if (tabFaces[i] != null)
                {
                    if (on)
                    {
                        Ui3DKits.ApplySprite(tabFaces[i], "lobby_pink", new Vector2(TabW, TabH), null, preserveAspect: false);
                        tabFaces[i].color = Color.white;
                    }
                    else
                    {
                        tabFaces[i].sprite = null;
                        tabFaces[i].color = new Color(1f, 1f, 1f, 0.004f);
                    }
                    tabFaces[i].rectTransform.localScale = Vector3.one;
                }
                if (tabLabels != null && i < tabLabels.Length && tabLabels[i] != null)
                {
                    Text lbl = tabLabels[i];
                    lbl.color = on ? Color.white : PlumMuted;
                    Outline ol = lbl.GetComponent<Outline>();
                    if (on)
                    {
                        if (ol == null) ol = lbl.gameObject.AddComponent<Outline>();
                        ol.effectColor = Ui3DKits.CocoaOutline;
                        ol.effectDistance = new Vector2(2f, -2f);
                        ol.enabled = true;
                    }
                    else if (ol != null)
                    {
                        ol.enabled = false;
                    }
                }
            }
        }

        public void SetStock(WardrobeService wardrobe)
        {
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                if (stockLabels[m] == null) continue;
                int count = wardrobe.MaterialCount((CraftMat)m);
                stockLabels[m].text = count.ToString();
                stockLabels[m].color = count > 0 ? CocoaInk : PlumDim;
                if (stockIcons[m] != null)
                    stockIcons[m].color = count > 0 ? Color.white : new Color(1f, 1f, 1f, 0.72f);
            }
        }

        public void ShowToast(string message)
        {
            if (toastLabel != null)
                toastLabel.text = message ?? "";
            if (toastPlate != null)
                toastPlate.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        public void Wire(UnityAction onBack, UnityAction<int> onTab, UnityAction<int> onStockTap = null)
        {
            stockTapHandler = onStockTap;
            Sfx.BindClick(backButton, onBack);
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int index = i;
                Sfx.BindClick(tabButtons[i], () => onTab?.Invoke(index));
            }
        }
    }
}
