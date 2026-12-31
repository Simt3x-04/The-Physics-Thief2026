using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Properties;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Base of the props that travel around by themselves (toy car, helicopter, biplane). The Velocity that the scanner shows and
    /// copies stays the one set on the PhysicalObject (35, 50 and 70 m/s): really moving that fast they could not be aimed at,
    /// so they travel at 'cruiseSpeed' instead. A pasted Velocity speeds them up or slows them down in proportion, a
    /// freezing temperature stops them. While they move the scanner holds on to them, as it does with the birds.
    /// </summary>
    [RequireComponent(typeof(PhysicalObject))]
    public abstract class MovingProp : MonoBehaviour, ISlipperyScanTarget
    {
        [Header("Speed")]
        [Tooltip("Travelling speed (m/s) with the object's own Velocity.")]
        [SerializeField, Min(0f)] private float cruiseSpeed = 5f;
        [Tooltip("Fastest it can travel (m/s), whatever Velocity is pasted on it.")]
        [SerializeField, Min(0f)] private float maxSpeed = 12f;
        [Tooltip("How quickly it gains and loses speed (m/s per second).")]
        [SerializeField, Min(0.1f)] protected float acceleration = 4f;
        [Tooltip("A pasted temperature of at most this freezes it in place.")]
        [SerializeField] private float freezeTemperature = 0f;

        private PhysicalObject physObj;
        private Terrain terrain;
        private SpinningPart[] spinningParts;

        protected Rigidbody Body { get; private set; }

        /// <summary>Current travelling speed, in m/s.</summary>
        public float Speed { get; protected set; }

        /// <summary>Hard to keep under the crosshair only while it moves.</summary>
        public bool IsSlippery => Speed > 0.5f;

        /// <summary>Current speed compared with its own: 1 = as usual, 0 = still.</summary>
        protected float Effort => cruiseSpeed > 0f ? Speed / cruiseSpeed : 0f;

        protected bool IsFrozen =>
            physObj.HasOverride(AttributeType.Temperature) && physObj.GetValue(AttributeType.Temperature) <= freezeTemperature;

        /// <summary>The speed it should travel at right now, with the properties it has.</summary>
        protected float TargetSpeed
        {
            get
            {
                if (IsFrozen) return 0f;
                float own = physObj.GetBaseValue(AttributeType.Velocity);
                float factor = own > 0f ? Mathf.Max(0f, physObj.GetValue(AttributeType.Velocity)) / own : 1f;
                return Mathf.Min(cruiseSpeed * factor, maxSpeed);
            }
        }

        protected virtual void Awake()
        {
            physObj = GetComponent<PhysicalObject>();
            spinningParts = GetComponentsInChildren<SpinningPart>();

            // Kinematic: this script moves it, and it pushes aside the loose objects it runs into.
            Body = GetComponent<Rigidbody>();
            if (Body == null) Body = gameObject.AddComponent<Rigidbody>();
            Body.isKinematic = true;
            Body.interpolation = RigidbodyInterpolation.Interpolate;
        }

        /// <summary>World height of the terrain at this point, or 'fallback' in a scene without terrain.</summary>
        protected float GroundHeight(Vector3 point, float fallback)
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            return terrain != null ? terrain.SampleHeight(point) + terrain.transform.position.y : fallback;
        }

        /// <summary>
        /// Rim speed (m/s) of the wheels or of the rotor. Negative = the speed given by the Velocity of the object.
        /// </summary>
        protected void SpinParts(float rimSpeed)
        {
            float own = physObj.GetValue(AttributeType.Velocity);
            float scale = rimSpeed < 0f ? 1f : own > 0f ? rimSpeed / own : 0f;
            foreach (SpinningPart part in spinningParts) part.SpeedScale = scale;
        }
    }
}
