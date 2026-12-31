using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// How the black hole looks: a black ball that lets nothing out, a ring of light bent around it, a disc of glowing
    /// matter spinning faster and faster toward the middle, streaks and dust sucked in from all around, waves closing in
    /// on the ground. It opens with a jolt and ends falling into itself, with a flash. When it burns its violet turns to fire:
    /// flames all around the ball, that the disc drags along, and the heat of FireAura. BlackHole moves it.
    /// </summary>
    public class BlackHoleVisual
    {
        private static readonly Color Black = new Color(0f, 0f, 0f);
        private readonly Color Deep = new Color(0.30f, 0.07f, 0.72f).linear;
        private readonly Color Violet = new Color(0.62f, 0.25f, 1f).linear;
        private readonly Color Amber = new Color(1f, 0.56f, 0.22f).linear;
        private static readonly Color White = new Color(1f, 0.93f, 0.86f).linear;

        private const int DiscPoints = 97;
        private const int Bands = 6;
        private const int Streaks = 64;
        private const int StreakPoints = 18;
        private const int Dust = 70;

        private readonly Vector3[] a = new Vector3[DiscPoints];
        private readonly Vector3[] b = new Vector3[DiscPoints];
        private readonly float[] widths = new float[DiscPoints];
        private readonly float[] alphas = new float[DiscPoints];
        private readonly GlowDrawer drawer = new GlowDrawer("BlackHole light");
        private readonly FireAura fire;     // null if it does not burn
        private float age;

        public BlackHoleVisual(bool burning)
        {
            if (!burning) return;
            fire = new FireAura();
            Deep = FireAura.Ember;
            Violet = FireAura.Flame;
            Amber = FireAura.Yellow;
        }

        public void Destroy() => drawer.Destroy();

        /// <summary>
        /// 'size' is the radius of the black ball now (0 = closed), 'full' the one when it is wide open, 'reach' how far it
        /// pulls, 'burnReach' how far it sets fire. 'flash' goes from 0 to 1 after it has closed.
        /// </summary>
        public void Draw(Vector3 center, float size, float full, float reach, float burnReach, float flash, float dt)
        {
            age += dt;
            if (!drawer.Begin(center)) return;
            float open = full > 0f ? size / full : 0f;
            fire?.Advance(dt);

            if (open > 0.01f)
            {
                DrawWaves(center, full, reach, Mathf.Clamp01(open));
                fire?.DrawHeat(drawer, center, GlowDrawer.GroundHeight(center, center.y - 1.7f), burnReach * Mathf.Clamp01(open), Mathf.Clamp01(open), true);
                DrawStreaks(center, size, reach, Mathf.Clamp01(open));

                // The ball is a disc in front of its middle, so that it also hides the object it swallows.
                Vector3 toEye = drawer.Eye - center;
                float distance = toEye.magnitude;
                toEye = distance > 0.01f ? toEye / distance : Vector3.forward;
                float ahead = Mathf.Min(full, distance * 0.4f);
                float smaller = distance > 0.01f ? 1f - ahead / distance : 1f;
                Vector3 front = center + toEye * ahead;

                drawer.Cover = 1f;
                float ground = GlowDrawer.GroundHeight(center, center.y - 1.7f);
                drawer.Halo(center, size * 5f, Black, 0.6f, ground);
                drawer.Cover = 0.3f;
                drawer.Halo(center, size * 5.5f, Deep, 0.7f, ground);

                // The disc always leans toward whoever looks at it, and rolls slowly.
                Vector3 aside = Vector3.Cross(Vector3.up, toEye).normalized;
                Vector3 level = Vector3.Cross(aside, Vector3.up);
                Vector3 normal = (Vector3.up + level * (0.2f + 0.05f * Mathf.Sin(age * 1.7f)) + aside * (0.24f * Mathf.Sin(age * 1.1f + 0.6f))).normalized;
                DrawDisc(center, normal, toEye, size, false);
                if (fire != null)
                {
                    fire.DrawFlames(drawer, center, Vector3.one * (size * 1.15f), Mathf.Clamp01(open), 60, false);
                    DrawDraggedFire(center, normal, toEye, size, Mathf.Clamp01(open));
                }
                DrawBentLight(front, toEye, size * smaller);
                drawer.Cover = 1f;
                drawer.Disc(front, size * smaller, Black, 1f);
                DrawEdge(front, toEye, size * smaller);
                DrawDisc(center, normal, toEye, size, true);
            }
            if (flash > 0f && flash < 1f) DrawFlash(center, full, flash);
            drawer.End(reach + 4f);
        }

        // ---------- the disc of matter ----------

        /// <summary>The half behind the ball or the one in front of it. The side that comes toward the camera is brighter.</summary>
        private void DrawDisc(Vector3 center, Vector3 normal, Vector3 toEye, float size, bool inFront)
        {
            drawer.Cover = 0.75f;
            Vector3 x = Vector3.Cross(normal, toEye).normalized;
            Vector3 y = Vector3.Cross(x, normal);       // toward the camera, on the disc
            float from = inFront ? 0f : Mathf.PI;
            for (int band = 0; band < Bands; band++)
            {
                float t = band / (Bands - 1f);
                float middle = Mathf.Lerp(1.3f, 3.1f, t), half = Mathf.Lerp(0.3f, 0.6f, t);
                float spin = age * 9f * Mathf.Pow(1.35f / middle, 1.5f);
                Color color = t < 0.5f ? Color.Lerp(White, Amber, t * 2f) : Color.Lerp(Amber, Violet, t * 2f - 1f);
                for (int k = 0; k < DiscPoints; k++)
                {
                    float angle = from + k / (DiscPoints - 1f) * Mathf.PI;
                    Vector3 way = x * Mathf.Cos(angle) + y * Mathf.Sin(angle);
                    a[k] = center + way * (size * (middle - half));
                    b[k] = center + way * (size * (middle + half));

                    float swirl = angle + spin;
                    float clouds = 0.72f + 0.22f * Mathf.Sin(swirl * 3f + band * 2.1f) + 0.2f * Mathf.Sin(swirl * 7f - band * 1.3f + 0.7f);
                    float toward = 0.95f + 0.3f * Mathf.Cos(angle);
                    alphas[k] = Mathf.Clamp01(clouds * toward * Mathf.Lerp(1.1f, 0.6f, t));
                }
                drawer.Band(a, b, alphas, DiscPoints, color);
            }
        }

        /// <summary>Long flames at the edge of the disc, bent by the spin and torn away toward the ball.</summary>
        private void DrawDraggedFire(Vector3 center, Vector3 normal, Vector3 toEye, float size, float amount)
        {
            Vector3 x = Vector3.Cross(normal, toEye).normalized, y = Vector3.Cross(x, normal);
            for (int i = 0; i < 26; i++)
            {
                float life = Mathf.Repeat(age * (0.8f + 0.05f * (i % 5)) + i * 0.381966f, 1f);
                float start = i * 2.39996f - age * 2.2f;
                for (int k = 0; k < 14; k++)
                {
                    float t = k / 13f;                              // 0 = on the disc, 1 = the tip, behind
                    float angle = start + 1.1f * t;
                    float radius = size * (Mathf.Lerp(3.5f, 2.2f, life) + 1.5f * t * (1f - 0.4f * t));
                    a[k] = center + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * radius
                         + Vector3.up * (size * (0.55f * t * t + 0.12f * Mathf.Sin(age * 12f + i + t * 5f) * t));
                    widths[k] = size * 0.27f * Mathf.Sin(Mathf.Sqrt(0.05f + 0.95f * t) * Mathf.PI);
                    alphas[k] = amount * Mathf.Sin(life * Mathf.PI) * (1f - 0.6f * t);
                }
                drawer.Cover = 0.4f;
                drawer.Strip(a, widths, alphas, 14, i % 3 == 0 ? FireAura.Ember : FireAura.Flame);
                for (int k = 0; k < 14; k++) widths[k] *= 0.4f;
                drawer.Strip(a, widths, alphas, 14, FireAura.Yellow);
            }
        }

        /// <summary>The light of the far side of the disc, bent over and under the ball.</summary>
        private void DrawBentLight(Vector3 front, Vector3 toEye, float size)
        {
            drawer.Cover = 0.45f;
            Circle(front, toEye, size * 1.3f, size * 0.34f, Violet, 0.5f, 0.35f);
            Circle(front, toEye, size * 1.18f, size * 0.2f, Amber, 0.75f, 0.45f);
        }

        private void DrawEdge(Vector3 front, Vector3 toEye, float size)
        {
            drawer.Cover = 0.4f;
            Circle(front, toEye, size * 1.04f, size * 0.085f, Amber, 0.9f, 0.15f);
            Circle(front, toEye, size * 1.03f, size * 0.04f, White, 1f, 0.1f);
        }

        /// <summary>A ring that faces the camera; 'uneven' = how much weaker it is at its sides than above and below.</summary>
        private void Circle(Vector3 p, Vector3 toEye, float radius, float width, Color color, float alpha, float uneven)
        {
            Vector3 x = Vector3.Cross(Vector3.up, toEye).normalized, y = Vector3.Cross(toEye, x);
            for (int k = 0; k < DiscPoints; k++)
            {
                float angle = k * Mathf.PI * 2f / (DiscPoints - 1f);
                float sin = Mathf.Sin(angle);
                Vector3 way = x * Mathf.Cos(angle) + y * sin;
                a[k] = p + way * (radius - width);
                b[k] = p + way * (radius + width);
                alphas[k] = alpha * (1f - uneven * (1f - sin * sin)) * (0.9f + 0.1f * Mathf.Sin(angle * 4f + age * 11f));
            }
            drawer.Band(a, b, alphas, DiscPoints, color);
        }

        // ---------- what is sucked in ----------

        private void DrawStreaks(Vector3 center, float size, float reach, float amount)
        {
            float outer = Mathf.Min(reach * 0.5f, size * 5.5f);
            drawer.Cover = 0.45f;
            for (int i = 0; i < Streaks; i++)
            {
                float life = Mathf.Repeat(age * (0.7f + 0.06f * (i % 6)) + i * 0.3819f, 1f);
                float start = i * 2.39996f;
                float height = Mathf.Sin(i * 1.31f) * 0.62f;
                Color color = i % 4 == 0 ? Amber : i % 4 == 2 ? White : Violet;
                for (int k = 0; k < StreakPoints; k++)
                {
                    float back = k / (StreakPoints - 1f);                       // 0 = head, 1 = tail
                    a[k] = OnSpiral(center, size, outer, start, height, life - 0.13f * back);
                    widths[k] = size * 0.075f * Mathf.Sin(Mathf.Sqrt(back) * Mathf.PI) * (0.35f + 0.65f * life);
                    alphas[k] = amount * (1f - back) * 1.2f * Mathf.Clamp01(life * 5f) * Mathf.Clamp01((1f - life) * 9f);
                }
                drawer.Strip(a, widths, alphas, StreakPoints, color);
            }

            // Bits of matter, dark against the sky.
            for (int i = 0; i < Dust; i++)
            {
                float life = Mathf.Repeat(age * (0.5f + 0.05f * (i % 7)) + i * 0.6180f, 1f);
                Vector3 p = OnSpiral(center, size, outer * 1.15f, i * 1.7f, Mathf.Sin(i * 2.3f) * 0.8f, life);
                bool dark = i % 3 != 0;
                drawer.Cover = dark ? 0.95f : 0.4f;
                drawer.Glow(p, size * (dark ? 0.1f : 0.06f), dark ? Black : White, amount * Mathf.Clamp01(life * 4f) * Mathf.Clamp01((1f - life) * 10f));
            }
        }

        /// <summary>The way in: slow and wide far away, a quick whirl near the ball.</summary>
        private static Vector3 OnSpiral(Vector3 center, float size, float outer, float start, float height, float life)
        {
            life = Mathf.Clamp01(life);
            float radius = Mathf.Lerp(outer, size * 0.95f, 1f - Mathf.Pow(1f - life, 0.62f));
            float angle = start - 3.6f * life * life * (1f + life);
            float flat = height * (1f - life * 0.75f);
            return center + new Vector3(Mathf.Cos(angle), flat, Mathf.Sin(angle)) * radius;
        }

        private void DrawWaves(Vector3 center, float full, float reach, float amount)
        {
            const int waves = 4;
            drawer.Cover = 0.5f;
            for (int i = 0; i < waves; i++)
            {
                float life = Mathf.Repeat(age * 0.65f + i / (float)waves, 1f);
                GroundRing(center, Mathf.Lerp(reach * 0.75f, full, life * (0.5f + 0.5f * life)), Mathf.Lerp(0.3f, 0.12f, life), Violet, 0.5f * amount * Mathf.Sin(life * Mathf.PI));
            }
        }

        private void GroundRing(Vector3 center, float radius, float width, Color color, float alpha)
        {
            for (int k = 0; k < DiscPoints; k++)
            {
                float angle = k * Mathf.PI * 2f / (DiscPoints - 1f);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                p.y = GlowDrawer.GroundHeight(p, center.y - 1f) + 0.08f;
                a[k] = p;
                widths[k] = width;
                alphas[k] = alpha;
            }
            drawer.Strip(a, widths, alphas, DiscPoints, color);
        }

        // ---------- the end ----------

        private void DrawFlash(Vector3 center, float full, float t)
        {
            float fade = (1f - t) * (1f - t);
            float grown = 1f - (1f - t) * (1f - t);
            Vector3 toEye = (drawer.Eye - center).normalized;
            drawer.Cover = 0.3f;
            drawer.Halo(center, full * (1.5f + 4f * grown), Violet, 0.9f * fade, GlowDrawer.GroundHeight(center, center.y - 1.7f));
            drawer.Glow(center, full * (0.8f + 1.4f * grown), White, fade);
            Circle(center, toEye, full * (0.4f + 5f * grown), full * 0.35f * (1f - t), Violet, fade, 0f);
            Circle(center, toEye, full * (0.4f + 5f * grown), full * 0.12f * (1f - t), White, fade, 0f);
            GroundRing(center, full * (0.5f + 7f * grown), 0.35f * (1f - t) + 0.05f, Violet, fade);
            for (int i = 0; i < 22; i++)
            {
                float angle = i * 2.4f;
                Vector3 way = new Vector3(Mathf.Cos(angle), Mathf.Sin(i * 1.7f) * 0.8f, Mathf.Sin(angle));
                drawer.Glow(center + way * (full * (0.5f + (3f + i % 4) * grown)), full * 0.1f * (1f - t), White, fade);
            }
        }
    }
}
