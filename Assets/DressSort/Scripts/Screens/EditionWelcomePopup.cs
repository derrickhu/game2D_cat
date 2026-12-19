using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>独立于首页的登录选择。确认前没有可写入的衣柜或关卡。</summary>
    public sealed class EditionWelcomePopup : PopupView
    {
        static readonly Vector2 Center = Vector2.one * .5f;
        Button proceed, leave;
        string expected;
        bool reconnect, busy;

        protected override bool BuildUi3D()
        {
            expected = WardrobeService.RawLocal;
            reconnect = CloudSync.NeedsReconnect;
            UiKit.Backdrop(transform, Ui3DKits.GetSprite("lobby_day"));
            var panel = Salon(reconnect ? "连接存档" : "衣橱焕新", new Vector2(898, reconnect ? 654 : 1080),
                Ui3DKits.Keys.BtnRose, "cloud_kitten");
            closeButton.gameObject.SetActive(false);

            if (reconnect)
            {
                Body("Offline", "暂时无法读取云存档", 137, 49, Ink);
                Body("RetryHint", "请检查网络后重试，进度不会丢失", 45, 38, Ui3DKits.Cocoa);
            }
            else
            {
                Body("Welcome", "欢迎回来！全新 3D 衣橱开张啦", 368, 46, Ink);
                Body("Reason", "这次大更新重做了关卡和装扮。", 278, 40, Ui3DKits.Cocoa);
                Body("Warning", "确认后将清空旧版进度和物品", 201, 45, new Color32(190, 42, 87, 255));
                Body("Restart", "从第 1 关重新开始，无法撤销。", 137, 39, Ui3DKits.Cocoa);
                var tray = UiKit.Slice(panel, "Dyes", Ui3DKits.GetSprite("atelier_card"),
                    Center, Vector2.down * 68, new Vector2(797, 279), Color.white);
                Ui3DKits.MakeText(tray.transform, "Caption", "老玩家补偿", Center, Vector2.up * 92,
                    new Vector2(700, 60), 40, Ink, withOutline: false);
                var dyes = WardrobeService.WelcomeDyes;
                for (int i = 0; i < dyes.Length; ++i)
                {
                    int id = (int)dyes[i];
                    float x = (i - (dyes.Length - 1) * .5f) * 183;
                    var icon = UiKit.Icon(tray.transform, dyes[i].ToString(), CraftView.MatIcon(app.Database, id),
                        Center, new Vector2(x, 3), Vector2.one * 129);
                    Ui3DKits.AddSoftShadow(icon, Vector2.down * 4);
                    Ui3DKits.MakeText(tray.transform, "Count", CraftCatalog.MatNames[id].Replace("染料", "") +
                        " ×" + WardrobeService.WelcomeDyeCount, Center, new Vector2(x, -87),
                        new Vector2(177, 59), 35, Ink, withOutline: false);
                }
            }
            float bottom = -panel.sizeDelta.y * .5f;
            proceed = Ui3DKits.MakeJellyButton(panel, "Confirm", "hero_btn_emerald",
                reconnect ? "重新连接" : "确认清档重玩", Center, Vector2.up * (bottom + 214),
                new Vector2(662, 151), 55, Color.white, onClick: Confirm);
            leave = Ui3DKits.MakeJellyButton(panel, "Leave", "soft_bar_slate",
                reconnect ? "暂时退出" : "保留旧档并退出", Center, Vector2.up * (bottom + 72),
                new Vector2(406, 86), 35, Color.white, onClick: Leave);
            proceed.interactable = false;
            return true;
        }

        void Body(string key, string text, float y, int size, Color ink)
        {
            Ui3DKits.MakeBodyText(board, key, text, Center, Vector2.up * y, new Vector2(838, 75), size, ink);
        }

        protected override void OnOpened() => proceed.interactable = true;

        void Confirm()
        {
            if (busy || !proceed.interactable) return;
            busy = true;
            proceed.interactable = leave.interactable = false;
            if (reconnect)
            {
                Toast("正在连接云存档…");
                CloudSync.Startup(() => { if (this != null) Finish(); });
                return;
            }
            Toast("正在同步存档…");
            CloudSync.ConfirmWelcome(expected, ok =>
            {
                if (this == null) return;
                if (ok)
                {
                    Sfx.Play(SfxId.Claim);
                    Finish();
                    return;
                }
                Toast("未能完成同步，请重试");
                busy = false;
                proceed.interactable = leave.interactable = true;
            });
        }

        void Finish()
        {
            gameObject.SetActive(false);
            Close(false);
            changed?.Invoke();
        }

        void Leave()
        {
            proceed.interactable = false;
            Toast("存档已保留，可直接退出游戏");
#if DOUYIN_MINIGAME
            DouyinBridge.Exit();
#elif UNITY_MINIGAME || WEIXINMINIGAME || UNITY_WEIXINMINIGAME || MINIGAME_SUBPLATFORM_WEIXIN
            WeChatWASM.WX.ExitMiniProgram(new WeChatWASM.ExitMiniProgramOption());
#endif
            if (!busy) proceed.interactable = true;
        }
    }
}
