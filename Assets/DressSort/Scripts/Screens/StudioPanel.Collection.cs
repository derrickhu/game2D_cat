using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using static DressSort.StudioCatalog;

namespace DressSort
{
    public partial class StudioPanel
    {
        void BuildBag()
        {
            int total=0;
            for(int t=0;t<Themes;t++)total+=W.Collected(t);
            Label(board,"常驻图纸  "+total+" / "+Regular,-273,565,361,36,Ink);
            int pending=FirstPending();
            Btn(board,"Workshop","去工坊",277,565,287,94,Pink,()=>Workshop(pending));
            Tabs(board,424,bagTheme);
            var items=new List<int>();
            for(int k=bagTheme*Pool;k<(bagTheme+1)*Pool;k++) if(!W.Knows(k))items.Add(k);
            items.Sort((a,b)=>{
                int gapA=Need(a)-W.Pieces(a),gapB=Need(b)-W.Pieces(b);
                int started=(W.Pieces(b)>0).CompareTo(W.Pieces(a)>0);
                if(started!=0)return started;
                return gapA!=gapB?gapA.CompareTo(gapB):a.CompareTo(b);
            });
            for(int index=0;index<items.Count;index++)
            {
                int id=items[index];
                float x=(index%3-1)*302, y=250-(index/3)*219;
                Piece(board,id,x,y+31,133);
                Label(board,Names[id],x,y-52,280,34,Ink);
                Meter(board,id,x,y-99);
                Hit(board,"Inspect"+id,x,y-12,290,217,()=>Details(id));
            }
            int gift=Gift(bagTheme);
            if(items.Count==0)
            {
                Pattern(board,gift,0,56,430);
                Label(board,"本期已集齐 · "+Names[gift],0,-243,830,46,Ink);
                Btn(board,"Full","查看异色图纸",0,-397,471,126,Pink,()=>Details(gift));
            }
            else
            {
                Pattern(board,gift,-332,-600,108);
                Label(board,"集齐 12 款送「"+Names[gift]+"」异色图纸",49,-600,684,35,Grape);
                Hit(board,"CompleteGift",0,-602,800,106,()=>Details(gift));
            }
            if(W.Pulls<10)
            {
                // Keep the independent starter visible without using a thirteenth grid cell.
                var b=Btn(board,"Starter","迎新 "+W.Pieces(Starter)+"/20",27,565,216,84,Light,()=>Details(Starter),30);
                b.transform.localScale=Vector3.one*.91f;
            }
        }

        void Meter(Transform parent,int i,float x,float y)
        {
            var track=Art(parent,"atelier_tab_track",x,y,217,45);
            float amount=W.Pieces(i)/(float)Need(i);
            if(amount>0)
            {
                float width=Mathf.Max(15,207*amount);
                Art(track.transform,"soft_mint",(width-207)*.5f,1,width,38).color=new Color(1,1,1,.65f);
            }
            Label(track.transform,W.Pieces(i)+" / "+Need(i),0,2,208,32,Ink);
        }
        void Details(int i)
        {
            bool owned=W.Knows(i),gift=i>Starter,starter=i==Starter;
            var view=Dialog(Names[i],922);
            if(owned||gift)Pattern(view,i,0,166,346);
            else Piece(view,i,0,176,304);
            string note=gift?Titles[i-Starter-1]+" · 集齐 12 款赠送":starter?"累计第 1、5、10 抽送 4、6、10 片":
                Titles[i/Pool]+"   ·   "+Grades[Grade(i)];
            Label(view,note,0,-31,837,39,Ink);
            if(owned)
            {
                bool made=W.IsUnlocked(StudioCatalog.Find(i));
                string state=made?"已放入装扮":W.CanCraft(StudioCatalog.Find(i))?"材料已齐 · 可制作":"图纸已入工坊 · 材料不足";
                Label(view,state,0,-135,807,44,Berry);
                Btn(view,"Go",made?"试穿":"去工坊",0,-292,454,138,Lime,()=>{
                    if(made)app.ShowFitting(StudioCatalog.Find(i));else Workshop(i);
                });
                return;
            }
            if(gift||starter)
            {
                Label(view,starter?"已收集 "+W.Pieces(i)+" / 20 片":"已集齐 "+W.Collected(i-Starter-1)+" / 12 款",0,-139,690,48,Berry);
                Btn(view,"Continue","继续收集",0,-290,477,125,Lime,()=>{
                    if(gift)theme=i-Starter-1;
                    Open(Page.Machine);
                });
                return;
            }
            int days=WardrobeService.DaysToOffer(i,day);
            bool today=days==0 || (days==1&&W.Refreshed);
            string when=today?(W.Purchased(i)>=DailyLimit?"今日已兑完":"今日可兑换"):days==1?"明日上架":days+" 天后上架";
            Label(view,"还差 "+(Need(i)-W.Pieces(i))+" 片   ·   "+when,0,-135,855,42,Berry);
            Btn(view,"ToDraw","去本主题", -209,-293,377,123,Lime,()=>{theme=i/Pool;Open(Page.Machine);});
            Btn(view,"ToShop","查看兑换",209,-293,377,123,Blue,()=>{
                if(days==1&&W.Refreshed){page=Page.Shop;shelf=1;}
                else shelf=0;
                Open(Page.Shop);
            });
        }
        Text shopHeader;
        Coroutine noticeTimer;
        const string StoreHours="每天 0 点换新  ·  每款限兑 4 片";
        void BuildShop()
        {
            if(!W.Refreshed)shelf=0;
            int start=WardrobeService.ShelfStart(day,shelf);
            shopHeader=Label(board,StoreHours,0,566,907,40,Ink);
            if(W.Refreshed)
            {
                for(int p=0;p<2;p++)
                {
                    int index=p;
                    Btn(board,"Shelf"+p,p==0?"今日上架":"加开货架",(p-.5f)*423,433,401,100,p==shelf?Pink:Light,
                        ()=>{shelf=index;Open(Page.Shop);});
                }
            }
            else Label(board,"每 4 张券换 1 片",0,458,720,36,Grape);
            for(int n=0;n<6;n++)
            {
                int i=start+n;
                bool owned=W.Knows(i);
                float x=(n%3-1)*301,y=231-(n/3)*435;
                if(owned)Pattern(board,i,x,y+39,170);
                else Piece(board,i,x,y+41,166);
                Label(board,Names[i],x,y-65,290,36,Ink);
                if(!owned)Meter(board,i,x,y-121);
                Hit(board,"Inspect"+i,x,y,281,269,()=>Details(i));
                bool sold=W.Purchased(i)>=DailyLimit;
                if(owned||sold)Btn(board,"Sold"+i,owned?"已集齐":"已兑完",x,y-207,248,91,Light,null,37);
                else
                {
                    var b=Btn(board,"Buy"+i,"",x,y-207,250,94,Blue,()=>Buy(i));
                    Pic(b.transform,"Ticket",StudioArt.Get(StudioArt.Ticket),-73,7,65,61);
                    Label(b.transform,"4 换 1",35,7,146,37,White,true);
                    Label(board,"剩 "+(DailyLimit-W.Purchased(i))+" 片",x,y-277,267,31,Grape);
                }
            }
            if(W.CanRefresh(day))
            {
                var b=Btn(board,"Refresh","",0,-598,536,113,Pink,RefreshAd);
                Pic(b.transform,"Ad",AdButton.Mark(app.Database),-181,7,74,74);
                Label(b.transform,"看视频刷新一次",45,7,369,42,White,true);
            }
            else Label(board,W.Refreshed?"今日已刷新，原货架仍可兑换":"下一组已集齐",0,-598,816,38,Grape);
        }

        void Buy(int i)
        {
            if(!W.Exchange(i,day,out StudioReceipt result))
            {
                if(day!=WardrobeService.ShelfDay){Open(Page.Shop);return;}
                Notice(W.Tickets<Rate?"还差 "+(Rate-W.Tickets)+" 张券":"商品已更新");
                return;
            }
            Open(Page.Shop);
            Sfx.Play(SfxId.Claim);
            if(result.patterns.Count>0)Patterns(result);
            else Notice(Names[i]+"碎片 +1");
        }
        void RefreshAd()
        {
            if(adBusy||!W.CanRefresh(day))return;
            int token=generation,offerDay=day;
            adBusy=true;
            string unit=WxBridge.ActivityAdUnitId;
            const string scene="studio_refresh";
            Analytics.AdRequest(scene,unit);
            var hold=Dialog("正在加载",487,false);
            Label(hold,"视频结束后加开一组货架",0,-18,806,43,Ink);
            WxBridge.ShowRewarded(unit,()=>{
                if(!this||token!=generation||!adBusy)return;
                adBusy=false;
                Analytics.AdShow(scene,unit);
                Analytics.AdClose(scene,unit,true);
                bool opened=W.RefreshShelf(offerDay);
                shelf=opened?1:0;
                Open(Page.Shop);
                if(!opened)Notice("货架已更新");
            },early=>{
                if(!this||token!=generation||!adBusy)return;
                adBusy=false;
                if(early)Analytics.AdClose(scene,unit,false);
                else Analytics.AdError(scene,unit,"load_or_show_failed");
                Open(Page.Shop);
                Notice(early?"看完视频才会刷新":"视频暂不可用");
            });
        }

        RectTransform Overlay()
        {
            Remove(modal);
            modal=UiKit.Stretch(transform,"StudioOverlay");
            var veil=modal.gameObject.AddComponent<Image>();
            veil.color=new Color32(17,14,61,190);
            veil.raycastTarget=true;
            var fit=Box(modal,"SafeContent",0,0,1080,1760);
            fit.position=root.TransformPoint(root.rect.center);
            Fit(fit);
            return fit;
        }
        RectTransform Dialog(string title,float height,bool close=true)
        {
            var layer=Overlay();
            var frame=Art(layer,"salon_frame",0,0,960,height).rectTransform;
            Ribbon(frame,title,height*.5f-15);
            if(close)
                Btn(frame,"Close","",370,height*.5f-56,99,99,"btn_close_rose",()=>Remove(modal));
            return frame;
        }
        void Notice(string msg)
        {
            if(noticeTimer!=null)StopCoroutine(noticeTimer);
            noticeTimer=StartCoroutine(Flash(shopHeader,msg));
        }
        IEnumerator Flash(Text header,string message)
        {
            header.text=message;
            header.color=Berry;
            yield return new WaitForSecondsRealtime(1.45f);
            if(header){header.text=StoreHours;header.color=Ink;}
            noticeTimer=null;
        }
        void Help()
        {
            var p=Dialog("扭蛋说明",1458);
            Label(p,"三大主题共用抽数，每个主题 12 款。",0,560,826,40,Ink);
            Label(p,"普通抽取   ·   材料 "+MaterialPercent+"%    碎片 "+(100-MaterialPercent)+"%",0,447,838,43,Berry);
            for(int i=0;i<3;i++)
            {
                float y=309-119*i;
                int k=i==0?1:i==1?3:11;
                Piece(p,theme*Pool+k,-322,y,110);
                Label(p,Grades[i]+"    "+(6-i*2)+" 款    "+(i==0?"68%":i==1?"25%":"7%")+"    "+Need(k)+" 片合成",63,y,621,38,Ink);
            }
            Label(p,"抽到碎片后按上表分档，同档等概率。\n每份 3 / 5 / 8 片，概率 60% / 30% / 10%。\n抽到材料时，8 种材料等概率给 1 份。",0,-119,863,36,Grape,false,188);
            Label(p,"每累计第 10 抽必得 8 片\n稀有 80% · 典藏 20%",0,-299,823,43,Berry,false,147);
            Label(p,"每抽返 1 张券。每片溢出碎片或每份\n满仓材料另返 1 张券。\n碎片集齐合成图纸，制作需消耗材料。\n本主题集齐即停，只扣实际抽数。",0,-499,850,35,Ink,false,200);
        }
    }
}
