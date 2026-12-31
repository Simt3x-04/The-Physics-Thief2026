using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.Level;
using PhysicsThief.Tutorial;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Banner that announces the next wave with a countdown ("Another wave is coming! 10"). During the grace period before
    /// it, a smaller one under the health bar says what to do ("Upgrades 2/3, next wave in 2:41").
    /// It only shows the state of the WaveDirector: which waves are announced, and for how long, is set in its steps.
    /// Look: the banner of the tutorial (rounded dark-navy panel, BBH Bogle in upper case) with the amber of the menus for
    /// the numbers. It builds its own canvas, so it can sit on any GameObject (e.g. the WaveDirector's).
    /// </summary>
    public class WaveWarningUI : MonoBehaviour
    {
        private static readonly Color PanelColor = new Color(0.06f, 0.09f, 0.16f, 0.9f);   // same as the tutorial card
        private static readonly Color TextColor = new Color(0.95f, 0.97f, 1f, 1f);

        // Reference resolution 1920x1080. Screen height: 0 = bottom, 1 = top.
        private const float WarningTextSize = 38f;
        private const float WarningPanelHeight = 84f;
        private const float WarningScreenHeight = 0.68f;   // above the crosshair
        private const float GraceTextSize = 25f;
        private const float GracePanelHeight = 52f;
        private const float GraceScreenHeight = 0.84f;     // under the health bar
        private const float SidePadding = 32f;

        [Tooltip("If empty: the WaveDirector of the scene.")]
        [SerializeField] private WaveDirector director;
        [Tooltip("If empty: the font of the HUD and the menus (BBH Bogle).")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private string warningText = "Another wave is coming!";

        private TextMeshProUGUI label;
        private RectTransform panel;
        private Image panelImage;
        private GameObject canvasObject;

        /// <summary>The text on screen, without color tags (empty when hidden).</summary>
        public string Text => canvasObject != null && canvasObject.activeSelf ? label.GetParsedText() : string.Empty;

        private void Awake()
        {
            if (director == null) director = FindFirstObjectByType<WaveDirector>();
            BuildUI();
            canvasObject.SetActive(false);
        }

        private void Start()
        {
            // Not in Awake: the font may come from a label of the HUD
            if (font == null) font = TutorialCardView.FindFont();
            if (font != null) label.font = font;
        }

        private void OnDisable()
        {
            if (canvasObject != null) canvasObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (canvasObject != null) Destroy(canvasObject);
        }

        private void Update()
        {
            // Hidden behind the pause, death and guide screens
            bool playing = GameManager.Instance == null || GameManager.Instance.State == GameState.Playing;
            bool announcing = director != null && director.WarningTimeLeft > 0f;
            bool grace = director != null && director.GraceTimeLeft > 0f;
            bool show = playing && (announcing || grace);
            if (canvasObject.activeSelf != show) canvasObject.SetActive(show);
            if (!show) return;

            if (announcing)
                Show($"{warningText} {Amber(Mathf.CeilToInt(director.WarningTimeLeft).ToString())}",
                    WarningTextSize, WarningPanelHeight, WarningScreenHeight);
            else
                Show(GraceText(), GraceTextSize, GracePanelHeight, GraceScreenHeight);
        }

        private string GraceText()
        {
            int seconds = Mathf.CeilToInt(director.TimeToNextWave);
            string time = Amber($"{seconds / 60}:{seconds % 60:00}");
            return director.UpgradeCount > 0
                ? $"Upgrades {Amber($"{director.CollectedUpgrades}/{director.UpgradeCount}")}, next wave in {time}"
                : $"Next wave in {time}";
        }

        private static string Amber(string text) =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(MenuStyle.AccentAmber)}>{text}</color>";

        private void Show(string text, float size, float panelHeight, float screenHeight)
        {
            if (label.text == text) return;
            label.text = text;
            label.fontSize = size;
            label.ForceMeshUpdate();
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, screenHeight);
            panel.sizeDelta = new Vector2(label.preferredWidth + SidePadding * 2f, panelHeight);
            panelImage.pixelsPerUnitMultiplier = WarningPanelHeight / panelHeight * 1.2f;   // smaller panel, smaller corners
        }

        private void BuildUI()
        {
            canvasObject = new GameObject("WaveWarningCanvas", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            panel = (RectTransform)new GameObject("Panel", typeof(RectTransform)).transform;
            panel.SetParent(canvasObject.transform, false);
            panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.sprite = UIShapes.Rounded();
            panelImage.type = Image.Type.Sliced;
            panelImage.color = PanelColor;
            panelImage.raycastTarget = false;

            var labelObject = new GameObject("Text", typeof(RectTransform));
            labelObject.transform.SetParent(panel, false);
            label = labelObject.AddComponent<TextMeshProUGUI>();
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.fontStyle = FontStyles.UpperCase;
            label.characterSpacing = 3f;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.alignment = TextAlignmentOptions.Center;
            label.color = TextColor;
            label.raycastTarget = false;
        }
    }
}
