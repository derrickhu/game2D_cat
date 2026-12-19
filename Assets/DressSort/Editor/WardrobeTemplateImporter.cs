using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DressSort.EditorTools
{
    public class WardrobeTemplateImporter : AssetPostprocessor
    {
        // The original FBXs stay shared by every dye. Work in their Z-up bind pose,
        // before the rig animates. UV0 is the atlas, UV1 carries facial expressions.
        public override uint GetVersion() => 13;

        // Run before Dress3DAssetImporter bakes outline normals. Keeping this
        // version separate avoids invalidating the texture import pipeline.
        public override int GetPostprocessOrder() => -10;

        void OnPostprocessModel(GameObject root)
        {
            if (!Dress3DAssetImporter.IsRiggedModelPath(assetPath)) return;
            string id = Path.GetFileNameWithoutExtension(assetPath);
            bool hair = id.StartsWith("hair_", StringComparison.Ordinal) || id.StartsWith("head_", StringComparison.Ordinal);
            if (!hair && !id.StartsWith("wing_", StringComparison.Ordinal)) return;
            var processed = new HashSet<Mesh>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh && processed.Add(smr.sharedMesh))
                    FinishTemplate(smr, id, hair);
            }
        }

        static float Fade(float a, float b, float x) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, x));

        // The face graft and the inner lining share the same FBX as the wig.
        // graft_heads_faceplate.py reserves the upper 640 rows for the wig.
        // Select by bind position so a split at an atlas seam moves as one point.
        static HashSet<Vector3> WigPositions(Mesh mesh, Vector3[] rest)
        {
            var uv = mesh.uv;
            var shell = new HashSet<Vector3>();
            for (int i = 0; i < uv.Length; ++i)
                if (uv[i].y >= .375f) shell.Add(rest[i]);
            return shell;
        }

        static Vector3 ShapeHair(Vector3 p, string id, bool wig)
        {
            // The swept styles are sculpted to fit the common face directly.
            // Never warp their bangs, hair ties or pins in a second pass.
            if (id == "head_twin_tails" || id == "head_oriental_buns" ||
                id == "head_double_buns" || id == "head_high_pony" || id == "head_maple_beret")
                return p;

            // The original long-wave head has a moulded neck post, in front of
            // the rig's own neck. Tuck it under the jaw before skinning. Keep the
            // side curls and hair behind the shoulders outside the footprint.
            if (id == "hair_milktea_long" && p.z > .70f && p.z < .837f && p.y < -.05f)
            {
                float post = Fade(.70f, .731f, p.z) * Fade(.103f, .062f, Mathf.Abs(p.x))
                           * Fade(-.05f, -.075f, p.y);
                float depth = .837f - p.z;
                p.z += post * depth * .86f;
            }
            // The inward fold of this bow's hanging lining can also slide
            // in front of the neck when the head tilts. Keep it behind the collar.
            if (id == "head_princess_bow" && p.z < .84f && p.y < 0f)
            {
                float overlap = Fade(.14f, .068f, Mathf.Abs(p.x)) * Fade(.84f, .806f, p.z)
                              * Fade(.68f, .72f, p.z);
                p.y += overlap * Mathf.Max(0f, -.025f - p.y) * .81f;
            }
            if (wig && id == "head_french_bob")
            {
                float temple = Fade(.17f, .305f, Mathf.Abs(p.x));
                float crop = Fade(1.01f, .62f, p.z);
                float sweep = Fade(-.155f, -.28f, p.y) * Fade(1.035f, 1.15f, p.z)
                            * Fade(1.39f, 1.23f, p.z) * Fade(.178f, .06f, Mathf.Abs(p.x));
                p.x -= .036f * sweep + Mathf.Sign(p.x) * .042f * temple * crop;
                p.y -= .010f * sweep;
                p.z += .093f * crop + sweep * (.022f - .160f * p.x);
            }
            float x = Mathf.Abs(p.x);
            // Keep the face, ears and neckline fixed. Shape broad locks on the
            // outside of the cap and give the long hair a slight outward turn.
            float r = Mathf.Sqrt(p.x * p.x + p.y * p.y);
            float outside = Fade(.245f, .32f, r);
            float back = Fade(.025f, .19f, p.y);
            float cap = Fade(1.20f, 1.33f, p.z) * (1f - Fade(1.365f, 1.49f, p.z));
            float weight = outside * Mathf.Max(back, cap);
            float angle = Mathf.Atan2(p.x, -p.y);
            float curve = angle + .083f * Mathf.Sin(10f * p.z + 2f * angle)
                        + .16f * Mathf.Sin(3f * angle + 3.2f * p.z)
                        + .085f * Mathf.Sin(5f * angle - 4f * p.z);
            float ridge = .0027f * Mathf.Cos(13f * curve) + .0014f * Mathf.Sin(21f * curve);
            float flare = Fade(.84f, .53f, p.z) * back;
            p.x *= 1f + weight * (ridge * 3f + .054f * flare);
            p.y += weight * (ridge * p.y * 3f + .009f * back + .006f * flare);
            // Curve the lower locks in towards the nape, then out again at
            // the ends. Bound the depth behind the spine without flattening
            // the side curls or moving the front of the head.
            float nape = Fade(1.12f, .766f, p.z) * Fade(.365f, .194f, x);
            float excess = Mathf.Max(0f, p.y - .130f);
            p.y -= .78f * nape * excess * excess / (excess + .016f);
            return p;
        }

        static void FinishTemplate(SkinnedMeshRenderer renderer, string id, bool hair)
        {
            Mesh mesh = renderer.sharedMesh;
            var rest = mesh.vertices;
            mesh.SetUVs(2, rest);
            // Hand-built wings already include the arch and chest mount.
            // Another warp here would pull the raised trim away from the shell.
            if (!hair)
            {
                var wingBounds = renderer.localBounds;
                wingBounds.Expand(.40f);
                renderer.localBounds = wingBounds;
                return;
            }
            var normals = mesh.normals;
            var shell = id.StartsWith("head_", StringComparison.Ordinal) ? WigPositions(mesh, rest) : null;
            var shaped = new Vector3[rest.Length];
            for (int i = 0; i < rest.Length; i++)
            {
                Vector3 p = rest[i];
                bool wig = shell != null && shell.Contains(p);
                shaped[i] = ShapeHair(p, id, wig);
                // Inverse-transpose the authored normals, including split UV seams.
                const float eps = .0005f;
                Vector3 Axis(Vector3 dir) => (ShapeHair(p + dir * eps, id, wig)
                                            - ShapeHair(p - dir * eps, id, wig)) / (2f * eps);
                Vector3 u = Axis(Vector3.right), v = Axis(Vector3.up), w = Axis(Vector3.forward);
                Vector3 n = normals[i];
                normals[i] = (n.x * Vector3.Cross(v, w) + n.y * Vector3.Cross(w, u) + n.z * Vector3.Cross(u, v)).normalized;
            }
            mesh.vertices = shaped;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            Bounds bounds = renderer.localBounds;
            bounds.Expand(.40f);
            renderer.localBounds = bounds;
        }
    }
}
