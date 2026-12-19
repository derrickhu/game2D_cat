using System;
using System.Collections.Generic;
using UnityEngine;
using static DressSort.StudioCatalog;

namespace DressSort
{
    [Serializable]
    public sealed class StudioSave
    {
        public int tickets, pulls, shelfDay, refreshDay;
        public int[] pieces = new int[Starter + 1];
        public int[] bought = new int[Regular];
        public StudioReceipt receipt;
        public bool pending;
    }

    [Serializable]
    public sealed class StudioDrop
    {
        public int item = -1, material = -1, quantity, exchanged;
    }

    [Serializable]
    public sealed class StudioReceipt
    {
        public int theme, spent, tickets, welcome, requested;
        public List<StudioDrop> drops = new List<StudioDrop>();
        public List<int> patterns = new List<int>();
    }

    public partial class WardrobeService
    {
        readonly System.Random studioRandom = new System.Random();
#if UNITY_EDITOR
        public WardrobeService(GameDatabase database,System.Random rolls) : this(database)
        {
            studioRandom=rolls;
        }
#endif
        StudioSave Studio => data.studio;
        public int Tickets => Studio.tickets;
        public int Pulls => Studio.pulls;
        public int UntilBonus => 10 - Pulls % 10;
        public ItemDef EquippedShoes => database.Find(data.equippedShoes);
        public StudioReceipt Outstanding => Studio.pending ? Studio.receipt : null;
        public static int ShelfDay => (int)(DateTime.Today.Ticks / TimeSpan.TicksPerDay);
        public bool Refreshed => Studio.refreshDay == ShelfDay;
        public bool Knows(int i)
        {
            var item = StudioCatalog.Find(i);
            return item != null && (HasBlueprint(item) || IsUnlocked(item));
        }
        public int Pieces(int i) => Knows(i) ? Need(i) : (uint)i <= Starter ? Studio.pieces[i] : 0;
        public int Collected(int theme)
        {
            int n=0;
            for(int i=0;i<Pool;i++) if(Knows(theme*Pool+i)) n++;
            return n;
        }
        public bool Complete(int theme) => Collected(theme)==Pool;

        void PrepareStudio()
        {
            if (data.studio == null) data.studio = new StudioSave();
            var s = Studio;
            if (s.pieces == null || s.pieces.Length != Starter + 1) Array.Resize(ref s.pieces,Starter+1);
            if (s.bought == null || s.bought.Length != Regular) Array.Resize(ref s.bought,Regular);
            s.pulls = Math.Max(0,s.pulls);
            s.tickets = Math.Max(0,s.tickets);
            if (!s.pending || s.receipt == null || s.receipt.drops == null || s.receipt.drops.Count == 0)
            {
                s.receipt=null;
                s.pending=false;
            }
        }

        // Always resolve in order. A print known earlier in this batch consumes no more pieces.
        void GivePieces(int i, int count, StudioReceipt receipt)
        {
            int accepted = Math.Min(count,Need(i)-Pieces(i));
            if (accepted > 0)
            {
                Studio.pieces[i] += accepted;
                if (Studio.pieces[i] == Need(i))
                {
                    data.blueprints.Add(Id(i));
                    receipt.patterns.Add(i);
                }
            }
            receipt.tickets += count-accepted;
        }

        void CompleteCollection(int theme,StudioReceipt receipt)
        {
            int gift = Gift(theme);
            if (!Complete(theme) || Knows(gift)) return;
            data.blueprints.Add(Id(gift));
            receipt.patterns.Add(gift);
        }

        // Preview and ad callbacks never perform a roll. Commit the entire receipt with the wallet.
        public StudioReceipt Pull(int theme,int amount)
        {
            if ((uint)theme>=Themes || (amount!=1 && amount!=10) || Outstanding!=null ||
                Complete(theme) || ButtonBalance < amount*Price) return null;
            var r = new StudioReceipt {theme=theme,requested=amount};
            for (int j=0;j<amount && !Complete(theme);j++)
            {
                var drop = new StudioDrop();
                r.drops.Add(drop);
                r.spent+=Price;
                r.tickets++;
                bool guaranteed = ++Studio.pulls%10==0;
                if (!guaranteed && studioRandom.Next(100)<MaterialPercent)
                {
                    drop.material = studioRandom.Next(CraftCatalog.MatCount);
                    drop.quantity=1;
                    if (Receive(drop.material,1)==0)
                    {
                        drop.exchanged=1;
                        r.tickets++;
                    }
                }
                else
                {
                    int x=studioRandom.Next(100);
                    int grade=guaranteed ? (x<80 ? 1 : 2) : (x<68 ? 0 : x<93 ? 1 : 2);
                    int k=studioRandom.Next(6-2*grade), width=3-grade;
                    drop.item=theme*Pool + k/width*6 + (grade==0?0:grade==1?3:5) + k%width;
                    int q=studioRandom.Next(100);
                    drop.quantity=guaranteed ? 8 : q<60 ? 3 : q<90 ? 5 : 8;
                    int previous=r.tickets;
                    GivePieces(drop.item,drop.quantity,r);
                    drop.exchanged=r.tickets-previous;
                }
                int bonus=Pulls==1 ? 4 : Pulls==5 ? 6 : Pulls==10 ? 10 : 0;
                if (bonus>0)
                {
                    GivePieces(Starter,bonus,r);
                    r.welcome+=bonus;
                }
            }
            CompleteCollection(theme,r);
            data.buttonBalance-=r.spent;
            Studio.tickets+=r.tickets;
            Studio.receipt=r;
            Studio.pending=true;
            Save();
            return r;
        }

        public void Seen(StudioReceipt r)
        {
            if (r==null || r!=Outstanding) return;
            Studio.pending=false;
            Studio.receipt=null;
            Save();
        }

        public static int ShelfStart(int day,int page) => ((day+page)%(Regular/6))*6;
        public static int DaysToOffer(int i, int day) => (i/6 - day%(Regular/6) + Regular/6)%(Regular/6);
        public int Purchased(int i) => Studio.shelfDay==ShelfDay ? Studio.bought[i] : 0;
        public bool CanRefresh(int day)
        {
            if (day!=ShelfDay || Refreshed) return false;
            for(int i=ShelfStart(day,1);i<ShelfStart(day,1)+6;i++) if(!Knows(i)) return true;
            return false;
        }
        public bool RefreshShelf(int day)
        {
            if (!CanRefresh(day)) return false;
            Studio.refreshDay=day;
            Save();
            return true;
        }

        public bool Exchange(int i,int day,out StudioReceipt receipt)
        {
            receipt=null;
            if ((uint)i>=Regular || day!=ShelfDay || Tickets<Rate || Knows(i) ||
                Purchased(i)>=DailyLimit || Outstanding!=null) return false;
            int page=DaysToOffer(i,day);
            if (page!=0 && !(page==1 && Refreshed)) return false;
            if (Studio.shelfDay!=day)
            {
                Array.Clear(Studio.bought,0,Regular);
                Studio.shelfDay=day;
            }
            Studio.bought[i]++;
            Studio.tickets-=Rate;
            receipt=new StudioReceipt {theme=i/Pool};
            GivePieces(i,1,receipt);
            CompleteCollection(i/Pool,receipt);
            Save();
            return true;
        }
    }
}
