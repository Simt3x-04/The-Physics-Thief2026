using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Player;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Drives the race car in circles around the spot where it is placed, following the ground. If the front of the car
    /// runs into Gino it hurts him and throws him back. The circle is drawn in yellow in the Scene view.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ToyCarDriver : MovingProp
    {
        [Header("Circle")]
        [Tooltip("Radius of the circle, in meters. The placed position is its center.")]
        [SerializeField, Min(1f)] private float radius = 4f;
        [Tooltip("Drive clockwise (seen from above) instead of counter-clockwise.")]
        [SerializeField] private bool clockwise;
        [Tooltip("Turns the model so that its front faces the driving direction.")]
        [SerializeField] private float modelYawOffset = -90f;

        [Header("Running into Gino")]
        [SerializeField, Min(0f)] private float damage = 10f;
        [Tooltip("Speed (m/s) at which he is thrown back.")]
        [SerializeField, Min(0f)] private float knockbackSpeed = 10f;
        [Tooltip("Upward part of the throw (m/s).")]
        [SerializeField, Min(0f)] private float knockbackLift = 5f;
        [Tooltip("Seconds before it can hurt him again.")]
        [SerializeField, Min(0f)] private float hitCooldown = 1f;

        [Header("Motor sound")]
        [Tooltip("Full volume up to this distance, in meters. The clip and its volume are in the AudioLibrary (toy_car).")]
        [SerializeField, Min(0.1f)] private float soundNear = 2f;
        [Tooltip("Silent from this distance on, in meters.")]
        [SerializeField, Min(1f)] private float soundFar = 9f;

        private const float AxleDistance = 1.3f;    // from the middle of the car to its axles
        private const float HitMargin = 0.08f;      // Gino is hit just before the car touches him, never from inside it
        private const float MinHitSpeed = 1f;       // slower than this it only pushes
        private const float RoofTolerance = 0.3f;
        private const float MagnetGap = 0.8f;       // from its body to the middle of the magnet
        private const float SolidLift = 0.35f;      // bumps of the ground and low stones do not stop it

        private readonly Collider[] touched = new Collider[32];
        private BoxCollider box;
        private Vector3 center;
        private float heightAboveGround;
        private float angle;
        private Vector3 drag;       // how far a magnet has dragged it from its circle
        private float nextHitTime;
        private MotorSound motor;

        private float Direction => clockwise ? -1f : 1f;

        private void Start()
        {
            box = GetComponent<BoxCollider>();
            center = transform.position;
            heightAboveGround = center.y - GroundHeight(center, center.y);

            // Start at the point of the circle where the car already faces the way it was placed.
            Vector3 heading = transform.rotation * Quaternion.Euler(0f, -modelYawOffset, 0f) * Vector3.forward * Direction;
            angle = Mathf.Atan2(-heading.x, heading.z);
            GetPose(angle, out Vector3 position, out Quaternion rotation, out _);
            transform.SetPositionAndRotation(position, rotation);
            motor = new MotorSound(SfxKeys.ToyCar, transform, soundNear, soundFar);
        }

        private void Update() => motor.Update(!IsFrozen, Effort);

        private void FixedUpdate()
        {
            bool offRoute = Drag();
            Speed = Mathf.MoveTowards(Speed, offRoute ? 0f : TargetSpeed, acceleration * (offRoute ? 3f : 1f) * Time.fixedDeltaTime);

            float next = Mathf.Repeat(angle + Direction * Speed / radius * Time.fixedDeltaTime, Mathf.PI * 2f);
            GetPose(next, out Vector3 position, out Quaternion rotation, out Vector3 forward);

            // Gino is in the way: hit him, and wait until he is gone rather than drive through him.
            PlayerController player = Speed > 0f ? FindPlayerInFront(position, rotation, forward) : null;
            if (player != null)
            {
                SpinParts(0f);
                Hit(player, position, forward);
                return;
            }

            angle = next;
            Body.MovePosition(position);
            Body.MoveRotation(rotation);
            SpinParts(Speed);
        }

        /// <summary>
        /// A magnet drags it off its circle, up to the magnet or to the first solid thing in the way; afterwards it goes
        /// back. False when it is on its circle and can drive.
        /// </summary>
        private bool Drag()
        {
            GetPose(angle, out Vector3 position, out Quaternion rotation, out _);
            Vector3 wanted = Vector3.zero;
            if (IsDragged)
            {
                Vector3 gap = MagnetCenter - box.ClosestPoint(MagnetCenter);
                gap.y = 0f;
                if (gap.magnitude <= MagnetGap) wanted = drag;     // there: whichever side it arrived with
                else
                {
                    wanted = MagnetCenter - (position - drag);
                    wanted.y = 0f;
                }
            }
            else if (IsFrozen) return drag != Vector3.zero;

            Vector3 toWanted = wanted - drag;
            if (toWanted == Vector3.zero)
            {
                DragStep(false);
                return IsDragged || drag != Vector3.zero;
            }

            Vector3 step = Vector3.ClampMagnitude(toWanted, DragStep(true));
            Vector3 way = toWanted.normalized;
            bool blocked = FindPlayerInFront(position + step, rotation, way) != null || IsDragged && IsSolidAhead(position + step, rotation, way);
            if (blocked) DragStep(false);
            else drag += step;
            return true;
        }

        /// <summary>Houses, trees, fences: what is loose is pushed aside instead.</summary>
        private bool IsSolidAhead(Vector3 position, Quaternion rotation, Vector3 way)
        {
            position += Vector3.up * SolidLift;
            Vector3 middle = position + rotation * Vector3.Scale(box.center, transform.lossyScale);
            Vector3 half = Vector3.Scale(box.size, transform.lossyScale) * 0.5f;
            int count = Physics.OverlapBoxNonAlloc(middle, half, touched, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider other = touched[i];
                if (other is TerrainCollider || other.attachedRigidbody != null || other is CharacterController) continue;
                // Only what pushes it back: it must be able to leave something that it already touches.
                if (Physics.ComputePenetration(box, position, rotation, other, other.transform.position, other.transform.rotation,
                                               out Vector3 push, out _) && Vector3.Dot(push, way) < -0.1f) return true;
            }
            return false;
        }

        private void GetPose(float a, out Vector3 position, out Quaternion rotation, out Vector3 forward)
        {
            position = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius + drag;
            forward = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * Direction;
            position.y = GroundHeight(position, center.y - heightAboveGround) + heightAboveGround;

            // Tilt with the slope under the axles and across the car.
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 along = OnGround(position + forward * AxleDistance) - OnGround(position - forward * AxleDistance);
            Vector3 across = OnGround(position + side) - OnGround(position - side);
            rotation = Quaternion.LookRotation(along, Vector3.Cross(along, across)) * Quaternion.Euler(0f, modelYawOffset, 0f);
        }

        private Vector3 OnGround(Vector3 point)
        {
            point.y = GroundHeight(point, center.y - heightAboveGround);
            return point;
        }

        private PlayerController FindPlayerInFront(Vector3 position, Quaternion rotation, Vector3 forward)
        {
            Vector3 scale = transform.lossyScale;
            Vector3 middle = position + rotation * Vector3.Scale(box.center, scale);
            Vector3 half = Vector3.Scale(box.size, scale) * 0.5f + Vector3.one * HitMargin;
            int count = Physics.OverlapBoxNonAlloc(middle, half, touched, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                PlayerController player = touched[i].GetComponentInParent<PlayerController>();
                if (player == null) continue;

                Vector3 toPlayer = player.transform.position - position;
                bool onRoof = toPlayer.y > box.size.y * scale.y - RoofTolerance;
                if (!onRoof && Vector3.Dot(toPlayer, forward) > 0f) return player;   // the back of the car only pushes
            }
            return null;
        }

        private void Hit(PlayerController player, Vector3 position, Vector3 forward)
        {
            if (Speed < MinHitSpeed || Time.time < nextHitTime) return;
            nextHitTime = Time.time + hitCooldown;

            // Forward, and a little toward the side he is on: out of the way of the car.
            Vector3 toPlayer = player.transform.position - position;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 direction = (forward + side * Mathf.Clamp(Vector3.Dot(toPlayer, side), -1f, 1f) * 0.6f).normalized;

            player.TakeDamage(damage);
            player.Knockback(direction * knockbackSpeed + Vector3.up * knockbackLift);
            Speed *= 0.4f;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 c = Application.isPlaying ? center : transform.position;
            Gizmos.color = Color.yellow;
            const int segments = 48;
            Vector3 previous = c + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                Vector3 point = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
        }
    }
}
