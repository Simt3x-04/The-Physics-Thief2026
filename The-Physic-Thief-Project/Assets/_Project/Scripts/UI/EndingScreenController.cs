using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Ending screen – shown after the Crazy Machine boss is defeated.
    ///
    /// Entry point: GameManager.TriggerAlarmAwakeSequence() sets state to Ending.
    /// This controller listens for GameState.Ending and activates itself.
    ///
    /// Hierarchy expected:
    ///   EndingScreenCanvas  (Canvas, GraphicRaycaster, this component)
    ///     FadeOverlay         (Image, full-screen black)
    ///     EndingPanel
    ///       BedroomImage        (Image – "bedroom wake-up": Gino's math book, carrots,
    ///                            bug net, school bag. Assign real art when available;
    ///                            a solid-colour placeholder is used when null.)
    ///       ThanksLabel         (TMP_Text – "Thanks for playing")
    ///       MainMenuButton
    ///
    /// Audio:
    ///   Assign alarmClip in the Inspector. Missing clip is handled gracefully.
    ///
    /// Time-scale:
    ///   GameManager.SetState(Ending) currently does NOT freeze time (unlike Paused/GameOver).
    ///   This controller explicitly sets Time.timeScale = 0 on entry so fades work consistently.
    ///   On Main Menu load, GameManager.LoadMainMenu → SetState(Loading) resets timeScale to 1.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public class EndingScreenController : MonoBehaviour
    {
        [Header("Panels")]
        [SerializeField] private GameObject endingPanel;
        [SerializeField] private Image      fadeOverlay;

        [Header("Content")]
        [SerializeField] private Image    bedroomImage;   // assign bedroom art; placeholder OK
        [SerializeField] private TMP_Text thanksLabel;    // "Thanks for playing"
        [Tooltip("Shows the time of the run. If empty, a copy of the Thanks label is created just below it.")]
        [SerializeField] private TMP_Text timeLabel;
        [SerializeField] private string timeFormat = "Your time: {0}";
        [Tooltip("Distance below the Thanks label of the auto-created time label.")]
        [SerializeField] private float timeLabelOffset = 90f;

        [Header("Buttons")]
        [SerializeField] private Button mainMenuButton;

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;  // optional; can be null
        [SerializeField] private AudioClip   alarmClip;    // optional; plays once on entry

        [Header("Animation")]
        [SerializeField] [Range(0f, 3f)] private float fadeDuration = 1f;
        [Tooltip("How dark the black overlay stays behind the ending panel: 1 = the level is hidden completely.")]
        [SerializeField] [Range(0f, 1f)] private float backdropAlpha = 0.92f;

        // ───────────────────────────────────────────────────────────────────────
        private Coroutine _fadeRoutine;

        // ───────────────────────────────────────────────────────────────────────
        private void Awake()
        {
            mainMenuButton.onClick.AddListener(OnMainMenuClicked);

            // Start with the overlay transparent and non-blocking.
            // BeginEndingSequence will make it opaque when the ending triggers.
            endingPanel.SetActive(false);
            SetFadeAlpha(0f);
            SetFadeRaycast(false);  // don't intercept clicks until the ending is active

            // No illustration assigned yet: hide the slot instead of showing an empty white box.
            if (bedroomImage != null) bedroomImage.enabled = bedroomImage.sprite != null;

            // The prefab leaves the field empty: find the label by name
            if (thanksLabel == null) thanksLabel = FindLabel("ThanksLabel");
            if (timeLabel == null) CreateTimeLabel();
        }

        /// <summary>Copies the Thanks label (same font and style) and puts it just below it.</summary>
        private void CreateTimeLabel()
        {
            if (thanksLabel == null) return;
            timeLabel = Instantiate(thanksLabel, thanksLabel.transform.parent);
            timeLabel.name = "TimeLabel";
            timeLabel.fontSize = thanksLabel.fontSize * 0.6f;
            timeLabel.enableAutoSizing = false;
            RectTransform rect = timeLabel.rectTransform;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 40f);
            rect.anchoredPosition = thanksLabel.rectTransform.anchoredPosition + Vector2.down * timeLabelOffset;
            timeLabel.transform.SetSiblingIndex(thanksLabel.transform.GetSiblingIndex() + 1);
        }

        private TMP_Text FindLabel(string objectName)
        {
            foreach (TMP_Text t in endingPanel.GetComponentsInChildren<TMP_Text>(true))
                if (t.name == objectName) return t;
            return null;
        }

        private void UpdateTimeLabel()
        {
            if (timeLabel == null) return;
            GameManager gm = GameManager.Instance;
            if (gm == null) { timeLabel.gameObject.SetActive(false); return; }
            gm.StopRunTimer();   // in case the ending was reached some other way
            timeLabel.gameObject.SetActive(true);
            timeLabel.text = string.Format(timeFormat, GameManager.FormatTime(gm.RunTime));
        }

        private void Start()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnGameStateChanged += OnStateChanged;
                if (GameManager.Instance.State == GameState.Ending)
                    BeginEndingSequence();
            }
            else
            {
                Debug.LogWarning("[EndingScreenController] GameManager not found in Start.");
            }
        }

        private void OnDestroy()
        {
            mainMenuButton.onClick.RemoveListener(OnMainMenuClicked);
            if (GameManager.Instance != null)
                GameManager.Instance.OnGameStateChanged -= OnStateChanged;
        }

        // ───────────────────────────────────────────────────────────────────────
        private void OnStateChanged(GameState state)
        {
            if (state == GameState.Ending)
                BeginEndingSequence();
        }

        private void BeginEndingSequence()
        {
            // Time is frozen by GameManager.SetState(Ending).
            // Cursor is also set to visible by GameManager.
            SetFadeRaycast(true);  // now it's intentionally blocking gameplay
            UpdateTimeLabel();
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(FadeInAndShow());
        }

        private IEnumerator FadeInAndShow()
        {
            // Fade from full black to the backdrop (reveal the ending panel; the level stays hidden behind it).
            SetFadeAlpha(1f);
            endingPanel.SetActive(false);

            yield return null; // one frame so Unity can show the black before we reveal

            // Play alarm sfx (unscaled – audioSource plays regardless of timeScale).
            if (audioSource == null && alarmClip != null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }
            if (audioSource != null && alarmClip != null)
            {
                audioSource.clip = alarmClip;
                audioSource.ignoreListenerPause = true;
                audioSource.Play();
            }

            float t = 0f;
            while (t < fadeDuration)
            {
                t += Time.unscaledDeltaTime;
                SetFadeAlpha(Mathf.Lerp(1f, backdropAlpha, t / fadeDuration));
                yield return null;
            }
            SetFadeAlpha(backdropAlpha);

            endingPanel.SetActive(true);
            mainMenuButton.Select();
            _fadeRoutine = null;
        }

        // ───────────────────────────────────────────────────────────────────────
        private void OnMainMenuClicked()
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(FadeOutAndLoadMainMenu());
        }

        private IEnumerator FadeOutAndLoadMainMenu()
        {
            endingPanel.SetActive(false);

            float t = 0f;
            while (t < fadeDuration * 0.5f)
            {
                t += Time.unscaledDeltaTime;
                SetFadeAlpha(Mathf.Lerp(backdropAlpha, 1f, t / (fadeDuration * 0.5f)));
                yield return null;
            }
            SetFadeAlpha(1f);

            // LoadMainMenu → SetState(Loading) resets timeScale to 1 inside GameManager.
            GameManager.Instance?.LoadMainMenu();
            _fadeRoutine = null;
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
