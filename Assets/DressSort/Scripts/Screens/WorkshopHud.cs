using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>图纸列表与常驻材料库共用安全区，中间区域随屏幕高度伸缩。</summary>
    public class WorkshopHud : MonoBehaviour
    {
        public const float CardW = 470f;
        public const float CardH = 650f;
        public const float GapX = 24f;
        public const float GapY = 24f;

        const float TopBarY = -58f;
        const float BannerY = -150f;
        const float TabsY = -246f;
        const float TabW = 304f;
        const float TabH = 88f;
        const float TabPitch = 328f;
        const float ListTop = 302f;
        const float ListBottom = 438f;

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

        public Button playButton;
        RectTransform emptyState;
        Text summaryLabel;
        static readonly Color Ink = new Color32(62, 41, 101, 255);
        static readonly Vector2 Center = new Vector2(.5f, .5f);

        static Image Art(Transform parent, string name, string key, Vector2 anchor, Vector2 at, Vector2 size)
        {
            Image image = UiKit.Icon(parent, name, null, anchor, at, size);
            Ui3DKits.ApplySprite(image, key, size);
            image.raycastTarget = false;
            return image;
        }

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
            cardSprite = Ui3DKits.GetSprite("lobby_tile");
            backButton = Ui3DKits.MakeJellyButton(transform, "Back", "lobby_blue", "返回",
                new Vector2(0, 1), new Vector2(106, TopBarY), new Vector2(168, 84), 34, Color.white);
            Image title = Art(transform, "Title", "lobby_gold", new Vector2(.5f,1),
                new Vector2(0, TopBarY), new Vector2(390, 104));
            Art(title.transform, "Machine", "lobby_workshop", Center, new Vector2(-130, 9), Vector2.one * 98);
            Ui3DKits.MakeText(title.transform, "Title", "图纸工坊", Center, new Vector2(37,5),
                new Vector2(250,70), 46, Color.white, withOutline:true);
            summaryLabel = Ui3DKits.MakeText(transform, "Summary", "", new Vector2(.5f,1),
                new Vector2(0,BannerY), new Vector2(936,58), 34, Ink, withOutline:true, outlineColor:Color.white);

            for (int i = 0; i < TabNames.Length; i++)
            {
                Button tab = Ui3DKits.MakeJellyButton(transform, "Tab_" + i, "lobby_ink",
                    TabNames[i], new Vector2(0.5f, 1f), new Vector2((i - 1) * TabPitch, TabsY),
                    new Vector2(TabW, TabH), 37, Color.white, outlineText: true, pressedScale: 0.94f);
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

            emptyState = UiKit.Rect(vp, "EmptyState", new Vector2(.5f,.419f), Vector2.zero, new Vector2(900, 960));
            Art(emptyState, "Sewing", "loom_kitten", Center, new Vector2(0, -61), new Vector2(708,472));
            emptyLabel = Ui3DKits.MakeText(emptyState, "Empty", "", Center, new Vector2(0,278),
                new Vector2(882,130), 38, Ink, withOutline:true, outlineColor:Color.white);
            playButton = Ui3DKits.MakeJellyButton(emptyState, "Play", "lobby_lime", "继续闯关",
                Center, new Vector2(0,-396), new Vector2(500,136), 48, Color.white, outlineText:true);
            BuildStock(db);

            // 6. 悬浮奶油提示胶囊（空文案时隐藏）
            toastPlate = Ui3DKits.MakeCreamCard(transform, "ToastPlate", new Vector2(0.5f, 0f),
                new Vector2(0f, ListBottom + 28f), new Vector2(720f, 76f), slotStyle: false);
            Ui3DKits.ApplySprite(toastPlate, "lobby_ink", toastPlate.rectTransform.sizeDelta);
            Ui3DKits.AddSoftShadow(toastPlate, new Vector2(0f, -5f));
            toastLabel = Ui3DKits.MakeText(toastPlate.transform, "Toast", "", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(676f, 58f), Ui3DKits.T3, Color.white,
                TextAnchor.MiddleCenter, withOutline: false);
            toastLabel.resizeTextForBestFit = true;
            toastLabel.resizeTextMinSize = Ui3DKits.MinFontSize;
            toastLabel.resizeTextMaxSize = Ui3DKits.T3;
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
            if (emptyState != null && emptyState.gameObject.activeSelf)
                emptyState.localScale = Vector3.one * Mathf.Clamp01(scroll.viewport.rect.height / 1140f);
        }

        void BuildStock(GameDatabase db)
        {
            Image tray = Art(transform, "Stock", "lobby_panel", new Vector2(.5f,0),
                new Vector2(0,210), new Vector2(1030,400));
            Ui3DKits.MakeText(tray.transform, "Caption", "材料库存", Center,
                new Vector2(0,151), new Vector2(400,58), 38, Color.white, withOutline:true);
            for (int m = 0; m < CraftCatalog.MatCount; m++)
            {
                var at = new Vector2((m % 4 - 1.5f) * 244, 47 - m / 4 * 140);
                var cell = Art(tray.transform, "Slot_" + m, "lobby_slot", Center, at, new Vector2(236,136));
                var icon = UiKit.Icon(cell.transform, "Icon_" + m, CraftView.MatIcon(db,m), Center,
                    new Vector2(-57, 2), Vector2.one * 102);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                stockIcons[m] = icon;
                Ui3DKits.MakeText(cell.transform, "Name", CraftCatalog.MatNames[m], Center,
                    new Vector2(48,26), new Vector2(120,42), 26, Ink);
                var count = Ui3DKits.MakeText(cell.transform, "Count_" + m, "0", Center,
                    new Vector2(48,-20), new Vector2(118,50), 39, Ink);
                count.resizeTextForBestFit = true;
                count.resizeTextMinSize = 22;
                count.resizeTextMaxSize = 39;
                stockLabels[m] = count;
            }
        }

        public void SetSummary(string text)
        {
            if (summaryLabel != null && !string.IsNullOrEmpty(text))
                summaryLabel.text = text;
        }

        public void ApplyTabs()
        {
            Sprite onSp = Ui3DKits.GetSprite("lobby_pink", false);
            Sprite offSp = Ui3DKits.GetSprite("lobby_ink", false);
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
                label.fontSize = 37;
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
                    Ui3DKits.ApplySprite(tabFaces[i], on ? "lobby_pink" : "lobby_ink",
                        new Vector2(TabW, TabH), null, preserveAspect: false);
                    tabFaces[i].rectTransform.localScale = Vector3.one;
                }
                if (tabLabels != null && i < tabLabels.Length && tabLabels[i] != null)
                {
                    Text lbl = tabLabels[i];
                    lbl.color = Color.white;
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
                stockLabels[m].color = count > 0 ? Ink : new Color32(99, 86, 139, 255);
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
