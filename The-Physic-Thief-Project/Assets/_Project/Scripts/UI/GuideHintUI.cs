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
    /// "H Guide" beside the minimap: says that the "How to play" guide (TutorialScreen) can be opened at any time.
    /// Created by itself in every scene that has a LevelManager, like the minimap. Hidden while the game is not being played.
    /// </summary>
    public class GuideHintUI : MonoBehaviour
    {
        // Canvas units, reference 1920x1080
        private const float Left = 252f;            // right of the minimap
        private const float Top = 24f;
        private const float Height = 56f;
        private const float Pad = 10f;
        private const float CapSize = 36f;
        private const float TextWidth = 92f;
        private static readonly Color CapColor = new Color(0.47f, 0.47f, 0.46f, 1f);    // the key caps of the tutorial

        private Canvas canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<GuideHintUI>() != null) return;
            if (FindFirstObjectByType<LevelManager>() == null) return;   // main menu

            var root = new GameObject("GuideHintCanvas");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<GuideHintUI>();
        }

        private void Start()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;       // with the minimap and the other HUD overlays
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            TMP_FontAsset font = TutorialCardView.FindFont();
            RectTransform panel = RunTimerUI.Rounded("Panel", transform, RunTimerUI.PanelColor, 1.8f);
            RunTimerUI.Place(panel, Left, Top, Pad * 3f + CapSize + TextWidth, Height);

            RectTransform cap = RunTimerUI.Rounded("Key", panel, CapColor, 2.6f);
            RunTimerUI.Place(cap, Pad, (Height - CapSize) * 0.5f, CapSize, CapSize);
            TextMeshProUGUI key = RunTimerUI.Write("Text", cap, font, 22f, RunTimerUI.TextColor, TextAlignmentOptions.Center);
            key.characterSpacing = 0f;
            RunTimerUI.Place(key.rectTransform, 0f, 0f, CapSize, CapSize);
            key.text = "H";

            TextMeshProUGUI label = RunTimerUI.Write("Label", panel, font, 22f, RunTimerUI.TextColor, TextAlignmentOptions.MidlineLeft);
            RunTimerUI.Place(label.rectTransform, Pad * 2f + CapSize, 0f, TextWidth, Height);
            label.text = "Guide";
        }

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            canvas.enabled = gm == null || gm.State == GameState.Playing;
        }
    }
}
