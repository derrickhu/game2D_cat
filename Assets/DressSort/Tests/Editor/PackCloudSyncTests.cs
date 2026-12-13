#if UNITY_INCLUDE_TESTS
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class PackCloudSyncTests
    {
        [Test]
        public void CloudImportWhileInPack_DoesNotExitToHomeOrDoubleChargePlay()
        {
            const string saveKey = "dresssort.save.v2";
            string prevRaw = PlayerPrefs.GetString(saveKey, "");
            bool hadPrev = PlayerPrefs.HasKey(saveKey);

            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            Assert.IsNotNull(db, "GameDatabase asset should exist");

            var camGo = new GameObject("TestCaptureCam", typeof(Camera));
            var appGo = new GameObject("TestApp", typeof(App));
            try
            {
                PlayerPrefs.DeleteKey(saveKey);
                var cam = camGo.GetComponent<Camera>();
                var app = appGo.GetComponent<App>();
                app.Boot(cam, db);

                // Enter Pack: consumes play 1/2
                app.Show(ScreenId.Pack);
                var curField = typeof(App).GetField("current", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.AreEqual(ScreenId.Pack, curField.GetValue(app));
                Assert.AreEqual(WardrobeService.PackPlaysPerDay - 1, app.Wardrobe.PackPlaysLeft);

                // Simulate cloud save already at 2/2 plays today arriving mid-Pack via 409/startup import
                Assert.IsTrue(app.Wardrobe.TryBeginPack());
                Assert.AreEqual(0, app.Wardrobe.PackPlaysLeft);

                var onCloudImported = typeof(App).GetMethod("OnCloudImported", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(onCloudImported);
                onCloudImported.Invoke(app, null);

                // Must remain on Pack, must NOT auto-exit to Home or overwrite Notice with out-of-plays kick
                Assert.AreEqual(ScreenId.Pack, curField.GetValue(app));
                Assert.IsTrue(app.PanelOf<PackPanel>(ScreenId.Pack).gameObject.activeSelf);
                Assert.IsFalse(app.PanelOf<HomePanel>(ScreenId.Home).gameObject.activeSelf);
                Assert.IsTrue(string.IsNullOrEmpty(app.Notice));
            }
            finally
            {
                Object.DestroyImmediate(appGo);
                Object.DestroyImmediate(camGo);
                if (hadPrev) PlayerPrefs.SetString(saveKey, prevRaw);
                else PlayerPrefs.DeleteKey(saveKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void CloudImportWhileInPack_DoesNotBurnSecondPlayWhenCloudHasOnePlayLeft()
        {
            const string saveKey = "dresssort.save.v2";
            string prevRaw = PlayerPrefs.GetString(saveKey, "");
            bool hadPrev = PlayerPrefs.HasKey(saveKey);

            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var camGo = new GameObject("TestCaptureCam2", typeof(Camera));
            var appGo = new GameObject("TestApp2", typeof(App));
            try
            {
                PlayerPrefs.DeleteKey(saveKey);
                var app = appGo.GetComponent<App>();
                app.Boot(camGo.GetComponent<Camera>(), db);

                app.Show(ScreenId.Pack);
                int playsAfterEnter = app.Wardrobe.PackPlaysLeft;
                Assert.AreEqual(WardrobeService.PackPlaysPerDay - 1, playsAfterEnter);

                var onCloudImported = typeof(App).GetMethod("OnCloudImported", BindingFlags.Instance | BindingFlags.NonPublic);
                onCloudImported.Invoke(app, null);

                // Must NOT re-run TryBeginPack() and silently burn a second daily play
                Assert.AreEqual(playsAfterEnter, app.Wardrobe.PackPlaysLeft);
            }
            finally
            {
                Object.DestroyImmediate(appGo);
                Object.DestroyImmediate(camGo);
                if (hadPrev) PlayerPrefs.SetString(saveKey, prevRaw);
                else PlayerPrefs.DeleteKey(saveKey);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void PackUiSprites_AllBerryKeysExistInUi3DCore()
        {
            string[] keys =
            {
                "berry_bg", "berry_well", "berry_bus_0", "berry_bus_1", "berry_bus_2", "berry_bus_3",
                "berry_cream", "berry_gift", "soft_counter", "lobby_event", "soft_bar_lime",
                "soft_bar_blue", "soft_bar_slate", "soft_bar_mango", "soft_bar_rose", "stage_done", "atelier_lock"
            };
            foreach (string key in keys)
            {
                Assert.IsNotNull(Ui3DKits.GetSprite(key, false), "Missing Ui3DCore sprite: " + key);
            }
        }
    }
}
#endif
