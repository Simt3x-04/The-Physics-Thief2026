using PhysicsThief.Core;
using PhysicsThief.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Red blood-splatter overlay on the screen edges when the player loses HP, then fades out.
    /// Creates itself automatically in any scene that has a PlayerController (no scene setup needed).
    /// It listens to the player's HealthComponent.OnHealthChanged event, like the HUD health bar does.
    /// Texture: Resources/DamageSplatter.png (falls back to a plain red vignette if it is missing).
    /// Editor test key: F9 (only in the Unity Editor).
    /// </summary>
    public class DamageFlashOverlay : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Texture2D splatterTexture;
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

        private RawImage image;
        private RectTransform imageRect;
        private float flashAlpha;
        private float holdTimer;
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
            SetAlpha(0f);
        }

        private void BuildUI()
        {
            Canvas canvas = gameObject.GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1; // under the HUD and the death screen, over the 3D world

            var imgGO = new GameObject("Splatter", typeof(RectTransform));
            imgGO.transform.SetParent(transform, false);
            imageRect = (RectTransform)imgGO.transform;
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;

            image = imgGO.AddComponent<RawImage>();
            image.raycastTarget = false; // never block clicks
            if (splatterTexture == null) splatterTexture = Resources.Load<Texture2D>("DamageSplatter");
            image.texture = splatterTexture != null ? splatterTexture : MakeFallbackTexture();
        }

        private static Texture2D MakeFallbackTexture()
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
                tex.SetPixel(x, y, new Color(0.6f, 0.02f, 0.03f, a * a));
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
                if (current >= max) { flashAlpha = 0f; holdTimer = 0f; }
                return;
            }

            float fraction = lost / Mathf.Max(1f, max);
            if (lost < smallTickThreshold)
            {
                // Poison and other per-frame damage: gentle tint that builds up a little.
                flashAlpha = Mathf.Min(0.45f, flashAlpha + fraction * alphaPerMaxHpLost * 3f);
                holdTimer = Mathf.Max(holdTimer, 0.05f);
            }
            else
            {
                Flash(Mathf.Clamp01(minHitAlpha + fraction * alphaPerMaxHpLost));
            }
        }

        /// <summary>Show the splatter at the given strength (0-1). Can be called from other scripts too.</summary>
        public void Flash(float strength = 1f)
        {
            flashAlpha = Mathf.Max(flashAlpha, Mathf.Clamp01(strength));
            holdTimer = holdTime;
            if (imageRect != null) imageRect.localScale = Vector3.one * punchScale;
        }

        [ContextMenu("Test Flash")]
        private void TestFlash() => Flash(1f);

        private void Update()
        {
            if (subscribedTo == null) TryBind();

#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current[Key.F9].wasPressedThisFrame) Flash(1f);
#endif
            // Unscaled so it still fades if the game is paused right after a hit.
            float dt = Time.unscaledDeltaTime;

            if (holdTimer > 0f) holdTimer -= dt;
            else if (flashAlpha > 0f) flashAlpha = Mathf.Max(0f, flashAlpha - dt / Mathf.Max(0.01f, fadeTime));

            if (imageRect != null)
                imageRect.localScale = Vector3.Lerp(imageRect.localScale, Vector3.one, 1f - Mathf.Exp(-12f * dt));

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

            SetAlpha(Mathf.Max(flashAlpha, lowFloor));
        }

        private void SetAlpha(float a)
        {
            if (image == null) return;
            Color c = tint;
            c.a = tint.a * a;
            image.color = c;
            image.enabled = a > 0.001f;
        }
    }
}
