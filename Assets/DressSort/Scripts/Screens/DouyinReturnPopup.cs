using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    public sealed class SidebarPopup : DouyinReturnPopup { protected override bool Sidebar => true; }
    public sealed class DesktopPopup : DouyinReturnPopup { protected override bool Sidebar => false; }

    public abstract class DouyinReturnPopup : PopupView
    {
        protected abstract bool Sidebar { get; }
        Button action;
        Text line, caption;
        bool adding;
        RectTransform rewards;

        protected override bool BuildUi3D()
        {
            var mid = Vector2.one * .5f;
            var board = Salon(Sidebar ? "侧边栏好礼" : "桌面好礼", new Vector2(854, 772),
                Sidebar ? "soft_bar_blue" : "soft_bar_rose", Sidebar ? "atelier_gift" : "lobby_cat");
            line = Ui3DKits.MakeBodyText(board, "Hint", "", mid, Vector2.up * 185, new Vector2(812,100),
                39, Ink, TextAnchor.MiddleCenter);
            if (Sidebar) BuildEnergy(mid);
            else BuildMaterials(mid);
            action = Ui3DKits.MakeJellyButton(board, "ReturnAction", "soft_bar_lime", "", mid,
                Vector2.down * 245, new Vector2(520,132), 49, Color.white, onClick: Act);
            caption = action.GetComponentInChildren<Text>();
            return true;
        }

        void BuildEnergy(Vector2 mid)
        {
            var slot = UiKit.Icon(board, "Reward", Ui3DKits.GetSprite("lobby_slot"), mid,
                Vector2.down * 4, Vector2.one * 238);
            slot.raycastTarget = false;
            var bolt = UiKit.Icon(slot.transform,"Energy",Ui3DKits.GetSprite("lobby_energy"),mid,
                Vector2.up * 11,Vector2.one * 156);
            bolt.raycastTarget = false;
            var amount = UiKit.Icon(slot.transform,"Amount",Ui3DKits.GetSprite("soft_bar_rose"),
                new Vector2(.5f,0), Vector2.up * 13, new Vector2(128,65));
            amount.preserveAspect = false;
            Ui3DKits.MakeText(amount.transform, "Count", "×1", mid, Vector2.up * 3, new Vector2(112,60),
                38, Color.white, TextAnchor.MiddleCenter);
        }

        void BuildMaterials(Vector2 mid)
        {
            int[] gift = CraftCatalog.DesktopGift();
            int count = System.Array.FindAll(gift, n => n > 0).Length;
            float spacing = Mathf.Min(223, 758f / count);
            rewards = UiKit.Rect(board, "Materials", mid, Vector2.zero, new Vector2(758, 250));
            float x = -.5f * (count - 1) * spacing;
            for (int m = 0; m < gift.Length; ++m)
            {
                if (gift[m] == 0) continue;
                var item = UiKit.Rect(rewards, CraftCatalog.MatKeys[m], mid, Vector2.right * x, new Vector2(spacing, 250));
                var icon = UiKit.Icon(item, "Icon", CraftView.MatIcon(app.Database, m), mid,
                    Vector2.up * 25, Vector2.one * 178);
                icon.raycastTarget = false;
                Ui3DKits.AddSoftShadow(icon, Vector2.down * 5);
                Ui3DKits.MakeText(item, "Count", CraftCatalog.MatNames[m] + " ×" + gift[m], mid,
                    Vector2.down * 99, new Vector2(spacing, 60), 38, Ink, withOutline: false);
                x += spacing;
            }
        }

        System.Collections.IEnumerator Celebrate()
        {
            for (float t = 0; t < .44f; t += Time.unscaledDeltaTime)
            {
                for (int i = 0; i < rewards.childCount; i++)
                {
                    float k = Mathf.Clamp01((t - .065f * i) / .28f);
                    rewards.GetChild(i).localScale = Vector3.one * (1 + .105f * Mathf.Sin(Mathf.PI * k));
                }
                yield return null;
            }
            foreach (Transform item in rewards) item.localScale = Vector3.one;
        }

        protected override void OnOpen()
        {
            DouyinBridge.StateChanged += Paint;
            if (!Sidebar) DouyinBridge.CheckShortcut();
            Paint();
        }

        void OnDestroy() => DouyinBridge.StateChanged -= Paint;

        void Paint()
        {
            if (!this || !action) return;
            bool claimed = app.Wardrobe.ClaimedDouyin(Sidebar);
            bool ready = app.Wardrobe.CanClaimDouyin(Sidebar);
            adding = !Sidebar && !claimed && !DouyinBridge.ShortcutAdded;
            if (Sidebar)
                line.text = "每天从抖音侧边栏进入游戏，领 1 点体力";
            else if (claimed)
                line.text = "材料已放入工坊";
            else if (adding)
                line.text = "首次添加到桌面，领取工坊材料";
            else if (ready)
                line.text = "添加成功，快收下这份好礼吧！";
            else
            {
                var gift = CraftCatalog.DesktopGift();
                int m = -1;
                for (int i = 0; i < gift.Length; i++)
                    if (gift[i] > app.Wardrobe.Room(i)) { m = i; break; }
                line.text = m < 0 ? "暂时无法领取" : "请先去工坊用掉一些" + CraftCatalog.MatNames[m];
            }
            bool enabled = ready || adding || (Sidebar && !claimed && DouyinBridge.SidebarSupported);
            string label = claimed ? (Sidebar ? "今日已领取" : "已领取") :
                ready ? (Sidebar ? "领取体力" : "领取材料") :
                adding ? "添加到桌面" : Sidebar ? "去侧边栏" : "空间不足";
            SetJellyState(action, caption, label, !enabled ? "soft_bar_slate" :
                ready ? "soft_bar_lime" : "soft_bar_blue", true, enabled);
            if (!Sidebar) DouyinBridge.BindAddShortcutGesture((RectTransform)action.transform, adding ? (System.Action<bool, string>)Added : null);
        }

        void Added(bool ok, string reason)
        {
            if (!this) return;
            if (!ok) Toast(reason == "gesture_retry" ? "请再点一次添加" : "暂时无法添加到桌面");
            Paint();
        }

        void Act()
        {
            if (app.Wardrobe.ClaimDouyin(Sidebar))
            {
                Paint();
                changed?.Invoke();
                Sfx.Play(Sidebar ? SfxId.Heart : SfxId.Claim);
                if (!Sidebar) StartCoroutine(Celebrate());
                return;
            }
            if (Sidebar && DouyinBridge.SidebarSupported && !app.Wardrobe.ClaimedDouyin(true))
                DouyinBridge.NavigateToSidebar((ok, _) => { if (this && !ok) Toast("暂时无法打开侧边栏"); });
            else if (adding)
                DouyinBridge.AddShortcut(Added);
            else Paint();
        }
    }
}
