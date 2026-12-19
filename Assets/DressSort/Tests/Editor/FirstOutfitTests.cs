#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class FirstOutfitTests : SaveSlotFixture
    {
        GameDatabase db;
        WardrobeService wardrobe;
        bool restore;
        string saved;

        [SetUp]
        public void SetUp()
        {
            restore = WardrobeService.HasLocal;
            saved = WardrobeService.RawLocal;
            WardrobeService.WriteRaw("{}");
            db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            wardrobe = new WardrobeService(db);
        }

        [TearDown]
        public void TearDown()
        {
            if (restore) WardrobeService.WriteRaw(saved);
            else WardrobeService.WriteRaw("");
            PlayerPrefs.Save();
        }

        [Test]
        public void LessonMatchesTheStartingHandAndReachesTheFirstPattern()
        {
            var first = LevelCatalog.Get(db, 1);
            var board = new SortBoard(first.columns, first.columnHeight, first.columns, first.moveLimit);
            board.SetCovers(first.dustCovers);
            board.SetLocks(first.locks);
            board.SetTargets(first.targets);
            board.Deal(first.scrambleMoves, first.seed, first.parcels, first.alarms);
            // 提示依次说明挂入红、黄、绿、红裙，颜色与第一关实际配色必须同时改。
            var items = new[] { "cherry_red", "honey_bow", "teal_sailor", "cherry_red" };
            Assert.AreEqual(items.Length, board.Recipe.Count);
            for (int i = 0; i < items.Length; i++)
            {
                Assert.AreEqual(items[i], first.palette[board.Held].id);
                int column = board.Recipe[i];
                Assert.IsTrue(board.CanPlay(column));
                board.Play(column);
            }
            Assert.IsTrue(board.IsWin());
            Assert.AreEqual(first.blueprint, wardrobe.FirstDress);
            Assert.AreEqual("lemon_print", first.blueprint.id);
            var atlas = Resources.Load<UnityEngine.U2D.SpriteAtlas>(Ui3DKits.AtlasResourcePath);
            Assert.IsNotNull(atlas);
            var pointer = atlas.GetSprite("first_hand");
            Assert.IsNotNull(pointer);
            Object.DestroyImmediate(pointer);
        }

        [Test]
        public void FirstOutfitResumesFromRealRewardsAndOnlySpendsOnce()
        {
            var first = LevelCatalog.Get(db, 1);
            Assert.IsFalse(wardrobe.HasEnteredTutorial);
            wardrobe.MarkTutorialEntered();
            Assert.IsTrue(wardrobe.TryEnterLevel(first));
            void Resume(FirstOutfitStep expected)
            {
                wardrobe.Reload();
                Assert.AreEqual(expected, wardrobe.FirstOutfit);
                Assert.AreEqual(WardrobeService.StarterEnergy - 1, wardrobe.Energy);
            }

            Resume(FirstOutfitStep.Sort);
            wardrobe.AddBlueprint(first.blueprint);
            wardrobe.ReportCleared(1);
            Resume(FirstOutfitStep.Make);
            Assert.AreEqual(2, wardrobe.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(1, wardrobe.MaterialCount(CraftMat.DyeYellow));
            Assert.IsTrue(wardrobe.Craft(first.blueprint));
            Resume(FirstOutfitStep.Wear);
            Assert.IsFalse(wardrobe.Craft(first.blueprint));
            wardrobe.ReportCleared(1);
            Assert.AreEqual(0, wardrobe.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(0, wardrobe.MaterialCount(CraftMat.DyeYellow));
            wardrobe.Equip(first.blueprint);
            Resume(FirstOutfitStep.Save);
            wardrobe.ReportOutfitSaved();
            Resume(FirstOutfitStep.None);
            Assert.AreEqual(first.blueprint, wardrobe.EquippedDress);
            Assert.IsTrue(wardrobe.DailyDone((int)TaskCatalog.Goal.Dress));
        }

        [Test]
        public void SkippedOrExistingPlayersAreNeverEnrolledAgain()
        {
            wardrobe.MarkTutorialEntered();
            wardrobe.SkipFirstOutfit();
            wardrobe.Reload();
            Assert.IsTrue(wardrobe.HasEnteredTutorial);
            Assert.AreEqual(FirstOutfitStep.None, wardrobe.FirstOutfit);
            foreach (var json in new[] { "{\"tutorialEntered\":true}", "{\"levelsCleared\":1}" })
            {
                WardrobeService.WriteRaw(json);
                wardrobe.Reload();
                Assert.IsTrue(wardrobe.HasEnteredTutorial);
                wardrobe.MarkTutorialEntered();
                wardrobe.AddBlueprint(wardrobe.FirstDress);
                wardrobe.ReportCleared(1);
                Assert.AreEqual(FirstOutfitStep.None, wardrobe.FirstOutfit);
            }
        }

        [Test]
        public void MissingMaterialsDoNotTrapThePlayerInTheWorkshop()
        {
            WardrobeService.WriteRaw("{\"tutorialEntered\":true,\"firstOutfitActive\":true,\"levelsCleared\":1}");
            wardrobe.Reload();
            wardrobe.AddBlueprint(wardrobe.FirstDress);
            Assert.IsFalse(wardrobe.CanCraft(wardrobe.FirstDress));
            Assert.AreEqual(FirstOutfitStep.None, wardrobe.FirstOutfit);
        }
    }
}
#endif
