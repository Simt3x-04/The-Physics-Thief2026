using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Properties;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Lets the pasted properties act on a bird that flies with BirdFlight (GDD 3.2). While it flies, the scanner reads
    /// its flying speed as Velocity. A pasted velocity throws it, a heavy pasted mass or a freezing temperature makes it
    /// drop: physics takes over. When the paste ends it flies back to where it left its circle and goes on.
    /// </summary>
    [RequireComponent(typeof(BirdFlight), typeof(PhysicalObject), typeof(Rigidbody))]
    [DefaultExecutionOrder(-50)]   // it must hear of a paste before the RigidbodyReactor, which needs a free body
    public class BirdPhysics : MonoBehaviour, ISlipperyScanTarget
    {
        [Tooltip("A pasted mass of at least this much (kg) is too heavy for its wings.")]
        [SerializeField, Min(0f)] private float groundedMass = 50f;
        [Tooltip("A pasted temperature of at most this freezes the bird, which drops.")]
        [SerializeField] private float freezeTemperature = 0f;
        [Tooltip("Speed (m/s) at which it flies back to its circle.")]
        [SerializeField, Min(0.1f)] private float returnSpeed = 5f;

        private enum Mode { Flying, Dropped, Returning }

        private BirdFlight flight;
        private PhysicalObject physObj;
        private Rigidbody body;
        private Mode mode = Mode.Flying;
        private Vector3 leftPosition;
        private Quaternion leftRotation;

        public bool IsFlying => mode == Mode.Flying;

        /// <summary>In the air it is hard to keep under the crosshair; once dropped it is an ordinary object.</summary>
        public bool IsSlippery => mode != Mode.Dropped;

        private void Awake()
        {
            flight = GetComponent<BirdFlight>();
            physObj = GetComponent<PhysicalObject>();
            body = GetComponent<Rigidbody>();
            body.isKinematic = true;   // BirdFlight moves the bird
            physObj.LiveVelocity = CurrentSpeed;
        }

        private void OnEnable() => physObj.OnPropertyValueChanged += HandlePropertyChange;

        private void OnDisable() => physObj.OnPropertyValueChanged -= HandlePropertyChange;

        private float CurrentSpeed()
        {
            float speed = mode == Mode.Dropped ? body.linearVelocity.magnitude : mode == Mode.Returning ? returnSpeed : flight.Speed;
            return Mathf.Round(speed * 10f) / 10f;
        }

        private bool CannotFly =>
            physObj.HasOverride(AttributeType.Velocity)
            || (physObj.HasOverride(AttributeType.Mass) && physObj.GetValue(AttributeType.Mass) >= groundedMass)
            || (physObj.HasOverride(AttributeType.Temperature) && physObj.GetValue(AttributeType.Temperature) <= freezeTemperature);

        private void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (CannotFly) Drop();
            else if (mode == Mode.Dropped) FlyBack();
        }

        private void Drop()
        {
            if (mode == Mode.Dropped) return;
            if (mode == Mode.Flying)
            {
                leftPosition = transform.position;
                leftRotation = transform.rotation;
            }
            mode = Mode.Dropped;
            flight.enabled = false;
            body.isKinematic = false;
            body.useGravity = true;
        }

        private void FlyBack()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            mode = Mode.Returning;
        }

        private void Update()
        {
            if (mode != Mode.Returning) return;

            transform.position = Vector3.MoveTowards(transform.position, leftPosition, returnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, leftRotation, 180f * Time.deltaTime);
            if ((transform.position - leftPosition).sqrMagnitude > 0.0001f) return;

            // BirdFlight kept its angle while it was off: it resumes exactly from here.
            mode = Mode.Flying;
            flight.enabled = true;
        }
    }
}
