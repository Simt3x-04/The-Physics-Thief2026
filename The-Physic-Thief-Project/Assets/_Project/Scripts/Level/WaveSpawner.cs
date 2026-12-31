using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Enemies;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Spawns ONE wave of enemies and tracks it: the wave is complete when every spawned enemy is dead.
    /// Its enemies look around for a moment (WaveData.NoticeDelay), then hunt the player wherever he is (EnemyBase.Hunt,
    /// EnemyPathfinder): nobody is left behind, and the wave always comes to an end.
    /// A wave can spawn one enemy after the other at the spawn points, or out of the ground all around the player
    /// (WaveData.SpawnTogether). In both cases no more than MaxAlive are on the field at the same time.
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

        // A wave that comes out of the ground. The first ones right in front of the player, to be seen; the others farther and
        // farther, still on the side he is looking at, each one as far as possible from the others.
        private const int FirstOnes = 3;
        private const float FirstAngle = 38f;           // degrees on each side of where he looks (he sees about 50)
        private const float FirstNearest = 12f, FirstFarthest = 18f;    // meters
        private const float FrontAngle = 52f;
        private const float SideShare = 0.15f;          // of the wave: these come last, from his sides
        private const float SideAngle = 115f;
        private const float ClosestToPlayer = 10f;
        private const float NextNearest = 20f;          // the fourth; the last one is at FarthestRatio times WaveData.SpawnDistance
        private const float FarthestRatio = 1.15f;
        private const float LongestGap = 3f;            // seconds between two enemies
        private const float LookAway = 100f;            // degrees on each side of "away from the player" for one that has not noticed him
        private const float GroundWarning = 1.3f;       // seconds the ground trembles before each one
        private const float PathfinderWait = 5f;
        private const float HelperNearest = 4f, HelperFarthest = 18f;   // meters from the one who called them
        private const float HelperGap = 0.4f;

        // Choosing a place: many are tried at random, and the best one wins
        private const int PlacesTried = 140;
        private const float WideEnough = 30f;           // meters from the others: farther than this is not better
        private const float SeenBonus = 4f;             // meters a place that the player can see is worth...
        private const float FirstSeenBonus = 25f;       // ...and for the first ones
        private const float BehindPenalty = 14f;        // meters a place behind him has to make up for
        private const float BehindAngle = 95f;
        private const float RangeWeight = 0.12f;        // being nearer or farther than SpawnDistance counts only a little

        // How often the alive enemies are checked for having left the playable space.
        private const float RescueInterval = 1f;
        private const float BuriedDepth = 0.7f;     // pivot this far under the terrain: no way back on its own
        private const float BottomOfWorld = -50f;

        private float rescueTimer;

        private readonly List<EnemyBase> alive = new List<EnemyBase>();
        private readonly List<KeyValuePair<EnemyBase, EnemyBase>> helpers = new List<KeyValuePair<EnemyBase, EnemyBase>>();   // who called, who came
        private readonly List<Vector3> usedPlaces = new List<Vector3>();     // where the enemies of this wave have come out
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
            EnemyPathfinder.Prepare(spawnPoints);
            if (startOnPlay && wave != null) StartWave(wave);
        }

        private void Update()
        {
            // Safety net: enemies destroyed without dying (fell out of the map, despawned) still count as gone
            if (!IsRunning) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // Debug: K kills the enemies on the field, boss included (more may still be waiting to spawn)
            if (Keyboard.current != null && Keyboard.current.kKey.wasPressedThisFrame && Time.timeScale > 0f)
            {
                DebugKillAllAlive();
                return;
            }
#endif
            if (alive.RemoveAll(e => e == null) > 0) CheckCompleted();

            rescueTimer += Time.deltaTime;
            if (rescueTimer < RescueInterval) return;
            rescueTimer = 0f;
            RescueLostEnemies();
        }

        /// <summary>
        /// An enemy that ended up under the ground or fell out of the map could never be found, and the wave would never
        /// end: it is brought back to a spawn point.
        /// </summary>
        private void RescueLostEnemies()
        {
            foreach (EnemyBase e in alive)
            {
                if (e == null || e.IsDead || e.IsEmerging) continue;
                Vector3 position = e.transform.position;
                bool buried = TrySurface(position, out float surface) && position.y < surface - BuriedDepth;
                if (!buried && position.y > BottomOfWorld) continue;

                Transform point = PickSpawnPoint();
                Vector3 target = OnSurface(point.position);
                e.Relocate(target);
                PlaceOnGround(e, target.y);
                e.Relocate(e.transform.position);
                Debug.LogWarning($"[WaveSpawner] {e.name} was lost at {position}: moved back to {point.name}.", e);
            }
        }

        private static bool TrySurface(Vector3 position, out float height)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                Vector3 local = position - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (local.x < 0f || local.z < 0f || local.x > size.x || local.z > size.z) continue;
                height = terrain.transform.position.y + terrain.SampleHeight(position);
                return true;
            }
            height = 0f;
            return false;
        }

        /// <summary>The spawn position, lifted onto the terrain if the point was placed below it.</summary>
        private static Vector3 OnSurface(Vector3 point)
        {
            if (TrySurface(point, out float surface)) point.y = Mathf.Max(point.y, surface);
            return point;
        }

        /// <summary>False if scenery (a wall, a train) stands where the body of the enemy would appear.</summary>
        private static bool IsClear(Transform point)
        {
            Vector3 feet = OnSurface(point.position);
            foreach (Collider c in Physics.OverlapCapsule(feet + Vector3.up * 0.8f, feet + Vector3.up * 1.4f, 0.45f, ~0,
                                                          QueryTriggerInteraction.Ignore))
            {
                if (c is TerrainCollider || c.attachedRigidbody != null || c.GetComponentInParent<HealthComponent>() != null) continue;
                return false;
            }
            return true;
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
                e.CalledForHelp -= OnCalledForHelp;
                if (destroyEnemies) Destroy(e.gameObject);
            }
            alive.Clear();
            helpers.Clear();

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
        /// Press K in play mode (editor and development builds only). Also available in the Inspector: right-click the WaveSpawner component > Kill All Alive Enemies.
        /// </summary>
        /// <summary>True if the debug key has killed something since this was last set to false: the time of the run is no record.</summary>
        public static bool DebugKillUsed { get; set; }

        [ContextMenu("Kill All Alive Enemies")]
        public void DebugKillAllAlive()
        {
            if (!Application.isPlaying) return;
            DebugKillUsed = true;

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
            if (waveData.SpawnTogether)
            {
                // The pathfinder knows where there is room. It is ready long before the first wave.
                float limit = Time.time + PathfinderWait;
                while (EnemyPathfinder.Current != null && !EnemyPathfinder.Current.IsReady && Time.time < limit) yield return null;
                // Step by step in this coroutine, so that StopWave (retry) really stops it
                IEnumerator arrivals = SpawnAroundPlayer(waveData);
                while (arrivals.MoveNext()) yield return arrivals.Current;
                IsSpawning = false;
                spawnRoutine = null;
                CheckCompleted();
                yield break;
            }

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
            // On the surface before it wakes up: a flying enemy measures its height from where it appears.
            Spawn(prefab, OnSurface(point.position), point.rotation);
            Log($"Spawned {prefab.name} at {point.name} ({alive.Count} alive, {RemainingToSpawn - 1} left to spawn)");
        }

        private EnemyBase Spawn(EnemyBase prefab, Vector3 position, Quaternion rotation)
        {
            EnemyBase enemy = Instantiate(prefab, position, rotation, enemyParent);
            PlaceOnGround(enemy, position.y);
            float noticeDelay = CurrentWave != null ? CurrentWave.NoticeDelay : 0f;
            if (noticeDelay > 0f) enemy.HuntLater(noticeDelay * UnityEngine.Random.Range(0.7f, 1.3f));
            else enemy.Hunt();

            enemy.Died += OnEnemyDied;
            enemy.CalledForHelp += OnCalledForHelp;
            alive.Add(enemy);
            EnemySpawned?.Invoke(enemy);
            return enemy;
        }

        // ---------- out of the ground ----------

        /// <summary>
        /// One enemy after the other, each one placed around where the player is at that moment: those in front of him and
        /// the others in turn. When MaxAlive are on the field, the next one waits for one of them to die.
        /// </summary>
        private IEnumerator SpawnAroundPlayer(WaveData waveData)
        {
            var prefabs = new List<EnemyBase>();
            foreach (WaveData.SpawnGroup group in waveData.Groups)
                if (group != null && group.enemyPrefab != null)
                    for (int i = 0; i < group.count; i++) prefabs.Add(group.enemyPrefab);
            Shuffle(prefabs);
            usedPlaces.Clear();

            float gap = Mathf.Min(LongestGap, waveData.SpawnWindow / Mathf.Max(1, prefabs.Count - 1));
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (i > 0) yield return new WaitForSeconds(gap * UnityEngine.Random.Range(0.7f, 1.3f));
                while (MaxAlive > 0 && alive.Count >= MaxAlive) yield return null;

                FindPlayer();
                RemainingToSpawn--;
                if (player != null && TryFindPlace(player.position, FlatForward(player), ZoneOf(i, prefabs.Count, waveData.SpawnDistance), out Vector3 place))
                    SpawnFromGround(prefabs[i], place);
                else Spawn(prefabs[i]);
            }
        }

        /// <summary>Where to look for a place: angles from where the player looks (0 = ahead), on both sides, and meters.</summary>
        private struct Zone
        {
            public float fromAngle, toAngle;
            public float nearest, farthest, wanted;
            public float goodGap;           // meters from the others: with less, the zone is widened
            public float seenBonus;
            public bool avoidBehind;
        }

        /// <summary>The place in the wave decides: the first ones near and in full view, then farther and farther.</summary>
        private static Zone ZoneOf(int index, int count, float spawnDistance)
        {
            if (index < FirstOnes)
                return new Zone
                {
                    toAngle = FirstAngle, nearest = FirstNearest, farthest = FirstFarthest, wanted = (FirstNearest + FirstFarthest) * 0.5f,
                    goodGap = 4.5f, seenBonus = FirstSeenBonus, avoidBehind = true
                };

            float later = count - FirstOnes > 1 ? (index - FirstOnes) / (count - FirstOnes - 1f) : 0f;
            float wanted = Mathf.Lerp(NextNearest, Mathf.Max(NextNearest, spawnDistance * FarthestRatio), later);
            bool fromSide = index >= count - Mathf.RoundToInt(count * SideShare);
            return new Zone
            {
                fromAngle = fromSide ? FrontAngle : 0f, toAngle = fromSide ? SideAngle : FrontAngle,
                nearest = wanted * 0.75f, farthest = wanted * 1.3f, wanted = wanted,
                goodGap = 9f, seenBonus = SeenBonus, avoidBehind = true
            };
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int other = UnityEngine.Random.Range(0, i + 1);
                (list[i], list[other]) = (list[other], list[i]);
            }
        }

        private static Vector3 FlatForward(Transform who)
        {
            Vector3 forward = who.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.01f ? forward.normalized : Vector3.forward;
        }

        private void SpawnFromGround(EnemyBase prefab, Vector3 place)
        {
            usedPlaces.Add(place);
            Vector3 look = player != null ? player.position - place : Vector3.forward;
            look.y = 0f;
            Quaternion rotation = Quaternion.LookRotation(look);
            // Not looking at him yet: there is time to see it first
            if (CurrentWave != null && CurrentWave.NoticeDelay > 0f)
                rotation *= Quaternion.Euler(0f, 180f + UnityEngine.Random.Range(-LookAway, LookAway), 0f);
            EnemyBase enemy = Spawn(prefab, place, rotation);
            GroundEmergence.Begin(enemy, GroundWarning);
            AudioManager.PlayAt(SfxKeys.Emerge, place);
        }

        /// <summary>
        /// The best place of the zone among many tried: far from where the other enemies have come out. If there is no good
        /// one the zone gets wider: first nearer and farther, then the sides, and all around only in the end.
        /// False if there is no room at all (or the ground is not known yet).
        /// </summary>
        private bool TryFindPlace(Vector3 center, Vector3 forward, Zone zone, out Vector3 place)
        {
            place = center;
            EnemyPathfinder paths = EnemyPathfinder.Current;
            if (paths == null || !paths.IsReady) return false;

            float score = float.MinValue, gap = 0f;
            for (int widened = 0; widened < 4; widened++)
            {
                if (widened == 1) { zone.nearest = Mathf.Max(FirstNearest * 0.5f, zone.nearest * 0.6f); zone.farthest *= 1.25f; }
                if (widened == 2) { zone.fromAngle = 0f; zone.toAngle = Mathf.Max(zone.toAngle, BehindAngle); }
                if (widened == 3) zone.toAngle = 180f;
                TryPlaces(paths, center, forward, zone, ref place, ref score, ref gap);
                if (gap >= zone.goodGap) return true;
            }
            return score > float.MinValue;
        }

        private void TryPlaces(EnemyPathfinder paths, Vector3 center, Vector3 forward, Zone zone, ref Vector3 best, ref float bestScore, ref float bestGap)
        {
            for (int i = 0; i < PlacesTried; i++)
            {
                float angle = UnityEngine.Random.Range(zone.fromAngle, zone.toAngle);
                float side = UnityEngine.Random.value < 0.5f ? 1f : -1f;
                float distance = UnityEngine.Random.Range(zone.nearest, zone.farthest);
                Vector3 place = center + Quaternion.Euler(0f, angle * side, 0f) * forward * distance;
                if (!paths.IsGoodPlace(place, out float ground)) continue;
                place.y = ground;
                if (player != null && FlatDistance(place, player.position) < ClosestToPlayer) continue;

                float gap = GapAround(place);
                float score = Mathf.Min(gap, WideEnough) - Mathf.Abs(distance - zone.wanted) * RangeWeight;
                if (zone.avoidBehind && angle > BehindAngle) score -= BehindPenalty;
                if (score + zone.seenBonus <= bestScore) continue;
                if (paths.IsLineFree(center, place)) score += zone.seenBonus;
                if (score <= bestScore) continue;
                best = place;
                bestScore = score;
                bestGap = gap;
            }
        }

        /// <summary>Meters to the nearest place where an enemy has come out, or to an enemy that is almost there now.</summary>
        private float GapAround(Vector3 place)
        {
            float gap = float.MaxValue;
            foreach (Vector3 used in usedPlaces) gap = Mathf.Min(gap, FlatDistance(place, used));
            foreach (EnemyBase e in alive)
            {
                float distance = e != null ? FlatDistance(place, e.transform.position) : float.MaxValue;
                if (distance < 5f) gap = Mathf.Min(gap, distance);     // the others are running to the player: they will be gone
            }
            return gap;
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>The boss wants company: the horn sounds and they come out of the ground around it, and leave when it dies.</summary>
        private void OnCalledForHelp(EnemyBase caller, IReadOnlyList<EnemyBase> prefabs)
        {
            if (!IsRunning || prefabs.Count == 0) return;
            AudioManager.Play(SfxKeys.WaveWarning);     // the horn, like for a wave
            StartCoroutine(SpawnHelpers(caller, prefabs));
        }

        private IEnumerator SpawnHelpers(EnemyBase caller, IReadOnlyList<EnemyBase> prefabs)
        {
            usedPlaces.Clear();
            for (int i = 0; i < prefabs.Count; i++)
            {
                if (i > 0) yield return new WaitForSeconds(HelperGap);
                if (!IsRunning || caller == null || caller.IsDead) yield break;    // killed, or the wave has been stopped

                FindPlayer();
                Vector3 center = caller.transform.position;
                var around = new Zone { toAngle = 180f, nearest = HelperNearest, farthest = HelperFarthest, wanted = HelperFarthest * 0.5f, seenBonus = SeenBonus };
                if (TryFindPlace(center, Vector3.forward, around, out Vector3 place))
                    SpawnFromGround(prefabs[i], place);
                else Spawn(prefabs[i]);
                helpers.Add(new KeyValuePair<EnemyBase, EnemyBase>(caller, alive[alive.Count - 1]));
            }
        }

        private void DismissHelpersOf(EnemyBase caller)
        {
            foreach (KeyValuePair<EnemyBase, EnemyBase> pair in helpers.ToArray())
            {
                if (pair.Key != caller || pair.Value == null || pair.Value.IsDead) continue;
                HealthComponent health = pair.Value.GetComponent<HealthComponent>();
                if (health != null) health.Die();
            }
            helpers.RemoveAll(pair => pair.Key == caller);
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

        private void FindPlayer()
        {
            if (player != null) return;
            GameObject found = GameObject.FindGameObjectWithTag(playerTag);
            if (found != null) player = found.transform;
        }

        private Transform PickSpawnPoint()
        {
            FindPlayer();
            // From best to worst. A point inside the scenery is the last resort; then staying away from the player
            // matters more than avoiding a stack.
            if (!CollectCandidates(p => IsClear(p) && FarFromPlayer(p) && IsFree(p)) &&
                !CollectCandidates(p => IsClear(p) && FarFromPlayer(p)) &&
                !CollectCandidates(p => IsClear(p) && IsFree(p)) &&
                !CollectCandidates(IsClear))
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
            enemy.CalledForHelp -= OnCalledForHelp;
            alive.Remove(enemy);
            Log($"{enemy.name} killed ({alive.Count} alive)");
            EnemyKilled?.Invoke(enemy);
            DismissHelpersOf(enemy);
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
