#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class StageLayoutTests
    {
        [TestCase(3)]
        [TestCase(6)]
        [TestCase(8)]
        public void ButtonsFitTheTitleAndRestoreOnlyVisibleSolvedColumns(int count)
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var root = new GameObject("Rack", typeof(RectTransform));
            try
            {
                var hud = GameHud.Assemble((RectTransform)root.transform, db);
                var board = new SortBoard(count, 3, count, 40);
                var columns = new int[count][];
                for (int i = 0; i < count; i++) columns[i] = new[] { i, (i + 1) % count, i };
                columns[0] = new[] { 0, 0, 0 };
                columns[count - 1] = new[] { 1, 1, 1 };
                board.SetCovers(new[] { 2 });
                board.Load(columns, 2);
                hud.SyncButtons(board, false);
                hud.SetStageLayout(new StageLayout(count, 5, 1920f));
                UnityEngine.UI.Image Slot(int i) =>
                    hud.topBar.Find("Progress_" + i).GetComponent<UnityEngine.UI.Image>();
                var filled = Slot(0).color;
                var empty = Slot(1).color;
                Assert.AreEqual(new Color32(46, 232, 126, 255), (Color32)filled);
                Assert.AreNotEqual(filled, empty);
                Assert.AreEqual(1, board.SolvedCount);
                var plaque = (RectTransform)hud.topBar.Find("LevelPlaque");
                for (int i = 0; i < GameHud.MaxHangers; i++)
                {
                    var image = Slot(i);
                    Assert.AreEqual(i < count, image.gameObject.activeSelf);
                    if (i >= count) continue;
                    Assert.AreEqual(i == 0 ? filled : empty, image.color);
                    Assert.IsNotNull(image.sprite);
                    Assert.IsFalse(image.raycastTarget);
                    var dot = image.rectTransform;
                    Assert.GreaterOrEqual(dot.sizeDelta.x, 44);
                    Assert.Less(dot.anchoredPosition.y + dot.sizeDelta.y / 2,
                        plaque.anchoredPosition.y - plaque.sizeDelta.y / 2);
                    Assert.AreEqual(-dot.anchoredPosition.x, Slot(count - 1 - i).rectTransform.anchoredPosition.x, .01f);
                    if (i > 0) Assert.Greater(dot.anchoredPosition.x - Slot(i - 1).rectTransform.anchoredPosition.x, dot.sizeDelta.x);
                }
                columns[count - 1] = new[] { 1, 2, 1 };
                board.Load(columns, 2);
                hud.SyncButtons(board, true);
                Assert.AreEqual(empty, Slot(0).color);
                hud.ResetButtons();
                Assert.IsFalse(Slot(0).gameObject.activeSelf);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void LevelWinRibbonHasNoRatingOrBakedStars()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var root = new GameObject("Win", typeof(RectTransform));
            try
            {
                var hud = RewardHud.Assemble((RectTransform)root.transform, db);
                hud.ApplyChrome(true, true, "第 15 关完成！");
                var ribbon = hud.content.Find("Ribbon");
                Assert.IsNotNull(ribbon.Find("Title"));
                foreach (var image in hud.content.GetComponentsInChildren<UnityEngine.UI.Image>(true))
                {
                    Assert.IsFalse(image.name.StartsWith("Star"));
                    if (image.sprite == null) continue;
                    Assert.IsFalse(image.sprite.name.StartsWith("keepsake_banner"));
                    Assert.IsFalse(image.sprite.name.StartsWith("soft_star_icon"));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(3)]
        [TestCase(5)]
        [TestCase(8)]
        public void RailKeepsRoundEndsAndHangersClearOfFirstDress(int columns)
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var root = new GameObject("Rack", typeof(RectTransform));
            try
            {
                var hud = GameHud.Assemble((RectTransform)root.transform, db);
                var stage = new StageLayout(columns, 5, 1920f);
                hud.SetStageLayout(stage);
                var rod = hud.rod;
                Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, rod.type);
                Assert.Greater(rod.sprite.border.x, rod.sprite.rect.height);
                Assert.AreEqual(rod.sprite.border.x, rod.sprite.border.z);
                Assert.AreEqual(rod.sprite.rect.height, rod.rectTransform.sizeDelta.y * rod.pixelsPerUnitMultiplier, .01f);
                for (int c = 0; c < columns; c++)
                {
                    var pin = hud.Hanger(c);
                    Assert.IsTrue(pin.preserveAspect);
                    Assert.IsNotNull(pin.sprite);
                    var rect = pin.rectTransform;
                    Assert.AreEqual(stage.X(c), rect.anchoredPosition.x, .01f);
                    Assert.Less(rect.sizeDelta.x, stage.Pitch);
                    Assert.LessOrEqual(-rect.anchoredPosition.y + rect.sizeDelta.y / 2f,
                        stage.RailY + StageLayout.PinHeight + .01f);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CoverHidesTheEntireLaneAndOpensWithItsBadgesIntact()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var level = LevelCatalog.Get(db, 11);
            var board = new SortBoard(3, 3, 3, 20);
            board.SetCovers(new[] { 0, 1, 0 });
            board.Load(new[] { new[] { 0, 0, 2 }, new[] { 1, 2, 1 }, new[] { 2, 1, 0 } }, 0);
            board.PutAlarm(1, 0, 14);
            var rack = new GameObject("CoveredRack", typeof(RectTransform));
            try
            {
                var hud = GameHud.Assemble((RectTransform)rack.transform, db);
                foreach (var sprite in new[] { hud.tagSprite, hud.bubbleSprite, hud.parcelSprite, hud.coverSprite,
                             hud.keySprite, hud.lockSprite, hud.alarmSprite })
                    Assert.IsNotNull(sprite);
                var view = BoardView.Create(hud.boardRoot);
                view.AttachHud(hud);
                view.Bind(board, level.palette, level.mystery, db.iconCheck);
                var bag = hud.boardRoot.Find("Cover_1").GetComponent<UnityEngine.UI.Image>();
                Assert.AreEqual(UnityEngine.UI.Image.Type.Sliced, bag.type);
                Assert.IsFalse(bag.raycastTarget);
                Assert.AreEqual("1", bag.transform.Find("Tag/Count").GetComponent<UnityEngine.UI.Text>().text);
                Assert.AreEqual(7, rack.GetComponentsInChildren<DrapedDress>().Length);
                Assert.AreEqual(10, rack.GetComponentsInChildren<DrapedDress>(true).Length);
                Assert.IsFalse(board.CanPlay(1));
                board.Play(0);
                view.Refresh();
                Assert.IsFalse(bag.gameObject.activeSelf);
                Assert.AreEqual(10, rack.GetComponentsInChildren<DrapedDress>().Length);
                Assert.IsTrue(board.CanPlay(1));
                Assert.IsTrue(System.Array.Exists(rack.GetComponentsInChildren<UnityEngine.UI.Text>(),
                    t => t.transform.parent.name == "Alarm" && t.text == "13"));
                board.Undo();
                view.Refresh();
                Assert.IsFalse(bag.gameObject.activeSelf, "Opened covers stay open after undo");
            }
            finally { Object.DestroyImmediate(rack); }
        }

        [Test]
        public void CompletedColumnsStayOnTheRackWhenFeedbackIsInterrupted()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var level = LevelCatalog.Get(db, 1);
            var board = new SortBoard(3, 3, 3, 20);
            board.Load(new[] { new[] { 0, 0, 0 }, new[] { 1, 1, 1 }, new[] { 2, 2, 3 } }, 2);
            var rack = new GameObject("TestRack", typeof(RectTransform));
            try
            {
                var view = BoardView.Create(rack.transform);
                view.Bind(board, level.palette, level.mystery, db.iconCheck);
                var dresses = rack.GetComponentsInChildren<DrapedDress>();
                Assert.AreEqual(10, dresses.Length, "Nine on the rack plus the hand");
                var homes = System.Array.ConvertAll(dresses, dress => dress.rectTransform.anchoredPosition);
                view.DebugTriggerColumnClearFx(0);
                view.DebugTriggerColumnClearFx(1);
                var glints = rack.GetComponentsInChildren<HemShimmer>();
                Assert.AreEqual(2, glints.Length);
                foreach (var glint in glints)
                {
                    Assert.IsNotNull(glint.sprite);
                    Assert.IsFalse(glint.raycastTarget);
                }
                Assert.IsFalse(view.Busy);
                Assert.IsFalse(board.CanPlay(0));
                Assert.IsTrue(board.CanPlay(2));
                view.PickMode = true;
                Assert.IsEmpty(rack.GetComponentsInChildren<HemShimmer>());
                view.PickMode = false;
                CollectionAssert.AreEquivalent(glints, rack.GetComponentsInChildren<HemShimmer>());
                for (int i = 0; i < dresses.Length; i++)
                {
                    Assert.IsTrue(dresses[i].isActiveAndEnabled);
                    Assert.AreEqual(homes[i], dresses[i].rectTransform.anchoredPosition);
                    Assert.AreEqual(Vector3.one, dresses[i].rectTransform.localScale);
                }
                view.Refresh();
                Assert.AreEqual(10, rack.GetComponentsInChildren<DrapedDress>().Length);
                CollectionAssert.AreEquivalent(glints, rack.GetComponentsInChildren<HemShimmer>());
                Assert.AreEqual(0, board.Steps);
            }
            finally { Object.DestroyImmediate(rack); }
        }

        [Test]
        public void RestoredColumnsKeepTheirOwnShimmerUntilUnsolved()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var level = LevelCatalog.Get(db, 11);
            var board = new SortBoard(5, 3, 5, 20);
            board.Load(new[] { new[] { 0, 0, 0 }, new[] { 1, 1, 1 }, new[] { 2, 2, 2 },
                new[] { 3, 3, 3 }, new[] { 4, 4, 5 } }, 4);
            var rack = new GameObject("RestoredRack", typeof(RectTransform));
            try
            {
                var view = BoardView.Create(rack.transform);
                view.Bind(board, level.palette, level.mystery, db.iconCheck);
                var lights = rack.GetComponentsInChildren<HemShimmer>();
                Assert.AreEqual(4, lights.Length);
                board.Swap(0, 1);
                view.Refresh();
                Assert.AreEqual(3, rack.GetComponentsInChildren<HemShimmer>().Length);
                Assert.IsFalse(board.IsColumnSolved(0));
                board.Undo();
                view.Refresh();
                CollectionAssert.AreEquivalent(lights, rack.GetComponentsInChildren<HemShimmer>());
                Assert.AreEqual(4, rack.GetComponentsInChildren<HemShimmer>(true).Length);
                Assert.IsFalse(view.Busy);
            }
            finally { Object.DestroyImmediate(rack); }
        }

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
                    Assert.AreSame(Resources.Load<Texture2D>("BoardDresses"), item.ResolveIcon().texture);
                }
            }
        }

        [Test]
        public void MainLevelsUseDistinctStableDressCuts()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var sheet = Resources.Load<Texture2D>("BoardDresses");
            Assert.IsNotNull(sheet);
            var seen = new System.Collections.Generic.Dictionary<string, Sprite>();
            for (int i = 1; i <= LevelCatalog.Count; ++i)
            {
                var items = LevelCatalog.Get(db, i).palette;
                var sprites = BoardDresses.ForLevel(items);
                Assert.IsNotNull(sprites, "Missing board art for level " + i);
                Assert.AreEqual(items.Count, sprites.Length);
                for (int k = 0; k < sprites.Length; k++)
                {
                    var sp = sprites[k];
                    string id = items[k].id;
                    if (seen.TryGetValue(id, out var previous))
                    {
                        Assert.AreSame(previous, sp, id);
                        continue;
                    }
                    Assert.AreSame(sheet, sp.texture, id);
                    Assert.AreEqual("BoardDress_" + id, sp.name);
                    Assert.That(sp.pivot.y / sp.rect.height, Is.InRange(.4f, .7f), id);
                    foreach (var other in seen.Values)
                        Assert.IsFalse(other.rect.Overlaps(sp.rect), id);
                    seen.Add(id, sp);
                }
            }
            Assert.AreEqual(96, seen.Count);
            Assert.IsNull(BoardDresses.ForLevel(new ItemDef[] { db.Find("teal_sailor"), null }),
                "An incomplete palette must not produce a partial rack.");
        }

        [Test]
        public void WardrobeUsesMatchingLocalArtForEveryVariant()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var atlas = Resources.Load<Texture2D>("WardrobeIcons");
            var board = Resources.Load<Texture2D>("BoardDresses");
            Assert.IsNotNull(atlas);
            Assert.AreEqual(1, atlas.mipmapCount);
            var seen = new System.Collections.Generic.List<Sprite>();
            var target = new GameObject("Icon", typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            try
            {
                var tint = new Color(.8f, .7f, .9f, .6f);
                int hair = 0, wings = 0, shared = 0;
                foreach (var item in db.items)
                {
                    if (!item || item == db.mysteryItem) continue;
                    var icon = WardrobeIcons.Find(item.id);
                    Assert.IsNotNull(icon, item.id);
                    Assert.IsTrue(icon.name.EndsWith("_" + item.id), item.id);
                    if (item.slot == ItemSlot.Hair) hair++;
                    if (item.slot == ItemSlot.Wings) wings++;
                    if (icon.texture == board)
                    {
                        Assert.AreEqual(ItemSlot.Dress, item.slot);
                        shared++;
                    }
                    else Assert.AreSame(atlas, icon.texture, item.id);
                    foreach (var other in seen)
                        if (icon.texture == other.texture) Assert.IsFalse(other.rect.Overlaps(icon.rect), item.id);
                    seen.Add(icon);
                    WardrobeStyleCatalog.BindItemIconZeroFlash(target, item, tint);
                    Assert.AreSame(icon, target.sprite, item.id);
                    Assert.AreEqual(tint, target.color);
                    Assert.AreSame(icon, item.ResolveIcon(), item.id);
                }
                Assert.AreEqual(240, seen.Count);
                Assert.AreEqual(84, hair);
                Assert.AreEqual(36, wings);
                Assert.AreEqual(96, shared);
                Assert.IsNull(WardrobeIcons.Find("missing_for_test"));
                Assert.IsNull(WardrobeIcons.Find(null));
            }
            finally { Object.DestroyImmediate(target.gameObject); }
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
                if (key == "reveal")
                {
                    // The finished outfit has its own sustained fanfare.
                    Assert.Greater(cue.length, 1.2f);
                    Assert.Less(cue.length, 2.2f);
                }
                else Assert.Less(cue.length, .65f);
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
