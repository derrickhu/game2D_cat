using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DressSort
{
    /// <summary>
    /// 商业头部休闲级 12 向圆周无锯齿描边 + 紧致 3D 底沿厚度 + 逐字形纵向光泽渐变（单 Pass，零 Outline+Shadow 重影糊团）：
    /// - 12 向 30° 等距圆周描边（彻底淘汰 Unity 原生 4 角对角线 Outline 的锯齿分叉与四边断口）；
    /// - 内建 3D 糖果/金属下底沿与单次柔暗投影（严禁叠加外挂 Shadow 组件导致 10 倍重影发糊）；
    /// - 支持逐字形上下双色光泽渐变（奶白→香槟奶油高光），静态缓冲区复用零每帧 GC。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrispCandyText : BaseMeshEffect
    {
        public Color StrokeColor = new Color32(0x4A, 0x26, 0x2C, 0xFF);
        public float Radius = 2.6f;
        public float BottomLip = 1.15f;
        public float ShadowOffsetY = 2.8f;
        public float ShadowAlpha = 0.28f;
        public bool UseGradient;
        public Color TopColor = Color.white;
        public Color BottomColor = new Color32(0xFF, 0xF1, 0xCC, 0xFF);

        static readonly Vector2[] Dirs12 =
        {
            new Vector2( 1.0000000f,  0.0000000f),
            new Vector2( 0.8660254f,  0.5000000f),
            new Vector2( 0.5000000f,  0.8660254f),
            new Vector2( 0.0000000f,  1.0000000f),
            new Vector2(-0.5000000f,  0.8660254f),
            new Vector2(-0.8660254f,  0.5000000f),
            new Vector2(-1.0000000f,  0.0000000f),
            new Vector2(-0.8660254f, -0.5000000f),
            new Vector2(-0.5000000f, -0.8660254f),
            new Vector2( 0.0000000f, -1.0000000f),
            new Vector2( 0.5000000f, -0.8660254f),
            new Vector2( 0.8660254f, -0.5000000f),
        };

        static readonly Vector2[] Dirs8 =
        {
            new Vector2( 1f,  0f), new Vector2(-1f,  0f), new Vector2( 0f,  1f), new Vector2( 0f, -1f),
            new Vector2( 0.7071068f,  0.7071068f), new Vector2(-0.7071068f,  0.7071068f),
            new Vector2( 0.7071068f, -0.7071068f), new Vector2(-0.7071068f, -0.7071068f),
        };

        static readonly List<UIVertex> Src = new List<UIVertex>(512);
        static readonly List<UIVertex> Dst = new List<UIVertex>(8192);

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive()) return;
            Src.Clear();
            vh.GetUIVertexStream(Src);
            int n = Src.Count;
            if (n == 0) return;

            Text txt = graphic as Text;
            float maxSafeR = txt != null && txt.fontSize > 0
                ? Mathf.Max(1.3f, txt.fontSize * 0.088f)
                : 4.5f;
            float r = Mathf.Clamp(Radius, 0f, maxSafeR);
            bool hasStroke = r > 0.05f && StrokeColor.a > 0.01f;

            if (!hasStroke && !UseGradient && ShadowAlpha <= 0.01f)
                return;

            Vector2[] dirs = n > 2400 ? Dirs8 : Dirs12;
            int dirCount = hasStroke ? dirs.Length : 0;
            bool hasLip = hasStroke && BottomLip > 0.05f && n <= 3600;
            bool hasShadow = ShadowAlpha > 0.01f && ShadowOffsetY > 0.1f && n <= 4200;

            int passes = 1 + dirCount + (hasLip ? 3 : 0) + (hasShadow ? 1 : 0);
            Dst.Clear();
            int need = n * passes;
            if (Dst.Capacity < need) Dst.Capacity = need;

            // 1. 单次紧致柔暗投影（仅投射原字面一次，绝不倍增描边顶点数）
            if (hasShadow)
            {
                Color sh = new Color(
                    StrokeColor.r * 0.65f,
                    StrokeColor.g * 0.65f,
                    StrokeColor.b * 0.65f,
                    Mathf.Clamp01(ShadowAlpha));
                float sy = (hasStroke ? r * Mathf.Max(1f, BottomLip) : 0f) + ShadowOffsetY;
                AppendOffset(Src, n, sh, 0f, -sy);
            }

            // 2. 紧致 3D 浮雕下底沿（微深于主描边色，营造糖果/珐琅立体厚度）
            if (hasLip)
            {
                Color lipCol = new Color(
                    StrokeColor.r * 0.76f,
                    StrokeColor.g * 0.74f,
                    StrokeColor.b * 0.78f,
                    StrokeColor.a);
                float ly = r * BottomLip;
                AppendOffset(Src, n, lipCol, -r * 0.48f, -ly * 0.96f);
                AppendOffset(Src, n, lipCol,  r * 0.48f, -ly * 0.96f);
                AppendOffset(Src, n, lipCol,  0f,        -ly * 1.12f);
            }

            // 3. 12 向 30° 等距真圆描边（四边与转角同样饱满顺滑）
            if (hasStroke)
            {
                Color32 stroke32 = StrokeColor;
                for (int d = 0; d < dirCount; d++)
                {
                    Vector2 dir = dirs[d];
                    AppendOffset(Src, n, stroke32, dir.x * r, dir.y * r);
                }
            }

            // 4. 最上层清晰字面（可选逐字形顶部柔光高光渐变）
            if (UseGradient)
            {
                for (int i = 0; i + 5 < n; i += 6)
                {
                    float minY = Src[i].position.y;
                    float maxY = minY;
                    for (int k = 1; k < 6; k++)
                    {
                        float py = Src[i + k].position.y;
                        if (py < minY) minY = py;
                        if (py > maxY) maxY = py;
                    }
                    float span = Mathf.Max(0.01f, maxY - minY);
                    for (int k = 0; k < 6; k++)
                    {
                        UIVertex v = Src[i + k];
                        float t = Mathf.Clamp01((v.position.y - minY) / span);
                        // 顶部 35% 保持更明亮高光，底部自然过渡到柔暖奶油/香槟色
                        float shaped = Mathf.SmoothStep(0f, 1f, Mathf.Pow(t, 0.78f));
                        Color gc = Color.Lerp(BottomColor, TopColor, shaped);
                        gc.a *= v.color.a / 255f;
                        v.color = (Color32)gc;
                        Dst.Add(v);
                    }
                }
            }
            else
            {
                for (int i = 0; i < n; i++)
                    Dst.Add(Src[i]);
            }

            vh.Clear();
            vh.AddUIVertexTriangleStream(Dst);
        }

        static void AppendOffset(List<UIVertex> src, int count, Color32 col, float dx, float dy)
        {
            for (int i = 0; i < count; i++)
            {
                UIVertex v = src[i];
                Vector3 p = v.position;
                p.x += dx;
                p.y += dy;
                v.position = p;
                Color32 c = col;
                c.a = (byte)((c.a * v.color.a) / 255);
                v.color = c;
                Dst.Add(v);
            }
        }
    }
}
