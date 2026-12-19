#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace DressSort.Tests.Editor
{
    public class BoutiqueKittenTests
    {
        [Test]
        public void ModelHasTwoSurfacesAndTheRequiredAnimationChannels()
        {
            var mesh = Resources.Load<Mesh>("Dress3D/Props/Snowdrop");
            var shader = Resources.Load<Shader>("Dress3D/Shaders/Kitten");
            Assert.IsNotNull(mesh);
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            Assert.AreEqual(2, mesh.subMeshCount);
            Assert.Positive(mesh.GetIndexCount(0));
            Assert.Positive(mesh.GetIndexCount(1));
            Assert.AreEqual(mesh.vertexCount, mesh.uv.Length);
            Assert.AreEqual(mesh.vertexCount, mesh.colors32.Length);
            Assert.Less(mesh.vertexCount, 65535);
            var joints = mesh.uv2;
            Assert.AreEqual(mesh.vertexCount, joints.Length);
            var present = new bool[10];
            foreach (var joint in joints)
                present[(int)joint.x] = true;
            Assert.IsTrue(System.Array.TrueForAll(present, x => x));
        }

        [Test]
        public void CoatHasFilteredDetailAndContinuousTaperedTufts()
        {
            var textures = Resources.LoadAll<Texture2D>("Dress3D/Props/Snowdrop");
            Assert.AreEqual(1, textures.Length);
            var grain = textures[0];
            Assert.That(grain.mipmapCount, Is.GreaterThan(1));
            Assert.AreEqual(FilterMode.Trilinear, grain.filterMode);
            Assert.AreEqual(TextureWrapMode.Repeat, grain.wrapMode);
            Assert.IsFalse(grain.isReadable);

            var mesh = Resources.Load<Mesh>("Dress3D/Props/Snowdrop");
            var joints = mesh.uv2;
            var uvs = mesh.uv;
            var colors = mesh.colors32;
            int tufts = 0;
            var indices = mesh.GetTriangles(1);
            for (int i = 0; i < indices.Length; i += 3)
            {
                int root = indices[i];
                if (joints[root].x == 9) continue; // whiskers
                for (int j = 1; j < 3; j++)
                {
                    int other = indices[i+j];
                    if (colors[root].a != colors[other].a || joints[root] != joints[other])
                        Assert.Fail("A tuft crosses a texture phase or a joint");
                }
                if (uvs[root].y == 0 && uvs[indices[i+2]].y > 0 && uvs[indices[i+2]].y < 1)
                    tufts++;
            }
            Assert.Positive(tufts);
        }

        [Test]
        public void NeitherFeetNorFurExtendThroughTheCarpet()
        {
            var mesh = Resources.Load<Mesh>("Dress3D/Props/Snowdrop");
            float lowest = float.MaxValue;
            foreach (var p in mesh.vertices)
            {
                Assert.IsTrue(mesh.bounds.Contains(p), p.ToString());
                lowest = Mathf.Min(lowest, p.y);
            }
            Assert.That(lowest, Is.InRange(0f, .1f));
        }
    }
}
#endif
