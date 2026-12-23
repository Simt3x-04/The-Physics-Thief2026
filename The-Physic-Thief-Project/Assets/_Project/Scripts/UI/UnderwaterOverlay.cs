using System.Collections.Generic;
using PhysicsThief.Player;
using PhysicsThief.Properties;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Blue tint over the screen while the camera is below the surface of a liquid, so walking into the pond looks like
    /// being underwater instead of the water vanishing. A liquid is a PhysicalObject whose material is Water and that has
    /// an enabled trigger collider (liquids are triggers so things can pass through them): solid "water" such as the
    /// snowman, frozen water (solid collider) and evaporated water (colliders off) do not count.
    /// The surface is the top of the liquid's mesh renderers.
    /// Creates itself in any scene that has a PlayerController, like DamageFlashOverlay (no scene setup needed).
    /// </summary>
    public class UnderwaterOverlay : MonoBehaviour
    {
        [Header("Look")]
        [SerializeField] private Color tint = new Color(0.08f, 0.36f, 0.62f, 0.35f);
        [Tooltip("Seconds to fade the tint in or out when the camera crosses the surface.")]
        [SerializeField, Min(0f)] private float fadeTime = 0.2f;

        [Header("Detection")]
        [Tooltip("The camera counts as underwater only this far below the surface (meters), so it does not flicker at the surface.")]
        [SerializeField, Min(0f)] private float surfaceMargin = 0.02f;
        [Tooltip("Deepest point under a surface that still counts as inside that water (meters).")]
        [SerializeField, Min(0f)] private float maxDepth = 20f;

        private struct WaterBody
        {
            public PhysicalObject obj;
            public Collider[] colliders;   // read each frame: freezing makes them solid, evaporating turns them off
            public Bounds surface;         // world bounds of its meshes, read once: water does not move

            public bool IsLiquid
            {
                get
                {
                    for (int i = 0; i < colliders.Length; i++)
                    {
                        Collider c = colliders[i];
                        if (c != null && c.enabled && c.isTrigger && c.gameObject.activeInHierarchy) return true;
                    }
                    return false;
                }
            }
        }

        private readonly List<WaterBody> waters = new List<WaterBody>();
        private Image image;
        private float strength;   // 0 = clear, 1 = full tint

        /// <summary>True while the camera is underwater (before the fade).</summary>
        public bool IsCameraUnderwater { get; private set; }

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
            if (FindFirstObjectByType<UnderwaterOverlay>() != null) return;
            if (FindFirstObjectByType<PlayerController>() == null) return;   // menus etc.
            new GameObject("UnderwaterOverlay").AddComponent<UnderwaterOverlay>();
        }

        // ---------- setup ----------

        private void Awake()
        {
            BuildUI();
            Apply(0f);
        }

        private void Start() => FindWaters();

        private void BuildUI()
        {
            Canvas canvas = gameObject.GetComponent<Canvas>();
            if (canvas == null) canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2;   // under the damage flash (-1), the HUD and the menus, over the 3D world

            var imageObject = new GameObject("Tint", typeof(RectTransform));
            imageObject.transform.SetParent(transform, false);
            var rect = (RectTransform)imageObject.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            image = imageObject.AddComponent<Image>();
            image.raycastTarget = false;   // never block clicks
        }

        /// <summary>
        /// Collects the Water objects of the scene (whether each one is liquid is checked every frame).
        /// Runs at Start; call it again if water is spawned later.
        /// </summary>
        public void FindWaters()
        {
            waters.Clear();
            foreach (PhysicalObject obj in FindObjectsByType<PhysicalObject>(FindObjectsSortMode.None))
            {
                if (obj.GetMaterial() != MaterialTag.Water) continue;
                if (!TryGetSurface(obj, out Bounds surface)) continue;
                waters.Add(new WaterBody { obj = obj, colliders = obj.GetComponentsInChildren<Collider>(true), surface = surface });
            }
        }

        /// <summary>World bounds of the visible meshes of the water (the timer bars and other UI are not meshes).</summary>
        private static bool TryGetSurface(PhysicalObject obj, out Bounds surface)
        {
            surface = default;
            bool found = false;
            foreach (MeshRenderer meshRenderer in obj.GetComponentsInChildren<MeshRenderer>())
            {
                if (!meshRenderer.enabled) continue;
                if (found) surface.Encapsulate(meshRenderer.bounds);
                else surface = meshRenderer.bounds;
                found = true;
            }
            return found;
        }

        // ---------- detection ----------

        /// <summary>True if the point is under the surface of a liquid (not solid, frozen or evaporated water).</summary>
        public bool IsUnderwater(Vector3 point)
        {
            for (int i = 0; i < waters.Count; i++)
            {
                WaterBody water = waters[i];
                if (water.obj == null || !water.IsLiquid) continue;   // destroyed, solid, frozen or evaporated
                if (IsUnderSurface(point, water.surface, surfaceMargin, maxDepth)) return true;
            }
            return false;
        }

        /// <summary>Inside the surface's area seen from above, and between 'margin' and 'maxDepth' meters below its top.</summary>
        public static bool IsUnderSurface(Vector3 point, Bounds surface, float margin, float maxDepth)
        {
            if (point.x < surface.min.x || point.x > surface.max.x) return false;
            if (point.z < surface.min.z || point.z > surface.max.z) return false;
            float depth = surface.max.y - point.y;
            return depth > margin && depth < maxDepth;
        }

        private void Update()
        {
            Camera view = Camera.main;
            IsCameraUnderwater = view != null && IsUnderwater(view.transform.position);

            // Unscaled: the tint stays right while the game is paused.
            float step = fadeTime > 0f ? Time.unscaledDeltaTime / fadeTime : 1f;
            strength = Mathf.MoveTowards(strength, IsCameraUnderwater ? 1f : 0f, step);
            Apply(strength);
        }

        private void Apply(float amount)
        {
            if (image == null) return;
            Color color = tint;
            color.a = tint.a * amount;
            image.color = color;
            image.enabled = amount > 0.001f;
        }
    }
}
