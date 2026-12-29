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
    ///       MainMenuButton     ("Play again" is a copy of it)
    ///   The picture and the label are taken over by EndingResults, which builds the results of the run in code.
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
        [Tooltip("The village, blurred and darkened behind everything.")]
        [SerializeField] private Sprite background;
        [SerializeField] private TMP_Text thanksLabel;    // its font is used for the results; the label itself is hidden

        [Header("Buttons")]
        [SerializeField] private Button mainMenuButton;   // "Play again" is a copy of this one, beside it
        [SerializeField] private float buttonsHeight = -372f;
        [SerializeField] private float buttonsDistance = 224f;   // from the middle of the screen

        [Header("Audio")]
        [SerializeField] private AudioSource audioSource;  // optional; can be null
        [SerializeField] private AudioClip   alarmClip;    // optional; plays once on entry

        [Header("Animation")]
        [SerializeField] [Range(0f, 3f)] private float fadeDuration = 1f;
        [Tooltip("How dark the black overlay stays behind the ending panel: 1 = the level is hidden completely.")]
        [SerializeField] [Range(0f, 1f)] private float backdropAlpha = 0.92f;

        // ───────────────────────────────────────────────────────────────────────
        private Coroutine _fadeRoutine;
        private EndingResults _results;
        private Button _playAgainButton;

        // ───────────────────────────────────────────────────────────────────────
        private void Awake()
        {
            mainMenuButton.onClick.AddListener(OnMainMenuClicked);

            // Start with the overlay transparent and non-blocking.
            // BeginEndingSequence will make it opaque when the ending triggers.
            endingPanel.SetActive(false);
            SetFadeAlpha(0f);
            SetFadeRaycast(false);  // don't intercept clicks until the ending is active

            // The prefab leaves the field empty: find the label by name
            if (thanksLabel == null) thanksLabel = FindLabel("ThanksLabel");
            BuildResults();
        }

        /// <summary>The card with the results (EndingResults) takes the place of the picture and of the label of the prefab.</summary>
        private void BuildResults()
        {
            Sprite scene = bedroomImage != null ? bedroomImage.sprite : null;
            if (bedroomImage != null) bedroomImage.gameObject.SetActive(false);
            if (thanksLabel != null) thanksLabel.gameObject.SetActive(false);
            _results = EndingResults.Create((RectTransform)endingPanel.transform, background, scene,
                                            thanksLabel != null ? thanksLabel.font : null);

            // Copied here, before the AudioManager gives the buttons their click sound
            _playAgainButton = Instantiate(mainMenuButton, mainMenuButton.transform.parent);
            _playAgainButton.name = "PlayAgainButton";
            TMP_Text label = _playAgainButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = "PLAY AGAIN";
            if (_playAgainButton.targetGraphic != null) _playAgainButton.targetGraphic.color = MenuStyle.AccentAmber;
            _playAgainButton.onClick.AddListener(OnPlayAgainClicked);
            PlaceButton(_playAgainButton, -buttonsDistance);
            PlaceButton(mainMenuButton, buttonsDistance);
        }

        private void PlaceButton(Button button, float x)
        {
            ((RectTransform)button.transform).anchoredPosition = new Vector2(x, buttonsHeight);
        }

        private TMP_Text FindLabel(string objectName)
        {
            foreach (TMP_Text t in endingPanel.GetComponentsInChildren<TMP_Text>(true))
                if (t.name == objectName) return t;
            return null;
        }

        private void ShowResults()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            gm.StopRunTimer();   // in case the ending was reached some other way
            _results.Play(gm.RunTime, RunTimerUI.LastRun, RunTimerUI.IsNewRecord);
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
            if (_playAgainButton != null) _playAgainButton.onClick.RemoveListener(OnPlayAgainClicked);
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
            ShowResults();      // only now: its animations need an active object
            _playAgainButton.Select();
            _fadeRoutine = null;
        }

        // ───────────────────────────────────────────────────────────────────────
        private void OnMainMenuClicked()
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(FadeOutAndLeave(false));
        }

        private void OnPlayAgainClicked()
        {
            if (_fadeRoutine != null) StopCoroutine(_fadeRoutine);
            _fadeRoutine = StartCoroutine(FadeOutAndLeave(true));
        }

        private IEnumerator FadeOutAndLeave(bool playAgain)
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

            // Both go through SetState(Loading), which resets timeScale to 1 inside GameManager.
            GameManager gm = GameManager.Instance;
            if (gm != null)
            {
                if (playAgain) gm.PlayAgain();
                else gm.LoadMainMenu();
            }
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
