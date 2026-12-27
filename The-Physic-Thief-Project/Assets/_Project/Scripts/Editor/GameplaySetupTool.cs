using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Level;
using PhysicsThief.Player;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Add Gameplay To Open Scene.
    /// Adds to a level scene (a copy of the village, with player, HUD and GameManager) everything the game needs and
    /// that is not decoration: player spawn and checkpoints, retry, the enemy waves around the player and the final boss.
    /// Only what is missing is added, so it is safe to run it again. Move the created objects by hand afterwards.
    ///
    /// Tools > Physics Thief > Make Start Load Open Scene.
    /// Makes the Start button of the main menu load the open scene.
    /// </summary>
    public static class GameplaySetupTool
    {
        private const string MainMenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Enemies/";
        private const string CheckpointPrefab = "Assets/_Project/Prefabs/Level/Checkpoint.prefab";
        private const string WaveFolder = "Assets/_Project/Data/Waves";
        private const int SpawnPointCount = 8;
        private const float MinRadius = 15f;          // from the player
        private const float MaxRadius = 30f;
        private const float MinPointSpacing = 5f;     // between two spawn points
        private const float ClearanceRadius = 0.6f;   // free space needed for an enemy
        private const long LargeFileBytes = 50L * 1024 * 1024;   // GitHub refuses files over 100 MB

        [MenuItem("Tools/Physics Thief/Add Gameplay To Open Scene", false, 41)]
        public static void AddFromMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path) || scene.path == MainMenuScene)
            {
                Dialog("Open the level scene first (and save it once).");
                return;
            }

            bool remove = false;
            if (Object.FindObjectsByType<EnemyBase>(FindObjectsSortMode.None).Length > 0)
                remove = EditorUtility.DisplayDialog("Add Gameplay",
                    "There are enemies placed by hand in this scene. The waves spawn the enemies (and the final boss), " +
                    "so they are usually removed.", "Remove them", "Keep them");

            Dialog(Setup(scene, remove));
        }

        /// <summary>Adds the missing gameplay objects to the scene, saves it and returns a summary.</summary>
        public static string Setup(Scene scene, bool removeHandPlacedEnemies)
        {
            GameObject playerObject = GameObject.FindGameObjectWithTag("Player");
            var player = playerObject != null ? playerObject.GetComponent<PlayerController>() : null;
            if (player == null) return "No player (tag 'Player' with a PlayerController) in this scene: nothing was added.";

            Physics.SyncTransforms();
            var report = new List<string>();

            EnemyBase[] placed = Object.FindObjectsByType<EnemyBase>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            MathExamMiniBoss placedBoss = placed.OfType<MathExamMiniBoss>().FirstOrDefault();
            Vector3? placedBossPosition = placedBoss != null ? placedBoss.transform.position : (Vector3?)null;

            if (removeHandPlacedEnemies && placed.Length > 0)
            {
                int removed = 0;
                foreach (EnemyBase enemy in placed)
                {
                    if (enemy == null) continue;
                    GameObject go = PrefabUtility.IsPartOfPrefabInstance(enemy)
                        ? PrefabUtility.GetOutermostPrefabInstanceRoot(enemy)
                        : enemy.gameObject;
                    Object.DestroyImmediate(go);
                    removed++;
                }
                Physics.SyncTransforms();
                report.Add($"removed {removed} enemies placed by hand");
            }

            SetUpRespawn(player, report);
            SetUpGroundLayer(report);
            SetUpWaves(player.transform, placedBossPosition, report);

            if (Object.FindFirstObjectByType<GameManager>() == null)
                report.Add("WARNING: no GameManager in this scene, Retry will not work when playing it directly");

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            TrackWithLfsIfLarge(scene.path, report);

            string summary = $"{scene.name}: " + (report.Count > 0 ? string.Join("; ", report) : "everything was already there") + ".";
            Debug.Log("[Gameplay Setup] " + summary);
            return summary;
        }

        // ---------------------------------------------------------------- player spawn, checkpoints, retry

        private static void SetUpRespawn(PlayerController player, List<string> report)
        {
            var manager = Object.FindFirstObjectByType<LevelManager>();
            if (manager == null)
            {
                var root = new GameObject("LevelManager");
                manager = root.AddComponent<LevelManager>();
                var spawn = new GameObject("SpawnPoint").transform;
                spawn.SetParent(root.transform, false);
                spawn.SetPositionAndRotation(player.transform.position, Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f));
                SetReference(manager, "player", player);
                SetReference(manager, "playerHealth", player.GetComponent<HealthComponent>());
                SetReference(manager, "defaultSpawnPoint", spawn);
                report.Add("added LevelManager with the player spawn");
            }

            if (manager.GetComponent<EnemyRespawner>() == null && Object.FindFirstObjectByType<EnemyRespawner>() == null)
            {
                manager.gameObject.AddComponent<EnemyRespawner>();
                report.Add("added the enemy respawn on Retry");
            }

            if (Object.FindObjectsByType<Checkpoint>(FindObjectsSortMode.None).Length > 0) return;

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CheckpointPrefab);
            if (prefab == null) { report.Add("WARNING: checkpoint prefab not found"); return; }

            int placedCount = 0;
            foreach (float angle in new[] { 0f, 120f, 240f })
            {
                if (placedCount == 2) break;
                if (!TryFreePoint(player.transform.position, angle, 35f, out Vector3 point)) continue;
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, manager.gameObject.scene);
                instance.name = "Checkpoint_" + (++placedCount);
                instance.transform.SetParent(manager.transform, false);
                instance.transform.position = point;
                SetReference(instance.GetComponent<Checkpoint>(), "levelManager", manager);
            }
            report.Add($"added {placedCount} checkpoints (move them where you want)");
        }

        // The terrains of the village are on an unnamed layer: ground checks that use "Ground" (e.g. the Hornet) need it.
        private static void SetUpGroundLayer(List<string> report)
        {
            int ground = LayerMask.NameToLayer("Ground");
            if (ground < 0) return;
            int moved = 0;
            foreach (Terrain terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                if (terrain.gameObject.layer == ground) continue;
                terrain.gameObject.layer = ground;
                moved++;
            }
            if (moved > 0) report.Add($"moved {moved} terrains to the Ground layer");
        }

        // ---------------------------------------------------------------- waves and boss

        private static void SetUpWaves(Transform player, Vector3? bossPosition, List<string> report)
        {
            if (Object.FindFirstObjectByType<WaveDirector>() != null) return;

            WaveData first = CreateOrLoadWave("Wave_01", "Wave 1", 3, new[]
            {
                ("AngryCarrotPrefab", 2, 1f, 0f), ("SpearBeetlePrefab", 1, 0f, 2f),
                ("AngryCarrotPrefab", 2, 1f, 2f), ("SpearBeetlePrefab", 2, 1.5f, 2f)
            });
            WaveData second = CreateOrLoadWave("Wave_02", "Wave 2", 5, new[]
            {
                ("CornSoldierPrefab", 2, 1f, 0f), ("HornetPrefab", 2, 1.5f, 1f), ("AngryCarrotPrefab", 2, 1f, 2f),
                ("CornSoldierPrefab", 2, 1f, 2f), ("SpearBeetlePrefab", 1, 0f, 1f), ("HornetPrefab", 1, 0f, 1f)
            });
            WaveData boss = CreateOrLoadWave("Wave_Boss", "Math Exam", 1, new[] { ("MathExamPrefab", 1, 0f, 0f) });

            var root = new GameObject("Waves");
            var director = root.AddComponent<WaveDirector>();
            root.AddComponent<UI.WaveWarningUI>();
            var enemies = new GameObject("Enemies").transform;
            enemies.SetParent(root.transform, false);

            var waveSpawner = CreateSpawner("WaveSpawner", root.transform, enemies);
            var points = new GameObject("SpawnPoints").transform;
            points.SetParent(waveSpawner.transform, false);
            List<Transform> around = CreateSpawnPoints(player, points);
            // no enemy may appear at the bottom of a pond (ground below the sea level)
            for (int i = around.Count - 1; i >= 0; i--)
            {
                if (around[i].position.y > -0.5f) continue;
                Object.DestroyImmediate(around[i].gameObject);
                around.RemoveAt(i);
            }
            SetArray(waveSpawner, "spawnPoints", around);

            var bossSpawner = CreateSpawner("BossSpawner", root.transform, enemies);
            var bossPoint = new GameObject("BossPoint").transform;
            bossPoint.SetParent(bossSpawner.transform, false);
            Vector3 position;
            if (bossPosition.HasValue)   // where the boss had been placed, put back on the ground
                position = TryGroundPoint(bossPosition.Value, out Vector3 ground) ? ground : bossPosition.Value;
            else if (!TryFreePoint(player.position, 180f, 25f, out position)) position = player.position + Vector3.back * 25f;
            Vector3 toPlayer = player.position - position;
            toPlayer.y = 0f;
            bossPoint.SetPositionAndRotation(position + Vector3.up * 0.1f,
                toPlayer.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity);
            SetArray(bossSpawner, "spawnPoints", new List<Transform> { bossPoint });

            var so = new SerializedObject(director);
            var steps = so.FindProperty("steps");
            steps.arraySize = 3;
            SetStep(steps.GetArrayElementAtIndex(0), waveSpawner, first, gracePeriod: 30f, endGraceWithUpgrades: false);
            SetStep(steps.GetArrayElementAtIndex(1), waveSpawner, second, gracePeriod: 60f, warningTime: 10f);
            SetStep(steps.GetArrayElementAtIndex(2), bossSpawner, boss);
            so.ApplyModifiedPropertiesWithoutUndo();

            report.Add($"added the waves ({around.Count} spawn points around the player) and the final boss");
        }

        private static WaveSpawner CreateSpawner(string name, Transform parent, Transform enemyParent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var spawner = go.AddComponent<WaveSpawner>();
            var so = new SerializedObject(spawner);
            so.FindProperty("startOnPlay").boolValue = false;   // the director starts the waves
            so.FindProperty("enemyParent").objectReferenceValue = enemyParent;
            so.ApplyModifiedPropertiesWithoutUndo();
            return spawner;
        }

        private static void SetStep(SerializedProperty step, WaveSpawner spawner, WaveData wave,
            float gracePeriod = 0f, float warningTime = 0f, bool endGraceWithUpgrades = true)
        {
            step.FindPropertyRelative("spawner").objectReferenceValue = spawner;
            step.FindPropertyRelative("wave").objectReferenceValue = wave;
            step.FindPropertyRelative("gracePeriod").floatValue = gracePeriod;
            step.FindPropertyRelative("endGraceWhenUpgradesCollected").boolValue = endGraceWithUpgrades;
            step.FindPropertyRelative("warningTime").floatValue = warningTime;
        }

        private static WaveData CreateOrLoadWave(string file, string displayName, int maxAlive,
            (string prefab, int count, float interval, float delay)[] groups)
        {
            string path = WaveFolder + "/" + file + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<WaveData>(path);
            if (existing != null) return existing;   // keep the tweaks

            if (!AssetDatabase.IsValidFolder(WaveFolder)) AssetDatabase.CreateFolder("Assets/_Project/Data", "Waves");
            var wave = ScriptableObject.CreateInstance<WaveData>();
            AssetDatabase.CreateAsset(wave, path);
            var so = new SerializedObject(wave);
            so.FindProperty("displayName").stringValue = displayName;
            so.FindProperty("maxAliveEnemies").intValue = maxAlive;
            var list = so.FindProperty("groups");
            list.arraySize = 0;
            foreach (var g in groups) AddGroup(list, g.prefab, g.count, g.interval, g.delay);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(wave);
            return wave;
        }

        // ---------------------------------------------------------------- Start button

        [MenuItem("Tools/Physics Thief/Make Start Load Open Scene", false, 42)]
        public static void SetStartFromMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(scene.path) || scene.path == MainMenuScene)
            {
                Dialog("Open the level scene first (and save it once).");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Dialog(SetStartScene(scene));
        }

        /// <summary>Adds the scene to the build and makes it level 0 of every GameManager that can start a game.</summary>
        public static string SetStartScene(Scene scene)
        {
            var build = EditorBuildSettings.scenes.ToList();
            if (build.All(s => s.path != scene.path))
            {
                build.Add(new EditorBuildSettingsScene(scene.path, true));
                EditorBuildSettings.scenes = build.ToArray();
            }

            SetFirstLevel(scene);   // used when this scene is played directly
            Scene menu = EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Additive);
            SetFirstLevel(menu);    // used by the Start button
            EditorSceneManager.CloseScene(menu, true);

            string summary = $"Start now loads '{scene.name}' (added to the Build Profiles scene list).";
            Debug.Log("[Gameplay Setup] " + summary);
            return summary;

            void SetFirstLevel(Scene target)
            {
                GameManager manager = target.GetRootGameObjects()
                    .Select(g => g.GetComponentInChildren<GameManager>(true)).FirstOrDefault(m => m != null);
                if (manager == null) return;
                var so = new SerializedObject(manager);
                var levels = so.FindProperty("levelScenes");
                if (levels.arraySize == 0) levels.arraySize = 1;
                levels.GetArrayElementAtIndex(0).stringValue = scene.name;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(target);
                EditorSceneManager.SaveScene(target);
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>A free spot on the ground at about 'distance' meters from the center, starting from 'angle' degrees.</summary>
        private static bool TryFreePoint(Vector3 center, float angle, float distance, out Vector3 point)
        {
            for (int step = 0; step < 12; step++)
            {
                Vector3 flat = center + Quaternion.Euler(0f, angle + step * 10f, 0f) * Vector3.forward * distance;
                if (TryGroundPoint(flat, out point) && IsClear(point)) return true;
            }
            point = default;
            return false;
        }

        /// <summary>A large scene must go through Git LFS, otherwise GitHub rejects the push.</summary>
        private static void TrackWithLfsIfLarge(string scenePath, List<string> report)
        {
            var file = new FileInfo(scenePath);
            if (!file.Exists || file.Length < LargeFileBytes) return;

            string attributes = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.gitattributes"));
            if (!File.Exists(attributes)) return;
            string pattern = file.Name.Replace(" ", "[[:space:]]");
            string text = File.ReadAllText(attributes);
            if (text.Split('\n').Any(l => l.StartsWith(pattern + " ") || l.StartsWith("*.unity "))) return;

            if (text.Length > 0 && !text.EndsWith("\n")) text += "\n";
            File.WriteAllText(attributes, text + pattern + " filter=lfs diff=lfs merge=lfs -text\n");
            report.Add($"added {file.Name} to Git LFS (commit .gitattributes together with the scene)");
        }

        private static void SetReference(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetArray(Object target, string field, List<Transform> values)
        {
            var so = new SerializedObject(target);
            var array = so.FindProperty(field);
            array.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- spawn points around the player

        private static void AddGroup(SerializedProperty groups, string prefabName, int count, float interval, float delay)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefabName + ".prefab");
            var enemy = prefab != null ? prefab.GetComponent<EnemyBase>() : null;
            if (enemy == null)
            {
                Debug.LogWarning($"[Gameplay Setup] {PrefabFolder}{prefabName}.prefab missing or without an EnemyBase: group skipped");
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

        private static void Dialog(string message) => EditorUtility.DisplayDialog("Physics Thief", message, "OK");
    }
}
