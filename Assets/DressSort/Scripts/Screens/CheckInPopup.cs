using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲七日签到弹窗：
    /// 断签一天从第 1 天重来，七天签满下一天也从头开始。
    /// </summary>
    public class CheckInPopup : PopupView
    {
        public Image[] cards = new Image[WardrobeService.CheckInDays];
        public Text[] amounts = new Text[WardrobeService.CheckInDays];
        public Image[] stamps = new Image[WardrobeService.CheckInDays];
        public Text[] dayLabels = new Text[WardrobeService.CheckInDays];
        public Color labelIdle = Ui3DKits.HudInk;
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
            var size = new Vector2(920f, 1130f);
            RectTransform b = Salon("每日签到", size, "soft_bar_rose", "salon_checkin");
            float top = size.y * .5f;

            Ui3DKits.MakeText(b, "Sub", "连续签到领好礼，断签从第 1 天重来", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 122f), new Vector2(780f, 44f), Ui3DKits.T3, Ink);

            cards = new Image[WardrobeService.CheckInDays];
            amounts = new Text[WardrobeService.CheckInDays];
            stamps = new Image[WardrobeService.CheckInDays];
            dayLabels = new Text[WardrobeService.CheckInDays];

            // 前 6 天：2 行 × 3 列高光泽 3D 礼卡
            var cardSize = new Vector2(252f, 244f);
            float row1 = top - 302f;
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
                    new Vector2(0f, -35f), new Vector2(174f, 52f));
                Ui3DKits.ApplySprite(hdr, "soft_bar_blue", new Vector2(174f, 52f), null, preserveAspect: false);
                dayHeaders[i] = hdr;
                dayLabels[i] = Ui3DKits.MakeText(hdr.transform, "Label", "第 " + (i + 1) + " 天",
                    new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(156f, 36f),
                    29, Ui3DKits.CreamLight, TextAnchor.MiddleCenter, withOutline: false);

                Image ico = UiKit.Icon(c, "Energy", null, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 0f), new Vector2(110f, 110f));
                ico.preserveAspect = true;
                ico.raycastTarget = false;

                amounts[i] = Ui3DKits.MakeText(c, "Amount", "×2", new Vector2(0.5f, 0f),
                    new Vector2(0f, 41f), new Vector2(210f, 44f), Ui3DKits.T2, Ink,
                    TextAnchor.MiddleCenter, withOutline: false);

                stamps[i] = BuildClaimedStamp(c, new Vector2(84f, -65f));
                cards[i] = card;
            }

            // 第 7 天大奖横卡
            var wideSize = new Vector2(804f, 212f);
            float row3 = row2 - 250f;
            Image wideCard = Ui3DKits.MakeCreamCard(b, "Day7", new Vector2(0.5f, 0.5f),
                new Vector2(0f, row3), wideSize, slotStyle: true);
            Ui3DKits.AddSoftShadow(wideCard, new Vector2(0f, -5f));
            RectTransform wRect = wideCard.rectTransform;

            Image wHdr = UiKit.Icon(wRect, "Header", null, new Vector2(0f, 0.5f),
                new Vector2(124f, 42f), new Vector2(176f, 46f));
            Ui3DKits.ApplySprite(wHdr, "soft_bar_rose", new Vector2(176f, 46f), null, preserveAspect: false);
            dayHeaders[6] = wHdr;
            dayLabels[6] = Ui3DKits.MakeText(wHdr.transform, "Label", "第 7 天",
                new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(160f, 38f),
                Ui3DKits.T4, Color.white, TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.CocoaOutline);

            Ui3DKits.MakeText(wRect, "Day7Sub", "七日大奖", new Vector2(0f, 0.5f),
                new Vector2(124f, -24f), new Vector2(180f, 40f), Ui3DKits.T4, Ui3DKits.Rose);

            Image wIco = UiKit.Icon(wRect, "Energy", null, new Vector2(0.5f, 0.5f),
                new Vector2(-86f, 2f), new Vector2(108f, 108f));
            wIco.preserveAspect = true;
            wIco.raycastTarget = false;

            amounts[6] = Ui3DKits.MakeText(wRect, "Amount", "×2", new Vector2(0.5f, 0.5f),
                new Vector2(172f, 2f), new Vector2(300f, 64f), 36, Ink,
                TextAnchor.MiddleLeft, withOutline: false);
            amounts[6].resizeTextForBestFit = true;
            amounts[6].resizeTextMinSize = Ui3DKits.T4;
            amounts[6].resizeTextMaxSize = 36;

            stamps[6] = BuildClaimedStamp(wRect, new Vector2(344f, 60f));
            cards[6] = wideCard;

            // 底部高光泽操作区
            float btnY = -size.y * 0.5f + 112f;
            signButton = Ui3DKits.MakeJellyButton(b, "SignBtn", "soft_bar_lime", "签到领取",
                new Vector2(0.5f, 0.5f), new Vector2(0f, btnY), new Vector2(460f, 106f),
                Ui3DKits.T1, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(signButton.targetGraphic, new Vector2(0f, -5f));
            signLabel = signButton.GetComponentInChildren<Text>();

            doubleButton = Ui3DKits.MakeJellyButton(b, "DoubleBtn", "soft_bar_mango", "双倍签到",
                new Vector2(0.5f, 0.5f), new Vector2(190f, btnY), new Vector2(380f, 106f),
                34, Color.white, leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 52f,
                outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(doubleButton.targetGraphic, new Vector2(0f, -5f));
            doubleLabel = doubleButton.GetComponentInChildren<Text>();
            Sfx.BindClick(doubleButton, OnDouble);
            doubleButton.gameObject.SetActive(false);

            return true;
        }

        static Image BuildClaimedStamp(Transform parent, Vector2 pos)
        {
            Image stamp = UiKit.Icon(parent, "Stamp", null, new Vector2(0.5f, 0.5f), pos, new Vector2(76f, 50f));
            Ui3DKits.ApplySprite(stamp, "soft_bar_lime", new Vector2(76f, 50f), null, preserveAspect: false);
            Ui3DKits.MakeText(stamp.transform, "Tick", "已领", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 2f), new Vector2(64f, 36f), Ui3DKits.T4, Color.white,
                TextAnchor.MiddleCenter, withOutline: true, outlineColor: Ui3DKits.StrokeEmerald);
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
                    string key = wide ? "atelier_card" : (isToday ? "soft_mango" : "lobby_tile");
                    Ui3DKits.ApplySprite(cards[i], key, cards[i].rectTransform.sizeDelta, null, preserveAspect: false);
                    cards[i].color = claimed ? new Color32(206, 217, 249, 255) : wide ? new Color32(255, 241, 183, 255) : Color.white;
                }
                if (dayHeaders[i] != null)
                {
                    string hk = isToday ? "soft_bar_rose" : (wide ? "soft_bar_rose" : "soft_bar_blue");
                    Ui3DKits.ApplySprite(dayHeaders[i], hk, dayHeaders[i].rectTransform.sizeDelta, null, preserveAspect: false);
                    if (dayLabels[i] != null)
                    {
                        dayLabels[i].color = Color.white;
                        Ui3DKits.ResolveCandyTextStyle(hk, out Color strokeCol, out Color gradBot);
                        Ui3DKits.ApplyCandyText(dayLabels[i], strokeCol, 2.2f,
                            useGradient: false, bottomLip: 1.08f, shadowAlpha: 0.22f);
                    }
                }

                PaintReward(i, w.PreviewCheckIn(day));
                if (stamps[i] != null)
                {
                    stamps[i].gameObject.SetActive(claimed);
                    if (claimed) stamps[i].transform.SetAsLastSibling();
                }
            }

            bool showDouble = w.CanDoubleCheckIn;
            RectTransform signRect = signButton != null ? signButton.transform as RectTransform : null;
            float baseY = signRect != null ? signRect.anchoredPosition.y : -532f;

            if (showDouble && doubleButton != null && signRect != null)
            {
                signRect.sizeDelta = new Vector2(346f, 106f);
                signRect.anchoredPosition = new Vector2(-196f, baseY);
                SetJellyState(signButton, signLabel, done ? "今日已签" : "普通签到",
                    done ? "atelier_tab_track" : "soft_bar_lime", !done, !done);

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
                    done ? "atelier_tab_track" : "soft_bar_lime", !done, !done);
                if (doubleButton != null)
                    doubleButton.gameObject.SetActive(false);
            }
        }

        void OnDouble()
        {
            if (adBusy || app.Wardrobe == null) return;
            WardrobeService w = app.Wardrobe;
            if (!w.CanDoubleCheckIn)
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
                    icon.sprite = paper != null ? paper : Ui3DKits.GetSprite("atelier_tab_track", true);
                    icon.preserveAspect = true;
                    icon.color = Color.white;
                    icon.rectTransform.sizeDelta = new Vector2(120f, 154f);
                    if (wide) icon.rectTransform.anchoredPosition = new Vector2(-86f, 2f);
                    Ui3DKits.AddSoftShadow(icon, new Vector2(0f, -4f), new Color(0.45f, 0.22f, 0.36f, 0.22f));
                    if (mark == null)
                        mark = UiKit.Icon(icon.transform, "Mark", null, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one);
                    ItemDef hair = app.Database.Find(WardrobeService.CheckInPrizeId);
                    mark.preserveAspect = true;
                    mark.gameObject.SetActive(hair != null);
                    RectTransform picture = mark.rectTransform;
                    picture.anchorMin = new Vector2(0.15f, 0.14f);
                    picture.anchorMax = new Vector2(0.83f, 0.73f);
                    picture.offsetMin = Vector2.zero;
                    picture.offsetMax = Vector2.zero;
                    if (hair != null)
                        WardrobeStyleCatalog.BindItemIconZeroFlash(mark, hair);
                }
                if (amounts[index] != null)
                {
                    ItemDef hair = app.Database.Find(WardrobeService.CheckInPrizeId);
                    string name = hair != null ? WardrobeStyleCatalog.ItemName(hair) : "樱粉发色";
                    amounts[index].gameObject.SetActive(true);
                    amounts[index].text = name + "图纸";
                    amounts[index].color = Ink;
                }
                return;
            }

            if (mark != null) mark.gameObject.SetActive(false);
            if (amounts[index] != null)
            {
                amounts[index].gameObject.SetActive(true);
                amounts[index].text = index == app.Wardrobe.CheckInRun && !app.Wardrobe.CheckedInToday
                    && app.Wardrobe.Room(grant.mat) == 0 ? "已满" : "×" + grant.count;
                amounts[index].color = wide ? Ui3DKits.Rose : Ui3DKits.Cocoa;
            }
            if (icon == null) return;
            icon.preserveAspect = true;
            icon.color = Color.white;
            icon.sprite = CraftView.MatIcon(app.Database, grant.mat);
            icon.rectTransform.sizeDelta = wide ? new Vector2(100f, 100f) : new Vector2(110f, 110f);
        }

        void OnSign()
        {
            if (adBusy) return;
            int day = app.Wardrobe.CheckIn();
            if (day <= 0)
            {
                Sfx.Play(SfxId.Deny);
                Toast("今天已经签过了");
                return;
            }
            Analytics.CheckIn(day);
            var grant = app.Wardrobe.LastCheckIn;
            if (grant.blueprint || grant.count > 0) FlyGrant(day, grant);
            else Toast("签到成功，该材料库存已满");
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
                    pattern = grant.blueprint ? app.Database.Find(WardrobeService.CheckInPrizeId) : null,
                    count = grant.blueprint ? 0 : grant.count,
                    world = from != null ? from.position : transform.position,
                },
            }, app.Database);
        }
    }
}
