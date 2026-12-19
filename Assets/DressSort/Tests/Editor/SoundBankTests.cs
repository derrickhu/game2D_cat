#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class SoundBankTests
    {
        [Test]
        public void LocalCuesAreUniquePreloadedAndAudible()
        {
            var files = (string[])typeof(Sfx).GetField("Files", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Assert.AreEqual(Enum.GetValues(typeof(SfxId)).Length, files.Length);
            Assert.AreEqual(files.Length, new HashSet<string>(files).Count);
            Assert.AreEqual(files.Length, Resources.LoadAll<AudioClip>("Audio").Length);
            foreach (string file in files)
            {
                var clip = Resources.Load<AudioClip>("Audio/" + file);
                Assert.IsNotNull(clip, file);
                Assert.IsTrue(clip.preloadAudioData, file);
                Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, clip.loadType, file);
                Assert.AreEqual(1, clip.channels, file);
                Assert.AreEqual(44100, clip.frequency, file);
                var pcm = new float[clip.samples];
                Assert.IsTrue(clip.GetData(pcm, 0), file);
                float peak = 0;
                for (int i = 0; i < pcm.Length; ++i) peak = Mathf.Max(peak, Mathf.Abs(pcm[i]));
                Assert.Greater(peak, .25f, file);
                int first = Array.FindIndex(pcm, x => Mathf.Abs(x) > .01f);
                Assert.Less(first, clip.frequency * .020f, file);
            }
        }

        [Test]
        public void BoardMovesAndColumnCelebrationsHaveDifferentDurationsAndLevels()
        {
            var gain = typeof(Sfx).GetMethod("Gain", BindingFlags.NonPublic | BindingFlags.Static);
            float Level(SfxId id) => (float)gain.Invoke(null, new object[] { id });
            for (int i = 0; i < 4; i++)
            {
                var move = Resources.Load<AudioClip>("Audio/board_move" + (i + 1));
                var finish = Resources.Load<AudioClip>("Audio/board_finish" + (i + 1));
                Assert.Less(move.length, .20f);
                Assert.Greater(finish.length, .75f);
                Assert.Less(finish.length, 1.35f);
                Assert.Greater(Level(SfxId.BoardFinish1 + i), 2f * Level(SfxId.BoardMove1 + i));

                // The extra time must contain audible sound, not just padding.
                var tail = new float[finish.frequency / 5];
                Assert.IsTrue(finish.GetData(tail, finish.frequency * 2 / 5));
                Assert.IsTrue(Array.Exists(tail, x => Mathf.Abs(x) > .025f));
            }
        }

        [Test]
        public void CelebrationBurstsAreAudibleAlongsideTheFanfare()
        {
            var gain = typeof(Sfx).GetMethod("Gain", BindingFlags.NonPublic | BindingFlags.Static);
            float Level(SfxId id) => (float)gain.Invoke(null, new object[] { id });
            float Rms(string file, int startMs, int durationMs)
            {
                var clip = Resources.Load<AudioClip>("Audio/" + file);
                int offset = startMs * clip.frequency / 1000;
                var buffer = new float[durationMs * clip.frequency / 1000];
                Assert.LessOrEqual(offset + buffer.Length, clip.samples, file);
                Assert.IsTrue(clip.GetData(buffer, offset), file);
                float sum = 0;
                foreach (float x in buffer) sum += x * x;
                return Mathf.Sqrt(sum / buffer.Length);
            }
            // Compare the actual opening window, with the player's volume mix.
            float pop = Level(SfxId.Confetti) * Rms("confetti_pop", 0, 150);
            float band = Level(SfxId.Finale) * Rms("level_finale", 560, 150);
            Assert.Greater(pop, band * .75f);
            Assert.Greater(pop, .06f);
            Assert.Greater(Rms("confetti_pop", 240, 220), .01f);
            Assert.Greater(Rms("level_finale", 1060, 300), .035f);
            Assert.Greater(Rms("atelier_reveal", 730, 300), .035f);
        }

        [Test]
        public void CuesFitTheMotionWindows()
        {
            var files = (string[])typeof(Sfx).GetField("Files", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            float Length(SfxId id) => Resources.Load<AudioClip>("Audio/" + files[(int)id]).length;
            Assert.Less(Length(SfxId.Hop), .12f);
            Assert.Less(Length(SfxId.HangerClip), .14f);
            Assert.Less(Length(SfxId.Pack), .25f);
            Assert.Less(Length(SfxId.Seat), .25f);
            Assert.Less(Length(SfxId.Sew), .48f);
            Assert.Less(Length(SfxId.Craft), .15f);
            Assert.Less(Length(SfxId.StageReward), .50f);
            Assert.Greater(Length(SfxId.CarDepart), 1.55f);
        }
    }
}
#endif
