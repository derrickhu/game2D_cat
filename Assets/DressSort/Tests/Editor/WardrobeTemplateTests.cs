#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class WardrobeTemplateTests
    {
        // In the front projection each side must have two peaks separated
        // by a notch. A single oversized bun can pass a bounds check.
        static void CheckPairedKnots(Vector3[] vertices, int side)
        {
            float ear = 0f, notch = 0f, crown = 0f;
            foreach (Vector3 p in vertices)
            {
                var offset = new Vector2(side * p.x, p.z - 1.143f);
                if (offset.x <= 0f || offset.y <= 0f) continue;
                float angle = Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
                if (angle >= 10 && angle <= 22) ear = Mathf.Max(ear, offset.magnitude);
                if (angle >= 34 && angle <= 38) notch = Mathf.Max(notch, offset.magnitude);
                if (angle >= 46 && angle <= 58) crown = Mathf.Max(crown, offset.magnitude);
            }
            Assert.That(notch, Is.GreaterThan(.30f), $"Missing hair between knots on side {side}");
            Assert.That(Mathf.Min(ear, crown), Is.GreaterThan(Mathf.Max(.395f, notch + .02f)),
                $"Expected separate ear and crown knots on side {side}, got {ear:F3}/{notch:F3}/{crown:F3}");
        }

        // Z-up, in the same bind space as the source FBX. Check the shell,
        // excluding the collapsed lining triangles inside the scalp.
        static void CheckHairProfile(string id, Mesh mesh, List<Vector3> rest, Vector3[] vertices)
        {
            var uv = mesh.uv;
            var indices = mesh.triangles;
            float frontTop = 0f;
            int folded = 0, facialSamples = 0;
            float faceDrift = 0f;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                if (uv[a].y < .375f) continue;
                Vector3 before = Vector3.Cross(rest[b] - rest[a], rest[c] - rest[a]);
                Vector3 after = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
                if (before.sqrMagnitude > 1e-12f && Vector3.Dot(before, after) <= 0f) ++folded;
            }
            Assert.Zero(folded, id);
            for (int i = 0; i < rest.Count; i++)
            {
                // Sample the front of the head, not the tip of the ponytail.
                Vector3 p = vertices[i];
                // The rig supplies the neck. A second post in the head mesh
                // below the chin cuts through every thin, raised collar.
                if (Mathf.Abs(p.x) < .058f && p.y < -.075f && p.z > .72f && p.z < .805f)
                    Assert.Fail($"{id} enters the front neckline at {p:F4}");
                if (p.y < -.125f && Mathf.Abs(p.x) < .15f) frontTop = Mathf.Max(frontTop, p.z);
                Vector3 r = rest[i];
                // Only the lower left tile carries the face. On the right,
                // the swatches can share vertices with the inside of the bangs.
                if (uv[i].y < .375f && uv[i].x < .5f && r.y < -.17f && Mathf.Abs(r.x) < .195f && r.z < 1.18f)
                {
                    ++facialSamples;
                    faceDrift = Mathf.Max(faceDrift, Vector3.Distance(r, p));
                }
            }
            Assert.Greater(facialSamples, 0, id);
            Assert.Less(faceDrift, .0001f, id + " face");
            Bounds bnd = mesh.bounds;
            switch (id)
            {
                case "head_high_pony":
                    Assert.That(frontTop, Is.InRange(1.44f, 1.51f));
                    Assert.Greater(bnd.max.z, 1.56f, "High arch above the tie");
                    var pony = mesh.boneWeights;
                    bool freeEnd = false;
                    for (int i = 0; i < vertices.Length; ++i)
                        if (Mathf.Abs(vertices[i].x) > .396f && vertices[i].z < 1.06f && pony[i].weight1 > .1f)
                            freeEnd = true;
                    Assert.IsTrue(freeEnd, "The mobile tail should extend past the cheek");
                    break;
                case "head_twin_tails":
                    Assert.That(bnd.size.x, Is.InRange(.93f, 1.05f));
                    var weights = mesh.boneWeights;
                    bool left = false, right = false;
                    for (int i = 0; i < vertices.Length; ++i)
                    {
                        if (vertices[i].z >= .80f || weights[i].weight1 < .1f) continue;
                        left |= vertices[i].x < -.28f;
                        right |= vertices[i].x > .28f;
                    }
                    Assert.IsTrue(left && right, "Both curls must follow the secondary hair bones");
                    break;
                case "head_double_buns":
                    Assert.That(bnd.size.x, Is.InRange(.89f, .96f));
                    Assert.Greater(bnd.min.z, .79f, "No long bob below the cheeks");
                    break;
                case "head_oriental_buns":
                    CheckPairedKnots(vertices, -1);
                    CheckPairedKnots(vertices, 1);
                    Assert.That(bnd.size.x, Is.InRange(.76f, .82f));
                    break;
                case "head_french_bob": Assert.That(bnd.min.z, Is.InRange(.74f, .80f)); break;
                case "head_maple_beret":
                    Assert.That(bnd.min.z, Is.InRange(.79f, .84f));
                    Assert.That(bnd.max.z, Is.InRange(1.63f, 1.70f));
                    foreach (var p in vertices)
                        if (p.z > 1.56f) Assert.Less(Mathf.Abs(p.x), .22f, "Knot must sit at the crown");
                    break;
            }
        }

        [Test]
        public void ChignonRetainsOwnedIdsAndMatchesCardsAndDyes()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var colors = new[] { "香槟", "栗棕", "玫红", "冰蓝", "雾紫", "湖青", "墨蓝" };
            var keys = new[] { "hair_beret_apricot", "hair_maple_beret", "hair_beret_sakura",
                "hair_beret_blue", "hair_beret_lilac", "hair_beret_mint", "hair_beret_ink" };
            var recipes = new[] { "0200", "1102", "4000", "0050", "1030", "0120", "0013" };
            var cards = new HashSet<Rect>();
            var dyes = new HashSet<Color>();
            for (int i = 0; i < keys.Length; ++i)
            {
                var item = WardrobeStyleCatalog.FindHairItem(db, "head_maple_beret", i);
                Assert.AreEqual(keys[i], item.id);
                Assert.AreEqual("珠花盘发 · " + colors[i], WardrobeStyleCatalog.ItemName(item));
                Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye(item.id, out var dye));
                Assert.IsFalse(dye.useOriginalTex);
                Assert.IsTrue(dyes.Add(dye.dyeMain));
                Assert.IsTrue(cards.Add(WardrobeIcons.Find(item.id).rect));
                var need = CraftCatalog.RecipeOf(item.id);
                for (int j = 0; j < 4; ++j)
                    Assert.AreEqual(recipes[i][j] - '0', need[(int)CraftMat.DyeRed + j], item.id);
            }
        }

        [Test]
        public void WingSkinsUseIndependentSwatchesAndStudioMeshes()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var occupied = new HashSet<string>();
            foreach (var item in db.ItemsInSlot(ItemSlot.Wings))
            {
                Assert.IsTrue(WardrobeStyleCatalog.TryGetWingVisual(item.id, out var skin));
                Assert.That(skin.paletteRow, Is.InRange(0, 2));
                Assert.IsTrue(occupied.Add(skin.wingModelId + "/" + skin.paletteRow), item.id);
                Assert.AreEqual("wings_wave2_a", ArtPackLoader.WingPack(skin.wingModelId));
                Texture2D palette = skin.isArtCdn
                    ? AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/DressSort/ArtCdn/Wings/{skin.wingModelId}/{skin.wingModelId}_albedo.png")
                    : Resources.Load<Texture2D>("Dress3D/Textures/" + skin.wingModelId);
                Assert.IsNotNull(palette, item.id);
                Assert.AreEqual(128, palette.height, item.id);
            }
            Assert.AreEqual(36, occupied.Count);
            for (int i = 0; i < StudioCatalog.Count; ++i)
            {
                if (!StudioCatalog.Wing(i)) continue;
                string id = StudioCatalog.Id(i);
                Assert.IsTrue(WardrobeStyleCatalog.TryGetWingVisual(id, out var skin));
                Assert.IsTrue(skin.isArtCdn);
                Assert.AreEqual("wing_" + id, skin.wingModelId);
                Assert.AreEqual(0, skin.paletteRow);
                Assert.AreEqual("wings_wave2_b", ArtPackLoader.WingPack(skin.wingModelId));
                string path = $"Assets/DressSort/ArtCdn/Wings/{skin.wingModelId}/{skin.wingModelId}";
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".fbx");
                Assert.IsNotNull(go, id);
                var parts = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.AreEqual(1, parts.Length, id);
                var mesh = parts[0].sharedMesh;
                Assert.AreEqual(1, mesh.subMeshCount, id);
                Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length, id);
                Assert.AreEqual(mesh.vertexCount, mesh.uv3.Length, id);
                var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_albedo.png");
                Assert.IsNotNull(palette, id);
                Assert.AreEqual(32, palette.height, id);
                var used = new HashSet<string>();
                foreach (var weight in mesh.boneWeights)
                    used.Add(parts[0].bones[weight.boneIndex0].name);
                CollectionAssert.IsSubsetOf(new[] { "Wing.L", "Wing.R", "Chest" }, used, id);
            }
        }

        [Test]
        public void StarterRemainsOfflineAndLongHairIsOnlyInItsOwnPack()
        {
            Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye("hair_apricot", out var starter));
            Assert.IsFalse(starter.isArtCdn);
            Assert.IsNotNull(Resources.Load<GameObject>("Dress3D/Models/" + starter.headModelId));
            Assert.IsNotNull(Resources.Load<Texture2D>("Dress3D/Textures/" + starter.headModelId));

            const string id = "hair_milktea_long";
            Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye(id, out var hair));
            Assert.IsTrue(hair.isArtCdn && hair.useOriginalTex);
            Assert.AreEqual(id, hair.packId);
            Assert.IsNull(Resources.Load<GameObject>("Dress3D/Models/" + id));
            Assert.IsNull(Resources.Load<Texture2D>("Dress3D/Textures/" + id));
            Assert.IsNull(Resources.Load<Texture2D>("Dress3D/Textures/expr_" + id));
            string path = ArtPackLoader.ArtCdnRoot + "Heads/" + id + "/" + id;
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<GameObject>(path + ".fbx"));
            Assert.AreEqual(2048, AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_albedo.png").width);
            Assert.AreEqual(1024, AssetDatabase.LoadAssetAtPath<Texture2D>(path + "_expr.png").width);
        }

        [TestCase("head_flower_crown")]
        [TestCase("head_french_bob")]
        public void HairTrimsStayBoundToTheHeadAndOutsideTheExpressionAtlas(string style)
        {
            string path = ArtPackLoader.ArtCdnRoot + "Heads/" + style + "/" + style + ".fbx";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var part = model.GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = part.sharedMesh;
            var face = mesh.uv2;
            var weights = mesh.boneWeights;
            var pos = mesh.vertices;
            int front = 0, back = 0;
            for (int i = 0; i < face.Length; ++i)
            {
                if (face[i].x >= -.5f) continue;
                Assert.AreEqual("Head", part.bones[weights[i].boneIndex0].name);
                if (pos[i].y < -.1f) ++front;
                if (pos[i].y > .1f) ++back;
            }
            Assert.Positive(front);
            if (style == "head_flower_crown") Assert.Positive(back);
        }

        [Test]
        public void DyesShareRiggedTemplatesWithIndependentFinishAndFaceChannels()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var shader = Resources.Load<Shader>("Dress3D/Shaders/DressComicToon");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            Assert.IsTrue(shader.FindPropertyIndex("_WingFinish") >= 0);
            var models = new Dictionary<string, int>();
            foreach (var item in db.items)
            {
                bool hair = item.slot == ItemSlot.Hair;
                if (!hair && item.slot != ItemSlot.Wings) continue;
                string id;
                bool remote;
                if (hair)
                {
                    Assert.IsTrue(WardrobeStyleCatalog.TryGetHairDye(item.id, out var hv), item.id);
                    id = hv.headModelId;
                    remote = hv.isArtCdn;
                }
                else
                {
                    Assert.IsTrue(WardrobeStyleCatalog.TryGetWingVisual(item.id, out var wv), item.id);
                    id = wv.wingModelId;
                    remote = wv.isArtCdn;
                }
                if (models.ContainsKey(id)) { models[id]++; continue; }
                models.Add(id, 1);
                string dir = hair ? "Heads" : "Wings";
                var template = remote
                    ? AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/DressSort/ArtCdn/{dir}/{id}/{id}.fbx")
                    : Resources.Load<GameObject>("Dress3D/Models/" + id);
                Assert.IsNotNull(template, id);
                var parts = template.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.AreEqual(1, parts.Length, id);
                var mesh = parts[0].sharedMesh;
                Assert.AreEqual(1, mesh.subMeshCount, id);
                Assert.AreEqual(mesh.vertexCount, mesh.boneWeights.Length, id);
                Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length, id);
                if (hair) Assert.AreEqual(mesh.vertexCount, mesh.uv2.Length, id);
                var rest = new List<Vector3>();
                mesh.GetUVs(2, rest);
                Assert.AreEqual(mesh.vertexCount, rest.Count, id);
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                float maxShift = 0f;
                bool valid = true;
                for (int i = 0; i < rest.Count; i++)
                {
                    maxShift = Mathf.Max(maxShift, Vector3.Distance(vertices[i], rest[i]));
                    valid &= rest[i].z > .05f && normals[i].sqrMagnitude > .9f;
                    // Long locks must pass beneath the central clasp at rest.
                    if (hair && rest[i].z < .76f && Mathf.Abs(rest[i].x) < .19f)
                        valid &= vertices[i].y < .212f;
                    if (id == "wing_cloud_rainbow" && rest[i].z > 1.04f)
                        valid &= vertices[i].y > .33f; // Arch is built into the FBX.
                }
                Assert.IsTrue(valid, id);
                Assert.Less(maxShift, .20f, id);
                if (hair && remote) CheckHairProfile(id, mesh, rest, vertices);
            }
            Assert.AreEqual(24, models.Count);
            foreach (var pair in models)
                Assert.AreEqual(pair.Key.StartsWith("wing_") ? 3 : 7, pair.Value, pair.Key);
        }
    }
}
#endif
