#if UNITY_INCLUDE_TESTS
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class PackCloudSyncTests : SaveSlotFixture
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
                WardrobeService.WriteRaw("");
                var cam = camGo.GetComponent<Camera>();
                var app = appGo.GetComponent<App>();
                app.Boot(cam, db);

                // Enter Pack: consumes play 1/2
                app.Show(ScreenId.Pack);
                var curField = typeof(App).GetField("current", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.AreEqual(ScreenId.Pack, curField.GetValue(app));
                Assert.AreEqual(WardrobeService.PackPlaysPerDay - 1, app.Wardrobe.PackPlaysLeft);

                // The remote device finished its first trip, then began the second one.
                Assert.IsTrue(app.Wardrobe.EndPack(app.Wardrobe.PackTicket));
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
                WardrobeService.WriteRaw("");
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
        public void BothFixedTrips_WinWithoutAds_AndResumeExactly()
        {
            // Checkpoints before the final boarding. B = board, R = refill, other codes = legal pours.
            string[] paths =
            {
                "1:BhpcbhRpjkwrBRBbcBRbdzBRdkpBrB2sReod2BzBRls5BlBRc9dbhjRBfs3eRBrDw0BcbdhbdRBvzrw5lBRcxdBcBhjRbhjpoRmcdoBsRj2zEB0BdBRe2rjpcRwBrcBv0RcfBsR07ezB9",
                "1:BcdcBRBRbBRolRBbB3zBRdzdbdRBlBwBdBRor4sjR5trtBbeBbRB7f90dBAfRB0sosAfBRBbdRvtRBhe3zvzRb2BjlBjBR9wxEf9tR7ldfr32cRocj3BCB7vRBwlBj9t"
            };
            for (int t = 0; t < paths.Length; t++)
            {
                int seed = PackBoard.SeedForTrip(t + 1);
                string path = paths[t];
                Assert.IsFalse(path.Contains("+") || path.Contains("-"));
                for (int length = 2; length <= path.Length; ++length)
                {
                    string prefix = path.Substring(0, length);
                    var board = PackBoard.Restore(PackBoard.MaxColors, seed, prefix);
                    Assert.AreEqual(prefix, board.Checkpoint, "trip " + (t + 1) + " action " + length);
                    Assert.IsFalse(board.IsStuck);
                    Assert.IsFalse(board.IsOpen(PackBoard.AdColumn));
                    for (int c = 0; c < PackBoard.ColumnCount; c++)
                        Assert.LessOrEqual(board.Column(c).Count, PackBoard.ColumnHeight);
                    if (length < path.Length) continue;
                    Assert.AreEqual(t == 0 ? 97 : 84, board.Moves);
                    Assert.AreEqual(18, board.Refills);
                    Assert.AreEqual(3, board.Car);
                    Assert.IsTrue(board.BoardAll().Exists(x => x.Won));
                    Assert.IsTrue(board.Won);
                }
            }
            Assert.AreEqual("ok", PackBoard.SelfCheck());
        }

        [Test]
        public void WeeklyOrders_NoAdSolutionAtEveryCheckpoint()
        {
            // Keep the actual legal inputs pinned. A changed deal or price must fail at its first divergence.
            string[] routes =
            {
                "2:ojBbRbBdrBRcrBhBkkBoRep553lllBkBRdkcRzzBxBrcvdkschjRfvA3B5BeBARfjbdRBdBehlc7l37zrRb2ehjBEREfdB2sRrjhjRwbpoBRovk2ebBRzB",
                "2:jcdhrrBoBRcBRBelbpdojBRehlzBvBrBReRBjlp4bvredRst4jB7cbBR4o3eRpBt7eBr430dbvrxvk37R7tBRhojBbBRprcbocRmxlprxzBR7BrhRdBfmBjB",
                "2:hbbBcRrojvvxBvBRcBsocbhkwrRBcbhpcBRdrRBwrbpeosrBR7lBkBbfBRj2lR9Bjm7BzBrBwlk0db9fbvkRcptbeBbBRrdBoRj3e2RtjmRveBrCBmBRvBrB",
                "2:bdcRhwBdRjBkpedeojRjBhBkBRdBlRB45ecelkjhjBRbxDfB45BlBR35dreorjRBfmB3clmwD0vD0kR0lboBCBmRB2sBRcklpjlRek35lsBprReBtRvDBmBbB",
                "2:rjbchjwkjRvkBRBdvrlkBlRBr5BlBRbjBlRBdljopjkbRB7bcBRl2Ef97jR2jrsBkhkBxevmkjRwDB7lBtboBjRBhRcbxRrlhjmRBhjwADBmBRoBszB",
                "2:prdcbRBpBcBRcBbevllRBcBvddBbBRjrrjRB4Blwh5sj3zRDd0vdfB253zBRbjbdhRBrBjBlBzscd30w5zkRBljotAfRBcrRo4pxdvzdRBs3zRcm0orBR32lB",
                "2:dbcRBooBrrBRvBzxzecBhjbReBpBrBRebebBRBbo423sRjdroBrxBvkBRoCpdRehozwBvBxBzBkschlpc0xkRkBfhmR3sbe2B2zRdhfbhmBRvbdvRdrBcRB",
                "2:rcbRbdcBRcjBbsorcdRlpcB23eBRpklRBov2lpxvBkR2opx4zlEBdBCBAfRd2l9DA9mRBkBdb25tsrB4E5lRBt4B7RBorBR32B7RCmAfR4dbBrcBRAhvBkB",
                "2:pckbcRBdRbjBjzxrpjbRceBhwBdBRBlRlBxojvlbhlwrxdBRBpcBcbBRojpxRBhBlB0B4w7f0k5BbeRB53zBRc9mBkljbBR0tdopcRser9EfRAprt7BeBRdBjBmB",
                "2:kpcBdRkBjBRkBebopBxRlBxrrBoBRb4ssBjRB4l5scdchjbh3lbRtchwBd27BRl3zRmbBczBp232j0vz05E7z5sR3zDtRjBhRcdhwdhwkRcsjkBRc9t7jlBmBjRBrB",
                "2:bkbcRBdbBdBRrBroRllBwrBpcccBbBR5BRpBho4kpsjR7sjB02zdBRf0R90BkhkBlejwx0kBR3AsCBmBzRc4BzBRwostj0dRbA74BlRCjx7RBoxBDBfB",
                "2:ojboRBdRbjBjljeRB3xkBc2BsBRjBRbBx4lbc2z5eRv5eBbcRdhbdRl5BEmBsBcBw43BwdevrRm02EAf3sRCmBjpBo4px5BsBRhdljRxsBfRB2bdBRmpBtB",
                "2:kbpBcRBjcBRjBhbdpoRo5Bs2hlBRzdRsBvbvk3scorBRx4rsBelkBdeBRwhospBsRBv2zdv5BeBh3zxdhjbdBhjBR7zc2BsR59EB0BRjbvdRthmbhvRBcBzBRhvkBbB",
                "2:kjppBcRBcBRkrBpxdsjRscbBRcphoBjRrBjfdhkB272sR3zBA9BmBRxhzdRBelzBAB0Blh7lpstBRcpCxrorR0C0BpoRrcsRvBEtR9x0rBRe0B",
            };
            var orders = new System.Collections.Generic.HashSet<int>();
            for (int r = 0; r < routes.Length; r++)
            {
                var day = (System.DayOfWeek)((1 + r / 2) % 7);
                int trip = r % 2 + 1;
                Assert.AreEqual(r, PackOrder.Route(day, trip));
                for (int car = 0; car < 4; car++) Assert.IsTrue(orders.Add(PackOrder.For(r, car).Seed));
                string path = routes[r];
                Assert.AreEqual(-1, path.IndexOfAny(new[] { '+', '-', '!' }));
                int previous = 0, stops = 0;
                for (int i = 2; i < path.Length; ++i)
                {
                    string prefix = path.Substring(0, i);
                    var b = PackBoard.RestoreDaily(5, day, trip, prefix);
                    Assert.AreEqual(prefix, b.Checkpoint);
                    Assert.IsFalse(b.IsStuck || b.IsOpen(PackBoard.AdColumn));
                    Assert.GreaterOrEqual(b.StepsLeft, 0);
                    if (b.Car == stops)
                    {
                        Assert.AreEqual(stops++, b.Car);
                        Assert.AreEqual(0, b.SeatsFilled);
                        Assert.AreEqual(0, b.ReadyCount);
                        Assert.AreEqual(PackOrder.For(r, b.Car).Steps, b.StepsLeft);
                    }
                    else Assert.AreEqual(previous - (path[i - 1] == 'B' ? 0 : 1), b.StepsLeft);
                    previous = b.StepsLeft;
                    for (int from = 0; from < 7; from++)
                    {
                        Assert.LessOrEqual(b.Column(from).Count, 8);
                        for (int to = 0; to < 7; to++)
                        {
                            if (!b.CanMove(from, to)) continue;
                            if (b.Rule == PackRule.Gentle) Assert.LessOrEqual(b.PourCount(from, to), 3);
                            if (b.Rule == PackRule.Pure) Assert.AreEqual(b.Column(to).Count, b.GroupSize(to));
                        }
                    }
                    if (path[i] != 'B') continue;
                    bool priority = b.NeedsPriority;
                    int type = b.PriorityType;
                    var rule = b.Rule;
                    var batch = b.BoardAll();
                    Assert.IsNotEmpty(batch);
                    if (priority) Assert.AreEqual(type, batch[0].Type);
                    if (rule == PackRule.Pair) Assert.AreEqual(0, batch.Count % 2);
                    Assert.AreEqual(i == path.Length - 1, b.Won);
                }
                Assert.AreEqual(4, stops);
            }
            foreach (System.DayOfWeek day in System.Enum.GetValues(typeof(System.DayOfWeek)))
            {
                int route = PackOrder.Route(day, PackOrder.BonusTrip);
                Assert.AreNotEqual(PackOrder.Route(day, 1), route);
                Assert.AreNotEqual(PackOrder.Route(day, 2), route);
                // Completed trips have no resumable save. Replay up to the last boarding.
                string path = routes[route];
                var bonus = PackBoard.RestoreDaily(5, day, PackOrder.BonusTrip, path.Substring(0, path.Length - 1));
                Assert.IsNotEmpty(bonus.BoardAll());
                Assert.IsTrue(bonus.Won);
                Assert.AreEqual(path, bonus.Checkpoint);
            }
        }

        [Test]
        public void DailyRescue_OnlyOnBlock_RestoresInPlace()
        {
            PackBoard Read(string state) => PackBoard.RestoreDaily(5, System.DayOfWeek.Monday, 1, state);
            Assert.IsFalse(Read("2:").Extend());
            Assert.AreEqual("2:", Read("2:!").Checkpoint);
            Assert.AreEqual("1:B", Read("1:B").Checkpoint);
            Assert.IsFalse(Read("1:B").IsDaily);
            // Two mixed stacks can still trade pieces, but neither can ever uncover a new colour.
            var loop = Read("2:cRRBhv");
            Assert.IsTrue(loop.DeliveredAll && loop.HasMove && loop.SpaceBlocked);
            foreach (string state in new[] { "2:cRRBhv", "2:rvRdvdvdvdvdv", "2:ckpRrRBv", "2:kRcpjpjRBvhrp",
                "2:+ukpcRRpdhbhuj", "2:+npRRjk" })
            {
                var b = Read(state);
                Assert.AreEqual(state, b.Checkpoint);
                Assert.IsTrue(b.IsStuck);
                bool space = b.SpaceBlocked;
                bool extra = b.CanExtend;
                int budget = b.StepsLeft;
                if (extra) Assert.IsTrue(b.Extend());
                if (space)
                {
                    if (b.IsOpen(6)) Assert.IsNotEmpty(b.Revive());
                    else Assert.IsTrue(b.UnlockAd());
                }
                Assert.IsFalse(b.IsStuck);
                Assert.IsFalse(b.Extend());
                var replay = Read(b.Checkpoint);
                Assert.AreEqual(b.Checkpoint, replay.Checkpoint);
                Assert.AreEqual(budget + (extra ? PackBoard.BonusSteps : 0), replay.StepsLeft);
                Assert.AreEqual(b.RefillAmount, replay.RefillAmount);
                Assert.AreEqual(b.IsOpen(PackBoard.AdColumn), replay.IsOpen(PackBoard.AdColumn));
                Assert.IsFalse(Read(PackBoard.DailyStart).IsOpen(PackBoard.AdColumn));
            }
        }

        [Test]
        public void Delivery_EndKeepsCreditsButCannotResumeOrClaimAgain()
        {
            string prev = WardrobeService.RawLocal;
            bool restore = WardrobeService.HasLocal;
            try
            {
                WardrobeService.WriteRaw("{}");
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
                var w = new WardrobeService(db);
                Assert.IsTrue(w.TryBeginPack());
                long ticket = w.PackTicket;
                var b = PackBoard.RestoreDaily(5, System.DateTime.Now.DayOfWeek, 1, w.PackCheckpoint);
                b.Refill();
                w.SavePackCheckpoint(ticket, b);
                w.Reload();
                Assert.AreEqual("2:R", w.PackCheckpoint);
                Assert.IsTrue(w.ClaimPackStage(0, 1));
                int earned = w.MaterialCount((CraftMat)0);
                Assert.IsTrue(w.EndPack(ticket));
                w.SavePackCheckpoint(ticket, b); // A late OnHide or pause cannot revive the run.
                w.Reload();
                Assert.IsFalse(w.EndPack(ticket));
                Assert.IsNull(w.PackCheckpoint);
                Assert.IsFalse(w.HasPackInProgress);
                Assert.IsFalse(w.ClaimPackStage(1, 1));
                Assert.AreEqual(1, w.PackCredit(0));
                Assert.AreEqual(1, w.PackPlaysLeft);
                Assert.IsTrue(w.TryBeginPack());
                Assert.IsFalse(w.EndPack(ticket));
                Assert.AreEqual(PackBoard.DailyStart, w.PackCheckpoint);
                Assert.AreEqual(2, w.PackTrip);
                Assert.IsTrue(w.EndPack(w.PackTicket));
                w.Reload();
                Assert.AreEqual(earned, w.MaterialCount((CraftMat)0));
                Assert.IsFalse(w.HasPackInProgress);
                Assert.IsFalse(w.TryBeginPack());
            }
            finally
            {
                if (restore) WardrobeService.WriteRaw(prev);
                else WardrobeService.WriteRaw("");
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void Delivery_TripClaimsAreOrderedCappedAndPersistent()
        {
            string prev = WardrobeService.RawLocal;
            bool restore = WardrobeService.HasLocal;
            try
            {
                WardrobeService.WriteRaw("{}");
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
                var w = new WardrobeService(db);
                int energy = w.Energy;
                int[] order = { 0, 1, 3, 4, 2, 5, 6, 7 };
                long oldTicket = 0;
                for (int trip = 1; trip <= 2; trip++)
                {
                    Assert.IsTrue(w.TryBeginPack());
                    Assert.IsTrue(w.HasPackInProgress);
                    Assert.IsFalse(w.ClaimPackStage(2, 1));
                    var b = PackBoard.RestoreDaily(5, System.DateTime.Now.DayOfWeek, trip, w.PackCheckpoint);
                    Assert.IsTrue(b.CanRefill);
                    b.Refill();
                    w.SavePackCheckpoint(oldTicket, b);
                    Assert.AreEqual(PackBoard.DailyStart, w.PackCheckpoint);
                    oldTicket = w.PackTicket;
                    w.SavePackCheckpoint(oldTicket, b);
                    w.Reload();
                    Assert.AreEqual("2:R", w.PackCheckpoint);
                    for (int car = 0; car < PackBoard.CarCount; car++)
                    {
                        int m = order[4 * (trip - 1) + car];
                        var expected = new int[8];
                        expected[m] = 1;
                        CollectionAssert.AreEqual(expected, w.PackReward(car));
                        if (car >= 2) w.AddMaterial((CraftMat)m, w.Room(m) - (car == 2 ? 1 : 0));
                        int before = w.MaterialCount((CraftMat)m);
                        if (car >= 2) Assert.IsFalse(w.ClaimPackStage(car, 2));
                        Assert.IsTrue(w.ClaimPackStage(car, car == 0 ? 2 : 1));
                        w.Reload();
                        int gained = car == 0 ? 2 : car == 3 ? 0 : 1;
                        Assert.AreEqual(gained, w.PackCredit(car));
                        Assert.AreEqual(before + gained, w.MaterialCount((CraftMat)m));
                        Assert.IsFalse(w.ClaimPackStage(car, 1));
                    }
                    Assert.IsFalse(w.HasPackInProgress);
                }
                Assert.IsFalse(w.TryBeginPack());
                Assert.AreEqual(energy, w.Energy);
                var raw = WardrobeService.RawLocal;
                WardrobeService.WriteRaw(System.Text.RegularExpressions.Regex.Replace(raw, @"""packDay"":\d+", @"""packDay"":1"));
                w.Reload();
                Assert.AreEqual(2, w.PackPlaysLeft);
                Assert.IsFalse(w.HasPackInProgress);
                Assert.IsFalse(w.ClaimPackStage(0, 1));
            }
            finally
            {
                if (restore) WardrobeService.WriteRaw(prev);
                else WardrobeService.WriteRaw("");
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void PackUiSprites_AllBerryKeysExistInUi3DCore()
        {
            string[] keys =
            {
                "berry_bg", "berry_well", "berry_bus_0", "berry_bus_1", "berry_bus_2", "berry_bus_3",
                "lobby_tile", "berry_gift", "soft_counter", "lobby_event", "soft_bar_lime",
                "modal_ribbon_rose", "modal_ribbon_aqua", "wardrobe_hanger", "lane_groove", "atelier_rail",
                "soft_mango", "soft_rays", "cloud_kitten", "lobby_cat", "sunlit_oak_floor", "lobby_day",
                "soft_bar_blue", "soft_bar_slate", "soft_bar_mango", "soft_bar_rose", "stage_done", "atelier_lock",
                "salon_frame", "parcel_awning", "parcel_wall", "parcel_street", "parcel_mystery", "stage_arrow", "modal_ribbon_gold",
                "parcel_bin_0", "parcel_bin_1", "parcel_bin_2", "parcel_bin_3",
                "keepsake_box", "keepsake_lid", "keepsake_banner", "stage_spark", "fx_vfx_starburst"
            };
            foreach (string key in keys)
            {
                Assert.IsNotNull(Ui3DKits.GetSprite(key, false), "Missing Ui3DCore sprite: " + key);
            }
            var trips = (string[][])typeof(PackPanel).GetField("TripDresses",
                BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            foreach (var trip in trips)
                foreach (string id in trip)
                    Assert.IsNotNull(Ui3DKits.GetSprite("parcel_fold_" + id, false), "Missing folded style: " + id);
        }

        [TestCase(214, 0, "已满")]
        [TestCase(252, 2, "×2")]
        [TestCase(276, 1, "×1")]
        [TestCase(326, 4, "×4")]
        public void MaterialRewards_HaveOnlyTheIconAndReadableCount(int size, int received, string expected)
        {
            var root = new GameObject("Reward", typeof(RectTransform));
            try
            {
                var slot = (RectTransform)root.transform;
                slot.sizeDelta = Vector2.one * size;
                var sprite = CraftView.MatIcon(null, (int)CraftMat.Cloth);
                Assert.IsNotNull(sprite);
                var count = CraftView.BuildReward(slot, sprite, received);
                var images = root.GetComponentsInChildren<UnityEngine.UI.Image>();
                Assert.AreEqual(1, images.Length, "Material reward must not have a backing tile");
                Assert.AreSame(sprite, images[0].sprite);
                Assert.IsTrue(images[0].preserveAspect);
                Assert.IsFalse(images[0].raycastTarget || count.raycastTarget);
                Assert.AreEqual(expected, count.text);
                Assert.LessOrEqual(count.preferredWidth, count.rectTransform.rect.width);
                float bottom = images[0].rectTransform.localPosition.y - images[0].rectTransform.rect.height * .5f;
                Assert.Greater(bottom, count.rectTransform.localPosition.y + count.fontSize * .5f);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void PackingDesk_TopItemStaysAbovePile_AndBinsDoNotOverlap()
        {
            var x = new System.Collections.Generic.HashSet<float>();
            for (int column = 0; column < PackBoard.ColumnCount; column++)
            {
                float center = PackHud.LaneX(column);
                Assert.LessOrEqual(Mathf.Abs(center) + 73f, ScreenFit.DesignW * .5f);
                foreach (var other in x) Assert.GreaterOrEqual(Mathf.Abs(center - other), 146f);
                x.Add(center);
            }
            for (int count = 2; count <= PackBoard.ColumnHeight; count++)
            {
                float step = PackHud.SlotPosition(0, count).y - PackHud.SlotPosition(1, count).y;
                Assert.Greater(step, 0);
                Assert.Less(step, PackHud.FoldSize.y);
                Assert.AreEqual(PackHud.SlotPosition(0, count - 1), PackHud.SlotPosition(1, count));
            }
        }
    }
}
#endif
