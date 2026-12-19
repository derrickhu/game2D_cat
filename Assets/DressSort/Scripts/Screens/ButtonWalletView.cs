using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>首页和通关使用同一个余额栏，图标与关卡收集槽共用。</summary>
    internal sealed class ButtonWalletView
    {
        internal const string IconKey = "berry_button";
        internal static readonly Color32 Green = new Color32(46, 232, 126, 255);
        internal readonly Image Icon;
        readonly Text label;
        int displayed = -1;

        internal ButtonWalletView(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var tray = Ui3DKits.MakeHudPill(parent, "ButtonWallet", anchor, offset,
                new Vector2(252, 82), IconKey, "0", 40, out label, out Icon,
                Ui3DKits.HudInk, "hud_currency_tray");
            Ui3DKits.AddSoftShadow(tray, Vector2.down * 5, new Color(.10f, .17f, .42f, .26f));
            Icon.color = Green;
            // 长数字保留图标与首位之间的间隙，避免挤进纽扣边缘。
            label.rectTransform.offsetMin = new Vector2(77, label.rectTransform.offsetMin.y);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 22;
            label.resizeTextMaxSize = 40;
        }

        internal void SetBalance(int amount)
        {
            if (displayed == amount) return;
            displayed = amount;
            label.text = amount.ToString();
        }
    }

    /// <summary>按结算时间轴回放入账。一次一枚，从关卡已点亮的位置飞到余额栏。</summary>
    internal sealed class ButtonSettlement
    {
        const float Start = .08f, Delay = .052f, Travel = .32f;
        static readonly Vector2 Center = Vector2.one * .5f;
        readonly RectTransform content, row;
        readonly ButtonWalletView wallet;
        readonly Text gain;
        readonly RectTransform[] tokens = new RectTransform[GameHud.MaxHangers];
        readonly Vector2[] origins = new Vector2[GameHud.MaxHangers];
        Vector2 target;
        int total, count;

        internal ButtonSettlement(RectTransform content)
        {
            this.content = content;
            row = UiKit.Rect(content, "ButtonSettlement", Center, Vector2.zero, new Vector2(370, 96));
            wallet = new ButtonWalletView(row, Center, new Vector2(-54, 0));
            gain = Ui3DKits.MakeText(row, "Gain", "", Center, new Vector2(136, 2),
                new Vector2(124, 90), 64, Color.white, TextAnchor.MiddleCenter, withOutline: false);
            Ui3DKits.ApplyCandyText(gain, new Color32(15, 76, 77, 255), 3.4f, true,
                Color.white, new Color32(126, 255, 177, 255));
        }

        internal void Begin(GamePanel game, float y, int balance, int added)
        {
            for (int i = 0; i < count; i++) tokens[i].gameObject.SetActive(false);
            total = balance;
            count = Mathf.Clamp(added, 0, tokens.Length);
            row.gameObject.SetActive(count > 0);
            if (count == 0) return;

            row.anchoredPosition = Vector2.up * y;
            row.localScale = Vector3.one;
            gain.text = "+" + added;
            target = content.InverseTransformPoint(wallet.Icon.transform.position);
            for (int i = 0; i < count; i++)
            {
                if (tokens[i] == null)
                {
                    var token = UiKit.Icon(content, "Deposit_" + i, wallet.Icon.sprite,
                        Center, Vector2.zero, Vector2.one * 52);
                    token.color = ButtonWalletView.Green;
                    token.raycastTarget = false;
                    tokens[i] = token.rectTransform;
                }
                var socket = game != null ? game.CollectedButton(i) : null;
                origins[i] = socket != null ? (Vector2)content.InverseTransformPoint(socket.position)
                    : row.anchoredPosition + new Vector2((i - (count - 1) * .5f) * 54, 54);
            }
        }

        internal void Sample(float time)
        {
            if (count == 0) return;
            row.localScale = Vector3.one * RewardShow.Pop(time / .2f);
            int arrived = 0;
            for (int i = 0; i < count; i++)
            {
                var token = tokens[i];
                float t = (time - Start - i * Delay) / Travel;
                bool flying = t >= 0 && t < 1;
                if (token.gameObject.activeSelf != flying) token.gameObject.SetActive(flying);
                if (t >= 1) arrived++;
                if (!flying) continue;

                float arc = 4 * t * (1 - t);
                token.anchoredPosition = Vector2.Lerp(origins[i], target, t * t)
                    + new Vector2(-24, 60) * arc;
                token.localScale = Vector3.one * (1 + .28f * arc);
                token.localRotation = Quaternion.Euler(0, 0, 115 * t);
            }
            wallet.SetBalance(total - count + arrived);
            float sinceLast = time - (Start + (count - 1) * Delay + Travel);
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(sinceLast / .18f));
            wallet.Icon.transform.localScale = Vector3.one * (1 + pulse * .16f);
            gain.rectTransform.localScale = Vector3.one * RewardShow.Pop((sinceLast + .06f) / .19f);
        }
    }
}
