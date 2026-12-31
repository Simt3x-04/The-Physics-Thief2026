using PhysicsThief.Core;
using PhysicsThief.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Red blood-splatter overlay on the screen edges when the player loses HP, then fades out. Purple instead of red for
    /// the stings of the hornets, and as long as their poison lasts.
    /// Creates itself automatically in any scene that has a PlayerController (no scene setup needed).
    /// It listens to the player's HealthComponent.OnHealthChanged event, like the HUD health bar does.
    /// Textures: Resources/DamageSplatter.png and DamageSplatterPoison.png (a plain vignette if they are missing).
    /// </summary>
    public class DamageFlashOverlay : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Texture2D splatterTexture;
        [SerializeField] private Texture2D poisonTexture;
        [SerializeField] private Color tint = Color.white;

        [Header("Hit flash")]
        [Tooltip("Strength of the flash for any normal hit (0-1).")]
        [SerializeField, Range(0f, 1f)] private float minHitAlpha = 0.6f;
        [Tooltip("Extra strength per fraction of max HP lost (a hit of 25% max HP adds 0.25 x this).")]
        [SerializeField] private float alphaPerMaxHpLost = 2f;
        [Tooltip("Seconds the splatter stays at full strength before fading.")]
        [SerializeField] private float holdTime = 0.15f;
        [Tooltip("Seconds to fade from full strength to invisible.")]
        [SerializeField] private float fadeTime = 0.9f;
        [Tooltip("Damage below this per event counts as a small tick (poison) and only adds a light tint.")]
        [SerializeField] private float smallTickThreshold = 1f;
        [Tooltip("Small 'punch' zoom on hit (1 = none).")]
        [SerializeField] private float punchScale = 1.06f;

        [Header("Low health")]
        [Tooltip("Below this fraction of max HP a faint pulsing splatter stays on screen. 0 = off.")]
        [SerializeField, Range(0f, 1f)] private float lowHealthFraction = 0.25f;
        [SerializeField, Range(0f, 1f)] private float lowHealthAlpha = 0.3f;
        [SerializeField] private float lowHealthPulseSpeed = 3f;

        [Header("References (optional, found automatically)")]
        [SerializeField] private HealthComponent playerHealth;

        private const float TickAlpha = 0.45f;      // as far as poison and other per-frame damage build up

        /// <summary>One color of splatter: the two of them come and go on their own.</summary>
        private class Splatter
        {
            public RawImage image;
            public RectTransform rect;
            public float alpha, hold;
        }

        private Splatter blood, poison;
        private float lastHP = -1f;
        private HealthComponent subscribedTo;

        // ---------- auto-create ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureExists();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => EnsureExists();

        private static void EnsureExists()
        {
            if (FindFirstObjectByType<DamageFlashOverlay>() != null) return;
            if (FindFirstObjectByType<PlayerController>() == null) return; // menus etc.
            new GameObject("DamageFlashOverlay").AddComponent<DamageFlashOverlay>();
        }

        // ---------- setup ----------

        private void Awake()
        {
            BuildUI();
            Show(blood, 0f);
            Show(poison, 0f);
        }

        private void BuildUI()
        {
            Canvas canvas = gameObject.GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1; // under the HUD and the death screen, over the 3D world

            if (splatterTexture == null) splatterTexture = Resources.Load<Texture2D>("DamageSplatter");
            if (poisonTexture == null) poisonTexture = Resources.Load<Texture2D>("DamageSplatterPoison");
            if (splatterTexture == null) splatterTexture = MakeFallbackTexture(new Color(0.6f, 0.02f, 0.03f));
            if (poisonTexture == null) poisonTexture = MakeFallbackTexture(new Color(0.42f, 0.05f, 0.62f));
            poison = CreateSplatter("Poison", poisonTexture);
            blood = CreateSplatter("Splatter", splatterTexture);    // on top: a normal hit is seen also while poisoned
        }

        private Splatter CreateSplatter(string objectName, Texture2D texture)
        {
            var imgGO = new GameObject(objectName, typeof(RectTransform));
            imgGO.transform.SetParent(transform, false);
            var imageRect = (RectTransform)imgGO.transform;
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;

            RawImage image = imgGO.AddComponent<RawImage>();
            image.raycastTarget = false; // never block clicks
            image.texture = texture;
            return new Splatter { image = image, rect = imageRect };
        }

        private static Texture2D MakeFallbackTexture(Color color)
        {
            const int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x / (w - 1f) - 0.5f) * 2f;
                float dy = (y / (h - 1f) - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((r - 0.6f) / 0.6f);
                tex.SetPixel(x, y, new Color(color.r, color.g, color.b, a * a));
            }
            tex.Apply();
            return tex;
        }

        private void OnDestroy() => Unsubscribe();

        private void TryBind()
        {
            if (playerHealth == null)
            {
                PlayerController player = FindFirstObjectByType<PlayerController>();
                if (player != null) playerHealth = player.GetComponentInChildren<HealthComponent>();
            }
            if (playerHealth == null || playerHealth == subscribedTo) return;

            Unsubscribe();
            subscribedTo = playerHealth;
            subscribedTo.OnHealthChanged += OnHealthChanged;
            lastHP = subscribedTo.CurrentHP;
        }

        private void Unsubscribe()
        {
            if (subscribedTo != null) subscribedTo.OnHealthChanged -= OnHealthChanged;
            subscribedTo = null;
        }

        // ---------- reacting to damage ----------

        private void OnHealthChanged(float current, float max)
        {
            float lost = lastHP < 0f ? 0f : lastHP - current;
            lastHP = current;

            if (lost <= 0f)
            {
                // Healed or respawned at full HP: clear the screen.
                if (current >= max) blood.alpha = blood.hold = poison.alpha = poison.hold = 0f;
                return;
            }

            Splatter splatter = subscribedTo.LastDamageWasPoison ? poison : blood;
            float fraction = lost / Mathf.Max(1f, max);
            if (lost < smallTickThreshold)
            {
                // Poison and other per-frame damage: gentle tint that builds up a little. A stronger flash fades down to it.
                if (splatter.alpha > TickAlpha) return;
                splatter.alpha = Mathf.Min(TickAlpha, splatter.alpha + fraction * alphaPerMaxHpLost * 3f);
                splatter.hold = Mathf.Max(splatter.hold, 0.05f);
            }
            else
            {
                Flash(splatter, minHitAlpha + fraction * alphaPerMaxHpLost);
            }
        }

        /// <summary>Show the splatter at the given strength (0-1). Can be called from other scripts too.</summary>
        public void Flash(float strength = 1f) => Flash(blood, strength);

        private void Flash(Splatter splatter, float strength)
        {
            splatter.alpha = Mathf.Max(splatter.alpha, Mathf.Clamp01(strength));
            splatter.hold = holdTime;
            splatter.rect.localScale = Vector3.one * punchScale;
        }

        [ContextMenu("Test Flash")]
        private void TestFlash() => Flash(1f);

        [ContextMenu("Test Poison Flash")]
        private void TestPoisonFlash() => Flash(poison, 1f);

        private void Update()
        {
            if (subscribedTo == null) TryBind();

            // Unscaled so it still fades if the game is paused right after a hit.
            float dt = Time.unscaledDeltaTime;

            Fade(blood, dt);
            Fade(poison, dt);

            float lowFloor = 0f;
            if (subscribedTo != null && !subscribedTo.IsDead && lowHealthFraction > 0f)
            {
                float hp01 = subscribedTo.CurrentHP / Mathf.Max(1f, subscribedTo.MaxHP);
                if (hp01 <= lowHealthFraction)
                {
                    float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * lowHealthPulseSpeed);
                    lowFloor = lowHealthAlpha * pulse;
                }
            }

            Show(blood, Mathf.Max(blood.alpha, lowFloor));
            Show(poison, poison.alpha);
        }

        private void Fade(Splatter splatter, float dt)
        {
            if (splatter.hold > 0f) splatter.hold -= dt;
            else if (splatter.alpha > 0f) splatter.alpha = Mathf.Max(0f, splatter.alpha - dt / Mathf.Max(0.01f, fadeTime));

            splatter.rect.localScale = Vector3.Lerp(splatter.rect.localScale, Vector3.one, 1f - Mathf.Exp(-12f * dt));
        }

        private void Show(Splatter splatter, float a)
        {
            Color c = tint;
            c.a = tint.a * a;
            splatter.image.color = c;
            splatter.image.enabled = a > 0.001f;
        }
    }
}
