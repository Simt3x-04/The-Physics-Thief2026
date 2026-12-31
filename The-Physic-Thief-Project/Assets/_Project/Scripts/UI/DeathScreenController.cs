using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Death screen – triggered only by the PLAYER's HealthComponent.OnDied.
    /// Enemy deaths must never call this.
    ///
    /// Hierarchy expected:
    ///   DeathScreenCanvas  (Canvas, GraphicRaycaster, this component)
    ///     FadeOverlay        (Image, full-screen black, alpha animated)
    ///     DeathPanel
    ///       GinoImage          (Image – the picture of Gino defeated)
    ///       NightmareLostLabel (TMP_Text – "Nightmare lost…")
    ///       RetryButton        ("Snooze and retry")
    ///       MainMenuButton
    ///   The picture and the label are taken over by DeathResults, which builds the screen in code, like the ending screen.
    ///
    /// Wiring:
    ///   Assign playerHealth in the Inspector OR call Bind(healthComponent) from
    ///   LevelManager once the player is spawned.
    ///
    /// Retry integration:
    ///   - Calls GameManager.Retry(). Before the first checkpoint (the end of the tutorial) it loads the level again.
    ///   - After it (GameManager.RestartLevelOnRetry is false) it fires OnRetryRequested instead, back to the checkpoint:
    ///     LevelManager.RespawnPlayer() → player.Respawn(checkpoint.position) + playerHealth.ResetHealth().
    ///
    /// FADE: uses unscaled time (Coroutine with WaitForSecondsRealtime / Time.unscaledDeltaTime).
    /// </summary>
    public class DeathScreenController : MonoBehaviour
    {
        [Header("Panels")]
        [SerializeField] private GameObject deathPanel;
        [SerializeField] private Image      fadeOverlay;

        [Header("Content")]
        [SerializeField] private Image   ginoImage;          // only its sprite is used
        [Tooltip("The village, blurred and darkened behind everything.")]
        [SerializeField] private Sprite  background;
        [SerializeField] private TMP_Text nightmareLostLabel; // "Nightmare lost…": its text and font are used for the title

        [Header("Buttons")]
        [SerializeField] private Button retryButton;
        [SerializeField] private Button mainMenuButton;

        [SerializeField] private float buttonsHeight = -372f;
        [SerializeField] private float buttonsDistance = 270f;   // from the middle of the screen

        [Header("Animation")]
        [SerializeField] [Range(0f, 3f)] private float fadeDuration = 0.6f;

        [Header("Player Source (optional – can also use Bind())")]
        [SerializeField] private HealthComponent playerHealth;

        // ───────────────────────────────────────────────────────────────────────
        private Coroutine _fadeRoutine;
        private DeathResults _results;

        // ───────────────────────────────────────────────────────────────────────
        private void Awake()
        {
            retryButton.onClick.AddListener(OnRetryClicked);
            mainMenuButton.onClick.AddListener(OnMainMenuClicked);

            // Start hidden; overlay starts transparent and non-blocking.
            deathPanel.SetActive(false);
            SetFadeAlpha(0f);
            SetFadeRaycast(false);  // only intercept clicks after the screen fades in

            BuildResults();

            // If health is pre-assigned in Inspector, bind immediately.
            if (playerHealth != null)
                SubscribeToHealth(playerHealth);
        }

        /// <summary>The cards of DeathResults take the place of the picture and of the label of the prefab.</summary>
        private void BuildResults()
        {
            // The prefab leaves the field of the label empty: find it by name
            foreach (TMP_Text text in deathPanel.GetComponentsInChildren<TMP_Text>(true))
                if (nightmareLostLabel == null && text.name == "NightmareLostLabel") nightmareLostLabel = text;

            if (ginoImage != null) ginoImage.gameObject.SetActive(false);
            if (nightmareLostLabel != null) nightmareLostLabel.gameObject.SetActive(false);
            _results = DeathResults.Create((RectTransform)deathPanel.transform, background,
                                           ginoImage != null ? ginoImage.sprite : null,
                                           nightmareLostLabel != null ? nightmareLostLabel.font : null,
                                           nightmareLostLabel != null ? nightmareLostLabel.text : "Nightmare lost...");
            PlaceButton(retryButton, -buttonsDistance);
            PlaceButton(mainMenuButton, buttonsDistance);
        }

        private void PlaceButton(Button button, float x)
        {
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = new Vector2(x, buttonsHeight);
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, ButtonHeight);
        }

        private const float ButtonHeight = 68f;

        private void OnDestroy()
        {
            retryButton.onClick.RemoveListener(OnRetryClicked);
            mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);

            if (playerHealth != null)
                playerHealth.OnDied -= OnPlayerDied;
        }

        // ───────────────────────────────────────────────────────────────────────
        /// <summary>
        /// Connect this screen to the PLAYER's health component.
        /// Safe to call multiple times (previous subscription is cleaned up first).
        /// Must be called from LevelManager when the player is instantiated,
        /// passing player.Health (not an enemy's HealthComponent).
        /// </summary>
        public void Bind(HealthComponent health)
        {
            if (playerHealth != null)
                playerHealth.OnDied -= OnPlayerDied;

            playerHealth = health;
            SubscribeToHealth(health);
        }

        private void SubscribeToHealth(HealthComponent health)
        {
            if (health == null) return;
            health.OnDied -= OnPlayerDied; // guard against double-subscribe
            health.OnDied += OnPlayerDied;
        }

        // ───────────────────────────────────────────────────────────────────────
        private void OnPlayerDied()
        {
            // Idempotent: if fade is already running or panel is already shown, skip.
            // NOTE: We do NOT check GameState here because HUDTestIntegration's handler
            // may have already set GameOver before this handler fires (event order).
            if (_fadeRoutine != null || (deathPanel != null && deathPanel.activeSelf))
                return;

            // Let GameManager freeze time and set state (safe to call if already GameOver).
            GameManager.Instance?.ReportPlayerDeath();

            // Start fade-in; show panel after fade completes.
            _fadeRoutine = StartCoroutine(FadeInAndShow());
        }

        private IEnumerator FadeInAndShow()
        {
            // Enable raycast blocking now that the screen is intentionally active.
            SetFadeRaycast(true);
            // Fade the overlay from transparent to semi-opaque (not fully black – art stays visible).
            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.unscaledDeltaTime;
                SetFadeAlpha(Mathf.Lerp(0f, 0.75f, t / fadeDuration));
                yield return null;
            }
            SetFadeAlpha(0.75f);

            deathPanel.SetActive(true);
            _results.Play();
            retryButton.Select();
            _fadeRoutine = null;
        }

        // ───────────────────────────────────────────────────────────────────────
        private void OnRetryClicked()
        {
            if (GameManager.Instance == null) return;

            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = null;

            if (GameManager.Instance.RestartLevelOnRetry)
            {
                // The screen stays up while the level loads, with the loading bar under this button.
                retryButton.interactable = false;
                mainMenuButton.interactable = false;
                LoadingScreen.PlaceNextUnder((RectTransform)retryButton.transform);
                GameManager.Instance.Retry();
                return;
            }

            // Fade out first, then trigger retry.
            _fadeRoutine = StartCoroutine(FadeOutAndRetry());
        }

        private IEnumerator FadeOutAndRetry()
        {
            deathPanel.SetActive(false);

            float t = 0f;
            while (t < fadeDuration * 0.5f)
            {
                t += Time.unscaledDeltaTime;
                SetFadeAlpha(Mathf.Lerp(0.75f, 0f, t / (fadeDuration * 0.5f)));
                yield return null;
            }
            SetFadeAlpha(0f);
            SetFadeRaycast(false);  // no longer blocking gameplay

            // Retry → sets state to Playing → fires OnRetryRequested
            // → LevelManager.RespawnPlayer() → player.Respawn() + playerHealth.ResetHealth()
            GameManager.Instance.Retry();
            _fadeRoutine = null;
        }

        private void OnMainMenuClicked()
        {
            if (GameManager.Instance == null) return;
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = null;

            // The screen stays up while the menu loads, with the loading bar under this button.
            retryButton.interactable = false;
            mainMenuButton.interactable = false;
            LoadingScreen.PlaceNextUnder((RectTransform)mainMenuButton.transform);

            // GameManager restores timeScale, cursor and fires OnGameStateChanged.
            GameManager.Instance.LoadMainMenu();
        }

        // ───────────────────────────────────────────────────────────────────────
        private void SetFadeAlpha(float alpha)
        {
            if (fadeOverlay == null) return;
            Color c = fadeOverlay.color;
            c.a = alpha;
            fadeOverlay.color = c;
        }

        private void SetFadeRaycast(bool on)
        {
            if (fadeOverlay != null) fadeOverlay.raycastTarget = on;
        }
    }
}
