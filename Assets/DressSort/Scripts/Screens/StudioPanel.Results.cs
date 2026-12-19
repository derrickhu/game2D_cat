using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using static DressSort.StudioCatalog;

namespace DressSort
{
    public partial class StudioPanel
    {
        bool playing, skip;
        void StartDraw(int n)
        {
            if(playing || adBusy || W.Complete(theme))return;
            if(W.ButtonBalance<Price*n)
            {
                var p=Dialog("余额不足",600);
                Label(p,"还差", -115,66,211,48,Ink);
                Amount(p,false,(Price*n-W.ButtonBalance).ToString(),73,66,53,Ink);
                Label(p,"闯关或完成每日任务可获得",0,-45,750,36,Grape);
                Btn(p,"Home","回首页",0,-176,401,119,Lime,()=>app.Show(ScreenId.Home));
                return;
            }
            var r=W.Pull(theme,n);
            if(r!=null)Present(r,false);
        }

        void Present(StudioReceipt r,bool immediate)
        {
            playing=true;
            skip=immediate;
            StartCoroutine(Reveal(r));
        }
        static int Score(StudioDrop d) => d.item<0 ? 0 : 10 + Grade(d.item)*10 + d.quantity;
        IEnumerator Reveal(StudioReceipt r)
        {
            var stage=Overlay();
            var veil=modal.GetComponent<Image>();
            var content=stage.gameObject.AddComponent<CanvasGroup>();
            int n=r.drops.Count, best=0, pieces=0, mats=0;
            for(int j=0;j<n;j++)
            {
                var d=r.drops[j];
                if(d.item<0)mats+=1-d.exchanged;else pieces+=d.quantity-d.exchanged;
                if(Score(d)>=Score(r.drops[best]))best=j;
            }
            bool full=W.Complete(r.theme), single=n==1;
            var shine=Art(stage,"soft_rays",0,171,1320,1320);
            shine.color=new Color(1,1,1,.31f);
            var banner=Art(stage,"modal_ribbon_rose",0,627,864,248);
            Label(banner.transform,full?"主题集齐！":n==10?"十连收获":"扭蛋收获",0,31,555,78,White,true);
            string summary=(pieces>0?"碎片 ×"+pieces:"")+(mats>0?(pieces>0?"     ":"")+"材料 ×"+mats:"");
            if(summary.Length==0)summary="本次奖励已全部转为兑换券";
            var sub=Label(stage,summary,0,478,950,46,Cream,true);
            var footer=Box(stage,"Footer",0,0,1080,1760);
            Amount(footer,false,"-"+r.spent,-146,-206,51,White);
            Amount(footer,true,"+"+r.tickets,146,-206,51,White);
            int gift=Gift(r.theme);
            if(r.patterns.Count>0)
            {
                int focus=full?gift:r.patterns[r.patterns.Count-1];
                Pattern(footer,focus,-308,-393,230);
                Label(footer,(full?"集齐赠礼 · ":"")+Names[focus]+(full?"异色图纸":"图纸"),111,-330,675,47,Cream,true);
                Btn(footer,"Prints","新图纸 ×"+r.patterns.Count+"   去工坊",108,-452,484,107,Blue,()=>{
                    if(r.patterns.Count==1)Workshop(focus);else Patterns(r);
                });
            }
            else if(r.welcome>0)
            {
                Piece(footer,Starter,-272,-389,184);
                Label(footer,"迎新赠送  ·  "+Names[Starter]+" ×"+r.welcome,108,-350,660,43,Cream,true);
                Label(footer,"已收集  "+W.Pieces(Starter)+" / 20",108,-427,625,39,White,true);
            }
            else
            {
                var d=r.drops[best];
                int extra=r.tickets-n;
                string line=extra>0 ? "重复或溢出的部分已换成 "+extra+" 张券" :
                    d.item<0 ? "材料已放入工坊" : Names[d.item]+"   "+W.Pieces(d.item)+" / "+Need(d.item);
                Label(footer,line,0,-349,943,44,Cream,true);
                Label(footer,"再抽 "+W.UntilBonus+" 次必得稀有或典藏碎片 ×8",0,-428,934,37,White,true);
            }
            Btn(footer,"Take","收下",-247,-628,407,158,Blue,()=>Open(Page.Machine),54);
            var again=Btn(footer,"Again",full?"已集齐":"",218,-628,470,158,full?Light:Lime,full?(UnityAction)null:()=>{
                Open(Page.Machine);
                StartDraw(r.requested);
            },54);
            if(!full)
            {
                Label(again.transform,r.requested==10?"再抽十次":"再抽一次",0,34,415,53,White,true);
                Amount(again.transform,false,(Price*r.requested).ToString(),0,-22,39,White);
            }
            Label(footer,"查看碎片背包",0,-789,710,41,White,true);
            Hit(footer,"CheckBag",0,-787,574,105,()=>Open(Page.Bag));

            var feature=r.drops[best];
            var heroTitle=Label(stage,feature.item<0?CraftCatalog.MatNames[feature.material]:
                Grades[Grade(feature.item)]+"  ·  "+Names[feature.item],0,-192,916,62,Cream,true);
            var reveal=heroTitle.gameObject.AddComponent<CanvasGroup>();
            var tiles=new RectTransform[n];
            var groups=new CanvasGroup[n];
            var order=new int[n];
            int rank=0;
            // Across each row, lead with the centre and alternate sides.
            foreach(int index in new[]{2,1,3,0,4,7,6,8,5,9})
                if(index<n && index!=best)order[index]=rank++;
            var dest=new Vector2[n];
            var stars=new RectTransform[n];
            var started=new bool[n];
            for(int j=0;j<n;j++)
            {
                var d=r.drops[j];
                float size=single?390:171;
                var tile=tiles[j]=Box(stage,"Prize"+j,0,0,size,size);
                groups[j]=tile.gameObject.AddComponent<CanvasGroup>();
                int row=j/5, count=Mathf.Min(5,n-row*5);
                dest[j]=single?new Vector2(0,202):new Vector2((j%5-(count-1)*.5f)*199,(n>5?314:176)-290*row);
                if(d.item<0)
                    Pic(tile,"Material",CraftView.MatIcon(app.Database,d.material),0,0,size*.86f,size*.86f);
                else Piece(tile,d.item,0,0,size);
                if(d.exchanged>0 && d.exchanged<d.quantity)
                {
                    Label(tile,"×"+(d.quantity-d.exchanged),-size*.235f,-size*.62f,size*.49f,single?54:38,White,true);
                    Amount(tile,true,"+"+d.exchanged,size*.23f,-size*.62f,single?49:31,White);
                }
                else if(d.exchanged>0)Amount(tile,true,"+"+d.exchanged,0,-size*.62f,single?54:40,White);
                else Label(tile,"×"+d.quantity,0,-size*.62f,size,single?60:43,White,true);
                Hit(tile,"ShowPrize"+j,0,0,size,size,()=>{
                    string progress=d.item<0?CraftCatalog.MatNames[d.material]:
                        Names[d.item]+(W.Knows(d.item)?" 已集齐":"   "+W.Pieces(d.item)+" / "+Need(d.item));
                    sub.text=progress+(d.exchanged>0?"   ·   已换 "+d.exchanged+" 张券":"");
                });
                float spark=single?71:42;
                stars[j]=Art(tile,"stage_spark",size*.32f,size*.33f,spark,spark).rectTransform;
                tile.localScale=Vector3.zero;
            }
            tiles[best].SetAsLastSibling();
            var stopper=Hit(modal,"Skip",0,0,4000,6000,()=>skip=true);
            float heroAt=.35f+(n-1)*.11f, end=heroAt+(single?.75f:1.46f);
            if(!skip)Sfx.Play(SfxId.GiftPop);
            for(float time=0;;time+=Time.unscaledDeltaTime)
            {
                float t=skip?end:Mathf.Min(time,end);
                float a=Mathf.Clamp01((t-.12f)/.28f);
                veil.color=new Color(.035f,.03f,.17f,.85f*a);
                content.alpha=a;
                if(machine)
                {
                    float kick=1-Mathf.Clamp01(t/.34f);
                    machine.localRotation=Quaternion.Euler(0,0,Mathf.Sin(t*49)*kick*9);
                    machine.localScale=Vector3.one*(1+.09f*Mathf.Sin(t*21)*kick);
                }
                banner.rectTransform.localScale=Vector3.one*Ease.OutBack(a);
                sub.gameObject.SetActive(a>.9f);
                float focus=single?0:Mathf.Clamp01((t-heroAt)/.16f)*Mathf.Clamp01((heroAt+.97f-t)/.24f);
                reveal.alpha=focus;
                shine.color=new Color(1,1,1,.28f+.54f*focus);
                shine.rectTransform.localRotation=Quaternion.Euler(0,0,t*16+focus*35);
                for(int j=0;j<n;j++)
                {
                    bool hero=j==best;
                    groups[j].alpha=hero?1:1-.86f*focus;
                    float age=t-(hero?heroAt:.31f+order[j]*.11f);
                    if(age<0)continue;
                    if(!started[j])
                    {
                        started[j]=true;
                        if(!skip)
                        {
                            if(hero){Sfx.Play(SfxId.Claim);WxBridge.Vibrate(WxBridge.Buzz.Light);}
                            else if(order[j]%2==0)Sfx.Play(SfxId.Pin,.35f+.045f*order[j]);
                        }
                    }
                    float p=Mathf.Clamp01(age/.31f);
                    float move=hero&&!single ? Mathf.SmoothStep(0,1,(age-.73f)/.37f) : 1-(1-p)*(1-p);
                    var tile=tiles[j];
                    tile.anchoredPosition=Vector2.Lerp(new Vector2(0,hero?148:-73),dest[j],move)+
                        Vector2.up*(Mathf.Sin(move*Mathf.PI)*(hero?32:131));
                    tile.localRotation=Quaternion.Euler(0,0,(1-p)*(j%2==0?14:-14));
                    tile.localScale=Vector3.one*(Ease.OutBack(p,1.47f)*(hero&&!single?2.14f-1.14f*move:1));
                    float blink=Mathf.Clamp01((age-.15f)/.45f);
                    stars[j].localScale=Vector3.one*(Mathf.Sin(blink*Mathf.PI)*1.35f+(hero?.85f:0));
                    stars[j].localRotation=Quaternion.Euler(0,0,blink*98);
                }
                float finish=Mathf.Clamp01((t-end+.29f)/.29f);
                footer.localScale=Vector3.one*Ease.OutBack(finish,1.25f);
                if(t>=end)break;
                yield return null;
            }
            stopper.gameObject.SetActive(false);
            heroTitle.gameObject.SetActive(false);
            W.Seen(r);
            playing=false;
        }

        void Patterns(StudioReceipt r)
        {
            bool bonus=r.patterns.Contains(Gift(r.theme));
            int n=r.patterns.Count;
            // Each target needs at least one draw. Extra slots cover the welcome and set gifts.
            int cols=n<=3?n:n<=9?3:4,rows=(n+cols-1)/cols;
            var p=Dialog(bonus?"集齐赠礼":"合成图纸",rows*320+521,false);
            for(int j=0;j<n;j++)
            {
                int i=r.patterns[n-j-1], row=j/cols;
                float y=(rows-1)*160-row*320+58;
                float x=(j%cols-(Mathf.Min(cols,n-row*cols)-1)*.5f)*Mathf.Min(304,858/cols);
                Pattern(p,i,x,y,cols==4?197:245);
                Label(p,(i>Starter?"异色 · ":"")+Names[i],x,y-136,cols==4?205:275,34,i>Starter?Berry:Ink);
                Hit(p,"Pattern"+i,x,y,200,245,()=>Workshop(i));
            }
            float bottom=-rows*160-109;
            Btn(p,"OK","收下",-198,bottom,345,123,Blue,()=>Open(page));
            Btn(p,"Make","去工坊",198,bottom,345,123,Lime,()=>Workshop(r.patterns[n-1]));
        }
    }
}
