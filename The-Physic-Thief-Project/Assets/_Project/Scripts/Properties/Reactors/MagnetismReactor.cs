using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Abilities;

namespace PhysicsThief.Properties.Reactors
{
    /// <summary>
    /// Something that reacts to a magnet in its own way instead of just being pulled: the beetle loses its armor, the toy
    /// car and the helicopter are dragged away from their route.
    /// </summary>
    public interface IMagnetizable
    {
        /// <summary>Called at every physics step while it is within reach of a magnet. 'center' is the middle of the magnet.</summary>
        void FeelMagnet(Transform magnet, Vector3 center, bool isPasted);
    }

    /// <summary>
    /// Magnetism (GDD 3.2): an object with enough magnetism pulls nearby METAL objects (MaterialTag.Metal) towards itself.
    /// It uses the CURRENT value, base or pasted: a natural magnet (the Magnet, the Asteroid) always attracts, and a
    /// pasted magnetism turns any object into a magnet until it expires. A PASTED one is stronger: it reaches twice as far,
    /// drags the heaviest metal too (safe, bell, cannon), and tears light props that stand still (shield, fan) off their place.
    /// The mass of what is pulled matters, so Mass and Magnetism combine: light objects fly to the magnet, a crate
    /// slides, a cannon crawls (see 'Mass Influence', 'Heavy metal' and 'Pull speed'). Gates, walls and the train stay put.
    /// Whatever reacts in its own way (the armor of the beetle, the toy car) is an IMagnetizable on the same object.
    /// </summary>
    public class MagnetismReactor : ReactorBase
    {
        [Header("Field (GDD 3.2: 0 none, 1 moderate, 2 strong)")]
        [Tooltip("Below this magnetism (in tesla) the object attracts nothing: a fridge (0.3 T) is too weak.")]
        [SerializeField] private float minimumField = 0.5f;
        [Tooltip("Reach in meters for each tesla: 1 T pulls up to this far, 2 T twice as far.")]
        [SerializeField] private float radiusPerTesla = 5f;
        [Tooltip("The same for a PASTED magnetism: 1 T pulls up to this far, 2 T twice as far.")]
        [SerializeField, Min(0f)] private float pastedRadiusPerTesla = 10f;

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
        [Tooltip("The same for a PASTED magnetism.")]
        [SerializeField, Min(0f)] private float pastedHeaviestDragged = 1000f;
        [Tooltip("The least pull (m/s^2) a strong field gives to metal up to that mass. Friction on the ground takes about 6.")]
        [SerializeField, Min(0f)] private float heavyPullAcceleration = 11f;

        [Header("Pull speed")]
        [Tooltip("Fastest (m/s) that metal of 1 kg is pulled...")]
        [SerializeField, Min(0.1f)] private float lightPullSpeed = 14f;
        [Tooltip("...and metal of 1000 kg. In between it depends on the mass.")]
        [SerializeField, Min(0.1f)] private float heavyPullSpeed = 4f;

        [Header("Props that stand still (no Rigidbody)")]
        [Tooltip("A pasted magnetism tears metal up to this mass (kg) off its place: from then on it is a loose object.")]
        [SerializeField, Min(0f)] private float heaviestTornOff = 20f;

        [Header("Contact")]
        [Tooltip("What reaches the magnet is held there instead of being pushed on: this is how fast (m/s^2) it is braked.")]
        [SerializeField, Min(0f)] private float holdBraking = 40f;

        [Header("Tint of a pasted magnetism (placeholder visual)")]
        [SerializeField] private Color magnetTint = new Color(0.72f, 0.6f, 1f, 1f);

        private const float ContactGap = 0.03f;

        // Every object that may be metal or magnetizable. Going through them is cheaper than asking the physics for all the
        // colliders around, and nothing is left out in a crowded place.
        private static readonly List<MagnetismReactor> everything = new List<MagnetismReactor>();

        private IMagnetizable magnetizable;
        private Rigidbody ownBody;
        private ObjectTint tint;
        private Collider body;
        private MagnetFieldVisual fieldVisual;

        protected override void Awake()
        {
            base.Awake();
            tint = ObjectTint.For(gameObject);
            body = GetComponentInChildren<Collider>();
            magnetizable = GetComponent<IMagnetizable>();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            everything.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            everything.Remove(this);
            if (tint != null) tint.Clear(this);
            HideField();
        }

        private void HideField()
        {
            if (fieldVisual != null) fieldVisual.End();
            fieldVisual = null;
        }

        protected override void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (type != AttributeType.Magnetism) return;

            // Only a PASTED magnetism is seen (tint and field): natural magnets keep their normal look.
            bool pastedMagnet = physObj.HasOverride(AttributeType.Magnetism) && newValue >= minimumField;
            HideField();
            if (pastedMagnet)
            {
                tint.Set(this, magnetTint);
                fieldVisual = MagnetFieldVisual.Show(transform, body, pastedRadiusPerTesla * newValue);
            }
            else tint.Clear(this);
        }

        private void FixedUpdate()
        {
            float field = physObj.GetValue(AttributeType.Magnetism);
            if (field < minimumField) return;

            bool pasted = physObj.HasOverride(AttributeType.Magnetism);
            float radius = (pasted ? pastedRadiusPerTesla : radiusPerTesla) * field;
            // Pull toward the middle of the body, not toward the feet of an enemy (that would press objects into the ground).
            Vector3 center = body != null && body.enabled && !body.isTrigger ? body.bounds.center : transform.position;

            for (int i = everything.Count - 1; i >= 0; i--)
            {
                MagnetismReactor other = everything[i];
                if (other == this || other.transform.IsChildOf(transform)) continue;
                if ((attractionLayers.value & (1 << other.gameObject.layer)) == 0) continue;
                if (other.magnetizable == null && other.physObj.GetMaterial() != MaterialTag.Metal) continue;   // only metal is attracted
                if (!other.IsWithin(radius, center)) continue;

                if (other.magnetizable != null) other.magnetizable.FeelMagnet(transform, center, pasted);
                else Pull(other, center, radius, field, pasted);
            }
        }

        /// <summary>
        /// For the black hole, which pulls the loose objects by itself: what reacts to a magnet in its own way does it, and
        /// light metal that stands still comes off its place.
        /// </summary>
        public static void Attract(Vector3 center, float radius, Transform source)
        {
            for (int i = everything.Count - 1; i >= 0; i--)
            {
                MagnetismReactor other = everything[i];
                if (!other.IsWithin(radius, center)) continue;
                if (other.magnetizable != null) other.magnetizable.FeelMagnet(source, center, true);
                else if (other.physObj.GetMaterial() == MaterialTag.Metal) other.FreeBody(other.heaviestTornOff);
            }
        }

        private bool IsWithin(float radius, Vector3 center)
        {
            if (body != null && (!body.enabled || !body.gameObject.activeInHierarchy)) return false;   // broken or melted: not there
            Vector3 nearest = body != null ? ClosestOn(body, center) : transform.position;
            return (nearest - center).sqrMagnitude <= radius * radius;
        }

        private void Pull(MagnetismReactor other, Vector3 center, float radius, float field, bool pasted)
        {
            Rigidbody metal = other.FreeBody(pasted ? heaviestTornOff : 0f);
            if (metal == null || metal.isKinematic) return;    // only free bodies can be pulled

            Vector3 toMagnet = center - metal.worldCenterOfMass;
            float distance = toMagnet.magnitude;
            if (distance < stopDistance) return;
            Vector3 direction = toMagnet / distance;
            Vector3 own = body != null && body.attachedRigidbody != null ? body.attachedRigidbody.linearVelocity : Vector3.zero;

            // Already touching: no more pull (a heavy anvil would bulldoze a light enemy across the map). It holds on.
            if (other.body != null && Touches(other.body, center))
            {
                metal.linearVelocity = Vector3.MoveTowards(metal.linearVelocity, own, holdBraking * Time.fixedDeltaTime);
                return;
            }

            // Fast enough: from a long way off it would arrive like a bullet.
            float topSpeed = Mathf.Lerp(lightPullSpeed, heavyPullSpeed, Mathf.Log10(Mathf.Max(metal.mass, 1f)) / 3f);
            if (Vector3.Dot(metal.linearVelocity - own, direction) >= topSpeed) return;

            // Stronger when close (never below edgeStrength) and weaker on heavy objects.
            float closeness = 1f - Mathf.Clamp01(distance / radius);
            float falloff = Mathf.Lerp(edgeStrength, 1f, closeness);
            float massFactor = Mathf.Pow(referenceMass / Mathf.Max(metal.mass, 0.01f), massInfluence);
            float acceleration = Mathf.Min(accelerationPerTesla * field * falloff * massFactor, maxAcceleration);
            float heaviest = pasted ? pastedHeaviestDragged : heaviestDragged;
            if (field >= heavyPullField && metal.mass <= heaviest) acceleration = Mathf.Max(acceleration, heavyPullAcceleration);

            // Acceleration mode ignores mass, which is already accounted for in massFactor.
            metal.AddForce(direction * acceleration, ForceMode.Acceleration);
        }

        /// <summary>The Rigidbody of this object. A prop that stands still gets one if it weighs at most 'tearOffMass'.</summary>
        private Rigidbody FreeBody(float tearOffMass)
        {
            if (ownBody == null) ownBody = GetComponent<Rigidbody>();
            if (ownBody != null) return ownBody;

            if (physObj.GetValue(AttributeType.Mass) > tearOffMass) return null;
            if (body == null || body.isTrigger || body is MeshCollider mesh && !mesh.convex) return null;   // it could not move

            ownBody = gameObject.AddComponent<Rigidbody>();
            ownBody.interpolation = RigidbodyInterpolation.Interpolate;
            ownBody.mass = physObj.GetValue(AttributeType.Mass);
            // From now on it hurts like any loose object. Not the fan: its Velocity is the one of the blades, and the
            // reactor would send the whole fan off at that speed.
            if (physObj.GetBaseValue(AttributeType.Velocity) <= 0f) gameObject.AddComponent<RigidbodyReactor>();
            return ownBody;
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
            bool pasted = source.HasOverride(AttributeType.Magnetism);
            Gizmos.DrawWireSphere(transform.position, (pasted ? pastedRadiusPerTesla : radiusPerTesla) * field);
        }
    }
}
