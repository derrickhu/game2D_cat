using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>每天四个独立目标，奖励按完成的目标数领取。</summary>
    public class QuestPopup : PopupView
    {
        public RectTransform content;
        public ScrollRect scroll;
        public Text progressLabel;
        public Text footerLabel;
        public Sprite rowSprite;
        public Sprite badgeSprite;
        public Sprite claimSprite;
        public Sprite doneSprite;

        static readonly Vector2 Mid = Vector2.one * .5f;
        int shownDay;
        float nextCheck;

        protected override bool BuildUi3D()
        {
            var size = new Vector2(920, 1280);
            RectTransform b = Salon("每日任务", size, "soft_bar_blue", "salon_quest");
            progressLabel = Ui3DKits.MakeText(b, "Progress", "", Mid, new Vector2(-184, 500),
                new Vector2(410, 66), 40, Ink, TextAnchor.MiddleLeft);
            footerLabel = Ui3DKits.MakeText(b, "Reset", "每天 0 点刷新", Mid, new Vector2(209, 499),
                new Vector2(360, 54), 31, Ui3DKits.CocoaMuted, TextAnchor.MiddleRight);
            content = UiKit.Rect(b, "Content", Mid, Vector2.zero, size);
            return true;
        }

        protected override void OnOpen()
        {
            Fill();
            CloudSync.Imported += Fill;
        }

        void OnDestroy() => CloudSync.Imported -= Fill;

        void Update()
        {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1;
            if (shownDay != WardrobeService.TaskDay) Fill();
        }

        void Fill()
        {
            shownDay = WardrobeService.TaskDay;
            int count = app.Wardrobe.DailyCount;
            progressLabel.text = "今日完成  " + count + " / " + TaskCatalog.GoalCount;
            for (int i = content.childCount - 1; i >= 0; i--)
                UiKit.Discard(content.GetChild(i));
            for (int slot = 0; slot < TaskCatalog.GoalCount; slot++) BuildGoal(slot);
            for (int tier = 0; tier < TaskCatalog.TierCount; tier++) BuildGift(tier, count);
        }

        static (string icon, string title, string hint, string action) Copy(TaskCatalog.Goal goal)
        {
            switch (goal)
            {
                case TaskCatalog.Goal.Clear: return ("lobby_star", "通过 1 关", "进关消耗 " + WardrobeService.EnergyPerLevel + " 点体力", "去闯关");
                case TaskCatalog.Goal.Pack: return ("lobby_event", "参加 1 次活动", "移衣、补充或上车一次", "去活动");
                case TaskCatalog.Goal.Dress: return ("berry_hanger", "保存 1 次搭配", "在装扮页点「保存搭配」", "去装扮");
                case TaskCatalog.Goal.Tool: return ("berry_shuffle", "使用 1 次道具", "进关后看视频使用道具", "去闯关");
                case TaskCatalog.Goal.CheckIn: return ("lobby_checkin", "签到 1 次", "领取今天的签到奖励", "去签到");
                default: return ("lobby_event", "送出 1 辆车", "在活动中装满一辆车", "去活动");
            }
        }

        RectTransform Card(string name, Vector2 position, Vector2 size, Color tint)
        {
            Image card = Ui3DKits.MakeCreamCard(content, name, Mid, position, size, slotStyle: true);
            Ui3DKits.ApplySprite(card, "atelier_card", size);
            card.color = tint;
            Ui3DKits.AddSoftShadow(card, new Vector2(0, -4));
            return card.rectTransform;
        }

        void BuildGoal(int slot)
        {
            TaskCatalog.Goal goal = app.Wardrobe.DailyGoal(slot);
            bool done = app.Wardrobe.DailyDone(slot);
            var info = Copy(goal);
            var row = Card("Row" + slot, new Vector2(0, 380 - 155 * slot), new Vector2(812, 141),
                done ? new Color32(223, 238, 255, 255) : Color.white);
            var icon = UiKit.Icon(row, "Icon", Ui3DKits.GetSprite(info.icon), Mid,
                new Vector2(-323, 4), Vector2.one * 103);
            icon.preserveAspect = true;
            if (goal == TaskCatalog.Goal.Dress && app.Wardrobe.EquippedDress != null)
                WardrobeStyleCatalog.BindItemIconZeroFlash(icon, app.Wardrobe.EquippedDress);
            Ui3DKits.MakeText(row, "Name", info.title, Mid, new Vector2(-53, 28),
                new Vector2(380, 57), 39, Ink, TextAnchor.MiddleLeft);
            Ui3DKits.MakeText(row, "Hint", info.hint, Mid, new Vector2(-53, -24),
                new Vector2(380, 47), 29, Ui3DKits.CocoaMuted, TextAnchor.MiddleLeft);
            if (done)
            {
                UiKit.Icon(row, "Tick", Ui3DKits.GetSprite("stage_done"), Mid,
                    new Vector2(216, 4), Vector2.one * 56).preserveAspect = true;
                Ui3DKits.MakeText(row, "Done", "已完成", Mid, new Vector2(312, 4),
                    new Vector2(132, 60), 35, new Color32(19, 120, 112, 255));
                return;
            }
            int day = shownDay;
            Button go = Ui3DKits.MakeJellyButton(row, "Go", "soft_bar_blue", info.action, Mid,
                new Vector2(280, 3), new Vector2(196, 94), 36, Color.white);
            Sfx.BindClick(go, () =>
            {
                if (day != WardrobeService.TaskDay || app.Wardrobe.DailyDone(slot)
                    || goal != app.Wardrobe.DailyGoal(slot)) { Fill(); return; }
                go.interactable = false;
                Close(false);
                app.PanelOf<HomePanel>(ScreenId.Home).GoDaily(goal);
            });
        }

        void BuildGift(int tier, int count)
        {
            WardrobeService w = app.Wardrobe;
            int required = TaskCatalog.Required(tier);
            bool claimed = w.DailyClaimed(tier);
            bool ready = w.CanClaimDaily(tier);
            var gift = Card("Gift" + tier, new Vector2(tier == 0 ? -208 : 208, -378),
                new Vector2(394, 394), ready ? new Color32(255, 240, 205, 255) : Color.white);
            Ui3DKits.MakeText(gift, "Goal", "完成 " + required + " 项", Mid, new Vector2(0, 145),
                new Vector2(340, 54), 35, Ink);
            var icon = UiKit.Icon(gift, "Prize", Ui3DKits.GetSprite(ButtonWalletView.IconKey),
                Mid, new Vector2(0, 49), Vector2.one * 122);
            icon.preserveAspect = true;
            icon.color = ButtonWalletView.Green;
            Ui3DKits.AddSoftShadow(icon, Vector2.down * 5, new Color(.10f, .17f, .42f, .26f));
            Ui3DKits.MakeText(gift, "Count", "×" + TaskCatalog.ButtonsFor(tier), Mid,
                new Vector2(0, -40), new Vector2(292, 56), 43, Ink);
            if (!ready)
            {
                string status = claimed ? "已领取" : count >= required ? "余额已满" : "还差 " + (required - count) + " 项";
                Ui3DKits.MakeText(gift, "Status", status, Mid, new Vector2(0, -118),
                    new Vector2(292, 70), 36, claimed ? new Color32(19, 120, 112, 255) : Ui3DKits.CocoaMuted);
                return;
            }
            int day = shownDay;
            Button claim = Ui3DKits.MakeJellyButton(gift, "Claim", "soft_bar_lime", "领取", Mid,
                new Vector2(0, -118), new Vector2(283, 94), 38, Color.white);
            Sfx.BindClick(claim, () =>
            {
                if (!w.TryClaimDaily(tier, day, out int granted)) { Fill(); return; }
                Analytics.QuestClaim(tier, w.DailyCount, granted);
                var target = app.PanelOf<HomePanel>(ScreenId.Home)?.ButtonTarget;
                var bit = new RewardFly.Bit
                {
                    sprite = icon.sprite, tint = icon.color, count = granted, world = icon.transform.position,
                    aimed = target != null, aim = target != null ? target.position : Vector3.zero
                };
                RewardFly.Play(this, new[] { bit }, app.Database);
                changed?.Invoke();
                Fill();
            });
        }
    }
}
