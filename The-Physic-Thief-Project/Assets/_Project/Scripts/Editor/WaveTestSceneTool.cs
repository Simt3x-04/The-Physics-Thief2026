using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PhysicsThief.Enemies;
using PhysicsThief.Level;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Create Wave Test Scene.
    /// Copies VillageScene into a NEW scene (VillageScene itself is never opened or modified) and adds:
    /// a WaveSpawner, spawn points on free ground around the player, and a test WaveData asset.
    /// </summary>
    public static class WaveTestSceneTool
    {
        private const string SourceScene = "Assets/_Project/Scenes/VillageScene.unity";
        private const string TargetScene = "Assets/_Project/Scenes/WaveTestScene.unity";
        private const string WaveFolder = "Assets/_Project/Data/Waves";
        private const string WaveAsset = WaveFolder + "/Wave_Test.asset";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Enemies/";

        private const int SpawnPointCount = 8;
        private const float MinRadius = 15f;          // from the player
        private const float MaxRadius = 30f;
        private const float MinPointSpacing = 5f;     // between two spawn points
        private const float ClearanceRadius = 0.6f;   // free space needed for an enemy

        [MenuItem("Tools/Physics Thief/Create Wave Test Scene", false, 40)]
        public static void CreateWaveTestScene()
        {
            if (!File.Exists(SourceScene))
            {
                Dialog($"{SourceScene} not found.");
                return;
            }
            if (File.Exists(TargetScene) &&
                !EditorUtility.DisplayDialog("Wave Test Scene", $"{TargetScene} already exists. Replace it?", "Replace", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // 1. New scene = copy of VillageScene
            if (File.Exists(TargetScene)) AssetDatabase.DeleteAsset(TargetScene);
            if (!AssetDatabase.CopyAsset(SourceScene, TargetScene))
            {
                Dialog("Could not copy VillageScene.");
                return;
            }
            var scene = EditorSceneManager.OpenScene(TargetScene, OpenSceneMode.Single);

            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player == null)
            {
                Dialog("No GameObject tagged 'Player' in the scene.");
                return;
            }

            // The VillageScene terrains are on an unnamed layer: ground checks that use the "Ground" layer
            // (e.g. the Hornet's hover height) would not see them. In this test scene only, move them to "Ground".
            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer >= 0)
                foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
                    terrain.gameObject.layer = groundLayer;

            // Enemies placed by hand in the level (bosses included) are not part of the waves: remove them from this
            // test scene, so that only the wave's enemies are around. VillageScene keeps them.
            var removedEnemies = new List<string>();
            foreach (EnemyBase enemy in Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (enemy == null) continue;   // already removed together with a parent
                GameObject go = PrefabUtility.IsPartOfPrefabInstance(enemy)
                    ? PrefabUtility.GetOutermostPrefabInstanceRoot(enemy)
                    : enemy.gameObject;
                removedEnemies.Add(go.name);
                Object.DestroyImmediate(go);
            }

            // 2. Wave asset
            WaveData wave = CreateOrLoadWave();

            // 3. Hierarchy: WaveTest / WaveSpawner, SpawnPoints, Enemies
            var root = new GameObject("WaveTest");
            var spawnerGo = new GameObject("WaveSpawner");
            spawnerGo.transform.SetParent(root.transform, false);
            var pointsRoot = new GameObject("SpawnPoints").transform;
            pointsRoot.SetParent(root.transform, false);
            var enemiesRoot = new GameObject("Enemies").transform;
            enemiesRoot.SetParent(root.transform, false);

            List<Transform> points = CreateSpawnPoints(player.transform, pointsRoot);

            var spawner = spawnerGo.AddComponent<WaveSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("wave").objectReferenceValue = wave;
            so.FindProperty("startOnPlay").boolValue = true;
            so.FindProperty("enemyParent").objectReferenceValue = enemiesRoot;
            so.FindProperty("logEvents").boolValue = true;
            var arr = so.FindProperty("spawnPoints");
            arr.arraySize = points.Count;
            for (int i = 0; i < points.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            // On-screen counter of the enemies left in the wave (finds the WaveSpawner on the same GameObject)
            spawnerGo.AddComponent<PhysicsThief.UI.WaveCounterUI>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = spawnerGo;
            EditorGUIUtility.PingObject(spawnerGo);

            string warning = points.Count < SpawnPointCount
                ? $"\n\nOnly {points.Count} free spots found around the player: add more spawn points by hand."
                : "";
            string bosses = removedEnemies.Count > 0
                ? $"\n\nEnemies placed by hand removed from this scene: {string.Join(", ", removedEnemies)}."
                : "";
            Dialog($"Created {TargetScene}\n\n{points.Count} spawn points around the player, wave '{wave.name}' " +
                   $"({wave.TotalEnemies} enemies, max {wave.MaxAliveEnemies} alive). Press Play to test.{warning}{bosses}");
        }

        // ---------------------------------------------------------------- wave

        private static WaveData CreateOrLoadWave()
        {
            var existing = AssetDatabase.LoadAssetAtPath<WaveData>(WaveAsset);
            if (existing != null) return existing; // keep the user's tweaks

            if (!AssetDatabase.IsValidFolder(WaveFolder)) AssetDatabase.CreateFolder("Assets/_Project/Data", "Waves");

            var wave = ScriptableObject.CreateInstance<WaveData>();
            AssetDatabase.CreateAsset(wave, WaveAsset);

            var so = new SerializedObject(wave);
            so.FindProperty("displayName").stringValue = "Test Wave";
            so.FindProperty("maxAliveEnemies").intValue = 4;

            var groups = so.FindProperty("groups");
            groups.arraySize = 0;
            AddGroup(groups, "CornSoldierPrefab", 3, 1f, 0f);
            AddGroup(groups, "AngryCarrotPrefab", 2, 1f, 2f);
            AddGroup(groups, "HornetPrefab", 2, 1.5f, 2f);
            AddGroup(groups, "SpearBeetlePrefab", 1, 0f, 3f);
            so.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.SaveAssets();
            return wave;
        }

        private static void AddGroup(SerializedProperty groups, string prefabName, int count, float interval, float delay)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefabName + ".prefab");
            var enemy = prefab != null ? prefab.GetComponent<EnemyBase>() : null;
            if (enemy == null)
            {
                Debug.LogWarning($"[Wave Test Scene] {PrefabFolder}{prefabName}.prefab missing or without an EnemyBase: group skipped");
                return;
            }

            int i = groups.arraySize;
            groups.arraySize++;
            var g = groups.GetArrayElementAtIndex(i);
            g.FindPropertyRelative("enemyPrefab").objectReferenceValue = enemy;
            g.FindPropertyRelative("count").intValue = count;
            g.FindPropertyRelative("spawnInterval").floatValue = interval;
            g.FindPropertyRelative("delayBeforeGroup").floatValue = delay;
        }

        // ---------------------------------------------------------------- spawn points

        /// <summary>Spawn points on free ground around the player: rings from MinRadius to MaxRadius, facing the player.</summary>
        private static List<Transform> CreateSpawnPoints(Transform player, Transform parent)
        {
            Physics.SyncTransforms();
            var result = new List<Transform>();
            var used = new List<Vector3>();

            for (float radius = MinRadius; radius <= MaxRadius && used.Count < SpawnPointCount; radius += 5f)
            {
                for (int step = 0; step < 24 && used.Count < SpawnPointCount; step++)
                {
                    // Offset every ring so the points do not line up
                    float angle = (step * 15f + radius * 7f) * Mathf.Deg2Rad;
                    Vector3 flat = player.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;

                    if (!TryGroundPoint(flat, out Vector3 ground)) continue;
                    if (!IsClear(ground)) continue;
                    if (used.Exists(u => Vector3.Distance(u, ground) < MinPointSpacing)) continue;

                    used.Add(ground);
                }
            }

            for (int i = 0; i < used.Count; i++)
            {
                var t = new GameObject($"SpawnPoint_{i + 1:00}").transform;
                t.SetParent(parent, false);
                t.position = used[i] + Vector3.up * 0.1f;
                Vector3 toPlayer = player.position - used[i];
                toPlayer.y = 0f;
                if (toPlayer.sqrMagnitude > 0.01f) t.rotation = Quaternion.LookRotation(toPlayer);
                result.Add(t);
            }
            return result;
        }

        /// <summary>Ground height from the terrain under the point (ignores roofs and trees).</summary>
        private static bool TryGroundPoint(Vector3 flat, out Vector3 ground)
        {
            foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                Vector3 origin = terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (flat.x < origin.x || flat.x > origin.x + size.x || flat.z < origin.z || flat.z > origin.z + size.z) continue;

                ground = new Vector3(flat.x, origin.y + terrain.SampleHeight(flat), flat.z);
                return true;
            }

            // No terrain here: raycast down
            if (Physics.Raycast(flat + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point;
                return true;
            }

            ground = default;
            return false;
        }

        /// <summary>True if an enemy-sized capsule standing on the point touches nothing but the terrain.</summary>
        private static bool IsClear(Vector3 ground)
        {
            Vector3 bottom = ground + Vector3.up * (ClearanceRadius + 0.2f);
            Vector3 top = ground + Vector3.up * 2f;
            foreach (Collider c in Physics.OverlapCapsule(bottom, top, ClearanceRadius, ~0, QueryTriggerInteraction.Ignore))
                if (!(c is TerrainCollider)) return false;
            return true;
        }

        private static void Dialog(string message) => EditorUtility.DisplayDialog("Wave Test Scene", message, "OK");
    }
}
