using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace DressSort
{
    // One non-interactive UI mesh per active column. Both rendered twinkles
    // share a sprite, honey on the left and iridescent on the right.
    public sealed class HemShimmer : Image
    {
        static readonly Color32[] Tints = {
            new Color32(255, 255, 255, 255), new Color32(104, 250, 255, 255),
            new Color32(255, 138, 210, 255), new Color32(152, 255, 185, 255),
            new Color32(231, 188, 255, 255)
        };

        int rows;
        float pitch, size, elapsed;
        int breezeColumn;
        float cycleStart, blend;

        internal void Begin(Vector2 top, int count, float step, float garmentSize)
        {
            rows = count;
            pitch = step;
            size = garmentSize;
            var rt = rectTransform;
            rt.anchoredPosition = top - Vector2.up * (.5f * (rows - 1) * pitch);
            rt.sizeDelta = new Vector2(size * 1.25f, (rows - 1) * pitch + size);
            rt.SetAsLastSibling();
            gameObject.SetActive(true);
            Sample(0, 0, 0);
        }

        internal void Sample(float seconds, float clock, int column)
        {
            elapsed = seconds;
            // Start the loop during the last reflection of the initial swing.
            // Restored columns skip the accent by passing their settled age.
            blend = Mathf.SmoothStep(0f, 1f, (seconds - .45f) / .22f);
            breezeColumn = column;
            // Keep neighbouring peaks almost half a cycle apart, with a small
            // drift so that they never blink together down a shared seam.
            cycleStart = clock * .56f + .45f * column + .04f * Mathf.Sin(1.19f * clock + 2f * column);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (!sprite) return;
            var uv = DataUtility.GetOuterUV(sprite);
            for (int row = 0; row < rows; row++)
            {
                float y = ((rows - 1) * .5f - row) * pitch;
                if (blend > 0f)
                {
                    // Bright reflections trade sides between passes. Avoid a
                    // checkerboard of identical flashes on a nearly full rack.
                    float cycle = cycleStart + .382f * row;
                    int pass = (int)cycle;
                    int hue = pass + 2 * row + breezeColumn;
                    float edge = ((pass + row + breezeColumn) & 1) == 0 ? 1f : -1f;
                    float t = cycle - pass;
                    float yOffset = (hue % 3) * .047f;
                    float width = rows >= 7 ? .34f : .39f;
                    Glint(vh, uv, y, edge * .444f, -.36f + yOffset, width, t / .48f, hue, blend);
                    Glint(vh, uv, y, edge * .331f, -.445f + yOffset, .145f, (t - .12f) / .245f, hue + 1, blend);
                    Glint(vh, uv, y, -edge * .35f, -.13f, width * .63f, (t - .53f) / .34f, hue + 2, blend);
                }
                if (blend >= 1f) continue;

                // A pair of reflections catches the edges of the skirt as it
                // swings out and back. Smaller flecks trail the first glint.
                float phase = (row * 5 % 7) * .016f;
                float side = (row & 1) == 0 ? 1 : -1;
                Glint(vh, uv, y, .433f, -.32f + phase, .43f, (elapsed - .02f - phase) / .36f, row, 1f - blend);
                Glint(vh, uv, y, .31f, -.43f, .18f, (elapsed - .11f - phase) / .26f, row + 2, 1f - blend);
                Glint(vh, uv, y, -.32f, .17f - phase, .22f, (elapsed - .05f - phase) / .29f, row + 2, 1f - blend);
                Glint(vh, uv, y, -.42f, -.24f - phase, .385f, (elapsed - .24f - phase) / .375f, row + 1, 1f - blend);
                Glint(vh, uv, y, side * .35f, -.1f, .19f, (elapsed - .39f + phase) / .275f, row + 3, 1f - blend);
                Glint(vh, uv, y, -.26f, -.45f, .16f, (elapsed - .36f - phase) / .26f, row + 4, 1f - blend);
            }
        }

        void Glint(VertexHelper vh, Vector4 uv, float rowY, float x, float y,
            float diameter, float t, int index, float intensity)
        {
            if (t <= 0f || t >= 1f) return;
            // A quick catch, a readable peak, then a longer gliding tail. Keep
            // the footprint during the fade so tiny stars don't blink out.
            float light = Mathf.SmoothStep(0f, 1f, t / .25f)
                * Mathf.SmoothStep(0f, 1f, (1f - t) / .62f);
            float alpha = light * intensity;
            float r = size * diameter * (.26f + .24f * light);
            float side = Mathf.Sign(x);
            Vector3 center = new Vector3(size * (x + side * .035f * t), rowY + size * (y + .14f * t));
            float angle = (t - .32f) * side * .82f;
            Vector3 right = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
            Vector3 up = new Vector3(-right.y, right.x);
            int tint = index % Tints.Length;
            Color32 color = Tints[tint];
            float split = (uv.x + uv.z) * .5f;
            if (tint == 0) uv.z = split;
            else uv.x = split;

            // Layer the two original star renders in one atlas mesh. The
            // untinted inner reflection keeps the white hot spot on pastel
            // fabrics, while the coloured rim stays readable on the blue rack.
            if (diameter >= .30f)
            {
                color.a = (byte)(alpha * 70f);
                Stamp(vh, uv, center, right * 1.55f, up * 1.55f, color);
            }
            color.a = (byte)(alpha * 255f);
            Stamp(vh, uv, center, right, up * 1.12f, color);
            if (diameter >= .19f)
            {
                var pearl = new Color32(255, 255, 255, (byte)(alpha * 255f));
                Stamp(vh, uv, center, right * .71f, up * .88f, pearl);
            }
        }

        static void Stamp(VertexHelper vh, Vector4 uv, Vector3 center, Vector3 right, Vector3 up, Color32 color)
        {
            int n = vh.currentVertCount;
            vh.AddVert(center - right - up, color, new Vector2(uv.x, uv.y));
            vh.AddVert(center - right + up, color, new Vector2(uv.x, uv.w));
            vh.AddVert(center + right + up, color, new Vector2(uv.z, uv.w));
            vh.AddVert(center + right - up, color, new Vector2(uv.z, uv.y));
            vh.AddTriangle(n, n + 1, n + 2);
            vh.AddTriangle(n, n + 2, n + 3);
        }
    }
}
