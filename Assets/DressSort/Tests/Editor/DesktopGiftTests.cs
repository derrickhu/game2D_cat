#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class DesktopGiftTests : SaveSlotFixture
    {
        DouyinBridge host;
        WardrobeService wardrobe;

        [SetUp]
        public void SetUp()
        {
            DouyinBridge.SetSimulate(false);
            DouyinBridge.SetSimulate(true);
            host = new GameObject("DesktopGiftTest").AddComponent<DouyinBridge>();
            WardrobeService.WriteRaw("{}");
            wardrobe = new WardrobeService(AssetDatabase.LoadAssetAtPath<GameDatabase>(
                "Assets/DressSort/Data/GameDatabase.asset"));
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(host.gameObject);
            DouyinBridge.SetSimulate(false);
        }

        void Confirm() => host.OnJsEvent("{\"type\":\"shortcut_state\",\"ok\":1}");

        [Test]
        public void NeedsConfirmedShortcutAndPaysOneBundleEvenAfterRelaunch()
        {
            int energy = wardrobe.Energy;
            Assert.IsFalse(wardrobe.ClaimDouyin(false));
            host.OnJsEvent("{\"type\":\"shortcut_add\",\"ok\":1}");
            Assert.IsFalse(wardrobe.ClaimDouyin(false));
            Confirm();
            Assert.IsTrue(wardrobe.ClaimDouyin(false));
            Assert.IsFalse(wardrobe.ClaimDouyin(false));
            wardrobe.Reload();
            host.OnJsEvent("{\"type\":\"shortcut_state\",\"ok\":0}");
            Confirm();
            Assert.IsTrue(wardrobe.ClaimedDouyin(false));
            Assert.IsFalse(wardrobe.ClaimDouyin(false));
            int[] expected = { 3, 2, 0, 0, 0, 0, 0, 1 };
            CollectionAssert.AreEqual(expected, CraftCatalog.DesktopGift());
            for (int i = 0; i < expected.Length; i++)
                Assert.AreEqual(expected[i], wardrobe.MaterialCount((CraftMat)i));
            Assert.AreEqual(energy, wardrobe.Energy);
        }

        [Test]
        public void OneShortBinReservesEverythingUntilCraftingMakesRoom()
        {
            Confirm();
            int cloth = CraftCatalog.Capacity((int)CraftMat.Cloth) - 2;
            wardrobe.AddMaterial(CraftMat.Cloth, cloth);
            Assert.IsFalse(wardrobe.CanClaimDouyin(false));
            Assert.IsFalse(wardrobe.ClaimDouyin(false));
            wardrobe.Reload();
            Assert.IsFalse(wardrobe.ClaimedDouyin(false));
            Assert.AreEqual(cloth, wardrobe.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(0, wardrobe.MaterialCount(CraftMat.Hair));
            Assert.AreEqual(0, wardrobe.MaterialCount(CraftMat.Stardust));
            wardrobe.AddMaterial(CraftMat.DyeYellow, 1);
            wardrobe.AddBlueprint(wardrobe.FirstDress);
            Assert.IsTrue(wardrobe.Craft(wardrobe.FirstDress));
            Assert.IsTrue(wardrobe.ClaimDouyin(false));
            Assert.AreEqual(cloth - 2 + 3, wardrobe.MaterialCount(CraftMat.Cloth));
            Assert.AreEqual(2, wardrobe.MaterialCount(CraftMat.Hair));
            Assert.AreEqual(1, wardrobe.MaterialCount(CraftMat.Stardust));
        }

        [Test]
        public void DailySidebarStillAddsEnergySeparately()
        {
            int energy = wardrobe.Energy;
            host.OnJsEvent("{\"type\":\"sidebar_show\"}");
            Assert.IsTrue(wardrobe.ClaimDouyin(true));
            Assert.IsFalse(wardrobe.ClaimDouyin(true));
            Assert.AreEqual(0, wardrobe.MaterialCount(CraftMat.Cloth));
            Confirm();
            Assert.IsTrue(wardrobe.ClaimDouyin(false));
            Assert.AreEqual(energy + 1, wardrobe.Energy);
            Assert.IsFalse(wardrobe.ClaimDouyin(true));
        }
    }
}
#endif
