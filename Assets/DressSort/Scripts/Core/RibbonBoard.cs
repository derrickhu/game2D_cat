using System;
using System.Collections.Generic;
using UnityEngine;

namespace DressSort
{
    // Local units are shared by mesh generation, projection, collision and touch tests.
    public sealed class RibbonBoard
    {
        public readonly struct Route
        {
            public readonly int color, x, y;
            public readonly string path;
            public Route(int color, int x, int y, string path)
            {
                this.color = color;
                this.x = x;
                this.y = y;
                this.path = path;
            }
        }

        public sealed class Strip
        {
            public readonly int Dye;
            public readonly Vector2[] Points;
            public readonly Vector2 Dir;
            public Vector2 Head => Points[Points.Length - 1];
            public float Length => (Points.Length - 1) * Step;
            public readonly float Step;
            public bool Removed { get; internal set; }

            internal Strip(Route route, int step)
            {
                Step = step;
                Dye = route.color;
                var v = new Vector2(route.x, route.y) * step;
                int i = route.path.Length;
                Points = new Vector2[i + 1];
                Points[i] = v;
                foreach (char code in route.path)
                {
                    switch (code)
                    {
                        case 'L': v.x -= step; break;
                        case 'R': v.x += step; break;
                        case 'U': v.y += step; break;
                        case 'D': v.y -= step; break;
                        default: throw new ArgumentException("Unknown ribbon turn");
                    }
                    Points[--i] = v;
                }
                Dir = (Head - Points[Points.Length - 2]) / step;
            }

            public Vector2 At(float distance)
            {
                if (distance >= Length) return Head + Dir * (distance - Length);
                int i = Mathf.FloorToInt(distance / Step);
                return Vector2.Lerp(Points[i], Points[i + 1], distance / Step - i);
            }
        }

        public readonly string Name;
        public readonly int Step, Duration;
        public readonly Strip[] Strips;
        public int Remaining { get; private set; }
        readonly Dictionary<Vector2,Strip> occupied = new Dictionary<Vector2,Strip>();

        internal RibbonBoard(string name, int step, int duration, Route[] routes)
        {
            Name = name;
            Step = step;
            Duration = duration;
            Remaining = routes.Length;
            Strips = new Strip[Remaining];
            for (int i = 0; i < routes.Length; i++)
            {
                var p = Strips[i] = new Strip(routes[i], step);
                foreach (var v in p.Points) occupied.Add(v, p);
            }
        }

        public Strip Blocker(Strip p, out float distance)
        {
            for (int d = Step; d <= 820; d += Step)
            {
                if (!occupied.TryGetValue(p.Head + p.Dir * d, out var q)) continue;
                distance = d;
                return q;
            }
            distance = 0;
            return null;
        }

        public bool Pull(Strip p)
        {
            if (p == null || p.Removed || !occupied.TryGetValue(p.Head, out var own)
                || own != p || Blocker(p, out _) != null) return false;
            p.Removed = true;
            foreach (var v in p.Points) occupied.Remove(v);
            Remaining--;
            return true;
        }

        public Strip FindExit()
        {
            foreach (var p in Strips)
                if (!p.Removed && Blocker(p, out _) == null) return p;
            return null;
        }

        public Strip Pick(Vector2 at)
        {
            float first = float.MaxValue, second = float.MaxValue;
            Strip picked = null;
            foreach (var p in Strips)
            {
                if (p.Removed) continue;
                float best = float.MaxValue;
                for (int k = 1; k < p.Points.Length; k++)
                {
                    var a = p.Points[k - 1];
                    var b = p.Points[k];
                    Vector2 closest = Vector2.Max(Vector2.Min(a,b), Vector2.Min(Vector2.Max(a,b), at));
                    best = Mathf.Min(best, (at - closest).sqrMagnitude);
                }
                if ((at - p.Head).sqrMagnitude < Step * Step * .36f) best *= .52f;
                if (best < first) { second = first; first = best; picked = p; }
                else second = Mathf.Min(second, best);
            }
            return first < Step * Step * .57f && second - first > Step * Step * .045f ? picked : null;
        }
    }
}
