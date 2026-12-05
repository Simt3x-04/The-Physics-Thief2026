using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Level;
using PhysicsThief.Enemies;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// On-screen wave counter: while a wave runs it shows how many of its enemies are still left to defeat
    /// (alive + not spawned yet), then "Wave cleared!" for a few seconds when the last one dies.
    /// When a boss spawns it shows "A boss has spawned!" instead, for as long as the boss is alive.
    /// It builds its own screen-space canvas and follows every WaveSpawner of the scene (the waves and the boss
    /// use different spawners), so it can sit on any GameObject, e.g. the WaveSpawner's.
    /// </summary>
    public class WaveCounterUI : MonoBehaviour
    {
        [Tooltip("The spawners to follow. If empty: every WaveSpawner in the scene (waves and boss).")]
        [SerializeField] private WaveSpawner[] spawners;

        [Header("Look")]
        [Tooltip("Font of the counter. If empty, TextMeshPro's default font (the same one the HUD uses).")]
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private float fontSize = 34f;
        [SerializeField] private Color textColor = Color.white;
        [Tooltip("Color of the number when only a few enemies are left.")]
        [SerializeField] private Color lastEnemiesColor = new Color(0.98f, 0.8f, 0.2f, 1f);
        [SerializeField] private int lastEnemiesThreshold = 2;
        [SerializeField] private Color clearedColor = new Color(0.30f, 0.85f, 0.40f, 1f);
        [Tooltip("Gap between the counter and the top of the inventory (briefcase) bar, in reference pixels (1920x1080).")]
        [SerializeField] private float gapAboveInventory = 45f;
        [Tooltip("Distance from the bottom of the screen when no inventory bar is found.")]
        [SerializeField] private float fallbackBottomMargin = 190f;

        [Header("Wave cleared")]
        [SerializeField] private string clearedText = "Wave cleared!";
        [SerializeField] private float clearedDuration = 3f;

        [Header("Boss")]
        [SerializeField] private string bossText = "A boss has spawned!";
        [SerializeField] private Color bossColor = new Color(0.95f, 0.25f, 0.25f, 1f);

        private TextMeshProUGUI label;
        private RectTransform labelRect;
        private BriefcaseSlotView[] inventorySlots;
        private readonly Vector3[] corners = new Vector3[4];
        private CanvasGroup group;
        private Coroutine clearedRoutine;
        private int shownLeft = -1;
        private int shownTotal = -1;
        private WaveSpawner spawner;   // the spawner whose wave is running now
        private BossBase boss;         // the boss of the running wave, while it is alive

        /// <summary>Enemies of the current wave not defeated yet: alive ones plus the ones still waiting to spawn.</summary>
        public int EnemiesLeft => spawner != null && spawner.IsRunning ? spawner.AliveCount + spawner.RemainingToSpawn : 0;

        /// <summary>The text currently shown (empty when hidden). Handy for tests.</summary>
        public string Text => label != null && group != null && group.alpha > 0f ? label.text : string.Empty;

        private void Awake()
        {
            if (spawners == null || spawners.Length == 0)
                spawners = FindObjectsByType<WaveSpawner>(FindObjectsSortMode.None);
            if (spawners.Length == 0) Debug.LogWarning("[WaveCounterUI] No WaveSpawner found: the counter stays hidden.", this);

            BuildUI();
            Hide();
        }

        private void OnEnable()
        {
            foreach (WaveSpawner s in spawners)
            {
                if (s == null) continue;
                s.WaveStarted += OnWaveStarted;
                s.WaveCompleted += OnWaveCompleted;
                s.EnemySpawned += OnEnemySpawned;
            }
        }

        private void OnDisable()
        {
            foreach (WaveSpawner s in spawners)
            {
                if (s == null) continue;
                s.WaveStarted -= OnWaveStarted;
                s.WaveCompleted -= OnWaveCompleted;
                s.EnemySpawned -= OnEnemySpawned;
            }
        }

        private void OnDestroy()
        {
            if (label != null) Destroy(label.canvas.gameObject);
        }

        private void Start()
        {
            // The wave may have started before this component subscribed (Start On Play runs in the spawner's Start)
            foreach (WaveSpawner s in spawners)
            {
                if (s == null || !s.IsRunning) continue;
                OnWaveStarted(s.CurrentWave);
                foreach (EnemyBase e in s.AliveEnemies) OnEnemySpawned(e);
                break;
            }
        }

        private void Update()
        {
            // Ending screen: time is frozen, so "Wave cleared!" would never go away on its own
            if (GameManager.Instance != null && GameManager.Instance.State == GameState.Ending)
            {
                if (group.alpha > 0f)
                {
                    if (clearedRoutine != null) StopCoroutine(clearedRoutine);
                    clearedRoutine = null;
                    Hide();
                }
                return;
            }

            if (spawner == null || !spawner.IsRunning)
            {
                spawner = null;
                foreach (WaveSpawner s in spawners)
                    if (s != null && s.IsRunning) { spawner = s; break; }
            }
            // Polling keeps the number right whatever changes it: spawns, kills, enemies destroyed without dying
            if (spawner == null || spawner.CurrentWave == null) return;

            if (boss != null && !boss.IsDead)
            {
                if (shownLeft == -2) return;   // boss message already shown
                shownLeft = shownTotal = -2;
                label.color = bossColor;
                label.text = bossText;
                return;
            }
            boss = null;

            int left = EnemiesLeft;
            int total = spawner.CurrentWave.TotalEnemies;
            if (left == shownLeft && total == shownTotal) return;
            shownLeft = left;
            shownTotal = total;

            string color = ColorUtility.ToHtmlStringRGB(left <= lastEnemiesThreshold ? lastEnemiesColor : textColor);
            label.color = textColor;
            label.text = $"Enemies left: <color=#{color}>{left}</color> / {total}";
        }

        private void OnWaveStarted(WaveData wave)
        {
            if (clearedRoutine != null) StopCoroutine(clearedRoutine);
            clearedRoutine = null;
            shownLeft = shownTotal = -1;   // force a refresh in the next Update
            boss = null;
            spawner = null;                // picked again in Update: the one that is running now
            group.alpha = 1f;
        }

        private void OnEnemySpawned(EnemyBase enemy)
        {
            if (enemy is BossBase b && !b.IsDead) boss = b;
        }

        private void OnWaveCompleted(WaveData wave)
        {
            if (clearedRoutine != null) StopCoroutine(clearedRoutine);
            boss = null;
            clearedRoutine = StartCoroutine(ShowCleared());
        }

        private IEnumerator ShowCleared()
        {
            label.color = clearedColor;
            label.text = clearedText;
            group.alpha = 1f;
            yield return new WaitForSeconds(clearedDuration);
            Hide();
            clearedRoutine = null;
        }

        private void LateUpdate()
        {
            if (group.alpha > 0f) PlaceAboveInventory();
        }

        /// <summary>
        /// Keeps the counter just above the briefcase slots, wherever the HUD puts them
        /// (the top of the screen is taken by the player's health bar).
        /// </summary>
        private void PlaceAboveInventory()
        {
            if (inventorySlots == null || inventorySlots.Length == 0)
                inventorySlots = FindObjectsByType<BriefcaseSlotView>(FindObjectsSortMode.None);

            float top = float.MinValue;
            foreach (BriefcaseSlotView slot in inventorySlots)
            {
                if (slot == null || !slot.isActiveAndEnabled) continue;
                Canvas slotCanvas = slot.GetComponentInParent<Canvas>();
                if (slotCanvas == null) continue;
                Camera cam = slotCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : slotCanvas.worldCamera;
                // Children too: the slot number / lock label can stick out above the slot's own rect
                foreach (RectTransform r in slot.GetComponentsInChildren<RectTransform>())
                {
                    r.GetWorldCorners(corners);
                    top = Mathf.Max(top, RectTransformUtility.WorldToScreenPoint(cam, corners[1]).y);   // top-left corner
                }
            }

            float scale = label.canvas.scaleFactor > 0f ? label.canvas.scaleFactor : 1f;
            float y = top > float.MinValue ? top / scale + gapAboveInventory : fallbackBottomMargin;
            if (!Mathf.Approximately(labelRect.anchoredPosition.y, y)) labelRect.anchoredPosition = new Vector2(0f, y);
        }

        private void Hide()
        {
            group.alpha = 0f;
            shownLeft = shownTotal = -1;
        }

        /// <summary>Own overlay canvas (not a child of this object, so it is not moved or scaled with it).</summary>
        private void BuildUI()
        {
            var canvasGo = new GameObject("WaveCounterCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            group = canvasGo.GetComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;   // never steals clicks from the menus

            var labelGo = new GameObject("WaveCounter", typeof(RectTransform));
            labelGo.transform.SetParent(canvasGo.transform, false);
            var rect = (RectTransform)labelGo.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);   // bottom center, moved above the inventory bar
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, fallbackBottomMargin);
            labelRect = rect;
            rect.sizeDelta = new Vector2(800f, 60f);

            label = labelGo.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.color = textColor;
            label.raycastTarget = false;
            label.richText = true;

            // Dark outline, readable on sky and grass alike (TMP gives this label its own material copy)
            label.outlineWidth = 0.2f;
            label.outlineColor = new Color32(0, 0, 0, 200);
        }
    }
}
