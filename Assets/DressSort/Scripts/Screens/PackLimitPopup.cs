using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public sealed class PackLimitPopup : PopupView
    {
        const string Scene = "pack_extra_trip";
        long ticket;
        Button watch;
        Text detail;
        bool busy;

        public bool IsCurrent => ticket == app.Wardrobe.PackTicket && !app.Wardrobe.HasPackInProgress;

        protected override bool BuildUi3D()
        {
            ticket = app.Wardrobe.PackTicket;
            bool offer = app.Wardrobe.CanWatchForPack;
            var center = Vector2.one * .5f;
            var card = BuildShell(offer ? "专车加赛" : "明天再来", new Vector2(820, 754),
                offer ? Ui3DKits.Keys.BtnRose : Ui3DKits.Keys.BtnSky);
            UiKit.Icon(card, "Hero", Ui3DKits.GetSprite(offer ? "lobby_event" : "cloud_kitten"),
                center, Vector2.up * 151, offer ? Vector2.one * 230 : new Vector2(275, 233));
            if (offer)
            {
                var bonus = UiKit.Icon(card, "Bonus", null, center, new Vector2(105, 74), new Vector2(144, 78));
                Ui3DKits.ApplySprite(bonus, "soft_bar_blue", bonus.rectTransform.sizeDelta, null, false);
                Ui3DKits.MakeText(bonus.transform, "Amount", "+1", center, Vector2.up * 5,
                    new Vector2(120, 67), 46, Color.white, withOutline: true, outlineColor: Ui3DKits.StrokeTeal);
            }
            string title = offer ? "今天的 " + WardrobeService.PackPlaysPerDay + " 次免费挑战已用完" : "今天的挑战次数已用完";
            Ui3DKits.MakeText(card, "Message", title, center, Vector2.down * 23,
                new Vector2(734, 78), 45, Ink, withOutline: false);
            string hint = offer ? "每天可加赛 1 次，不消耗体力" : "明天又有 " + WardrobeService.PackPlaysPerDay + " 次免费挑战";
            detail = Ui3DKits.MakeBodyText(card, "Detail", hint,
                center, Vector2.down * 94, new Vector2(730, 68), 37, Ui3DKits.Cocoa);
            if (offer)
            {
                watch = Ui3DKits.MakeJellyButton(card, "Watch", "hero_btn_emerald", "看广告再玩一次",
                    center, Vector2.down * 239, new Vector2(639, 147), 52, Color.white,
                    leadingIconKey: Ui3DKits.Keys.IcoAdPlay, iconSize: 76, onClick: Watch);
                watch.gameObject.AddComponent<Ui3DBreathe>();
            }
            else
                Ui3DKits.MakeJellyButton(card, "Done", "soft_bar_blue", "知道了",
                    center, Vector2.down * 239, new Vector2(460, 132), 51, Color.white, onClick: Close);
            return true;
        }

        void Watch()
        {
            if (busy || !isActiveAndEnabled || app.PageCovered) return;
            if (!IsCurrent || !app.Wardrobe.CanWatchForPack) { RefreshHome(); return; }
            busy = true;
            watch.interactable = closeButton.interactable = false;
            detail.text = "正在打开广告…";
            const string unit = WxBridge.ActivityAdUnitId;
            Analytics.AdRequest(Scene, unit);
            WxBridge.ShowRewarded(unit, () =>
            {
                if (!this || !isActiveAndEnabled) return;
                Analytics.AdShow(Scene, unit);
                Analytics.AdClose(Scene, unit, true);
                if (!app.Wardrobe.TryBeginBonusPack(ticket)) { RefreshHome(); return; }
                Analytics.PackStart(app.Wardrobe.PackTrip);
                Close(false);
                app.Show(ScreenId.Pack);
            }, early =>
            {
                if (!this || !isActiveAndEnabled) return;
                if (early) Analytics.AdClose(Scene, unit, false);
                else Analytics.AdError(Scene, unit, "load_or_show_failed");
                if (!IsCurrent) { RefreshHome(); return; }
                busy = false;
                watch.interactable = closeButton.interactable = true;
                detail.text = early ? "广告没看完，加赛机会还在" : "广告暂未准备好，请稍后再试";
            });
        }

        void RefreshHome()
        {
            Close(false);
            changed?.Invoke();
        }
    }
}
