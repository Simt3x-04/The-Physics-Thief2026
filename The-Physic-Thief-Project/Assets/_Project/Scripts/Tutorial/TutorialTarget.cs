using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Level;
using PhysicsThief.Player;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// The training target of the fight stage: an enemy (LevelManager.TutorialTargetPrefab, the AngryCarrot) spawned a few
    /// metres in front of the player, on the ground and facing him, at the first place free of scenery. Its AI is off
    /// (EnemyBase.MakeTrainingDummy): it never moves nor attacks, but takes damage and dies like any enemy.
    /// </summary>
    internal class TutorialTarget
    {
        private const float Distance = 7f;
        private const float BottomOfWorld = -50f;
        private static readonly float[] Angles = { 0f, 35f, -35f, 70f, -70f, 180f };
        private static readonly float[] Distances = { Distance, Distance * 0.7f, Distance * 1.4f };

        private readonly Object context;   // for the warning in the Console
        private EnemyBase enemy;
        private HealthComponent health;
        private bool warned;

        public TutorialTarget(Object context)
        {
            this.context = context;
        }

        public bool IsDefeated { get; private set; }

        /// <summary>True once the target has lost some health (or is already defeated).</summary>
        public bool WasHit => IsDefeated || (health != null && health.CurrentHP < health.MaxHP);

        /// <summary>Share of the health taken away, 0-1 (1 once defeated).</summary>
        public float DamageTaken
        {
            get
            {
                if (IsDefeated) return 1f;
                if (health == null || health.MaxHP <= 0f) return 0f;
                return 1f - health.CurrentHP / health.MaxHP;
            }
        }

        /// <summary>
        /// Spawns the target if there is none. Safe to call every frame: a target knocked off the map is replaced,
        /// a defeated one is not.
        /// </summary>
        public void Maintain()
        {
            if (enemy != null && !enemy.IsDead && enemy.transform.position.y < BottomOfWorld)
            {
                enemy.Died -= HandleDied;
                Object.Destroy(enemy.gameObject);
                enemy = null;
            }
            if (enemy != null || IsDefeated) return;

            LevelManager level = Object.FindFirstObjectByType<LevelManager>();
            EnemyBase prefab = level != null ? level.TutorialTargetPrefab : null;
            PlayerController controller = Object.FindFirstObjectByType<PlayerController>();
            Transform player = controller != null ? controller.transform : null;
            if (prefab == null || player == null)
            {
                if (!warned)
                    Debug.LogWarning("[InteractiveTutorial] No tutorial target prefab on the LevelManager, or no player: " +
                                     "the fight stage cannot be completed.", context);
                warned = true;
                return;
            }

            Vector3 spot = FindSpot(player);
            Vector3 toPlayer = Vector3.ProjectOnPlane(player.position - spot, Vector3.up);
            Quaternion facing = toPlayer.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toPlayer) : Quaternion.identity;

            enemy = Object.Instantiate(prefab, spot, facing);
            enemy.name = "TutorialTarget";
            enemy.MakeTrainingDummy();
            PlaceOnGround(enemy, spot.y);
            enemy.Relocate(enemy.transform.position);

            health = enemy.GetComponent<HealthComponent>();
            enemy.Died += HandleDied;
        }

        /// <summary>Takes the target away without defeating it (tutorial skipped).</summary>
        public void Remove()
        {
            if (enemy == null || enemy.IsDead) return;
            enemy.Died -= HandleDied;
            Object.Destroy(enemy.gameObject);
            enemy = null;
        }

        private void HandleDied(EnemyBase dead)
        {
            dead.Died -= HandleDied;
            IsDefeated = true;
        }

        /// <summary>In front of the player first, then to the sides, closer and farther: the first flat and free spot.</summary>
        private static Vector3 FindSpot(Transform player)
        {
            Vector3 forward = Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;

            foreach (float distance in Distances)
            {
                foreach (float angle in Angles)
                {
                    Vector3 candidate = player.position + Quaternion.Euler(0f, angle, 0f) * forward * distance;
                    if (TryGround(candidate, player, out Vector3 spot) && IsClear(spot)) return spot;
                }
            }

            Vector3 ahead = player.position + forward * Distance;
            return TryGround(ahead, player, out Vector3 ground) ? ground : ahead;
        }

        /// <summary>
        /// The ground under a point: the highest surface hit from above, the player excluded. False if there is none,
        /// or if it is not roughly flat (a roof slope, the edge of a wall).
        /// </summary>
        private static bool TryGround(Vector3 point, Transform player, out Vector3 ground)
        {
            RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 30f, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore);
            bool any = false;
            RaycastHit best = default;
            foreach (RaycastHit hit in hits)
            {
                if (hit.transform.IsChildOf(player)) continue;
                if (!any || hit.distance < best.distance) { best = hit; any = true; }
            }
            ground = any ? best.point : point;
            return any && best.normal.y > 0.7f;
        }

        /// <summary>False if scenery (a wall, a tree trunk) stands where the body of the target would appear.</summary>
        private static bool IsClear(Vector3 feet)
        {
            foreach (Collider c in Physics.OverlapCapsule(feet + Vector3.up * 0.6f, feet + Vector3.up * 1.4f, 0.5f, ~0,
                                                          QueryTriggerInteraction.Ignore))
            {
                if (c is TerrainCollider) continue;
                return false;
            }
            return true;
        }

        /// <summary>Enemy pivots are in the middle of the body: lift it so the bottom of its colliders sits on groundY.</summary>
        private static void PlaceOnGround(EnemyBase target, float groundY)
        {
            Physics.SyncTransforms();
            float bottom = float.MaxValue;
            foreach (Collider c in target.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                bottom = Mathf.Min(bottom, c.bounds.min.y);
            }
            if (bottom == float.MaxValue) return;
            target.transform.position += Vector3.up * (groundY - bottom);
            Physics.SyncTransforms();
        }
    }
}
