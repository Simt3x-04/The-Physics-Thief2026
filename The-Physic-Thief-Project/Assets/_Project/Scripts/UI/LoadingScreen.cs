using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Small "LOADING..." text with a progress bar, shown by the GameManager while a scene loads, so that a long load
    /// (the village is large) does not look like a frozen game. The menu that started the load stays on screen and can
    /// ask for the indicator under one of its buttons (PlaceNextUnder). Clicks are blocked while it is shown.
    /// Built from code: no prefab or scene wiring.
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        private static readonly Vector2 DefaultPlace = new Vector2(0.5f, 0.25f);   // viewport point, without a button

        private static LoadingScreen instance;
        private static Vector2? nextPlace;

        private RectTransform indicator;
        private RectTransform fill;

        /// <summary>True while the indicator is on screen.</summary>
        public static bool IsShown => instance != null && instance.gameObject.activeSelf;

        /// <summary>The next time it is shown, the indicator appears just below this button (or other UI element).</summary>
        public static void PlaceNextUnder(RectTransform element)
        {
            if (element == null) return;

            var corners = new Vector3[4];
            element.GetWorldCorners(corners);
            Canvas canvas = element.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera
                : null;
            Vector2 bottomCenter = RectTransformUtility.WorldToScreenPoint(cam, (corners[0] + corners[3]) * 0.5f);
            Vector2 screen = cam != null ? new Vector2(cam.pixelWidth, cam.pixelHeight) : new Vector2(Screen.width, Screen.height);
            nextPlace = new Vector2(bottomCenter.x / screen.x, bottomCenter.y / screen.y);
        }

        public static void Show()
        {
            if (instance == null) instance = Create();
            instance.indicator.anchorMin = instance.indicator.anchorMax = nextPlace ?? DefaultPlace;
            nextPlace = null;
            instance.SetFill(0f);
            instance.gameObject.SetActive(true);
        }

        /// <summary>0 = just started, 1 = done.</summary>
        public static void SetProgress(float progress)
        {
            if (instance != null) instance.SetFill(progress);
        }

        public static void Hide()
        {
            if (instance != null) instance.gameObject.SetActive(false);
        }

        private void SetFill(float progress) => fill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);

        private static LoadingScreen Create()
        {
            var root = new GameObject("LoadingScreen", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(root);   // it has to survive the scene change it is reporting

            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Invisible, but it swallows clicks on whatever is behind it.
            Box("ClickBlocker", root.transform, Color.clear, Vector2.zero, Vector2.one);

            var screen = root.AddComponent<LoadingScreen>();

            // Hangs below its anchor point (pivot at the top).
            screen.indicator = Box("Indicator", root.transform, new Color(0.04f, 0.06f, 0.1f, 0.85f), DefaultPlace, DefaultPlace);
            screen.indicator.pivot = new Vector2(0.5f, 1f);
            screen.indicator.anchoredPosition = new Vector2(0f, -14f);
            screen.indicator.sizeDelta = new Vector2(400f, 66f);

            var textObject = new GameObject("Text", typeof(RectTransform));
            var textRect = (RectTransform)textObject.transform;
            textRect.SetParent(screen.indicator, false);
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = Vector2.one;
            textRect.pivot = new Vector2(0.5f, 1f);
            textRect.anchoredPosition = new Vector2(0f, -4f);
            textRect.sizeDelta = new Vector2(0f, 36f);
            var text = textObject.AddComponent<TextMeshProUGUI>();
            text.text = "LOADING...";
            text.fontSize = 26f;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;

            var track = Box("Track", screen.indicator, new Color(1f, 1f, 1f, 0.15f), Vector2.zero, new Vector2(1f, 0f));
            track.pivot = new Vector2(0.5f, 0f);
            track.anchoredPosition = new Vector2(0f, 12f);
            track.sizeDelta = new Vector2(-40f, 10f);

            screen.fill = Box("Fill", track, new Color(0.98f, 0.72f, 0.25f, 1f), Vector2.zero, new Vector2(0f, 1f));
            return screen;
        }

        private static RectTransform Box(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            box.GetComponent<Image>().color = color;
            return rect;
        }
    }
}
