using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 微信原生游戏圈按钮与每日发帖奖励。
    /// </summary>
    public class ClubPopup : PopupView
    {
        static readonly float[] ShowPolls = { 0f, 1.5f, 4f, 8f };

        public Text taskLabel;
        public Text rewardLabel;
        public Button goButton;
        public Button claimButton;
        public Text claimLabel;
        public Sprite claimReady;
        public Sprite claimDone;

        RectTransform rewardCard;
        Button refreshButton;
        static ClubPopup buttonOwner;
        Vector2Int screenSize;
        Rect safeArea;
        bool opened;
        string block;
        bool needsSetting;
        int posts = -1;
        bool asking;
        bool shareBusy;
        Coroutine poll;
        Coroutine shareWatch;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(880f, 1020f);
            RectTransform b = Salon("游戏圈", size, "soft_bar_blue", "salon_circle");
            float top = size.y * .5f;

            Ui3DKits.MakeText(b, "Sub", "在游戏圈发帖 1 次，即可领奖", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 122f), new Vector2(740f, 46f), Ui3DKits.T3, Ink);

            // 今日双格礼盘卡片
            Image card = Ui3DKits.MakeCreamCard(b, "RewardCard", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 104f), new Vector2(752f, 342f), slotStyle: true);
            Ui3DKits.ApplySprite(card, "atelier_card", card.rectTransform.sizeDelta);
            Ui3DKits.AddSoftShadow(card, new Vector2(0f, -5f));
            rewardCard = card.rectTransform;

            Ui3DKits.MakeText(rewardCard, "CardTitle", "今日奖励", new Vector2(0.5f, 1f),
                new Vector2(0f, -46f), new Vector2(400f, 44f), 34, Ink);

            rewardLabel = Ui3DKits.MakeText(rewardCard, "RewardFallback", "", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(560f, 48f), 34, Ink);
            rewardLabel.gameObject.SetActive(false);

            refreshButton = Ui3DKits.MakeJellyButton(b, "RefreshBtn", "soft_bar_rose", "转发换一次",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -128f), new Vector2(396f, 90f),
                Ui3DKits.T2, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(refreshButton.targetGraphic, new Vector2(0f, -4f));
            Sfx.BindClick(refreshButton, OnRefresh);

            taskLabel = Ui3DKits.MakeText(b, "TaskStatus", "今日发帖  0/1", new Vector2(0.5f, 0.5f),
                new Vector2(0f, -226f), new Vector2(720f, 52f), 36, Ink);

            float btnY = -346f;
            goButton = Ui3DKits.MakeJellyButton(b, "GoBtn", "soft_bar_blue", "去游戏圈",
                new Vector2(0.5f, 0.5f), new Vector2(-188f, btnY), new Vector2(352f, 118f),
                34, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(goButton.targetGraphic, new Vector2(0f, -5f));

            claimButton = Ui3DKits.MakeJellyButton(b, "ClaimBtn", "soft_bar_lime", "领取",
                new Vector2(0.5f, 0.5f), new Vector2(188f, btnY), new Vector2(352f, 118f),
                34, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(claimButton.targetGraphic, new Vector2(0f, -5f));
            claimLabel = claimButton.GetComponentInChildren<Text>();

            return true;
        }

        protected override void OnOpen()
        {
            if (goButton != null)
            {
                goButton.onClick.RemoveAllListeners();
                Sfx.BindClick(goButton, OnGo);
            }
            if (claimButton != null)
            {
                claimButton.onClick.RemoveAllListeners();
                Sfx.BindClick(claimButton, OnClaim);
            }
            PaintReward();
            Refresh();
        }

        protected override void OnOpened()
        {
            opened = true;
            PlaceClubButton();
            Ask();
        }

        void OnEnable()
        {
            GameClubService.Hook();
            GameClubService.Shown += OnBack;
            if (opened) PlaceClubButton();
        }

        void OnDisable()
        {
            GameClubService.Shown -= OnBack;
            if (poll != null) StopCoroutine(poll);
            poll = null;
            if (buttonOwner != this) return;
            buttonOwner = null;
            WxBridge.HideClubButton();
        }

        void LateUpdate()
        {
            if (buttonOwner == this && (Screen.width != screenSize.x ||
                Screen.height != screenSize.y || Screen.safeArea != safeArea))
                PlaceClubButton();
        }

        bool PlaceClubButton()
        {
            if (!opened || !WxBridge.CanUseClub || !isActiveAndEnabled || goButton == null) return false;
            Canvas.ForceUpdateCanvases();
            screenSize = new Vector2Int(Screen.width, Screen.height);
            safeArea = Screen.safeArea;
            buttonOwner = this;
            return WxBridge.ShowClubButton(WxBridge.ScreenRect((RectTransform)goButton.transform));
        }

        void OnBack()
        {
            if (!opened || !isActiveAndEnabled) return;
            PlaceClubButton();
            if (poll != null) StopCoroutine(poll);
            poll = StartCoroutine(PollAfterShow());
        }

        IEnumerator PollAfterShow()
        {
            float last = 0f;
            foreach (float at in ShowPolls)
            {
                if (app.Wardrobe.ClubClaimedToday || posts > 0) yield break;
                if (at > last) yield return new WaitForSecondsRealtime(at - last);
                last = at;
                Ask(GameClubService.Query.Passive);
            }
        }

        void Ask(GameClubService.Query mode = GameClubService.Query.Open)
        {
            if (asking || app.Wardrobe.ClubClaimedToday || posts > 0) return;
            // Returning polls may recover transient network errors. They never ask for consent.
            if (mode == GameClubService.Query.Passive && (needsSetting || !WxBridge.PrivacyAgreed)) return;
            asking = true;
            GameClubService.DailyPosts(mode, () => this != null && isActiveAndEnabled, (count, err) =>
            {
                if (this == null) return;
                asking = false;
                block = null;
                needsSetting = err == WxBridge.ClubDenied;
                if (err != null)
                {
                    Debug.LogWarning("[GameClub] " + err);
                    if (err.Contains("errno 112")) block = "游戏圈信息暂不可用";
                    else if (needsSetting) block = "授权游戏圈信息后可同步发帖";
                    else if (err.Contains("隐私")) block = "需同意隐私协议后才能同步发帖";
                    else block = "发帖记录同步失败，请重试";
                }
                else posts = Mathf.Max(posts, count);
                Refresh();
            });
        }

        void Refresh()
        {
            bool claimed = app.Wardrobe.ClubClaimedToday;
            if (!claimed && posts <= 0 && !string.IsNullOrEmpty(block))
            {
                if (taskLabel != null) taskLabel.text = block;
                SetJellyState(claimButton, claimLabel, needsSetting ? "去授权" : "重试", "soft_bar_lime", true, true);
                return;
            }
            int done = claimed ? 1 : Mathf.Clamp(posts, 0, 1);
            if (taskLabel != null)
                taskLabel.text = claimed ? "今天的奖励已经领走啦" : "今日发帖  " + done + "/1";
            bool ready = !claimed && posts > 0;
            SetJellyState(claimButton, claimLabel, claimed ? "已领取" : "领取",
                ready ? "soft_bar_lime" : "atelier_tab_track",
                lightText: ready, interactable: !claimed);
        }

        void PaintReward()
        {
            WardrobeService.ClubOffer offer = app.Wardrobe.EnsureClubOffer();
            Transform card = rewardCard != null ? (Transform)rewardCard : (rewardLabel != null ? rewardLabel.transform.parent : null);
            if (card == null) return;
            Transform old = card.Find("ClubIcons");
            if (old != null) UiKit.Discard(old);
            if (!offer.ready)
            {
                SyncRefresh(offer);
                return;
            }

            RectTransform host = UiKit.Rect(card, "ClubIcons", new Vector2(0.5f, 0.5f),
                new Vector2(0f, -18f), new Vector2(560f, 180f));

            DrawOfferSlot(host, -138f, offer.mat0, offer.count0);
            DrawOfferSlot(host, 138f, offer.mat1, offer.count1);
            SyncRefresh(offer);
        }

        void DrawOfferSlot(Transform parent, float x, int mat, int count)
        {
            Sprite sprite = mat < 0
                ? Ui3DKits.GetSpriteOr("lobby_energy", app.Database != null ? app.Database.iconHomeEnergy : null, out _)
                : CraftView.MatIcon(app.Database, mat);
            Image well = Ui3DKits.MakeCreamCard(parent, "Slot", new Vector2(0.5f, 0.5f),
                new Vector2(x, 0f), new Vector2(234f, 206f), slotStyle: false);
            Ui3DKits.ApplySprite(well, "atelier_niche", well.rectTransform.sizeDelta);
            Image icon = UiKit.Icon(well.transform, "Icon", sprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 24f), new Vector2(128f, 128f));
            icon.preserveAspect = true;
            if (icon.sprite == null)
            {
                icon.sprite = UiKit.Circle;
                icon.color = Ui3DKits.Gold;
            }
            Ui3DKits.MakeText(well.transform, "Count", "×" + count, new Vector2(0.5f, 0f),
                new Vector2(0f, 34f), new Vector2(180f, 44f), 36, Ink);
        }

        void SyncRefresh(WardrobeService.ClubOffer offer)
        {
            if (refreshButton == null) return;
            bool claimed = app.Wardrobe.ClubClaimedToday;
            refreshButton.gameObject.SetActive(!claimed);
            bool canRefresh = !claimed && !offer.refreshed && !shareBusy;
            Text label = refreshButton.GetComponentInChildren<Text>();
            SetJellyState(refreshButton, label, offer.refreshed ? "已经换过" : "转发换一次",
                canRefresh ? "soft_bar_rose" : "atelier_tab_track",
                lightText: canRefresh, interactable: canRefresh);
        }

        void OnRefresh()
        {
            if (shareBusy || app.Wardrobe.ClubClaimedToday || app.Wardrobe.ClubRefreshUsed)
            {
                Sfx.Play(SfxId.Deny);
                if (app.Wardrobe.ClubRefreshUsed) Toast("今天已经换过了");
                return;
            }
            shareBusy = true;
            if (refreshButton != null) refreshButton.interactable = false;
            ShareCard card = ShareCards.Pick();
            if (shareWatch != null) StopCoroutine(shareWatch);
            shareWatch = StartCoroutine(UnlockShareLater());
            WxBridge.Share(card.title, card.image, () =>
            {
                shareBusy = false;
                if (shareWatch != null) StopCoroutine(shareWatch);
                if (this == null) return;
                if (!app.Wardrobe.RefreshClubOffer())
                {
                    PaintReward();
                    return;
                }
                PaintReward();
                Sfx.Play(SfxId.Heart);
            }, "gameclub_refresh");
        }

        IEnumerator UnlockShareLater()
        {
            yield return new WaitForSecondsRealtime(25f);
            shareBusy = false;
            if (this == null) yield break;
            PaintReward();
        }

        void OnGo()
        {
            if (!WxBridge.CanUseClub) { Toast("游戏圈要在微信里打开"); return; }
            if (opened) Toast(PlaceClubButton() ? "请再点一次去游戏圈" : "游戏圈暂不可用，请重试");
        }

        void OnClaim()
        {
            if (app.Wardrobe.ClubClaimedToday) { Sfx.Play(SfxId.Deny); Toast("今天已经领过了"); return; }
            if (posts <= 0)
            {
                if (asking) { Toast("正在查询发帖记录…"); return; }
                if (block == null) Toast("先去游戏圈发一条帖子");
                Ask(needsSetting ? GameClubService.Query.Settings : GameClubService.Query.Open);
                return;
            }
            WardrobeService.ClubOffer offer = app.Wardrobe.EnsureClubOffer();
            if (!app.Wardrobe.ClaimClub()) return;
            FlyOffer(offer);
            PaintReward();
            changed?.Invoke();
            Refresh();
        }

        void FlyOffer(WardrobeService.ClubOffer offer)
        {
            var bits = new RewardFly.Bit[2];
            Transform host = rewardCard != null ? rewardCard.Find("ClubIcons") : null;
            int seen = 0;
            if (host != null)
            {
                Image[] imgs = host.GetComponentsInChildren<Image>(true);
                for (int i = 0; i < imgs.Length && seen < 2; i++)
                {
                    if (imgs[i].gameObject.name != "Icon") continue;
                    bits[seen].world = imgs[i].transform.position;
                    bits[seen].sprite = imgs[i].sprite;
                    seen++;
                }
            }
            FillBit(ref bits[0], offer.mat0, offer.count0, seen > 0);
            FillBit(ref bits[1], offer.mat1, offer.count1, seen > 1);
            RewardFly.Play(this, bits, app.Database);
        }

        void FillBit(ref RewardFly.Bit bit, int mat, int count, bool placed)
        {
            bit.count = count;
            bit.energy = mat < 0;
            if (!placed) bit.world = transform.position;
            if (bit.sprite != null) return;
            bit.sprite = mat < 0
                ? Ui3DKits.GetSpriteOr("lobby_energy", app.Database != null ? app.Database.iconHomeEnergy : null, out _)
                : CraftView.MatIcon(app.Database, mat);
        }
    }
}
