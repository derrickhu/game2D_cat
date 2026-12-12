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
            Assert.AreEqual(24, wings, "Expected exactly 24 wings (12 models x 2 tints)");
            Assert.AreEqual(228, db.items.Count, "Expected exactly 228 total catalog items");
        }

        [Test]
        public void WardrobeStyleCatalog_MapsAll120Dresses_84Hairs_24Wings()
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
            List<ItemDef> wings = db.ItemsInSlot(ItemSlot.Wings);
            Assert.AreEqual(24, wings.Count);
            for (int i = 0; i < wings.Count; i++)
            {
                Assert.IsTrue(
                    WardrobeStyleCatalog.TryGetWingVisual(wings[i].id, out WardrobeStyleCatalog.WingVisual wv),
                    "Wing missing from WardrobeStyleCatalog: " + wings[i].id);
                Assert.IsFalse(string.IsNullOrEmpty(wv.wingModelId));
                wingModels.Add(wv.wingModelId);
            }
            Assert.AreEqual(12, wingModels.Count, "Expected 12 distinct 3D wing models");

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
            int gifts = 0;
            int dressPrints = 0;
            int hairPrints = 0;
            int wingPrints = 0;
            var obtainable = new HashSet<string>();

            for (int i = 0; i < db.items.Count; i++)
            {
                ItemDef item = db.items[i];
                if (item.unlockedFromStart)
                    obtainable.Add(item.id);
                int[] recipe = CraftCatalog.RecipeOf(item.id);
                Assert.IsNotNull(recipe, "Missing CraftCatalog recipe for " + item.id);
                Assert.AreEqual(CraftCatalog.MatCount, recipe.Length, "Invalid recipe length for " + item.id);
            }
            obtainable.Add(WardrobeService.CheckInPrizeId);

            for (int lv = 1; lv <= LevelCatalog.Count; lv++)
            {
                CraftCatalog.LevelReward reward = CraftCatalog.RewardFor(lv);
                if (reward.kind == CraftCatalog.Kind.Materials) continue;

                Assert.IsFalse(reward.bigPack, "Empty blueprint slot (bigPack fallback) at Level " + lv + " kind=" + reward.kind);
                Assert.IsFalse(string.IsNullOrEmpty(reward.itemId), "Null/empty reward.itemId at Level " + lv);

                ItemDef item = db.Find(reward.itemId);
                Assert.IsNotNull(item, "Reward item missing from GameDatabase at Level " + lv + ": " + reward.itemId);
                obtainable.Add(item.id);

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
                if (tr.items != null)
                {
                    for (int k = 0; k < tr.items.Length; k++)
                        obtainable.Add(tr.items[k]);
                }
                if (!string.IsNullOrEmpty(tr.blueprint))
                    obtainable.Add(tr.blueprint);
            }

            Assert.AreEqual(9, gifts, "Expected 9 direct gift levels (L1-L7, L9-L10)");
            Assert.AreEqual(100, dressPrints, "Expected 100 DressBlueprint slots (L8 + L15..L995)");
            Assert.AreEqual(79, hairPrints, "Expected 79 HairBlueprint slots (L20..L990)");
            Assert.AreEqual(20, wingPrints, "Expected 20 WingBlueprint slots (L50..L1000)");

            for (int i = 0; i < db.items.Count; i++)
            {
                Assert.IsTrue(
                    obtainable.Contains(db.items[i].id),
                    "Unreachable item with no unlock source in L1-L1000 / Tasks / CheckIn: " + db.items[i].id);
            }
        }

        [Test]
        public void TaskCatalog_Has30Tiers_PreservesLegacyIndices_AndValidReferences()
        {
            Assert.AreEqual(30, TaskCatalog.Count, "Expected exactly 30 milestone quest tiers");

            int[] legacyLevels = { 2, 4, 6, 8, 10, 15, 20, 35, 60, 80, 120 };
            for (int i = 0; i < legacyLevels.Length; i++)
                Assert.AreEqual(legacyLevels[i], TaskCatalog.Track[i].level, "Legacy task index shifted at " + i);

            Assert.AreEqual("hair_apricot", TaskCatalog.Track[0].items[0]);
            Assert.AreEqual("grape_school", TaskCatalog.Track[2].items[0]);
            Assert.AreEqual("black_ribbon", TaskCatalog.Track[4].items[0]);
            Assert.AreEqual("hair_wisteria", TaskCatalog.Track[5].items[0]);
            Assert.AreEqual("pink_gingham", TaskCatalog.Track[6].items[0]);
            Assert.AreEqual("hair_denim", TaskCatalog.Track[6].items[1]);
            Assert.AreEqual("wing_rose", TaskCatalog.Track[9].blueprint);
            Assert.AreEqual(1000, TaskCatalog.Track[29].level);

            int prevLevel = 0;
            for (int i = 0; i < TaskCatalog.Count; i++)
            {
                TaskCatalog.Reward r = TaskCatalog.Track[i];
                Assert.Greater(r.level, prevLevel, "TaskCatalog levels must strictly increase at index " + i);
                prevLevel = r.level;

                if (r.items != null)
                {
                    for (int k = 0; k < r.items.Length; k++)
                        Assert.IsNotNull(db.Find(r.items[k]), "Missing TaskCatalog item at index " + i + ": " + r.items[k]);
                }
                if (!string.IsNullOrEmpty(r.blueprint))
                    Assert.IsNotNull(db.Find(r.blueprint), "Missing TaskCatalog blueprint at index " + i + ": " + r.blueprint);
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
            Assert.IsTrue(wardrobe.IsUnlocked(db.Find("lolita_ink_rose")), "Claiming L150 task must unlock lolita_ink_rose");
        }

        [Test]
        public void AllDresses_HaveStudio3DIconSource_NoFlat2DFallback()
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
                    missing.Add(id);
            }
            Assert.AreEqual(0, missing.Count,
                "Dresses still falling back to flat 2D item.icon (need ArtCdn/Icons/<id>.png): " + string.Join(", ", missing));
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
