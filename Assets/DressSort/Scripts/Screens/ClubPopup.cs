using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// Phase 1 3D 休闲游戏圈弹窗：
    /// 暖瓷奶油 3D 面板 + 天蓝折耳丝带 + 3D 立体双格礼盘 + 高光泽转发刷新/前往游戏圈/领取大钮。
    /// 完整保留微信原生透明游戏圈按钮叠加与发帖轮询逻辑。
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
        string block;
        int posts = -1;
        bool asking;
        bool shareBusy;
        Coroutine poll;
        Coroutine shareWatch;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(880f, 1020f);
            RectTransform b = BuildShell("游戏圈", size, Ui3DKits.Keys.BtnSky);
            float top = size.y * 0.5f;

            Image hero = UiKit.Icon(b, "HeroClub", Ui3DKits.GetSprite(Ui3DKits.Keys.IcoClub, false),
                new Vector2(0.5f, 0.5f), new Vector2(-318f, top - 16f), new Vector2(114f, 114f));
            hero.preserveAspect = true;
            hero.raycastTarget = false;
            Ui3DKits.AddSoftShadow(hero, new Vector2(0f, -4f));

            Ui3DKits.MakeText(b, "Sub", "每天发一条帖子，领取今天的奖励", new Vector2(0.5f, 0.5f),
                new Vector2(0f, top - 122f), new Vector2(740f, 46f), Ui3DKits.T3, Ui3DKits.CocoaSoft);

            // 今日双格礼盘卡片
            Image card = Ui3DKits.MakeCreamCard(b, "RewardCard", new Vector2(0.5f, 0.5f),
                new Vector2(0f, 116f), new Vector2(680f, 290f), slotStyle: true);
            Ui3DKits.AddSoftShadow(card, new Vector2(0f, -5f));
            rewardCard = card.rectTransform;

            Ui3DKits.MakeText(rewardCard, "CardTitle", "今日专属好礼", new Vector2(0.5f, 1f),
                new Vector2(0f, -34f), new Vector2(400f, 44f), Ui3DKits.T3, Ui3DKits.Cocoa);

            rewardLabel = Ui3DKits.MakeText(rewardCard, "RewardFallback", "", new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(560f, 48f), Ui3DKits.T3, Ui3DKits.Cocoa);
            rewardLabel.gameObject.SetActive(false);

            refreshButton = Ui3DKits.MakeJellyButton(b, "RefreshBtn", Ui3DKits.Keys.BtnRose, "转发换一次",
                new Vector2(0.5f, 0.5f), new Vector2(0f, -104f), new Vector2(390f, 84f),
                Ui3DKits.T2, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(refreshButton.targetGraphic, new Vector2(0f, -4f));
            Sfx.BindClick(refreshButton, OnRefresh);

            taskLabel = Ui3DKits.MakeText(b, "TaskStatus", "今日发帖  0/1", new Vector2(0.5f, 0.5f),
                new Vector2(0f, -206f), new Vector2(720f, 52f), Ui3DKits.T2, Ui3DKits.Cocoa);

            float btnY = -346f;
            goButton = Ui3DKits.MakeJellyButton(b, "GoBtn", Ui3DKits.Keys.BtnSky, "去游戏圈",
                new Vector2(0.5f, 0.5f), new Vector2(-188f, btnY), new Vector2(340f, 104f),
                34, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(goButton.targetGraphic, new Vector2(0f, -5f));

            claimButton = Ui3DKits.MakeJellyButton(b, "ClaimBtn", Ui3DKits.Keys.BtnMint, "领取",
                new Vector2(0.5f, 0.5f), new Vector2(188f, btnY), new Vector2(340f, 104f),
                34, Color.white, outlineText: true, pressedScale: 0.94f);
            Ui3DKits.AddSoftShadow(claimButton.targetGraphic, new Vector2(0f, -5f));
            claimLabel = claimButton.GetComponentInChildren<Text>();

            return true;
        }

        protected override void OnOpen()
        {
            WxBridge.EnsurePrivacy(null);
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
            Ask();
            if (WxBridge.CanUseClub) StartCoroutine(PlaceClubButton());
        }

        void OnEnable()
        {
            GameClubService.Hook();
            GameClubService.Shown += OnBack;
        }

        void OnDisable()
        {
            GameClubService.Shown -= OnBack;
        }

        void OnDestroy()
        {
            WxBridge.HideClubButton();
        }

        IEnumerator PlaceClubButton()
        {
            yield return null;
            if (goButton == null) yield break;
            WxBridge.ShowClubButton(WxBridge.ScreenRect((RectTransform)goButton.transform));
        }

        void OnBack()
        {
            if (this == null) return;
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
                Ask();
            }
        }

        void Ask()
        {
            if (asking || app.Wardrobe.ClubClaimedToday) return;
            asking = true;
            GameClubService.DailyPosts((count, err) =>
            {
                asking = false;
                if (this == null) return;
                block = null;
                if (err != null)
                {
                    Debug.LogWarning("[GameClub] " + err);
                    if (err.IndexOf("隐私", StringComparison.Ordinal) >= 0)
                        block = "需同意隐私协议后才能同步发帖";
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
                SetJellyState(claimButton, claimLabel, "领取", Ui3DKits.Keys.PanelCream, false, true);
                return;
            }
            int done = claimed ? 1 : Mathf.Clamp(posts, 0, 1);
            if (taskLabel != null)
                taskLabel.text = claimed ? "今天的奖励已经领走啦" : "今日发帖  " + done + "/1";
            bool ready = !claimed && posts > 0;
            SetJellyState(claimButton, claimLabel, claimed ? "已领取" : "领取",
                ready ? Ui3DKits.Keys.BtnMint : Ui3DKits.Keys.PanelCream,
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
                new Vector2(0f, -22f), new Vector2(560f, 180f));

            DrawOfferSlot(host, -138f, offer.mat0, offer.count0);
            DrawOfferSlot(host, 138f, offer.mat1, offer.count1);
            SyncRefresh(offer);
        }

        void DrawOfferSlot(Transform parent, float x, int mat, int count)
        {
            Sprite sprite = mat < 0
                ? Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoEnergy, app.Database != null ? app.Database.iconHomeEnergy : null, out _)
                : CraftView.MatIcon(app.Database, mat);
            Image well = Ui3DKits.MakeCreamCard(parent, "Slot", new Vector2(0.5f, 0.5f),
                new Vector2(x, 0f), new Vector2(210f, 166f), slotStyle: false);
            Image icon = UiKit.Icon(well.transform, "Icon", sprite, new Vector2(0.5f, 0.5f),
                new Vector2(0f, 20f), new Vector2(92f, 92f));
            icon.preserveAspect = true;
            if (icon.sprite == null)
            {
                icon.sprite = UiKit.Circle;
                icon.color = Ui3DKits.Gold;
            }
            Ui3DKits.MakeText(well.transform, "Count", "×" + count, new Vector2(0.5f, 0f),
                new Vector2(0f, 34f), new Vector2(180f, 44f), Ui3DKits.T2, Ui3DKits.Cocoa);
        }

        void SyncRefresh(WardrobeService.ClubOffer offer)
        {
            if (refreshButton == null) return;
            bool claimed = app.Wardrobe.ClubClaimedToday;
            refreshButton.gameObject.SetActive(!claimed);
            bool canRefresh = !claimed && !offer.refreshed && !shareBusy;
            Text label = refreshButton.GetComponentInChildren<Text>();
            SetJellyState(refreshButton, label, offer.refreshed ? "已经换过" : "转发换一次",
                canRefresh ? Ui3DKits.Keys.BtnRose : Ui3DKits.Keys.PanelCream,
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
            Toast("游戏圈要在微信里打开");
        }

        void OnClaim()
        {
            if (app.Wardrobe.ClubClaimedToday) { Sfx.Play(SfxId.Deny); Toast("今天已经领过了"); return; }
            if (posts <= 0)
            {
                Sfx.Play(SfxId.Deny);
                Toast(!string.IsNullOrEmpty(block) ? block : (asking ? "正在查询发帖记录…" : "先去游戏圈发一条帖子"));
                if (!asking) Ask();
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
                ? Ui3DKits.GetSpriteOr(Ui3DKits.Keys.IcoEnergy, app.Database != null ? app.Database.iconHomeEnergy : null, out _)
                : CraftView.MatIcon(app.Database, mat);
        }
    }
}
