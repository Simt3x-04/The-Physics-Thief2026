using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Properties.Reactors
{
    /// <summary>
    /// Magnetism (GDD 3.2): an object with enough magnetism pulls nearby METAL objects (MaterialTag.Metal) towards itself.
    /// It uses the CURRENT value, base or pasted: a natural magnet (the Magnet, the Asteroid) always attracts, and a
    /// pasted magnetism turns any object into a magnet until it expires.
    /// Pulled objects need a Rigidbody. Their mass matters, so Mass and Magnetism combine: light objects fly to the
    /// magnet, a 20 kg crate slides, an anvil is dragged by a strong field, a 600 kg block stays put (see 'Mass
    /// Influence' and 'Heavy metal'). Metal objects without a Rigidbody (gates, walls) simply stay where they are.
    /// Stripping enemy shields and helmets is up to the enemy scripts (EnemyBase.OnPhysicsAltered), not this reactor.
    /// </summary>
    public class MagnetismReactor : ReactorBase
    {
        [Header("Field (GDD 3.2: 0 none, 1 moderate, 2 strong)")]
        [Tooltip("Below this magnetism (in tesla) the object attracts nothing: a fridge (0.3 T) is too weak.")]
        [SerializeField] private float minimumField = 0.5f;
        [Tooltip("Reach in meters for each tesla: 1 T pulls up to this far, 2 T twice as far.")]
        [SerializeField] private float radiusPerTesla = 5f;

        [Header("Pull")]
        [Tooltip("Acceleration (m/s^2) at point-blank range, for each tesla, on an object of 'Reference Mass'. " +
                 "Note: to start moving, a body on the ground needs about 6 m/s^2 (friction), whatever its mass.")]
        [SerializeField] private float accelerationPerTesla = 40f;
        [SerializeField] private float referenceMass = 1f;
        [Tooltip("0 = every object is pulled equally, whatever its mass. 1 = realistic force: a heavy object barely moves. " +
                 "0.5 = light objects fly, a 20 kg crate slides, 600 kg stays put.")]
        [Range(0f, 1f)]
        [SerializeField] private float massInfluence = 0.5f;
        [Tooltip("Fraction of the pull that is still felt at the very edge of the reach (1 = no fade). " +
                 "Without it, objects near the edge would never overcome friction.")]
        [Range(0f, 1f)]
        [SerializeField] private float edgeStrength = 0.3f;
        [Tooltip("Hard cap on the pull (m/s^2), so very light objects are not shot like bullets.")]
        [SerializeField] private float maxAcceleration = 60f;
        [Tooltip("Objects closer than this (meters) are not pulled any more, to avoid jitter on contact.")]
        [SerializeField] private float stopDistance = 0.6f;
        [SerializeField] private LayerMask attractionLayers = ~0;

        [Header("Heavy metal (anvils)")]
        [Tooltip("A field of at least this strength (tesla) drags heavy metal too, instead of losing to friction.")]
        [SerializeField, Min(0f)] private float heavyPullField = 1f;
        [Tooltip("Metal heavier than this (kg) gets no help: it stays put.")]
        [SerializeField, Min(0f)] private float heaviestDragged = 400f;
        [Tooltip("The least pull (m/s^2) a strong field gives to metal up to that mass. Friction on the ground takes about 6.")]
        [SerializeField, Min(0f)] private float heavyPullAcceleration = 11f;

        [Header("Contact")]
        [Tooltip("What reaches the magnet is held there instead of being pushed on: this is how fast (m/s^2) it is braked.")]
        [SerializeField, Min(0f)] private float holdBraking = 40f;

        [Header("Tint of a pasted magnetism (placeholder visual)")]
        [SerializeField] private Color magnetTint = new Color(0.72f, 0.6f, 1f, 1f);

        // Large: fences, trees and apples around a magnet must not crowd out the metal.
        private const float ContactGap = 0.03f;

        private readonly Collider[] buffer = new Collider[256];
        private readonly HashSet<Rigidbody> pulled = new HashSet<Rigidbody>();
        private ObjectTint tint;
        private Collider body;

        protected override void Awake()
        {
            base.Awake();
            tint = ObjectTint.For(gameObject);
            body = GetComponentInChildren<Collider>();
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (tint != null) tint.Clear(this);
        }

        protected override void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (type != AttributeType.Magnetism) return;

            // Only a PASTED magnetism is tinted: natural magnets keep their normal look.
            bool pastedMagnet = physObj.HasOverride(AttributeType.Magnetism) && newValue >= minimumField;
            if (pastedMagnet) tint.Set(this, magnetTint);
            else tint.Clear(this);
        }

        private void FixedUpdate()
        {
            float field = physObj.GetValue(AttributeType.Magnetism);
            if (field < minimumField) return;

            float radius = radiusPerTesla * field;
            // Pull toward the middle of the body, not toward the feet of an enemy (that would press objects into the ground).
            Vector3 center = body != null && body.enabled && !body.isTrigger ? body.bounds.center : transform.position;
            int count = Physics.OverlapSphereNonAlloc(center, radius, buffer, attractionLayers, QueryTriggerInteraction.Ignore);

            pulled.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider other = buffer[i];
                Rigidbody metal = other.attachedRigidbody;
                if (metal == null || metal.isKinematic) continue;    // only free bodies can be pulled
                if (other.transform.IsChildOf(transform)) continue;  // not ourselves
                if (!pulled.Add(metal)) continue;                    // one pull per body per physics step

                PhysicalObject target = other.GetComponentInParent<PhysicalObject>();
                if (target == null || target.GetMaterial() != MaterialTag.Metal) continue;   // only metal is attracted

                Vector3 toMagnet = center - metal.worldCenterOfMass;
                float distance = toMagnet.magnitude;
                if (distance < stopDistance) continue;

                // Already touching: no more pull (a heavy anvil would bulldoze a light enemy across the map). It holds on.
                if (Touches(other, center))
                {
                    Vector3 own = body.attachedRigidbody != null ? body.attachedRigidbody.linearVelocity : Vector3.zero;
                    metal.linearVelocity = Vector3.MoveTowards(metal.linearVelocity, own, holdBraking * Time.fixedDeltaTime);
                    continue;
                }

                // Stronger when close (never below edgeStrength) and weaker on heavy objects.
                float closeness = 1f - Mathf.Clamp01(distance / radius);
                float falloff = Mathf.Lerp(edgeStrength, 1f, closeness);
                float massFactor = Mathf.Pow(referenceMass / Mathf.Max(metal.mass, 0.01f), massInfluence);
                float acceleration = Mathf.Min(accelerationPerTesla * field * falloff * massFactor, maxAcceleration);
                if (field >= heavyPullField && metal.mass <= heaviestDragged) acceleration = Mathf.Max(acceleration, heavyPullAcceleration);

                // Acceleration mode ignores mass, which is already accounted for in massFactor.
                metal.AddForce(toMagnet / distance * acceleration, ForceMode.Acceleration);
            }
        }

        /// <summary>True if the collider is against the body of the magnet.</summary>
        private bool Touches(Collider other, Vector3 center)
        {
            if (body == null || !body.enabled || body.isTrigger) return false;
            Vector3 onOther = ClosestOn(other, center);
            Vector3 onSelf = ClosestOn(body, onOther);
            return (ClosestOn(other, onSelf) - onSelf).sqrMagnitude < ContactGap * ContactGap;
        }

        private static Vector3 ClosestOn(Collider collider, Vector3 point)
        {
            // ClosestPoint does not work on a concave mesh: its box is close enough.
            bool concave = collider is MeshCollider mesh && !mesh.convex;
            return concave ? collider.bounds.ClosestPoint(point) : collider.ClosestPoint(point);
        }

        /// <summary>Select the magnet in the Scene view to see how far it reaches (useful while tuning).</summary>
        private void OnDrawGizmosSelected()
        {
            PhysicalObject source = physObj != null ? physObj : GetComponent<PhysicalObject>();
            if (source == null) return;

            float field = source.GetValue(AttributeType.Magnetism);
            if (field < minimumField) return;

            Gizmos.color = magnetTint;
            Gizmos.DrawWireSphere(transform.position, radiusPerTesla * field);
        }
    }
}
