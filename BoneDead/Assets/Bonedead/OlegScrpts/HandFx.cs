using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Screen-space effects over the hands, drawn as one UI mesh: the sword's swing trail (a ribbon
    /// between the blade's tip and its middle, fading out) and sparks (short streaks with gravity).
    /// Created by HandsOverlay at runtime; positions are in this graphic's local (canvas) space.
    public class HandFx : MaskableGraphic
    {
        struct TrailSample { public float Time; public Vector2 Tip, Inner; }
        struct Spark { public Vector2 Position, Velocity; public float Age, Life, Size; public Color Color; }

        readonly List<TrailSample> leftTrail = new List<TrailSample>(), rightTrail = new List<TrailSample>();
        readonly List<Spark> sparks = new List<Spark>();

        public void AddTrail(Side side, Vector2 tip, Vector2 inner) =>
            (side == Side.Left ? leftTrail : rightTrail).Add(new TrailSample { Time = Time.time, Tip = tip, Inner = inner });

        public void Burst(Vector2 at, int count, Color color)
        {
            var c = GameFeel.Config;
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                sparks.Add(new Spark
                {
                    Position = at,
                    Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (c.SparkSpeed * Random.Range(0.35f, 1f)),
                    Life = c.SparkLifetime * Random.Range(0.6f, 1.2f),
                    Size = c.SparkSize * Random.Range(0.6f, 1.3f),
                    Color = Color.Lerp(color, Color.white, Random.Range(0f, 0.4f)),
                });
            }
        }

        void Update()
        {
            var c = GameFeel.Config;
            float dt = Time.deltaTime;
            Prune(leftTrail, c.TrailLifetime);
            Prune(rightTrail, c.TrailLifetime);
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var s = sparks[i];
                s.Age += dt;
                if (s.Age >= s.Life) { sparks.RemoveAt(i); continue; }
                s.Velocity += Vector2.down * (c.SparkGravity * dt);
                s.Position += s.Velocity * dt;
                sparks[i] = s;
            }
            SetVerticesDirty(); // cheap: a few dozen quads at most
        }

        static void Prune(List<TrailSample> trail, float lifetime)
        {
            int old = 0;
            while (old < trail.Count && Time.time - trail[old].Time > lifetime) old++;
            trail.RemoveRange(0, old);
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var c = GameFeel.Config;
            DrawTrail(vh, leftTrail, c);
            DrawTrail(vh, rightTrail, c);
            foreach (var s in sparks)
            {
                float fade = 1f - s.Age / s.Life;
                var col = s.Color;
                col.a *= fade;
                Vector2 tail = s.Position - s.Velocity * 0.025f; // a streak along its flight
                Quad(vh, s.Position, tail, s.Size * fade, col, col);
            }
        }

        static void DrawTrail(VertexHelper vh, List<TrailSample> trail, FeelConfig c)
        {
            for (int i = 1; i < trail.Count; i++)
            {
                var a = trail[i - 1];
                var b = trail[i];
                Color ca = c.TrailColor, cb = c.TrailColor;
                ca.a *= 1f - (Time.time - a.Time) / c.TrailLifetime;
                cb.a *= 1f - (Time.time - b.Time) / c.TrailLifetime;
                Color clear = new Color(ca.r, ca.g, ca.b, 0f);
                int start = vh.currentVertCount;
                vh.AddVert(a.Tip, ca, Vector2.zero);
                vh.AddVert(b.Tip, cb, Vector2.zero);
                vh.AddVert(b.Inner, clear, Vector2.zero); // soft towards the hilt
                vh.AddVert(a.Inner, clear, Vector2.zero);
                vh.AddTriangle(start, start + 1, start + 2);
                vh.AddTriangle(start, start + 2, start + 3);
            }
        }

        static void Quad(VertexHelper vh, Vector2 from, Vector2 to, float width, Color head, Color tail)
        {
            Vector2 dir = to - from;
            Vector2 n = dir.sqrMagnitude > 1e-4f ? new Vector2(-dir.y, dir.x).normalized * (width * 0.5f) : new Vector2(width * 0.5f, 0f);
            if (dir.sqrMagnitude <= 1e-4f) to = from + new Vector2(0f, width);
            int start = vh.currentVertCount;
            vh.AddVert(from + n, head, Vector2.zero);
            vh.AddVert(from - n, head, Vector2.zero);
            vh.AddVert(to - n, tail, Vector2.zero);
            vh.AddVert(to + n, tail, Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }
    }
}
