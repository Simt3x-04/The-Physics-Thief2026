using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// What BurnAway draws around an object that disappears. Metal: the puddle that grows under it, bright and then dark, with
    /// bubbles, drops and smoke. Wood and paper: the ash that comes off from the top down and is carried away, a few sparks and
    /// a black stain on the ground, that fades.
    /// </summary>
    public class BurnAwayVisual
    {
        public const float DustLife = 1.2f;     // seconds each speck is seen

        private static readonly Color Dark = new Color(0.10f, 0.085f, 0.08f).linear;
        private static readonly Color Ash = new Color(0.17f, 0.16f, 0.155f).linear;
        private static readonly Color Soot = new Color(0.05f, 0.045f, 0.04f).linear;
        private static readonly Color Smoke = new Color(0.30f, 0.28f, 0.27f).linear;

        private const int EdgePoints = 49;
        private const int Specks = 170;
        private const int Drops = 26;
        private const int Puffs = 12;

        private readonly GlowDrawer drawer = new GlowDrawer("BurnAway light");
        private readonly Vector3[] a = new Vector3[EdgePoints];
        private readonly Vector3[] b = new Vector3[EdgePoints];
        private readonly float[] alphas = new float[EdgePoints];
        private readonly Vector3 floor;
        private readonly Vector2 slope;
        private readonly Vector3 half;
        private readonly float height;
        private readonly float size;
        private readonly float seed;
        private readonly bool melts;
        private float time;

        public BurnAwayVisual(Vector3 floor, Vector2 slope, Vector3 half, float height, bool melts)
        {
            this.floor = floor;
            this.slope = slope;
            this.half = half;
            this.height = height;
            this.melts = melts;
            size = Mathf.Clamp((half.x + half.z) * 0.5f, 0.12f, 4f);
            seed = Random.Range(0f, 100f);
        }

        public void Destroy() => drawer.Destroy();

        private float Chance(float i) => Mathf.Repeat(Mathf.Sin((i + seed) * 12.9898f) * 43758.547f, 1f);

        private Vector3 OnFloor(float x, float z, float above) => floor + new Vector3(x, x * slope.x + z * slope.y + above, z);

        /// <summary>How far the edge of the puddle is in this direction: it is as long and as wide as the object, with bulges.</summary>
        private float Edge(float angle, float spread)
        {
            float uneven = 1f + 0.10f * Mathf.Sin(angle * 3f + seed) + 0.08f * Mathf.Sin(angle * 5f + seed * 2f) + 0.05f * Mathf.Sin(angle * 9f + seed * 3f);
            float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
            float x = Mathf.Max(half.x, size * 0.6f), z = Mathf.Max(half.z, size * 0.6f);
            return x * z / Mathf.Sqrt(z * z * cos * cos + x * x * sin * sin) * uneven * spread;
        }

        private void Pool(float from, float to, float spread, float above, Color color, float alphaFrom, float alphaTo, float cover)
        {
            for (int k = 0; k < EdgePoints; k++)
            {
                float angle = k * Mathf.PI * 2f / (EdgePoints - 1f), far = Edge(angle, spread);
                a[k] = OnFloor(Mathf.Cos(angle) * far * from, Mathf.Sin(angle) * far * from, above);
                b[k] = OnFloor(Mathf.Cos(angle) * far * to, Mathf.Sin(angle) * far * to, above);
            }
            drawer.Cover = cover;
            for (int k = 1; k < EdgePoints; k++)
            {
                float alpha = Mathf.Lerp(alphaFrom, alphaTo, 0.5f);
                drawer.Triangle(a[k - 1], b[k - 1], b[k], color, alpha);
                if (from > 0f) drawer.Triangle(a[k - 1], b[k], a[k], color, alpha);
            }
        }

        // ---------- metal ----------

        public void DrawMelting(float melt, float cool, float gone, float dt)
        {
            time += dt;
            if (!drawer.Begin(floor)) return;
            float spread = 1.45f * Mathf.Clamp01(melt * 1.15f);
            spread *= 2f - Mathf.Clamp01(melt * 1.15f);
            float here = 1f - gone;
            Color skin = Color.Lerp(FireAura.Flame, Dark, Mathf.Clamp01(cool * 2f));
            Color heart = Color.Lerp(FireAura.Yellow, Color.Lerp(FireAura.Ember, Dark, Mathf.Clamp01(cool * 2f - 0.8f)), Mathf.Clamp01(cool * 2.2f));

            if (spread > 0.01f)
            {
                // The light on the grass around, then the pool: a dark rim, the metal, the bright middle
                drawer.Cover = 0.1f;
                drawer.Halo(floor + Vector3.up * (0.3f * size), size * 2.6f * spread, FireAura.Flame, 0.5f * (1f - cool), floor.y);
                Pool(0f, 1.05f, spread, 0.038f, Dark, 0.9f * here, 0.9f * here, 1f);
                Pool(0f, 1f, spread, 0.045f, skin, here, here, 1f);
                Pool(0f, 0.8f, spread, 0.052f, Color.Lerp(skin, heart, 0.5f), here, here, 1f);
                Pool(0f, 0.55f, spread, 0.059f, heart, here, here, 1f);
                for (int i = 0; i < 14; i++)        // bubbles
                {
                    float turn = time * (0.7f + 0.8f * Chance(i)) + Chance(i + 20), life = Mathf.Repeat(turn, 1f), born = i + 31f * Mathf.Floor(turn);
                    float angle = Chance(born + 40) * Mathf.PI * 2f, far = Edge(angle, spread) * 0.8f * Mathf.Sqrt(Chance(born + 60));
                    drawer.Cover = 0.5f;
                    drawer.Glow(OnFloor(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far, 0.08f), size * 0.16f * life, FireAura.White, Mathf.Sin(life * Mathf.PI) * (1f - Mathf.Clamp01(cool * 1.6f)));
                }
            }

            float runs = Mathf.Clamp01(melt * 5f) * Mathf.Clamp01((1f - melt) * 3f);
            for (int i = 0; i < Drops; i++)         // drops that come off its sides
            {
                float turn = time * (1.1f + 0.7f * Chance(i + 100)) + Chance(i + 120), life = Mathf.Repeat(turn, 1f), born = i + 37f * Mathf.Floor(turn);
                float angle = Chance(born + 140) * Mathf.PI * 2f, high = height * (1f - melt) * (0.35f + 0.6f * Chance(born + 160));
                float far = Edge(angle, 0.92f);
                Vector3 p = OnFloor(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far, high * (1f - life * life) + 0.03f);
                drawer.Cover = 0.7f;
                drawer.Glow(p, size * 0.075f, FireAura.Yellow, runs);
                drawer.Glow(p + Vector3.up * (size * 0.07f), size * 0.05f, FireAura.Flame, runs);
            }
            DrawSmoke(Mathf.Clamp01(melt * 2f) * here, size * 1.1f);
            drawer.End(size * 5f + height);
        }

        private void DrawSmoke(float amount, float wide)
        {
            for (int i = 0; i < Puffs; i++)
            {
                float turn = time * 0.45f + i / (float)Puffs, life = Mathf.Repeat(turn, 1f), born = i + 29f * Mathf.Floor(turn);
                float angle = Chance(born + 200) * Mathf.PI * 2f, far = wide * 0.7f * Chance(born + 220);
                Vector3 p = OnFloor(Mathf.Cos(angle) * far + 0.5f * life * life, Mathf.Sin(angle) * far, 0.15f + life * (0.9f + wide));
                drawer.Cover = 0.8f;
                drawer.Glow(p, wide * (0.22f + 0.45f * life), Smoke, 0.32f * amount * Mathf.Sin(life * Mathf.PI));
            }
        }

        // ---------- wood and paper ----------

        /// <summary>'gone' from 0 to 1, as the shader has it: it goes from the top down.</summary>
        public void DrawDust(float gone, float age, float dt)
        {
            time += dt;
            if (!drawer.Begin(floor + Vector3.up * (height * 0.5f))) return;
            float leaving = 1f - Mathf.Clamp01((age - 1.9f) / DustLife);

            float stain = Mathf.Clamp01(gone * 1.5f) * leaving;
            Pool(0f, 0.55f, 1f, 0.02f, Soot, 0.55f * stain, 0.55f * stain, 1f);
            Pool(0.55f, 0.8f, 1f, 0.02f, Soot, 0.4f * stain, 0.25f * stain, 1f);
            Pool(0.8f, 1f, 1f, 0.02f, Soot, 0.2f * stain, 0.08f * stain, 1f);

            float speck = Mathf.Clamp(Mathf.Max(size, height * 0.5f) * 0.09f, 0.02f, 0.16f);
            for (int i = 0; i < Specks; i++)
            {
                float up = Chance(i + 300);
                float leaves = 0.15f + 1.9f * Mathf.Clamp01(0.45f * (0.25f + 0.5f * Chance(i + 320)) + 0.55f * (1f - up));   // when its place is gone
                float life = (age - leaves) / DustLife;
                if (life <= 0f || life >= 1f) continue;
                float angle = Chance(i + 340) * Mathf.PI * 2f, far = Edge(angle, 0.9f) * Mathf.Sqrt(Chance(i + 360));
                float drift = life * life;
                Vector3 p = OnFloor(Mathf.Cos(angle) * far, Mathf.Sin(angle) * far, up * height * 0.95f);
                p += new Vector3(0.9f * drift + 0.12f * Mathf.Sin(time * 5f + i), (0.45f + 0.5f * Chance(i + 380)) * drift - 0.35f * life * (1f - life), 0.35f * drift + 0.12f * Mathf.Cos(time * 4f + i)) * (0.5f + size);
                float alpha = Mathf.Clamp01(life * 8f) * (1f - life);
                if (i % 9 == 0)
                {
                    drawer.Cover = 0.3f;
                    drawer.Glow(p, speck * 0.7f, FireAura.Yellow, alpha);
                    drawer.Glow(p, speck * 1.5f, FireAura.Flame, 0.6f * alpha);
                    continue;
                }
                drawer.Cover = 1f;
                float wide = speck * (0.6f + 0.9f * Chance(i + 400));
                if (i % 5 == 0) drawer.Glow(p, wide * (2.5f + 3f * life), Ash, 0.35f * alpha);      // a small cloud
                else Flake(p, wide, i, i % 3 == 0 ? Ash : Soot, Mathf.Clamp01(alpha * 1.6f));
            }
            DrawSmoke(0.7f * Mathf.Clamp01(gone * 3f) * leaving, Mathf.Max(size, height * 0.4f));
            drawer.End(size * 5f + height * 2f);
        }

        private void Flake(Vector3 p, float wide, int i, Color color, float alpha)
        {
            float turn = time * (3f + 4f * Chance(i + 420)) + i;
            Vector3 x = new Vector3(Mathf.Cos(turn), 0.6f * Mathf.Sin(turn * 1.3f), Mathf.Sin(turn)).normalized * wide;
            Vector3 y = Vector3.Cross(x, new Vector3(Mathf.Sin(turn * 0.7f), 1f, Mathf.Cos(turn))).normalized * (wide * 0.8f);
            drawer.Triangle(p - x - y, p + x - y * 0.5f, p + y, color, alpha);
        }
    }
}
