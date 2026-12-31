using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// Draws the fire of a very hot body on the GlowDrawer of somebody else, so that it mixes with what is already there: the
    /// tongues of fire that wrap it, and the heat around it, up to where it sets fire to the enemies. Used by HeatAura, by the
    /// burning black hole and by Flames.
    /// </summary>
    public class FireAura
    {
        public static readonly Color Flame = new Color(1f, 0.42f, 0.07f).linear;
        public static readonly Color Yellow = new Color(1f, 0.80f, 0.28f).linear;
        public static readonly Color White = new Color(1f, 0.96f, 0.80f).linear;
        public static readonly Color Ember = new Color(0.80f, 0.12f, 0.03f).linear;

        private const int TonguePoints = 8;
        private const int WavePoints = 57;
        private const int EdgeFlames = 90;
        private const int Sparks = 30;

        private readonly Vector3[] line = new Vector3[WavePoints];
        private readonly Vector3[] inner = new Vector3[WavePoints];
        private readonly float[] widths = new float[WavePoints];
        private readonly float[] alphas = new float[WavePoints];
        private readonly float seed = Random.Range(0f, 100f);
        private float time;

        public void Advance(float dt) => time += dt;

        private float Chance(float i) => Mathf.Repeat(Mathf.Sin((i + seed) * 12.9898f) * 43758.547f, 1f);

        // ---------- the fire on the body ----------

        /// <summary>
        /// Tongues of fire on an egg as large as 'half'. Those on the far side ('front' = false) are drawn before the body
        /// would be, the others after. 'strength' from 0 to 1, 'blaze' how large the tongues are (1 = low).
        /// </summary>
        public void DrawFlames(GlowDrawer drawer, Vector3 center, Vector3 half, float strength, int tongues, bool front, float blaze = 1f)
        {
            if (strength <= 0.01f) return;
            float size = Mathf.Max(0.3f, (half.x + half.y + half.z) / 3f);
            Vector3 toEye = (drawer.Eye - center).normalized;

            // The glowing ball under the tongues
            for (int i = 0; i < 12; i++)
            {
                float up = Mathf.Lerp(-0.7f, 0.9f, Chance(i + 400)), angle = i * 2.39996f + time * 0.8f, flat = Mathf.Sqrt(1f - up * up);
                Vector3 way = new Vector3(Mathf.Cos(angle) * flat, up, Mathf.Sin(angle) * flat);
                if (Vector3.Dot(way, toEye) > 0f != front) continue;
                float beat = 0.8f + 0.2f * Mathf.Sin(time * (6f + i % 4) + i);
                drawer.Cover = 0.25f;
                drawer.Glow(center + Vector3.Scale(way, half) * 0.95f, size * 0.95f * beat * blaze, i % 3 == 0 ? Yellow : Flame, (front ? 0.2f * blaze : 0.5f) * strength);
            }

            for (int i = 0; i < tongues; i++)
            {
                float turn = time * (1f + 0.55f * Chance(i + 20)) + Chance(i + 40);
                float life = Mathf.Repeat(turn, 1f);
                float born = i + 37f * Mathf.Floor(turn);           // each time it comes back somewhere else
                float up = Mathf.Lerp(-0.85f, 0.75f, Chance(born + 60)), angle = Chance(born + 80) * Mathf.PI * 2f, flat = Mathf.Sqrt(1f - up * up);
                Vector3 outward = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                if (Vector3.Dot(outward, toEye) > 0f != front) continue;

                Vector3 foot = center + Vector3.Scale(new Vector3(outward.x * flat, up, outward.z * flat), half) * 1.05f;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                float swell = Mathf.Sin(life * Mathf.PI);
                float tall = size * blaze * (0.9f + 0.9f * Chance(born + 100)) * (0.35f + 0.65f * swell);
                for (int k = 0; k < TonguePoints; k++)
                {
                    float t = k / (TonguePoints - 1f);
                    float wave = Mathf.Sin(time * 11f + t * 5f + i * 1.7f) * 0.15f * t + Mathf.Sin(time * 6f + i) * 0.08f * t;
                    line[k] = foot + outward * (size * 0.32f * blaze * t * (1f - 0.7f * t)) + side * (size * wave) + Vector3.up * (tall * t + size * 0.5f * life);
                    widths[k] = size * 0.24f * blaze * Mathf.Sin(Mathf.Sqrt(0.06f + 0.94f * t) * Mathf.PI) * (0.5f + 0.5f * swell);
                    alphas[k] = strength * swell * (1f - 0.5f * t) * 0.9f;
                }
                drawer.Cover = 0.45f;
                drawer.Strip(line, widths, alphas, TonguePoints, i % 4 == 0 ? Ember : Flame);
                for (int k = 0; k < TonguePoints; k++)
                {
                    line[k] = Vector3.Lerp(foot, line[k], 0.72f);
                    widths[k] *= 0.5f;
                }
                drawer.Cover = 0.3f;
                drawer.Strip(line, widths, alphas, TonguePoints, i % 3 == 0 ? White : Yellow);
            }
        }

        // ---------- the heat around ----------

        /// <summary>
        /// Everything within 'reach': a warm light, waves of heat along the ground and small flames where it ends. With
        /// 'suction' the waves and the sparks go toward the middle instead of away from it.
        /// </summary>
        public void DrawHeat(GlowDrawer drawer, Vector3 center, float ground, float reach, float strength, bool suction)
        {
            if (strength <= 0.01f) return;
            drawer.Cover = 0.12f;
            drawer.Halo(center, reach * 1.05f, Flame, (0.26f + 0.04f * Mathf.Sin(time * 7f)) * strength, Mathf.Min(ground, center.y - 0.3f));

            for (int w = 0; w < 3; w++)
            {
                float life = Mathf.Repeat(time * 0.55f + w / 3f, 1f);
                float radius = reach * Mathf.Lerp(0.2f, 1f, suction ? 1f - life : life);
                float wide = reach * 0.17f;
                for (int k = 0; k < WavePoints; k++)
                {
                    float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                    Vector3 way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    float ripple = 1f + 0.03f * Mathf.Sin(angle * 5f + time * 3f + w * 2f) + 0.02f * Mathf.Sin(angle * 9f - time * 4f);
                    inner[k] = Ground(center + way * Mathf.Max(0f, radius * ripple - wide), ground);
                    line[k] = Ground(center + way * (radius * ripple + wide), ground);
                    alphas[k] = 0.42f * strength * Mathf.Sin(life * Mathf.PI);
                }
                drawer.Cover = 0.45f;
                drawer.Band(inner, line, alphas, WavePoints, w == 0 ? Ember : Flame);
            }

            // Where it ends: low flames, that come and go
            for (int i = 0; i < EdgeFlames; i++)
            {
                float turn = time * (0.9f + 0.6f * Chance(i + 200)) + Chance(i + 220);
                float life = Mathf.Repeat(turn, 1f), born = i + 41f * Mathf.Floor(turn);
                float angle = (i + 0.8f * Chance(born + 240)) * Mathf.PI * 2f / EdgeFlames;
                Vector3 way = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 foot = Ground(center + way * (reach * (1f - 0.2f * Chance(born + 260) * Chance(born + 265))), ground);
                float swell = Mathf.Sin(life * Mathf.PI);
                float tall = (0.18f + 0.6f * Chance(born + 280) * Chance(born + 285)) * (0.4f + 0.6f * swell);
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 5f;
                    line[k] = foot + Vector3.up * (tall * t) + new Vector3(-way.z, 0f, way.x) * (0.09f * t * Mathf.Sin(time * 12f + t * 4f + i));
                    widths[k] = (0.05f + 0.16f * tall) * Mathf.Sin(Mathf.Sqrt(0.08f + 0.92f * t) * Mathf.PI);
                    alphas[k] = 0.8f * strength * swell * (1f - 0.4f * t);
                }
                drawer.Cover = 0.35f;
                drawer.Strip(line, widths, alphas, 6, i % 3 == 0 ? Yellow : Flame);
            }

            for (int i = 0; i < Sparks; i++)
            {
                float turn = time * (0.4f + 0.3f * Chance(i + 300)) + Chance(i + 320);
                float life = Mathf.Repeat(turn, 1f), born = i + 43f * Mathf.Floor(turn);
                float angle = Chance(born + 340) * Mathf.PI * 2f + life * (suction ? 3f : 1.2f);
                float far = reach * Mathf.Lerp(0.25f, 0.95f, Chance(born + 360)) * (suction ? 1f - life : 1f);
                Vector3 p = Ground(center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * far, ground);
                p.y = suction ? Mathf.Lerp(p.y, center.y, life) : p.y + life * reach * 0.7f;
                drawer.Cover = 0.2f;
                drawer.Glow(p, 0.05f + 0.03f * Chance(i), i % 3 == 0 ? White : Yellow, strength * Mathf.Sin(life * Mathf.PI));
            }
        }

        private static Vector3 Ground(Vector3 p, float ground)
        {
            p.y = GlowDrawer.GroundHeight(p, ground) + 0.07f;
            return p;
        }
    }
}
