#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.U2D;

namespace DressSort.Tests.Editor
{
    public sealed class LoadingScreenTests
    {
        [Test]
        public void ZipSpritesAreInThePackedAtlasWithMatchingDimensions()
        {
            // A source PNG or an editor fallback does not guarantee that the first frame can use it.
            var atlas = Resources.Load<SpriteAtlas>(Ui3DKits.AtlasResourcePath);
            Assert.IsNotNull(atlas);
            Check("launch_teeth", LoadingScreenView.BarWidth, LoadingScreenView.BarHeight);
            Check("launch_zip", 40, 40);
            Check("launch_heart", 44, 54);
            Check("launch_bow", 84, 80);

            void Check(string key, int width, int height)
            {
                var sprite = atlas.GetSprite(key);
                Assert.IsNotNull(sprite, key);
                try
                {
                    Assert.AreEqual(width * sprite.rect.height, height * sprite.rect.width, key);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(sprite);
                }
            }
        }

        [Serializable] class Style { public int width, height, bottom; }
        [Serializable] class Element { public Style style; }
        [Serializable] class Layout { public Element barConfig, textConfig; }

        [Test]
        public void NativeAndUnityProgressUseTheSameOpening()
        {
            var file = Path.Combine(Application.dataPath, "..", "Tools", "wechat", "launch-page.json");
            var layout = JsonUtility.FromJson<Layout>(File.ReadAllText(file));
            var bar = layout.barConfig.style;
            var label = layout.textConfig.style;
            Assert.AreEqual(LoadingScreenView.BarWidth, bar.width);
            Assert.AreEqual(LoadingScreenView.BarHeight, bar.height);
            Assert.AreEqual(LoadingScreenView.BarY, bar.bottom + bar.height / 2);
            Assert.AreEqual(LoadingScreenView.TextY, label.bottom + label.height / 2);
        }
    }
}
#endif
