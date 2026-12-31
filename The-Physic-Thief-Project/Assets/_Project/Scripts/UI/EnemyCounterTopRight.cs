using UnityEngine;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Visual-only: shows the wave counter ("Enemies left: 3 / 7", "Wave cleared!", boss message)
    /// in the top-right corner of the HUD, with an enemy icon in front of it; under the run timer (RunTimerUI) while that is shown.
    ///
    /// It does NOT change WaveCounterUI: that script keeps counting and deciding what to show.
    /// This component only copies its text / colour / visibility every frame and hides the original
    /// label (CanvasRenderer alpha only, nothing else). Disable or remove this component to get
    /// the original counter back above the slot bar.
    /// </summary>
    [DefaultExecutionOrder(1000)]   // after WaveCounterUI has updated its label
    public class EnemyCounterTopRight : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField] private RectTransform icon;
        [SerializeField] private CanvasGroup group;
        [Tooltip("Space between the icon and the text.")]
        [SerializeField] private float iconGap = 6f;

        private TMP_Text sourceLabel;
        private CanvasGroup sourceGroup;
        private const float TimerGap = 0f;      // in the units of this canvas
        private RectTransform rect;
        private Canvas canvas;
        private float ownHeight;                // where the prefab puts it

        private void Awake()
        {
            if (group != null) group.alpha = 0f;
            rect = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            ownHeight = rect.anchoredPosition.y;
        }

        /// <summary>Just below the run timer, or in its own place if there is no timer.</summary>
        private void MakeRoomForTimer()
        {
            float bottom = RunTimerUI.BottomOnScreen;
            float y = ownHeight;
            if (bottom > 0f && canvas != null && canvas.scaleFactor > 0f)   // the anchor is at half the height of the screen
                y = Mathf.Min(y, (bottom - Screen.height * 0.5f) / canvas.scaleFactor - TimerGap - rect.rect.height * 0.5f);
            if (!Mathf.Approximately(rect.anchoredPosition.y, y)) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
        }

        private void OnDisable()
        {
            if (sourceLabel != null) sourceLabel.canvasRenderer.SetAlpha(1f);
        }

        private bool FindSource()
        {
            if (sourceLabel != null && sourceGroup != null) return true;
            // WaveCounterUI builds its own canvas called "WaveCounterCanvas" at runtime.
            GameObject canvas = GameObject.Find("WaveCounterCanvas");
            if (canvas == null) return false;
            sourceGroup = canvas.GetComponent<CanvasGroup>();
            sourceLabel = canvas.GetComponentInChildren<TMP_Text>(true);
            return sourceLabel != null && sourceGroup != null;
        }

        private void LateUpdate()
        {
            if (text == null || group == null) return;
            if (!FindSource()) { group.alpha = 0f; return; }

            sourceLabel.canvasRenderer.SetAlpha(0f);   // hide the original, keep it working
            group.alpha = sourceGroup.alpha;
            if (group.alpha <= 0f) return;
            MakeRoomForTimer();

            if (text.text != sourceLabel.text) text.text = sourceLabel.text;
            text.color = sourceLabel.color;

            if (icon != null)
            {
                float w = text.preferredWidth;
                icon.anchoredPosition = new Vector2(-(w + iconGap), icon.anchoredPosition.y);
            }
        }
    }
}
