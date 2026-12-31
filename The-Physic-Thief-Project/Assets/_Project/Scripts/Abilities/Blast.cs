using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Enemies;

namespace PhysicsThief.Abilities
{
    /// <summary>What the combos that blow up have in common: who is reached, and when a launched one has hit something.</summary>
    public static class Blast
    {
        /// <summary>An enemy reached by a blast: the damage comes when what flies at him arrives.</summary>
        public class Target
        {
            public EnemyBase enemy;
            public Vector3 point;
            public float arrival;       // seconds after the blast
            public bool hit;
        }

        public const float Delay = 0.04f;       // seconds before it starts to spread
        private static readonly Collider[] found = new Collider[256];
        private static readonly RaycastHit[] walls = new RaycastHit[16];

        /// <summary>All the enemies within 'reach', without 'host'. There can be walls in between.</summary>
        public static void FindAround(Vector3 center, float reach, EnemyBase host, List<EnemyBase> enemies)
        {
            enemies.Clear();
            int count = Physics.OverlapSphereNonAlloc(center, reach, found, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyBase enemy = found[i].GetComponentInParent<EnemyBase>();
                if (enemy != null && enemy != host && !enemy.IsDead && !enemy.IsEmerging && !enemies.Contains(enemy)) enemies.Add(enemy);
            }
        }

        /// <summary>The enemies within 'reach' with no wall in between, without 'host'. 'speed' (m/s) is how fast it gets to them.</summary>
        public static void FindTargets(Vector3 center, float reach, float speed, EnemyBase host, List<Target> targets)
        {
            targets.Clear();
            int count = Physics.OverlapSphereNonAlloc(center, reach, found, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                EnemyBase enemy = found[i].GetComponentInParent<EnemyBase>();
                if (enemy == null || enemy == host || enemy.IsDead || enemy.IsEmerging) continue;
                if (targets.Exists(t => t.enemy == enemy)) continue;
                Vector3 point = Middle(enemy);
                if (!CanReach(center, point)) continue;
                targets.Add(new Target { enemy = enemy, point = point, arrival = Delay + Vector3.Distance(center, point) / speed });
            }
        }

        public static Vector3 Middle(EnemyBase enemy)
        {
            Collider body = enemy.GetComponentInChildren<Collider>();
            return body != null ? body.bounds.center : enemy.transform.position;
        }

        /// <summary>False if there is a wall in between: a railing is not enough.</summary>
        public static bool CanReach(Vector3 center, Vector3 point) => !IsWallBetween(center, point) || !IsWallBetween(center, point + Vector3.up * 0.8f);

        private static bool IsWallBetween(Vector3 center, Vector3 point)
        {
            Vector3 way = point - center;
            float distance = way.magnitude;
            return distance >= 0.1f && FreeWay(center, way / distance, distance) < distance;
        }

        /// <summary>Meters before a wall, up to 'wanted'. Only what never moves counts: houses, trees, fences, the ground.</summary>
        public static float FreeWay(Vector3 from, Vector3 direction, float wanted)
        {
            float free = wanted;
            int count = Physics.RaycastNonAlloc(from, direction, walls, wanted, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (walls[i].collider.attachedRigidbody == null && !(walls[i].collider is CharacterController)) free = Mathf.Min(free, walls[i].distance);
            return free;
        }

        /// <summary>
        /// A fixed damage straight to the health, that armor does not reduce, to the enemy the combo was put on. If he dies
        /// his body disappears: it has gone to pieces.
        /// </summary>
        public static void HurtHost(EnemyBase host, float damage)
        {
            if (host == null || host.IsDead) return;
            HealthComponent health = host.GetComponent<HealthComponent>();
            if (health != null) health.TakeDamage(damage);
            if (!host.IsDead) return;
            foreach (Renderer part in host.GetComponentsInChildren<Renderer>()) part.enabled = false;
        }

        /// <summary>Follows a launched combo and says when it has hit something. Ask it at every physics step.</summary>
        public class Flight
        {
            private const float SafeTime = 0.12f;       // it cannot blow up in the hands
            private readonly EnemyBase host;
            private readonly float radius;
            private Vector3 last;
            private float age;
            private float topSpeed;

            public Flight(EnemyBase host, Vector3 start, float radius)
            {
                this.host = host;
                this.radius = radius;
                last = start;
            }

            public bool HasHit(Vector3 center)
            {
                float speed = (center - last).magnitude / Time.fixedDeltaTime;
                last = center;
                age += Time.fixedDeltaTime;
                if (age < SafeTime) return false;

                topSpeed = Mathf.Max(topSpeed, speed);
                if (topSpeed > 3f && speed < topSpeed * 0.5f) return true;     // something has stopped it

                int count = Physics.OverlapSphereNonAlloc(center, radius, found, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    EnemyBase enemy = found[i].GetComponentInParent<EnemyBase>();
                    if (enemy != null && enemy != host && !enemy.IsDead && !enemy.IsEmerging) return true;
                }
                return false;
            }
        }
    }
}
