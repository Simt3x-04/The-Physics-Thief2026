using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// How Balloon looks. A striped hot air balloon swells above the body and carries it with four ropes, over the flame of a
    /// burner, with warm air and sparks rising all around; it gets redder, then it shines from the inside and trembles. Then
    /// the ball of fire: a flash, clouds of flame that swell and turn into smoke, embers, scraps of cloth that flutter down, and
    /// the shock wave: the edge of the ball, that rolls over the ground as a ring of fire and burns who it gets to.
    /// </summary>
    public class BalloonVisual
    {
        private static readonly Color Red = new Color(0.90f, 0.16f, 0.10f).linear;
        private static readonly Color Cream = new Color(1f, 0.90f, 0.68f).linear;
        private static readonly Color Flame = new Color(1f, 0.48f, 0.08f).linear;
        private static readonly Color Yellow = new Color(1f, 0.84f, 0.32f).linear;
        private static readonly Color White = new Color(1f, 0.97f, 0.84f).linear;
        private static readonly Color Ember = new Color(0.72f, 0.10f, 0.03f).linear;
        private static readonly Color Smoke = new Color(0.20f, 0.17f, 0.17f).linear;
        private static readonly Color Rope = new Color(0.36f, 0.22f, 0.12f).linear;
        private static readonly Vector3 Sun = new Vector3(0.45f, 0.8f, -0.4f).normalized;

        private const int Sides = 24;           // two for each stripe
        private const int Rings = 11;
        private const int Clouds = 34;
        private const int Embers = 70;
        private const int Scraps = 26;
        private const int WavePoints = 57;
        private const int Rollers = 66;         // puffs of the ring of fire

        private readonly GlowDrawer drawer = new GlowDrawer("Balloon light");
        private readonly Vector3[] skin = new Vector3[Sides * Rings];
        private readonly Vector3[] line = new Vector3[WavePoints];
        private readonly Vector3[] inner = new Vector3[WavePoints];
        private readonly float[] widths = new float[WavePoints];
        private readonly float[] alphas = new float[WavePoints];
        private readonly Vector3 half;
        private readonly float size;        // of the balloon: a little larger than the body
        private readonly float seed;
        private float time;
        private Vector3 lean;               // up to 1: where the wind of the flight bends it

        public BalloonVisual(Vector3 half)
        {
            this.half = half;
            size = Mathf.Clamp(half.magnitude * 0.95f, 0.65f, 1.6f);
            seed = Random.Range(0f, 100f);
        }

        public void Destroy() => drawer.Destroy();

        /// <summary>A number between 0 and 1 that is always the same for the same i.</summary>
        private float Chance(float i) => Mathf.Repeat(Mathf.Sin((i + seed) * 12.9898f) * 43758.547f, 1f);

        // ---------- the balloon ----------

        /// <summary>'hot' goes from 0 to 1: at 1 it blows up. 'drift' = its speed over the ground: the balloon and the air stay behind.</summary>
        public void DrawBalloon(Vector3 body, float age, float hot, Vector3 drift, float dt)
        {
            time += dt;
            if (!drawer.Begin(body)) return;
            float ground = GlowDrawer.GroundHeight(body, body.y - half.y);
            float near = Mathf.Clamp01((hot - 0.72f) / 0.28f);      // about to blow up
            float beat = 0.5f + 0.5f * Mathf.Sin(time * (9f + 32f * near));

            drawer.Cover = 0.2f;
            drawer.Halo(body + Vector3.up * (half.y + size), size * (2.6f + near), Flame, 0.22f + 0.2f * hot + 0.35f * near * beat, ground);
            lean = Vector3.Lerp(lean, Vector3.ClampMagnitude(drift * -0.05f, 1f), Mathf.Clamp01(dt * 6f));
            DrawWarmAir(body, age);

            float inflated = Swell(age / 0.75f);
            float radius = size * inflated * (1f + 0.1f * hot + 0.22f * near + 0.035f * near * beat);
            Vector3 swing = new Vector3(Mathf.Sin(age * 1.9f + 0.6f), 0f, Mathf.Cos(age * 1.5f + 0.6f)) * (0.12f * size);
            Vector3 shake = new Vector3(Mathf.Sin(time * 73f), Mathf.Sin(time * 61f), Mathf.Sin(time * 67f + 2f)) * (0.03f * size * near);
            Vector3 neck = body + Vector3.up * (half.y + 0.34f * size) + swing * 0.5f + shake + lean * (0.3f * size);
            Vector3 middle = neck + Vector3.up * (radius * (1.28f - 0.22f * lean.sqrMagnitude)) + swing * 0.5f + lean * (0.75f * radius);

            DrawRopes(body, neck, radius);
            BuildSkin(neck, middle, radius);
            DrawSkin(middle, false, hot, near, beat);
            DrawBurner(neck, radius, inflated, near);
            DrawSkin(middle, true, hot, near, beat);
            drawer.Cover = 0.15f;
            drawer.Glow(middle, radius * 1.25f, Yellow, near * (0.35f + 0.55f * beat));
            drawer.End(size * 8f);
        }

        /// <summary>It fills with a couple of wobbles.</summary>
        private static float Swell(float t)
        {
            t = Mathf.Max(0f, t);
            return 1f - Mathf.Exp(-4.2f * t) * Mathf.Cos(t * 7.5f);
        }

        private void BuildSkin(Vector3 neck, Vector3 middle, float radius)
        {
            for (int r = 0; r < Rings; r++)
            {
                // From the top (0) to the open neck (1): a ball that narrows below, like a drop upside down.
                float t = r / (Rings - 1f);
                float angle = t * Mathf.PI * 0.86f;
                float wide = Mathf.Sin(angle), high = Mathf.Cos(angle);
                float narrow = Mathf.Clamp01((t - 0.55f) / 0.45f);
                wide = Mathf.Lerp(wide, 0.24f, narrow * narrow);
                Vector3 ring = high >= 0f ? middle + Vector3.up * (high * radius) : Vector3.Lerp(middle, neck, Mathf.Clamp01(-high / 0.905f));
                for (int s = 0; s < Sides; s++)
                {
                    float turn = s * Mathf.PI * 2f / Sides + 0.25f * Mathf.Sin(time * 0.6f);
                    float seam = 1f - 0.045f * (s % 4 == 0 ? 1f : 0f);       // drawn in where the stripes are sewn
                    float ripple = 1f + 0.015f * Mathf.Sin(turn * 3f + time * 6f + t * 5f);
                    skin[r * Sides + s] = ring + new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)) * (radius * wide * seam * ripple);
                }
            }
        }

        private void DrawSkin(Vector3 middle, bool front, float hot, float near, float beat)
        {
            for (int r = 0; r < Rings - 1; r++)
            {
                float low = r / (Rings - 2f);
                for (int s = 0; s < Sides; s++)
                {
                    int next = (s + 1) % Sides;
                    Vector3 a = skin[r * Sides + s], b = skin[r * Sides + next], c = skin[(r + 1) * Sides + s], d = skin[(r + 1) * Sides + next];
                    Vector3 center = (a + b + c + d) * 0.25f;
                    Vector3 normal = Vector3.Cross(d - a, c - b).normalized;
                    if (Vector3.Dot(normal, center - middle) < 0f) normal = -normal;
                    float facing = Vector3.Dot(normal, (drawer.Eye - center).normalized);
                    if (facing > 0f != front) continue;

                    bool band = r == 4 || r == 5;
                    Color cloth = band ? Yellow : s % 8 < 4 ? Red : Cream;
                    float lit = 0.42f + 0.5f * Mathf.Clamp01(0.5f + 0.5f * Vector3.Dot(normal, Sun)) + 0.18f * facing;
                    Color color = new Color(cloth.r * lit, cloth.g * lit, cloth.b * lit);
                    // The fire inside shines through, first below and then everywhere.
                    float inside = Mathf.Clamp01(0.55f * low * low * (0.6f + 0.6f * hot) + 0.35f * hot * hot + near * (0.35f + 0.4f * beat));
                    color = Color.Lerp(color, Color.Lerp(Flame, White, near * beat), inside);
                    drawer.Cover = 1f;
                    drawer.Triangle(a, c, b, color, front ? 0.97f : 1f);
                    drawer.Triangle(b, c, d, color, front ? 0.97f : 1f);
                }
            }
        }

        private void DrawRopes(Vector3 body, Vector3 neck, float radius)
        {
            drawer.Cover = 0.95f;
            for (int i = 0; i < 4; i++)
            {
                float angle = (i + 0.5f) * Mathf.PI * 0.5f;
                Vector3 way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 low = body + new Vector3(way.x * half.x * 0.75f, half.y * 0.55f, way.z * half.z * 0.75f);
                Thread(low, neck + way * (radius * 0.26f), 0.035f * size, Rope, 1f);
            }
        }

        private void DrawBurner(Vector3 neck, float radius, float inflated, float near)
        {
            float strong = Mathf.Clamp01(inflated) * (1f + 0.5f * near);
            for (int i = 0; i < 5; i++)
            {
                float flicker = 0.75f + 0.25f * Mathf.Sin(time * (23f + i * 4f) + i * 1.7f);
                float tall = size * (0.75f - 0.09f * i) * flicker * strong;
                Vector3 foot = neck + new Vector3(Mathf.Sin(i * 2.4f), 0f, Mathf.Cos(i * 2.4f)) * (0.06f * size) - Vector3.up * (0.12f * size);
                for (int k = 0; k < 7; k++)
                {
                    float t = k / 6f;
                    line[k] = foot + new Vector3(Mathf.Sin(time * 17f + t * 4f + i) * 0.07f * t, t, Mathf.Cos(time * 15f + t * 4f + i) * 0.07f * t) * tall;
                    widths[k] = size * 0.17f * Mathf.Sin(Mathf.Sqrt(0.06f + 0.94f * t) * Mathf.PI) * (1f - 0.12f * i);
                    alphas[k] = 1f - t * 0.6f;
                }
                drawer.Cover = 0.4f;
                drawer.Strip(line, widths, alphas, 7, i < 2 ? Flame : i < 4 ? Yellow : White);
            }
            drawer.Cover = 0.2f;
            drawer.Glow(neck, radius * 0.75f, Flame, 0.6f * Mathf.Clamp01(strong));
        }

        /// <summary>Warm air winding up around the body, and sparks.</summary>
        private void DrawWarmAir(Vector3 body, float age)
        {
            float shown = Mathf.Clamp01(age * 3f);
            float ground = GlowDrawer.GroundHeight(body, body.y - half.y);
            float foot = Mathf.Max(ground + 0.05f, body.y - half.y - 2.4f);
            for (int i = 0; i < 6; i++)
            {
                float life = Mathf.Repeat(time * 0.75f + i / 6f, 1f);
                for (int k = 0; k < 14; k++)
                {
                    float t = Mathf.Clamp01(life * 1.25f - k * 0.02f);
                    float angle = i * 2.4f + t * 5f;
                    Vector3 p = body + new Vector3(Mathf.Cos(angle) * half.x, 0f, Mathf.Sin(angle) * half.z) * Mathf.Lerp(2.1f, 1.35f, t) + lean * (3f * (1f - t));
                    p.y = Mathf.Lerp(foot, body.y + half.y, t);
                    line[k] = p;
                    widths[k] = size * 0.045f * Mathf.Sin(k / 13f * Mathf.PI);
                    alphas[k] = shown * Mathf.Sin(life * Mathf.PI) * 0.75f;
                }
                drawer.Cover = 0.3f;
                drawer.Strip(line, widths, alphas, 14, i % 2 == 0 ? Flame : Yellow);
            }
            for (int i = 0; i < 22; i++)
            {
                float life = Mathf.Repeat(time * (0.5f + 0.05f * (i % 5)) + i * 0.381f, 1f);
                float angle = i * 2.4f + time;
                Vector3 p = body + new Vector3(Mathf.Cos(angle) * half.x, 0f, Mathf.Sin(angle) * half.z) * (1.2f + 0.9f * Chance(i)) + lean * (2.5f * life);
                p.y = Mathf.Lerp(Mathf.Max(foot, body.y - half.y * 1.4f), body.y + half.y * 1.6f, life);
                drawer.Cover = 0.2f;
                drawer.Glow(p, size * 0.05f, i % 3 == 0 ? White : Yellow, shown * Mathf.Sin(life * Mathf.PI));
            }
        }

        private void Thread(Vector3 a, Vector3 b, float width, Color color, float alpha)
        {
            line[0] = a; line[1] = b;
            widths[0] = widths[1] = width;
            alphas[0] = alphas[1] = alpha;
            drawer.Strip(line, widths, alphas, 2, color);
        }

        // ---------- the fire ----------

        /// <summary>'age' in seconds since the blast, 't' the same from 0 to 1. The ball grows up to 'reach' at 'speed' (m/s).</summary>
        public void DrawFire(Vector3 center, float age, float t, float reach, float speed, IReadOnlyList<Blast.Target> targets)
        {
            time += Time.deltaTime;
            if (!drawer.Begin(center)) return;
            float ground = GlowDrawer.GroundHeight(center, center.y - half.y);
            Vector3 middle = center + Vector3.up * (half.y * 0.6f);

            DrawWave(center, ground, Mathf.Min(reach, Mathf.Max(0f, age - Blast.Delay) * speed), reach, age - Blast.Delay, speed);
            DrawClouds(middle, ground, reach, age, true);
            DrawClouds(middle, ground, reach, age, false);
            foreach (Blast.Target target in targets) DrawScorch(target, age);
            DrawEmbers(middle, ground, age, t);
            DrawScraps(middle + Vector3.up * size, ground, age, t);

            float flash = 1f - Mathf.Clamp01(age / 0.22f);
            if (flash > 0f)
            {
                float grown = 1f - flash * flash;
                drawer.Cover = 0.3f;
                drawer.Halo(middle, 2.4f + 3.6f * grown, Yellow, flash, ground);
                drawer.Halo(middle, 1.4f + 1.9f * grown, White, flash, ground);
            }
            drawer.End(reach + 6f);
        }

        /// <summary>The ball itself. The large dark clouds are behind, the small bright ones in front.</summary>
        private void DrawClouds(Vector3 middle, float ground, float reach, float age, bool behind)
        {
            for (int i = 0; i < Clouds; i++)
            {
                bool dark = i % 2 == 0;
                if (dark != behind) continue;
                float late = 0.1f * Chance(i + 40);
                float life = (age - late) / (dark ? 1.45f : 0.85f + 0.25f * Chance(i + 60));
                if (life <= 0f || life >= 1f) continue;

                float up = Mathf.Lerp(-1f, 0.85f, Chance(i + 80));      // a good part goes down, on the enemies
                float angle = i * 2.39996f, flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                Vector3 way = new Vector3(Mathf.Cos(angle) * flat, up, Mathf.Sin(angle) * flat);
                float far = reach * (dark ? 0.6f : 0.48f) * (0.45f + 0.65f * Chance(i + 100)) * (1f - Mathf.Exp(-7f * life));
                Vector3 p = middle + way * far + Vector3.up * (1.5f * life * life);
                float radius = reach * (dark ? 0.27f : 0.2f) * (0.7f + 0.5f * Chance(i + 120)) * (0.45f + 0.75f * (1f - Mathf.Exp(-6f * life)));
                p.y = Mathf.Max(p.y, ground + radius * 0.35f);

                Color color;
                if (life < 0.18f) color = Color.Lerp(White, Yellow, life / 0.18f);
                else if (life < 0.42f) color = Color.Lerp(Yellow, Flame, (life - 0.18f) / 0.24f);
                else if (life < 0.66f) color = Color.Lerp(Flame, Ember, (life - 0.42f) / 0.24f);
                else color = Color.Lerp(Ember, Smoke, (life - 0.66f) / 0.2f);
                float alpha = Mathf.Clamp01(life * 12f) * Mathf.Clamp01((1f - life) * 2.6f);
                drawer.Cover = life < 0.42f ? 0.75f : 0.95f;
                drawer.Halo(p, radius * 1.45f, color, alpha, Mathf.Min(ground - 0.3f, p.y - 0.3f));
                if (life > 0.55f) continue;
                drawer.Cover = 0.4f;    // the hot heart of the cloud, a little up
                drawer.Glow(p + Vector3.up * (radius * 0.18f), radius * 0.72f, life < 0.25f ? White : Yellow, alpha * (1f - life / 0.55f));
            }
        }

        private void DrawEmbers(Vector3 middle, float ground, float age, float t)
        {
            float fade = 1f - Mathf.Clamp01((t - 0.45f) / 0.55f);
            for (int i = 0; i < Embers; i++)
            {
                float up = Mathf.Lerp(-0.2f, 1f, Chance(i + 800)), angle = i * 2.39996f, flat = Mathf.Sqrt(Mathf.Max(0f, 1f - up * up));
                Vector3 way = new Vector3(Mathf.Cos(angle) * flat, up, Mathf.Sin(angle) * flat);
                float speed = Mathf.Lerp(4f, 13f, Chance(i + 820));
                float slowed = (1f - Mathf.Exp(-1.9f * age)) / 1.9f;
                Vector3 p = middle + way * (speed * slowed) + Vector3.down * (4.5f * age * age);
                float floor = GlowDrawer.GroundHeight(p, ground) + 0.05f;
                bool lying = p.y <= floor;
                if (lying) p.y = floor;
                float glow = fade * (0.65f + 0.35f * Mathf.Sin(time * 20f + i * 2.3f));
                drawer.Cover = 0.3f;
                drawer.Glow(p, 0.13f, Flame, glow);
                drawer.Glow(p, 0.055f, White, glow);
                if (lying || age > 0.6f) continue;
                Vector3 back = (way * (speed * Mathf.Exp(-1.9f * age)) + Vector3.down * (9f * age)) * 0.06f;
                Thread(p - back, p, 0.04f, Yellow, 0.8f * (1f - age / 0.6f));
            }
        }

        /// <summary>What is left of the cloth: red and cream rags that swing as they come down, burning at the edge.</summary>
        private void DrawScraps(Vector3 from, float ground, float age, float t)
        {
            float fade = 1f - Mathf.Clamp01((t - 0.75f) / 0.25f);
            for (int i = 0; i < Scraps; i++)
            {
                float angle = i * 2.39996f, up = Mathf.Lerp(0f, 1f, Chance(i + 900));
                Vector3 way = new Vector3(Mathf.Cos(angle), up, Mathf.Sin(angle)).normalized;
                float slowed = (1f - Mathf.Exp(-3.2f * age)) / 3.2f;
                Vector3 p = from + way * (size * 0.8f + Mathf.Lerp(4f, 11f, Chance(i + 920)) * slowed) + Vector3.down * (1.7f * age * age / (0.45f + age));
                p += new Vector3(Mathf.Sin(age * 5f + i), 0f, Mathf.Cos(age * 4f + i)) * (0.2f * Mathf.Clamp01(age * 2f));
                float floor = GlowDrawer.GroundHeight(p, ground) + 0.05f;
                bool lying = p.y <= floor;
                if (lying) p.y = floor;
                float spin = lying ? i : age * (3f + 5f * Chance(i + 940)) + i;
                float wide = size * Mathf.Lerp(0.14f, 0.36f, Chance(i + 960));
                Vector3 x = new Vector3(Mathf.Cos(spin), lying ? 0f : 0.7f * Mathf.Sin(spin * 1.3f), Mathf.Sin(spin)).normalized * wide;
                Vector3 y = Vector3.Cross(x, new Vector3(Mathf.Sin(spin * 0.7f), lying ? 1f : Mathf.Cos(spin), 0.4f)).normalized * (wide * 0.7f);
                float lit = 0.55f + 0.45f * Mathf.Abs(Vector3.Dot(Vector3.Cross(x, y).normalized, Sun));
                Color cloth = i % 2 == 0 ? Red : Cream;
                Color color = new Color(cloth.r * lit, cloth.g * lit, cloth.b * lit);
                drawer.Cover = 1f;
                drawer.Triangle(p - x - y * 0.6f, p + x * 0.8f - y, p + x * 0.5f + y, color, fade);
                drawer.Triangle(p - x - y * 0.6f, p + x * 0.5f + y, p - x * 0.6f + y * 0.7f, color, fade);
                drawer.Cover = 0.2f;
                Thread(p + x * 0.8f - y, p + x * 0.5f + y, 0.03f, Yellow, fade * (1f - t));
            }
        }

        /// <summary>The flames that stay for a moment on an enemy after the wave has gone over him.</summary>
        private void DrawScorch(Blast.Target target, float age)
        {
            float after = (age - target.arrival) / 0.6f;
            if (after < 0f || after >= 1f) return;
            for (int i = 0; i < 12; i++)
            {
                float angle = i * 2.4f + 0.4f * Mathf.Sin(time * 9f + i);
                Vector3 p = target.point + new Vector3(Mathf.Cos(angle) * 0.5f, Mathf.Lerp(-0.7f, 0.6f, Chance(i + 300)) + 1.1f * after, Mathf.Sin(angle) * 0.5f);
                drawer.Cover = 0.5f;
                drawer.Glow(p, 0.42f * (1f - 0.6f * after), after < 0.3f ? Yellow : i % 3 == 0 ? Ember : Flame, 0.85f * (1f - after));
            }
        }

        /// <summary>
        /// The edge of the blast: the fire fills it up to a shell of hot air and, where it touches the ground, a ring of flames
        /// rolls outward. 'radius' is where it is now: the enemies are hurt when it gets to them.
        /// </summary>
        private void DrawWave(Vector3 center, float ground, float radius, float reach, float age, float speed)
        {
            float t = radius / reach;
            float after = Mathf.Clamp01((age - reach / speed) / 0.45f);     // seconds since it has stopped, from 0 to 1
            if (radius <= 0.1f || after >= 1f) return;

            // The shell, as seen from here
            float seen = (1f - 0.55f * t) * (1f - Mathf.Clamp01(after * 3f));
            Vector3 toEye = (drawer.Eye - center).normalized;
            Vector3 x = Vector3.Cross(Vector3.up, toEye).normalized, y = Vector3.Cross(toEye, x);
            if (seen > 0f)
            {
                for (int k = 0; k < WavePoints; k++)
                {
                    float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                    Vector3 p = center + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius;
                    line[k] = p;
                    widths[k] = 0.6f + 0.5f * t;
                    alphas[k] = 0.4f * seen * GlowDrawer.AboveGround(p.y, ground, ground + 1f);
                }
                drawer.Cover = 0.3f;
                drawer.Strip(line, widths, alphas, WavePoints, Flame);
                drawer.Cover = 0.55f;
                drawer.Halo(center, radius * 1.25f, Flame, Mathf.Clamp01(1.5f * seen), Mathf.Min(ground - 1f, center.y - 1f));
            }

            // The ring of fire on the ground: it starts when the ball gets down there
            float high = Mathf.Max(0f, center.y - ground);
            if (radius <= high) return;
            float ring = Mathf.Sqrt(radius * radius - high * high) + 0.5f * after;
            float fade = (1f - after) * Mathf.Clamp01(ring / 2f);      // not a small ball at the beginning
            for (int k = 0; k < WavePoints; k++)
            {
                float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * (ring * (1f + 0.02f * Mathf.Sin(angle * 6f + seed)));
                Vector3 q = center + (p - center) * Mathf.Max(0f, 1f - 1.4f / ring);
                p.y = GlowDrawer.GroundHeight(p, ground) + 0.08f;
                q.y = GlowDrawer.GroundHeight(q, ground) + 0.08f;
                line[k] = p;
                inner[k] = q;
                alphas[k] = 0.8f * fade;
            }
            drawer.Cover = 0.5f;
            drawer.Band(inner, line, alphas, WavePoints, Flame);
            for (int i = 0; i < Rollers; i++)
            {
                float angle = i * Mathf.PI * 2f / Rollers + 0.1f * Chance(i + 500);
                int row = i % 3;        // the first one is the front, the others follow
                float far = ring * (1f - 0.16f * row) * (0.96f + 0.08f * Chance(i + 520));
                float wide = Mathf.Lerp(0.55f, 1f, Chance(i + 540)) * (0.6f + 0.5f * t) * (1f + 0.4f * after);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far;
                p.y = GlowDrawer.GroundHeight(p, ground) + wide * 0.85f + (0.7f * after + 0.12f * Mathf.Sin(time * 16f + i * 1.7f));
                Color color = after > 0.35f ? Color.Lerp(Flame, Ember, (after - 0.35f) / 0.5f) : row == 0 ? Yellow : Flame;
                drawer.Cover = 0.6f;
                drawer.Glow(p, wide, color, 0.9f * fade);
                drawer.Cover = 0.3f;
                drawer.Glow(p, wide * 0.5f, row == 0 ? White : Yellow, 0.7f * fade * fade);
            }
        }
    }
}
