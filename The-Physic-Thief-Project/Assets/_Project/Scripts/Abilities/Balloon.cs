using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;
using PhysicsThief.Properties.Reactors;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The combination of a high temperature and a low mass pasted together: hot air is lighter, so it rises. A small hot air
    /// balloon swells above the enemy and carries him up; it gets hotter and hotter, and in the end it blows up in a ball of
    /// fire, that takes a fixed amount of health from him; its shock wave grows and hurts and throws back the enemies around
    /// when it gets to them, unless there is a wall
    /// in between. It works on a loose object too, that is not harmed. With a Velocity it goes up just the same, and meanwhile
    /// it travels over the ground at that speed. Touching an enemy or a wall does not set it off: it always lasts 'RiseTime'.
    /// </summary>
    [DefaultExecutionOrder(-40)]    // before the RigidbodyReactor, that it tells how to move
    public class Balloon : MonoBehaviour
    {
        // ---------- tune it here ----------
        public const float LightMass = 2f;              // kg, at most
        public const float HotTemperature = 100f;       // degrees, at least
        private const float HostDamage = 30f;           // to the enemy that hangs from it: always this much
        private const float FireDamage = 20f;           // to each one around (armor counts)
        private const float FireReach = 6f;             // meters
        private const float RiseTime = 3f;              // seconds between the balloon and the blast
        private const float RiseHeight = 3.2f;          // meters
        private const float BossHeight = 1.6f;
        private const float DriftShare = 1f;            // how much of a pasted Velocity goes into the flight over the ground
        private const float PushSpeed = 7f;             // m/s

        private const float WaveSpeed = 15f;            // m/s: how fast the ball of fire grows. It hurts where its edge arrives
        private const float BurstTime = 1.7f;           // how long the fire is seen
        private const float PushTime = 0.35f;
        private const float MaxLag = 0.6f;              // meters
        private const float InflateTime = 0.5f;         // it does not pull before
        private const float LaunchInflateTime = 0.15f;  // with a Velocity: off the ground at once

        private readonly List<Blast.Target> targets = new List<Blast.Target>();
        private BalloonVisual visual;
        private Light glare;
        private PhysicalObject hostObject;
        private RigidbodyReactor hostReactor;
        private EnemyBase hostEnemy;
        private Rigidbody hostBody;
        private Collider hostCollider;
        private Transform host;
        private bool launched;      // a Velocity has been pasted on it too
        private Vector3 center;
        private Vector3 half;
        private Vector3 start;      // where it would be without the balloon: it moves with the drift
        private Vector3 drift;      // m/s over the ground
        private float height;
        private float age;
        private bool burst;
        private float burstAge;

        public static Balloon Tie(PhysicalObject target)
        {
            var balloon = new GameObject("Balloon").AddComponent<Balloon>();
            balloon.host = target.transform;
            balloon.hostObject = target;
            balloon.hostReactor = target.GetComponent<RigidbodyReactor>();
            balloon.hostEnemy = target.GetComponent<EnemyBase>();
            balloon.hostBody = target.GetComponent<Rigidbody>();
            balloon.hostCollider = target.GetComponentInChildren<Collider>();
            balloon.Follow();
            balloon.start = balloon.center;
            Vector3 size = balloon.hostCollider != null ? balloon.hostCollider.bounds.extents : Vector3.one * 0.5f;
            balloon.half = new Vector3(Mathf.Clamp(size.x, 0.25f, 1.5f), Mathf.Clamp(size.y, 0.25f, 1.8f), Mathf.Clamp(size.z, 0.25f, 1.5f));
            balloon.height = balloon.hostEnemy is BossBase ? BossHeight : RiseHeight;
            return balloon;
        }

        private void Start()
        {
            visual = new BalloonVisual(half);
            glare = gameObject.AddComponent<Light>();
            glare.type = LightType.Point;
            glare.color = new Color(1f, 0.55f, 0.2f);
            glare.range = 9f;
            glare.intensity = 0f;
            glare.shadows = LightShadows.None;
            AudioManager.PlayNear(SfxKeys.BalloonRise, center, 5f, 30f);
        }

        private void OnDestroy()
        {
            visual?.Destroy();
            if (hostReactor != null && !burst) hostReactor.Carried = null;
        }

        private void Follow()
        {
            if (host != null) center = hostCollider != null && hostCollider.enabled ? hostCollider.bounds.center : host.position;
        }

        // ---------- physics ----------

        private void FixedUpdate()
        {
            if (burst)
            {
                Push();
                return;
            }
            if (host == null) return;
            Follow();
            ReadDrift();
            Lift();
        }

        /// <summary>
        /// The part of the pasted Velocity along the ground: the balloon alone decides how fast it goes up. It works also if
        /// the Velocity was there before, or comes later, and it stays when the paste is over.
        /// </summary>
        private void ReadDrift()
        {
            if (!hostObject.HasOverride(AttributeType.Velocity)) return;
            Vector3 aim = hostObject.LaunchDirection;
            if (aim.sqrMagnitude > 0.0001f) drift = aim.normalized * (hostObject.GetValue(AttributeType.Velocity) * DriftShare);
            drift.y = 0f;
            launched = true;
        }

        /// <summary>Up slowly, swinging a little. Meanwhile the enemy can do nothing: he hangs from it.</summary>
        private void Lift()
        {
            if (hostBody == null || hostBody.isKinematic) return;
            if (hostEnemy != null)
            {
                if (hostEnemy.IsEmerging || hostEnemy.IsDead) return;
                hostEnemy.Catch();
            }
            if (hostBody.useGravity) hostBody.AddForce(-Physics.gravity, ForceMode.Acceleration);

            float wait = launched ? LaunchInflateTime : InflateTime;
            float t = Mathf.Clamp01((age - wait) / (RiseTime - wait));
            float up = height * t * (2f - t);
            Vector3 sway = new Vector3(Mathf.Sin(age * 1.9f), 0f, Mathf.Cos(age * 1.5f) - 1f) * (0.35f * t);
            if (launched)
            {
                start += drift * Time.fixedDeltaTime;
                start.y = Mathf.Max(start.y, center.y - up);    // a hill has pushed it higher: it goes on from there
            }
            Vector3 wanted = start + sway - center;
            wanted.y = 0f;
            if (wanted.magnitude > MaxLag)      // an enemy or a wall has held it back: it goes on from where it is
            {
                Vector3 kept = Vector3.ClampMagnitude(wanted, MaxLag);
                start += kept - wanted;
                wanted = kept;
            }
            Vector3 velocity = drift + wanted * 5f;
            velocity.y = Mathf.Clamp((start.y + up - center.y) * 5f, -4f, 4f);     // whatever happens over the ground
            hostBody.linearVelocity = velocity;
            if (hostReactor != null) hostReactor.Carried = velocity;
        }

        /// <summary>For a moment the enemies fly away from the blast, and cannot run against it.</summary>
        private void Push()
        {
            foreach (Blast.Target target in targets)
            {
                if (!target.hit || target.enemy == null || target.enemy.IsDead) continue;
                float since = burstAge - target.arrival;
                if (since > PushTime) continue;
                target.enemy.Catch();
                Rigidbody body = target.enemy.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic) continue;
                Vector3 away = Blast.Middle(target.enemy) - center;
                away.y = 0f;
                float share = target.enemy is BossBase ? 0.3f : 1f;
                Vector3 velocity = away.normalized * (PushSpeed * share * (1f - since / PushTime * 0.6f));
                velocity.y = body.linearVelocity.y;
                body.linearVelocity = velocity;
            }
        }

        // ---------- every frame ----------

        private void Update()
        {
            age += Time.deltaTime;
            if (!burst)
            {
                // Killed by something else meanwhile: it goes off at once
                if (age >= RiseTime || hostEnemy != null && hostEnemy.IsDead) Burst();
                return;
            }

            burstAge += Time.deltaTime;
            foreach (Blast.Target target in targets)
            {
                if (target.hit) continue;
                if (target.enemy != null) target.point = Blast.Middle(target.enemy);
                if (burstAge < target.arrival) continue;
                target.hit = true;
                if (target.enemy != null && !target.enemy.IsDead) target.enemy.TakeDamage(FireDamage);
            }
            if (burstAge >= BurstTime) Destroy(gameObject);
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            if (!burst) Follow();
            transform.position = center + Vector3.up * (burst ? 0.5f : half.y + 0.6f);
            if (!burst)
            {
                float hot = Mathf.Clamp01(age / RiseTime);
                visual.DrawBalloon(center, age, hot, drift, Time.deltaTime);
                glare.intensity = (1f + 4f * hot * hot) * (0.8f + 0.2f * Mathf.Sin(age * 27f));
            }
            else
            {
                visual.DrawFire(center, burstAge, burstAge / BurstTime, FireReach, WaveSpeed, targets);
                glare.range = 18f;
                glare.intensity = 22f * Mathf.Pow(1f - Mathf.Clamp01(burstAge / 0.7f), 2f);
            }
        }

        private void Burst()
        {
            burst = true;
            Follow();
            LetGo();
            AudioManager.PlayNear(SfxKeys.Fireball, center, 7f, 45f);
            Blast.FindTargets(center, FireReach, WaveSpeed, hostEnemy, targets);
            Blast.HurtHost(hostEnemy, HostDamage);
        }

        /// <summary>The flight ends here: what hung from it falls down, also if the Velocity had some seconds left.</summary>
        private void LetGo()
        {
            if (hostReactor != null) hostReactor.Carried = null;
            if (host == null || hostBody == null || hostBody.isKinematic) return;
            if (launched) hostBody.linearVelocity = Vector3.zero;
            if (hostObject.HasOverride(AttributeType.Velocity)) hostObject.ApplyProperty(AttributeType.Velocity, 0f, 0f, hostObject.LaunchDirection);
        }
    }
}
