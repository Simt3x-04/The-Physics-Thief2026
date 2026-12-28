using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Level;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Minimap in the top-left corner of the screen: a red square for each enemy alive, a slightly bigger blue square
    /// for the player. North up (world +Z up, +X right), fixed scale: the map covers the island (the land above the sea
    /// around the invisible walls of the fences, BoundaryNames); without a sea, the walls alone; without them, the
    /// terrain. Something outside that area is drawn on the edge of the map. Under the markers, a picture of the
    /// island drawn once at the start (MinimapBackground): coastline, fence line, buildings. Big objects that can move
    /// (the train, VehicleNames) are drawn as a box that follows them.
    ///
    /// Created by itself in every scene that has a LevelManager, like the interactive tutorial: no prefab or scene
    /// wiring. Hidden while the game is not being played (pause menu, death and ending screens, "How to play" guide).
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        private const float MapSize = 200f;            // canvas units, reference 1920x1080
        private const float Margin = 24f;              // from the top and left edges of the screen
        private const float Pad = 8f;                  // panel around the map, like the tutorial card
        private const float Outline = 1.5f;            // dark / white edge around the markers
        private const float EnemySize = 7f;
        private const float PlayerSize = 11f;
        private const float EnemyRefreshSeconds = 0.25f;   // how often new enemies are looked for (positions: every frame)
        private const float BoundaryPadding = 3f;      // metres of margin around the walls
        private const float FallbackWorldSize = 200f;  // map size in metres if the level has no terrain, centred on the player

        // Parents of the walls that close the playable area, most precise first: the walls along the fences, then the
        // outer ring of the island.
        private static readonly string[] BoundaryNames = { "InvisibleWall", "AirWall" };

        // Physical objects drawn with their shape, following them: their name contains one of these.
        private static readonly string[] VehicleNames = { "Train" };

        // The palette of the HUD: night blue panel (scanner panel, tutorial card), red of the crosshair.
        private static readonly Color PanelColor = new Color(0.06f, 0.09f, 0.16f, 0.9f);
        private static readonly Color MapColor = new Color(0.10f, 0.13f, 0.27f, 1f);
        private static readonly Color EnemyColor = new Color(0.88f, 0.13f, 0.13f, 1f);
        private static readonly Color EnemyEdge = new Color(0.06f, 0.09f, 0.16f, 0.9f);
        private static readonly Color PlayerColor = new Color(0.25f, 0.55f, 1f, 1f);
        private static readonly Color PlayerEdge = Color.white;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<Minimap>() != null) return;
            if (FindFirstObjectByType<LevelManager>() == null) return;   // main menu: no map

            var root = new GameObject("Minimap");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<Minimap>();
        }

        private readonly List<EnemyBase> enemies = new List<EnemyBase>();
        private readonly List<RectTransform> enemyMarkers = new List<RectTransform>();
        private GameObject canvasObject;
        private RectTransform map;
        private RectTransform playerMarker;
        private Transform player;
        private Rect world;          // x/z area of the level shown by the map
        private bool hasTerrain;
        private float nextEnemyRefresh;
        private Texture2D background;
        private readonly List<Vehicle> vehicles = new List<Vehicle>();

        /// <summary>A moving object drawn as a box: its footprint in its own space, and the box on the map.</summary>
        private struct Vehicle
        {
            public Transform Target;
            public Bounds Footprint;
            public RectTransform Marker;
        }

        private void Awake()
        {
            BuildUI();
            bool hasBoundary = TryGetBoundaryArea(out world, out GameObject walls);
            hasTerrain = hasBoundary || TryGetTerrainArea(out world);
            if (hasBoundary && MinimapBackground.TryGetIslandArea(world, out Rect island)) world = island;
            if (!hasTerrain) return;   // the area follows the player: no fixed picture

            var picture = new GameObject("Island", typeof(RectTransform), typeof(RawImage));
            var pictureRect = (RectTransform)picture.transform;
            pictureRect.SetParent(map, false);
            pictureRect.SetAsFirstSibling();   // under the markers
            pictureRect.anchorMin = Vector2.zero;
            pictureRect.anchorMax = Vector2.one;
            pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;
            var image = picture.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.texture = background = MinimapBackground.Draw(world, walls);
            FindVehicles();
        }

        private void OnDestroy()
        {
            if (canvasObject != null) Destroy(canvasObject);
            if (background != null) Destroy(background);
        }

        private void LateUpdate()
        {
            GameManager gm = GameManager.Instance;
            bool visible = gm == null || gm.State == GameState.Playing;
            if (canvasObject.activeSelf != visible) canvasObject.SetActive(visible);
            if (!visible) return;

            if (player == null)
            {
                PlayerController controller = FindFirstObjectByType<PlayerController>();
                player = controller != null ? controller.transform : null;
            }
            if (!hasTerrain && player != null)
                world = new Rect(player.position.x - FallbackWorldSize * 0.5f, player.position.z - FallbackWorldSize * 0.5f,
                                 FallbackWorldSize, FallbackWorldSize);

            if (Time.unscaledTime >= nextEnemyRefresh)
            {
                nextEnemyRefresh = Time.unscaledTime + EnemyRefreshSeconds;
                enemies.Clear();
                enemies.AddRange(FindObjectsByType<EnemyBase>(FindObjectsSortMode.None));
            }

            int shown = 0;
            foreach (EnemyBase enemy in enemies)
            {
                if (enemy == null || enemy.IsDead || !enemy.isActiveAndEnabled) continue;
                if (shown == enemyMarkers.Count) enemyMarkers.Add(Square("Enemy", EnemySize, EnemyColor, EnemyEdge));
                RectTransform marker = enemyMarkers[shown++];
                if (!marker.gameObject.activeSelf) marker.gameObject.SetActive(true);
                marker.anchoredPosition = ToMap(enemy.transform.position);
            }
            for (int i = shown; i < enemyMarkers.Count; i++)
                if (enemyMarkers[i].gameObject.activeSelf) enemyMarkers[i].gameObject.SetActive(false);

            float scale = MapSize / world.width;
            foreach (Vehicle vehicle in vehicles)
            {
                bool alive = vehicle.Target != null && vehicle.Target.gameObject.activeInHierarchy;
                if (vehicle.Marker.gameObject.activeSelf != alive) vehicle.Marker.gameObject.SetActive(alive);
                if (!alive) continue;
                vehicle.Marker.anchoredPosition = ToMap(vehicle.Target.TransformPoint(vehicle.Footprint.center));
                vehicle.Marker.sizeDelta = new Vector2(vehicle.Footprint.size.x * vehicle.Target.lossyScale.x,
                                                       vehicle.Footprint.size.z * vehicle.Target.lossyScale.z) * scale;
                vehicle.Marker.localRotation = Quaternion.Euler(0f, 0f, -vehicle.Target.eulerAngles.y);
            }

            bool hasPlayer = player != null;
            if (playerMarker.gameObject.activeSelf != hasPlayer) playerMarker.gameObject.SetActive(hasPlayer);
            if (hasPlayer)
            {
                playerMarker.anchoredPosition = ToMap(player.position);
                playerMarker.SetAsLastSibling();   // always above the enemies
            }
        }

        /// <summary>The objects of VehicleNames, each with the box of its meshes in its own space.</summary>
        private void FindVehicles()
        {
            foreach (PhysicalObject physical in FindObjectsByType<PhysicalObject>(FindObjectsSortMode.None))
            {
                Transform root = physical.transform;
                if (!IsVehicle(root.name)) continue;
                if (vehicles.Exists(v => v.Target == root || root.IsChildOf(v.Target))) continue;   // a part of one already found

                bool any = false;
                Bounds footprint = default;
                Matrix4x4 toRoot = root.worldToLocalMatrix;
                foreach (MeshFilter part in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (part.sharedMesh == null) continue;
                    // A static part shares one merged mesh with the scenery: its box in the world is used instead.
                    Renderer renderer = part.GetComponent<Renderer>();
                    bool merged = renderer != null && renderer.isPartOfStaticBatch;
                    Bounds mesh = merged ? renderer.bounds : part.sharedMesh.bounds;
                    Matrix4x4 toRootSpace = merged ? toRoot : toRoot * part.transform.localToWorldMatrix;
                    for (int c = 0; c < 8; c++)
                    {
                        Vector3 corner = mesh.center + Vector3.Scale(mesh.extents,
                            new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                        Vector3 p = toRootSpace.MultiplyPoint3x4(corner);
                        if (!any) { footprint = new Bounds(p, Vector3.zero); any = true; }
                        else footprint.Encapsulate(p);
                    }
                }
                if (!any) continue;

                RectTransform marker = Box(root.name, map, MinimapBackground.BuildingColor, 12f);
                marker.anchorMin = marker.anchorMax = marker.pivot = new Vector2(0.5f, 0.5f);
                marker.SetSiblingIndex(1);   // above the island picture, under enemies and player
                vehicles.Add(new Vehicle { Target = root, Footprint = footprint, Marker = marker });
            }
        }

        private static bool IsVehicle(string name)
        {
            foreach (string vehicle in VehicleNames)
                if (name.IndexOf(vehicle, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>World position to a point on the map (from its centre), clamped inside the map.</summary>
        private Vector2 ToMap(Vector3 position)
        {
            float u = Mathf.InverseLerp(world.xMin, world.xMax, position.x) - 0.5f;
            float v = Mathf.InverseLerp(world.yMin, world.yMax, position.z) - 0.5f;
            float edge = MapSize * 0.5f - PlayerSize;   // a marker on the edge stays whole inside the rounded corners
            return new Vector2(Mathf.Clamp(u * MapSize, -edge, edge), Mathf.Clamp(v * MapSize, -edge, edge));
        }

        /// <summary>The x/z area closed by the colliders under the first BoundaryNames object found ('walls'), made square.</summary>
        private static bool TryGetBoundaryArea(out Rect area, out GameObject walls)
        {
            area = default;
            walls = null;
            foreach (string name in BoundaryNames)
            {
                walls = GameObject.Find(name);
                if (walls == null) continue;

                bool any = false;
                Bounds bounds = default;
                foreach (Collider c in walls.GetComponentsInChildren<Collider>())
                {
                    if (!any) { bounds = c.bounds; any = true; }
                    else bounds.Encapsulate(c.bounds);
                }
                if (!any) { walls = null; continue; }

                area = Square(bounds.min.x - BoundaryPadding, bounds.min.z - BoundaryPadding,
                              bounds.max.x + BoundaryPadding, bounds.max.z + BoundaryPadding);
                return area.width > 0f;
            }
            return false;
        }

        /// <summary>The x/z area of all the active terrains, made square (the map is square) around its centre.</summary>
        private static bool TryGetTerrainArea(out Rect area)
        {
            area = default;
            bool any = false;
            float minX = 0f, minZ = 0f, maxX = 0f, maxZ = 0f;
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                Vector3 p = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (!any) { minX = p.x; minZ = p.z; maxX = p.x + size.x; maxZ = p.z + size.z; any = true; continue; }
                minX = Mathf.Min(minX, p.x);
                minZ = Mathf.Min(minZ, p.z);
                maxX = Mathf.Max(maxX, p.x + size.x);
                maxZ = Mathf.Max(maxZ, p.z + size.z);
            }
            if (!any) return false;

            area = Square(minX, minZ, maxX, maxZ);
            return area.width > 0f;
        }

        /// <summary>The smallest square holding the rectangle, around the same centre (the map is square).</summary>
        internal static Rect Square(float minX, float minZ, float maxX, float maxZ)
        {
            float side = Mathf.Max(maxX - minX, maxZ - minZ);
            Vector2 centre = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            return new Rect(centre.x - side * 0.5f, centre.y - side * 0.5f, side, side);
        }

        private void BuildUI()
        {
            canvasObject = new GameObject("MinimapCanvas", typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;   // with the other HUD overlays, below the tutorial card (500) and the menus

            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // A rounded panel like the tutorial card and the scanner panel, with the map inside it, rounded too.
            RectTransform panel = Box("Panel", canvasObject.transform, PanelColor, 1.2f);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(Margin, -Margin);
            panel.sizeDelta = new Vector2(MapSize + Pad * 2f, MapSize + Pad * 2f);

            map = Box("Map", panel, MapColor, 2f);
            map.anchorMin = map.anchorMax = map.pivot = new Vector2(0.5f, 0.5f);
            map.sizeDelta = new Vector2(MapSize, MapSize);
            map.gameObject.AddComponent<Mask>();   // the island picture and the markers follow the rounded corners

            playerMarker = Square("Player", PlayerSize, PlayerColor, PlayerEdge);
        }

        /// <summary>A marker: a rounded square of 'size' with a thin edge of 'edge' around it, so it reads on any ground.</summary>
        private RectTransform Square(string name, float size, Color color, Color edge)
        {
            RectTransform outer = Box(name, map, edge, 14f);
            outer.anchorMin = outer.anchorMax = outer.pivot = new Vector2(0.5f, 0.5f);
            outer.sizeDelta = new Vector2(size + Outline * 2f, size + Outline * 2f);

            RectTransform inner = Box("Fill", outer, color, 16f);
            inner.anchorMin = inner.anchorMax = inner.pivot = new Vector2(0.5f, 0.5f);
            inner.sizeDelta = new Vector2(size, size);
            return outer;
        }

        /// <summary>A rounded box (UIShapes.Rounded); a higher cornerScale gives smaller corners.</summary>
        private static RectTransform Box(string name, Transform parent, Color color, float cornerScale)
        {
            var box = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)box.transform;
            rect.SetParent(parent, false);
            var image = box.GetComponent<Image>();
            image.sprite = UIShapes.Rounded();
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = cornerScale;
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }
    }
}
