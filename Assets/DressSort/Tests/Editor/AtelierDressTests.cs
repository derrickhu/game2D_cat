#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class AtelierDressTests
    {
        [Test]
        public void AllWearablesHaveOneSkinnedSurfaceAndValidFabricData()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>("Assets/DressSort/Data/GameDatabase.asset");
            var shader = Resources.Load<Shader>("Dress3D/Shaders/AtelierFabric");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            var rig = new HashSet<string>();
            foreach (var bone in Resources.Load<GameObject>("Dress3D/Models/hero_chibi_rig")
                         .GetComponentsInChildren<Transform>(true))
                rig.Add(bone.name);
            int count = 0;
            int sleeved = 0, bare = 0;
            foreach (ItemDef dress in db.items)
            {
                if (dress.slot != ItemSlot.Dress) continue;
                string key = "atelier_" + dress.id;
                var offline = Resources.Load<GameObject>("Dress3D/Models/" + key);
                var pack = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/DressSort/ArtCdn/Dresses/Atelier/" + key + ".fbx");
                Assert.AreNotEqual(offline != null, pack != null, key);
                if (dress == db.defaultDress) Assert.IsNotNull(offline);
                var parts = (offline ?? pack).GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.AreEqual(1, parts.Length, key);
                var mesh = parts[0].sharedMesh;
                Assert.AreEqual(1, mesh.subMeshCount, key);
                var dyes = mesh.colors32;
                Assert.AreEqual(mesh.vertexCount, dyes.Length, key);
                Assert.AreEqual(mesh.vertexCount, mesh.uv.Length, key);
                var fabric = mesh.uv2;
                Assert.AreEqual(mesh.vertexCount, fabric.Length, key);
                bool moves = false;
                var vertices = mesh.vertices;
                // Mesh compression can move zero by a few millionths when
                // the channel includes both signed markers and motion.
                const float uvTolerance = .0001f;
                int left = 0, right = 0;
                const int buttercream = 18;
                bool lemon = dress.id == "lemon_print";
                bool creamSleeve = false, creamPanel = false;
                for (int i = 0; i < fabric.Length; i++)
                {
                    Vector2 data = fabric[i];
                    // Static matte panels use -1. Every nonnegative value
                    // remains a swing weight; reject partial negative weights.
                    bool sleeve = Mathf.Abs(data.y + 1f) < uvTolerance;
                    bool weight = data.y >= -uvTolerance && data.y <= 1f + uvTolerance;
                    bool swatch = data.x >= -uvTolerance && data.x <= (lemon ? buttercream : 17) + uvTolerance &&
                                  Mathf.Abs(data.x - Mathf.Round(data.x)) < uvTolerance;
                    if (!swatch || !(sleeve || weight))
                        Assert.Fail($"{key} has invalid fabric or swing weights at {i}: {data.x:R}, {data.y:R}");
                    if (Mathf.RoundToInt(data.x) == buttercream)
                    {
                        // Separate the yellow cloth from the white collar and bright fruit.
                        Color32 dye = dyes[i];
                        if (dye.r >= 245 && dye.g >= 230 && dye.b >= 160 && dye.b <= 201)
                        {
                            if (sleeve) creamSleeve = true;
                            else creamPanel = true;
                        }
                    }
                    if (sleeve)
                    {
                        if (vertices[i].x < 0) left++;
                        else right++;
                    }
                    moves |= data.y > .8f;
                }
                if (lemon) Assert.IsTrue(creamSleeve && creamPanel, key + " needs pale yellow sleeves and panels");
                bool exposed = PaperDoll3DStage.AtelierShowsUpperArms(dress.id);
                if (exposed)
                {
                    Assert.AreEqual(0, left + right, key + " shows skin through the sleeves");
                    bare++;
                }
                // Capes and the fitted sports sleeve cover the shoulders without matte panels.
                bool coversArms = dress.id.StartsWith("cape_") || dress.id == "camel_cape" ||
                                  dress.id == "snow_coat" || dress.id == "tennis_coral_flame";
                Assert.AreEqual(!exposed && !coversArms, left + right > 0, key + " sleeve/arm mismatch");
                if (left + right > 0)
                {
                    Assert.IsTrue(left > 0 && right > 0, key + " missing a sleeve");
                    sleeved++;
                }
                if (dress.id == "gown_ivory_angel" || dress.id == "ivory_pearl")
                    Assert.Greater(left, 0, key + " needs matte sleeves");
                if (dress.id == "cape_berry_velvet" || dress == db.defaultDress)
                    Assert.IsTrue(moves, key);
                var bones = new HashSet<string>();
                foreach (var b in parts[0].bones)
                {
                    Assert.IsTrue(rig.Contains(b.name), key + " " + b.name);
                    bones.Add(b.name);
                }
                foreach (var panel in new[] {"Skirt.F", "Skirt.B", "Skirt.L", "Skirt.R"})
                    Assert.IsTrue(bones.Contains(panel), key);
                count++;
            }
            Assert.AreEqual(120, count);
            Assert.AreEqual(11, bare);
            Assert.AreEqual(97, sleeved);
        }
    }
}
#endif
