using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The combination of a cold temperature and a low hardness pasted together: the enemy is shut in a block of ice, that
    /// cracks and after a moment blows up. The burst takes a fixed amount of health from him, whatever his armor, and the
    /// splinters hurt the other enemies around, unless there is a wall in between. On a loose object it is a bomb of ice: the
    /// object itself is not harmed. With a Velocity it flies, and blows up against the first thing it hits.
    /// </summary>
    public class Shatter : MonoBehaviour
    {
        // ---------- tune it here ----------
        private const float BurstDamage = 30f;          // to the frozen enemy: always this much
        private const float SplinterDamage = 15f;       // to each one that a splinter hits (armor counts)
        private const float SplinterReach = 5.5f;       // meters
        private const float SplinterSpeed = 24f;        // m/s
        private const float FuseTime = 1.3f;            // seconds between the ice and the burst
        private const float FlightTime = 2.5f;          // the same when it is launched, if it hits nothing before

        private const float BurstTime = 1.5f;           // how long the burst is seen

        private readonly List<Blast.Target> targets = new List<Blast.Target>();
        private ShatterVisual visual;
        private PhysicalObject host;
        private EnemyBase hostEnemy;
        private Collider hostCollider;
        private Vector3 center;
        private Vector3 half;
        private float cold;
        private Blast.Flight flight;        // null if it stays where it is
        private float fuse;
        private float age;
        private bool burst;
        private float burstAge;

        public static Shatter Freeze(PhysicalObject target, float temperature, bool carried)
        {
            var shatter = new GameObject("Shatter").AddComponent<Shatter>();
            shatter.host = target;
            shatter.hostEnemy = target.GetComponent<EnemyBase>();
            shatter.hostCollider = target.GetComponentInChildren<Collider>();
            shatter.cold = temperature;
            shatter.fuse = carried ? FlightTime : FuseTime;
            shatter.Follow();
            Vector3 size = shatter.hostCollider != null ? shatter.hostCollider.bounds.extents : Vector3.one * 0.5f;
            shatter.half = new Vector3(Mathf.Clamp(size.x, 0.3f, 1.6f), Mathf.Clamp(size.y, 0.35f, 1.8f), Mathf.Clamp(size.z, 0.3f, 1.6f));
            if (carried) shatter.flight = new Blast.Flight(shatter.hostEnemy, shatter.center, Mathf.Max(shatter.half.x, shatter.half.z) + 0.35f);

            // Held still by its own cold, as long as the ice lasts.
            target.ApplyProperty(AttributeType.Temperature, temperature, shatter.fuse + 0.05f);
            return shatter;
        }

        private void Start()
        {
            visual = new ShatterVisual(half);
            AudioManager.PlayNear(SfxKeys.IceFreeze, center, 5f, 30f);
        }

        private void OnDestroy() => visual?.Destroy();

        private void Follow()
        {
            if (host != null) center = hostCollider != null && hostCollider.enabled ? hostCollider.bounds.center : host.transform.position;
        }

        private void FixedUpdate()
        {
            if (flight == null || burst || host == null) return;
            Follow();
            if (flight.HasHit(center)) Burst();
        }

        // ---------- every frame ----------

        private void Update()
        {
            age += Time.deltaTime;
            if (!burst)
            {
                if (age >= fuse) Burst();
                return;
            }

            burstAge += Time.deltaTime;
            foreach (Blast.Target target in targets)
            {
                if (target.hit) continue;
                if (target.enemy != null) target.point = Blast.Middle(target.enemy);
                if (burstAge < target.arrival) continue;
                target.hit = true;
                if (target.enemy != null && !target.enemy.IsDead) target.enemy.TakeDamage(SplinterDamage);
            }
            if (burstAge >= BurstTime) Destroy(gameObject);
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            if (!burst)
            {
                Follow();
                visual.DrawIce(center, age, flight != null ? Mathf.Min(0.75f, age / FuseTime) : age / fuse, Time.deltaTime);
            }
            else visual.DrawBurst(center, burstAge, burstAge / BurstTime, SplinterReach, targets);
        }

        // ---------- the burst ----------

        private void Burst()
        {
            burst = true;
            Follow();
            AudioManager.PlayNear(SfxKeys.IceShatter, center, 6f, 35f);
            Blast.FindTargets(center, SplinterReach, SplinterSpeed, hostEnemy, targets);

            if (host == null) return;
            if (hostEnemy == null || !hostEnemy.IsDead) host.ApplyProperty(AttributeType.Temperature, cold, 0.05f);   // free again
            Blast.HurtHost(hostEnemy, BurstDamage);
        }
    }
}
