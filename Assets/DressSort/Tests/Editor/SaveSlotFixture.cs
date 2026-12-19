#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    // Existing fixtures stage v2 in PlayerPrefs. A successful save also rotates the
    // previous primary into _bak, so isolate both slots, including a corrupt primary.
    public abstract class SaveSlotFixture
    {
        const string Primary = "dresssort.save.v2";
        const string Backup = Primary + "_bak";
        string primary, backup;

        [SetUp]
        public void BeforeSlots()
        {
            primary = PlayerPrefs.HasKey(Primary) ? PlayerPrefs.GetString(Primary) : null;
            backup = PlayerPrefs.HasKey(Backup) ? PlayerPrefs.GetString(Backup) : null;
            PlayerPrefs.DeleteKey(Primary);
            PlayerPrefs.DeleteKey(Backup);
        }

        [TearDown]
        public void AfterSlots()
        {
            Restore(Primary, primary);
            Restore(Backup, backup);
            PlayerPrefs.Save();
        }

        static void Restore(string key, string value)
        {
            if (value == null) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetString(key, value);
        }
    }

    public class GmSaveTests : SaveSlotFixture
    {
        [Test]
        public void DamagedPrimaryUsesBackupButAnExplicitResetClearsBoth()
        {
            const string previous = "{\"levelsCleared\":15}";
            WardrobeService.WriteRaw(previous);
            WardrobeService.WriteRaw("{\"levelsCleared\":16}");
            PlayerPrefs.SetString("dresssort.save.v2", "{\"broken\"");
            Assert.AreEqual(previous, WardrobeService.RawLocal);
            WardrobeService.WriteRaw("");
            Assert.IsFalse(WardrobeService.HasLocal);
            Assert.IsEmpty(WardrobeService.RawLocal);
        }

        [Test]
        public void ConflictsPreserveEpochAndAuthoritativePayload()
        {
            const string body = "{\"code\":\"WIPED_BY_OTHER_CLIENT\",\"data\":{\"remote\":" +
                "{\"wipeEpoch\":2,\"updatedAt\":7111111111111,\"payload\":{\"meta3D\":\"{}\"}}}}";
            var remote = JsonUtility.FromJson<CloudReply>(body).data.remote;
            Assert.AreEqual(2, remote.wipeEpoch);
            Assert.AreEqual(7111111111111L, remote.updatedAt);
            Assert.AreEqual("{}", remote.payload.Current);
            StringAssert.Contains("\"wipeEpoch\":2", JsonUtility.ToJson(new PushBody { wipeEpoch = remote.wipeEpoch }));
        }
    }
}
#endif
