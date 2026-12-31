using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// How Shatter looks. First a block of clear ice closes around the body, with crystals sprouting from its foot and frost
    /// spreading on the ground; cracks of light run over it, faster and faster. Then the flash: splinters fly everywhere and
    /// fall, some go straight to the enemies they hit, a cold wave runs on the ground and mist and glitter are left in the air.
    /// </summary>
    public class ShatterVisual
    {
        private static readonly Color Deep = new Color(0.20f, 0.55f, 0.90f).linear;
        private static readonly Color Ice = new Color(0.55f, 0.88f, 1f).linear;
        private static readonly Color Bright = new Color(0.93f, 0.99f, 1f).linear;
        private static readonly Vector3 Sun = new Vector3(0.45f, 0.8f, -0.4f).normalized;

        private const int Sides = 7;
        private const int Rings = 4;
        private const int Spikes = 11;
        private const int Cracks = 10;
        private const int CrackPoints = 8;
        private const int Splinters = 64;
        private const int WavePoints = 57;
        private const float Gravity = 15f;

        private static readonly float[] RingHeight = { -1.06f, -0.45f, 0.4f, 1.04f };
        private static readonly float[] RingWidth = { 1.55f, 1.72f, 1.62f, 1.22f };

        private readonly GlowDrawer drawer = new GlowDrawer("Shatter light");
        private readonly Vector3[] corners = new Vector3[Sides * Rings];
        private readonly Vector3[] line = new Vector3[WavePoints];
        private readonly float[] widths = new float[WavePoints];
        private readonly float[] alphas = new float[WavePoints];
        private readonly Vector3 half;
        private readonly float size;        // of the body, compared with one 1.4 m tall
        private readonly float seed;
        private float time;

        public ShatterVisual(Vector3 half)
        {
            this.half = half;
            size = Mathf.Clamp(half.magnitude / 0.95f, 0.6f, 2f);
            seed = Random.Range(0f, 100f);
        }

        public void Destroy() => drawer.Destroy();

        /// <summary>A number between 0 and 1 that is always the same for the same i.</summary>
        private float Chance(float i) => Mathf.Repeat(Mathf.Sin((i + seed) * 12.9898f) * 43758.547f, 1f);

        // ---------- the ice ----------

        /// <summary>'age' in seconds, 'fuse' from 0 to 1: at 1 it blows up.</summary>
        public void DrawIce(Vector3 center, float age, float fuse, float dt)
        {
            time += dt;
            if (!drawer.Begin(center)) return;
            float ground = GlowDrawer.GroundHeight(center, center.y - half.y);
            bool standing = center.y - half.y < ground + 0.6f;
            float cracked = Mathf.Clamp01((fuse - 0.42f) / 0.58f);

            // It trembles more and more.
            float shake = 0.035f * size * cracked * cracked;
            Vector3 place = center + new Vector3(Mathf.Sin(time * 71f), Mathf.Sin(time * 83f + 1f) * 0.5f, Mathf.Sin(time * 67f + 2f)) * shake;

            if (standing) DrawFrost(center, ground, Mathf.Clamp01(age / 0.5f));
            float beat = 0.6f + 0.4f * Mathf.Sin(time * (14f + 40f * cracked));
            drawer.Cover = 0.25f;
            drawer.Halo(center, size * (2f + 0.7f * cracked), Ice, 0.28f + 0.5f * cracked * beat, ground);
            drawer.Glow(place, size * 1.05f, Bright, cracked * cracked * (0.35f + 0.5f * beat));

            float grown = Grow(age / 0.34f);
            BuildBlock(place, grown);
            DrawBlock(place, false);
            if (standing) DrawSpikes(center, ground, age);
            DrawBlock(place, true);
            DrawCracks(place, grown, cracked, beat);
            DrawSnow(center, age, 1f);
            drawer.End(size * 5f);
        }

        /// <summary>From 0 to 1, going a little too far on the way.</summary>
        private static float Grow(float t)
        {
            t = Mathf.Clamp01(t) - 1f;
            return Mathf.Max(0f, 1f + 2.7f * t * t * t + 1.7f * t * t);
        }

        private void BuildBlock(Vector3 place, float grown)
        {
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Sides; s++)
                {
                    float angle = (s + 0.35f * r + 0.3f * Chance(r * 31 + s)) * Mathf.PI * 2f / Sides;
                    float wide = RingWidth[r] * (0.88f + 0.24f * Chance(r * 17 + s * 5 + 3)) * grown;
                    float high = (RingHeight[r] + 0.1f * (Chance(r * 7 + s * 11) - 0.5f)) * Mathf.Lerp(0.3f, 1f, grown);
                    corners[r * Sides + s] = place + new Vector3(Mathf.Cos(angle) * half.x * wide, half.y * high, Mathf.Sin(angle) * half.z * wide);
                }
        }

        private void DrawBlock(Vector3 place, bool front)
        {
            Vector3 top = place + new Vector3((Chance(1) - 0.5f) * half.x * 0.6f, half.y * 1.62f, (Chance(2) - 0.5f) * half.z * 0.6f);
            top = Vector3.Lerp(place, top, Mathf.Clamp01((corners[(Rings - 1) * Sides] - place).magnitude / Mathf.Max(0.01f, half.y * 0.9f)));
            for (int s = 0; s < Sides; s++)
            {
                int next = (s + 1) % Sides;
                for (int r = 0; r < Rings - 1; r++)
                {
                    Vector3 a = corners[r * Sides + s], b = corners[r * Sides + next], c = corners[(r + 1) * Sides + s], d = corners[(r + 1) * Sides + next];
                    Face(place, a, c, b, front, 1f);
                    Face(place, b, c, d, front, 1f);
                    if (front) Edge(place, a, c);
                }
                Vector3 e = corners[(Rings - 1) * Sides + s], f = corners[(Rings - 1) * Sides + next];
                Face(place, e, top, f, front, 1f);
                if (!front) continue;
                Edge(place, e, top);
                Edge(place, e, f);
            }
        }

        /// <summary>One facet of clear ice: brighter toward the sun and where it is seen edgewise, like glass.</summary>
        private void Face(Vector3 inside, Vector3 a, Vector3 b, Vector3 c, bool front, float alpha)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            Vector3 middle = (a + b + c) / 3f;
            if (Vector3.Dot(normal, middle - inside) < 0f) normal = -normal;
            Vector3 toEye = (drawer.Eye - middle).normalized;
            float facing = Vector3.Dot(normal, toEye);
            if (facing > 0f != front) return;

            float edgewise = 1f - Mathf.Abs(facing);
            float lit = 0.5f + 0.5f * Vector3.Dot(normal, Sun);
            Vector3 mirror = normal * (2f * facing) - toEye;
            float shine = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(mirror, Sun)), 12f);
            Color color = Color.Lerp(Deep, Ice, lit);
            color = Color.Lerp(color, Bright, Mathf.Clamp01(edgewise * edgewise * 0.55f + shine));
            drawer.Cover = front ? 0.8f : 0.9f;
            drawer.Triangle(a, b, c, color, alpha * (front ? 0.36f + 0.38f * edgewise + 0.6f * shine : 0.34f));
        }

        private void Edge(Vector3 inside, Vector3 a, Vector3 b)
        {
            Vector3 middle = (a + b) * 0.5f;
            if (Vector3.Dot(middle - inside, drawer.Eye - middle) < 0f) return;
            drawer.Cover = 0.5f;
            Thread(a, b, 0.02f * size, Bright, 0.7f);
        }

        private void Thread(Vector3 a, Vector3 b, float width, Color color, float alpha)
        {
            line[0] = a; line[1] = b;
            widths[0] = widths[1] = width;
            alphas[0] = alphas[1] = alpha;
            drawer.Strip(line, widths, alphas, 2, color);
        }

        /// <summary>Crystals leaning out all around the foot of the block, one after the other.</summary>
        private void DrawSpikes(Vector3 center, float ground, float age)
        {
            for (int i = 0; i < Spikes; i++)
            {
                float grown = Grow((age - 0.05f - 0.025f * i) / 0.26f);
                if (grown <= 0.02f) continue;
                float angle = (i + 0.6f * Chance(i + 40)) * Mathf.PI * 2f / Spikes;
                Vector3 out1 = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 foot = center + new Vector3(out1.x * half.x, 0f, out1.z * half.z) * (1.15f + 0.3f * Chance(i + 60));
                foot.y = GlowDrawer.GroundHeight(foot, ground) - 0.05f;
                float length = size * (0.42f + 0.75f * Chance(i + 80)) * grown;
                Vector3 way = (Vector3.up + out1 * (0.45f + 0.6f * Chance(i + 100))).normalized;
                Crystal(foot, foot + way * length, length * 0.2f, i);
            }
        }

        private void Crystal(Vector3 foot, Vector3 tip, float width, float turn)
        {
            Vector3 way = (tip - foot).normalized;
            Vector3 x = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized, y = Vector3.Cross(way, x);
            Vector3 waist = Vector3.Lerp(foot, tip, 0.55f);
            Vector3 inside = Vector3.Lerp(foot, tip, 0.4f);
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < 4; k++)
                {
                    Vector3 p = (x * Mathf.Cos(turn + k * Mathf.PI * 0.5f) + y * Mathf.Sin(turn + k * Mathf.PI * 0.5f)) * width;
                    Vector3 q = (x * Mathf.Cos(turn + (k + 1) * Mathf.PI * 0.5f) + y * Mathf.Sin(turn + (k + 1) * Mathf.PI * 0.5f)) * width;
                    Face(inside, foot + p * 0.75f, waist + p, foot + q * 0.75f, pass == 1, 1.5f);
                    Face(inside, foot + q * 0.75f, waist + p, waist + q, pass == 1, 1.5f);
                    Face(inside, waist + p, tip, waist + q, pass == 1, 1.5f);
                    if (pass == 1) Edge(inside, waist + p, tip);
                }
        }

        private void DrawCracks(Vector3 place, float grown, float cracked, float beat)
        {
            if (cracked <= 0f) return;
            for (int i = 0; i < Cracks; i++)
            {
                float run = Mathf.Clamp01((cracked - i * 0.055f) / 0.4f);
                if (run <= 0f) continue;
                float angle = Chance(i + 200) * Mathf.PI * 2f, high = Mathf.Lerp(-0.6f, 0.75f, Chance(i + 220));
                int count = Mathf.Max(2, Mathf.CeilToInt(run * CrackPoints));
                for (int k = 0; k < count; k++)
                {
                    float wide = Mathf.Lerp(1.72f, 1.35f, Mathf.Clamp01((high - 0.2f) / 0.85f)) * grown;
                    line[k] = place + new Vector3(Mathf.Cos(angle) * half.x * wide, half.y * high, Mathf.Sin(angle) * half.z * wide);
                    widths[k] = size * 0.042f * (1f - 0.8f * k / CrackPoints) * (0.6f + 0.6f * cracked);
                    alphas[k] = 0.75f + 0.25f * beat;
                    angle += (Chance(i * 13 + k * 3 + 300) - 0.5f) * 1.1f + (i % 2 == 0 ? 0.16f : -0.16f);
                    high += (Chance(i * 19 + k * 7 + 400) - 0.5f) * 0.5f;
                    high = Mathf.Clamp(high, -0.95f, 1f);
                }
                drawer.Cover = 0.4f;
                drawer.Strip(line, widths, alphas, count, Bright);
                for (int k = 0; k < count; k++)
                {
                    widths[k] *= 3.2f;
                    alphas[k] *= 0.4f;
                }
                drawer.Strip(line, widths, alphas, count, Ice);
            }
        }

        /// <summary>A star of frost spreading on the ground.</summary>
        private void DrawFrost(Vector3 center, float ground, float amount)
        {
            float radius = size * 1.75f * (1f - (1f - amount) * (1f - amount));
            drawer.Cover = 0.55f;
            for (int i = 0; i < 18; i++)
            {
                float angle = i * Mathf.PI * 2f / 18f + Chance(i + 500) * 0.25f;
                float length = radius * (0.6f + 0.55f * Chance(i + 520));
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 5f;
                    float bend = angle + 0.22f * Mathf.Sin(t * 5f + i);
                    Vector3 p = center + new Vector3(Mathf.Cos(bend), 0f, Mathf.Sin(bend)) * (length * t);
                    p.y = GlowDrawer.GroundHeight(p, ground) + 0.05f;
                    line[k] = p;
                    widths[k] = size * 0.13f * (1f - 0.85f * t);
                    alphas[k] = 0.6f * (1f - t * 0.6f);
                }
                drawer.Strip(line, widths, alphas, 6, i % 2 == 0 ? Bright : Ice);
            }
        }

        private void DrawSnow(Vector3 center, float age, float amount)
        {
            drawer.Cover = 0.5f;
            for (int i = 0; i < 26; i++)
            {
                float life = Mathf.Repeat(time * (0.45f + 0.03f * (i % 5)) + i * 0.381f, 1f);
                float angle = i * 2.4f + time * 0.7f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle) * half.x, Mathf.Lerp(1.5f, -1f, life) * half.y, Mathf.Sin(angle) * half.z) * (1.7f + 0.5f * Chance(i + 600));
                drawer.Glow(p, size * 0.04f, Bright, amount * Mathf.Sin(life * Mathf.PI) * Mathf.Clamp01(age * 4f));
            }
        }

        // ---------- the burst ----------

        /// <summary>'age' in seconds since the burst, 't' the same from 0 to 1.</summary>
        public void DrawBurst(Vector3 center, float age, float t, float reach, IReadOnlyList<Blast.Target> targets)
        {
            time += Time.deltaTime;
            if (!drawer.Begin(center)) return;
            float ground = GlowDrawer.GroundHeight(center, center.y - half.y);

            DrawWave(center, ground, reach, age);
            DrawMist(center, ground, age, t);
            DrawSplinters(center, ground, age, t);
            foreach (Blast.Target target in targets) DrawShot(center, target, age);

            float flash = 1f - Mathf.Clamp01(age / 0.24f);
            if (flash > 0f)
            {
                float grown = 1f - flash * flash;
                drawer.Cover = 0.3f;
                drawer.Halo(center, size * (1.6f + 3f * grown), Ice, flash, ground);
                drawer.Halo(center, size * (1.1f + 1.5f * grown), Bright, flash, ground);
                for (int i = 0; i < 12; i++)
                {
                    float angle = i * Mathf.PI / 6f + Chance(i + 700) * 0.4f;
                    Vector3 way = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.8f + 0.2f, Mathf.Sin(angle * 1.7f) * 0.6f).normalized;
                    Thread(center + way * (size * 0.5f * grown), center + way * (size * (1f + 3f * grown) * (0.6f + 0.6f * Chance(i + 720))), size * 0.05f * flash, Bright, flash);
                }
            }
            drawer.End(reach + 4f);
        }

        private void DrawSplinters(Vector3 center, float ground, float age, float t)
        {
            float fade = 1f - Mathf.Clamp01((t - 0.55f) / 0.45f);
            for (int i = 0; i < Splinters; i++)
            {
                float angle = i * 2.39996f, up = Mathf.Lerp(-0.25f, 1f, Chance(i + 800));
                float flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                Vector3 way = new Vector3(Mathf.Cos(angle) * flat, up, Mathf.Sin(angle) * flat);
                float speed = Mathf.Lerp(3.5f, 11.5f, Chance(i + 820));
                float slowed = (1f - Mathf.Exp(-1.6f * age)) / 1.6f;        // the air holds them back
                Vector3 p = center + new Vector3(way.x * half.x, way.y * half.y, way.z * half.z) + way * (speed * slowed) + Vector3.down * (0.5f * Gravity * age * age);

                float spin = age * (6f + 14f * Chance(i + 840)) + i;
                float floor = GlowDrawer.GroundHeight(p, ground) + 0.04f;
                bool lying = p.y <= floor;
                if (lying)
                {
                    p.y = floor;
                    spin = i;
                }
                float length = size * Mathf.Lerp(0.13f, 0.52f, Chance(i + 860) * Chance(i + 880));
                Vector3 x = new Vector3(Mathf.Cos(spin), lying ? 0.06f : Mathf.Sin(spin * 1.3f), Mathf.Sin(spin)).normalized;
                Vector3 y = Vector3.Cross(x, new Vector3(Mathf.Sin(spin * 0.7f), lying ? 1f : Mathf.Cos(spin * 0.9f), 0.3f)).normalized;
                Blade(p, x * length, y * (length * 0.38f), fade);

                if (lying || age > 0.45f || i % 2 != 0) continue;
                drawer.Cover = 0.3f;
                Vector3 back = p - (way * (speed * Mathf.Exp(-1.6f * age)) + Vector3.down * (Gravity * age)) * 0.045f;
                Thread(back, p, length * 0.16f, Ice, 0.6f * (1f - age / 0.45f));
            }
        }

        /// <summary>A splinter: a long four-sided flake, two shades, that glints when it turns to the light.</summary>
        private void Blade(Vector3 p, Vector3 along, Vector3 across, float alpha)
        {
            Vector3 normal = Vector3.Cross(along, across).normalized;
            float facing = Mathf.Abs(Vector3.Dot(normal, Sun));
            Color light = Color.Lerp(Ice, Bright, facing), dark = Color.Lerp(Deep, Ice, 0.35f + 0.5f * facing);
            Vector3 tail = p - along * 0.55f;
            drawer.Cover = 0.85f;
            drawer.Triangle(tail, p + across, p + along, light, 0.9f * alpha);
            drawer.Triangle(tail, p + along, p - across, dark, 0.8f * alpha);
            float glint = Mathf.Pow(facing, 10f);
            if (glint <= 0.05f) return;
            drawer.Cover = 0.2f;
            drawer.Glow(p, along.magnitude * 0.7f, Bright, glint * 0.9f * alpha);
        }

        /// <summary>The splinters that go straight to an enemy, and the ice that bursts on him.</summary>
        private void DrawShot(Vector3 center, Blast.Target target, float age)
        {
            Vector3 way = target.point - center;
            float flight = age / Mathf.Max(0.02f, target.arrival);
            if (flight < 1f)
            {
                Vector3 forward = way.normalized;
                Vector3 side = Vector3.Cross(Vector3.up, forward).normalized, up = Vector3.Cross(forward, side);
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * 2.4f;
                    Vector3 off = (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (0.35f * Mathf.Sin(flight * Mathf.PI) + 0.12f);
                    float at = Mathf.Clamp01(flight * (1f + 0.05f * i) - 0.03f * i);
                    Vector3 p = center + way * at + off;
                    drawer.Cover = 0.4f;
                    Thread(p - forward * Mathf.Min(1.3f, way.magnitude * at), p, 0.035f, Ice, 0.7f);
                    Blade(p, forward * 0.24f, side * 0.07f, 1f);
                }
                return;
            }

            float after = (age - target.arrival) / 0.4f;
            if (after >= 1f) return;
            float fade = 1f - after, grown = 1f - fade * fade;
            drawer.Cover = 0.3f;
            drawer.Glow(target.point, 0.35f + 0.9f * grown, Ice, 0.9f * fade);
            drawer.Glow(target.point, 0.4f * fade + 0.1f, Bright, fade);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 2.4f, up = Mathf.Sin(i * 1.9f);
                Vector3 out1 = new Vector3(Mathf.Cos(angle), up, Mathf.Sin(angle)).normalized;
                Vector3 p = target.point + out1 * (0.25f + 1.05f * grown) + Vector3.down * (0.5f * after * after);
                Blade(p, out1 * 0.13f, Vector3.Cross(out1, Vector3.up).normalized * 0.05f, fade);
            }
        }

        private void DrawWave(Vector3 center, float ground, float reach, float age)
        {
            float t = age / 0.5f;
            if (t >= 1f) return;
            float radius = reach * (1f - (1f - t) * (1f - t));
            drawer.Cover = 0.5f;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int k = 0; k < WavePoints; k++)
                {
                    float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                    float ragged = 1f + 0.02f * Mathf.Sin(angle * 5f + seed) + 0.012f * Mathf.Sin(angle * 9f);
                    Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (radius * ragged);
                    p.y = GlowDrawer.GroundHeight(p, ground) + 0.08f;
                    line[k] = p;
                    widths[k] = pass == 0 ? 0.36f * (1f - 0.5f * t) : 0.09f;
                    alphas[k] = (1f - t) * (pass == 0 ? 0.6f : 1f);
                }
                drawer.Strip(line, widths, alphas, WavePoints, pass == 0 ? Ice : Bright);
            }
        }

        private void DrawMist(Vector3 center, float ground, float age, float t)
        {
            float grown = 1f - Mathf.Exp(-4f * age);
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 2.4f + seed;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0.35f * Mathf.Sin(i * 1.7f) + 0.25f * age, Mathf.Sin(angle)) * (size * (0.4f + 1.5f * grown));
                drawer.Cover = 0.7f;
                drawer.Halo(p, size * (0.6f + 0.9f * grown), i % 3 == 0 ? Ice : Bright, 0.3f * (1f - t) * (1f - t), Mathf.Min(ground, p.y - 0.2f));
            }
            // Glitter that takes its time to come down.
            for (int i = 0; i < 46; i++)
            {
                float angle = i * 2.4f, far = Mathf.Lerp(0.5f, 2.9f, Chance(i + 900));
                Vector3 p = center + new Vector3(Mathf.Cos(angle) * far, Mathf.Lerp(-0.4f, 1.6f, Chance(i + 920)), Mathf.Sin(angle) * far) * (size * (0.35f + 0.75f * grown));
                p.y -= 0.55f * age * (0.6f + Chance(i + 940));
                p.y = Mathf.Max(p.y, GlowDrawer.GroundHeight(p, ground) + 0.03f);
                float twinkle = 0.5f + 0.5f * Mathf.Sin(time * 17f + i * 2.1f);
                drawer.Cover = 0.4f;
                drawer.Glow(p, size * 0.05f, Bright, (1f - t) * twinkle);
            }
        }
    }
}
