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
    public sealed class Phase1ContentAndLevelsTests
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
                PlayerPrefs.DeleteKey("dresssort.save.v2");
            PlayerPrefs.Save();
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

                if (item.icon != null)
                {
                    string iconPath = AssetDatabase.GetAssetPath(item.icon);
                    Assert.IsFalse(
                        !string.IsNullOrEmpty(iconPath) && iconPath.Contains("/ArtCdn/"),
                        "ArtCdn icon leaked into GameDatabase item.icon (would bloat data.bin): " + item.id + " -> " + iconPath);
                }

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

            for (int i = 0; i < TaskCatalog.Count; i++)
            {
                TaskCatalog.Reward tr = TaskCatalog.Track[i];
                Assert.IsTrue(tr.items == null || tr.items.Length == 0,
                    "TaskCatalog tier " + i + " (L" + tr.level + ") must not gift direct whole items");
                if (!string.IsNullOrEmpty(tr.blueprint))
                    Assert.IsTrue(obtainable.Add(tr.blueprint), "Duplicate blueprint in TaskCatalog L" + tr.level + ": " + tr.blueprint);
            }

            Assert.AreEqual(0, gifts, "Expected 0 direct gift levels (L1-L20 all blueprints)");
            Assert.AreEqual(108, dressPrints, "Expected 108 DressBlueprint slots (10 in L1-19 odd + 98 in L25-995)");
            Assert.AreEqual(80, hairPrints, "Expected 80 HairBlueprint slots (L10/L20 + 78 in L30-990)");
            Assert.AreEqual(21, wingPrints, "Expected 21 WingBlueprint slots (L18 + 20 in L50-1000)");
            Assert.AreEqual(240, obtainable.Count, "Expected all 240 items uniquely reachable with 0 duplicates");

            for (int i = 0; i < db.items.Count; i++)
            {
                Assert.IsTrue(
                    obtainable.Contains(db.items[i].id),
                    "Unreachable item with no unlock source in L1-L1000 / Tasks / CheckIn: " + db.items[i].id);
            }

            // 验证 L1 首关闭环：过第 1 关立刻开放工坊、拿到 lemon_print 图纸 + 刚好可缝制的起步材料，L2 领任务可缝制首款发型
            PlayerPrefs.DeleteKey("dresssort.save.v2");
            var fresh = new WardrobeService(db);
            Assert.IsFalse(fresh.WorkshopOpen);
            CraftCatalog.LevelReward l1 = CraftCatalog.RewardFor(1);
            Assert.AreEqual(CraftCatalog.Kind.DressBlueprint, l1.kind);
            Assert.AreEqual("lemon_print", l1.itemId);
            fresh.ReportCleared(1, 3);
            Assert.IsTrue(fresh.WorkshopOpen, "Clearing L1 must immediately open Workshop");
            Assert.IsTrue(fresh.AddBlueprint(db.Find(l1.itemId)));
            fresh.AddMaterials(CraftCatalog.MaterialsFor(1, fresh.Shortage()));
            Assert.IsTrue(fresh.CanCraft(db.Find("lemon_print")), "L1 blueprint must be immediately craftable from L1 materials");
            Assert.IsTrue(fresh.Craft(db.Find("lemon_print")));
            Assert.IsTrue(fresh.IsUnlocked(db.Find("lemon_print")));

            fresh.ReportCleared(2, 3);
            Assert.IsTrue(fresh.ClaimTask(0));
            Assert.IsTrue(fresh.HasBlueprint(db.Find("hair_apricot")));
            Assert.IsTrue(fresh.CanCraft(db.Find("hair_apricot")), "Task L2 hair_apricot blueprint must be craftable immediately");
        }

        [Test]
        public void TaskCatalog_Has30Tiers_PreservesLegacyIndices_AndValidReferences()
        {
            Assert.AreEqual(30, TaskCatalog.Count, "Expected exactly 30 milestone quest tiers");

            int[] legacyLevels = { 2, 4, 6, 8, 10, 15, 20, 35, 60, 80, 120 };
            for (int i = 0; i < legacyLevels.Length; i++)
                Assert.AreEqual(legacyLevels[i], TaskCatalog.Track[i].level, "Legacy task index shifted at " + i);

            Assert.AreEqual("hair_apricot", TaskCatalog.Track[0].blueprint);
            Assert.AreEqual("grape_school", TaskCatalog.Track[2].blueprint);
            Assert.AreEqual("black_ribbon", TaskCatalog.Track[4].blueprint);
            Assert.AreEqual("hair_wisteria", TaskCatalog.Track[5].blueprint);
            Assert.AreEqual("pink_gingham", TaskCatalog.Track[6].blueprint);
            Assert.AreEqual("wing_angel_sakura", TaskCatalog.Track[7].blueprint);
            Assert.AreEqual("wing_rose", TaskCatalog.Track[9].blueprint);
            Assert.AreEqual(1000, TaskCatalog.Track[29].level);

            int prevLevel = 0;
            var iconSlots = new List<TaskCatalog.SpriteSlot>();
            for (int i = 0; i < TaskCatalog.Count; i++)
            {
                TaskCatalog.Reward r = TaskCatalog.Track[i];
                Assert.Greater(r.level, prevLevel, "TaskCatalog levels must strictly increase at index " + i);
                prevLevel = r.level;
                Assert.IsTrue(r.items == null || r.items.Length == 0, "TaskCatalog must not gift whole items at index " + i);
                if (!string.IsNullOrEmpty(r.blueprint))
                {
                    ItemDef bp = db.Find(r.blueprint);
                    Assert.IsNotNull(bp, "Missing TaskCatalog blueprint at index " + i + ": " + r.blueprint);
                    TaskCatalog.Icons(r, db, iconSlots);
                    Assert.Greater(iconSlots.Count, 0);
                    Assert.AreEqual(bp, iconSlots[0].item, "First SpriteSlot must carry ItemDef for 3D icon binding at index " + i);
                }
            }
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

            for (int i = 0; i <= 10; i++)
            {
                Assert.IsTrue(wardrobe.TaskClaimed(i), "Legacy claimed task " + i + " must remain claimed");
                Assert.IsFalse(wardrobe.CanClaimTask(i));
            }
            Assert.IsFalse(wardrobe.TaskClaimed(11), "New L150 milestone must start unclaimed");
            Assert.AreEqual(30, wardrobe.NextTaskGap(), "At L120, next milestone L150 gap must be 30");

            wardrobe.ReportCleared(150, 3);
            Assert.IsTrue(wardrobe.CanClaimTask(11));
            Assert.IsTrue(wardrobe.ClaimTask(11));
            Assert.IsTrue(wardrobe.HasBlueprint(db.Find("lolita_ink_rose")), "Claiming L150 task must grant lolita_ink_rose blueprint");
            Assert.IsFalse(wardrobe.IsUnlocked(db.Find("lolita_ink_rose")), "L150 task must grant blueprint instead of direct whole item");
        }

        [Test]
        public void All240Items_HaveStudio3DIconSource_NoFlat2DFallback()
        {
            var missing = new List<string>();
            List<ItemDef> dresses = db.ItemsInSlot(ItemSlot.Dress);
            for (int i = 0; i < dresses.Count; i++)
            {
                string id = dresses[i].id;
                bool hasResources = Resources.Load<Sprite>("Dress3D/Board25D/dress_" + id) != null;
                bool hasCdnIcon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/ArtCdn/Icons/" + id + ".png") != null;
                bool hasCdnBoard = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/ArtCdn/Board25D/" + id + ".png") != null;
                if (!hasResources && !hasCdnIcon && !hasCdnBoard)
                    missing.Add("dress:" + id);
            }
            List<ItemDef> hairs = db.ItemsInSlot(ItemSlot.Hair);
            for (int i = 0; i < hairs.Count; i++)
            {
                string id = hairs[i].id;
                if (AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/ArtCdn/Icons/" + id + ".png") == null)
                    missing.Add("hair:" + id);
            }
            Assert.IsNotNull(Resources.Load<Sprite>("Dress3D/Board25D/head_hair_apricot_icon"), "Missing starter 3D head icon hair_apricot");
            Assert.IsNotNull(Resources.Load<Sprite>("Dress3D/Board25D/head_hair_milktea_long_icon"), "Missing starter 3D head icon hair_milktea_long");

            List<ItemDef> wings = db.ItemsInSlot(ItemSlot.Wings);
            for (int i = 0; i < wings.Count; i++)
            {
                string id = wings[i].id;
                if (AssetDatabase.LoadAssetAtPath<Sprite>("Assets/DressSort/ArtCdn/Icons/" + id + ".png") == null)
                    missing.Add("wing:" + id);
            }
            Assert.IsNotNull(Resources.Load<Sprite>("Dress3D/Board25D/wing_aqua_icon"), "Missing starter 3D wing icon wing_aqua");
            Assert.IsNotNull(Resources.Load<Sprite>("Dress3D/Board25D/wing_rose_icon"), "Missing starter 3D wing icon wing_rose");

            Assert.AreEqual(0, missing.Count,
                "Items still falling back to flat 2D item.icon (need 3D Icons): " + string.Join(", ", missing));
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
