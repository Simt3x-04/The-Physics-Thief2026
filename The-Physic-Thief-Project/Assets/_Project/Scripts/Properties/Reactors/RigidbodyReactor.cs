using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;

namespace PhysicsThief.Properties.Reactors
{
    /// <summary>
    /// Applies Mass and Velocity (GDD 3.2) to the Unity Rigidbody.
    /// - Mass: the Rigidbody mass always follows the attribute (pasted value, then back to the original).
    /// - Velocity: while a velocity is pasted, the object keeps moving at that speed where the player aimed.
    /// - Impacts: moving into something that can be damaged hurts it (DamageRules.ImpactDamage).
    /// - Light flyer (optional): floats without gravity and falls while its mass is at least 'groundedMass'.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class RigidbodyReactor : ReactorBase
    {
        [SerializeField] private Rigidbody rb;

        [Header("Velocity (GDD 3.2 and 3.9)")]
        [Tooltip("Hard cap on the Rigidbody speed, to avoid tunneling.")]
        [SerializeField] private float maxVelocity = 50f;

        [Header("Light flyer (GDD 3.2: 200 kg or more grounds light flyers)")]
        [SerializeField] private bool isLightFlyer;
        [SerializeField] private float groundedMass = 200f;
        [Tooltip("How fast a grounded flyer climbs back to its hover position once it is light again.")]
        [SerializeField] private float hoverReturnSpeed = 2f;
        [SerializeField] private float hoverMaxSpeed = 3f;

        // Nominal velocity (GDD 7: train 30 m/s, flowing water 1.5-5 m/s): an object whose BASE velocity is above 0
        // keeps moving at that speed along its forward direction. Objects with base velocity 0 are moved only by physics.
        private float baseVelocity;
        private Vector3 cruiseDirection;

        private Vector3 hoverPosition;
        private bool groundedByMass;

        private const float SteepShot = 0.2f;        // aim directions with a larger |y| are followed exactly
        private const float HitCooldown = 1f;        // the same object cannot hurt the same victim again before this
        private Vector3 pastedVelocity;
        private Vector3 velocityBeforeContact;       // collision callbacks come after the solver has changed the velocity
        private readonly Dictionary<Component, float> nextHit = new Dictionary<Component, float>();

        /// <summary>While something carries the object (the hot air balloon), its velocity: whatever is pasted on it.</summary>
        public Vector3? Carried { get; set; }

        protected override void Awake()
        {
            base.Awake();
            if (rb == null) rb = GetComponent<Rigidbody>();

            hoverPosition = rb.position;
            baseVelocity = physObj.GetBaseValue(AttributeType.Velocity);
            cruiseDirection = transform.forward;
            // Never below what can be pasted, or the fastest velocities would be cut.
            rb.maxLinearVelocity = Mathf.Max(maxVelocity, PropertyRules.MaxValue(AttributeType.Velocity));
            UpdateMass(physObj.GetValue(AttributeType.Mass));   // start from the object's base mass
        }

        protected override void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (type == AttributeType.Mass)
            {
                UpdateMass(newValue);
            }
            else if (type == AttributeType.Velocity && physObj.HasOverride(AttributeType.Velocity))
            {
                // The speed is held while the paste lasts; when it expires the object just keeps its momentum.
                LaunchAsProjectile(newValue);
            }
        }

        private void UpdateMass(float newMass)
        {
            rb.mass = newMass;

            if (isLightFlyer)
            {
                groundedByMass = newMass >= groundedMass;
                rb.useGravity = groundedByMass;   // flyers have no gravity while light
            }
        }

        /// <summary>
        /// Moves the object along the direction chosen when the velocity was pasted (hold-and-release aiming).
        /// Without a stored direction it falls back to the camera view direction. Uses continuous collision (GDD 3.9).
        /// </summary>
        private void LaunchAsProjectile(float velocity)
        {
            Vector3 direction = physObj.LaunchDirection;
            if (direction.sqrMagnitude < 0.0001f)
            {
                Camera cam = Camera.main;
                direction = cam != null ? cam.transform.forward : transform.forward;
            }

            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            pastedVelocity = direction.normalized * velocity;
            rb.linearVelocity = pastedVelocity;
        }

        // Constant speed for the whole paste: friction and bumps are cancelled every physics step. A roughly flat shot
        // keeps its speed along the ground and still obeys gravity; a shot aimed up or down, or a body without gravity,
        // follows the aimed line exactly.
        private void HoldPastedVelocity()
        {
            if (rb.isKinematic) return;

            Vector3 velocity = pastedVelocity;
            if (rb.useGravity && Mathf.Abs(pastedVelocity.normalized.y) < SteepShot)
            {
                Vector3 flat = new Vector3(pastedVelocity.x, 0f, pastedVelocity.z).normalized * pastedVelocity.magnitude;
                velocity = new Vector3(flat.x, rb.linearVelocity.y, flat.z);
            }
            rb.linearVelocity = velocity;
        }

        /// <summary>
        /// Impacts. What this object runs into gets hurt (the player or an enemy; the projectiles of enemies are not
        /// PhysicalObjects). An enemy launched by a pasted velocity also hurts ITSELF, according to its own hardness.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            // How fast this object was moving into what it hit (a contact normal points from the other body to this one).
            float speed = 0f;
            for (int i = 0; i < collision.contactCount; i++)
                speed = Mathf.Max(speed, Vector3.Dot(velocityBeforeContact, -collision.GetContact(i).normal));
            float hardness = physObj.GetValue(AttributeType.Hardness);

            if (GetComponent<IDamageable>() is Component self)
            {
                // A living thing (an enemy charging, a corpse) only counts as a projectile while a velocity is pasted on it.
                if (!physObj.HasOverride(AttributeType.Velocity)) return;
                if (!Carried.HasValue) Hurt(self, DamageRules.CrashDamage(speed, hardness));    // what carries it has its own damage
            }

            IDamageable victim = collision.collider.GetComponentInParent<IDamageable>();
            if (!(victim is Component body) || body.transform.IsChildOf(transform)) return;

            PhysicalObject enemy = body.CompareTag("Player") ? null : body.GetComponent<PhysicalObject>();
            float damage = enemy != null
                ? DamageRules.ImpactDamageToEnemy(speed, rb.mass, hardness, enemy.GetValue(AttributeType.Hardness))
                : Mathf.Min(DamageRules.ImpactDamage(speed, rb.mass, hardness), DamageRules.MaxDamageToPlayer);
            Hurt(body, damage);
        }

        private void Hurt(Component body, float damage)
        {
            if (damage < 1f) return;
            if (nextHit.TryGetValue(body, out float allowed) && Time.time < allowed) return;
            nextHit[body] = Time.time + HitCooldown;
            ((IDamageable)body).TakeDamage(damage);
        }

        private void FixedUpdate()
        {
            if (Carried.HasValue)
            {
                if (!rb.isKinematic) rb.linearVelocity = Carried.Value;
            }
            else if (physObj.HasOverride(AttributeType.Velocity))
            {
                HoldPastedVelocity();
            }
            else if (isLightFlyer && !groundedByMass)
            {
                // A light flyer floats and drifts back to the position where it started hovering.
                Vector3 toHover = hoverPosition - rb.position;
                rb.linearVelocity = Vector3.ClampMagnitude(toHover * hoverReturnSpeed, hoverMaxSpeed);
            }
            else if (baseVelocity > 0f)
            {
                // Cruise at the nominal speed; the vertical speed stays physical (gravity).
                Vector3 cruise = cruiseDirection * baseVelocity;
                rb.linearVelocity = new Vector3(cruise.x, rb.linearVelocity.y, cruise.z);
            }

            velocityBeforeContact = rb.linearVelocity;
        }
    }
}
