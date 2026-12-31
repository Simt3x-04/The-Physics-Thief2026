using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The violet field around an object with a pasted magnetism: lines of force that come out of its top and go back in at
    /// the bottom with light running along them, waves on the ground closing in on it, and motes falling into it. At the
    /// beginning a wave runs out as far as the field reaches. Made by MagnetismReactor.
    /// </summary>
    public class MagnetFieldVisual : MonoBehaviour
    {
        private static readonly Color Violet = new Color(0.56f, 0.24f, 1f).linear;
        private static readonly Color Light = new Color(0.86f, 0.74f, 1f).linear;

        private const float FadeIn = 0.3f, FadeOut = 0.35f;
        private const float ReachTime = 0.75f;      // the first wave
        private const int Loops = 12;
        private const int LoopPoints = 30;
        private const int Waves = 3;
        private const int WavePoints = 57;
        private const int Motes = 26;

        private readonly Vector3[] line = new Vector3[WavePoints];
        private readonly float[] widths = new float[WavePoints];
        private readonly float[] alphas = new float[WavePoints];

        private GlowDrawer drawer;
        private Transform magnet;
        private Collider body;
        private Vector3 center;
        private float size;
        private float reach;
        private float age;
        private float strength;     // 0 = not seen, 1 = full
        private bool ending;

        public static MagnetFieldVisual Show(Transform magnet, Collider body, float reach)
        {
            var visual = new GameObject("MagnetField").AddComponent<MagnetFieldVisual>();
            visual.magnet = magnet;
            visual.body = body;
            visual.reach = reach;
            visual.center = body != null ? body.bounds.center : magnet.position;
            visual.size = Mathf.Clamp(body != null ? body.bounds.extents.magnitude : 0.8f, 0.7f, 3f);
            visual.drawer = new GlowDrawer("MagnetField light");
            return visual;
        }

        /// <summary>The magnetism is over: the field fades and is gone.</summary>
        public void End() => ending = true;

        private void OnDestroy() => drawer?.Destroy();

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (magnet == null) ending = true;     // the object is gone
            strength = Mathf.MoveTowards(strength, ending ? 0f : 1f, dt / (ending ? FadeOut : FadeIn));
            if (ending && strength <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            if (magnet != null) center = body != null && body.enabled ? body.bounds.center : magnet.position;
            if (!drawer.Begin(center)) return;

            drawer.Cover = 0.35f;
            DrawReach();
            DrawWaves();
            float ground = GlowDrawer.GroundHeight(center, center.y - size * 0.6f);
            drawer.Halo(center, size * 2.6f, Violet, 0.42f * strength, ground);
            DrawShell(ground);
            drawer.Cover = 0.55f;
            DrawLoops();
            DrawMotes();
            drawer.End(reach + 2f);
        }

        /// <summary>The edge of the field: a thin bubble that beats, and shrinks as if everything were being drawn in.</summary>
        private void DrawShell(float ground)
        {
            Vector3 toEye = (drawer.Eye - center).normalized;
            Vector3 x = Vector3.Cross(Vector3.up, toEye).normalized, y = Vector3.Cross(toEye, x);
            for (int i = 0; i < 2; i++)
            {
                float life = Mathf.Repeat(age * 0.6f + i * 0.5f, 1f);
                float radius = size * Mathf.Lerp(2.7f, 1.5f, life);
                for (int k = 0; k < WavePoints; k++)
                {
                    float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                    line[k] = center + (x * Mathf.Cos(angle) + y * Mathf.Sin(angle)) * (radius * (1f + 0.025f * Mathf.Sin(angle * 5f + age * 6f)));
                    widths[k] = size * 0.13f;
                    alphas[k] = Mathf.Sin(life * Mathf.PI) * 0.42f * strength * GlowDrawer.AboveGround(line[k].y, ground, center.y);
                }
                drawer.Strip(line, widths, alphas, WavePoints, Violet);
            }
        }

        // ---------- lines of force ----------

        private void DrawLoops()
        {
            Quaternion sway = Quaternion.Euler(9f * Mathf.Sin(age * 1.3f), age * 34f, 9f * Mathf.Cos(age * 1.1f));
            for (int i = 0; i < Loops; i++)
            {
                bool wide = i % 2 == 0;
                float turn = i * Mathf.PI * 2f / Loops;
                Vector3 outward = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));
                float breath = 1f + 0.06f * Mathf.Sin(age * 5f + i * 1.9f);
                float far = size * (wide ? 2.05f : 1.45f) * breath * Mathf.Lerp(0.4f, 1f, strength);
                for (int k = 0; k < LoopPoints; k++)
                {
                    float t = k / (LoopPoints - 1f);
                    float angle = t * Mathf.PI, sin = Mathf.Sin(angle);
                    Vector3 p = (outward * sin + Vector3.up * (Mathf.Cos(angle) * 1.75f)) * (far * sin * sin);
                    line[k] = center + sway * p;

                    // Pulses of light running from the top to the bottom.
                    float pulse = Mathf.Repeat(t - age * 0.9f + i * 0.37f, 1f);
                    pulse = Mathf.Exp(-pulse * pulse * 26f) + Mathf.Exp(-(1f - pulse) * (1f - pulse) * 120f);
                    float ends = Mathf.Clamp01(sin * 2.4f);
                    widths[k] = size * (0.034f + 0.04f * pulse) * (0.4f + 0.6f * ends);
                    alphas[k] = strength * ends * (0.6f + 0.4f * pulse);
                }
                drawer.Strip(line, widths, alphas, LoopPoints, Violet);
                for (int k = 0; k < LoopPoints; k++)
                {
                    widths[k] *= 0.4f;
                    alphas[k] *= alphas[k];
                }
                drawer.Strip(line, widths, alphas, LoopPoints, Light);
            }
        }

        // ---------- waves on the ground ----------

        private void DrawWaves()
        {
            for (int i = 0; i < Waves; i++)
            {
                float life = Mathf.Repeat(age * 0.75f + i / (float)Waves, 1f);
                float radius = Mathf.Lerp(size * 4.2f, size * 0.9f, life * (0.6f + 0.4f * life));
                float alpha = Mathf.Sin(life * Mathf.PI) * 0.5f * strength;
                Ring(radius, size * 0.1f, Violet, alpha);
                Ring(radius, size * 0.03f, Light, alpha * 0.8f);
            }
        }

        /// <summary>A quick wave outward: up to there metal is attracted.</summary>
        private void DrawReach()
        {
            float t = age / ReachTime;
            if (t >= 1f) return;
            float radius = Mathf.Lerp(size, reach, 1f - (1f - t) * (1f - t));
            Ring(radius, 0.35f, Violet, 0.7f * (1f - t));
            Ring(radius, 0.1f, Light, 0.8f * (1f - t));
        }

        private void Ring(float radius, float width, Color color, float alpha)
        {
            for (int k = 0; k < WavePoints; k++)
            {
                float angle = k * Mathf.PI * 2f / (WavePoints - 1f);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                p.y = GlowDrawer.GroundHeight(p, center.y - size * 0.6f) + 0.08f;
                line[k] = p;
                widths[k] = width;
                alphas[k] = alpha;
            }
            drawer.Strip(line, widths, alphas, WavePoints, color);
        }

        // ---------- motes ----------

        private void DrawMotes()
        {
            for (int i = 0; i < Motes; i++)
            {
                float life = Mathf.Repeat(age * (0.55f + 0.05f * (i % 5)) + i * 0.377f, 1f);
                float radius = Mathf.Lerp(size * 3f, size * 0.5f, life * life);
                float angle = i * 2.4f + life * 3.4f;
                float height = Mathf.Sin(i * 1.7f) * 0.7f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), height, Mathf.Sin(angle)) * radius;
                float shine = Mathf.Sin(life * Mathf.PI) * strength;
                drawer.Glow(p, size * 0.085f, Violet, shine);
                drawer.Glow(p, size * 0.035f, Light, shine);
            }
        }
    }
}
