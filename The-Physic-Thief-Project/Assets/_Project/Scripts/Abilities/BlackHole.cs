using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Enemies;
using PhysicsThief.Player;
using PhysicsThief.Properties;
using PhysicsThief.Properties.Reactors;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The combination of a magnetism and a large mass pasted together: a black hole opens on the object. It pulls in
    /// everything that can move, metal or not, enemies included, and holds it whirling around the middle; the enemies that
    /// get there cannot do anything. The player feels it too, but he can walk out of it. In the end it falls into itself and
    /// throws away what is close. By itself it hurts nobody; with a high temperature pasted too it burns, and sets fire to the
    /// enemies that come near (the usual burn, as in HeatAura). PlayerScanner opens it instead of giving the two properties to the object.
    /// </summary>
    [DefaultExecutionOrder(-50)]    // it moves the player before he moves himself, so that his own step stays the last one
    public class BlackHole : MonoBehaviour
    {
        // ---------- tune it here ----------
        public const float LeastMass = 200f;            // kg
        public const float LeastMagnetism = 0.5f;       // T: the compass (0.6) is enough
        private const float BaseReach = 9f;             // meters...
        private const float ReachPerTesla = 4f;         // ...and more for each tesla: 1.5 T = 15 m, 2 T = 17 m
        private const float BallRadius = 1.1f;

        private const float LightSpeed = 13f;           // m/s at which 1 kg comes in...
        private const float HeavySpeed = 5f;            // ...and 1000 kg
        private const float BossShare = 0.4f;           // the boss resists
        private const float PlayerSpeed = 4f;           // at the ball; he walks at 5 and runs at 9

        private const float BurnReach = 5f;             // meters: with a high temperature the enemies this near catch fire
        private const float BurnInterval = 0.15f;
        private const float CollapseRadius = 4.5f;
        private const float CollapsePush = 5f;          // m/s

        private const float OpenTime = 0.45f;
        private const float CloseTime = 0.3f;
        private const float FlashTime = 0.6f;
        private const float OrbitRadius = 1.7f;
        private const float LowestCenter = 1.7f;        // above the ground
        private const float LargeObject = 1.7f;         // half size: on anything larger it opens where it was hit
        private const float SearchInterval = 0.1f;

        private static readonly Collider[] found = new Collider[1024];

        private readonly HashSet<Rigidbody> caught = new HashSet<Rigidbody>();
        private BlackHoleVisual visual;
        private AudioSource sound;
        private float soundVolume;
        private Transform host;             // the object it was opened on
        private Rigidbody hostBody;
        private Collider hostCollider;
        private bool hostIsInside;          // small: it is swallowed. Otherwise the hole is just in front of it
        private bool carried;               // a Velocity was pasted with it: the hole flies along with the object
        private CharacterController player;
        private Vector3 center;
        private float reach;
        private float duration;
        private float age;
        private float nextSearch;
        private readonly HashSet<EnemyBase> burnt = new HashSet<EnemyBase>();
        private float nextBurn;
        private float heat;                 // the pasted temperature, 0 if it does not burn
        private bool collapsed;

        /// <summary>Opens it on 'target'; 'hit' is the point of the target that was aimed at, 'from' where the player is.</summary>
        public static BlackHole Open(PhysicalObject target, Vector3 hit, Vector3 from, float magnetism, float duration, bool carried, float heat = 0f)
        {
            var hole = new GameObject("BlackHole").AddComponent<BlackHole>();
            hole.host = target.transform;
            hole.hostBody = target.GetComponent<Rigidbody>();
            hole.hostCollider = target.GetComponentInChildren<Collider>();
            hole.reach = BaseReach + ReachPerTesla * magnetism;
            hole.duration = Mathf.Max(duration, OpenTime + CloseTime + 0.5f);
            hole.carried = carried;
            hole.heat = heat;

            Bounds bounds = hole.hostCollider != null ? hole.hostCollider.bounds : new Bounds(target.transform.position, Vector3.one);
            Vector3 half = bounds.extents;
            hole.hostIsInside = Mathf.Max(half.x, Mathf.Max(half.y, half.z)) <= LargeObject;
            Vector3 place = hole.hostIsInside ? bounds.center : hit + (from - hit).normalized * (BallRadius * 1.4f);
            hole.center = AboveGround(place);
            return hole;
        }

        private static Vector3 AboveGround(Vector3 p)
        {
            p.y = Mathf.Max(p.y, GlowDrawer.GroundHeight(p, p.y - LowestCenter) + LowestCenter);
            return p;
        }

        private void Start()
        {
            transform.position = center;
            visual = new BlackHoleVisual(heat > 0f);
            PlayerController controller = FindFirstObjectByType<PlayerController>();
            if (controller != null) player = controller.GetComponent<CharacterController>();
            sound = AudioManager.AttachLoop(SfxKeys.BlackHole, transform, 6f, 35f);
            if (sound != null)
            {
                soundVolume = sound.volume;
                sound.volume = 0f;
            }
        }

        private void OnDestroy() => visual?.Destroy();

        // ---------- every frame: how it looks, and the player ----------

        private void Update()
        {
            age += Time.deltaTime;
            if (!collapsed && age >= duration) Collapse();
            if (age >= duration + FlashTime)
            {
                Destroy(gameObject);
                return;
            }
            if (collapsed || player == null || !player.enabled || Time.deltaTime <= 0f) return;

            // The player is only dragged along the ground, less the farther he is.
            Vector3 toCenter = center - player.transform.position;
            toCenter.y = 0f;
            float distance = toCenter.magnitude;
            if (distance > reach || distance < OrbitRadius) return;
            float near = 1f - distance / reach;
            player.Move(toCenter / distance * (PlayerSpeed * near * Openness() * Time.deltaTime));
        }

        private void LateUpdate()
        {
            if (visual == null) return;
            float open = Openness();
            transform.position = center;
            if (sound != null) sound.volume = soundVolume * Mathf.Clamp01(open);
            visual.Draw(center, BallRadius * open, BallRadius, reach, BurnReach, collapsed ? (age - duration) / FlashTime : 0f, Time.deltaTime);
        }

        /// <summary>0 = closed, 1 = wide open. It opens a little too much at first, and swells before it falls into itself.</summary>
        private float Openness()
        {
            if (age >= duration) return 0f;
            float opening = Mathf.Clamp01(age / OpenTime) - 1f;
            float open = 1f + 2.7f * opening * opening * opening + 1.7f * opening * opening;
            float closing = Mathf.Clamp01((age - duration + CloseTime) / CloseTime);
            return Mathf.Max(0f, open) * (1f + 0.45f * closing - 1.45f * closing * closing);
        }

        // ---------- every physics step: the pull ----------

        private void FixedUpdate()
        {
            if (collapsed) return;
            if (carried && host != null) center = AboveGround(hostCollider != null ? hostCollider.bounds.center : host.position);

            if (Time.time >= nextSearch)
            {
                nextSearch = Time.time + SearchInterval;
                Search();
            }
            // Magnets do this too: armor is torn off, the toy car is dragged, the shield and the fan come loose.
            MagnetismReactor.Attract(center, reach, transform);

            if (heat > 0f && Time.time >= nextBurn)
            {
                nextBurn = Time.time + BurnInterval;
                HeatAura.Spread(center, BurnReach, heat, duration, null, burnt);
            }
            foreach (Rigidbody body in caught)
            {
                if (body == null || body.isKinematic) continue;
                EnemyBase enemy = body.GetComponent<EnemyBase>();
                if (enemy != null)
                {
                    if (enemy.IsEmerging) continue;
                    enemy.Catch();
                }
                bool inside = body == hostBody && hostIsInside;
                if (inside && carried) continue;     // it is flying
                Pull(body, enemy, inside);
            }
        }

        private void Search()
        {
            caught.Clear();
            int count = Physics.OverlapSphereNonAlloc(center, reach, found, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = found[i].attachedRigidbody;
                if (body != null && !body.isKinematic) caught.Add(body);
            }
            if (hostBody != null && hostIsInside) caught.Add(hostBody);
        }

        private void Pull(Rigidbody body, EnemyBase enemy, bool inside)
        {
            if (body.useGravity) body.AddForce(-Physics.gravity, ForceMode.Acceleration);

            Vector3 toCenter = center - body.worldCenterOfMass;
            float distance = toCenter.magnitude;
            float share = enemy is BossBase ? BossShare : 1f;
            Vector3 wanted;
            if (inside)
            {
                wanted = Vector3.ClampMagnitude(toCenter * 8f, 8f) * share;     // held in the middle, out of sight
            }
            else
            {
                Vector3 direction = distance > 0.01f ? toCenter / distance : Vector3.up;
                float near = 1f - Mathf.Clamp01(distance / reach);
                float top = Mathf.Lerp(LightSpeed, HeavySpeed, Mathf.Log10(Mathf.Max(body.mass, 1f)) / 3f) * share;
                float inward = top * Mathf.Lerp(0.45f, 1f, near) * Mathf.Clamp((distance - OrbitRadius) / 1.2f, -0.4f, 1f);
                Vector3 around = Vector3.Cross(direction, Vector3.up) * (top * 0.6f * near * near);
                wanted = direction * inward + around;
            }
            float grip = Mathf.Lerp(45f, 18f, Mathf.Log10(Mathf.Max(body.mass, 1f)) / 3f);
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, wanted, grip * Time.fixedDeltaTime);
        }

        // ---------- the end ----------

        private void Collapse()
        {
            collapsed = true;
            if (sound != null) sound.Stop();
            AudioManager.PlayNear(SfxKeys.BlackHoleEnd, center, 6f, 35f);

            foreach (Rigidbody body in caught)
            {
                if (body == null || body.isKinematic) continue;
                Vector3 away = body.worldCenterOfMass - center;
                float distance = away.magnitude;
                if (distance > CollapseRadius) continue;
                Vector3 direction = distance > 0.05f ? away / distance : Vector3.up;
                direction.y = Mathf.Abs(direction.y) * 0.5f + 0.25f;
                body.linearVelocity = direction * CollapsePush;
            }
            caught.Clear();
        }
    }
}
