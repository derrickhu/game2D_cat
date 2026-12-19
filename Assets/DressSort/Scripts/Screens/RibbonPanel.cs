using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Strip = DressSort.RibbonBoard.Strip;

namespace DressSort
{
    public sealed class RibbonPanel : Panel, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        const int BatchSize = 24;
        static readonly Vector2 Middle = new Vector2(.5f,.5f);
        static readonly Vector2 Top = new Vector2(.5f,1);
        static readonly Vector2 Bottom = new Vector2(.5f,0);
        enum Phase { Ready, Running, Pause, Failed, Clearing, Complete }
        Phase phase;
        int index, run, hearts, lastSecond;
        float clock, zoom, scale, noticeUntil, guideUntil, clearAt;
        bool helped, rescued, watching, timedOut;
        RibbonBoard board;
        RectTransform cabinet, field, pattern, modal;
        Text title, timer, counter, message, lens, hint;
        readonly Image[] life = new Image[3];
        readonly List<RibbonMesh> batches = new List<RibbonMesh>();
        readonly Dictionary<Strip,RibbonMesh> owners = new Dictionary<Strip,RibbonMesh>();
        RibbonMesh fx;
        struct Flight { public Strip strip; public float start, travel; public bool bump; }
        readonly List<Flight> moving = new List<Flight>();
        Vector2 offset, down, anchor;
        int? pointer;
        float pressed;
        bool dragging, inspecting;
        Strip chosen;
        Vector2 available;
        bool Open => phase == Phase.Ready || phase == Phase.Running;

        protected override void Build()
        {
            var floor = UiKit.Backdrop(transform, Ui3DKits.GetSprite("sunlit_oak_floor"));
            floor.rectTransform.anchorMax = Vector2.right;
            floor.rectTransform.offsetMax = new Vector2(0, 340 + ScreenFit.BottomPad);
            floor.preserveAspect = false;
            floor.transform.SetAsFirstSibling();
            var tray = UiKit.Backdrop(root, Ui3DKits.GetSprite("berry_well"));
            tray.type = Image.Type.Sliced;
            tray.pixelsPerUnitMultiplier = 1.72f;
            tray.preserveAspect = false;
            tray.raycastTarget = true;
            cabinet = tray.rectTransform;
            field = UiKit.Stretch(cabinet, "RibbonField");
            field.offsetMin = new Vector2(35,52);
            field.offsetMax = new Vector2(-35,-32);
            field.gameObject.AddComponent<RectMask2D>();
            pattern = UiKit.Rect(field, "Pattern", Middle, Vector2.zero, new Vector2(700,820));
            fx = NewMesh("Flying");
            Ui3DKits.MakeJellyButton(root,"Pause","soft_blue","",Top,new Vector2(-440,-54),
                Vector2.one*98,32,Color.white,onClick:Pause);
            title = Plate("PatternName",0,386);
            timer = Plate("Clock",371,234);
            var heart=app.Database.rewardConfetti.Find(s=>s && s.name=="fx_heart");
            for(int i=0;i<3;i++)
                life[i]=UiKit.Icon(root,"Life"+i,heart?heart:Ui3DKits.GetSprite("launch_heart"),Top,
                    new Vector2((i-1)*52,-126),Vector2.one*42);
            lens = Tool("Lens","放大",-370,ToggleZoom);
            hint = Tool("Hint","提示 1",370,Hint);
            counter = Ui3DKits.MakeText(root,"Remaining","",Bottom,new Vector2(0,131),
                new Vector2(416,75),47,Ui3DKits.Cocoa,withOutline:true);
            message = Ui3DKits.MakeText(root,"Tip","",Bottom,new Vector2(0,57),
                new Vector2(514,60),29,Ui3DKits.Cocoa,withOutline:true);
        }

        RibbonMesh NewMesh(string name)
        {
            var mesh=UiKit.Stretch(pattern,name).gameObject.AddComponent<RibbonMesh>();
            mesh.raycastTarget=false;
            return mesh;
        }

        Text Plate(string name,float x,float width)
        {
            var bg=UiKit.Icon(root,name,Ui3DKits.GetSprite("soft_bar_blue"),Top,
                new Vector2(x,-55),new Vector2(width,88));
            bg.preserveAspect=false;
            return Ui3DKits.MakeText(bg.transform,"Label","",Middle,new Vector2(0,4),
                new Vector2(width-12,70),40,Color.white,withOutline:true,outlineColor:Ui3DKits.StrokeTeal);
        }

        Text Tool(string name,string caption,float x,UnityEngine.Events.UnityAction click)
        {
            var b=Ui3DKits.MakeJellyButton(root,name,x<0?"lobby_blue":"lobby_lime",caption,
                Bottom,new Vector2(x,104),new Vector2(262,123),42,Color.white,onClick:click);
            return b.GetComponentInChildren<Text>();
        }

        internal void OpenChart(int chart)
        {
            if (gameObject.activeInHierarchy) return;
            index = chart==2 ? 2 : Mathf.Min(app.Wardrobe.RibbonPages,1);
            app.Show(ScreenId.Ribbon);
        }

        public override void OnShow()
        {
            app.HeroStage?.ShowOutfit(app.Wardrobe.EquippedDress,app.Wardrobe.EquippedWings,
                app.Wardrobe.EquippedHair,app.Wardrobe.EquippedShoes);
            StartChart();
        }

        public override void OnHide()
        {
            ++run;
            watching=false;
            CancelTouch();
            CloseModal();
        }

        void StartChart()
        {
            ++run;
            CloseModal();
            CancelTouch();
            moving.Clear();
            fx.Flights.Clear();
            fx.SetVerticesDirty();
            owners.Clear();
            board=RibbonPatterns.Create(index);
            for(int k=0;k<board.Strips.Length;k+=BatchSize)
            {
                int b=k/BatchSize, end=Mathf.Min(k+BatchSize,board.Strips.Length);
                if(b==batches.Count)batches.Add(NewMesh("Satin"+b));
                batches[b].gameObject.SetActive(true);
                batches[b].Bind(board.Strips,k,end);
                for(int j=k;j<end;j++)owners.Add(board.Strips[j],batches[b]);
            }
            for(int i=(board.Strips.Length+BatchSize-1)/BatchSize;i<batches.Count;i++)
                batches[i].gameObject.SetActive(false);
            fx.transform.SetAsLastSibling();
            clock=board.Duration;
            lastSecond=-1;
            helped=rescued=watching=timedOut=false;
            hearts=3;
            phase=Phase.Ready;
            offset=Vector2.zero;
            zoom=1;
            hint.text="提示 1";
            title.text=index==2 ? "挑战 · "+board.Name : board.Name+"   "+(index+1)+"/2";
            Layout();
            Refresh();
            Tip("点图放大，沿箭头抽出彩带",4);
        }

        void Layout()
        {
            available=root.rect.size;
            float top=Mathf.Clamp(available.y*.19f,310,412);
            float margin=Mathf.Max(12,(available.x-1100)*.5f);
            cabinet.offsetMin=new Vector2(margin,202);
            cabinet.offsetMax=new Vector2(-margin,-top);
            float h=ScreenFit.CanvasH;
            app.HeroStage?.SetGameStageHorizon(1-(ScreenFit.TopPad+top)/h,1-(ScreenFit.TopPad+163)/h);
            scale=Mathf.Min(field.rect.width/700,field.rect.height/815);
            View();
        }

        void View()
        {
            Vector2 half=field.rect.size*.5f;
            Vector2 extent=Vector2.Max(Vector2.zero,pattern.sizeDelta*(scale*zoom*.5f)-half);
            offset=Vector2.Min(extent,Vector2.Max(-extent,offset));
            bool full=inspecting || zoom==1;
            pattern.anchoredPosition=full?Vector2.zero:offset;
            pattern.localScale=Vector3.one*(full?scale:scale*zoom);
            lens.text=zoom>1?"缩小":"放大";
        }

        void Refresh()
        {
            counter.text="剩余 "+board.Remaining+" 条";
            for(int i=0;i<3;i++)life[i].color=i<hearts?Color.white:new Color(.35f,.4f,.55f,.55f);
            SetClock();
        }

        void SetClock()
        {
            int t=Mathf.CeilToInt(clock);
            if(t==lastSecond)return;
            lastSecond=t;
            timer.text=(t/60).ToString("00")+":"+(t%60).ToString("00");
            timer.color=t<=10 ? new Color32(255,217,58,255) : Color.white;
            if (t==10) Sfx.Play(SfxId.StepsWarn);
        }

        void Tip(string text,float seconds=1.6f)
        {
            message.text=text;
            noticeUntil=Time.unscaledTime+seconds;
        }

        void Mark(Strip p,bool project=false,float stop=0,float seconds=1)
        {
            fx.Highlight=p;
            fx.Project=project;
            fx.Stop=stop;
            guideUntil=Time.unscaledTime+seconds;
            fx.SetVerticesDirty();
        }

        void Focus(Vector2 point)
        {
            zoom=index==0?2.7f:3.2f;
            offset=-point*(scale*zoom);
            View();
            Tip("拖动看图，按住看方向");
        }

        void ToggleZoom()
        {
            if(!Open || pointer.HasValue)return;
            if(zoom==1)Focus(Vector2.zero);
            else { zoom=1;offset=Vector2.zero;View();Tip("按住预览，滑开取消"); }
        }

        void Hint()
        {
            if(!Open || pointer.HasValue)return;
            if(helped){Tip("本幅提示已用完");return;}
            Strip p=board.FindExit();
            if(p==null)return;
            helped=true;
            hint.text="提示 0";
            Focus(p.Head);
            Mark(p,true,0,4);
            Tip("试试发亮的彩带",3);
            Sfx.Play(SfxId.Pin);
        }

        Vector2 Local(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(field,e.position,e.pressEventCamera,out var p);
            return p;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if(!Open || pointer.HasValue || app.PageCovered || e.button!=PointerEventData.InputButton.Left)return;
            down=Local(e);
            if(!field.rect.Contains(down))return;
            pointer=e.pointerId;
            pressed=Time.unscaledTime;
            dragging=false;
            anchor=offset;
            chosen=board.Pick((down-offset)/(scale*zoom));
            Mark(chosen);
        }

        public void OnDrag(PointerEventData e)
        {
            if(pointer!=e.pointerId)return;
            Vector2 delta=Local(e)-down;
            if(!dragging && delta.sqrMagnitude<20*20)return;
            if(inspecting){CancelTouch();Tip("已取消");return;}
            if(!dragging){dragging=true;Mark(null);}
            if(zoom>1){offset=anchor+delta;View();}
        }

        public void OnPointerUp(PointerEventData e)
        {
            if(pointer!=e.pointerId)return;
            bool tap=!dragging && (Local(e)-down).sqrMagnitude<20*20;
            var p=chosen;
            bool magnify=zoom==1 && !inspecting;
            CancelTouch();
            if(!tap || !Open)return;
            Tip(zoom>1?"拖动看图，按住看方向":"点击放大，找出口");
            if(magnify)Focus(down/scale);
            else if(p!=null)Pull(p);
        }

        void CancelTouch()
        {
            pointer=null;
            chosen=null;
            if(inspecting){inspecting=false;View();}
            Mark(null);
        }

        void Pull(Strip p)
        {
            if(!Open || p.Removed)return;
            for(int i=0;i<moving.Count;i++)if(moving[i].strip==p)return;
            var blocker=board.Blocker(p,out float distance);
            if(blocker==null && !board.Pull(p))return;
            owners[p].InFlight(p,true);
            moving.Add(new Flight { strip=p, start=Time.unscaledTime, bump=blocker!=null,
                travel=blocker!=null?Mathf.Clamp(distance-board.Step*.92f,1,50):p.Length+900 });
            if(blocker!=null)
            {
                hearts--;
                Sfx.Play(SfxId.Deny,.74f);
                Mark(p,true,distance);
                Vector2 impact=(p.Head+p.Dir*distance)*scale*zoom+offset;
                if(!field.rect.Contains(impact))
                {
                    zoom=1;offset=Vector2.zero;View();
                }
                Tip("前面有彩带，剩 "+hearts+" 次机会");
                if(hearts==0)Fail(false);
            }
            else
            {
                phase=Phase.Running;
                Sfx.Play(board.Remaining%2==0?SfxId.Silk:SfxId.Feather);
                if(board.Remaining==0)
                {
                    phase=Phase.Clearing;
                    clearAt=Time.unscaledTime+.48f;
                    app.Wardrobe.CompleteRibbon(index);
                    Tip("全部抽出来啦！");
                }
            }
            Refresh();
        }

        void Update()
        {
            if(board==null)return;
            if(root.rect.size!=available)Layout();
            float now=Time.unscaledTime;
            if(phase==Phase.Running)
            {
                clock=Mathf.Max(0,clock-Time.unscaledDeltaTime);
                SetClock();
                if(clock<=0)Fail(true);
            }
            if(Open && chosen!=null && !dragging && !inspecting && now-pressed>.28f)
            {
                inspecting=true;View();Mark(chosen,true,0,60);Tip("松开抽走，滑开取消",60);
            }
            if(fx.Highlight!=null && now>=guideUntil)Mark(null);
            if(noticeUntil>0 && now>=noticeUntil)
            {
                noticeUntil=0;
                message.text=zoom>1?"按住看方向，滑开取消":"点击放大，找出口";
            }
            if(moving.Count>0)
            {
                fx.Flights.Clear();
                for(int i=moving.Count-1;i>=0;i--)
                {
                    var m=moving[i];
                    float t=Mathf.Clamp01((now-m.start)/(m.bump?.26f:.39f));
                    if(t>=1)
                    {
                        owners[m.strip].InFlight(m.strip,false);
                        moving.RemoveAt(i);
                        continue;
                    }
                    float k=m.bump?Mathf.Sin(t*Mathf.PI):t*(.60f+.40f*t);
                    fx.Flights.Add(new RibbonMesh.Motion {strip=m.strip,slide=m.travel*k});
                }
                fx.SetVerticesDirty();
            }
            if(phase==Phase.Clearing && now>=clearAt)Finish();
        }

        void OnApplicationPause(bool paused){if(paused)Pause();}
        void OnApplicationFocus(bool focused){if(!focused)Pause();}

        void Pause()
        {
            if(!Open)return;
            bool ready=phase==Phase.Ready;
            phase=Phase.Pause;
            CancelTouch();
            void Resume(){CloseModal();phase=ready?Phase.Ready:Phase.Running;}
            var box=Dialog("暂停中","沿箭头看，前方没有彩带就能抽走",Resume);
            Choice(box,"继续",0,Resume);
            Choice(box,"回到头饰",-154,Leave,false);
        }

        void Leave()
        {
            if(!watching)app.Show(ScreenId.DressUp);
        }

        void Fail(bool timeout)
        {
            CancelTouch();
            timedOut=timeout;
            phase=Phase.Failed;
            Sfx.Play(SfxId.Stuck);
            var box=Dialog(timeout?"时间到啦":"机会用完啦","还剩 "+board.Remaining+" 条彩带",Leave);
            if(!rescued)
            {
                var ad=Ui3DKits.MakeJellyButton(box,"Rescue","hero_btn_emerald",
                    timeout?"看视频 +60 秒":"看视频 +2 次",Middle,new Vector2(0,-103),
                    new Vector2(570,132),44,Color.white,Ui3DKits.Keys.IcoAdPlay,75,onClick:Rescue);
                ad.gameObject.AddComponent<Ui3DBreathe>();
            }
            Choice(box,"重试本幅",rescued?0:-154,()=>{if(!watching)StartChart();},rescued);
        }

        void Rescue()
        {
            if(phase!=Phase.Failed || watching || rescued)return;
            int ticket=run;
            watching=true;
            string unit=WxBridge.ActivityAdUnitId;
            string scene=timedOut?"ribbon_time":"ribbon_life";
            Analytics.AdRequest(scene,unit);
            WxBridge.ShowRewarded(unit,()=>{
                if(!this || ticket!=run || !watching)return;
                Analytics.AdShow(scene,unit);
                Analytics.AdClose(scene,unit,true);
                watching=false;
                rescued=true;
                if(timedOut)clock=60;else hearts=2;
                Refresh();
                CloseModal();
                phase=Phase.Running;
            },early=>{
                if(!this || ticket!=run || !watching)return;
                if(early)Analytics.AdClose(scene,unit,false);
                else Analytics.AdError(scene,unit,"load_or_show_failed");
                watching=false;
                modal.Find("Board/Detail").GetComponent<Text>().text=early?"看完视频才能继续":"视频暂不可用，可以重试本幅";
            });
        }

        void Finish()
        {
            phase=Phase.Complete;
            app.HeroStage?.PlayGameCheer();
            Sfx.Play(SfxId.Confetti);
            Sfx.Play(SfxId.Reveal);
            bool bonus=index==2;
            bool earned=index==1;
            var box=Dialog(bonus?"挑战完成":earned?"获得新头饰":"蝴蝶结完成",
                bonus?"蜜糖小蜂全部解开啦":earned?"樱桃缎带发卡":"再完成双樱桃，收下樱桃缎带发卡",Leave);
            if(earned)
                Choice(box,"戴上看看",0,()=>{app.Wardrobe.WearRibbon(true);Leave();});
            else if(!bonus)
                Choice(box,"下一幅 · 双樱桃",0,()=>{index=1;StartChart();});
            Choice(box,"回到头饰",bonus?0:-154,Leave,bonus);
        }

        RectTransform Dialog(string heading,string detail,UnityEngine.Events.UnityAction close)
        {
            var box=Ui3DKits.MakeModalShell(transform,"RibbonDialog",heading,new Vector2(858,776),
                "modal_ribbon_rose",out Button x,out _,out _,out _,out _);
            modal=box.parent as RectTransform;
            Sfx.BindClick(x,close);
            Sprite icon=index==2?Ui3DKits.GetSprite("soft_star_icon"):RibbonClip.Icon;
            UiKit.Icon(box,"Prize",icon,Middle,new Vector2(0,185),new Vector2(254,204));
            Ui3DKits.MakeText(box,"Detail",detail,Middle,new Vector2(0,43),new Vector2(805,70),39,Ui3DKits.Cocoa);
            return box;
        }

        static void Choice(Transform parent,string caption,float y,UnityEngine.Events.UnityAction action,bool primary=true)
        {
            Ui3DKits.MakeJellyButton(parent,"Action"+y,primary?"lobby_lime":"lobby_blue",caption,
                Middle,new Vector2(0,y-103),new Vector2(506,125),44,Color.white,onClick:action);
        }

        void CloseModal()
        {
            if(!modal)return;
            modal.gameObject.SetActive(false);
            if(Application.isPlaying)Destroy(modal.gameObject);else DestroyImmediate(modal.gameObject);
            modal=null;
        }
    }
}
