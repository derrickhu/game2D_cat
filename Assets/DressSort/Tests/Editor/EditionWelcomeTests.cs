#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class EditionWelcomeTests : SaveSlotFixture
    {
        const string Old = "{\"levelsCleared\":38,\"starterGranted\":true,\"tutorialEntered\":true," +
            "\"unlocked\":[\"lemon_print\"],\"equippedDress\":\"lemon_print\",\"packPlays\":2," +
            "\"materials\":[8,6,7,1,4,4,7,6],\"stars\":80,\"blueprints\":[\"mint_bow\"]}";
        const string Current = "{\"levelsCleared\":12,\"seriesApplied\":true,\"unlocked\":[],\"tutorialEntered\":true}";
        string previous;
        bool exists;

        [SetUp]
        public void SetUp()
        {
            exists = WardrobeService.HasLocal;
            previous = WardrobeService.RawLocal;
        }

        [TearDown]
        public void TearDown()
        {
            if (exists) WardrobeService.WriteRaw(previous);
            else WardrobeService.WriteRaw("");
            PlayerPrefs.Save();
        }

        [Test]
        public void LegacyRecognitionRequiresThe2DShape()
        {
            Assert.IsTrue(WardrobeService.IsLegacy2D(Old));
            Assert.IsTrue(WardrobeService.IsLegacy2D("{\"toolDay\":0,\"levelsCleared\":0,\"unlocked\":[]}"));
            Assert.IsTrue(WardrobeService.IsLegacy2D("{\"energyUtc\":1,\"equippedDress\":\"a\",\"levelsCleared\":5,\"unlocked\":[]}"));
            foreach (var value in new[] { null, "", "{}", "not a save", Current, "{\"levelsCleared\":12}",
                     Old.Replace("starterGranted", "firstOutfitActive"), Old.Replace("starterGranted", "newHair") })
                Assert.IsFalse(WardrobeService.IsLegacy2D(value), value);
        }

        [Test]
        public void FirstClaimIsStagedUntilCommittedAndCannotBeRepeated()
        {
            WardrobeService.WriteRaw(Old);
            var fresh = WardrobeService.Prepare3DWelcome(Old);
            Assert.IsNotNull(fresh);
            Assert.AreEqual(Old, WardrobeService.RawLocal);
            Assert.IsNull(WardrobeService.Prepare3DWelcome(Old + " "));
            WardrobeService.WriteRaw(fresh);
            Assert.IsNull(WardrobeService.Prepare3DWelcome(Old));
            Assert.IsNull(WardrobeService.Prepare3DWelcome(fresh));
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var player = new WardrobeService(db);
            player.Reload();
            Assert.AreEqual(0, player.LevelsCleared);
            Assert.AreEqual(WardrobeService.StarterEnergy, player.Energy);
            Assert.IsFalse(player.HasEnteredTutorial);
            Assert.IsFalse(player.IsUnlocked(db.Find("lemon_print")));
            Assert.AreEqual(db.defaultDress, player.EquippedDress);
            Assert.AreEqual(WardrobeService.PackPlaysPerDay, player.PackPlaysLeft);
            for (int m = 0; m < CraftCatalog.MatCount; m++)
                Assert.AreEqual(m >= 2 && m <= 5 ? 5 : 0, player.MaterialCount((CraftMat)m));
        }

        [Test]
        public void MigrationPriorityIsIndependentOfLegacyClock()
        {
            Assert.IsTrue(CloudSync.PreferCloud(null, 0, Old, 0));
            Assert.IsTrue(CloudSync.PreferCloud(Old, 999, Current, 1));
            Assert.IsFalse(CloudSync.PreferCloud(Current, 1, Old, 999));
            Assert.IsFalse(CloudSync.PreferCloud(Current, 1, null, 999));
            Assert.IsTrue(CloudSync.PreferCloud(Current, 1, Current, 2));
            Assert.IsFalse(CloudSync.PreferCloud(Current, 2, Current, 1));
            const string delayed = "{\"levelsCleared\":2,\"seriesApplied\":true,\"buttonBalance\":999}";
            Assert.IsFalse(CloudSync.PreferCloud(Current, 1, delayed, 999));
            Assert.IsTrue(CloudSync.PreferCloud(delayed, 999, Current, 1));
        }

        [Test]
        public void CloudWritesOnly3DAndReadsBothGenerations()
        {
            var payload = new CloudPayload { meta = Old };
            Assert.AreEqual(Old, payload.Current);
            payload.meta3D = Current;
            var encoded = JsonUtility.ToJson(payload);
            Assert.AreEqual(Current, JsonUtility.FromJson<CloudPayload>(encoded).Current);
            var push = JsonUtility.ToJson(new PushBody { payload = new WardrobePayload { meta3D = Current } });
            StringAssert.DoesNotContain("\"meta\":", push);
            StringAssert.Contains("\"meta3D\":", push);
        }
    }
}
#endif
