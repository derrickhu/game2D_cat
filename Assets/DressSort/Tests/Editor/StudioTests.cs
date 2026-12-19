#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using static DressSort.StudioCatalog;

namespace DressSort.Tests.Editor
{
    public class StudioTests : SaveSlotFixture
    {
        sealed class Tape : System.Random
        {
            readonly Queue<int> rolls;
            public Tape(params int[] numbers){rolls=new Queue<int>(numbers);}
            public override int Next(int max)
            {
                int n=rolls.Dequeue();
                Assert.That(n,Is.InRange(0,max-1));
                return n;
            }
        }

        GameDatabase db;
        bool restore;
        string saved;
        [SetUp] public void SetUp()
        {
            restore=WardrobeService.HasLocal;
            saved=WardrobeService.RawLocal;
            db=AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
        }
        [TearDown] public void TearDown()
        {
            if(restore) WardrobeService.WriteRaw(saved);
            else WardrobeService.WriteRaw("");
            PlayerPrefs.Save();
        }
        WardrobeService Create(StudioSave state,params int[] numbers)
        {
            WardrobeService.WriteRaw("{\"buttonBalance\":120,\"studio\":"+JsonUtility.ToJson(state)+"}");
            return new WardrobeService(db,new Tape(numbers));
        }

        [Test] public void CatalogAndWearableResources()
        {
            int wings=0;
            var shoeBytes=Resources.Load<TextAsset>("Studio/shoes").bytes;
            Assert.NotNull(StudioArt.Paper);
            var seen=new HashSet<string>();
            for(int i=0;i<Count;i++)
            {
                var item=StudioCatalog.Find(i);
                Assert.IsTrue(seen.Add(item.id));
                Assert.AreSame(item,db.Find(item.id));
                Assert.AreEqual(i,Index(item.id));
                Assert.IsFalse(item.boardEligible);
                Assert.NotNull(item.ResolveIcon());
                var recipe=CraftCatalog.RecipeOf(item.id);
                Assert.IsTrue(CraftCatalog.Any(recipe),item.id);
                Assert.AreEqual(CraftCatalog.MatCount,recipe.Length);
                int kinds=0,total=0;
                for(int m=0;m<recipe.Length;m++)
                {
                    Assert.That(recipe[m],Is.InRange(0,CraftCatalog.Capacity(m)),item.id);
                    if(recipe[m]>0) kinds++;
                    total+=recipe[m];
                }
                Assert.That(kinds,Is.InRange(2,5),item.id);
                Assert.AreEqual(i==Starter?6:(Wing(i)?12:9)+Grade(i)*3,total,item.id);
                Assert.Positive(recipe[(int)CraftMat.Cloth],item.id);
                Assert.Zero(recipe[(int)CraftMat.Hair],item.id);
                if(Wing(i)) Assert.Positive(recipe[(int)CraftMat.Stardust],item.id);
                if(item.slot==ItemSlot.Wings)
                {
                    wings++;
                    Assert.IsTrue(WardrobeStyleCatalog.TryGetWingVisual(item.id,out _));
                }
                else
                {
                    Assert.AreEqual(ItemSlot.Shoes,item.slot);
                    int offset=System.BitConverter.ToInt32(shoeBytes,i*4);
                    Assert.That(offset,Is.InRange(160,shoeBytes.Length-4));
                }
            }
            Assert.AreEqual(13,wings);
            Assert.IsNull(db.Find("spool_40"));
            Assert.AreEqual(240,db.items.Count);
        }
        [Test]
        public void ShoeMeshesHaveValidIndicesAndFitTheRigAfterPacking()
        {
            var data = Resources.Load<TextAsset>("Studio/shoes").bytes;
            var shader = Resources.Load<Shader>("Studio/Shoe");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            int next = Count * 4;
            using (var input = new System.IO.BinaryReader(new System.IO.MemoryStream(data)))
            for (int i = 0; i < Count; ++i)
            {
                string id = Id(i);
                int offset = System.BitConverter.ToInt32(data, i * 4);
                if (Wing(i))
                {
                    Assert.Zero(offset, id);
                    continue;
                }
                Assert.AreEqual(next, offset, id);
                input.BaseStream.Position = offset;
                int n = input.ReadUInt16(), faces = input.ReadUInt16();
                next += 4 + n * 9 + faces * 6;
                Assert.That(next, Is.LessThanOrEqualTo(data.Length), id);
                int low = int.MaxValue, high = 0, inward = 0, outward = 0;
                for (int j = 0; j < n; ++j)
                {
                    int x = input.ReadInt16(), y = input.ReadInt16();
                    input.ReadInt16();
                    input.BaseStream.Position += 3;
                    low = Mathf.Min(low, y);
                    high = Mathf.Max(high, y);
                    inward = Mathf.Max(inward, -x);
                    outward = Mathf.Max(outward, x);
                }
                Assert.Zero(low, id);
                Assert.Greater(high, 1500, id); // Overlap the original leg above the ankle cut.
                // Local +X points outwards after mirroring. Reserve a 6 mm gap
                // between the insteps and allow the outer pompoms to reach 93 mm.
                Assert.LessOrEqual(inward, 900, id);
                Assert.LessOrEqual(outward, 930, id);
                Assert.Positive(faces, id);
                for (int j = 0; j < faces; ++j)
                {
                    int x = input.ReadUInt16(), y = input.ReadUInt16(), z = input.ReadUInt16();
                    if (x >= n || y >= n || z >= n || x == y || y == z || z == x)
                        Assert.Fail(id + " invalid triangle " + j);
                }
            }
            Assert.AreEqual(data.Length, next);
        }

        [Test] public void AllStudioPrintsConsumeExactlyOnceAndSurviveReload()
        {
            for(int i=0;i<Count;i++)
            {
                WardrobeService.WriteRaw("{\"levelsCleared\":1,\"seriesApplied\":true}");
                var w=new WardrobeService(db);
                var item=StudioCatalog.Find(i);
                Assert.IsTrue(w.AddBlueprint(item));
                var cost=CraftCatalog.RecipeOf(item.id);
                var stock=(int[])cost.Clone();
                int last=System.Array.FindLastIndex(stock,n=>n>0);
                stock[last]--;
                stock[(int)CraftMat.Hair]=1;
                w.AddMaterials(stock);
                Assert.IsFalse(w.AnyCraftReady,item.id);
                Assert.IsFalse(w.CanCraft(item),item.id);
                Assert.IsFalse(w.Craft(item),item.id);
                for(int m=0;m<stock.Length;m++) Assert.AreEqual(stock[m],w.MaterialCount((CraftMat)m),item.id);
                var credit=new int[CraftCatalog.MatCount];
                credit[last]=1;
                w.AddMaterials(credit);
                Assert.IsTrue(w.AnyCraftReady,item.id);
                Assert.AreSame(item,w.NewlyCraftable(credit),item.id);
                Assert.IsTrue(w.Craft(item),item.id);
                w.Reload();
                Assert.IsTrue(w.IsUnlocked(item),item.id);
                Assert.IsEmpty(w.Blueprints(item.slot,false),item.id);
                w.AddMaterials(cost);
                Assert.IsFalse(w.Craft(item),item.id);
                for(int m=0;m<cost.Length;m++)
                    Assert.AreEqual(cost[m]+(m==(int)CraftMat.Hair?1:0),w.MaterialCount((CraftMat)m),item.id);
            }
        }

        [Test] public void OrdinaryRollHasExactlyEighteenMaterialBuckets()
        {
            var rolls=new List<int>();
            int total=0;
            for(int x=0;x<100;x++)
            {
                rolls.Add(x);
                if(x<18) rolls.Add(x%CraftCatalog.MatCount);
                else rolls.AddRange(new[]{0,0,0});
                if((x+1)%9==0) rolls.AddRange(new[]{0,0,0});
            }
            var w=Create(new StudioSave(),rolls.ToArray());
            w.AddButtons((100+100/9)*Price-w.ButtonBalance); // 每 9 次普通抽穿插一次保底
            for(int x=0;x<100;x++)
            {
                var r=w.Pull(0,1);
                Assert.NotNull(r);
                if(r.drops[0].material>=0) total++;
                Assert.AreEqual(x<18,r.drops[0].material>=0);
                w.Seen(r);
                if((x+1)%9!=0) continue;
                r=w.Pull(0,1);
                Assert.AreEqual(-1,r.drops[0].material);
                Assert.AreEqual(8,r.drops[0].quantity);
                w.Seen(r);
            }
            Assert.AreEqual(18,total);
        }

        [Test] public void StartingTenSavesOnceAndCanResumeWithoutReroll()
        {
            var rolls=new List<int>();
            for(int j=0;j<9;j++){rolls.Add(MaterialPercent-1);rolls.Add(j%8);}
            rolls.Add(80);rolls.Add(1);rolls.Add(0);
            var w=Create(new StudioSave(),rolls.ToArray());
            Assert.IsNull(w.Pull(-1,1));
            Assert.IsNull(w.Pull(0,2));
            var r=w.Pull(1,10);
            Assert.AreEqual(120,r.spent);
            Assert.AreEqual(10,r.tickets);
            Assert.AreEqual(0,w.ButtonBalance);
            Assert.AreEqual(20,r.welcome);
            Assert.AreEqual(23,r.drops[9].item);
            Assert.AreEqual(8,r.drops[9].quantity);
            Assert.AreEqual(2,w.MaterialCount(CraftMat.Cloth));
            Assert.IsTrue(w.Knows(Starter));
            Assert.IsFalse(w.IsUnlocked(StudioCatalog.Find(Starter)));
            w.AddButtons(120);
            w.Reload();
            Assert.AreEqual(10,w.Outstanding.drops.Count);
            Assert.AreEqual(1,w.Outstanding.theme);
            w.Seen(r);
            Assert.IsNull(w.Pull(0,1));
            w.Seen(w.Outstanding);
            w.Reload();
            Assert.IsNull(w.Outstanding);
            Assert.AreEqual(120,w.ButtonBalance);
            Assert.AreEqual(10,w.Tickets);
            var item=StudioCatalog.Find(Starter);
            Assert.IsFalse(w.Craft(item));
            Assert.AreEqual(2,w.MaterialCount(CraftMat.Cloth));
            w.AddMaterial(CraftMat.Cloth,2);
            Assert.IsTrue(w.Craft(item));
            Assert.IsFalse(w.Craft(item));
            Assert.Zero(w.MaterialCount(CraftMat.Cloth));
            Assert.Zero(w.MaterialCount(CraftMat.DyeRed));
            Assert.Zero(w.MaterialCount(CraftMat.Lace));
            Assert.IsEmpty(w.Blueprints(ItemSlot.Shoes,false));
            w.Equip(item);w.Reload();
            Assert.AreSame(item,w.EquippedShoes);
            w.Unequip(ItemSlot.Shoes);w.Reload();
            Assert.IsNull(w.EquippedShoes);
        }
        [Test] public void SharedTenthNeverDropsMaterialsAndConvertsExtra()
        {
            var state=new StudioSave {pulls=18};
            state.pieces[27]=28;
            var w=Create(state,0,0,79,0,99,MaterialPercent,68,0,90);
            w.AddMaterial(CraftMat.Cloth,CraftCatalog.Capacity(0));
            var ninth=w.Pull(1,1);
            Assert.AreEqual(2,ninth.tickets);
            Assert.AreEqual(1,ninth.drops[0].exchanged);
            w.Seen(ninth);w.Reload();
            var tenth=w.Pull(2,1);
            Assert.AreEqual(27,tenth.drops[0].item);
            Assert.AreEqual(8,tenth.drops[0].quantity);
            Assert.AreEqual(7,tenth.tickets);
            Assert.AreEqual(6,tenth.drops[0].exchanged);
            Assert.AreEqual(1,tenth.patterns.Count);
            w.Seen(tenth);
            var dup=w.Pull(2,1);
            Assert.AreEqual(9,dup.tickets);
            Assert.IsEmpty(dup.patterns);
            Assert.AreEqual(18,w.Tickets);
        }
        [Test] public void EarlyFinishChargesOneDrawAndStops()
        {
            var state=new StudioSave {pulls=11};
            state.pieces[0]=19;
            var w=Create(state,MaterialPercent,0,0,0);
            for(int i=1;i<Pool;i++)w.AddBlueprint(StudioCatalog.Find(i));
            var r=w.Pull(0,10);
            Assert.AreEqual(108,w.ButtonBalance);
            Assert.AreEqual(12,w.Pulls);
            Assert.AreEqual(3,w.Tickets);
            Assert.AreEqual(1,r.drops.Count);
            CollectionAssert.AreEqual(new[]{0,Gift(0)},r.patterns);
            w.Seen(r);
            w.AddButtons(12);
            var gift=StudioCatalog.Find(Gift(0));
            Assert.IsFalse(w.Craft(gift));
            w.AddMaterials(CraftCatalog.RecipeOf(gift.id));
            Assert.IsTrue(w.Craft(gift));
            w.Reload();
            Assert.IsTrue(w.Complete(0));
            Assert.IsNull(w.Pull(0,1));
            Assert.IsNull(w.Pull(0,10));
            Assert.AreEqual(120,w.ButtonBalance);
            Assert.IsFalse(w.Complete(1));
        }
        [Test] public void ExchangeRotationDailyCapRefreshAndSetGift()
        {
            int day=WardrobeService.ShelfDay;
            int a=WardrobeService.ShelfStart(day,0),b=WardrobeService.ShelfStart(day,1);
            var state=new StudioSave {tickets=32,shelfDay=day-1,refreshDay=day-1};
            state.bought[a]=4;
            state.pieces[a]=19;
            var w=Create(state);
            Assert.IsFalse(w.RefreshShelf(day-1));
            Assert.IsFalse(w.Exchange(a,day-1,out _));
            Assert.IsFalse(w.Exchange(b,day,out _));
            Assert.IsTrue(w.RefreshShelf(day));
            w.Reload();
            Assert.IsFalse(w.RefreshShelf(day));
            for(int j=0;j<4;j++)Assert.IsTrue(w.Exchange(b,day,out _));
            Assert.IsFalse(w.Exchange(b,day,out _));
            int theme=a/Pool;
            for(int i=theme*Pool;i<(theme+1)*Pool;i++)if(i!=a)w.AddBlueprint(StudioCatalog.Find(i));
            Assert.IsTrue(w.Exchange(a,day,out var receipt));
            CollectionAssert.AreEqual(new[]{a,Gift(theme)},receipt.patterns);
            Assert.IsFalse(w.Exchange(a,day,out _));
            w.Reload();
            Assert.AreEqual(12,w.Tickets);
            Assert.IsTrue(w.Knows(Gift(theme)));
            Assert.IsFalse(w.CanCraft(StudioCatalog.Find(a)));
            Assert.IsFalse(w.CanCraft(StudioCatalog.Find(Gift(theme))));
            Assert.AreEqual(0,w.Pulls);
            var cycle=new HashSet<int>();
            for(int n=0;n<6;n++)cycle.Add(WardrobeService.ShelfStart(day+n,0));
            Assert.AreEqual(6,cycle.Count);
        }
    }
}
#endif
