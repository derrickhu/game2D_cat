using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Strip = DressSort.RibbonBoard.Strip;

namespace DressSort
{
    // A moving piece of satin. Each turn has a diagonal fold; the free end has a V cut.
    // Static sections stay in their CanvasRenderer while a strip flies out above them.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RibbonMesh : MaskableGraphic
    {
        static readonly Color32[] Dyes = {
            new Color32(59,165,255,255), new Color32(255,191,27,255),
            new Color32(248,38,66,255), new Color32(0,211,190,255),
            new Color32(255,111,23,255), new Color32(174,102,255,255),
            new Color32(144,225,36,255), new Color32(255,87,178,255)
        };
        static readonly Color32 Shade = new Color32(16,20,67,86);
        static readonly Color32 Ivory = new Color32(255,252,214,255);
        static readonly float[] Profile = { -1f,-.86f,-.74f,-.5f,0f,.64f,.85f,1f };
        readonly Color[] silk = new Color[Profile.Length];
        readonly List<Vector2> points = new List<Vector2>(36);
        readonly HashSet<Strip> hidden = new HashSet<Strip>();
        Strip[] batch;
        int begin, end;
        public struct Motion
        {
            public Strip strip;
            public float slide;
        }
        public readonly List<Motion> Flights = new List<Motion>();
        public Strip Highlight;
        public bool Project;
        public float Stop;

        public void Bind(Strip[] source, int from, int to)
        {
            batch = source;
            begin = from;
            end = to;
            hidden.Clear();
            SetVerticesDirty();
        }

        public void InFlight(Strip item, bool flying)
        {
            if (flying) hidden.Add(item); else hidden.Remove(item);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            for (int i = begin; i < end; i++)
            {
                Strip p = batch[i];
                if (!p.Removed && !hidden.Contains(p)) Draw(vh, p, 0, false);
            }
            for (int i = 0; i < Flights.Count; i++)
                Draw(vh, Flights[i].strip, Flights[i].slide, false);
            if (Highlight == null || Highlight.Removed) return;
            var selected = Highlight;
            Draw(vh, selected, 0, true);
            if (!Project) return;
            Vector2 dir = selected.Dir;
            Vector2 side = new Vector2(-dir.y,dir.x);
            float s = selected.Step;
            for (float d = s*.74f; d < (Stop > 0 ? Stop : 850); d += s*.53f)
            {
                Vector2 v = selected.Head + dir*d;
                Quad(vh,v-side*s*.079f,v+side*s*.079f,v+side*s*.079f+dir*s*.29f,v-side*s*.079f+dir*s*.29f,Ivory);
            }
        }

        // The cross section follows the changing tangent, so highlights rotate with each fold.
        void Draw(VertexHelper vh, Strip p, float advance, bool selected)
        {
            float s = p.Step, width = s*.334f;
            float endAt = advance + p.Length - s*.34f;
            Vector2 tip = p.At(advance+p.Length), dir = p.Dir, normal = new Vector2(-dir.y,dir.x);
            points.Clear();
            points.Add(p.At(advance));
            for (int k = 1; k < p.Points.Length - 1; k++)
            {
                if (k*s <= advance || k*s >= endAt) continue;
                if (p.Points[k-1] + p.Points[k+1] != p.Points[k]*2) points.Add(p.Points[k]);
            }
            points.Add(p.At(endAt));
            Color dye = Dyes[p.Dye];
            if (selected) dye = Color.Lerp(dye,Color.white,.43f);
            Color dark = Color.Lerp(dye, new Color(.08f,.025f,.15f),.55f);
            Color glint = Color.Lerp(dye, Color.white, selected ? .97f : .50f);
            var drop = new Vector2(.046f,-.093f)*s;
            Vector2 prev = Vector2.zero;
            // Draw the complete shadow first. Per-segment shadows would cut a dark seam
            // through the previous section at every elbow.
            for(int i=1;i<points.Count;i++)
            {
                Vector2 a=points[i-1]+drop, b=points[i]+drop;
                Vector2 axis=(b-a).normalized;
                Vector2 cross=new Vector2(-axis.y,axis.x)*width;
                Quad(vh,a-cross,a+cross,b+cross,b-cross,Shade);
            }
            for (int i = 1; i < points.Count; i++)
            {
                Vector2 a = points[i-1], b = points[i];
                Vector2 f = (b-a).normalized, n = new Vector2(-f.y,f.x);
                Vector2 next = i+1 < points.Count ? (points[i+1]-b).normalized : Vector2.zero;
                Vector2 left = n + new Vector2(-prev.y,prev.x);
                Vector2 right = n + new Vector2(-next.y,next.x);
                float w = Mathf.Min(width, (b-a).magnitude*.48f);
                Vector2 va = left*w, vb = right*w;

                silk[0] = selected ? Ivory : dark;
                silk[1] = dye;
                silk[2] = glint;
                silk[3] = Color.Lerp(dye,glint,.13f);
                silk[4] = dye;
                silk[5] = Color.Lerp(dye,dark,.14f);
                silk[6] = Color.Lerp(dye,glint,.28f);
                silk[7] = selected ? Ivory : dark;
                int ix = vh.currentVertCount;
                for (int j=0;j<Profile.Length;j++)
                {
                    float k=Profile[j];
                    int c = (n.y-n.x)>0 ? Profile.Length-1-j : j;
                    Vector2 cut = i==1 ? f*((1-Mathf.Abs(k))*w*.95f) : Vector2.zero;
                    vh.AddVert(a+va*k+cut,i>1 ? Color.Lerp(silk[c],dark,.28f) : silk[c],Vector2.zero);
                    vh.AddVert(b+vb*k,Color.Lerp(silk[c],glint,.15f),Vector2.zero);
                    if (j>0)
                    {
                        int t=ix+j*2;
                        vh.AddTriangle(t-2,t,t+1);
                        vh.AddTriangle(t-2,t+1,t-1);
                    }
                }
                prev=f;
            }

            // A little folded satin point and an ivory inset read at default scale.
            Vector2 back = tip-dir*s*.46f, peak=tip+dir*s*.56f, wing=normal*s*.56f;
            Tri(vh,back-wing,back+wing,peak,dark);
            Tri(vh,back-wing*.86f,back,peak-dir*s*.09f,dye);
            Tri(vh,back+wing*.86f,back,peak-dir*s*.09f,glint);
            var inner=tip-dir*s*.25f;
            Tri(vh,inner-wing*.51f,inner+wing*.51f,peak-dir*s*.30f,Ivory);
        }

        static void Quad(VertexHelper h, Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 color)
        {
            int i=h.currentVertCount;
            h.AddVert(a,color,Vector2.zero);h.AddVert(b,color,Vector2.zero);
            h.AddVert(c,color,Vector2.zero);h.AddVert(d,color,Vector2.zero);
            h.AddTriangle(i,i+1,i+2);h.AddTriangle(i,i+2,i+3);
        }

        static void Tri(VertexHelper h,Vector2 a,Vector2 b,Vector2 c,Color32 color)
        {
            int i=h.currentVertCount;
            h.AddVert(a,color,Vector2.zero);h.AddVert(b,color,Vector2.zero);h.AddVert(c,color,Vector2.zero);
            h.AddTriangle(i,i+1,i+2);
        }
    }
}
