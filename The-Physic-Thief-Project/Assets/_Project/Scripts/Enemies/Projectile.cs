using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Properties;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Generic projectile (kernels, darts, exam grades).
    /// With a PhysicalObject on the same object the player can send it back: scan it and paste a Velocity. While the
    /// paste is being aimed (left click held) the projectile stops in mid-air; on release it flies where the player
    /// aimed, at the pasted speed. A reflected projectile never hurts the player; it hurts whatever else it hits, its
    /// own shooter included, like any thrown object: the faster, heavier and harder it is, the more (ReflectedDamage).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Projectile : MonoBehaviour, IVelocityAimTarget, ISlipperyScanTarget
    {
        [SerializeField] private float Speed = 12f;
        [SerializeField] private float Lifetime = 6f;

        private Rigidbody rb;
        private PhysicalObject physObj;
        private float damage;
        private float lifeLeft;
        private bool launched;
        private bool held;
        private Vector3 heldVelocity;

        public float Damage => damage;
        public GameObject Owner {get; private set;}
        public bool IsReflected {get; private set;}

        /// <summary>True while the player holds it in mid-air, aiming a Velocity paste at it.</summary>
        public bool IsHeld => held;

        /// <summary>The scanner keeps hold of a flying projectile for a moment, as it does with birds.</summary>
        public bool IsSlippery => true;

        private void Awake(){
            rb = GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            physObj = GetComponent<PhysicalObject>();
            // The scanner shows, and copies, the real flight speed.
            if (physObj != null) physObj.LiveVelocity = () => rb.linearVelocity.magnitude;
        }

        private void OnEnable(){
            if (physObj != null) physObj.OnPropertyValueChanged += HandlePropertyChange;
        }

        private void OnDisable(){
            if (physObj != null) physObj.OnPropertyValueChanged -= HandlePropertyChange;
        }

        public void Launch(Vector3 direction, GameObject owner, float damage){
            Owner = owner;
            this.damage = damage;
            Fly(direction, Speed);
        }

        /// <summary>Sends the projectile along 'direction' at 'speed' (m/s). From now on it belongs to the player.</summary>
        public void Reflect(Vector3 direction, float speed){
            if (direction.sqrMagnitude < 0.0001f) direction = -transform.forward;   // no aim: straight back
            IsReflected = true;
            held = false;
            Fly(direction, speed);
        }

        private void Fly(Vector3 direction, float speed){
            direction.Normalize();
            rb.linearVelocity = direction * speed;
            transform.rotation = Quaternion.LookRotation(direction);
            lifeLeft = Lifetime;   // a reflected projectile gets a whole new flight
            launched = true;
        }

        // A pasted Velocity sends the projectile where the player aimed. When the paste expires it just keeps flying.
        private void HandlePropertyChange(AttributeType type, float value){
            if (type != AttributeType.Velocity || !physObj.HasOverride(AttributeType.Velocity)) return;
            Reflect(physObj.LaunchDirection, value);
        }

        // ---------- held in mid-air while the player aims ----------

        public void OnVelocityAimStarted(){
            if (held) return;
            held = true;
            heldVelocity = rb.linearVelocity;
            rb.linearVelocity = Vector3.zero;
        }

        public void OnVelocityAimEnded(){
            if (!held) return;
            held = false;
            rb.linearVelocity = heldVelocity;   // nothing pasted (yet): it goes on as before
        }

        private void FixedUpdate(){
            if (held) rb.linearVelocity = Vector3.zero;
        }

        private void Update(){
            if (!launched || held) return;   // the flight time does not run out while the player holds it
            lifeLeft -= Time.deltaTime;
            if (lifeLeft <= 0f) Destroy(gameObject);
        }

        // ---------- hits ----------

        private void OnCollisionEnter(Collision collision){
            GameObject other = collision.gameObject;

            if(!IsReflected && Owner != null && other.transform.root == Owner.transform.root) return;
            IDamageable target = collision.collider.GetComponentInParent<IDamageable>();
            if(target != null)
            {
                if(!IsReflected)
                {
                    OnHitTarget(target, damage);
                }
                else if(!(target is Component body && body.CompareTag("Player")))   // sent back by the player: never hurts him
                {
                    float blow = ReflectedDamage(target, collision.relativeVelocity.magnitude);
                    if(blow >= 1f) OnHitTarget(target, blow);   // like RigidbodyReactor: less than 1 is just a bump
                }
            }

            Destroy(gameObject);
        }

        /// <summary>
        /// A projectile sent back by the player hits like any thrown object (RigidbodyReactor): the faster it flies and
        /// the heavier and harder it is, the more it hurts; an enemy suffers according to its own hardness.
        /// So pasting a higher Velocity (or Mass, or Hardness) on it makes it hit harder.
        /// </summary>
        public float ReflectedDamage(IDamageable target, float speed){
            float mass = physObj != null ? physObj.GetValue(AttributeType.Mass) : PropertyRules.DefaultValue(AttributeType.Mass);
            float hardness = physObj != null ? physObj.GetValue(AttributeType.Hardness) : PropertyRules.DefaultValue(AttributeType.Hardness);

            PhysicalObject victim = target is Component body ? body.GetComponent<PhysicalObject>() : null;
            return victim != null
                ? DamageRules.ImpactDamageToEnemy(speed, mass, hardness, victim.GetValue(AttributeType.Hardness))
                : Mathf.Min(DamageRules.ImpactDamage(speed, mass, hardness), DamageRules.MaxDamageToPlayer);
        }

        protected virtual void OnHitTarget(IDamageable target, float amount){
            target.TakeDamage(amount);
        }
    }
}
