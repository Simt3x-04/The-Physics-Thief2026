using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PhysicsThief.Player;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Hologram look while the player scans (right click held): a light blue tint, thin rings turning slowly around the
    /// crosshair and a small zoom. The rings light up when there is an object to read. It is under the HUD, so panels and
    /// texts stay as they are. No scene has to contain it: it creates itself from Resources/ScannerVision in every scene
    /// that has a PlayerController. Colors and strength are set on that prefab.
    /// </summary>
    public class ScannerVision : MonoBehaviour
    {
        private const string PrefabPath = "ScannerVision";      // Assets/_Project/Resources/ScannerVision.prefab

        [Header("Strength")]
        [Tooltip("Of the whole effect except the zoom: 0 = invisible, 1 = as designed.")]
        [SerializeField, Range(0f, 1.5f)] private float opacity = 1f;
        [Tooltip("Degrees taken off the field of view (75): higher = more zoom.")]
        [SerializeField, Range(0f, 30f)] private float zoom = 6f;
        [Tooltip("Seconds to appear and to disappear.")]
        [SerializeField, Min(0.01f)] private float fadeTime = 0.2f;
        [Tooltip("Multiplies the speed of the rings. 0 = still.")]
        [SerializeField, Min(0f)] private float ringSpeed = 1f;

        [Header("Colors (alpha = how much they cover)")]
        [SerializeField] private Color tintColor = new Color(0.27f, 0.67f, 1f, 0.05f);
        [SerializeField] private Color edgeColor = new Color(0.18f, 0.6f, 1f, 0.3f);
        [SerializeField] private Color lineColor = new Color(0.63f, 0.88f, 1f, 0.03f);
        [SerializeField] private Color ringColor = new Color(0.8f, 0.96f, 1f, 0.55f);

        [Header("Pictures")]
        [SerializeField] private Texture2D edges;
        [SerializeField] private Texture2D scaleRing;
        [SerializeField] private Texture2D arcsRing;
        [SerializeField] private Texture2D dashesRing;
        [SerializeField] private Texture2D wave;

        // Sizes on a screen 1080 high.
        private const float ScreenHeight = 1080f;
        private const float ScaleSize = 1000f;
        private const float ArcsSize = 760f;
        private const float DashesSize = 430f;
        private const float WaveSize = 1150f;

        private const float SearchingAlpha = 0.75f;     // rings with nothing to read, compared with ringColor
        private const float WaveTime = 0.55f;
        private const float WaveAlpha = 0.5f;
        private const float LineRows = 270f;            // horizontal lines on the screen
        private const float LineScroll = 4f;            // rows per second

        private Canvas canvas;
        private RawImage tint;
        private RawImage edge;
        private RawImage lines;
        private RawImage scaleImage;
        private RawImage arcsImage;
        private RawImage dashesImage;
        private RawImage waveImage;

        private PlayerScanner scanner;
        private Camera view;
        private float normalFieldOfView;
        private float strength;     // 0 = off, 1 = fully on
        private float focus;        // 0 = searching, 1 = an object is being read
        private float waveAge = WaveTime;
        private float turn;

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
            if (FindFirstObjectByType<ScannerVision>() != null) return;
            if (FindFirstObjectByType<PlayerController>() == null) return;   // menus etc.
            ScannerVision prefab = Resources.Load<ScannerVision>(PrefabPath);
            if (prefab != null) Instantiate(prefab);
        }

        // ---------- setup ----------

        private void Awake()
        {
            canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -3;   // over the 3D world, under the water tint (-2), the damage flash (-1) and the HUD

            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, ScreenHeight);
            scaler.matchWidthOrHeight = 1f;     // the rings follow the height of the screen, whatever its shape

            tint = AddLayer("Tint", null, 0f);
            lines = AddLayer("Lines", MakeLines(), 0f);
            edge = AddLayer("Edges", edges, 0f);
            waveImage = AddLayer("Wave", wave, WaveSize);
            scaleImage = AddLayer("Scale", scaleRing, ScaleSize);
            arcsImage = AddLayer("Arcs", arcsRing, ArcsSize);
            dashesImage = AddLayer("Dashes", dashesRing, DashesSize);
            canvas.enabled = false;
        }

        /// <summary>A picture in the middle of the screen, or stretched over all of it if 'size' is 0.</summary>
        private RawImage AddLayer(string layerName, Texture texture, float size)
        {
            var layer = new GameObject(layerName, typeof(RectTransform));
            layer.transform.SetParent(transform, false);
            var rect = (RectTransform)layer.transform;
            bool wholeScreen = size <= 0f;
            rect.anchorMin = wholeScreen ? Vector2.zero : new Vector2(0.5f, 0.5f);
            rect.anchorMax = wholeScreen ? Vector2.one : new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = Vector2.zero;

            RawImage image = layer.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;    // never block clicks
            return image;
        }

        /// <summary>One lit row and one empty row, repeated over the screen.</summary>
        private static Texture2D MakeLines()
        {
            var texture = new Texture2D(1, 2, TextureFormat.RGBA32, false)
            {
                name = "ScannerVision lines",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            texture.SetPixel(0, 0, Color.white);
            texture.SetPixel(0, 1, new Color(1f, 1f, 1f, 0f));
            texture.Apply();
            return texture;
        }

        private void OnDisable()
        {
            strength = 0f;
            if (canvas != null) canvas.enabled = false;
            RestoreView();
        }

        // ---------- animation ----------

        private void LateUpdate()
        {
            if (scanner == null) scanner = FindFirstObjectByType<PlayerScanner>();
            bool scanning = scanner != null && scanner.IsScanning;
            bool reading = scanning && scanner.CurrentTarget != null;

            // Unscaled: it also fades away when a menu freezes the game while scanning.
            float dt = Time.unscaledDeltaTime;
            if (scanning && strength <= 0f) waveAge = 0f;
            strength = Mathf.MoveTowards(strength, scanning ? 1f : 0f, dt / fadeTime);
            focus = Mathf.MoveTowards(focus, reading ? 1f : 0f, dt / fadeTime);
            waveAge = Mathf.Min(waveAge + dt, WaveTime);
            turn += dt * ringSpeed;

            float shown = Mathf.SmoothStep(0f, 1f, strength);
            ApplyZoom(shown);
            canvas.enabled = shown > 0f;
            if (canvas.enabled) Draw(shown);
        }

        private void Draw(float shown)
        {
            float level = shown * opacity;
            tint.color = Faded(tintColor, level);
            edge.color = Faded(edgeColor, level);
            lines.color = Faded(lineColor, level);
            lines.uvRect = new Rect(0f, Mathf.Repeat(turn * LineScroll, 1f), 1f, LineRows);

            // The rings open while they appear, and close a little around an object that can be read.
            float rings = level * Mathf.Lerp(SearchingAlpha, 1.15f, focus);
            float open = Mathf.Lerp(0.88f, 1f, shown);
            Place(scaleImage, turn * 3f, open, rings * 0.95f);
            Place(arcsImage, turn * -11f, open * Mathf.Lerp(1f, 0.96f, focus), rings * 1.05f);
            Place(dashesImage, turn * 17f, open * Mathf.Lerp(1f, 0.85f, focus), rings * 0.85f);

            // A single wave when the scan starts.
            float age = waveAge / WaveTime;
            waveImage.enabled = age < 1f;
            waveImage.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.1f, 1.2f, 1f - (1f - age) * (1f - age));
            waveImage.color = Faded(ringColor, opacity * WaveAlpha * (1f - age));
        }

        private void Place(RawImage ring, float degrees, float scale, float alpha)
        {
            ring.rectTransform.localRotation = Quaternion.Euler(0f, 0f, degrees);
            ring.rectTransform.localScale = Vector3.one * scale;
            ring.color = Faded(ringColor, alpha);
        }

        private static Color Faded(Color color, float level)
        {
            color.a = Mathf.Clamp01(color.a * level);
            return color;
        }

        // ---------- zoom ----------

        private void ApplyZoom(float shown)
        {
            if (shown <= 0f)
            {
                RestoreView();
                return;
            }
            if (view == null)
            {
                view = Camera.main;
                if (view == null) return;
                normalFieldOfView = view.fieldOfView;
            }
            view.fieldOfView = normalFieldOfView - zoom * shown;
        }

        // Forgets the camera too: its normal field of view is read again at the next scan.
        private void RestoreView()
        {
            if (view != null) view.fieldOfView = normalFieldOfView;
            view = null;
        }
    }
}
