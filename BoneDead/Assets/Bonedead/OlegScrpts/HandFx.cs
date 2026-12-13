using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Bonedead
{
    /// Screen-space effects over the hands, drawn as one UI mesh: the sword's swing trail (a ribbon
    /// between the blade's tip and its middle, fading out), sparks (short streaks with gravity) and
    /// zombie claw marks across the middle of the screen with a little blood running down, and the round
    /// blue-fire wound of the witch's bolt.
    /// Created by HandsOverlay at runtime; positions are in this graphic's local (canvas) space.
    public class HandFx : MaskableGraphic
    {
        struct TrailSample { public float Time; public Vector2 Tip, Inner; }
        struct Spark { public Vector2 Position, Velocity; public float Age, Life, Size, Gravity, Stretch, Delay; public Color Color; }
        struct Claw { public float Age; public Vector2 Center, Dir; public float Bend; }
        struct Wound { public float Age, Seed; public Vector2 Center; }
        const int WoundSegments = 64;
        const int ClawSegments = 16;

        readonly List<TrailSample> leftTrail = new List<TrailSample>(), rightTrail = new List<TrailSample>();
        readonly List<Spark> sparks = new List<Spark>();
        readonly List<Claw> claws = new List<Claw>();
        readonly List<Wound> wounds = new List<Wound>();

        /// A round wound of blue magic fire at `center`: blocks the view, then fades out (FeelConfig.MagicWoundTime).
        public void MagicWound(Vector2 center) => wounds.Add(new Wound { Center = center, Seed = Random.Range(0f, 100f) });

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
                    Gravity = c.SparkGravity,
                    Stretch = 0.025f,
                });
            }
        }

        /// Healing: one soft mote rising from the lower part of the screen, swaying a little and fading.
        public void HealMote(Color color)
        {
            var r = rectTransform.rect;
            sparks.Add(new Spark
            {
                Position = new Vector2(Random.Range(r.xMin, r.xMax), r.yMin + Random.Range(0f, r.height * 0.4f)),
                Velocity = new Vector2(Random.Range(-15f, 15f), Random.Range(60f, 140f)),
                Gravity = -40f, // drifts up ever faster
                Stretch = 0.06f,
                Life = Random.Range(1f, 1.8f),
                Size = Random.Range(9f, 18f),
                Color = Color.Lerp(color, Color.white, Random.Range(0f, 0.5f)),
            });
        }

        /// Three claw slashes drawn in fast across the screen centre (`angle` in degrees), bleeding a little.
        public void ClawMarks(float angle)
        {
            var c = GameFeel.Config;
            float r = angle * Mathf.Deg2Rad;
            var claw = new Claw
            {
                Center = rectTransform.rect.center + Random.insideUnitCircle * c.ClawJitter,
                Dir = new Vector2(Mathf.Cos(r), Mathf.Sin(r)),
                Bend = Random.value < 0.5f ? -1f : 1f,
            };
            claws.Add(claw);
            for (int i = 0; i < c.BloodDrops; i++)
            {
                int k = Random.Range(-1, 2);
                float t = Random.Range(0.2f, 0.85f);
                sparks.Add(new Spark
                {
                    Position = ClawPoint(claw, k, t, c),
                    Velocity = new Vector2(Random.Range(-12f, 12f), -Random.Range(15f, 70f)),
                    Gravity = 110f,
                    Stretch = 0.35f,  // runs down as a drip
                    Life = Random.Range(1.2f, 2.4f),
                    Size = Random.Range(5f, 10f),
                    Delay = t * c.ClawDrawTime, // only once the slash got there
                    Color = Color.Lerp(c.BloodColor, Color.black, Random.Range(0f, 0.35f)),
                });
            }
            for (int i = 0; i < c.BloodSplatter; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                sparks.Add(new Spark
                {
                    Position = ClawPoint(claw, Random.Range(-1, 2), Random.Range(0.3f, 0.7f), c),
                    Velocity = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Random.Range(250f, 600f),
                    Gravity = 1600f,
                    Stretch = 0.03f,
                    Life = Random.Range(0.25f, 0.5f),
                    Size = Random.Range(4f, 8f),
                    Delay = 0.5f * c.ClawDrawTime,
                    Color = c.BloodColor,
                });
            }
        }

        // Point `t` (0..1) along slash `k` (-1, 0, 1) of a claw set: parallel, staggered, slightly bowed.
        static Vector2 ClawPoint(Claw claw, int k, float t, FeelConfig c)
        {
            Vector2 n = new Vector2(-claw.Dir.y, claw.Dir.x);
            float length = c.ClawLength * (k == 0 ? 1f : 0.85f);
            return claw.Center + n * (k * c.ClawSpacing + claw.Bend * c.ClawCurve * Mathf.Sin(Mathf.PI * t))
                   + claw.Dir * ((t - 0.5f) * length + k * c.ClawLength * 0.06f);
        }

        void Update()
        {
            var c = GameFeel.Config;
            float dt = Time.deltaTime;
            Prune(leftTrail, c.TrailLifetime);
            Prune(rightTrail, c.TrailLifetime);
            for (int i = claws.Count - 1; i >= 0; i--)
            {
                var claw = claws[i];
                claw.Age += dt;
                if (claw.Age >= c.ClawDrawTime + c.ClawHoldTime + c.ClawFadeTime) claws.RemoveAt(i);
                else claws[i] = claw;
            }
            for (int i = wounds.Count - 1; i >= 0; i--)
            {
                var w = wounds[i];
                w.Age += dt;
                if (w.Age >= c.MagicWoundTime) wounds.RemoveAt(i);
                else wounds[i] = w;
            }
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var s = sparks[i];
                if (s.Delay > 0f) { s.Delay -= dt; sparks[i] = s; continue; }
                s.Age += dt;
                if (s.Age >= s.Life) { sparks.RemoveAt(i); continue; }
                s.Velocity += Vector2.down * (s.Gravity * dt);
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
            foreach (var wound in wounds) DrawWound(vh, wound, c);
            foreach (var claw in claws) DrawClaw(vh, claw, c);
            DrawTrail(vh, leftTrail, c);
            DrawTrail(vh, rightTrail, c);
            foreach (var s in sparks)
            {
                if (s.Delay > 0f) continue;
                float age = s.Age / s.Life;
                float fade = s.Stretch > 0.1f ? 1f - age * age * age : 1f - age; // drips stay, then go
                var col = s.Color;
                col.a *= fade;
                Vector2 tail = s.Position - s.Velocity * s.Stretch; // a streak along its flight
                Quad(vh, s.Position, tail, s.Size * (s.Stretch > 0.1f ? 1f : fade), col, col);
            }
        }

        // A burnt disc with a flickering rim of blue flame tongues. It flares in fast, holds for half its time, then fades.
        static void DrawWound(VertexHelper vh, Wound w, FeelConfig c)
        {
            float life = Mathf.Max(0.01f, c.MagicWoundTime);
            float alpha = 1f - Mathf.Clamp01((w.Age - life * 0.5f) / (life * 0.5f));
            alpha *= alpha * (3f - 2f * alpha); // smooth fade
            float grow = w.Age < 0.18f ? Mathf.Lerp(0.4f, 1.12f, w.Age / 0.18f) : Mathf.Lerp(1.12f, 1f, Mathf.Clamp01((w.Age - 0.18f) / 0.25f));
            float radius = c.MagicWoundRadius * grow;
            float t = Time.time;

            int centre = vh.currentVertCount;
            vh.AddVert(w.Center, Fade(c.MagicWoundCore, alpha), Vector2.zero);
            int ring = vh.currentVertCount;
            for (int i = 0; i < WoundSegments; i++)
            {
                float a = i * Mathf.PI * 2f / WoundSegments;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                // Ragged burnt edge (slow) and flame tongues (fast, licking outward).
                float edge = radius * (0.92f + 0.16f * Mathf.PerlinNoise(w.Seed + i * 0.31f, t * 0.6f));
                float tongue = Mathf.Pow(Mathf.PerlinNoise(w.Seed * 2f + i * 0.55f, t * 3.2f), 2.2f);
                float tip = edge + radius * c.MagicWoundFlameLength * (0.25f + 1.6f * tongue);
                float flicker = 0.75f + 0.25f * Mathf.PerlinNoise(w.Seed + i * 0.9f, t * 7f);
                vh.AddVert(w.Center + dir * edge * 0.72f, Fade(Color.Lerp(c.MagicWoundCore, c.MagicWoundEdge, 0.35f), alpha), Vector2.zero);
                vh.AddVert(w.Center + dir * edge, Fade(c.MagicWoundEdge, alpha), Vector2.zero);
                vh.AddVert(w.Center + dir * (edge * 0.97f), Fade(c.MagicWoundFlame, alpha * flicker), Vector2.zero);
                var outer = c.MagicWoundFlame;
                outer.a = 0f;
                vh.AddVert(w.Center + dir * tip, outer, Vector2.zero);
            }
            for (int i = 0; i < WoundSegments; i++)
            {
                int a = ring + i * 4, b = ring + (i + 1) % WoundSegments * 4;
                vh.AddTriangle(centre, a, b);                                      // burnt middle
                vh.AddTriangle(a, a + 1, b + 1); vh.AddTriangle(a, b + 1, b);      // darker -> blue edge
                vh.AddTriangle(a + 2, a + 3, b + 3); vh.AddTriangle(a + 2, b + 3, b + 2); // flame tongues
            }
        }

        static Color Fade(Color color, float alpha)
        {
            color.a *= alpha;
            return color;
        }

        static void DrawClaw(VertexHelper vh, Claw claw, FeelConfig c)
        {
            float reveal = Mathf.Clamp01(claw.Age / c.ClawDrawTime);
            float alpha = 1f - Mathf.Clamp01((claw.Age - c.ClawDrawTime - c.ClawHoldTime) / c.ClawFadeTime);
            for (int k = -1; k <= 1; k++)
            {
                float width = c.ClawWidth * (k == 0 ? 1f : 0.8f);
                Strip(vh, claw, k, reveal, width, c.ClawColor, alpha, c);
                Strip(vh, claw, k, reveal, width * 0.4f, c.ClawWoundColor, alpha, c); // raw middle of the cut
            }
        }

        // A tapered ribbon along one slash, drawn up to `reveal` of its length.
        static void Strip(VertexHelper vh, Claw claw, int k, float reveal, float width, Color color, float alpha, FeelConfig c)
        {
            int count = Mathf.Max(2, Mathf.CeilToInt(ClawSegments * reveal) + 1);
            color.a *= alpha;
            int start = vh.currentVertCount;
            for (int i = 0; i < count; i++)
            {
                float t = reveal * i / (count - 1);
                Vector2 p = ClawPoint(claw, k, t, c);
                Vector2 tangent = ClawPoint(claw, k, Mathf.Min(1f, t + 0.01f), c) - ClawPoint(claw, k, Mathf.Max(0f, t - 0.01f), c);
                Vector2 n = new Vector2(-tangent.y, tangent.x).normalized;
                float w = width * 0.5f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Clamp(t, 0.02f, 0.98f)), 0.6f);
                vh.AddVert(p + n * w, color, Vector2.zero);
                vh.AddVert(p - n * w, color, Vector2.zero);
                if (i == 0) continue;
                int a = start + (i - 1) * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a, a + 3, a + 2);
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
