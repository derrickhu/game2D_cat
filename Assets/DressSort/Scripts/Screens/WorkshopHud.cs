using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 3D 休闲风工坊页 HUD（Royal Match / 精品缝纫工作台质感）：
    /// 顶栏返回钮 + 暖金工坊标题（严避微信胶囊）+ 3D 缝纫机/人台双摆件横幅 + 3D 果冻页签 + 双列图纸网格 + 奶油材料库存槽。
    /// 保留所有公共字段与方法签名以 100% 兼容 WorkshopPanel / WorkshopPrefabBuilder。
    /// </summary>
    public class WorkshopHud : MonoBehaviour
    {
        public const float CardW = 470f;
        public const float CardH = 568f;
        public const float GapX = 24f;
        public const float GapY = 24f;

        const float TopBarY = -58f;
        const float BannerY = -194f;
        const float TabsY = -326f;
        const float TabW = 304f;
        const float TabH = 88f;
        const float TabPitch = 328f;
        const float ListTop = 388f;
        const float ListBottom = 258f;

        public static readonly string[] TabNames = { "裙子", "发型", "翅膀" };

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

        Text summaryLabel;
        Image toastPlate;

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
            cardSprite = Ui3DKits.GetSprite(Ui3DKits.Keys.CardSlot, false) ?? (db != null ? db.craftCard : null);

            // 1. 顶栏（左侧返回按钮 + 居中暖金工坊标题胶囊，右侧留出 >=34% 微信胶囊安全区）
            backButton = Ui3DKits.MakeBackButton(transform, new Vector2(0f, 1f), new Vector2(96f, TopBarY));

            RectTransform titlePill = UiKit.Rect(transform, "TitlePill", new Vector2(0.5f, 1f),
                new Vector2(0f, TopBarY), new Vector2(340f, 82f));
            Image titleBg = titlePill.gameObject.AddComponent<Image>();
            titleBg.raycastTarget = false;
            Ui3DKits.ApplySprite(titleBg, Ui3DKits.Keys.BtnGold, new Vector2(340f, 82f), null, preserveAspect: false);
            Ui3DKits.AddSoftShadow(titleBg, new Vector2(0f, -6f));

            Sprite wsIco = Ui3DKits.GetSprite(Ui3DKits.Keys.IcoWorkshop, false);
            if (wsIco != null)
            {
                Image ico = UiKit.Icon(titlePill, "TitleIcon", wsIco, new Vector2(0f, 0.5f),
                    new Vector2(54f, 4f), new Vector2(62f, 62f));
                ico.preserveAspect = true;
                ico.raycastTarget = false;
            }
            Text title = Ui3DKits.MakeText(titlePill, "Title", "工坊", new Vector2(0.5f, 0.5f),
                new Vector2(16f, 4f), new Vector2(220f, 64f), Ui3DKits.T0, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            Ui3DKits.AddSoftShadow(title, new Vector2(0f, -2.5f), Ui3DKits.CocoaShadow);

            // 2. 顶部 3D 工作室英雄摆件横幅（ArtCdn 缝纫机 + 展示人台零白闪绑定）
            BuildHeroBanner();

            // 3. 三枚高光泽 3D 分段果冻页签
            for (int i = 0; i < TabNames.Length; i++)
            {
                Button tab = Ui3DKits.MakeJellyButton(transform, "Tab_" + i, Ui3DKits.Keys.PanelCream,
                    TabNames[i], new Vector2(0.5f, 1f), new Vector2((i - 1) * TabPitch, TabsY),
                    new Vector2(TabW, TabH), Ui3DKits.T2, Ui3DKits.Cocoa, outlineText: false, pressedScale: 0.94f);
                Ui3DKits.AddSoftShadow(tab.targetGraphic, new Vector2(0f, -5f));
                tabButtons[i] = tab;
                tabFaces[i] = tab.targetGraphic as Image;
                tabLabels[i] = tab.GetComponentInChildren<Text>();
            }
            ApplyTabs();

            // 4. 双列图纸卡片滚动视口
            var vpGo = new GameObject("List", typeof(RectTransform), typeof(Image), typeof(RectMask2D),
                typeof(ScrollRect));
            vpGo.transform.SetParent(transform, false);
            var vp = (RectTransform)vpGo.transform;
            vp.anchorMin = new Vector2(0.5f, 0f);
            vp.anchorMax = new Vector2(0.5f, 1f);
            vp.pivot = new Vector2(0.5f, 1f);
            vp.sizeDelta = new Vector2(CardW * 2f + GapX + 24f, 0f);
            vp.offsetMin = new Vector2(vp.offsetMin.x, ListBottom);
            vp.offsetMax = new Vector2(vp.offsetMax.x, -ListTop);
            vpGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);

            content = UiKit.Rect(vp, "Cards", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(vp.sizeDelta.x, 0f));
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;

            scroll = vpGo.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = vp;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 32f;

            emptyLabel = Ui3DKits.MakeText(vp, "Empty", "", new Vector2(0.5f, 0.58f), Vector2.zero,
                new Vector2(860f, 180f), Ui3DKits.T2, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CreamOutline);

            // 5. 底部奶油 3D 材料库存托盘
            BuildStock(db);

            // 6. 悬浮奶油提示胶囊（空文案时隐藏）
            toastPlate = Ui3DKits.MakeCreamCard(transform, "ToastPlate", new Vector2(0.5f, 0f),
                new Vector2(0f, ListBottom + 28f), new Vector2(720f, 76f), slotStyle: false);
            Ui3DKits.AddSoftShadow(toastPlate, new Vector2(0f, -5f));
            toastLabel = Ui3DKits.MakeText(toastPlate.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(676f, 58f), Ui3DKits.T3, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            toastLabel.resizeTextMaxSize = Ui3DKits.T3;
            toastPlate.gameObject.SetActive(false);
        }

        void BuildHeroBanner()
        {
            Image banner = Ui3DKits.MakeCreamCard(transform, "HeroBanner", new Vector2(0.5f, 1f),
                new Vector2(0f, BannerY), new Vector2(996f, 148f), slotStyle: false);
            Ui3DKits.AddSoftShadow(banner, new Vector2(0f, -6f));

            // 暖桃光带内衬
            Image glow = UiKit.Slice(banner.transform, "WarmBand", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(944f, 108f),
                new Color(1f, 0.93f, 0.88f, 0.72f));
            glow.raycastTarget = false;

            // 左：3D 复古薄荷缝纫机；右：3D 奶油蕾丝人台
            Ui3DKits.MakeHeroPropAccent(banner.transform, "PropSewing", new Vector2(0f, 0.5f),
                new Vector2(102f, 4f), new Vector2(132f, 132f),
                "prop_sewing_machine", ArtPackLoader.PackPropsMeta, Ui3DKits.Keys.IcoWorkshop);

            Ui3DKits.MakeHeroPropAccent(banner.transform, "PropMannequin", new Vector2(1f, 0.5f),
                new Vector2(-102f, 4f), new Vector2(132f, 132f),
                "prop_dress_mannequin", ArtPackLoader.PackPropsMeta, Ui3DKits.Keys.IcoEvent);

            Ui3DKits.MakeText(banner.transform, "BannerTitle", "图纸工坊", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 24f), new Vector2(560f, 52f), Ui3DKits.T1, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CreamOutline);

            summaryLabel = Ui3DKits.MakeText(banner.transform, "BannerSub", "收集图纸与材料，一起制作新装",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -26f), new Vector2(610f, 42f),
                Ui3DKits.T4, Ui3DKits.CocoaMuted, TextAnchor.MiddleCenter, withOutline: false);
            summaryLabel.resizeTextForBestFit = true;
            summaryLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            summaryLabel.resizeTextMaxSize = Ui3DKits.T4;
        }

        void BuildStock(GameDatabase db)
        {
            Image plate = Ui3DKits.MakeCreamCard(transform, "Stock", new Vector2(0.5f, 0f),
                new Vector2(0f, 122f), new Vector2(1012f, 212f), slotStyle: false);
            Ui3DKits.AddSoftShadow(plate, new Vector2(0f, -6f));

            // 顶部居中“材料库存”小标签
            Image capPill = UiKit.Slice(plate.transform, "CaptionPill", Ui3DKits.FallbackPill,
                new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(216f, 40f),
                new Color32(0xF6, 0xDF, 0xCF, 0xFF));
            capPill.raycastTarget = false;
            Ui3DKits.MakeText(capPill.transform, "Caption", "材料库存", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 1f), new Vector2(196f, 34f), Ui3DKits.T4, Ui3DKits.Cocoa,
                TextAnchor.MiddleCenter, withOutline: false);

            const float pitch = 118f;
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                float x = (m - (CraftCatalog.MatCount - 1) * 0.5f) * pitch;
                Image slotBg = Ui3DKits.MakeCreamCard(plate.transform, "Slot_" + m, new Vector2(0.5f, 0.5f),
                    new Vector2(x, -16f), new Vector2(108f, 130f), slotStyle: true);
                slotBg.raycastTarget = false;

                stockIcons[m] = UiKit.Icon(slotBg.transform, "Icon_" + m, CraftView.MatIcon(db, m),
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 18f), new Vector2(72f, 72f));
                stockIcons[m].preserveAspect = true;
                stockIcons[m].raycastTarget = false;

                stockLabels[m] = Ui3DKits.MakeText(slotBg.transform, "Count_" + m, "0",
                    new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(100f, 38f),
                    Ui3DKits.T4, Ui3DKits.Cocoa, TextAnchor.MiddleCenter, withOutline: false);
            }
        }

        public void SetSummary(string text)
        {
            if (summaryLabel != null && !string.IsNullOrEmpty(text))
                summaryLabel.text = text;
        }

        public void ApplyTabs()
        {
            Sprite onSp = Ui3DKits.GetSprite(Ui3DKits.Keys.BtnRose, false);
            Sprite offSp = Ui3DKits.GetSprite(Ui3DKits.Keys.PanelCream, false);
            if (tabFaces == null) return;
            if (tabOn == null || tabOn.Length != tabFaces.Length)
                tabOn = new Sprite[tabFaces.Length];
            if (tabOff == null || tabOff.Length != tabFaces.Length)
                tabOff = new Sprite[tabFaces.Length];
            for (int i = 0; i < tabFaces.Length; i++)
            {
                if (tabFaces[i] == null) continue;
                tabOn[i] = onSp;
                tabOff[i] = offSp;
                RectTransform rect = tabFaces[i].rectTransform;
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(TabW, TabH);
                rect.anchoredPosition = new Vector2((i - 1) * TabPitch, TabsY);
                rect.localScale = Vector3.one;
                Text label = tabLabels != null && i < tabLabels.Length ? tabLabels[i] : null;
                if (label == null) continue;
                label.fontStyle = FontStyle.Normal;
                label.fontSize = Ui3DKits.T2;
                label.alignment = TextAnchor.MiddleCenter;
                label.rectTransform.anchoredPosition = new Vector2(0f, 4f);
                label.rectTransform.sizeDelta = new Vector2(TabW - 36f, TabH - 20f);
            }
        }

        public void SetTab(int index)
        {
            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool on = i == index;
                if (tabFaces[i] != null)
                {
                    Ui3DKits.ApplySprite(tabFaces[i], on ? Ui3DKits.Keys.BtnRose : Ui3DKits.Keys.PanelCream,
                        new Vector2(TabW, TabH), null, preserveAspect: false);
                    tabFaces[i].rectTransform.localScale = Vector3.one;
                }
                if (tabLabels != null && i < tabLabels.Length && tabLabels[i] != null)
                {
                    Text lbl = tabLabels[i];
                    lbl.color = on ? Color.white : Ui3DKits.Cocoa;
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
                stockLabels[m].color = count > 0 ? Ui3DKits.Cocoa : Ui3DKits.CocoaMuted;
            }
        }

        public void ShowToast(string message)
        {
            if (toastLabel != null)
                toastLabel.text = message ?? "";
            if (toastPlate != null)
                toastPlate.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }

        public void Wire(UnityAction onBack, UnityAction<int> onTab)
        {
            Sfx.BindClick(backButton, onBack);
            for (int i = 0; i < tabButtons.Length; i++)
            {
                int index = i;
                Sfx.BindClick(tabButtons[i], () => onTab?.Invoke(index));
            }
        }
    }
}
