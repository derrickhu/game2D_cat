using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using Gp.PublishSdk;

namespace DressSort
{
    public partial class HomePanel
    {
        readonly FiveTapTrigger taps = new FiveTapTrigger();
        PublishDiagnosticDialog diagnostic;
        static readonly Vector2 Middle = Vector2.one * .5f;
        static readonly Color Ink = new Color32(41,56,128,255);
        int accessAtOpen;
        bool wiping;
        float tapStart = -10;
        Text gmStatus;
        Button allOutfits;
        int AccessMask => (GmAccess.Levels ? 1 : 0) | (GmAccess.Grants ? 2 : 0) |
            (GmAccess.Wipe ? 4 : 0) | (GmAccess.Allowed ? 8 : 0);

        void TapVersion()
        {
            if (diagnostic != null || gmLayer != null || app.PageCovered) return;
            float now = Time.realtimeSinceStartup;
            if (now - tapStart > 3) { taps.Reset(); tapStart = now; }
            if (!taps.RecordTap(now)) return;
            tapStart = -10;
            diagnostic = PublishDiagnosticDialog.Show(new PublishDiagnosticOptions {
                GameName = "一裙又一裙", ParentRoot = root.parent as RectTransform ?? root, Font = UiKit.BodyFont,
                PlayerId = GmAccess.PlayerCode, CloudSyncStatus = CloudSync.Status,
                ExtraInfo = Backend.Verified ? (string.IsNullOrEmpty(Backend.UnionId)
                    ? DouyinBridge.HostDisplayName + "已登录 · 本游戏身份" : DouyinBridge.HostDisplayName + "已登录 · 跨游戏身份已就绪") : DouyinBridge.HostDisplayName + "身份暂未就绪",
                RequestClaimCodeAsync = GmAccess.ClaimAsync,
                OnClosed = () => { diagnostic = null; GmAccess.Foreground(); }
            }, transform);
            GmAccess.Foreground();
        }

        internal static List<ItemDef> GmItems(GameDatabase db, ItemSlot slot)
        {
            var list = db.ItemsInSlot(slot);
            if (!GmAccess.Grants) { list.Clear(); return list; }
            for (int i=0; i<StudioCatalog.Count; i++)
            {
                var item = StudioCatalog.Find(i);
                if (item.slot == slot) list.Add(item);
            }
            return list;
        }

        static Button Command(Transform parent,string name,string caption,float x,float y,float width,
            UnityAction action,string skin="soft_bar_blue",float height=97,int font=38)
        {
            bool pale = skin=="hud_currency_tray";
            return Ui3DKits.MakeJellyButton(parent,name,skin,caption,Middle,new Vector2(x,y),
                new Vector2(width,height),font,pale ? Ink : Color.white,outlineText:!pale,onClick:action);
        }

        void OpenGm()
        {
            if (!GmAccess.Allowed || gmLayer != null || wiping || app.PageCovered) return;
            accessAtOpen = AccessMask;
            gmPick = app.NextLevel?.index ?? 1;
            const float grantHeight = 369f;
            float h = 332 + (GmAccess.Levels ? 394 : 0) + (GmAccess.Grants ? grantHeight : 0);
            var board = Ui3DKits.MakeModalShell(root.parent ?? root,"GmJump","GM 工具",new Vector2(908,h),
                "lobby_blue",out Button close,out _,out _,out _,out _);
            gmLayer = board.parent.gameObject;
            Sfx.BindClick(close, CloseGm);
            float y = h*.5f - 132;
            if (GmAccess.Levels)
            {
                gmNumber = UiKit.Label(board,"Number","",Middle,new Vector2(0,y),new Vector2(700,76),53,Ink);
                PaintGmNumber();
                int[] steps = {-100,-10,-1,1,10,100};
                for(int j=0;j<steps.Length;j++)
                {
                    int step = steps[j];
                    Command(board,"Shift"+step,(step>0?"+":"")+step,(j-2.5f)*131,y-100,121,
                        ()=>ShiftGm(step),"hud_currency_tray",86,32);
                }
                Command(board,"EnterGm","进入关卡",0,y-226,558,EnterGm,"hero_btn_emerald",125,48);
                UiKit.Label(board,"Preview","指定关卡不扣体力，不计入进度和奖励",Middle,
                    new Vector2(0,y-318),new Vector2(795,54),31,Ink);
                y-=394;
            }
            if (GmAccess.Grants)
            {
                Command(board,"Unlock","分类解锁",-197,y-32,372,OpenUnlock);
                Command(board,"Workshop","开放工坊",197,y-32,372,OpenWorkshop);
                Command(board,"AddButtons","纽扣 +120",-197,y-148,372,()=>Grant(false),"hud_currency_tray");
                Command(board,"AddEnergy","体力 +5",197,y-148,372,()=>Grant(true),"hud_currency_tray");
                allOutfits = Command(board,"UnlockAll","一键拥有全部装扮",0,y-264,766,UnlockAllOutfits);
                PaintUnlockCount();
                y-=grantHeight;
            }
            gmStatus = UiKit.Label(board,"Status",WxBridge.IsDevTools?"开发工具":"已授权",Middle,
                new Vector2(0,y+3),new Vector2(800,58),30,Ink);
            bool wipe = GmAccess.Wipe;
            Command(board,"RefreshAccess","刷新权限",wipe?-197:0,y-95,372,Recheck,"hud_currency_tray");
            if(wipe) Command(board,"AskWipe","一键清档",197,y-95,372,AskWipe,"soft_bar_rose");
        }

        void UnlockAllOutfits()
        {
            if (!GmAccess.Grants || wiping || !gmLayer || gmUnlock || !allOutfits || !allOutfits.interactable) return;
            int added = app.Wardrobe.GrantAllOutfits();
            PaintUnlockCount();
            gmStatus.text = added > 0 ? $"已新增 {added} 件装扮" : "已拥有全部装扮";
        }

        async void Recheck()
        {
            if (!GmAccess.Allowed || wiping || !gmLayer) return;
            var layer = gmLayer;
            gmStatus.text = "正在刷新";
            bool ok = await GmAccess.RefreshAsync();
            if (this && layer && layer==gmLayer && gmStatus)
                gmStatus.text = ok ? "权限已刷新" : WxBridge.IsDevTools ? "当前为开发工具" : "暂时无法刷新";
        }

        void Grant(bool energy)
        {
            if (!GmAccess.Grants || wiping || !gmLayer) return;
            if (energy) app.Wardrobe.GainEnergy(5);
            else app.Wardrobe.AddButtons(120);
            hud.SetButtonBalance(app.Wardrobe.ButtonBalance);
            int value=app.Wardrobe.RecoverEnergy();
            hud.SetEnergy(value,WardrobeService.MaxEnergy);
            gmStatus.text = energy ? "当前体力  "+value : "当前纽扣  "+app.Wardrobe.ButtonBalance;
        }

        void AskWipe()
        {
            if (!GmAccess.Wipe || wiping || !gmLayer || gmLayer.transform.Find("WipeConfirm")) return;
            var board = Ui3DKits.MakeModalShell(gmLayer.transform,"WipeConfirm","确认清档",new Vector2(875,590),
                "modal_ribbon_rose",out Button close,out _,out _,out _,out _);
            var owner = Backend.UserId;
            var dialog = board.parent;
            void Cancel() { if (!wiping && dialog) UiKit.Discard(dialog); }
            Sfx.BindClick(close, Cancel);
            var scope = Application.isEditor || !WxBridge.IsMiniGame ? "本地" : "本地和云端";
            var prompt=UiKit.Label(board,"Warning","将清除当前账号的" + scope + "存档，\n重置装扮、纽扣、进度和新手引导。\n从第 1 关重新开始，无法撤销。",Middle,
                new Vector2(0,37),new Vector2(791,290),39,Ink);
            Command(board,"CancelWipe","取消",-196,-164,352,Cancel);
            Command(board,"ConfirmWipe","确认清档",196,-164,352,async ()=>{
                if (wiping || !dialog || !GmAccess.Wipe || owner!=Backend.UserId) return;
                wiping=true;
                foreach (var b in dialog.GetComponentsInChildren<Button>()) b.interactable=false;
                prompt.text="正在重置，请稍候";
                try
                {
                    var result = await CloudSync.WipeSave(app.Wardrobe,owner);
                    if (!this) return;
                    wiping=false;
                    CloseGm();
                    if (result.Error == CloudSync.WipeDenied)
                        Toast("清档权限已失效，将以云端存档为准");
                    else if (result.LocalCleared) app.RestartFresh();
                    else Toast(result.Message);
                }
                catch(System.Exception e)
                {
                    Debug.LogWarning("[GM] reset failed " + e.GetType().Name);
                    if (this) { wiping=false; CloseGm(); Toast("清档失败，请稍后重试"); }
                }
            },"soft_bar_rose");
        }
    }
}
