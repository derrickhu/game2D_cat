#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class AttemptTests : SaveSlotFixture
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
        public void EachDealCostsOneAndAFailedRunStaysPaid()
        {
            LevelDef first = LevelCatalog.Get(db, 1);
            int balance = wardrobe.RecoverEnergy();
            Assert.IsFalse(wardrobe.TryEnterLevel(null));
            Assert.AreEqual(balance, wardrobe.Energy);
            for (int i = balance; i > 0; --i)
            {
                Assert.IsTrue(wardrobe.TryEnterLevel(first));
                wardrobe.Reload();
                Assert.AreEqual(i - 1, wardrobe.Energy);
            }
            Assert.IsFalse(wardrobe.TryEnterLevel(first));
            Assert.Zero(wardrobe.Energy);
            wardrobe.GainEnergy(WardrobeService.EnergyAdReward);
            Assert.IsTrue(wardrobe.TryEnterLevel(first));
            Assert.AreEqual(WardrobeService.EnergyAdReward - 1, wardrobe.Energy);
        }

        [Test]
        public void ActiveTripCannotBeReplacedAndNewTripOnlyCostsAnAttempt()
        {
            int balance = wardrobe.RecoverEnergy();
            for (int i = 0; i < WardrobeService.PackPlaysPerDay; ++i)
            {
                Assert.IsTrue(wardrobe.TryBeginPack());
                long ticket = wardrobe.PackTicket;
                var board = PackBoard.RestoreDaily(5, System.DateTime.Now.DayOfWeek, i + 1, wardrobe.PackCheckpoint);
                board.Refill();
                wardrobe.SavePackCheckpoint(ticket, board);
                wardrobe.Reload();
                Assert.IsFalse(wardrobe.TryBeginPack());
                Assert.AreEqual(ticket, wardrobe.PackTicket);
                Assert.AreEqual(board.Checkpoint, wardrobe.PackCheckpoint);
                Assert.IsTrue(wardrobe.EndPack(ticket));
                Assert.IsFalse(wardrobe.EndPack(ticket));
                Assert.AreEqual(WardrobeService.PackPlaysPerDay - i - 1, wardrobe.PackPlaysLeft);
            }
            Assert.IsFalse(wardrobe.TryBeginPack());
            Assert.AreEqual(balance, wardrobe.Energy);
        }

        [Test]
        public void BonusTripRequiresTwoFinishedTripsAndSurvivesRestart()
        {
            int balance = wardrobe.Energy;
            for (int i = 0; i < 2; ++i)
            {
                Assert.IsFalse(wardrobe.TryBeginBonusPack(wardrobe.PackTicket));
                Assert.IsTrue(wardrobe.TryBeginPack());
                Assert.IsFalse(wardrobe.CanWatchForPack);
                Assert.IsFalse(wardrobe.TryBeginBonusPack(wardrobe.PackTicket));
                Assert.IsTrue(wardrobe.EndPack(wardrobe.PackTicket));
            }
            long ticket = wardrobe.PackTicket;
            Assert.IsTrue(wardrobe.CanWatchForPack);
            Assert.IsFalse(wardrobe.TryBeginPack());
            Assert.IsFalse(wardrobe.TryBeginBonusPack(ticket - 1));
            Assert.IsTrue(wardrobe.TryBeginBonusPack(ticket));
            Assert.IsFalse(wardrobe.TryBeginBonusPack(ticket));
            wardrobe.Reload();
            Assert.AreEqual(3, wardrobe.PackTrip);
            Assert.Zero(wardrobe.PackPlaysLeft);
            Assert.IsFalse(wardrobe.CanWatchForPack);
            Assert.IsTrue(wardrobe.HasPackInProgress);
            Assert.AreEqual(PackBoard.DailyStart, wardrobe.PackCheckpoint);
            var board = PackBoard.RestoreDaily(5, System.DateTime.Now.DayOfWeek, wardrobe.PackTrip, wardrobe.PackCheckpoint);
            board.Refill();
            wardrobe.SavePackCheckpoint(wardrobe.PackTicket, board);
            wardrobe.Reload();
            Assert.AreEqual("2:R", wardrobe.PackCheckpoint);
            for (int car = 0; car < PackBoard.CarCount; car++)
            {
                CollectionAssert.AreEqual(CraftCatalog.PackMaterials(1, car), wardrobe.PackReward(car));
                Assert.IsTrue(wardrobe.ClaimPackStage(car, 1));
                Assert.AreEqual(1, wardrobe.PackCredit(car));
                Assert.IsFalse(wardrobe.ClaimPackStage(car, 1));
            }
            wardrobe.Reload();
            Assert.IsFalse(wardrobe.HasPackInProgress);
            Assert.IsFalse(wardrobe.TryBeginPack());
            Assert.IsFalse(wardrobe.TryBeginBonusPack(wardrobe.PackTicket));
            Assert.AreEqual(balance, wardrobe.Energy);
        }

        [Test]
        public void NewDayRestoresFreeTripsAndRejectsOldVideo()
        {
            void UseFreeTrips()
            {
                for (int i = 0; i < 2; i++)
                {
                    Assert.IsTrue(wardrobe.TryBeginPack());
                    Assert.IsTrue(wardrobe.EndPack(wardrobe.PackTicket));
                }
            }
            void RollDay()
            {
                WardrobeService.WriteRaw(System.Text.RegularExpressions.Regex.Replace(
                    WardrobeService.RawLocal, @"""packDay"":\d+", @"""packDay"":1"));
                wardrobe.Reload();
                Assert.AreEqual(2, wardrobe.PackPlaysLeft);
                Assert.IsFalse(wardrobe.HasPackInProgress);
            }
            UseFreeTrips();
            long previousTicket = wardrobe.PackTicket;
            RollDay();
            Assert.IsFalse(wardrobe.TryBeginBonusPack(previousTicket));
            UseFreeTrips();
            // Simulate a delayed ad from a different date with the same trip number.
            Assert.IsFalse(wardrobe.TryBeginBonusPack(previousTicket - 10));
            Assert.IsTrue(wardrobe.TryBeginBonusPack(wardrobe.PackTicket));
            Assert.IsTrue(wardrobe.EndPack(wardrobe.PackTicket));
            Assert.IsFalse(wardrobe.CanWatchForPack);
            RollDay();
        }

        [Test]
        public void AlarmReviveAddsFiveEvenWithTwoMovesLeft()
        {
            var board = new SortBoard(2, 2, 2, 2);
            board.Load(new[] { new[] {0, 1}, new[] {1, 0} }, 2);
            board.PutAlarm(1, 0, 1);
            Assert.AreEqual(1, board.DisarmAlarmsAndGrantMoves(5));
            Assert.AreEqual(7, board.MoveLimit - board.Steps);
            Assert.AreEqual(-1, board.AlarmLeft(1, 0));
        }

        [Test]
        public void RecoveryArtAndEachFailureCueAreAvailableOffline()
        {
            Assert.IsNotNull(Resources.Load<Sprite>("Defeat/Snowdrop"));
            foreach (string file in new[] {"stuck", "alarm", "pack_stuck"})
            {
                var clip = Resources.Load<AudioClip>("Audio/" + file);
                Assert.IsNotNull(clip);
                Assert.That(clip.length, Is.InRange(1f, 1.6f));
            }
        }
    }
}
#endif
