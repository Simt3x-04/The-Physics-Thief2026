using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// How MagneticCannon looks. While it loads, green coils close around the object and turn faster and faster, the lines of
    /// the field bend from one pole to the other and sparks and frost are drawn in. Then the ray: a bright straight line with
    /// two threads wound around it, that open and fade out, and a green ring on each enemy it has gone through.
    /// </summary>
    public class MagneticCannonVisual
    {
        /// <summary>A corner of the ray, and when it got there.</summary>
        public struct Knot
        {
            public Vector3 point;
            public float time;
        }

        private struct Hole
        {
            public Vector3 point, direction;
            public float time;
        }

        private static readonly Color Green = new Color(0.12f, 1f, 0.32f).linear;
        private static readonly Color Deep = new Color(0.02f, 0.55f, 0.22f).linear;
        private static readonly Color Light = new Color(0.78f, 1f, 0.80f).linear;
        private static readonly Color Frost = new Color(0.70f, 0.95f, 1f).linear;

        private const int Points = 41;
        private const int Sparks = 26;
        private const float HoleTime = 0.6f;

        private readonly GlowDrawer drawer = new GlowDrawer("Magnetic cannon light");
        private readonly List<Hole> holes = new List<Hole>();
        private readonly Vector3[] line = new Vector3[Points];
        private readonly float[] widths = new float[Points];
        private readonly float[] alphas = new float[Points];
        private readonly float size;
        private readonly float seed;
        private float turn;
        private float time;

        public MagneticCannonVisual(Vector3 half)
        {
            size = Mathf.Clamp(half.magnitude, 0.45f, 2.2f);
            seed = Random.Range(0f, 100f);
        }

        public void Destroy() => drawer.Destroy();

        public void AddHole(Vector3 point, Vector3 direction, float time) => holes.Add(new Hole { point = point, direction = direction, time = time });

        private float Chance(float i) => Mathf.Repeat(Mathf.Sin((i + seed) * 12.9898f) * 43758.547f, 1f);

        // ---------- loading ----------

        /// <summary>'t' from 0 to 1: at 1 it shoots.</summary>
        public void DrawLoading(Vector3 center, float t, float dt)
        {
            time += dt;
            turn += dt * (3f + 22f * t * t);
            if (!drawer.Begin(center)) return;
            float ground = GlowDrawer.GroundHeight(center, center.y - size);
            float shown = Mathf.Clamp01(t * 5f);
            float beat = 0.5f + 0.5f * Mathf.Sin(time * (20f + 40f * t));

            drawer.Cover = 0.2f;
            drawer.Halo(center, size * (3f - 0.8f * t), Green, shown * (0.18f + 0.4f * t), ground - 0.5f);

            // The lines of the field, from one pole to the other
            for (int i = 0; i < 8; i++)
            {
                float around = i * Mathf.PI * 0.25f + turn * 0.25f;
                Vector3 way = new Vector3(Mathf.Cos(around), 0f, Mathf.Sin(around));
                float wide = size * (1.9f - 0.7f * t) * (0.85f + 0.15f * Mathf.Sin(time * 5f + i));
                for (int k = 0; k < 21; k++)
                {
                    float angle = k / 20f * Mathf.PI;
                    float far = Mathf.Sin(angle);
                    line[k] = center + way * (wide * far * far) + Vector3.up * (Mathf.Cos(angle) * size * 1.25f * (0.6f + 0.4f * far));
                    widths[k] = 0.028f * size + 0.02f;
                    float run = Mathf.Repeat(k / 20f - time * 1.6f + i * 0.13f, 1f);     // light that runs along them
                    alphas[k] = shown * Mathf.Sin(angle) * (0.25f + 0.65f * run * run);
                }
                drawer.Cover = 0.25f;
                drawer.Strip(line, widths, alphas, 21, i % 2 == 0 ? Green : Deep);
            }

            // Three coils that close on it, each turning around its own axis
            for (int c = 0; c < 3; c++)
            {
                float close = Mathf.Clamp01(t * 1.5f - c * 0.12f);
                close = close * close * (3f - 2f * close);
                float radius = size * Mathf.Lerp(2.6f, 1.05f + 0.16f * c, close);
                Vector3 axis = Quaternion.Euler(turn * (32f + 9f * c), turn * (47f - 13f * c), c * 60f) * Vector3.up;
                Circle(center, axis, radius, 0.06f * size + 0.02f, shown * (0.35f + 0.6f * close), Green, 0.4f);
                Circle(center, axis, radius, 0.02f * size + 0.008f, shown * (0.3f + 0.7f * close), Light, 0.6f);
            }

            // What it draws in: green sparks, and the frost of the cold
            for (int i = 0; i < Sparks; i++)
            {
                float life = Mathf.Repeat(time * (1f + 0.6f * Chance(i)) + Chance(i + 50), 1f);
                float up = Mathf.Lerp(-0.7f, 1f, Chance(i + 100)), angle = i * 2.39996f + life * 2.5f, flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                Vector3 way = new Vector3(Mathf.Cos(angle) * flat, up, Mathf.Sin(angle) * flat);
                Vector3 p = center + way * (size * Mathf.Lerp(3f, 0.6f, life * life));
                p.y = Mathf.Max(p.y, ground + 0.05f);
                float alpha = shown * Mathf.Sin(life * Mathf.PI);
                bool cold = i % 3 == 0;
                drawer.Cover = 0.2f;
                if (cold) Star(p, 0.13f * size, Frost, alpha * (1f - 0.4f * t), i + time);
                else drawer.Glow(p, 0.075f * size, i % 2 == 0 ? Light : Green, alpha);
            }

            float full = Mathf.Clamp01((t - 0.7f) / 0.3f);      // about to shoot
            drawer.Cover = 0.3f;
            drawer.Glow(center, size * (1.1f + 0.25f * beat * full), Green, 0.25f * t + 0.45f * full);
            drawer.Glow(center, size * (0.6f + 0.2f * beat), Light, full * (0.4f + 0.5f * beat));
            drawer.End(size * 6f);
        }

        /// <summary>A small crystal: three thin lines crossed.</summary>
        private void Star(Vector3 p, float radius, Color color, float alpha, float spin)
        {
            Vector3 toEye = (drawer.Eye - p).normalized;
            Vector3 x = Vector3.Cross(Vector3.up, toEye).normalized, y = Vector3.Cross(toEye, x);
            for (int i = 0; i < 3; i++)
            {
                float angle = spin + i * Mathf.PI / 3f;
                Vector3 way = (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius;
                Segment(p - way, p + way, radius * 0.22f, radius * 0.22f, color, alpha, alpha);
            }
        }

        private void Circle(Vector3 center, Vector3 axis, float radius, float width, float alpha, Color color, float cover)
        {
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(axis, x).normalized;
            for (int k = 0; k < Points; k++)
            {
                float angle = k * Mathf.PI * 2f / (Points - 1f);
                line[k] = center + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius;
                widths[k] = width;
                alphas[k] = alpha;
            }
            drawer.Cover = cover;
            drawer.Strip(line, widths, alphas, Points, color);
        }

        private void Segment(Vector3 a, Vector3 b, float widthA, float widthB, Color color, float alphaA, float alphaB)
        {
            line[0] = a; line[1] = b;
            widths[0] = widthA; widths[1] = widthB;
            alphas[0] = alphaA; alphas[1] = alphaB;
            drawer.Strip(line, widths, alphas, 2, color);
        }

        // ---------- the ray ----------

        /// <summary>'knots' = where it has turned, 'head' = where it is now. Each piece fades out 'lasting' seconds after it has passed.</summary>
        public void DrawRay(IReadOnlyList<Knot> knots, Vector3 head, bool flying, float now, float lasting, float dt)
        {
            time += dt;
            if (!drawer.Begin(head)) return;
            float far = 4f;
            for (int i = 0; i < knots.Count; i++)
            {
                far = Mathf.Max(far, Vector3.Distance(head, knots[i].point) + 3f);
                bool last = i == knots.Count - 1;
                if (last && !flying) break;
                float ageA = (now - knots[i].time) / lasting;
                float ageB = last ? 0f : (now - knots[i + 1].time) / lasting;
                DrawPiece(knots[i].point, last ? head : knots[i + 1].point, ageA, ageB, i);
            }

            if (knots.Count > 0) DrawMuzzle(knots[0].point, (knots.Count > 1 ? knots[1].point : head) - knots[0].point, now - knots[0].time);
            foreach (Hole hole in holes) DrawHole(hole, (now - hole.time) / HoleTime);

            if (flying)
            {
                drawer.Cover = 0.35f;
                drawer.Halo(head, size * 2.2f, Green, 0.8f, Low(head));
                drawer.Glow(head, size * 1.05f, Light, 0.9f);
            }
            else if (knots.Count > 0)
            {
                float t = (now - knots[knots.Count - 1].time) / 0.35f;
                if (t < 1f)
                {
                    drawer.Cover = 0.3f;
                    drawer.Halo(head, size * (2.2f + 0.8f * t), Green, 0.8f * (1f - t), Low(head));
                    drawer.Glow(head, size * 1.05f * (1f - t), Light, 0.9f * (1f - t));
                }
            }
            drawer.End(far + 4f);
        }

        /// <summary>The ground under a glow, that must not be cut by it.</summary>
        private float Low(Vector3 p) => Mathf.Min(GlowDrawer.GroundHeight(p, p.y - size), p.y - 0.3f);

        private void DrawPiece(Vector3 a, Vector3 b, float ageA, float ageB, int index)
        {
            Vector3 way = b - a;
            float length = way.magnitude;
            if (length < 0.05f || ageB >= 1f) return;
            float leftA = 1f - Mathf.Clamp01(ageA), leftB = 1f - Mathf.Clamp01(ageB);
            float coreA = Mathf.Pow(leftA, 1.8f), coreB = Mathf.Pow(leftB, 1.8f);
            Vector3 forward = way / length;
            Vector3 x = Vector3.Cross(forward, Mathf.Abs(forward.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(forward, x);
            float thick = Mathf.Clamp(size * 0.45f, 0.2f, 0.5f);

            drawer.Cover = 0.3f;
            Segment(a, b, thick * 2.6f * leftA, thick * 2.6f * leftB, Deep, 0.75f * leftA, 0.75f * leftB);
            drawer.Cover = 0.55f;
            Segment(a, b, thick * 1.15f * leftA, thick * 1.15f * leftB, Green, 0.95f * leftA, 0.95f * leftB);
            drawer.Cover = 0.9f;
            Segment(a, b, thick * 0.6f * coreA, thick * 0.6f * coreB, Light, coreA, coreB);

            // Two threads around it, that open while they fade
            for (int s = 0; s < 2; s++)
            {
                for (int k = 0; k < Points; k++)
                {
                    float t = k / (Points - 1f);
                    float old = Mathf.Lerp(Mathf.Clamp01(ageA), Mathf.Clamp01(ageB), t);
                    float angle = t * length * 3.6f + s * Mathf.PI - time * 9f + index;
                    float radius = thick * (1.1f + 2.2f * old) * Mathf.Clamp01(Mathf.Min(t, 1f - t) * length * 1.5f);
                    line[k] = a + way * t + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius;
                    widths[k] = thick * 0.17f * (1f - 0.5f * old);
                    alphas[k] = 0.95f * (1f - old);
                }
                drawer.Cover = 0.45f;
                drawer.Strip(line, widths, alphas, Points, s == 0 ? Light : Green);
            }

            // Sparks that drift off
            int count = Mathf.Min(14, Mathf.CeilToInt(length * 1.8f));
            for (int i = 0; i < count; i++)
            {
                float t = (i + Chance(i + index * 31f)) / count;
                float old = Mathf.Lerp(ageA, ageB, t);
                if (old >= 1f) continue;
                float angle = i * 2.4f + index;
                Vector3 p = a + way * t + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * (thick * (0.6f + 4f * old)) + Vector3.up * (0.35f * old);
                drawer.Cover = 0.2f;
                drawer.Glow(p, 0.09f * (1f - 0.5f * old), i % 2 == 0 ? Light : Green, 1f - old);
            }
        }

        /// <summary>The blow of the shot: rings across the way it has gone.</summary>
        private void DrawMuzzle(Vector3 p, Vector3 way, float age)
        {
            float t = age / 0.45f;
            if (t >= 1f || way.sqrMagnitude < 0.0001f) return;
            Vector3 forward = way.normalized;
            float grown = 1f - (1f - t) * (1f - t);
            for (int i = 0; i < 3; i++)
                Circle(p + forward * (size * (0.4f + 0.9f * i) * grown), forward, size * (0.7f + (1.7f - 0.45f * i) * grown), 0.11f * size * (1f - t), (1f - t) * 0.9f, i == 0 ? Light : Green, 0.35f);
            drawer.Cover = 0.3f;
            drawer.Halo(p, size * (1.8f + 1.2f * grown), Green, (1f - t) * 0.8f, Low(p));
        }

        private void DrawHole(Hole hole, float t)
        {
            if (t < 0f || t >= 1f) return;
            float grown = 1f - (1f - t) * (1f - t) * (1f - t), left = 1f - t;
            Circle(hole.point, hole.direction, 0.35f + 1.15f * grown, 0.16f * left, left, Green, 0.45f);
            Circle(hole.point, hole.direction, 0.25f + 0.75f * grown, 0.06f * left, left, Light, 0.6f);
            drawer.Cover = 0.35f;
            drawer.Glow(hole.point, 0.95f * (1f - 0.4f * t), Light, left * left);
            Vector3 x = Vector3.Cross(hole.direction, Mathf.Abs(hole.direction.y) < 0.9f ? Vector3.up : Vector3.right).normalized, y = Vector3.Cross(hole.direction, x);
            for (int i = 0; i < 12; i++)        // splinters of light, out of the back
            {
                float angle = i * 2.39996f;
                Vector3 way = (hole.direction * (0.8f + Chance(i + 200)) + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * 0.7f) * (1.9f * grown);
                Segment(hole.point + way * 0.7f, hole.point + way, 0.01f, 0.05f * left, i % 2 == 0 ? Light : Green, 0f, left);
            }
        }
    }
}
