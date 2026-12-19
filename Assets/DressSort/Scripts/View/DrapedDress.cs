using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    // Front projection of a pleated half-bell. The yoke remains rigid while
    // angular momentum travels from waist to hip, fold and hem.
    public sealed class DrapedDress : Image
    {
        const int Segments = 12, Rows = 5;
        const float ShadowOffset = -5;
        static readonly Color32 Shade = new Color32(23, 31, 76, 74);

        struct Ring
        {
            public Vector3 p, v;

            public void Step(Vector3 target, float dt, float stiffness, float damping)
            {
                v += (stiffness * (target - p) - damping * v) * dt;
                p += v * dt;
            }
        }

        Ring hip, fold, hem;
        Vector3 drive;
        Sprite moving;
        float hold, waist;
        bool breezing;

        void BindFabric()
        {
            if (moving != sprite)
            {
                moving = sprite;
                waist = 1f - moving.pivot.y / moving.rect.height;
            }
        }

        // The quiet loop only needs a sampled pose, not a spring simulation
        // for every garment on an almost-full board.
        internal void Breeze(float swing, float lift)
        {
            BindFabric();
            breezing = true;
            hem.p = new Vector3(swing, lift, -.52f * swing);
            fold.p = hem.p * .68f;
            hip.p = hem.p * .35f;
            SetVerticesDirty();
        }

        internal void Pull(float swing, float lift, float twist)
        {
            BindFabric();
            breezing = false;
            drive = new Vector3(Mathf.Clamp(swing, -1, 1), Mathf.Clamp(lift, -.7f, 1), Mathf.Clamp(twist, -1, 1));
            hold = .05f;
        }

        internal void Rest()
        {
            hip = fold = hem = default;
            drive = Vector3.zero;
            moving = null;
            breezing = false;
            hold = 0;
            SetVerticesDirty();
        }

        // Only the pieces currently receiving input or settling are ticked.
        internal bool Step(float dt)
        {
            if (!isActiveAndEnabled || moving != sprite)
            {
                Rest();
                return false;
            }
            if (dt <= 0) return true;
            dt = Mathf.Min(.06f, dt);
            int n = Mathf.CeilToInt(dt * 150);
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                hold -= h;
                if (hold < 0) drive = Vector3.zero;
                hip.Step(drive, h, 1550, 56);
                fold.Step(hip.p, h, 950, 35);
                hem.Step(fold.p, h, 485, 18.5f);
            }
            if (hold < -.15f && hip.p.sqrMagnitude + fold.p.sqrMagnitude +
                hem.p.sqrMagnitude + hem.v.sqrMagnitude * .001f < .00008f)
            {
                Rest();
                return false;
            }
            SetVerticesDirty();
            return true;
        }

        // Reuse indexed geometry for the soft contact shadow. A resting dress
        // needs only eight vertices; the active mesh stays below 160 incl. shadow.
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            base.OnPopulateMesh(vh);
            if (vh.currentVertCount != 4) return;
            UIVertex bl = default, tr = default;
            vh.PopulateUIVertex(ref bl, 0);
            vh.PopulateUIVertex(ref tr, 2);
            float w = tr.position.x - bl.position.x, h = tr.position.y - bl.position.y;
            if (w <= 0 || h <= 0) return;
            Color32 shadow = Shade;
            shadow.a = (byte)(shadow.a * bl.color.a / 255);
            if (moving == null || moving != sprite)
            {
                // The original indices draw the shadow first, then the garment.
                for (int i = 0; i < 4; i++)
                {
                    var v = bl;
                    vh.PopulateUIVertex(ref v, i);
                    vh.AddVert(v);
                    v.position.y += ShadowOffset;
                    v.color = shadow;
                    vh.SetUIVertex(v, i);
                }
                vh.AddTriangle(4, 5, 6);
                vh.AddTriangle(6, 7, 4);
                return;
            }
            vh.Clear();
            var belt = new Vector3((bl.position.x + tr.position.x) * .5f, tr.position.y - waist * h, 0);
            // Reuse the bell projection with a coarser grid during the small
            // sustained motion. 40 vertices including shadow instead of 156.
            int segments = breezing ? Segments / 3 : Segments;
            int rows = breezing ? 3 : Rows;
            int stride = segments + 1;
            int count = stride * (rows + 1);
            for (int row = 0; row <= rows; row++)
            {
                float t = Mathf.Max(0, (row - 1f) / (rows - 1));
                float v = row == 0 ? 0 : waist + (1 - waist) * t;
                Vector3 state = t < 1f/3 ? hip.p * (t * 3) : t < 2f/3 ?
                    Vector3.Lerp(hip.p, fold.p, t * 3 - 1) : Vector3.Lerp(fold.p, hem.p, t * 3 - 2);
                float swing = state.x * .21f * t, turn = state.z * .25f * t, flare = state.y * t;
                float radius = w * (.27f + .23f * t);
                var rotate = Quaternion.Euler(-8 * flare, turn * Mathf.Rad2Deg, swing * Mathf.Rad2Deg);
                for (int i = 0; i <= segments; i++)
                {
                    var col = Columns[breezing ? i * 3 : i];
                    float u = col.u;
                    float depth = -radius * (col.arc + (.04f + .067f * t) * col.ridge);
                    Vector3 p = rotate * new Vector3(u * w * .5f * (1 + .09f * flare),
                        (waist - v) * h + h * flare * (.034f + .048f * u * u + .013f * col.ridge), depth);
                    p.x -= turn * radius * .36f;
                    p.y -= swing * w * .21f * u;
                    p.z = 0; // Orthographic projection back into the UI plane.
                    var vertex = bl;
                    vertex.position = belt + p;
                    vertex.uv0 = new Vector2(Mathf.Lerp(bl.uv0.x, tr.uv0.x, .5f + .5f * u),
                        Mathf.Lerp(tr.uv0.y, bl.uv0.y, v));
                    vertex.color = shadow;
                    vertex.position.y += ShadowOffset;
                    vh.AddVert(vertex);
                }
            }
            for (int i = 0; i < count; i++)
            {
                UIVertex face = default;
                vh.PopulateUIVertex(ref face, i);
                face.position.y -= ShadowOffset;
                face.color = bl.color;
                vh.AddVert(face);
            }
            for (int layer = 0; layer <= count; layer += count)
                for (int row = 1; row <= rows; row++)
                    for (int col = 1; col <= segments; col++)
                    {
                        int j = row * stride + col + layer;
                        vh.AddTriangle(j - stride - 1, j - stride, j);
                        vh.AddTriangle(j - stride - 1, j, j - 1);
                    }
        }

        struct Column { public float u, arc, ridge; }
        static readonly Column[] Columns = MakeColumns();
        static Column[] MakeColumns()
        {
            var cols = new Column[Segments + 1];
            for (int i = 0; i <= Segments; i++)
            {
                float a = (i / (float)Segments - .5f) * 2.42f;
                cols[i] = new Column { u = Mathf.Sin(a) / Mathf.Sin(1.21f),
                    arc = (Mathf.Cos(a) - .353f) * .73f, ridge = Mathf.Cos(12 * a) };
            }
            return cols;
        }
    }
}
