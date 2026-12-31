using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.Level;
using PhysicsThief.Tutorial;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Message at the start of every pause between two waves: the checkpoint has been reached, and this is the time for the
    /// minigames, which give the upgrades of the briefcase. It stays a few seconds, above the crosshair, and never stops the
    /// game; for the rest of the pause the small banner of WaveWarningUI goes on counting.
    /// It only shows the state of the WaveDirector, and creates itself in every level that has one.
    /// </summary>
    public class WaveBreakUI : MonoBehaviour
    {
        // Canvas units, reference 1920x1080. Screen height: 0 = bottom, 1 = top.
        private const float Width = 700f;
        private const float Height = 156f;
        private const float ScreenHeight = 0.735f;      // between the small banner of the pause and the crosshair
        private const float RaisedHeight = 0.8f;        // between the health bar and the big countdown, while that is on screen
        private const float Pad = 24f;
        private const float ShowSeconds = 9f;
        private const float FadeSeconds = 0.35f;
        private const float SlideFrom = 30f;

        private WaveDirector director;
        private Canvas canvas;
        private CanvasGroup group;
        private RectTransform panel;
        private TextMeshProUGUI title, body;
        private float timeLeft;
        private float shown;            // 0 = hidden, 1 = in place

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<WaveBreakUI>() != null) return;
            WaveDirector waves = FindFirstObjectByType<WaveDirector>();
            if (waves == null) return;      // main menu
            var root = new GameObject("WaveBreakCanvas");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<WaveBreakUI>().Follow(waves);
        }

        private void Follow(WaveDirector waves)
        {
            director = waves;
            director.BreakStarted += OnBreakStarted;
        }

        private void Start()
        {
            Build(TutorialCardView.FindFont());
        }

        private void OnDestroy()
        {
            if (director != null) director.BreakStarted -= OnBreakStarted;
        }

        private void OnBreakStarted()
        {
            timeLeft = ShowSeconds;
        }

        private void Update()
        {
            if (director == null) return;

            // Hidden behind the pause, death and guide screens: it goes on from where it was
            GameManager gm = GameManager.Instance;
            bool playing = gm == null || gm.State == GameState.Playing;
            if (playing) timeLeft -= Time.deltaTime;

            bool show = playing && timeLeft > 0f;
            shown = playing ? Mathf.MoveTowards(shown, show ? 1f : 0f, Time.deltaTime / FadeSeconds) : 0f;
            canvas.enabled = shown > 0f;
            if (!canvas.enabled) return;

            float k = Mathf.SmoothStep(0f, 1f, shown);
            group.alpha = k;
            // With every upgrade collected the countdown starts at once: above it
            if (show) panel.anchorMin = panel.anchorMax = new Vector2(0.5f, director.WarningTimeLeft > 0f ? RaisedHeight : ScreenHeight);
            panel.anchoredPosition = new Vector2(0f, SlideFrom * (1f - k));
            if (show) Write();
        }

        private void Write()
        {
            if (director.IsBossNext)
            {
                title.text = "The final boss is coming!";
                body.text = "Fill your briefcase and get ready";
                return;
            }

            int missing = director.UpgradeCount - director.CollectedUpgrades;
            title.text = missing > 0 ? "Time for the minigames!" : "You have every power-up!";
            body.text = missing > 0
                ? "Solve them before the next wave: every power-up you win upgrades your briefcase"
                : "Copy the properties you need: the next wave is coming";
        }

        private void Build(TMP_FontAsset font)
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;       // with the minimap and the other HUD overlays
            canvas.enabled = false;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            panel = RunTimerUI.Rounded("Panel", transform, RunTimerUI.PanelColor, 1.2f);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, ScreenHeight);
            panel.sizeDelta = new Vector2(Width, Height);

            const float inside = Width - Pad * 2f;
            TextMeshProUGUI saved = RunTimerUI.Write("Checkpoint", panel, font, 19f, RunTimerUI.Ahead, TextAlignmentOptions.Center);
            RunTimerUI.Place(saved.rectTransform, Pad, 14f, inside, 24f);
            saved.text = "Checkpoint reached";
            title = RunTimerUI.Write("Title", panel, font, 34f, MenuStyle.AccentAmber, TextAlignmentOptions.Center);
            RunTimerUI.Place(title.rectTransform, Pad, 40f, inside, 42f);
            body = RunTimerUI.Write("Body", panel, font, 21f, RunTimerUI.TextColor, TextAlignmentOptions.Center);
            RunTimerUI.Place(body.rectTransform, Pad, 86f, inside, 56f);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.characterSpacing = 2f;
            body.enableAutoSizing = true;
            body.fontSizeMin = 15f;
            body.fontSizeMax = 21f;
        }
    }
}
