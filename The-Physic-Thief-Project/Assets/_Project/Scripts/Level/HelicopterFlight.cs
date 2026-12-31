using UnityEngine;
using PhysicsThief.Audio;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Takes off from where the helicopter is placed and wanders over the whole map from one random point to the next, always
    /// at the same height above the ground so that the scanner can reach it. A route is only taken if nothing solid (houses,
    /// trees, the invisible walls around the map) is in the way. The roaming area is drawn in yellow in the Scene view.
    /// </summary>
    public class HelicopterFlight : MovingProp
    {
        [Header("Flight")]
        [Tooltip("Height above the ground, in meters. The scanner reaches 15 m: higher up it can only be scanned from closer.")]
        [SerializeField, Min(1f)] private float flightHeight = 5f;
        [Tooltip("How far from the placed position it can go, in meters. Solid things and the map walls stop it earlier.")]
        [SerializeField, Min(5f)] private float roamRadius = 60f;
        [Tooltip("Free space it keeps around itself, in meters.")]
        [SerializeField, Min(0.5f)] private float clearance = 4f;
        [SerializeField, Min(0.1f)] private float climbSpeed = 2f;

        [Header("Look")]
        [Tooltip("How fast it turns, in degrees per second.")]
        [SerializeField, Min(1f)] private float turnSpeed = 90f;
        [Tooltip("How much it leans forward at its normal speed, in degrees.")]
        [SerializeField] private float forwardLean = 8f;
        [Tooltip("How much it leans into a turn, in degrees.")]
        [SerializeField] private float turnLean = 12f;

        [Header("Motor sound")]
        [Tooltip("Full volume up to this distance, in meters. The clip and its volume are in the AudioLibrary (helicopter).")]
        [SerializeField, Min(0.1f)] private float soundNear = 5f;
        [Tooltip("Silent from this distance on, in meters.")]
        [SerializeField, Min(1f)] private float soundFar = 18f;

        private const int RouteAttempts = 12;
        private const float ShortestRoute = 4f;
        private const float RouteEndMargin = 1f;    // room to turn around where a route stops in front of something
        private const float ArrivalDistance = 0.6f;
        private const float ArrivalSpeed = 1.5f;
        private const float LookAhead = 5f;         // it starts to climb this far before a rise of the ground
        private const float LeanSpeed = 30f;
        private const float RotorSpeed = 50f;           // rim of the rotor, in m/s: much faster than it flies

        private readonly RaycastHit[] hits = new RaycastHit[64];
        private Vector3 home;
        private float homeGround;
        private Vector3 position;
        private Vector3 velocity;       // horizontal
        private Vector3 waypoint;
        private Vector3 lastWaypoint;
        private readonly Vector3[] visited = new Vector3[8];    // the latest waypoints
        private int visitCount;
        private float yaw;
        private float lean;
        private float bank;
        private bool wasDragged;
        private MotorSound motor;

        private void Start()
        {
            home = position = lastWaypoint = waypoint = transform.position;
            homeGround = GroundHeight(home, home.y);
            yaw = transform.eulerAngles.y;
            ChooseWaypoint();
            motor = new MotorSound(SfxKeys.Helicopter, transform, soundNear, soundFar);
        }

        // The rotor also turns while it hovers: only the cold stops it.
        private void Update() => motor.Update(!IsFrozen, Effort);

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            if (IsDragged)
            {
                FollowMagnet(dt);
                return;
            }
            if (wasDragged)
            {
                wasDragged = false;     // free again: it climbs and picks a new route from here
                velocity = Vector3.zero;
                DragStep(false);
                ChooseWaypoint();
            }

            // Where to: slow down near the waypoint, then pick the next one.
            Vector3 toWaypoint = Flat(waypoint - position);
            if (toWaypoint.magnitude < ArrivalDistance)
            {
                ChooseWaypoint();
                toWaypoint = Flat(waypoint - position);
            }
            float distance = toWaypoint.magnitude;
            float braking = Mathf.Max(ArrivalSpeed, Mathf.Sqrt(1.6f * acceleration * distance));
            float airborne = Mathf.InverseLerp(0.4f, 0.8f, (position.y - homeGround) / flightHeight);   // take off first
            float wanted = Mathf.Min(TargetSpeed * airborne, braking);
            Vector3 heading = distance > 0.01f ? toWaypoint / distance : Vector3.zero;

            velocity = Vector3.MoveTowards(velocity, heading * wanted, acceleration * dt);
            Speed = velocity.magnitude;
            position += velocity * dt;
            if (!IsFrozen) position.y = Mathf.MoveTowards(position.y, FlightLevel(position), climbSpeed * dt);

            // Face the way it goes, nose down with the speed, leaning into the turns.
            float turn = 0f;
            if (wanted > 0f && distance > ArrivalDistance)
            {
                float before = yaw;
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg, turnSpeed * dt);
                turn = Mathf.DeltaAngle(before, yaw) / (turnSpeed * dt);
            }
            lean = Mathf.MoveTowards(lean, forwardLean * Mathf.Min(1.5f, Speed / 5f), LeanSpeed * dt);
            bank = Mathf.MoveTowards(bank, -turnLean * turn, LeanSpeed * dt);

            Body.MovePosition(position);
            Body.MoveRotation(Quaternion.Euler(lean, yaw, bank));
            SpinParts(IsFrozen ? 0f : RotorSpeed * VelocityFactor);
        }

        private const float AboveMagnet = 2f;       // a magnet pulls it down to this height above it
        private const float DraggedClearance = 1.2f;

        /// <summary>The rotor goes on turning, in vain: it is dragged down over the magnet, unless something solid is in the way.</summary>
        private void FollowMagnet(float dt)
        {
            wasDragged = true;
            Vector3 toMagnet = MagnetCenter + Vector3.up * AboveMagnet - position;
            float distance = toMagnet.magnitude;
            Vector3 way = distance > 0.01f ? toMagnet / distance : Vector3.zero;

            float step = Mathf.Min(DragStep(distance > 0.05f), distance);
            if (step > 0f && IsSolidAhead(way, step)) step = DragStep(false);
            position += way * step;
            Speed = step / dt;

            // It shakes while it is held.
            lean = Mathf.MoveTowards(lean, 6f * Mathf.Sin(Time.time * 9f), LeanSpeed * 2f * dt);
            bank = Mathf.MoveTowards(bank, 8f * Mathf.Sin(Time.time * 7f + 1f), LeanSpeed * 2f * dt);
            Body.MovePosition(position);
            Body.MoveRotation(Quaternion.Euler(lean, yaw, bank));
        }

        private bool IsSolidAhead(Vector3 way, float step)
        {
            int count = Physics.SphereCastNonAlloc(position + Vector3.up * 0.8f, DraggedClearance, way, hits, step + 0.3f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider other = hits[i].collider;
                if (other is TerrainCollider || other is CharacterController || other.attachedRigidbody != null) continue;
                if (hits[i].distance > 0f) return true;     // 0 = it is already touching it: let it leave
            }
            return false;
        }

        /// <summary>
        /// Height to fly at over this point. The ground ahead counts too, and dips lower than the take-off point (the
        /// pond) do not.
        /// </summary>
        private float FlightLevel(Vector3 point)
        {
            Vector3 ahead = velocity.sqrMagnitude > 0.01f ? velocity.normalized * LookAhead : Vector3.zero;
            float ground = Mathf.Max(homeGround, GroundHeight(point, homeGround), GroundHeight(point + ahead, homeGround));
            return ground + flightHeight;
        }

        /// <summary>Of a few random free routes, the one that ends farthest from where it has been lately.</summary>
        private void ChooseWaypoint()
        {
            visited[visitCount++ % visited.Length] = position;

            Vector3 best = lastWaypoint;    // nothing free: go back the way it came
            float bestDistance = 0f;
            for (int i = 0; i < RouteAttempts; i++)
            {
                Vector2 random = Random.insideUnitCircle * roamRadius;
                Vector3 route = Flat(home + new Vector3(random.x, 0f, random.y) - position);
                float length = FreeDistance(route);
                if (length < ShortestRoute) continue;

                Vector3 end = position + route.normalized * length;
                float distance = DistanceFromVisited(end);
                if (distance <= bestDistance) continue;

                bestDistance = distance;
                best = end;
            }
            lastWaypoint = position;
            waypoint = best;
        }

        private float DistanceFromVisited(Vector3 point)
        {
            float nearest = float.MaxValue;
            for (int i = 0; i < Mathf.Min(visitCount, visited.Length); i++)
                nearest = Mathf.Min(nearest, Flat(point - visited[i]).magnitude);
            return nearest;
        }

        /// <summary>How far it can go along the route before something solid gets too close (at most its whole length).</summary>
        private float FreeDistance(Vector3 route)
        {
            Vector3 middle = Vector3.up * 0.8f;     // of the body, above the skids
            Vector3 from = position, to = position + route;
            from.y = Mathf.Max(homeGround, GroundHeight(from, homeGround)) + flightHeight;
            to.y = Mathf.Max(homeGround, GroundHeight(to, homeGround)) + flightHeight;
            Vector3 path = to - from;
            float free = path.magnitude;

            // Triggers count: the blades of the windmill have no other collider.
            int count = Physics.SphereCastNonAlloc(from + middle, clearance, path.normalized, hits, free, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider other = hits[i].collider;
                // The ground is handled by the flight level; what moves (barrels, enemies, birds, Gino) will not be there later.
                if (other is TerrainCollider || other is CharacterController || other.attachedRigidbody != null) continue;
                free = Mathf.Min(free, hits[i].distance - RouteEndMargin);
            }
            return free;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private void OnDrawGizmosSelected()
        {
            Vector3 c = Application.isPlaying ? home : transform.position;
            Gizmos.color = Color.yellow;
            const int segments = 64;
            Vector3 previous = c + new Vector3(roamRadius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                Vector3 point = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * roamRadius;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
            if (Application.isPlaying) Gizmos.DrawLine(transform.position, waypoint);
        }
    }
}
