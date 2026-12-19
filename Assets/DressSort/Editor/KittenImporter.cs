using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DressSort.EditorTools
{
    // Bake the poseable kitten once on import. All lengths below are centimetres.
    [ScriptedImporter(7, "kitten")]
    public sealed class KittenImporter : ScriptedImporter
    {
        [System.Serializable]
        class Palette
        {
            public int seed;
            public string coat, points, ear, ribbon;
        }

        // TEXCOORD1.x is the joint/material index used by Kitten.shader.
        // Vertex alpha tags fur on solids and selects a texture offset on tufts.
        enum Part { Body, Head, Ear, Eye, Nose, Tail, Paw, Ribbon, Bell, Whisker }
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> details = new List<Vector2>();
        readonly List<Vector2> joints = new List<Vector2>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<int> solid = new List<int>(), fluff = new List<int>();
        System.Random random;
        Color coat, points, ear, ribbon;
        static readonly Vector3 Front = Vector3.back;
        static readonly Color Milk = RGB("fffdfa"), Cocoa = RGB("593242");

        public override void OnImportAsset(AssetImportContext ctx)
        {
            vertices.Clear();
            normals.Clear();
            colors.Clear();
            details.Clear();
            joints.Clear();
            solid.Clear();
            fluff.Clear();
            var p = JsonUtility.FromJson<Palette>(File.ReadAllText(ctx.assetPath));
            random = new System.Random(p.seed);
            coat = RGB(p.coat);
            points = RGB(p.points);
            ear = RGB(p.ear);
            ribbon = RGB(p.ribbon);
            Body();
            Tail();
            Face();
            Bow();
            var mesh = new Mesh { name = "Snowdrop" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, details);
            mesh.SetUVs(1, joints);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(solid, 0);
            mesh.SetTriangles(fluff, 1);
            // Include the full range of the waving tail, ear tips and lifted paw.
            mesh.bounds = new Bounds(new Vector3(2, 17, 0), new Vector3(54, 42, 44));
            ctx.AddObjectToAsset("kitten", mesh);
            ctx.AddObjectToAsset("coat", BakeCoat());
            ctx.SetMainObject(mesh);
        }

        // A small seamless field shared by the undercoat and the tufts. Bake the
        // correlated growth patterns at import time so minification filters them too.
        static Texture2D BakeCoat()
        {
            const int size = 256;
            var map = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "Snowdrop coat",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 2
            };
            var data = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size, v = (y + .5f) / size;
                float bend = .041f * (Noise(u, v, 5, 4) - .5f);
                float lockTone = Noise(u + bend, v, 16, 5);
                float comb = u + bend + .009f * (lockTone - .5f);
                float hair = Noise(comb, v, 79, 9);
                float filament = Noise(comb, v, 147, 12);
                float length = Noise(comb, v + .33f, 47, 2);
                data[y * size + x] = new Color(lockTone, hair, filament, length);
            }
            map.SetPixels32(data);
            map.Apply(true, true);
            return map;
        }

        static float Noise(float u, float v, int across, int along)
        {
            u = Repeat(u, 1);
            v = Repeat(v, 1);
            float x = (u + 1) * across, y = (v + 1) * along;
            float blend = SmoothStep(0, 1, u);
            float a = Lerp(PerlinNoise(x,y), PerlinNoise(x-across,y), blend);
            float b = Lerp(PerlinNoise(x,y-along), PerlinNoise(x-across,y-along), blend);
            return Lerp(a, b, SmoothStep(0, 1, v));
        }

        // Lay the fibres out in bind space. They radiate from the bridge of the
        // nose, fall down the bib and run lengthwise along the tail as it curls.
        static Vector2 Grain(Part part, Vector3 p, float u, float v)
        {
            switch (part)
            {
                case Part.Head:
                    float x = Abs(p.x) + .4f * Max(0, p.z + 5);
                    float y = p.y - 18.8f;
                    return new Vector2(Atan2(x, y) * .84f + .046f * p.x,
                        Sqrt(x*x + y*y) * .113f + .05f * p.z);
                case Part.Tail: return new Vector2(u * 2, v * 3);
                case Part.Ear: return new Vector2(u * .82f, v);
                default: return new Vector2(p.x * (.12f + .0036f * p.y), (p.y + .28f * p.z) * .1f);
            }
        }

        static Color RGB(string hex)
        {
            if (!ColorUtility.TryParseHtmlString("#" + hex, out var c))
                throw new System.FormatException(hex);
            return c;
        }

        float Range(float lo, float hi) => Lerp(lo, hi, (float)random.NextDouble());
        static float Sq(float x) => x * x;
        static float Fade(float a, float b, float v) => SmoothStep(0, 1, InverseLerp(a, b, v));
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        int Add(Vector3 p, Vector3 n, Color c, Part part, float weight, float u, float v)
        {
            vertices.Add(p);
            normals.Add(n);
            colors.Add(c);
            joints.Add(new Vector2((int)part, weight));
            details.Add(new Vector2(u, v));
            return vertices.Count - 1;
        }

        delegate Vector3 Shape(float u, float v);
        delegate Color Paint(Vector3 p, float u, float v);
        delegate Vector3 Groom(Vector3 p, Vector3 n, float v);

        // Sample the same smooth surface for the undercoat and the tapered guard hairs.
        void Surface(Part part, Shape shape, Paint paint, int columns, int rows,
                     int hairs = 0, Groom groom = null, float width = .28f)
        {
            Vector3 Normal(float u, float v)
            {
                const float e = .001f;
                v = Clamp(v, e, 1-e);
                var du = shape(u+e,v) - shape(u-e,v);
                var dv = shape(u,v+e) - shape(u,v-e);
                return Vector3.Cross(dv,du).normalized;
            }
            for (int j=0; j<=rows; j++)
            for (int i=0; i<=columns; i++)
            {
                float u = (float)i/columns, v = (float)j/rows;
                var p = shape(u,v);
                var tex = groom == null ? new Vector2(u,v) : Grain(part,p,u,v);
                var color = paint(p,u,v);
                color.a = groom == null ? 0 : 1;
                int a = Add(p, Normal(u,v), color, part, v, tex.x, tex.y);
                if (i == 0 || j == 0) continue;
                int b = a-columns-1;
                solid.Add(b-1); solid.Add(a-1); solid.Add(a);
                solid.Add(a); solid.Add(b); solid.Add(b-1);
            }
            for (int i = 0; i < hairs; i++)
            {
                float u = Range(0,1), v = Range(.018f,.982f);
                // Equal area sampling avoids a dark band at the poles of the head.
                if (part != Part.Tail && part != Part.Ear) v = Acos(1 - 2*v) / PI;
                var p = shape(u,v);
                var n = Normal(u,v);
                var flow = groom(p,n,v);
                if (flow.sqrMagnitude < .045f || p.y < .23f) continue;
                var tint = paint(p,u,v);
                if (part == Part.Ear) tint = Color.Lerp(tint,coat,.7f);
                Tuft(p,n,flow,tint,part,v,width);
            }
        }

        // Two connected quads per lock. Offset each lock's texture phase but
        // keep the shading continuous with the surface it grows out of.
        void Tuft(Vector3 p, Vector3 n, Vector3 flow, Color tint, Part part, float v, float width)
        {
            var lateral = Vector3.Cross(flow,Front).normalized;
            float len = Range(.62f,1.31f);
            var span = lateral * (width * Range(.51f,1.21f));
            var start = p - flow*.22f + n*.018f;
            var bend = lateral * (width*Range(-.52f,.52f));
            var mid = p + flow*(len*.38f) + n*(.097f*len) + bend;
            var tip = p + flow*len + bend*.52f + lateral*(width*Range(-.56f,.56f));
            if (Min(start.y,Min(mid.y,tip.y)) < .035f+Abs(span.y)) return;

            tint.a = Range(0,1);
            Color end = Color.Lerp(tint, Milk, Range(.16f,.58f));
            end.a = tint.a;
            // The boutique camera never orbits the pet. Omit interior-facing
            // tufts on the back while keeping the silhouette at maximum head yaw.
            if (part == Part.Head && n.z > .79f) return;
            if (part == Part.Body && n.z > .52f) return;
            if (part == Part.Tail && n.z > .6f) return;

            int first = Add(start-span,n,tint,part,v,-1,0);
            Add(start+span,n,tint,part,v,1,0);
            Add(mid-span*.91f,n,tint,part,v,-1,.49f);
            Add(mid+span*.91f,n,tint,part,v,1,.49f);
            Add(tip-span*.53f,n,end,part,v,-1,1);
            Add(tip+span*.53f,n,end,part,v,1,1);
            for (int i = first; i <= first+2; i += 2)
            {
                fluff.Add(i); fluff.Add(i+1); fluff.Add(i+2);
                fluff.Add(i+2); fluff.Add(i+1); fluff.Add(i+3);
            }
        }

        static Shape Oval(Vector3 center, Vector3 radius)
        {
            return (u,v) => {
                float a = u*2*PI, b = (v-.5f)*PI;
                return center + V(radius.x*Sin(a)*Cos(b),radius.y*Sin(b),-radius.z*Cos(a)*Cos(b));
            };
        }

        void Bead(Part part, Vector3 center, Vector3 size, Color color, int steps=12)
        {
            Surface(part, Oval(center,size), (p,u,v)=>color, steps, steps/2);
        }

        void Body()
        {
            Color Shadow(Vector3 p,float u,float v)
            {
                float occlusion = .28f*Fade(9,14,p.y) + .38f*Fade(3,0,p.y) + .27f*Fade(-3,3,p.z);
                return Color.Lerp(coat,points,occlusion);
            }
            Surface(Part.Body, Oval(V(0,8.37f,1.38f), V(7.45f,8.26f,7.3f)), Shadow, 24, 16,
                330, (p,n,t)=> n*.92f + V(.05f*p.x,-2.04f,.4f),.65f);
            for (int side=-1;side<=1;side+=2)
            {
                int s = side;
                Surface(Part.Body, Oval(V(s*5.52f,5.36f,2),V(4.14f,5.33f,5.9f)), Shadow, 18, 12,
                    185,(p,n,t)=>n*.88f+V(0,-1.66f,.44f),.6f);
                Surface(Part.Body,Oval(V(s*6.18f,1.79f,-1.24f),V(2.99f,1.78f,3.86f)),
                    Shadow,16,10,83,(p,n,t)=>n*.56f+V(0,-.63f,-.33f),.35f);
                Part leg = s>0 ? Part.Paw : Part.Body;
                var foreleg = Oval(V(s*2.86f,6.3f,-5.46f),V(2.58f,6.14f,2.8f));
                Surface(leg, (u,v)=>{
                    var p=foreleg(u,v);
                    p.z += (p.y-6)*.39f;
                    p.x += .27f*s*Fade(3,7,p.y);
                    return p;
                }, (p,u,v)=>Color.Lerp(Shadow(p,u,v),points,.48f*Fade(3.75f,7.6f,p.y)), 16, 12, 151, (p,n,t)=>n*.64f+Vector3.down*1.88f,.56f);
                var foot = Oval(V(s*2.88f,1.75f,-7.73f),V(2.77f,2.01f,3.03f));
                Surface(leg, (u,v)=>{
                    var p=foot(u,v);
                    p.y=Max(.08f,p.y);
                    return p;
                }, (p,u,v)=>{
                    float groove=Fade(.49f,0,Abs(Abs(p.x-s*2.88f)-.93f))*Fade(-8,-10,p.z);
                    return Color.Lerp(Milk,points,groove*.48f+.46f*Fade(1.7f,0,p.y));
                }, 32,12,100,(p,n,t)=> n*.41f+V(0,-.26f,-.17f),.29f);
            }
            // The lifted forepaw exposes its underside. Pads sit flush at rest.
            var pink = RGB("ff9aab");
            Bead(Part.Paw,V(2.88f,.09f,-7.39f),V(1.23f,.087f,1.02f),pink,16);
            Bead(Part.Paw,V(2.88f,.25f,-9.39f),V(.54f,.23f,.54f),pink);
            for (int s=-1; s<=1; s+=2)
                Bead(Part.Paw,V(2.88f+s*1.24f,.32f,-8.95f),V(.49f,.28f,.57f),pink);

            // Chest ruff hides the shoulder joints while the front leg curls up.
            Surface(Part.Body,Oval(V(0,10.35f,-3.73f),V(6.63f,4.51f,4.65f)),
                (p,u,v)=>Color.Lerp(Milk,points,Fade(7,14,p.y)*.49f),22,12,
                555,(p,n,t)=>n*.81f + V(p.x*.195f,-3.2f,-1.26f),.72f);
        }

        void Tail()
        {
            Vector3 Spine(float t) => V(4+14*Sin(2.21f*t), 2.9f+10*t*t, 5-3*t);
            Surface(Part.Tail,(u,v)=>{
                var tangent=(Spine(v+.001f)-Spine(v-.001f)).normalized;
                var outward=Vector3.Cross(tangent,Vector3.forward).normalized;
                float radius=(2.25f+1.0f*v)*Sqrt(Max(0,1-Sq(Max(0,(v-.82f)/.18f))));
                return Spine(v) + radius * (Sin(u*2*PI)*outward+Cos(u*2*PI)*Front);
            }, (p,u,v)=>Color.Lerp(coat,points,.12f+(.35f+.16f*Cos(31*v))*Fade(.96f,.71f,v)),
            20,30,660,(p,n,t)=>n*1.47f + (Spine(t+.085f)-Spine(t))*1.04f,.65f);
        }

        const float HeadY = 20.6f;
        static float CheekWidth(float h) => 9.9f + 1.16f * Exp(-Sq((h+.32f)*2.7f));

        static float FaceDepth(float x, float y)
        {
            float h = (y-HeadY)/8.38f;
            return -1.9f-8.12f*Sqrt(Max(0,1-h*h-Sq(x/CheekWidth(h))));
        }

        void Face()
        {
            Color Silver(Vector3 p,float u,float v)
            {
                float x=Abs(p.x), y=p.y;
                float cap=Fade(23.2f,29.2f,y)*(.15f+.4f*Fade(1,6,x));
                float mask=Fade(5,10,x)*Fade(17,23,y)*.35f;
                float cheek=Exp(-Sq((x-5.84f)/1.96f)-Sq((y-18.36f)/.98f))*Fade(-4,-7,p.z);
                float brow=Exp(-Sq((x-4.24f)/2.72f)-Sq((y-20.95f)/2.56f));
                float blaze = Fade(22,27.3f,y)*Fade(-2,-7,p.z);
                float stripe = Exp(-Sq((x-2.72f-.32f*(y-24f))/1.12f))+.37f*Exp(-Sq(x/.8f));
                float corner = Fade(4.4f,8.8f,x)*Fade(-2,-6,p.z);
                float temple = Exp(-Sq((y-19.48f+.32f*(x-6.9f))/.56f))+
                    .75f*Exp(-Sq((y-21.96f-.33f*(x-6.9f))/.72f));
                var baseCoat=Color.Lerp(coat,points,cap*.9f + mask*.8f + brow*.84f + blaze*stripe*.57f + corner*temple*.32f);
                return Color.Lerp(baseCoat,ear,cheek*.41f);
            }
            Surface(Part.Head, (u,v)=>{
                float phi=(v-.5f)*PI, h=Sin(phi);
                return V(CheekWidth(h)*Cos(phi)*Sin(2*PI*u),HeadY+8.38f*h,-1.9f-8.12f*Cos(phi)*Cos(2*PI*u));
            }, Silver, 64,40,2590,(p,n,t)=>{
                float x = Abs(p.x), h = p.y - HeadY;
                // Short, close fur by the lids. Fan out gradually below the temples.
                float clear = Fade(2.45f,4.05f,Sqrt(Sq(x-4.1f)+Sq(h-.2f)));
                float side = Fade(3.4f,8.8f,x) * Fade(4.3f,-.65f,h);
                float bib = Fade(-2.35f,-6.76f,h);
                float crown = Fade(1,6,h);
                float drift = Sin(1.78f*h + .49f*p.z + .46f*x);
                float sweep = p.x * (.063f + side*.1f + .038f*drift);
                float comb = crown*1.64f - side*(1.5f + .79f*drift) - bib*1.28f;
                var direction = n*(.61f+.57f*side) + V(sweep,comb,.15f+.58f*crown);
                return direction * (p.z < 0 ? clear : 1);
            },.69f);

            Surface(Part.Head,Oval(V(0,16.45f,-8.19f),V(2.51f,1.67f,1.64f)),
                (p,u,v)=>Milk,24,12,156,(p,n,v)=>n*.34f + V(.22f*p.x,-.91f,0),.34f);
            for(int side=-1;side<=1;side+=2)
            {
                int s=side;
                Ear(s);
                Surface(Part.Head, Oval(V(s*1.47f,17.52f,-9.07f), V(2.38f,1.74f,1.71f)),
                    (p,u,v)=>Milk,22,14,116,(p,n,v)=>n*.26f+V(s*.81f,-.53f,0),.36f);
                // Curved corneal patches sit on the face. UVs are local iris coordinates.
                Surface(Part.Eye,(u,v)=>{
                    float a=u*2*PI, x=v*Sin(a), y=v*Cos(a);
                    float px=s*4.13f+2.45f*x, py=20.79f+2.28f*y*(1-.205f*x*x)+s*.31f*x;
                    return V(px,py,FaceDepth(px,py)-.09f-.75f*(1-v*v));
                }, (p,u,v)=>Cocoa,32,7);
                Stroke(Part.Head,t=>V(s*t*1.53f,17.4f-.458f*Sin(PI*t),-10.87f+.17f*(1-t)),.149f,Cocoa);
                for (int i=0;i<3;i++)
                {
                    float angle = .25f-i*.19f;
                    Stroke(Part.Whisker,t=>V(s*(3.22f+t*(10.1f-i*.68f)),17.46f-i*.35f+angle*8*t-1.35f*t*t,-10.6f-1.74f*t),
                        .233f, RGB("fffdf5"));
                }
            }
            Stroke(Part.Head,t=>V(0,18.32f-.94f*t,-10.95f),.116f,Cocoa);
            var nose=Oval(V(0,18.22f,-10.88f),V(1.01f,.66f,.57f));
            Surface(Part.Nose,(u,v)=>{
                var p=nose(u,v);
                p.x*=.91f+(p.y-18.38f)*.64f;
                return p;
            },(p,u,v)=>RGB("db7378"),18,10);
        }

        void Ear(int s)
        {
            // Curved pinna with a recessed pink concha and a wide cream lip.
            Surface(Part.Ear,(u,v)=>{
                float x=2*u-1;
                float half=(4.13f-1.27f*v)*Sqrt(Max(0,1-v*v));
                return V(s*(5.45f+3.3f*v)+x*half,23.66f+9.54f*v-s*x*1.34f*(1-v),
                    -4.28f+3.85f*v+1.85f*(1-x*x)*(1-v*v));
            }, (p,u,v)=>{
                float rim=Fade(.32f,.77f,Abs(2*u-1)) + Fade(.69f,.94f,v);
                var inside=Color.Lerp(RGB("bd636d"),ear,Fade(.12f,.67f,v));
                return Color.Lerp(inside,Color.Lerp(coat,points,.49f*Fade(.58f,1,v)),rim);
            },24,16,218,(p,n,v)=>{
                float x=Abs(p.x)-5.45f-3.3f*v;
                if(Abs(x)<1.08f && v<.8f)return Vector3.zero;
                return V(Sign(p.x)*(.3f-Sign(x)*1.38f),1.15f,-.76f);
            },.39f);
        }

        void Stroke(Part part,System.Func<float,Vector3> path,float width,Color color)
        {
            var indices=part==Part.Whisker?fluff:solid;
            color.a = 0;
            for(int i=0;i<=12;i++)
            {
                float t=i/12f;
                var across=Vector3.Cross(Front,path(t+.01f)-path(t-.01f)).normalized;
                float r = width * (1 - (part == Part.Whisker ? .25f : .83f) * t);
                int a=Add(path(t)-across*r,Front,color,part,0,-1,t);
                Add(path(t)+across*r,Front,color,part,0,1,t);
                if(i==0)continue;
                indices.Add(a-2); indices.Add(a); indices.Add(a+1);
                indices.Add(a+1); indices.Add(a-1); indices.Add(a-2);
            }
        }

        void Bow()
        {
            for(int side=-1;side<=1;side+=2)
            {
                int s=side;
                Surface(Part.Ribbon,(u,v)=>{
                    float a=u*2*PI, fold=Sin(a);
                    float radius=(.52f+1.44f*v)*Sqrt(Max(0,1-Sq(Max(0,(v-.81f)/.19f))));
                    return V(s*(.28f+3.94f*v),11.43f+v*.45f-s*radius*fold,
                        -9.12f+.62f*v-radius*.62f*Cos(a)+.24f*Cos(4*PI*fold)*v);
                },(p,u,v)=>Color.Lerp(RGB("b32f5b"),ribbon,Fade(.03f,.64f,v)),24,10);
                Surface(Part.Ribbon,(u,v)=>V(s*(.3f+v*1.89f)+(u-.5f)*1.56f,
                    11.4f-3.93f*v+Abs(u-.5f)*v,-9.01f+.19f*Sin(PI*u)-.27f*v),
                    (p,u,v)=>Color.Lerp(ribbon,RGB("ffadc0"),u*.53f),8,4);
            }
            Bead(Part.Ribbon,V(0,11.64f,-9.45f),V(1.15f,1.28f,1.07f),ribbon,16);
            Bead(Part.Bell,V(0,9.54f,-9.63f),V(1.09f,1.11f,1.13f),RGB("ffbf46"),18);
            Bead(Part.Bell,V(0,9.13f,-10.64f),V(.22f,.22f,.15f),RGB("813a26"),8);
        }
    }
}
