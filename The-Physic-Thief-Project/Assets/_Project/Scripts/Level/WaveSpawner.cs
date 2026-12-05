using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Core;
using PhysicsThief.Enemies;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Spawns ONE wave of enemies and tracks it: the wave is complete when every spawned enemy is dead.
    /// It does not know about sets, grace periods or the boss: a wave director will call StartWave()
    /// and listen to WaveCompleted to chain the waves.
    ///
    /// SETUP:
    ///   1. Add a WaveSpawner to an empty GameObject in the level.
    ///   2. Create empty GameObjects as spawn points and drag them into Spawn Points.
    ///   3. Create a WaveData asset (Create > Physics Thief > WaveData), add groups and assign it to Wave.
    ///   4. Tick Start On Play to test the wave without a director.
    /// </summary>
    public class WaveSpawner : MonoBehaviour
    {
        [Header("Wave")]
        [SerializeField] private WaveData wave;
        [Tooltip("Starts 'Wave' automatically in Start. Handy for testing a single wave.")]
        [SerializeField] private bool startOnPlay;

        [Header("Spawn Points")]
        [SerializeField] private Transform[] spawnPoints;
        [Tooltip("Spawn points closer than this to the player are skipped (if at least one farther point exists).")]
        [SerializeField] private float minDistanceFromPlayer = 8f;
        [SerializeField] private string playerTag = "Player";
        [Tooltip("A spawn point is busy if an alive enemy of the wave is closer than this.")]
        [SerializeField] private float occupiedRadius = 1.5f;
        [Tooltip("Seconds before the same spawn point can be used again (the last enemy may not have moved away yet).")]
        [SerializeField] private float pointReuseCooldown = 1f;
        [Tooltip("Optional parent for the spawned enemies, to keep the Hierarchy tidy.")]
        [SerializeField] private Transform enemyParent;

        [Header("Debug")]
        [Tooltip("Logs wave start/end, spawns and kills in the Console.")]
        [SerializeField] private bool logEvents;
        [Tooltip("DEBUG (editor and development builds only): press this key to kill every alive enemy of the wave.")]
        [SerializeField] private bool debugKillKeyEnabled = true;
        [SerializeField] private Key debugKillKey = Key.N;

        private readonly List<EnemyBase> alive = new List<EnemyBase>();
        private readonly List<Transform> candidates = new List<Transform>();
        private readonly Dictionary<Transform, float> lastUsedTime = new Dictionary<Transform, float>();
        private Coroutine spawnRoutine;
        private Transform player;

        public WaveData CurrentWave { get; private set; }
        /// <summary>True from StartWave until every enemy of the wave is dead.</summary>
        public bool IsRunning { get; private set; }
        /// <summary>True while enemies are still being spawned.</summary>
        public bool IsSpawning { get; private set; }
        public int AliveCount => alive.Count;
        public int RemainingToSpawn { get; private set; }
        /// <summary>Max enemies alive at once for the current wave (0 = no cap).</summary>
        public int MaxAlive { get; private set; }
        /// <summary>True while the spawner is waiting for an enemy to die because the cap is reached.</summary>
        public bool IsWaitingForSlot => IsSpawning && MaxAlive > 0 && alive.Count >= MaxAlive;
        public IReadOnlyList<EnemyBase> AliveEnemies => alive;

        public event Action<WaveData> WaveStarted;
        public event Action<EnemyBase> EnemySpawned;
        public event Action<EnemyBase> EnemyKilled;
        public event Action<WaveData> WaveCompleted;

        private void Start()
        {
            if (startOnPlay && wave != null) StartWave(wave);
        }

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Keyboard kb = Keyboard.current;
            if (debugKillKeyEnabled && kb != null && kb[debugKillKey].wasPressedThisFrame) DebugKillAllAlive();
#endif

            // Safety net: enemies destroyed without dying (fell out of the map, despawned) still count as gone
            if (!IsRunning) return;
            if (alive.RemoveAll(e => e == null) > 0) CheckCompleted();
        }

        /// <summary>
        /// Starts a wave. Returns false if a wave is already running or the setup is invalid.
        /// maxAliveOverride >= 0 replaces the wave's Max Alive Enemies (0 = no cap); -1 uses the wave's value.
        /// </summary>
        public bool StartWave(WaveData waveData, int maxAliveOverride = -1)
        {
            if (IsRunning)
            {
                Debug.LogWarning($"[WaveSpawner] '{CurrentWave.DisplayName}' is still running, cannot start another wave.");
                return false;
            }
            if (waveData == null || waveData.TotalEnemies == 0)
            {
                Debug.LogError("[WaveSpawner] The wave is missing or has no enemies.");
                return false;
            }
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                Debug.LogError("[WaveSpawner] No spawn points assigned.");
                return false;
            }

            CurrentWave = waveData;
            RemainingToSpawn = waveData.TotalEnemies;
            MaxAlive = maxAliveOverride >= 0 ? maxAliveOverride : waveData.MaxAliveEnemies;
            IsRunning = true;
            IsSpawning = true;
            Log($"'{waveData.DisplayName}' started: {waveData.TotalEnemies} enemies, max {MaxAlive} alive");
            WaveStarted?.Invoke(waveData);

            spawnRoutine = StartCoroutine(SpawnWave(waveData));
            return true;
        }

        /// <summary>Stops the current wave (e.g. on retry). With destroyEnemies the alive enemies are removed too.</summary>
        public void StopWave(bool destroyEnemies)
        {
            if (spawnRoutine != null) StopCoroutine(spawnRoutine);
            spawnRoutine = null;

            foreach (EnemyBase e in alive)
            {
                if (e == null) continue;
                e.Died -= OnEnemyDied;
                if (destroyEnemies) Destroy(e.gameObject);
            }
            alive.Clear();

            IsRunning = false;
            IsSpawning = false;
            RemainingToSpawn = 0;
            MaxAlive = 0;
            CurrentWave = null;
        }

        /// <summary>
        /// DEBUG: kills every alive enemy of the wave through its HealthComponent (ignores armor/damage reduction),
        /// so the normal death flow runs: Died -> EnemyKilled -> WaveCompleted. The bodies are then removed,
        /// because Die() does not stop the AI yet. Enemies still waiting to spawn will spawn normally.
        /// Also available in the Inspector: right-click the WaveSpawner component > Kill All Alive Enemies.
        /// </summary>
        [ContextMenu("Kill All Alive Enemies")]
        public void DebugKillAllAlive()
        {
            if (!Application.isPlaying) return;

            var targets = new List<EnemyBase>(alive); // Died removes from 'alive' while we loop
            int killed = 0;
            foreach (EnemyBase e in targets)
            {
                if (e == null || e.IsDead) continue;

                var health = e.GetComponent<HealthComponent>();
                if (health != null) health.Die();
                else e.TakeDamage(float.MaxValue);

                Destroy(e.gameObject);
                killed++;
            }
            Debug.Log($"[WaveSpawner] DEBUG: killed {killed} enemies ({RemainingToSpawn} still to spawn)", this);
        }

        private IEnumerator SpawnWave(WaveData waveData)
        {
            foreach (WaveData.SpawnGroup group in waveData.Groups)
            {
                if (group == null || group.enemyPrefab == null) continue;

                if (group.delayBeforeGroup > 0f) yield return new WaitForSeconds(group.delayBeforeGroup);

                for (int i = 0; i < group.count; i++)
                {
                    // Cap reached: wait until an enemy dies (or is destroyed) to free a slot
                    while (MaxAlive > 0 && alive.Count >= MaxAlive)
                    {
                        alive.RemoveAll(e => e == null);
                        if (alive.Count < MaxAlive) break;
                        yield return null;
                    }

                    Spawn(group.enemyPrefab);
                    RemainingToSpawn--;

                    bool lastOfGroup = i == group.count - 1;
                    if (!lastOfGroup && group.spawnInterval > 0f) yield return new WaitForSeconds(group.spawnInterval);
                }
            }

            IsSpawning = false;
            spawnRoutine = null;
            CheckCompleted(); // every enemy may already be dead
        }

        private void Spawn(EnemyBase prefab)
        {
            Transform point = PickSpawnPoint();
            EnemyBase enemy = Instantiate(prefab, point.position, point.rotation, enemyParent);
            PlaceOnGround(enemy, point.position.y);

            enemy.Died += OnEnemyDied;
            alive.Add(enemy);
            Log($"Spawned {enemy.name} at {point.name} ({alive.Count} alive, {RemainingToSpawn - 1} left to spawn)");
            EnemySpawned?.Invoke(enemy);
        }

        /// <summary>
        /// Enemy pivots are in the middle of the body: spawned on the ground point they would be half underground
        /// and the physics would shove them out. Lift the enemy so the bottom of its colliders sits on groundY.
        /// </summary>
        private static void PlaceOnGround(EnemyBase enemy, float groundY)
        {
            Physics.SyncTransforms();

            bool any = false;
            float bottom = float.MaxValue;
            foreach (Collider c in enemy.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                bottom = Mathf.Min(bottom, c.bounds.min.y);
                any = true;
            }
            if (!any) return;

            enemy.transform.position += Vector3.up * (groundY - bottom);
            Physics.SyncTransforms();
        }

        private Transform PickSpawnPoint()
        {
            if (player == null)
            {
                GameObject found = GameObject.FindGameObjectWithTag(playerTag);
                if (found != null) player = found.transform;
            }

            // From best to worst. Staying away from the player matters more than avoiding a stack.
            if (!CollectCandidates(p => FarFromPlayer(p) && IsFree(p)) &&
                !CollectCandidates(FarFromPlayer) &&
                !CollectCandidates(IsFree))
                CollectCandidates(p => true);

            Transform chosen = candidates[UnityEngine.Random.Range(0, candidates.Count)];
            lastUsedTime[chosen] = Time.time;
            return chosen;
        }

        /// <summary>Fills 'candidates' with the spawn points that pass the filter. Returns true if at least one did.</summary>
        private bool CollectCandidates(Predicate<Transform> filter)
        {
            candidates.Clear();
            foreach (Transform p in spawnPoints)
                if (p != null && filter(p)) candidates.Add(p);
            return candidates.Count > 0;
        }

        private bool FarFromPlayer(Transform point) =>
            player == null || Vector3.Distance(point.position, player.position) >= minDistanceFromPlayer;

        /// <summary>Free = not used in the last pointReuseCooldown seconds and no alive enemy standing on it.</summary>
        private bool IsFree(Transform point)
        {
            if (lastUsedTime.TryGetValue(point, out float t) && Time.time - t < pointReuseCooldown) return false;

            float sqrRadius = occupiedRadius * occupiedRadius;
            foreach (EnemyBase e in alive)
            {
                if (e == null || e.IsDead) continue;
                if ((e.transform.position - point.position).sqrMagnitude < sqrRadius) return false;
            }
            return true;
        }

        private void OnEnemyDied(EnemyBase enemy)
        {
            enemy.Died -= OnEnemyDied;
            alive.Remove(enemy);
            Log($"{enemy.name} killed ({alive.Count} alive)");
            EnemyKilled?.Invoke(enemy);
            CheckCompleted();
        }

        private void CheckCompleted()
        {
            if (!IsRunning || IsSpawning || alive.Count > 0) return;

            WaveData finished = CurrentWave;
            IsRunning = false;
            CurrentWave = null;
            Log($"'{finished.DisplayName}' completed");
            WaveCompleted?.Invoke(finished);
        }

        private void Log(string message)
        {
            if (logEvents) Debug.Log($"[WaveSpawner] {message}", this);
        }

        private void OnDrawGizmos()
        {
            if (spawnPoints == null) return;
            Gizmos.color = Color.magenta;
            foreach (Transform p in spawnPoints)
            {
                if (p == null) continue;
                Gizmos.DrawWireSphere(p.position, occupiedRadius);
                Gizmos.DrawRay(p.position, p.forward);
            }
        }
    }
}
