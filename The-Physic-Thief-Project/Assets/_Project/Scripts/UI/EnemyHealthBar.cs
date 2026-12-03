using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// World-space copy of Gino's HUD health bar, floating above an enemy: same slider, same "current / max" label and
    /// same green - yellow - red colors. It faces the camera, keeps the same size on screen while you are close, shrinks
    /// together with the enemy when you move away, and disappears when the enemy dies. The timer bars of pasted properties (PropertyTimerDisplay) stack in a column on top of it.
    /// </summary>
    [RequireComponent(typeof(HealthComponent))]
    public class EnemyHealthBar : MonoBehaviour
    {
        [Tooltip("The world-space canvas with the bar (Prefabs/UI/EnemyHealthBar).")]
        [SerializeField] private GameObject barPrefab;

        [Header("Placement")]
        [Tooltip("Meters between the top of the enemy and the bar.")]
        [SerializeField] private float heightOffset = 0.15f;
        [Tooltip("World size of one canvas unit. 0.009 makes the bar about 1.4 m wide.")]
        [SerializeField] private float unitsToMeters = 0.009f;
        [Tooltip("Up to this distance the bar keeps the same size on screen.")]
        [SerializeField] private float referenceDistance = 6f;
        [SerializeField] private float minScaleFactor = 0.5f;
        [Tooltip("How much the bar may grow past the reference distance. 1 = never: far away it shrinks like the enemy.")]
        [SerializeField] private float maxScaleFactor = 1f;
        [Tooltip("Beyond this distance the bar is hidden.")]
        [SerializeField] private float maxVisibleDistance = 30f;

        [Header("Colors and animation (as in the HUD)")]
        [SerializeField] private Color lowColor = new Color(0.92f, 0.25f, 0.25f, 1f);
        [SerializeField] private Color midColor = new Color(0.98f, 0.8f, 0.2f, 1f);
        [SerializeField] private Color highColor = new Color(0.30f, 0.85f, 0.40f, 1f);
        [SerializeField] private float barSpeed = 8f;

        private HealthComponent health;
        private RectTransform bar;
        private Slider slider;
        private Image fill;
        private TMP_Text label;
        private float topHeight;
        private float shownHealth = -1f;
        private int labelCurrent = -1, labelMax = -1;

        /// <summary>The bar instance (null without a prefab).</summary>
        public RectTransform Bar => bar;

        private void Awake()
        {
            health = GetComponent<HealthComponent>();

            // Measured once, with the model at rest, so that the bar does not bounce with the animations.
            topHeight = 0f;
            foreach (Renderer r in GetComponentsInChildren<Renderer>())
            {
                if (r.enabled) topHeight = Mathf.Max(topHeight, r.bounds.max.y - transform.position.y);
            }

            if (barPrefab == null)
            {
                Debug.LogWarning("[EnemyHealthBar] No bar prefab assigned.", this);
                enabled = false;
                return;
            }

            // Not a child of the enemy: it must not rotate, scale or be tinted with it.
            bar = (RectTransform)Instantiate(barPrefab).transform;
            bar.name = name + "_HealthBar";
            slider = bar.GetComponentInChildren<Slider>(true);
            label = bar.GetComponentInChildren<TMP_Text>(true);
            if (slider != null && slider.fillRect != null) fill = slider.fillRect.GetComponent<Image>();
            bar.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            if (bar != null) bar.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (bar != null) Destroy(bar.gameObject);
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (bar == null || cam == null) return;

            Vector3 anchor = AnchorPoint();
            float distance = Vector3.Distance(cam.transform.position, anchor);
            bool visible = !health.IsDead && distance <= maxVisibleDistance;
            if (bar.gameObject.activeSelf != visible) bar.gameObject.SetActive(visible);
            if (!visible) return;

            bar.position = anchor;
            bar.rotation = cam.transform.rotation;   // parallel to the screen, always upright
            bar.localScale = Vector3.one * ScaleAt(distance);
            ShowHealth();
        }

        /// <summary>
        /// World point just above the bar, where other labels of this enemy can start. False if the bar is not on screen.
        /// </summary>
        public bool TryGetStackAnchor(Camera cam, out Vector3 point)
        {
            point = default;
            if (!isActiveAndEnabled || bar == null || cam == null || health.IsDead) return false;

            Vector3 anchor = AnchorPoint();
            float distance = Vector3.Distance(cam.transform.position, anchor);
            if (distance > maxVisibleDistance) return false;

            float scale = ScaleAt(distance);
            point = anchor + cam.transform.up * ((bar.rect.height + 4f) * scale);
            return true;
        }

        private Vector3 AnchorPoint() => transform.position + Vector3.up * (topHeight + heightOffset);

        /// <summary>Size multiplier at this distance from the camera, shared with the other labels stacked on the bar.</summary>
        public float DistanceFactor(float distance) => Mathf.Clamp(distance / referenceDistance, minScaleFactor, maxScaleFactor);

        private float ScaleAt(float distance) => unitsToMeters * DistanceFactor(distance);

        private void ShowHealth()
        {
            float max = Mathf.Max(1f, health.MaxHP);
            shownHealth = shownHealth < 0f
                ? health.CurrentHP
                : Mathf.Lerp(shownHealth, health.CurrentHP, 1f - Mathf.Exp(-barSpeed * Time.deltaTime));

            if (slider != null)
            {
                slider.maxValue = max;
                slider.value = shownHealth;
            }
            if (fill != null)
            {
                float t = Mathf.Clamp01(shownHealth / max);
                fill.color = t < 0.5f ? Color.Lerp(lowColor, midColor, t * 2f) : Color.Lerp(midColor, highColor, (t - 0.5f) * 2f);
            }

            int current = Mathf.CeilToInt(health.CurrentHP), total = Mathf.CeilToInt(max);
            if (label != null && (current != labelCurrent || total != labelMax))
            {
                labelCurrent = current;
                labelMax = total;
                label.text = current + " / " + total;
            }
        }
    }
}
