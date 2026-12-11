using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲七日签到弹窗：
    /// 暖瓷奶油 3D 面板 + 玫瑰折耳标题 + prop_gift_calendar_ui 英雄摆件 + 6+1 高光泽立体礼盒日历卡 + 双倍视频按钮。
    /// 断签一天从第 1 天重来，七天签满下一天也从头开始。
    /// </summary>
    public class CheckInPopup : PopupView
    {
        public Image[] cards = new Image[WardrobeService.CheckInDays];
        public Text[] amounts = new Text[WardrobeService.CheckInDays];
        public Image[] stamps = new Image[WardrobeService.CheckInDays];
        public Text[] dayLabels = new Text[WardrobeService.CheckInDays];
        public Color labelIdle = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        public Sprite cardIdle;
        public Sprite cardToday;
        public Sprite cardDone;
        public Sprite wideIdle;
        public Sprite wideToday;

        public Button signButton;
        public Text signLabel;
        public Sprite signReady;
        public Sprite signDone;

        readonly Image[] dayHeaders = new Image[WardrobeService.CheckInDays];
        Button doubleButton;
        Text doubleLabel;
        bool adBusy;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(920f, 1260f);
            RectTransform b = BuildShell("每日签到", size, Ui3DKits.Keys.BtnRose);
            float top = size.y * 0.5f;

            // 左上英雄 3D 摆件（优先加载 ArtCdn prop_gift_calendar_ui，平滑回退 ico_checkin）
            Ui3DKits.MakeHeroPropAccent(b, "HeroCalendar", new Vector2(0.5f, 0.5f),
                new Vector2(-334f, top - 16f), new Vector2(126f, 126f),
                "prop_gift_calendar", "props_meta", Ui3DKits.Keys.IcoCheckin);

            Ui3DKits.MakeText(b, "Sub", "连续签到领材料，断签从第 1 天重来", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 122f), new Vector2(780f, 44f), Ui3DKits.T3, Ui3DKits.CocoaSoft);

            cards = new Image[WardrobeService.CheckInDays];
            amounts = new Text[WardrobeService.CheckInDays];
            stamps = new Image[WardrobeService.CheckInDays];
            dayLabels = new Text[WardrobeService.CheckInDays];

            // 前 6 天：2 行 × 3 列高光泽 3D 礼卡
            var cardSize = new Vector2(252f, 244f);
            float row1 = top - 282f;
            float row2 = row1 - 266f;
            for (int i = 0; i < 6; i++)
            {
                float x = (i % 3 - 1) * 274f;
                float y = i < 3 ? row1 : row2;
                Image card = Ui3DKits.MakeCreamCard(b, "Day" + (i + 1), new Vector2(0.5f, 0.5f),
                    new Vector2(x, y), cardSize, slotStyle: true);
                Ui3DKits.AddSoftShadow(card, new Vector2(0f, -4f));
                RectTransform c = card.rectTransform;

                // 顶部天数胶囊条
                Image hdr = UiKit.Icon(c, "Header", null, new Vector2(0.5f, 1f),
                    new Vector2(0f, -28f), new Vector2(168f, 42f));
                Ui3DKits.ApplySprite(hdr, Ui3DKits.Keys.BtnCocoa, new Vector2(168f, 42f), null, preserveAspect: false);
                dayHeaders[i] = hdr;
                dayLabels[i] = Ui3DKits.MakeText(hdr.transform, "Label", "第 " + (i + 1) + " 天",
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(156f, 36f),
                    Ui3DKits.T4, Ui3DKits.CreamLight, TextAnchor.MiddleCenter, withOutline: false);

                Image ico = UiKit.Icon(c, "Energy", null, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 4f), new Vector2(88f, 88f));
                ico.preserveAspect = true;
                ico.raycastTarget = false;

                amounts[i] = Ui3DKits.MakeText(c, "Amount", "×2", new Vector2(0.5f, 0f),
                    new Vector2(0f, 38f), new Vector2(210f, 44f), Ui3DKits.T2, Ui3DKits.Cocoa,
                    TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CreamOutline);

                stamps[i] = BuildClaimedStamp(c, new Vector2(84f, 78f));
                cards[i] = card;
            }

            // 第 7 天大奖横卡
            var wideSize = new Vector2(800f, 198f);
            float row3 = row2 - 246f;
            Image wideCard = Ui3DKits.MakeCreamCard(b, "Day7", new Vector2(0.5f, 0.5f),
                new Vector2(0f, row3), wideSize, slotStyle: true);
            Ui3DKits.AddSoftShadow(wideCard, new Vector2(0f, -5f));
            RectTransform wRect = wideCard.rectTransform;

            Image wHdr = UiKit.Icon(wRect, "Header", null, new Vector2(0f, 0.5f),
                new Vector2(124f, 42f), new Vector2(176f, 46f));
            Ui3DKits.ApplySprite(wHdr, Ui3DKits.Keys.BtnGold, new Vector2(176f, 46f), null, preserveAspect: false);
            dayHeaders[6] = wHdr;
            dayLabels[6] = Ui3DKits.MakeText(wHdr.transform, "Label", "第 7 天",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(160f, 38f),
                Ui3DKits.T4, Color.white, TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

            Ui3DKits.MakeText(wRect, "Day7Sub", "七日大奖", new Vector2(0f, 0.5f),
                new Vector2(124f, -24f), new Vector2(180f, 40f), Ui3DKits.T4, Ui3DKits.Rose);

            Image wIco = UiKit.Icon(wRect, "Energy", null, new Vector2(0.5f, 0.5f),
                new Vector2(-46f, 2f), new Vector2(108f, 108f));
            wIco.preserveAspect = true;
            wIco.raycastTarget = false;

            amounts[6] = Ui3DKits.MakeText(wRect, "Amount", "×2", new Vector2(0.5f, 0.5f),
                new Vector2(146f, 2f), new Vector2(300f, 64f), 36, Ui3DKits.Cocoa,
                TextAnchor.MiddleLeft, withOutline: true, outlineColor: Ui3DKits.CreamOutline);
            amounts[6].resizeTextForBestFit = true;
            amounts[6].resizeTextMinSize = Ui3DKits.T4;
            amounts[6].resizeTextMaxSize = 36;

            stamps[6] = BuildClaimedStamp(wRect, new Vector2(344f, 60f));
            cards[6] = wideCard;

            // 底部高光泽操作区
            float btnY = -size.y * 0.5f + 98f;
            signButton = Ui3DKits.MakeJellyButton(b, "SignBtn", Ui3DKits.Keys.BtnMint, "签到领取",
                new Vector2(0.5f, 0.5f), new Vector2(0f, btnY), new Vector2(460f, 106f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(signButton.targetGraphic, new Vector2(0f, -5f));
            signLabel = signButton.GetComponentInChildren<Text>();

            doubleButton = Ui3DKits.MakeJellyButton(b, "DoubleBtn", Ui3DKits.Keys.BtnEmerald, "双倍签到",
                new Vector2(0.5f, 0.5f), new Vector2(190f, btnY), new Vector2(380f, 106f),
                34, Color.white, leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 48f,
                outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(doubleButton.targetGraphic, new Vector2(0f, -5f));
            doubleLabel = doubleButton.GetComponentInChildren<Text>();
            Sfx.BindClick(doubleButton, OnDouble);
            doubleButton.gameObject.SetActive(false);

            return true;
        }

        static Image BuildClaimedStamp(Transform parent, Vector2 pos)
        {
            Image stamp = UiKit.Icon(parent, "Stamp", null, new Vector2(0.5f, 0.5f), pos, new Vector2(68f, 44f));
            Ui3DKits.ApplySprite(stamp, Ui3DKits.Keys.BtnMint, new Vector2(68f, 44f), null, preserveAspect: false);
            Ui3DKits.MakeText(stamp.transform, "Tick", "已领", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(64f, 36f), Ui3DKits.T4, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);
            stamp.raycastTarget = false;
            stamp.gameObject.SetActive(false);
            return stamp;
        }

        protected override void OnOpen()
        {
            if (signButton != null)
            {
                signButton.onClick.RemoveAllListeners();
                Sfx.BindClick(signButton, OnSign);
            }
            Refresh();
        }

        void Refresh()
        {
            WardrobeService w = app.Wardrobe;
            int run = w.CheckInRun;
            bool done = w.CheckedInToday;
            int today = done ? run : run + 1;

            for (int i = 0; i < WardrobeService.CheckInDays; i++)
            {
                int day = i + 1;
                bool wide = i == WardrobeService.CheckInDays - 1;
                bool isToday = !done && day == today;
                bool claimed = day <= run;

                if (cards[i] != null)
                {
                    string key = isToday ? Ui3DKits.Keys.BtnGold
                        : claimed ? Ui3DKits.Keys.PanelCream : Ui3DKits.Keys.CardSlot;
                    Ui3DKits.ApplySprite(cards[i], key, cards[i].rectTransform.sizeDelta, null, preserveAspect: false);
                    cards[i].color = claimed ? new Color(0.96f, 0.94f, 0.92f, 0.94f) : Color.white;
                }
                if (dayHeaders[i] != null)
                {
                    string hk = isToday ? Ui3DKits.Keys.BtnRose : (wide ? Ui3DKits.Keys.BtnGold : Ui3DKits.Keys.BtnCocoa);
                    Ui3DKits.ApplySprite(dayHeaders[i], hk, dayHeaders[i].rectTransform.sizeDelta, null, preserveAspect: false);
                }

                PaintReward(i, w.PreviewCheckIn(day));
                if (stamps[i] != null)
                {
                    stamps[i].gameObject.SetActive(claimed);
                    if (claimed) stamps[i].transform.SetAsLastSibling();
                }
            }

            bool todayIsHair = w.PreviewCheckIn(today).blueprint;
            bool showDouble = !todayIsHair && (!done || !w.CheckInDoubledToday);
            RectTransform signRect = signButton != null ? signButton.transform as RectTransform : null;
            float baseY = signRect != null ? signRect.anchoredPosition.y : -532f;

            if (showDouble && doubleButton != null && signRect != null)
            {
                signRect.sizeDelta = new Vector2(346f, 106f);
                signRect.anchoredPosition = new Vector2(-196f, baseY);
                SetJellyState(signButton, signLabel, done ? "今日已签" : "普通签到",
                    done ? Ui3DKits.Keys.PanelCream : Ui3DKits.Keys.BtnMint, !done, !done);

                var dblRect = doubleButton.transform as RectTransform;
                dblRect.sizeDelta = new Vector2(396f, 106f);
                dblRect.anchoredPosition = new Vector2(188f, baseY);
                if (doubleLabel != null)
                    doubleLabel.text = done ? "补领双倍" : "双倍签到";
                doubleButton.gameObject.SetActive(true);
                doubleButton.interactable = !adBusy;
                doubleButton.transform.SetAsLastSibling();
            }
            else
            {
                if (signRect != null)
                {
                    signRect.sizeDelta = new Vector2(460f, 106f);
                    signRect.anchoredPosition = new Vector2(0f, baseY);
                }
                SetJellyState(signButton, signLabel, done ? "明天再来" : "签到领取",
                    done ? Ui3DKits.Keys.PanelCream : Ui3DKits.Keys.BtnMint, !done, !done);
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
            }
        }

        void OnDouble()
        {
            if (adBusy || app.Wardrobe == null) return;
            WardrobeService w = app.Wardrobe;
            int previewDay = w.CheckedInToday ? w.CheckInRun : w.CheckInRun + 1;
            if (w.CheckInDoubledToday || w.PreviewCheckIn(previewDay).blueprint)
            {
                Sfx.Play(SfxId.Deny);
                return;
            }
            adBusy = true;
            if (doubleButton != null) doubleButton.interactable = false;
            const string scene = "checkin_double";
            Analytics.AdRequest(scene, WxBridge.CheckInAdUnitId);
            WxBridge.ShowRewarded(WxBridge.CheckInAdUnitId, () =>
            {
                adBusy = false;
                if (this == null || app == null || app.Wardrobe == null) return;
                bool signedNow = false;
                if (!app.Wardrobe.CheckedInToday)
                {
                    int signedDay = app.Wardrobe.CheckIn();
                    if (signedDay > 0)
                    {
                        signedNow = true;
                        Analytics.CheckIn(signedDay);
                    }
                }
                if (!app.Wardrobe.DoubleCheckIn())
                {
                    Refresh();
                    return;
                }
                Analytics.AdShow(scene, WxBridge.CheckInAdUnitId);
                Analytics.AdClose(scene, WxBridge.CheckInAdUnitId, true);
                WardrobeService.CheckInGrant grant = app.Wardrobe.LastCheckIn;
                if (signedNow)
                    grant.count *= 2;
                FlyGrant(app.Wardrobe.CheckInRun, grant);
                changed?.Invoke();
                Refresh();
                Toast(signedNow ? "双倍签到成功！" : "材料已补发双倍！");
            }, earlyClose =>
            {
                adBusy = false;
                if (this == null) return;
                if (earlyClose) Analytics.AdClose(scene, WxBridge.CheckInAdUnitId, false);
                else Analytics.AdError(scene, WxBridge.CheckInAdUnitId, "load_or_show_failed");
                Sfx.Play(SfxId.Deny);
                Refresh();
                Toast(earlyClose ? "看完视频可领双倍材料" : "广告暂未准备好");
            });
        }

        void PaintReward(int index, WardrobeService.CheckInGrant grant)
        {
            Image icon = cards[index] != null ? cards[index].transform.Find("Energy")?.GetComponent<Image>() : null;
            Image mark = icon != null ? icon.transform.Find("Mark")?.GetComponent<Image>() : null;
            bool wide = index == WardrobeService.CheckInDays - 1;

            if (grant.blueprint)
            {
                if (icon != null)
                {
                    Sprite paper = Resources.Load<Sprite>("Ui/blueprint_paper");
                    icon.sprite = paper != null ? paper : Ui3DKits.GetSprite(Ui3DKits.Keys.PanelCream, true);
                    icon.preserveAspect = true;
                    icon.color = Color.white;
                    icon.rectTransform.sizeDelta = new Vector2(96f, 118f);
                    if (wide) icon.rectTransform.anchoredPosition = new Vector2(-46f, 2f);
                    if (mark == null)
                        mark = UiKit.Icon(icon.transform, "Mark", null, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
                    ItemDef hair = app.Database.Find(WardrobeService.CheckInPrizeId);
                    mark.sprite = hair != null ? hair.ResolveIcon() : null;
                    mark.preserveAspect = true;
                    mark.gameObject.SetActive(mark.sprite != null);
                    RectTransform picture = mark.rectTransform;
                    picture.anchorMin = new Vector2(0.08f, 0.08f);
                    picture.anchorMax = new Vector2(0.92f, 0.92f);
                    picture.offsetMin = Vector2.zero;
                    picture.offsetMax = Vector2.zero;
                }
                if (amounts[index] != null)
                {
                    ItemDef hair = app.Database.Find(WardrobeService.CheckInPrizeId);
                    string name = hair != null && !string.IsNullOrEmpty(hair.displayName) ? hair.displayName : "粉红马尾";
                    amounts[index].gameObject.SetActive(true);
                    amounts[index].text = name + "图纸";
                    amounts[index].color = Ui3DKits.Cocoa;
                }
                return;
            }

            if (mark != null) mark.gameObject.SetActive(false);
            if (amounts[index] != null)
            {
                amounts[index].gameObject.SetActive(true);
                amounts[index].text = "×" + grant.count;
                amounts[index].color = wide ? Ui3DKits.Rose : Ui3DKits.Cocoa;
            }
            if (icon == null) return;
            icon.preserveAspect = true;
            icon.color = Color.white;
            icon.sprite = CraftView.MatIcon(app.Database, grant.mat);
            icon.rectTransform.sizeDelta = wide ? new Vector2(100f, 100f) : new Vector2(88f, 88f);
        }

        void OnSign()
        {
            int day = app.Wardrobe.CheckIn();
            if (day <= 0)
            {
                Sfx.Play(SfxId.Deny);
                Toast("今天已经签过了");
                return;
            }
            Analytics.CheckIn(day);
            FlyGrant(day, app.Wardrobe.LastCheckIn);
            changed?.Invoke();
            Refresh();
        }

        void FlyGrant(int day, WardrobeService.CheckInGrant grant)
        {
            int index = day - 1;
            RectTransform from = null;
            Sprite sprite = null;
            if (cards != null && index >= 0 && index < cards.Length && cards[index] != null)
            {
                Transform energy = cards[index].transform.Find("Energy");
                if (grant.blueprint && energy != null)
                {
                    Transform mark = energy.Find("Mark");
                    if (mark is RectTransform markRect && mark.gameObject.activeInHierarchy)
                    {
                        from = markRect;
                        Image markImage = mark.GetComponent<Image>();
                        if (markImage != null) sprite = markImage.sprite;
                    }
                }
                if (from == null && energy is RectTransform energyRect)
                {
                    from = energyRect;
                    Image image = energy.GetComponent<Image>();
                    if (image != null) sprite = image.sprite;
                }
            }
            if (sprite == null)
            {
                if (grant.blueprint)
                {
                    ItemDef hair = app.Database != null ? app.Database.Find(WardrobeService.CheckInPrizeId) : null;
                    if (hair != null) sprite = hair.ResolveIcon();
                }
                else
                    sprite = CraftView.MatIcon(app.Database, grant.mat);
            }
            RewardFly.Play(this, new[]
            {
                new RewardFly.Bit
                {
                    sprite = sprite,
                    count = grant.blueprint ? 0 : grant.count,
                    world = from != null ? from.position : transform.position,
                },
            }, app.Database);
        }
    }
}
