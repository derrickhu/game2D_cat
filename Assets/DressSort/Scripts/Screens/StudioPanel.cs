using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using static DressSort.StudioCatalog;

namespace DressSort
{
    public partial class StudioPanel : Panel
    {
        enum Page { Machine, Bag, Shop }
        Page page;
        int theme, bagTheme, shelf, day, generation;
        bool adBusy;
        RectTransform canvas, board, modal, machine, rays;
        readonly Material[] puzzles = new Material[3];
        static readonly Vector2 Mid=Vector2.one*.5f;
        static readonly Color Ink=new Color32(43,52,119,255), Grape=new Color32(103,96,161,255),
            White=Color.white, Cream=new Color32(255,234,153,255), Berry=new Color32(208,47,102,255);
        WardrobeService W => app.Wardrobe;
        const string Blue="soft_bar_blue", Pink="soft_bar_rose", Lime="hero_btn_emerald", Light="hud_currency_tray";

        protected override void Build()
        {
            var shader=Resources.Load<Shader>("Studio/Puzzle");
            for(int i=1;i<=2;i++)
            {
                puzzles[i]=new Material(shader);
                puzzles[i].SetFloat("_Tier",i);
            }
        }
        void OnDestroy()
        {
            foreach(var material in puzzles) if(material) Destroy(material);
        }
        public override void OnShow()
        {
            // Cloud imports may call OnShow without a preceding OnHide.
            StopAllCoroutines();
            playing=adBusy=false;
            var r=W.Outstanding;
            if(r!=null) theme=r.theme;
            Open(Page.Machine);
            if(r!=null) Present(r,true);
        }
        public override void OnHide()
        {
            generation++;
            adBusy=false;
            StopAllCoroutines();
            Remove(canvas);
            Remove(modal);
            playing=false;
        }
        static void Remove(RectTransform rt)
        {
            if(!rt)return;
            rt.gameObject.SetActive(false);
            UiKit.Discard(rt);
        }

        static RectTransform Box(Transform p,string name,float x,float y,float w,float h)
            => UiKit.Rect(p,name,Mid,new Vector2(x,y),new Vector2(w,h));
        static Image Pic(Transform p,string name,Sprite sprite,float x,float y,float w,float h,bool fit=true)
        {
            var image=UiKit.Icon(p,name,sprite,Mid,new Vector2(x,y),new Vector2(w,h));
            image.preserveAspect=fit;
            image.raycastTarget=false;
            return image;
        }
        static Image Art(Transform p,string key,float x,float y,float w,float h)
        {
            var image=Pic(p,key,Ui3DKits.GetSprite(key),x,y,w,h,false);
            if(image.sprite && image.sprite.border.sqrMagnitude>0)
                Ui3DKits.ApplySprite(image,key,new Vector2(w,h));
            return image;
        }
        static Text Label(Transform p,string text,float x,float y,float w,int size,Color color,bool outline=false,float height=0)
        {
            var l=Ui3DKits.MakeText(p,"Label",text,Mid,new Vector2(x,y),new Vector2(w,height>0?height:size*1.55f),size,color,
                TextAnchor.MiddleCenter,outline,Ink);
            l.raycastTarget=false;
            l.resizeTextForBestFit=true;
            l.resizeTextMinSize=26;l.resizeTextMaxSize=size;
            return l;
        }
        static Button Btn(Transform p,string name,string text,float x,float y,float w,float h,string skin,UnityAction action,int size=40)
        {
            var btn=Ui3DKits.MakeJellyButton(p,name,skin,text,Mid,new Vector2(x,y),new Vector2(w,h),size,
                skin==Light ? Ink : White,outlineText:skin!=Light,onClick:action);
            if(action==null)
            {
                btn.interactable=false;
                btn.targetGraphic.color=new Color32(176,181,201,255);
            }
            return btn;
        }
        static Button Hit(Transform p,string name,float x,float y,float w,float h,UnityAction action) =>
            UiKit.HitArea(p,name,Mid,new Vector2(x,y),new Vector2(w,h),action);
        static void Amount(Transform p,bool tickets,string text,float x,float y,int size,Color color)
        {
            var line=Label(p,text,x+size*.58f,y,300,size,color,color==White);
            float offset=Mathf.Min(150,line.preferredWidth*.5f);
            var icon=Pic(p,"Currency",tickets?StudioArt.Get(StudioArt.Ticket):Ui3DKits.GetSprite("berry_button"),
                x-offset-8,y,size*1.22f,size*1.22f);
            if(!tickets)icon.color=ButtonWalletView.Green;
        }
        static void Pattern(Transform p,int id,float x,float y,float size)
        {
            var image=Pic(p,"Blueprint",null,x,y,size,size);
            StudioArt.Pattern(image,StudioCatalog.Find(id));
        }
        RectTransform Piece(Transform p,int i,float x,float y,float size)
        {
            var rt=Box(p,"Piece_"+i,x,y,size,size);
            var backing=Pic(rt,"Puzzle",StudioArt.Get(StudioArt.Puzzle),0,0,size,size);
            backing.material=puzzles[Grade(i)];
            var icon=Pic(rt,"Item",null,-.036f*size,-.047f*size,.68f*size,.68f*size);
            WardrobeStyleCatalog.BindItemIconZeroFlash(icon,StudioCatalog.Find(i));
            return rt;
        }
        void Fit(RectTransform rt)
        {
            float width=root.rect.width, height=root.rect.height;
            rt.localScale=Vector3.one*Mathf.Min(width/1080f,height/1760f);
        }
        void Update()
        {
            if(!playing&&rays)rays.Rotate(0,0,Time.unscaledDeltaTime*8f);
            if(!playing&&!adBusy&&day!=WardrobeService.ShelfDay && (page!=Page.Machine||!modal||!modal.gameObject.activeSelf))
            {
                shelf=0;
                Open(page);
            }
        }
        void Open(Page next)
        {
            if(adBusy)return;
            if(next==Page.Bag&&page!=next)bagTheme=theme;
            if(next==Page.Shop&&page!=next)shelf=0;
            page=next;
            day=WardrobeService.ShelfDay;
            generation++;
            Remove(canvas);Remove(modal);
            canvas=Box(root,"StudioBody",0,0,1080,1760);
            Fit(canvas);
            machine=rays=null;
            if(page==Page.Machine)
            {
                rays=Art(canvas,"soft_rays",0,170,1380,1380).rectTransform;
                rays.GetComponent<Image>().color=new Color(1,1,1,.45f);
            }
            Btn(canvas,"Back","返回",-418,795,186,102,Blue,()=>{
                if(page==Page.Machine)app.Show(ScreenId.Home);else Open(Page.Machine);
            });
            Art(canvas,Light,-128,795,310,88);
            Amount(canvas,false,W.ButtonBalance.ToString(),-129,801,44,Ink);
            Hit(canvas,"Rules",-128,795,300,94,Help);
            Art(canvas,Light,199,795,288,88);
            Amount(canvas,true,W.Tickets.ToString(),198,801,44,Ink);
            Hit(canvas,"Wallet",198,795,285,94,()=>Open(Page.Shop));
            Btn(canvas,"Info","?",450,795,102,100,Blue,Help,54);
            if(page==Page.Machine) BuildMachine();
            else
            {
                board=Art(canvas,"salon_frame",0,-112,1050,1512).rectTransform;
                Ribbon(board,page==Page.Bag?"碎片背包":"兑换小铺",729);
                if(page==Page.Bag)BuildBag();else BuildShop();
            }
        }

        void Tabs(Transform p,float y,int current)
        {
            for(int i=0;i<Themes;i++)
            {
                int t=i;
                bool selected=current==t;
                float x=(i-1)*(page==Page.Bag?306:340);
                float width=page==Page.Bag?295:332;
                var tab=Btn(p,"Theme"+i,"",x,y+(selected?6:0),width,selected?117:100,
                    selected?(i==0?Pink:i==1?Blue:"soft_bar_slate"):Light,()=>{
                        if(page==Page.Bag)bagTheme=t;else theme=t;
                        Open(page);
                    });
                if(selected && i==2)tab.targetGraphic.color=new Color32(213,163,255,255);
                var charm=Pic(tab.transform,"Charm",StudioCatalog.Find(i==0?5:i==1?15:29).ResolveIcon(),
                    -width*.34f,selected?19:15,selected?120:102,selected?120:102);
                charm.transform.localRotation=Quaternion.Euler(0,0,12);
                if(selected)
                {
                    Art(tab.transform,"stage_spark",-width*.22f,54,36,36);
                    Art(tab.transform,"stage_spark",-width*.43f,-15,22,22);
                }
                Label(tab.transform,Titles[i],width*.116f,6,width*.67f,43,selected?White:Ink,selected);
                if(W.Complete(i)) Art(tab.transform,"stage_done",width*.42f,44,54,54);
            }
        }
        void Ribbon(Transform p,string text,float y)
        {
            Art(p,"modal_ribbon_aqua",0,y,639,180);
            Label(p,text,0,y+20,464,59,White,true);
        }
        void BuildMachine()
        {
            Tabs(canvas,605,theme);
            Art(canvas,"stage_stand",0,-118,694,142);
            machine=Pic(canvas,"Machine",StudioArt.Get(StudioArt.Machine),0,192,510,660).rectTransform;
            Ui3DKits.AddSoftShadow(machine.GetComponent<Image>(),new Vector2(0,-8));
            Hit(canvas,"Preview",0,205,520,637,()=>Open(Page.Bag));
            Side(-427,"Bag",StudioArt.Bag,"背包",Page.Bag);
            Side(427,"Shop",StudioArt.Store,"兑换",Page.Shop);
            var tray=Art(canvas,"atelier_card",0,-401,1000,397).rectTransform;
            Art(tray,"modal_ribbon_aqua",0,174,538,127);
            Label(tray,"本期精选",0,188,320,42,White,true);
            int first=theme*Pool;
            for(int i=0;i<3;i++)
            {
                int index=first+(i==0?1:i==1?3:11);
                float x=-358+228*i;
                if(W.Knows(index))Pattern(tray,index,x,18,171);
                else Piece(tray,index,x,19,168);
                Hit(tray,"View"+i,x,19,204,178,()=>Details(index));
            }
            Label(tray,W.Collected(theme)+" / 12",338,61,214,50,Grape);
            Label(tray,"全部款式",338,-8,203,35,Ink);
            Hit(tray,"All",338,29,221,190,()=>Open(Page.Bag));
            int gift=Gift(theme);
            int pending=FirstPending(theme);
            bool welcome=W.Pulls<10 && !W.Complete(theme);
            int show=welcome?Starter:pending>=0?pending:gift;
            if(welcome)Piece(tray,Starter,-312,-111,91);
            else Pattern(tray,show,-312,-111,104);
            string tip=welcome?"再抽 "+(10-W.Pulls)+" 次集齐迎新鞋":
                pending>=0?Names[pending]+"图纸 · 去工坊":
                W.Complete(theme)?"已集齐 · "+Names[gift]:"集齐本期送「"+Names[gift]+"」图纸";
            Label(tray,tip,61,-109,695,38,Ink);
            Hit(tray,"Goal",0,-110,853,102,()=>{
                if(!welcome&&pending>=0)Workshop(pending);else Details(show);
            });
            bool full=W.Complete(theme);
            DrawButton(1,-288,391,full);
            DrawButton(10,213,541,full);
            Label(canvas,full?"本主题已集齐":"再抽 "+W.UntilBonus+" 次必得稀有或典藏碎片 ×8",0,-828,1020,35,Ink);
        }
        int FirstPending(int preferred=-1)
        {
            if(preferred>=0)
            {
                if(Pending(Gift(preferred)))return Gift(preferred);
                for(int i=preferred*Pool;i<(preferred+1)*Pool;i++)if(Pending(i))return i;
                if(Pending(Starter))return Starter;
                return -1;
            }
            for(int i=Count-1;i>=0;i--)
                if(Pending(i))return i;
            return -1;
        }
        bool Pending(int i) => W.HasBlueprint(StudioCatalog.Find(i))&&!W.IsUnlocked(StudioCatalog.Find(i));
        void Side(float x,string id,int key,string text,Page next)
        {
            Pic(canvas,id+"Icon",StudioArt.Get(key),x,181,174,176);
            Btn(canvas,id+"Flag",text,x,77,183,77,Blue,()=>Open(next),38);
            Hit(canvas,id,x,161,189,251,()=>Open(next));
        }
        void DrawButton(int n,float x,float w,bool full)
        {
            var b=Btn(canvas,"Draw"+n,full?"已集齐":"",x,-711,w,176,
                full?Light:n==1?Blue:Lime,full?(UnityAction)null:()=>StartDraw(n),50);
            if(full)return;
            Label(b.transform,n==1?"抽一次":"抽十次",0,37,w-30,58,White,true);
            Amount(b.transform,false,(Price*n).ToString(),0,-28,43,White);
        }
        void Workshop(int index)
        {
            app.PendingPrint=StudioCatalog.Find(index);
            app.PendingPrintSlot=app.PendingPrint!=null ? app.PendingPrint.slot : ItemSlot.Dress;
            app.OpenPrintTab=true;
            app.Show(ScreenId.Workshop);
        }
    }
}
