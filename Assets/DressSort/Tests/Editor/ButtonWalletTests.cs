#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class ButtonWalletTests : SaveSlotFixture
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
        public void FirstClearCreditsOnceAndMaterialDoubleIsSeparate()
        {
            var materials = wardrobe.ReportCleared(1, out int first);
            Assert.AreEqual(3, first);
            wardrobe.AddMaterials(materials);
            wardrobe.Reload();
            Assert.AreEqual(3, wardrobe.ButtonBalance);
            Assert.AreEqual(4, wardrobe.MaterialCount(CraftMat.Cloth));
            Assert.IsFalse(CraftCatalog.Any(wardrobe.ReportCleared(1, out int repeated)));
            Assert.AreEqual(0, repeated);
            wardrobe.ReportCleared(2, out int second);
            Assert.AreEqual(4, second);
            Assert.AreEqual(7, wardrobe.ButtonBalance);
            Assert.AreEqual(2, wardrobe.LevelsCleared);
        }

        [Test]
        public void FullMaterialsStillPayForEveryColumn()
        {
            for (int i = 0; i < CraftCatalog.MatCount; i++)
                wardrobe.AddMaterial((CraftMat)i, CraftCatalog.Capacity(i));
            int total = 0;
            foreach (int index in new[] { 1, 2, 11, 15, 23, 30, LevelCatalog.Count })
            {
                var level = LevelCatalog.Get(db, index);
                var stored = wardrobe.ReportCleared(index, out int earned);
                Assert.IsFalse(CraftCatalog.Any(stored));
                Assert.AreEqual(level.columns, earned);
                total += earned;
            }
            wardrobe.ReportCleared(0, out int invalid);
            wardrobe.ReportCleared(LevelCatalog.Count + 1, out int overflow);
            Assert.AreEqual(0, invalid);
            Assert.AreEqual(0, overflow);
            wardrobe.Reload();
            Assert.AreEqual(total, wardrobe.ButtonBalance);
        }

        [Test]
        public void OldProgressAndStarsDoNotMintButtons()
        {
            WardrobeService.WriteRaw(@"{""levelsCleared"":10,""stars"":37}");
            wardrobe.Reload();
            Assert.AreEqual(0, wardrobe.ButtonBalance);
            wardrobe.ReportCleared(10);
            Assert.AreEqual(0, wardrobe.ButtonBalance);
            wardrobe.ReportCleared(11, out int earned);
            string snapshot = WardrobeService.RawLocal;
            wardrobe.AddButtons(8);
            WardrobeService.WriteRaw(snapshot);
            wardrobe.Reload();
            Assert.AreEqual(11, wardrobe.LevelsCleared);
            Assert.AreEqual(37, wardrobe.Stars);
            Assert.AreEqual(5, earned);
            Assert.AreEqual(earned, wardrobe.ButtonBalance);
        }

        [Test]
        public void GrantsAndSpendingRespectBoundsAndPersist()
        {
            WardrobeService.WriteRaw(@"{""buttonBalance"":-5}");
            wardrobe.Reload();
            Assert.AreEqual(0, wardrobe.ButtonBalance);
            Assert.AreEqual(0, wardrobe.AddButtons(-1));
            Assert.AreEqual(8, wardrobe.AddButtons(8));
            Assert.IsFalse(wardrobe.TrySpendButtons(9));
            Assert.IsFalse(wardrobe.TrySpendButtons(-1));
            Assert.IsFalse(wardrobe.TrySpendButtons(0));
            Assert.IsTrue(wardrobe.TrySpendButtons(8));
            wardrobe.Reload();
            Assert.AreEqual(0, wardrobe.ButtonBalance);
            wardrobe.AddButtons(int.MaxValue - 1);
            wardrobe.ReportCleared(1, out int earned);
            Assert.AreEqual(1, earned);
            Assert.AreEqual(0, wardrobe.AddButtons(1));
            wardrobe.Reload();
            Assert.AreEqual(int.MaxValue, wardrobe.ButtonBalance);
        }
    }
}
#endif
