using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Player
{
    /// <summary>
    /// Green plus signs of different sizes that float up in front of the view while health comes back.
    /// FirstPersonHandsAction creates it under the camera and calls Play() when an apple is eaten.
    /// It follows the camera, draws on the layer of the first-person hands and has no gameplay effect.
    /// </summary>
    public class HealPlusEffect : MonoBehaviour
    {
        [Tooltip("Plus signs per second.")]
        public float rate = 13f;
        [Tooltip("Smallest and biggest plus sign (meters, about half a meter in front of the eyes).")]
        public Vector2 size = new Vector2(0.022f, 0.062f);
        [Tooltip("Seconds each plus sign stays.")]
        public Vector2 life = new Vector2(1.0f, 1.6f);
        [Tooltip("Upward speed (meters per second).")]
        public Vector2 riseSpeed = new Vector2(0.13f, 0.24f);
        [Tooltip("How far to the left and right of the apple they appear.")]
        public Vector2 sideDistance = new Vector2(0.17f, 0.42f);
        public Color light = new Color(0.45f, 1f, 0.35f);
        public Color dark = new Color(0.08f, 0.85f, 0.22f);
        [Tooltip("Thin edge around each plus sign: without it they get lost in front of the grass.")]
        public Color outline = new Color(0.94f, 1f, 0.9f);

        private class Plus
        {
            public SpriteRenderer sprite, edge;   // the edge is a bigger plus behind the green one
            public Vector3 start;
            public Color color;
            public float age, life, size, speed, swayPhase;
        }

        private readonly List<Plus> alive = new List<Plus>();
        private readonly Stack<Plus> free = new Stack<Plus>();
        private Sprite plusSprite, edgeSprite;
        private float emitTime, nextIn;
        private float side = 1f;

        /// <summary>Shows plus signs for this many seconds. Called again while it runs, the times add up.</summary>
        public void Play(float seconds)
        {
            if (plusSprite == null)
            {
                plusSprite = MakeSprite(0f);
                edgeSprite = MakeSprite(0.045f);
            }
            if (emitTime <= 0f) nextIn = 0f;
            emitTime = Mathf.Max(0f, emitTime) + seconds;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;   // stops with the game while it is paused
            if (emitTime > 0f)
            {
                emitTime -= dt;
                nextIn -= dt;
                while (nextIn <= 0f)
                {
                    Spawn();
                    nextIn += Random.Range(0.6f, 1.4f) / Mathf.Max(0.1f, rate);
                }
            }

            for (int i = alive.Count - 1; i >= 0; i--)
            {
                Plus p = alive[i];
                p.age += dt;
                float u = p.age / p.life;
                if (u >= 1f)
                {
                    p.sprite.enabled = p.edge.enabled = false;
                    free.Push(p);
                    alive.RemoveAt(i);
                    continue;
                }

                // Pops in, rises with a little sway, fades out
                float sway = Mathf.Sin(p.swayPhase + p.age * 3f) * 0.008f;
                p.sprite.transform.localPosition = p.start + new Vector3(sway, p.speed * p.age, 0f);
                float pop = Mathf.Clamp01(u / 0.15f);
                p.sprite.transform.localScale = Vector3.one * (p.size * pop * (2f - pop));
                Color c = p.color;
                c.a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, u));
                p.sprite.color = c;
                Color e = outline;
                e.a *= c.a * c.a;
                p.edge.color = e;
            }
        }

        private void Spawn()
        {
            Plus p;
            if (free.Count > 0) p = free.Pop();
            else
            {
                GameObject go = new GameObject("Plus") { layer = gameObject.layer };
                go.transform.SetParent(transform, false);
                p = new Plus { sprite = go.AddComponent<SpriteRenderer>() };
                p.sprite.sprite = plusSprite;
                p.sprite.sortingOrder = 1;
                GameObject edge = new GameObject("Edge") { layer = gameObject.layer };
                edge.transform.SetParent(go.transform, false);
                p.edge = edge.AddComponent<SpriteRenderer>();
                p.edge.sprite = edgeSprite;
            }

            side = -side;   // left and right in turn, so both sides get the same number
            float k = Random.value;
            p.size = Mathf.Lerp(size.x, size.y, k * k);   // many small ones, a few big ones
            p.start = new Vector3(side * Random.Range(sideDistance.x, sideDistance.y), Random.Range(-0.24f, -0.08f), Random.Range(0.42f, 0.6f));
            p.speed = Random.Range(riseSpeed.x, riseSpeed.y);
            p.life = Random.Range(life.x, life.y);
            p.color = Color.Lerp(dark, light, Random.value);
            p.swayPhase = Random.Range(0f, 6.28f);
            p.age = 0f;
            p.sprite.transform.localScale = Vector3.zero;
            p.sprite.enabled = p.edge.enabled = true;
            alive.Add(p);
        }

        /// <summary>A plus sign with rounded corners, 1 unit wide, white so each one can have its own green.</summary>
        private static Sprite MakeSprite(float grow)
        {
            const int n = 96;
            Texture2D texture = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            Color32[] pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    Vector2 p = new Vector2(Mathf.Abs((x + 0.5f) / n - 0.5f), Mathf.Abs((y + 0.5f) / n - 0.5f));
                    float d = Mathf.Min(RoundedBox(p, new Vector2(0.44f, 0.14f)), RoundedBox(p, new Vector2(0.14f, 0.44f))) - grow;
                    pixels[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d * n));
                }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return Sprite.Create(texture, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        }

        private static float RoundedBox(Vector2 p, Vector2 half)
        {
            const float round = 0.05f;
            Vector2 q = p - half + Vector2.one * round;
            return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - round;
        }

        private void OnDestroy()
        {
            foreach (Sprite s in new[] { plusSprite, edgeSprite })
            {
                if (s == null) continue;
                Destroy(s.texture);
                Destroy(s);
            }
        }
    }
}
