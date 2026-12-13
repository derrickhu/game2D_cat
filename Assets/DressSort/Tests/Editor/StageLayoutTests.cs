#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class StageLayoutTests
    {
        [Test]
        public void TutorialUsesDistinctLocallyAvailableDresses()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var expected = new[] { "cherry_red", "teal_sailor", "honey_bow", "grape_school" };
            for (int i = 1; i <= 2; i++)
            {
                var level = LevelCatalog.Get(db, i);
                for (int c = 0; c < level.columns; c++)
                {
                    var item = level.palette[c];
                    Assert.AreEqual(expected[c], item.id);
                    Assert.IsTrue(item.boardEligible);
                    Assert.IsNotNull(Resources.Load<Sprite>("Dress3D/Board25D/dress_" + item.id));
                }
            }
        }

        [Test]
        public void RapidMovesHaveShortLocalCues()
        {
            foreach (var key in new[] { "clip", "catch", "fold1", "fold2", "fold3", "fold4" })
            {
                var clip = Resources.Load<AudioClip>("Audio/wardrobe_" + key);
                Assert.IsNotNull(clip, key);
                Assert.Less(clip.length, .4f);
            }
        }

        [Test]
        public void AtelierAudioAndPulsePriorities()
        {
            foreach (var key in new[] { "brush", "rail", "pin", "silk", "feather", "sew", "reveal" })
            {
                var cue = Resources.Load<AudioClip>("Audio/atelier_" + key);
                Assert.IsNotNull(cue, key);
                Assert.AreEqual(1, cue.channels);
                Assert.Less(cue.length, .65f);
            }
            var gate = new WxBridge.PulseGate();
            Assert.IsTrue(gate.Accept(WxBridge.Buzz.Light, 0));
            Assert.IsFalse(gate.Accept(WxBridge.Buzz.Light, .105f));
            Assert.IsTrue(gate.Accept(WxBridge.Buzz.Medium, .11f));
            Assert.IsFalse(gate.Accept(WxBridge.Buzz.Heavy, .112f));
            Assert.IsTrue(gate.Accept(WxBridge.Buzz.Heavy, .21f));
            Assert.IsFalse(gate.Accept(WxBridge.Buzz.Light, .45f));
            Assert.IsTrue(gate.Accept(WxBridge.Buzz.Light, .56f));
        }

        [TestCase(2161f)]
        [TestCase(1880f)]
        [TestCase(1968f)]
        [TestCase(1720f)]
        public void LanesAndHandNeverIntersect(float height)
        {
            for (int columns = 3; columns <= 8; ++columns)
            for (int rows = 3; rows <= 10; ++rows)
            {
                var stage = new StageLayout(columns, rows, height);
                float bottom = stage.RailY + StageLayout.PinHeight + stage.Size + (rows - 1) * stage.Step;
                float airGap = height - stage.HoldY - stage.HeldSize * .5f - bottom;
                Assert.GreaterOrEqual(airGap, 140f);
                Assert.GreaterOrEqual(stage.Step, stage.Size);
                Assert.Less(stage.LaneWidth, stage.Pitch);
                Assert.Greater(stage.HeldSize, stage.Size);
                Assert.Greater(stage.HoldY - stage.HeldSize * .5f, StageLayout.DockTop);
            }
        }

        [Test]
        public void DenseBoardUsesSameBoundsForDragAndSwap()
        {
            var stage = new StageLayout(8, 8, 1880);
            Assert.Less(stage.Size, new StageLayout(5, 6, 1880).Size);
            Assert.Greater(stage.Size * .8f, 80f);
            Assert.GreaterOrEqual(stage.Pitch - stage.Size, 14f);
            Assert.GreaterOrEqual(stage.Step, stage.Size);
            for (int i = 0; i < 8; ++i)
            {
                Assert.AreEqual(i, stage.ColumnAt(stage.X(i) - stage.Pitch * .49f));
                Assert.AreEqual(i, stage.ColumnAt(stage.X(i) + stage.Pitch * .49f));
                Assert.AreEqual(i, stage.RowAt((i - .48f) * stage.Step, 8));
                Assert.AreEqual(i, stage.RowAt((i + .48f) * stage.Step, 8));
            }
            Assert.AreEqual(-1, stage.ColumnAt(-520));
            Assert.AreEqual(-1, stage.ColumnAt(520));
            Assert.AreEqual(6, stage.RowAt(7 * stage.Step, 7));
        }
    }
}
#endif
