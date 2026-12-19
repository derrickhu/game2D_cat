#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    /// <summary>
    /// Phase 1 千关内容闭环、旧档向后兼容、CIELAB+廓形挑盘与千关确定性可解回归测试。
    /// 仅编入 Assembly-CSharp-Editor，绝不进入微信 WebGL 运行时包体。
    /// </summary>
    public sealed class Phase1ContentAndLevelsTests : SaveSlotFixture
    {
        const string DatabasePath = "Assets/DressSort/Data/GameDatabase.asset";

        GameDatabase db;
        bool hadLocalSave;
        string savedRawLocal;

        [SetUp]
        public void SetUp()
        {
            db = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
            Assert.IsNotNull(db, "Missing GameDatabase.asset at " + DatabasePath);
            hadLocalSave = WardrobeService.HasLocal;
            savedRawLocal = WardrobeService.RawLocal;
        }

        [TearDown]
        public void TearDown()
        {
            if (hadLocalSave)
                WardrobeService.WriteRaw(savedRawLocal);
            else
                WardrobeService.WriteRaw("");
            PlayerPrefs.Save();
        }

        [Test]
        public void GmAllOutfitsGrantsFinishedItemsOnceWithoutChangingProgressOrEquipment()
        {
            WardrobeService.WriteRaw("{\"levelsCleared\":8,\"buttonBalance\":77,\"seriesApplied\":true}");
            var w = new WardrobeService(db);
            var first = StudioCatalog.Find(StudioCatalog.Starter);
            w.Unlock(first);
            w.Equip(first);
            w.AddMaterial(CraftMat.Cloth, 7);
            w.AddBlueprint(StudioCatalog.Find(0));
            int missing = w.TotalCount - w.UnlockedCount;
            string before = WardrobeService.RawLocal;
            Assert.AreEqual(missing, w.GrantAllOutfits());
            Assert.AreEqual(before, PlayerPrefs.GetString("dresssort.save.v2_bak"), "one save for the batch");
            w.Reload();
            Assert.AreEqual(w.TotalCount, w.UnlockedCount);
            foreach (var item in db.items) Assert.IsTrue(w.IsUnlocked(item), item.id);
            for (int i = 0; i < StudioCatalog.Count; i++)
                Assert.IsTrue(w.IsUnlocked(StudioCatalog.Find(i)), StudioCatalog.Id(i));
            Assert.AreSame(first, w.EquippedShoes);
            Assert.AreEqual(77, w.ButtonBalance);
            Assert.AreEqual(8, w.LevelsCleared);
            Assert.AreEqual(7, w.MaterialCount(CraftMat.Cloth));
            Assert.Zero(w.Pulls);
            Assert.Zero(w.Tickets);
            Assert.IsFalse(w.HasNewHair);
            Assert.IsTrue(w.HasBlueprint(StudioCatalog.Find(0)));
            Assert.IsEmpty(w.Blueprints(ItemSlot.Shoes, false));
            Assert.Zero(w.GrantAllOutfits());
            Assert.AreEqual(before, PlayerPrefs.GetString("dresssort.save.v2_bak"), "repeat must not rotate backup");
        }

        [Test]
        public void SidePonytailRecipesSpendOnlyTheDyesShownInTheWorkshop()
        {
            var variants = new[] { "hair_apricot", "hair_caramel", "hair_milktea", "hair_denim" };
            var colors = new List<Color>();
            foreach (string id in variants)
            {
                Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye(id, out var dye));
                Assert.AreEqual("hair_apricot", dye.headModelId);
                Assert.IsFalse(dye.useOriginalTex);
                foreach (var earlier in colors)
                    Assert.Greater(Vector3.Distance((Vector4)dye.dyeMain, (Vector4)earlier), .32f, id);
                colors.Add(dye.dyeMain);
            }

            foreach (string id in new[] { "hair_apricot", "hair_caramel" })
            {
                WardrobeService.WriteRaw("{}");
                var closet = new WardrobeService(db);
                closet.ReportCleared(1);
                var item = db.Find(id);
                closet.AddBlueprint(item);
                int[] expected = id == "hair_apricot"
                    ? new[] { 0, 5, 0, 1, 1, 0, 0, 0 }
                    : new[] { 0, 8, 1, 0, 1, 0, 0, 0 };
                CollectionAssert.AreEqual(expected, CraftCatalog.RecipeOf(id));
                int[] stock = { 1, 9, 2, 2, 0, 1, 1, 1 };
                closet.AddMaterials(stock);
                // 首通教学关也会自动入库。按实际库存核对失败和成功两次尝试。
                for (int i = 0; i < stock.Length; i++)
                    stock[i] = closet.MaterialCount((CraftMat)i);
                Assert.IsFalse(closet.CanCraft(item));
                Assert.IsFalse(closet.Craft(item));
                for (int i = 0; i < stock.Length; i++)
                    Assert.AreEqual(stock[i], closet.MaterialCount((CraftMat)i));
                closet.AddMaterial(CraftMat.DyeBlue, 1);
                stock[(int)CraftMat.DyeBlue]++;
                Assert.IsTrue(closet.Craft(item));
                closet.Reload();
                for (int i = 0; i < stock.Length; i++)
                    Assert.AreEqual(stock[i] - expected[i], closet.MaterialCount((CraftMat)i), id);
                Assert.IsTrue(closet.IsNewHair(item));
            }
        }

        [Test]
        public void HairBlueprintDoesNotCountAsAnOwnedStyleAndEachDyeHasItsOwnCard()
        {
            WardrobeService.WriteRaw("{}");
            var closet = new WardrobeService(db);
            var caramel = db.Find("hair_caramel");
            var waves = db.Find("hair_milktea_long");
            var coral = db.Find("hair_coral_wings");
            Assert.AreEqual("甜美侧尾 · 莓果红", WardrobeStyleCatalog.ItemName(caramel));
            Assert.AreEqual("甜美侧尾 · 薄荷青", WardrobeStyleCatalog.ItemName(db.Find("hair_apricot")));
            Assert.AreEqual("甜美侧尾 · 奶茶", WardrobeStyleCatalog.ItemName(db.defaultHair));
            Assert.AreEqual("新发色", closet.HairRewardKind(caramel));
            Assert.AreEqual("新发型", closet.HairRewardKind(waves));
            closet.AddBlueprint(waves);
            Assert.AreEqual("新发型", closet.HairRewardKind(coral));
            Assert.IsFalse(closet.HasNewHair);
            Assert.IsTrue(closet.Unlock(waves));
            Assert.AreEqual("新发型", closet.HairRewardKind(waves));
            Assert.AreEqual("新发色", closet.HairRewardKind(coral));
            closet.AddBlueprint(caramel);
            for (int i = 0; i < CraftCatalog.MatCount; i++)
                closet.AddMaterial((CraftMat)i, closet.Room(i));
            Assert.IsTrue(closet.Craft(caramel));
            Assert.IsFalse(closet.Craft(caramel));
            closet.Reload();
            var cards = closet.OwnedHairNewestFirst();
            Assert.AreEqual(caramel, cards[0]);
            Assert.AreEqual(waves, cards[1]);
            Assert.IsFalse(cards.Contains(coral));
            Assert.IsTrue(closet.IsNewHair(caramel));
            closet.Equip(caramel);
            closet.Reload();
            Assert.AreEqual(caramel, closet.EquippedHair);
            Assert.IsFalse(closet.IsNewHair(caramel));
            Assert.IsTrue(closet.IsNewHair(waves));
            closet.Equip(waves);
            Assert.IsFalse(closet.HasNewHair);
        }

        [Test]
        public void ExistingHairIsNotMarkedNewAndCatalogNamesDistinguishAllDyes()
        {
            WardrobeService.WriteRaw("{\"unlocked\":[\"hair_milktea\",\"hair_caramel\"],\"equippedHair\":\"hair_caramel\"}");
            var closet = new WardrobeService(db);
            Assert.IsFalse(closet.HasNewHair);
            Assert.AreEqual("hair_caramel", closet.EquippedHair.id);
            var hairs = db.ItemsInSlot(ItemSlot.Hair);
            closet.GrantUnlocked(hairs);
            var cards = closet.OwnedHairNewestFirst();
            Assert.AreEqual(84, cards.Count);
            var names = new HashSet<string>();
            foreach (var hair in cards)
            {
                var name = WardrobeStyleCatalog.ItemName(hair);
                StringAssert.Contains(" · ", name);
                Assert.IsTrue(names.Add(name), name);
            }
            Assert.IsFalse(closet.HasNewHair);
            Assert.AreEqual(db.defaultDress.displayName, WardrobeStyleCatalog.ItemName(db.defaultDress));
        }

        [Test]
        public void FixedLevels_NoFreeToolsNeeded_AndNoStockBasedReroll()
        {
            string path = System.IO.Path.Combine(Application.dataPath, "..", "docs", "balance", "levels.csv");
            string[] fixedRows = System.IO.File.ReadAllLines(path);
            Assert.AreEqual(LevelCatalog.Count + 1, fixedRows.Length);
            int peaks = 0, units = 0;
            int[] last = new int[CraftCatalog.MatCount];
            for (int i = 1; i <= LevelCatalog.Count; i++)
            {
                var l = LevelCatalog.Get(db, i);
                int[] grant = CraftCatalog.MaterialsFor(i);
                bool hard = LevelCatalog.IsHard(l);
                Assert.AreEqual(hard, CraftCatalog.RewardFor(i).hard);
                if (hard)
                {
                    peaks++;
                    Assert.AreEqual(LevelCatalog.Lesson.None, LevelCatalog.FirstLesson(i));
                    Assert.IsFalse(LevelCatalog.IsChallenge(i - 1));
                }
                int count = 0;
                for (int m = 0; m < grant.Length; m++)
                {
                    count += grant[m];
                    if (grant[m] > 0) last[m] = i;
                    Assert.LessOrEqual(i - last[m], 65, "Long gap for " + (CraftMat)m + " at " + i);
                }
                Assert.AreEqual(i == 1 ? 3 : hard ? 2 : 1, count);
                units += count;
                var b = new SortBoard(l.columns, l.columnHeight, l.columns, l.moveLimit);
                b.SetCovers(l.dustCovers);
                b.SetLocks(l.locks);
                b.SetTargets(l.targets);
                b.Deal(l.scrambleMoves, l.seed, l.parcels, l.alarms);
                Assert.IsTrue(b.Verified, "Unverified level " + i);
                string row = string.Join(",", i, hard ? 1 : 0, l.columns, l.columnHeight, l.moveLimit,
                    b.Recipe.Count, l.seed, l.parcels, l.alarms, string.Join("|", l.dustCovers),
                    string.Join("|", l.locks), string.Join("|", l.targets),
                    string.Join("|", l.palette.ConvertAll(item => item.id)), l.blueprint?.id,
                    string.Join(",", grant), string.Join("|", new List<int>(b.Recipe).ConvertAll(col => col + 1)));
                Assert.AreEqual(fixedRows[i], row, "Level data changed at " + i);
                grant[0] = -1;
                Assert.GreaterOrEqual(CraftCatalog.MaterialsFor(i)[0], 0);
                foreach (int c in b.Recipe)
                {
                    if (b.IsWin()) break;
                    Assert.IsTrue(b.CanPlay(c), "Invalid solution at " + i);
                    b.Play(c);
                }
                Assert.IsTrue(b.IsWin(), "Failed without tools at " + i);
                int spare = l.moveLimit - b.Steps;
                Assert.IsTrue(hard ? spare >= 5 && spare <= 7 : spare >= 16, "Budget " + i);
            }
            Assert.AreEqual(150, peaks);
            Assert.AreEqual(1152, units);
        }

        [Test]
        public void Crafting_AllRecipesFit_AndDyesMatchGreenAndLegacyVariants()
        {
            int checkedItems = 0;
            foreach (ItemDef item in db.items)
            {
                var r = CraftCatalog.RecipeOf(item.id);
                if (r == null) continue;
                checkedItems++;
                int slots = 0;
                for (int m = 0; m < r.Length; m++)
                {
                    if (r[m] > 0) slots++;
                    Assert.LessOrEqual(r[m], CraftCatalog.Capacity(m), item.id);
                }
                Assert.LessOrEqual(slots, 5, item.id);
                bool green = item.id.Contains("mint") || item.id.Contains("matcha") ||
                    item.id.Contains("jade") || item.id.Contains("pine_") ||
                    item.id.Contains("emerald") || item.id.Contains("pistachio") ||
                    item.id == "tennis_dress" || item.id == "teal_sailor" || item.id == "hair_apricot";
                if (!green) continue;
                Assert.Zero(r[(int)CraftMat.DyeRed], item.id);
                Assert.Positive(r[(int)CraftMat.DyeYellow], item.id);
                Assert.Positive(r[(int)CraftMat.DyeBlue], item.id);
            }
            Assert.AreEqual(240, checkedItems);
            Assert.Positive(CraftCatalog.RecipeOf("hair_coral")[(int)CraftMat.DyeRed]);
            Assert.Zero(CraftCatalog.RecipeOf("hair_coral")[(int)CraftMat.DyeBlue]);
            Assert.Positive(CraftCatalog.RecipeOf("hair_navy_curl")[(int)CraftMat.DyeBlue]);
        }

        [Test]
        public void ClubButton_UsesLogicalWindowPixelsAndFlipsVerticalOrigin()
        {
            var button = new Rect(190.67f, 695.08f, 381.33f, 127.83f);
            Assert.AreEqual(new RectInt(64, 570, 127, 42),
                WxBridge.ClubWindowRect(button, 1170, 2532, 390, 844));
            Assert.AreEqual(new RectInt(50, 240, 100, 120),
                WxBridge.ClubWindowRect(new Rect(100, 400, 200, 200), 720, 1000, 360, 600));
            Assert.AreEqual(new RectInt(), WxBridge.ClubWindowRect(button, 0, 0, 390, 844));
        }

        [Test]
        public void AllGrantSources_RespectCapacity_OldStockAndFirstClear()
        {
            WardrobeService.WriteRaw("{\"materials\":[999,0,0,0,0,0,0,0],\"swapsToday\":9,\"shufflesToday\":9}");
            var w = new WardrobeService(db);
            int[] first = w.ReportCleared(1);
            Assert.Zero(first[0]);
            Assert.AreEqual(1, first[(int)CraftMat.DyeYellow]);
            Assert.IsFalse(CraftCatalog.Any(w.ReportCleared(1)));
            Assert.Zero(w.Stars);
            Assert.AreEqual(999, w.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(2, CraftCatalog.MaterialsFor(1)[0]);
            w.AddMaterials(new[] { 9, 999, 999, 999, 999, 999, 999, 999 });
            Assert.IsFalse(w.CanDoubleCheckIn);
            Assert.AreEqual(1, w.CheckIn());
            Assert.IsFalse(w.DoubleCheckIn());
            Assert.IsTrue(w.TryBeginPack());
            Assert.IsFalse(w.ClaimPackStage(0, 2));
            Assert.IsTrue(w.ClaimPackStage(0, 1));
            Assert.IsFalse(w.ClaimPackStage(0, 1));
            Assert.IsTrue(w.ClaimClub());
            w.ReportCleared(2);
            Assert.IsTrue(w.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            Assert.IsFalse(w.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            Assert.IsFalse(w.HasBlueprint(db.Find("hair_apricot")));
            Assert.IsTrue(w.AddBlueprint(LevelCatalog.Get(db, 72).blueprint));
            var reload = new WardrobeService(db);
            Assert.AreEqual(999, reload.MaterialCount(CraftMat.Cloth));
            for (int m = 1; m < CraftCatalog.MatCount; m++)
                Assert.AreEqual(CraftCatalog.Capacity(m), reload.MaterialCount((CraftMat)m));
            Assert.IsTrue(reload.Craft(db.Find("hair_apricot")));
            Assert.AreEqual(5, reload.Room((int)CraftMat.Hair));
            Assert.AreEqual(1, reload.Room((int)CraftMat.DyeBlue));
            Assert.AreEqual(1, reload.Room((int)CraftMat.DyeYellow));
        }

        [Test]
        public void Video_NoFallbackOrDuplicateSettlement()
        {
            var saved = WxBridge.RewardedTestDriver;
            try
            {
                int grants = 0, failures = 0;
                void Request(string unit) => WxBridge.ShowRewarded(unit, () => grants++, _ => failures++);
                WxBridge.RewardedTestDriver = null;
                Request(WxBridge.ToolAdUnitId);
                WxBridge.RewardedTestDriver = (_, completed, reject) => { reject(true); completed(); };
                Request(WxBridge.ToolAdUnitId);
                WxBridge.RewardedTestDriver = (_, completed, reject) => { completed(); completed(); reject(false); };
                Request("");
                Request(WxBridge.ToolAdUnitId);
                Assert.AreEqual(1, grants);
                Assert.AreEqual(3, failures);

                System.Action complete = null;
                WxBridge.RewardedTestDriver = (_, completed, reject) => complete = completed;
                Request(WxBridge.ActivityAdUnitId);
                var first = complete;
                Request(WxBridge.EnergyAdUnitId);
                first();
                Request(WxBridge.EnergyAdUnitId);
                first();
                complete();
                Assert.AreEqual(3, grants);
                Assert.AreEqual(4, failures);
            }
            finally { WxBridge.RewardedTestDriver = saved; }
        }

        [Test]
        public void GameDatabase_HasFullPhase1CatalogCounts_AndZeroArtCdnIconLeaks()
        {
            Assert.IsNotNull(db.mysteryItem, "GameDatabase.mysteryItem must be assigned");
            Assert.IsNotNull(db.defaultDress, "GameDatabase.defaultDress must be assigned");
            Assert.IsNotNull(db.defaultHair, "GameDatabase.defaultHair must be assigned");

            int dresses = 0;
            int boardEligibleDresses = 0;
            int hairs = 0;
            int wings = 0;
            var seenIds = new HashSet<string>();

            for (int i = 0; i < db.items.Count; i++)
            {
                ItemDef item = db.items[i];
                Assert.IsNotNull(item, "Null ItemDef at GameDatabase.items[" + i + "]");
                Assert.IsFalse(string.IsNullOrEmpty(item.id), "Empty ItemDef.id at index " + i);
                Assert.IsFalse(string.IsNullOrEmpty(item.displayName), "Empty displayName for " + item.id);
                Assert.IsTrue(seenIds.Add(item.id), "Duplicate ItemDef.id: " + item.id);

                Assert.IsNotNull(item.ResolveIcon(), item.id);
                foreach (string dependency in AssetDatabase.GetDependencies(AssetDatabase.GetAssetPath(item), false))
                    Assert.IsFalse(dependency.EndsWith(".png") || dependency.Contains("/ArtCdn/"), dependency);

                if (item.slot == ItemSlot.Dress)
                {
                    dresses++;
                    if (item.boardEligible) boardEligibleDresses++;
                }
                else if (item.slot == ItemSlot.Hair)
                {
                    hairs++;
                }
                else if (item.slot == ItemSlot.Wings)
                {
                    wings++;
                }
            }

            Assert.AreEqual(120, dresses, "Expected exactly 120 dresses");
            Assert.GreaterOrEqual(boardEligibleDresses, 90, "Expected >= 90 boardEligible dresses");
            Assert.AreEqual(96, boardEligibleDresses, "Expected exactly 96 boardEligible dresses");
            Assert.AreEqual(84, hairs, "Expected exactly 84 hairs (12 heads x 7 beads)");
            Assert.AreEqual(36, wings, "Expected exactly 36 wings (12 models x 3 pearl colorways)");
            Assert.AreEqual(240, db.items.Count, "Expected exactly 240 total catalog items");
        }

        [Test]
        public void WardrobeStyleCatalog_MapsAll120Dresses_84Hairs_36Wings()
        {
            Assert.AreEqual(7, WardrobeStyleCatalog.HairBeads.Length, "Expected 7 hair color beads");
            Assert.AreEqual(12, WardrobeStyleCatalog.HairGroups.Length, "Expected 12 sculpted head groups");

            var seenHairs = new HashSet<string>();
            for (int g = 0; g < WardrobeStyleCatalog.HairGroups.Length; g++)
            {
                WardrobeStyleCatalog.HairStyleGroup group = WardrobeStyleCatalog.HairGroups[g];
                Assert.IsNotNull(group);
                Assert.IsFalse(string.IsNullOrEmpty(group.headModelId));
                Assert.IsFalse(string.IsNullOrEmpty(group.displayName));
                Assert.AreEqual(7, group.variantIds.Length, "Head group must have 7 color variants: " + group.headModelId);

                for (int b = 0; b < group.variantIds.Length; b++)
                {
                    string hid = group.variantIds[b];
                    Assert.IsTrue(seenHairs.Add(hid), "Duplicate hair variant ID: " + hid);
                    ItemDef item = db.Find(hid);
                    Assert.IsNotNull(item, "Hair variant missing from GameDatabase: " + hid);
                    Assert.AreEqual(ItemSlot.Hair, item.slot, "Expected Hair slot for " + hid);

                    WardrobeStyleCatalog.HairStyleGroup roundTrip = WardrobeStyleCatalog.FindHairGroupByItemId(hid, out int beadIdx);
                    Assert.AreEqual(group.headModelId, roundTrip.headModelId);
                    Assert.AreEqual(b, beadIdx);
                    Assert.AreEqual(hid, WardrobeStyleCatalog.FindHairItemId(group.headModelId, b));
                    Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye(hid, out WardrobeStyleCatalog.HairDyeVisual dye));
                    Assert.AreEqual(group.headModelId, dye.headModelId);
                }
            }
            Assert.AreEqual(84, seenHairs.Count);

            var wingModels = new HashSet<string>();
            var wingModelCounts = new Dictionary<string, int>();
            List<ItemDef> wings = db.ItemsInSlot(ItemSlot.Wings);
            Assert.AreEqual(36, wings.Count);
            for (int i = 0; i < wings.Count; i++)
            {
                Assert.IsTrue(
                    WardrobeStyleCatalog.TryGetWingVisual(wings[i].id, out WardrobeStyleCatalog.WingVisual wv),
                    "Wing missing from WardrobeStyleCatalog: " + wings[i].id);
                Assert.IsFalse(string.IsNullOrEmpty(wv.wingModelId));
                wingModels.Add(wv.wingModelId);
                wingModelCounts[wv.wingModelId] = wingModelCounts.TryGetValue(wv.wingModelId, out int c) ? c + 1 : 1;
            }
            Assert.AreEqual(12, wingModels.Count, "Expected 12 distinct 3D wing models");
            foreach (var kv in wingModelCounts)
                Assert.AreEqual(3, kv.Value, "Expected exactly 3 pearl colorways for wing model: " + kv.Key);

            var dressSilhouettes = new HashSet<string>();
            List<ItemDef> dresses = db.ItemsInSlot(ItemSlot.Dress);
            Assert.AreEqual(120, dresses.Count);
            for (int i = 0; i < dresses.Count; i++)
            {
                string sil = WardrobeStyleCatalog.SilhouetteKeyOf(dresses[i]);
                Assert.IsFalse(string.IsNullOrEmpty(sil), "Empty silhouette key for " + dresses[i].id);
                dressSilhouettes.Add(sil);
            }
            Assert.GreaterOrEqual(dressSilhouettes.Count, 10, "Expected rich 3D dress silhouette families across 120 dresses");
        }

        [Test]
        public void Progression1000Levels_HasZeroEmptyUnlockSlots_AndFullCraftRecipes()
        {
            Assert.AreEqual(0, CraftCatalog.GiftLevels, "All levels must award blueprints + materials (0 direct gifts)");
            Assert.AreEqual(1, CraftCatalog.WorkshopLevel, "Workshop must unlock immediately after clearing Level 1");

            int gifts = 0;
            int dressPrints = 0;
            int hairPrints = 0;
            int wingPrints = 0;
            var obtainable = new HashSet<string>();

            for (int i = 0; i < db.items.Count; i++)
            {
                ItemDef item = db.items[i];
                if (item.unlockedFromStart)
                    Assert.IsTrue(obtainable.Add(item.id), "Duplicate starter item: " + item.id);
                int[] recipe = CraftCatalog.RecipeOf(item.id);
                Assert.IsNotNull(recipe, "Missing CraftCatalog recipe for " + item.id);
                Assert.AreEqual(CraftCatalog.MatCount, recipe.Length, "Invalid recipe length for " + item.id);
            }
            Assert.IsTrue(obtainable.Add(WardrobeService.CheckInPrizeId), "CheckIn Day 7 prize duplicated with starter: " + WardrobeService.CheckInPrizeId);

            for (int lv = 1; lv <= LevelCatalog.Count; lv++)
            {
                CraftCatalog.LevelReward reward = CraftCatalog.RewardFor(lv);
                if (reward.kind == CraftCatalog.Kind.Materials) continue;

                Assert.IsFalse(reward.bigPack, "Empty blueprint slot (bigPack fallback) at Level " + lv + " kind=" + reward.kind);
                Assert.IsFalse(string.IsNullOrEmpty(reward.itemId), "Null/empty reward.itemId at Level " + lv);

                ItemDef item = db.Find(reward.itemId);
                Assert.IsNotNull(item, "Reward item missing from GameDatabase at Level " + lv + ": " + reward.itemId);
                Assert.IsTrue(obtainable.Add(item.id), "Duplicate reward source across Main/CheckIn/Starter at L" + lv + ": " + item.id);

                if (reward.kind == CraftCatalog.Kind.Gift) gifts++;
                else if (reward.kind == CraftCatalog.Kind.DressBlueprint)
                {
                    Assert.AreEqual(ItemSlot.Dress, item.slot, "DressBlueprint must reference Dress at L" + lv);
                    dressPrints++;
                }
                else if (reward.kind == CraftCatalog.Kind.HairBlueprint)
                {
                    Assert.AreEqual(ItemSlot.Hair, item.slot, "HairBlueprint must reference Hair at L" + lv);
                    hairPrints++;
                }
                else if (reward.kind == CraftCatalog.Kind.WingBlueprint)
                {
                    Assert.AreEqual(ItemSlot.Wings, item.slot, "WingBlueprint must reference Wings at L" + lv);
                    wingPrints++;
                }
            }

            int variants = 0;
            foreach (var item in db.items)
            {
                string next = CraftCatalog.NextStyle(item.id);
                if (next == null) continue;
                Assert.IsTrue(obtainable.Contains(item.id), item.id);
                Assert.IsNull(CraftCatalog.BaseStyle(item.id), item.id);
                Assert.AreEqual(item.id, CraftCatalog.BaseStyle(next));
                Assert.AreEqual(item.slot, db.Find(next).slot);
                Assert.IsTrue(obtainable.Add(next), "Duplicate source " + next);
                variants++;
            }
            Assert.Zero(gifts);
            Assert.AreEqual(92, dressPrints);
            Assert.AreEqual(61, hairPrints);
            Assert.AreEqual(36, wingPrints);
            Assert.AreEqual(48, variants);
            Assert.AreEqual(240, obtainable.Count, "Expected all 240 items uniquely reachable with 0 duplicates");

            for (int i = 0; i < db.items.Count; i++)
            {
                Assert.IsTrue(
                    obtainable.Contains(db.items[i].id),
                    "Unreachable item with no unlock source in L1-L1000 / Workshop / CheckIn: " + db.items[i].id);
            }

            // 验证 L1 首关闭环：过第 1 关立刻开放工坊、拿到 lemon_print 图纸 + 刚好可缝制的起步材料
            WardrobeService.WriteRaw("");
            var fresh = new WardrobeService(db);
            Assert.IsFalse(fresh.WorkshopOpen);
            CraftCatalog.LevelReward l1 = CraftCatalog.RewardFor(1);
            Assert.AreEqual(CraftCatalog.Kind.DressBlueprint, l1.kind);
            Assert.AreEqual("lemon_print", l1.itemId);
            CollectionAssert.AreEqual(CraftCatalog.MaterialsFor(1), fresh.ReportCleared(1));
            Assert.IsTrue(fresh.WorkshopOpen, "Clearing L1 must immediately open Workshop");
            Assert.IsTrue(fresh.AddBlueprint(db.Find(l1.itemId)));
            Assert.IsTrue(fresh.CanCraft(db.Find("lemon_print")), "L1 blueprint must be immediately craftable from L1 materials");
            Assert.IsTrue(fresh.Craft(db.Find("lemon_print")));
            Assert.IsTrue(fresh.IsUnlocked(db.Find("lemon_print")));

            fresh.ReportCleared(2);
            Assert.AreEqual(1, fresh.DailyCount, "Repeated clears count once");
            Assert.IsFalse(fresh.AnyTaskReady);
            Assert.IsFalse(fresh.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            fresh.ReportOutfitSaved();
            Assert.IsTrue(fresh.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            Assert.IsFalse(fresh.HasBlueprint(db.Find("hair_apricot")));
            Assert.IsFalse(fresh.IsUnlocked(db.Find("hair_apricot")));
        }

        [Test]
        public void Workshop_OnlyPendingPatternsRemainButCollectionAndOutfitSurvive()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            foreach (string id in new[] { "strawberry", "hair_caramel", "wing_aqua" })
            {
                var item = db.Find(id);
                Assert.IsTrue(w.AddBlueprint(item));
                CollectionAssert.Contains(w.Blueprints(item.slot, includeCompleted: false), item);
                w.AddMaterials(CraftCatalog.RecipeOf(id));
                Assert.IsTrue(w.Craft(item, out var next));
                w.Equip(item);
                w.Reload();
                var pending = w.Blueprints(item.slot, includeCompleted: false);
                CollectionAssert.DoesNotContain(pending, item);
                if (next != null) CollectionAssert.Contains(pending, next);
                CollectionAssert.Contains(w.Blueprints(item.slot), item);
                Assert.AreEqual(item, w.Equipped(item.slot));
                Assert.IsFalse(w.AddBlueprint(item));
                Assert.IsFalse(w.Craft(item));
            }
        }

        [Test]
        public void Series_FirstCraftGrantsOnePattern_AndLegacyInventorySurvives()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            var first = db.Find("strawberry");
            var second = db.Find("cherry_red");
            StringAssert.Contains("10", w.DescribeSource(second, out var jump));
            Assert.AreEqual(WardrobeService.SourceJump.PlayLevel, jump);
            w.ReportCleared(10);
            w.AddBlueprint(first);
            w.DescribeSource(second, out jump);
            Assert.AreEqual(WardrobeService.SourceJump.Workshop, jump);
            Assert.IsFalse(w.Craft(first, out var missing));
            Assert.IsNull(missing);
            Assert.IsFalse(w.HasBlueprint(second));
            var cost = CraftCatalog.RecipeOf(first.id);
            w.AddMaterials(cost);
            Assert.AreEqual(first, w.NewlyCraftable(cost));
            Assert.IsNull(w.NewlyCraftable(new int[CraftCatalog.MatCount]));
            Assert.IsTrue(w.Craft(first, out var granted));
            Assert.AreEqual(second, granted);
            Assert.IsFalse(w.Craft(first, out _));
            w.Reload();
            Assert.IsTrue(w.HasBlueprint(second));
            Assert.IsFalse(w.IsUnlocked(second));
            Assert.AreEqual(1, w.Blueprints(ItemSlot.Dress).FindAll(a => a == second).Count);

            WardrobeService.WriteRaw("{\"tasksReady\":true,\"levelsCleared\":106,\"stars\":311," +
                "\"materials\":[7,3,1,2,0,0,0,1],\"blueprints\":[\"apple_denim\",\"strawberry\"]," +
                "\"unlocked\":[\"strawberry\"],\"equippedDress\":\"strawberry\"}");
            w.Reload();
            w.Reload();
            Assert.AreEqual(311, w.Stars);
            Assert.AreEqual(7, w.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(first, w.EquippedDress);
            Assert.IsTrue(w.HasBlueprint(db.Find("apple_denim")));
            Assert.IsTrue(w.HasBlueprint(db.Find("hair_ink")), "Moved from 110 to 106");
            Assert.IsFalse(w.HasBlueprint(db.Find("coral_pearl")), "Future node");
            Assert.AreEqual(1, w.Blueprints(ItemSlot.Dress).FindAll(a => a == second).Count);
            Assert.IsFalse(CraftCatalog.Any(w.ReportCleared(106)));
        }

        [Test]
        public void Series_SimulationMatchesLiveTables_AndAllPairsCraft()
        {
            Assert.AreEqual(16, CraftCatalog.NextMaterialLevel(10, CraftMat.DyeBlack, out int amount));
            Assert.AreEqual(1, amount);
            Assert.Zero(CraftCatalog.NextMaterialLevel(1000, CraftMat.Cloth, out amount));
            Assert.Zero(amount);
            CollectionAssert.AreEqual(new[] { 26, 27, 11, 11, 11, 11, 15, 15 },
                System.Array.ConvertAll(new[] { 0, 1, 2, 3, 4, 5, 6, 7 }, CraftCatalog.Capacity));
            string root = System.IO.Path.Combine(Application.dataPath, "..", "docs", "balance");
            var recipes = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "recipes.csv"));
            Assert.AreEqual(241, recipes.Length);
            for (int i = 1; i < recipes.Length; i++)
            {
                var cols = recipes[i].Split(',');
                Assert.AreEqual(string.Join(",", cols, 4, 8), string.Join(",", CraftCatalog.RecipeOf(cols[0])), cols[0]);
            }
            var series = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "series.csv"));
            int last = 0, index = 1;
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            w.ReportCleared(1);
            for (int lv = 1; lv <= LevelCatalog.Count; lv++)
            {
                var print = CraftCatalog.RewardFor(lv);
                if (print.itemId == null) continue;
                if (last > 0) Assert.That(lv - last, Is.InRange(4, 7));
                last = lv;
                var next = CraftCatalog.NextStyle(print.itemId);
                if (next == null) continue;
                Assert.AreEqual(print.itemId + "," + next, series[index++]);
                Assert.IsTrue(w.AddBlueprint(db.Find(print.itemId)));
                w.AddMaterials(CraftCatalog.RecipeOf(print.itemId));
                Assert.IsTrue(w.Craft(db.Find(print.itemId), out var linked));
                Assert.AreEqual(next, linked.id);
                w.AddMaterials(CraftCatalog.RecipeOf(next));
                Assert.IsTrue(w.Craft(linked, out var end));
                Assert.IsNull(end);
            }
            Assert.AreEqual(1000, last);
            Assert.AreEqual(series.Length, index);
        }

        static void AdvanceDay(WardrobeService w)
        {
            // 使用昨天的存档，不改变运行测试的设备时间。
            string json = System.Text.RegularExpressions.Regex.Replace(WardrobeService.RawLocal,
                @"""(dailyTaskDay|packDay|checkDay)"":\d+", @"""$1"":1");
            WardrobeService.WriteRaw(json);
            w.Reload();
        }

        [Test]
        public void DailyTasks_TwoDistinctGoals_NoDuplicateOrStaleClaims()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            int day = WardrobeService.TaskDay;
            Assert.IsTrue(w.TryBeginPack());
            var b = PackBoard.RestoreDaily(5, System.DayOfWeek.Monday, 1, w.PackCheckpoint);
            b.Tap(0);
            w.SavePackCheckpoint(w.PackTicket, b);
            Assert.Zero(w.DailyCount);
            Assert.Greater(b.Refill().Count, 0);
            w.SavePackCheckpoint(w.PackTicket - 1, b);
            Assert.Zero(w.DailyCount);
            w.SavePackCheckpoint(w.PackTicket, b);
            Assert.AreEqual(1, w.DailyCount);
            w.ReportOutfitSaved();
            w.ReportOutfitSaved();
            Assert.AreEqual(2, w.DailyCount);
            Assert.IsTrue(w.AnyTaskReady);
            Assert.IsFalse(w.TryClaimDaily(-1, day, out _));
            Assert.IsFalse(w.TryClaimDaily(2, day, out _));
            Assert.IsFalse(w.TryClaimDaily(1, day, out _));
            Assert.IsFalse(w.TryClaimDaily(0, day - 1, out _));
            Assert.IsTrue(w.TryClaimDaily(0, day, out var first));
            Assert.AreEqual(3, first);
            w.Reload();
            Assert.IsFalse(w.TryClaimDaily(0, day, out _));
            Assert.IsFalse(w.AnyTaskReady);
            Assert.AreEqual(3, w.ButtonBalance);
            w.ReportCleared(1);
            w.ReportToolUsed();
            w.ReportToolUsed();
            Assert.AreEqual(4, w.DailyCount);
            int energy = w.Energy;
            int balance = w.ButtonBalance;
            Assert.IsTrue(w.TryClaimDaily(1, day, out var bonus));
            Assert.AreEqual(5, bonus);
            w.Reload();
            Assert.IsFalse(w.AnyTaskReady);
            Assert.IsFalse(w.TryClaimDaily(1, day, out _));
            Assert.AreEqual(energy, w.Energy);
            Assert.AreEqual(balance + 5, w.ButtonBalance);
            AdvanceDay(w);
            Assert.Zero(w.DailyCount);
            Assert.IsFalse(w.DailyClaimed(0));
            Assert.IsFalse(w.DailyClaimed(1));
            Assert.AreEqual(balance + 5, w.ButtonBalance);
            w.ReportCleared(1);
            Assert.Zero(w.DailyCount, "Replay cannot grant a fresh clear");
        }

        [Test]
        public void DailyTasks_AllFormerPatternsComeFromFixedMainLevels()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            string root = System.IO.Path.Combine(Application.dataPath, "..", "docs", "balance");
            var rows = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "task-patterns-to-levels.csv"));
            Assert.AreEqual(29, rows.Length);
            var ids = new HashSet<string>();
            for (int i = 1; i < rows.Length; i++)
            {
                var fields = rows[i].Split(',');
                int lv = int.Parse(fields[0]);
                var item = LevelCatalog.Get(db, lv).blueprint;
                Assert.IsNotNull(item, rows[i]);
                Assert.AreEqual(fields[1], item.id);
                Assert.IsTrue(ids.Add(item.id));
                Assert.IsFalse(w.IsUnlocked(item));
                Assert.IsFalse(w.HasBlueprint(item));
                StringAssert.Contains("第 " + lv + " 关", w.DescribeSource(item, out var jump));
                Assert.AreEqual(WardrobeService.SourceJump.PlayLevel, jump);
                Assert.IsTrue(CraftCatalog.Any(CraftCatalog.RecipeOf(item.id)));
                Assert.IsTrue(w.AddBlueprint(item));
                w.DescribeSource(item, out jump);
                Assert.AreEqual(WardrobeService.SourceJump.Workshop, jump);
            }
        }

        [Test]
        public void DailyTasks_OnlyButtonsEveryDay_AndFullBalanceKeepsClaim()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            int energy = w.Energy;
            for (int day = 1; day <= 30; day++)
            {
                w.ReportOutfitSaved();
                w.ReportToolUsed();
                Assert.IsTrue(w.TryClaimDaily(0, WardrobeService.TaskDay, out int added));
                Assert.AreEqual(3, added);
                AdvanceDay(w);
                Assert.AreEqual(day * 3, w.ButtonBalance);
                Assert.AreEqual(energy, w.Energy);
            }
            foreach (ItemDef item in db.items) Assert.IsFalse(w.HasBlueprint(item), item.id);
            for (int m = 0; m < CraftCatalog.MatCount; m++) Assert.Zero(w.MaterialCount((CraftMat)m));
            w.ReportOutfitSaved();
            w.ReportToolUsed();
            w.AddButtons(int.MaxValue);
            Assert.IsFalse(w.TryClaimDaily(0, WardrobeService.TaskDay, out int blocked));
            Assert.Zero(blocked);
            Assert.IsFalse(w.DailyClaimed(0));
            Assert.IsTrue(w.TrySpendButtons(3));
            Assert.IsTrue(w.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            Assert.AreEqual(int.MaxValue, w.ButtonBalance);
        }

        [Test]
        public void DailyTasks_Endgame_KeepsLastClearAndProvidesReachableGoals()
        {
            WardrobeService.WriteRaw("");
            var w = new WardrobeService(db);
            w.ReportCleared(LevelCatalog.Count);
            Assert.AreEqual(TaskCatalog.Goal.Clear, w.DailyGoal(0));
            Assert.AreEqual(1, w.DailyCount);
            AdvanceDay(w);
            Assert.AreEqual(TaskCatalog.Goal.CheckIn, w.DailyGoal(0));
            Assert.AreEqual(TaskCatalog.Goal.Dispatch, w.DailyGoal(3));
            w.CheckIn();
            w.ReportOutfitSaved();
            Assert.AreEqual(2, w.DailyCount);
            Assert.IsTrue(w.TryBeginPack());
            Assert.IsTrue(w.ClaimPackStage(0, 1));
            Assert.AreEqual(4, w.DailyCount);
            Assert.IsTrue(w.EndPack(w.PackTicket));
            Assert.IsTrue(w.TryBeginPack());
            w.Reload();
            Assert.AreEqual(4, w.DailyCount);
            int balance = w.ButtonBalance;
            Assert.IsTrue(w.TryClaimDaily(1, WardrobeService.TaskDay, out _));
            Assert.IsTrue(w.AnyTaskReady);
            Assert.IsTrue(w.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            Assert.AreEqual(balance + 8, w.ButtonBalance);
            Assert.IsFalse(w.AnyTaskReady);
        }

        [Test]
        public void ChapterCatalog_Covers10Chapters_AndDayDuskShiftsEvery50Levels()
        {
            Assert.AreEqual(10, ChapterCatalog.ChapterCount);
            Assert.AreEqual(10, ChapterCatalog.Chapters.Length);
            Assert.AreEqual(1, ChapterCatalog.ChapterIndexForLevel(1));
            Assert.AreEqual(1, ChapterCatalog.ChapterIndexForLevel(100));
            Assert.AreEqual(2, ChapterCatalog.ChapterIndexForLevel(101));
            Assert.AreEqual(10, ChapterCatalog.ChapterIndexForLevel(1000));

            Assert.IsFalse(ChapterCatalog.IsDuskPhase(1));
            Assert.IsFalse(ChapterCatalog.IsDuskPhase(50));
            Assert.IsTrue(ChapterCatalog.IsDuskPhase(51));
            Assert.IsTrue(ChapterCatalog.IsDuskPhase(100));
            Assert.IsFalse(ChapterCatalog.IsDuskPhase(101));
            Assert.IsTrue(ChapterCatalog.IsDuskPhase(951));
            Assert.AreEqual(Color.white, db.BoardTintFor(1), "Ch.1 Day L1 tint must stay pure white");

            for (int c = 0; c < ChapterCatalog.Chapters.Length; c++)
            {
                ChapterCatalog.ChapterDef ch = ChapterCatalog.Chapters[c];
                Assert.AreEqual(c + 1, ch.chapter);
                Assert.IsFalse(string.IsNullOrEmpty(ch.name));
                Assert.IsFalse(string.IsNullOrEmpty(ch.landmarkPropId));
                Assert.IsNotNull(ch.signatureSilhouettes);
                Assert.Greater(ch.signatureSilhouettes.Length, 0);
            }
        }

        [Test]
        public void WardrobeService_MigratesLegacyV2Save_WithoutBreakingProgressOrTasks()
        {
            const string legacyJson =
                "{" +
                "\"unlocked\":[\"rose_puff\",\"lemon_overall\",\"aqua_sailor\",\"hair_milktea\",\"wing_aqua\"]," +
                "\"equippedDress\":\"rose_puff\"," +
                "\"equippedHair\":\"hair_milktea\"," +
                "\"equippedWings\":\"wing_aqua\"," +
                "\"levelsCleared\":120," +
                "\"stars\":340," +
                "\"energy\":5," +
                "\"energyUtc\":638700000000000000," +
                "\"blueprints\":[\"honey_bow\",\"wing_rose\"]," +
                "\"materials\":[10,5,2,2,2,1,3,2]," +
                "\"taskClaimed\":[0,1,2,3,4,5,6,7,8,9,10]," +
                "\"tasksReady\":true," +
                "\"starterGranted\":true," +
                "\"tutorialEntered\":true," +
                "\"equippedBg\":4," +
                "\"bgSet\":true" +
                "}";

            WardrobeService.WriteRaw(legacyJson);
            var wardrobe = new WardrobeService(db);

            Assert.AreEqual(120, wardrobe.LevelsCleared);
            Assert.AreEqual(340, wardrobe.Stars);
            Assert.AreEqual("teal_sailor", wardrobe.EquippedDress.id, "Legacy rose_puff must canonicalize to teal_sailor");
            Assert.AreEqual("hair_milktea", wardrobe.EquippedHair.id);
            Assert.AreEqual("wing_aqua", wardrobe.EquippedWings.id);
            Assert.IsTrue(wardrobe.IsUnlocked(db.Find("black_ribbon")), "Legacy lemon_overall must map to black_ribbon");
            Assert.IsTrue(wardrobe.IsUnlocked(db.Find("pink_gingham")), "Legacy aqua_sailor must map to pink_gingham");

            Assert.IsTrue(wardrobe.HasBlueprint(db.Find("wing_rose")));
            Assert.Zero(wardrobe.DailyCount);
            Assert.IsFalse(wardrobe.AnyTaskReady);
            Assert.IsFalse(wardrobe.TryClaimDaily(0, WardrobeService.TaskDay, out _));
            wardrobe.ReportCleared(150);
            Assert.AreEqual(340, wardrobe.Stars, "A clear must not change legacy stars");
            Assert.IsFalse(wardrobe.AnyTaskReady);
        }

        [Test]
        public void All240Items_UseOnlyCurrentAtlases()
        {
            Assert.AreEqual(240, db.items.Count);
            var dresses = Resources.Load<Texture2D>("BoardDresses");
            var styles = Resources.Load<Texture2D>("WardrobeIcons");
            foreach (var item in db.items)
            {
                Sprite icon = item.ResolveIcon();
                Assert.IsNotNull(icon, item.id);
                Assert.AreSame(item.boardEligible ? dresses : styles, icon.texture, item.id);
            }
            foreach (var key in CdnManifest.Files.Keys)
                StringAssert.StartsWith("Audio/", key);
        }

        [Test]
        public void Wave2DressMeshes_Carry3ZoneSemanticVertexColors()
        {
            string[] silhouettes =
            {
                "dress_lolita_bell", "dress_pinafore_jumper", "dress_tennis_pleat",
                "dress_princess_gown", "dress_winter_cape", "dress_cheongsam_silk",
            };
            for (int s = 0; s < silhouettes.Length; s++)
            {
                string path = "Assets/DressSort/ArtCdn/Dresses/" + silhouettes[s] + "/" + silhouettes[s] + ".fbx";
                Object[] subs = AssetDatabase.LoadAllAssetsAtPath(path);
                Assert.IsNotNull(subs, "Missing Wave-2 dress FBX: " + path);

                int fabric = 0, trim = 0, total = 0;
                for (int k = 0; k < subs.Length; k++)
                {
                    var mesh = subs[k] as Mesh;
                    if (mesh == null || !mesh.isReadable) continue;
                    Color32[] cols = mesh.colors32;
                    Assert.AreEqual(mesh.vertexCount, cols.Length, "Missing vertex colors on " + path);
                    for (int v = 0; v < cols.Length; v++)
                    {
                        Color32 c = cols[v];
                        if (c.r > c.g && c.r > c.b) fabric++;
                        else if (c.g > c.r && c.g > c.b) trim++;
                        total++;
                    }
                }
                Assert.Greater(total, 0, "No readable mesh in " + path);
                Assert.Greater(fabric, total / 5, "Too few R(fabric) zone vertices in " + silhouettes[s]);
                Assert.Greater(trim, 0, "No G(trim) zone vertices in " + silhouettes[s]);
            }
        }

        [System.Serializable]
        class Wave2ManifestItem
        {
            public string itemId;
            public string silhouette;
        }

        [System.Serializable]
        class Wave2ManifestDoc
        {
            public Wave2ManifestItem[] board25dWave2Dresses;
        }

        [Test]
        public void Wave2Manifest_MatchesRuntimeDollSilhouette_ZeroDrift()
        {
            string json = System.IO.File.ReadAllText("Assets/DressSort/Data/wave2_catalog_manifest.json");
            Wave2ManifestDoc doc = JsonUtility.FromJson<Wave2ManifestDoc>(json);
            Assert.IsNotNull(doc);
            Assert.IsNotNull(doc.board25dWave2Dresses);
            Assert.AreEqual(74, doc.board25dWave2Dresses.Length);

            var drift = new List<string>();
            for (int i = 0; i < doc.board25dWave2Dresses.Length; i++)
            {
                Wave2ManifestItem e = doc.board25dWave2Dresses[i];
                ItemDef item = db.Find(e.itemId);
                Assert.IsNotNull(item, "Missing ItemDef for manifest entry: " + e.itemId);
                string runtimeKey = WardrobeStyleCatalog.SilhouetteKeyOf(item);
                string expectedKey = e.silhouette.StartsWith("tpl_") ? e.silhouette.Substring(4) : e.silhouette;
                if (runtimeKey != expectedKey)
                    drift.Add(e.itemId + " (runtime=" + runtimeKey + " vs manifest=" + e.silhouette + ")");
            }
            Assert.AreEqual(0, drift.Count, "Manifest vs 3D doll silhouette drift: " + string.Join(", ", drift));
        }

        [Test]
        public void LevelCatalog_CielabSilhouettePalettes_AndDeterministicSolvabilityUpTo1000()
        {
            int[] sampleLevels = { 1, 6, 7, 11, 14, 19, 23, 30, 50, 100, 150, 250, 400, 500, 650, 800, 950, 1000 };
            for (int i = 0; i < sampleLevels.Length; i++)
            {
                int lvIdx = sampleLevels[i];
                LevelDef lv = LevelCatalog.Get(db, lvIdx);
                Assert.IsNotNull(lv, "LevelCatalog.Get returned null for L" + lvIdx);
                Assert.IsTrue(lv.IsValid, "LevelDef invalid for L" + lvIdx);
                Assert.AreEqual(lv.columns, lv.palette.Count, "Palette size mismatch at L" + lvIdx);

                var ids = new HashSet<string>();
                var silhouettes = new HashSet<string>();
                for (int c = 0; c < lv.palette.Count; c++)
                {
                    ItemDef dress = lv.palette[c];
                    Assert.IsNotNull(dress, "Null palette dress at L" + lvIdx + " col " + c);
                    Assert.IsTrue(dress.boardEligible, "Non-boardEligible dress picked at L" + lvIdx + ": " + dress.id);
                    Assert.IsTrue(ids.Add(dress.id), "Duplicate dress in palette at L" + lvIdx + ": " + dress.id);
                    silhouettes.Add(WardrobeStyleCatalog.SilhouetteKeyOf(dress));
                }

                if (lvIdx >= 11 && lv.columns >= 5)
                {
                    Assert.GreaterOrEqual(
                        silhouettes.Count, 3,
                        "Expected >= 3 distinct 3D silhouettes in CIELAB+silhouette palette at L" + lvIdx);
                }

                var board = new SortBoard(lv.columns, lv.columnHeight, lv.columns, lv.moveLimit);
                board.SetCovers(lv.dustCovers);
                board.SetLocks(lv.locks);
                board.SetTargets(lv.targets);
                board.Deal(lv.scrambleMoves, lv.seed, lv.parcels, lv.alarms);

                Assert.IsTrue(board.Verified, "SortBoard.Deal failed solvability verification at L" + lvIdx);
                Assert.Greater(board.Recipe.Count, 0, "Empty recipe at L" + lvIdx);
                for (int c = 0; c < board.ColumnCount; c++)
                    Assert.IsFalse(board.IsColumnSolved(c), "Pre-solved column " + c + " at start of L" + lvIdx);

                for (int s = 0; s < board.Recipe.Count; s++)
                {
                    if (board.IsWin()) break;
                    int col = board.Recipe[s];
                    Assert.IsTrue(board.CanPlay(col), "Recipe move invalid at L" + lvIdx + " step " + s + " col " + col);
                    board.Play(col);
                    Assert.IsFalse(board.AlarmRang, "Alarm rang during recipe replay at L" + lvIdx + " step " + s);
                }
                Assert.IsTrue(board.IsWin(), "Replay did not win L" + lvIdx);
                Assert.LessOrEqual(board.Steps, lv.moveLimit, "Replay exceeded moveLimit at L" + lvIdx);
            }
        }
    }
}
#endif
