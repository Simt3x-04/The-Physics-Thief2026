using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;
using PhysicsThief.Properties.Reactors;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The combination of a cold temperature and a magnetism pasted together: like the coils of a real magnetic cannon, that
    /// work when they are very cold. The object is lifted and squeezed a little by the field, and then shot: it goes straight
    /// through the enemies nearby, one after the other from the nearest, and leaves a green ray behind. It goes through their
    /// armor too, but not through walls. With nobody around it shoots where the player looks. An enemy can be the bullet: he
    /// pays a fixed amount of health in the end. The boss is too large to fly: only the ray leaves from him. With a Velocity
    /// the object travels while it is loading, and it shoots from where it has got to.
    /// </summary>
    [DefaultExecutionOrder(-40)]    // before the RigidbodyReactor, that it tells how to move
    public class MagneticCannon : MonoBehaviour
    {
        // ---------- tune it here ----------
        private const float PierceDamage = 10f;         // to each enemy it goes through: always this much, armor or not
        private const float BulletDamage = 30f;         // to the enemy that is the bullet: always this much
        private const float Reach = 12f;                // meters: how far from the start it looks for enemies
        private const float LoadTime = 0.9f;            // seconds between the paste and the shot
        private const float SmallSize = 0.7f;           // how much of its size is left: 1 = it does not shrink
        private const float ShotSpeed = 45f;            // m/s
        private const float PushSpeed = 5f;             // m/s, to those it goes through

        private const float LeastLeg = 0.07f;           // seconds from an enemy to the next one, at least: to see it
        private const float Beyond = 1.3f;              // meters it goes on after each enemy, before it turns
        private const float EmptyShot = 11f;            // meters, if there is nobody
        private const float LiftHeight = 0.7f;          // meters
        private const float PushTime = 0.25f;
        private const float GrowTime = 0.25f;           // to get back to its size
        private const float TrailTime = 1.1f;           // how long the ray is seen

        private class Pushed
        {
            public EnemyBase enemy;
            public Vector3 velocity;
            public float age;
        }

        private enum Phase { Loading, Flying, Over }

        private static readonly List<MagneticCannon> all = new List<MagneticCannon>();
        private readonly List<EnemyBase> waiting = new List<EnemyBase>();
        private readonly List<Pushed> pushed = new List<Pushed>();
        private readonly List<MagneticCannonVisual.Knot> trail = new List<MagneticCannonVisual.Knot>();
        private MagneticCannonVisual visual;
        private Light glare;
        private PhysicalObject hostObject;
        private RigidbodyReactor hostReactor;
        private EnemyBase hostEnemy;
        private Rigidbody hostBody;
        private Collider hostCollider;
        private Transform host;
        private bool isBoss;

        private Phase phase = Phase.Loading;
        private Vector3 aim;            // where it shoots if there is nobody
        private Vector3 center;         // of the object, and then of the head of the ray
        private Vector3 rest;           // center when it was pasted
        private Vector3 fullScale;
        private Vector3 fullOffset;     // from the pivot to the center, at full size
        private Vector3 half;
        private float age;
        private float overAge;
        private bool held;              // the body is in our hands: the physics does not move it

        private EnemyBase legEnemy;     // who it is going through now
        private Vector3 legFrom, legTo;
        private float legAge, legTime;
        private bool legHit;

        public static MagneticCannon Load(PhysicalObject target, Vector3 aim)
        {
            // One at a time on the same object, or it would never get back to its size
            MagneticCannon before = all.Find(c => c.host == target.transform);
            if (before != null) before.GiveBack();

            var cannon = new GameObject("Magnetic cannon").AddComponent<MagneticCannon>();
            cannon.host = target.transform;
            cannon.hostObject = target;
            cannon.hostReactor = target.GetComponent<RigidbodyReactor>();
            cannon.hostEnemy = target.GetComponent<EnemyBase>();
            cannon.isBoss = cannon.hostEnemy is BossBase;
            cannon.hostBody = target.GetComponent<Rigidbody>();
            cannon.hostCollider = target.GetComponentInChildren<Collider>();
            cannon.aim = aim.sqrMagnitude > 0.0001f ? aim.normalized : target.transform.forward;
            cannon.fullScale = target.transform.localScale;
            cannon.Follow();
            cannon.rest = cannon.center;
            cannon.fullOffset = cannon.center - target.transform.position;
            Vector3 size = cannon.hostCollider != null ? cannon.hostCollider.bounds.extents : Vector3.one * 0.5f;
            cannon.half = new Vector3(Mathf.Clamp(size.x, 0.2f, 1.6f), Mathf.Clamp(size.y, 0.2f, 1.8f), Mathf.Clamp(size.z, 0.2f, 1.6f));
            all.Add(cannon);
            return cannon;
        }

        private void Start()
        {
            visual = new MagneticCannonVisual(half);
            glare = gameObject.AddComponent<Light>();
            glare.type = LightType.Point;
            glare.color = new Color(0.3f, 1f, 0.45f);
            glare.range = 8f;
            glare.intensity = 0f;
            glare.shadows = LightShadows.None;
            AudioManager.PlayNear(SfxKeys.CannonCharge, center, 5f, 30f);
        }

        private void OnDestroy()
        {
            visual?.Destroy();
            all.Remove(this);
            GiveBack();
        }

        /// <summary>Leaves the object as it was. From here on this is only a ray that fades out.</summary>
        private void GiveBack()
        {
            if (host == null) return;
            if (phase != Phase.Over) Release(Vector3.zero);
            if (!isBoss) host.localScale = fullScale;
            host = null;
            hostEnemy = null;
            if (phase == Phase.Loading) phase = Phase.Over;
        }

        private void Follow()
        {
            if (host != null) center = hostCollider != null && hostCollider.enabled ? hostCollider.bounds.center : host.position;
        }

        // ---------- loading ----------

        private bool IsTravelling => hostObject != null && hostObject.HasOverride(AttributeType.Velocity);

        private void FixedUpdate()
        {
            Push();
            if (host == null) return;
            if (hostEnemy != null && !hostEnemy.IsDead && (phase != Phase.Over || overAge < GrowTime)) hostEnemy.Catch();
            if (phase == Phase.Loading) Lift();
        }

        /// <summary>Off the ground, where the field keeps it. With a Velocity it goes its own way instead.</summary>
        private void Lift()
        {
            Follow();
            if (isBoss || hostBody == null || hostBody.isKinematic || hostEnemy != null && hostEnemy.IsEmerging) return;
            if (IsTravelling)
            {
                if (hostReactor != null) hostReactor.Carried = null;
                rest = center;
                return;
            }
            if (hostBody.useGravity) hostBody.AddForce(-Physics.gravity, ForceMode.Acceleration);
            float t = Mathf.Clamp01(age / (LoadTime * 0.7f));
            Vector3 wanted = rest + Vector3.up * (LiftHeight * t * (2f - t)) - center;
            Vector3 velocity = Vector3.ClampMagnitude(wanted * 8f, 4f);
            hostBody.linearVelocity = velocity;
            if (hostReactor != null) hostReactor.Carried = velocity;
        }

        private void Resize(float share)
        {
            if (host != null && !isBoss) host.localScale = fullScale * share;
        }

        // ---------- every frame ----------

        private void Update()
        {
            age += Time.deltaTime;
            switch (phase)
            {
                case Phase.Loading:
                    float t = Mathf.Clamp01(age / (LoadTime * 0.8f));
                    Resize(Mathf.Lerp(1f, SmallSize, t * t * (3f - 2f * t)));
                    if (age >= LoadTime) Shoot();
                    break;
                case Phase.Flying:
                    Fly(Time.deltaTime);
                    break;
                case Phase.Over:
                    overAge += Time.deltaTime;
                    Resize(Mathf.Lerp(SmallSize, 1f, Mathf.Clamp01(overAge / GrowTime)));
                    if (overAge >= TrailTime + 0.2f) Destroy(gameObject);
                    break;
            }
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            if (phase == Phase.Loading)
            {
                Follow();
                float t = Mathf.Clamp01(age / LoadTime);
                visual.DrawLoading(center, t, Time.deltaTime);
                glare.intensity = 5f * t * t;
            }
            else
            {
                visual.DrawRay(trail, center, phase == Phase.Flying, age, TrailTime, Time.deltaTime);
                glare.intensity = phase == Phase.Flying ? 12f : 12f * Mathf.Pow(1f - Mathf.Clamp01(overAge / 0.5f), 2f);
            }
            transform.position = center;
        }

        // ---------- the shot ----------

        private void Shoot()
        {
            Follow();
            phase = Phase.Flying;
            AudioManager.PlayNear(SfxKeys.CannonShot, center, 7f, 45f);
            if (IsTravelling && hostObject.LaunchDirection.sqrMagnitude > 0.0001f) aim = hostObject.LaunchDirection.normalized;
            Hold();
            Blast.FindAround(center, Reach, hostEnemy, waiting);
            trail.Add(new MagneticCannonVisual.Knot { point = center, time = age });
            if (NextEnemy()) return;

            // Nobody: straight on, along the ground if the player was looking down at it
            if (aim.y < 0f) aim = new Vector3(aim.x, 0f, aim.z).sqrMagnitude > 0.0001f ? new Vector3(aim.x, 0f, aim.z).normalized : Vector3.forward;
            GoTo(center + aim * FreeWay(center, aim, EmptyShot), null);
        }

        /// <summary>The nearest one it has not gone through yet, that it can see from here.</summary>
        private bool NextEnemy()
        {
            waiting.RemoveAll(e => e == null || e.IsDead);
            EnemyBase best = null;
            float nearest = float.MaxValue;
            foreach (EnemyBase enemy in waiting)
            {
                Vector3 point = Blast.Middle(enemy);
                float distance = Vector3.Distance(center, point);
                if (distance >= nearest || !Blast.CanReach(center, point)) continue;
                nearest = distance;
                best = enemy;
            }
            if (best == null) return false;
            waiting.Remove(best);
            Vector3 way = Blast.Middle(best) - center;
            Vector3 direction = way.sqrMagnitude > 0.01f ? way.normalized : aim;
            GoTo(center + direction * (nearest + FreeWay(Blast.Middle(best), direction, Beyond)), best);
            return true;
        }

        private void GoTo(Vector3 point, EnemyBase enemy)
        {
            float ground = GlowDrawer.GroundHeight(point, point.y - 100f) + half.y * SmallSize + 0.05f;
            if (!isBoss && point.y < ground) point.y = ground;
            legFrom = center;
            legTo = point;
            legEnemy = enemy;
            legHit = enemy == null;
            legAge = 0f;
            legTime = Mathf.Max(LeastLeg, Vector3.Distance(legFrom, legTo) / ShotSpeed);
        }

        private void Fly(float time)
        {
            legAge += time;
            float t = Mathf.Clamp01(legAge / legTime);
            center = Vector3.Lerp(legFrom, legTo, t);
            Carry();
            if (!legHit)
            {
                float length = Vector3.Distance(legFrom, legTo);
                Vector3 middle = legEnemy != null ? Blast.Middle(legEnemy) : legTo;
                if (t * length >= Vector3.Distance(legFrom, middle) || t >= 1f) Pierce(middle);
            }
            if (t < 1f) return;
            trail.Add(new MagneticCannonVisual.Knot { point = center, time = age });
            if (!NextEnemy()) End();
        }

        private void Pierce(Vector3 middle)
        {
            legHit = true;
            Vector3 direction = (legTo - legFrom).normalized;
            visual?.AddHole(middle, direction, age);
            if (legEnemy == null || legEnemy.IsDead) return;
            HealthComponent health = legEnemy.GetComponent<HealthComponent>();
            if (health != null) health.TakeDamage(PierceDamage);
            Vector3 away = new Vector3(direction.x, 0f, direction.z).normalized;
            pushed.Add(new Pushed { enemy = legEnemy, velocity = away * (PushSpeed * (legEnemy is BossBase ? 0.3f : 1f)) });
        }

        private void End()
        {
            phase = Phase.Over;
            Release((legTo - legFrom).normalized * 2f);
            Blast.HurtHost(hostEnemy, BulletDamage);
        }

        /// <summary>How far it can go before a wall or the ground, up to 'wanted'.</summary>
        private static float FreeWay(Vector3 from, Vector3 direction, float wanted) => Mathf.Max(0f, Blast.FreeWay(from, direction, wanted + 0.6f) - 0.6f);

        private void Push()
        {
            for (int i = pushed.Count - 1; i >= 0; i--)
            {
                Pushed one = pushed[i];
                one.age += Time.fixedDeltaTime;
                if (one.age > PushTime || one.enemy == null || one.enemy.IsDead)
                {
                    pushed.RemoveAt(i);
                    continue;
                }
                one.enemy.Catch();
                Rigidbody body = one.enemy.GetComponent<Rigidbody>();
                if (body == null || body.isKinematic) continue;
                Vector3 velocity = one.velocity * (1f - 0.6f * one.age / PushTime);
                velocity.y = body.linearVelocity.y;
                body.linearVelocity = velocity;
            }
        }

        // ---------- the body in our hands ----------

        /// <summary>While it flies it touches nothing: it goes through.</summary>
        private void Hold()
        {
            if (hostReactor != null) hostReactor.Carried = null;
            if (host == null || isBoss || hostBody == null || hostBody.isKinematic) return;
            held = true;
            hostBody.linearVelocity = Vector3.zero;
            hostBody.isKinematic = true;
            hostBody.detectCollisions = false;
        }

        private void Carry()
        {
            if (host != null && held) host.position = center - fullOffset * SmallSize;
        }

        private void Release(Vector3 velocity)
        {
            if (hostReactor != null) hostReactor.Carried = null;
            if (host == null || hostBody == null) return;
            if (held)
            {
                held = false;
                hostBody.isKinematic = false;
                hostBody.detectCollisions = true;
                hostBody.linearVelocity = velocity;
            }
            if (!isBoss && IsTravelling) hostObject.ApplyProperty(AttributeType.Velocity, 0f, 0f, hostObject.LaunchDirection);
        }
    }
}
