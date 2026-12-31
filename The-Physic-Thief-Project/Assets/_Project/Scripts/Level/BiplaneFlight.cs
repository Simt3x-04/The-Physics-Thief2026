using UnityEngine;
using PhysicsThief.Audio;

namespace PhysicsThief.Level
{
    /// <summary>
    /// The old biplane that crosses the sky now and then (see BiplaneSpawner). It comes from far away, swoops low enough for
    /// the scanner over the point it was sent to, climbs away and disappears. It has the highest Velocity of the game
    /// (20 m/s), leaves a trail of smoke and is heard long before it arrives.
    /// </summary>
    public class BiplaneFlight : MovingProp
    {
        [Header("Course")]
        [Tooltip("Meters before the pass point where it appears, and after it where it disappears.")]
        [SerializeField, Min(50f)] private float farDistance = 240f;
        [Tooltip("It stays low for this many meters before and after the pass point.")]
        [SerializeField, Min(0f)] private float lowDistance = 15f;
        [Tooltip("How much higher it flies when it is far away, in meters.")]
        [SerializeField, Min(0f)] private float climb = 28f;
        [Tooltip("Meters it takes to come down, and to climb again.")]
        [SerializeField, Min(1f)] private float climbDistance = 110f;
        [Tooltip("How much it rocks from side to side, in degrees.")]
        [SerializeField, Min(0f)] private float rocking = 6f;

        [Header("Propeller")]
        [Tooltip("Name of the part of the model that turns around its forward axis.")]
        [SerializeField] private string propellerName = "Propeller";
        [Tooltip("Turns per second.")]
        [SerializeField, Min(0f)] private float propellerSpeed = 11f;

        [Header("Engine sound")]
        [Tooltip("Full volume up to this distance, in meters. The clip and its volume are in the AudioLibrary (plane_engine).")]
        [SerializeField, Min(0.1f)] private float soundNear = 12f;
        [Tooltip("Silent from this distance on, in meters.")]
        [SerializeField, Min(1f)] private float soundFar = 160f;

        [Header("Smoke")]
        [Tooltip("Where the smoke comes out, from the middle of the plane.")]
        [SerializeField] private Vector3 smokePoint = new Vector3(0f, -0.1f, -2.4f);

        private const float PitchPerSpeed = 0.008f;     // a stronger Doppler effect than the real one, which is hardly heard
        private const float StallPitch = 0.75f;
        private const float EngineFade = 1.5f;          // seconds to stop and start

        private Vector3 passPoint;
        private Vector3 direction = Vector3.forward;
        private float travelled;        // along the course: 0 at the pass point
        private float cruise;
        private float flightTime;
        private Transform propeller;
        private AudioSource engine;
        private float engineVolume;
        private float engineLevel = 1f;
        private Transform listener;

        public float FarDistance => farDistance;

        /// <summary>
        /// Point of a course, 'along' meters after the pass point (negative = before). Also used on the prefab, to look
        /// for a free course before the plane exists.
        /// </summary>
        public Vector3 CoursePoint(Vector3 pass, Vector3 heading, float along)
        {
            float far = Mathf.Clamp01((Mathf.Abs(along) - lowDistance) / climbDistance);
            return pass + heading * along + Vector3.up * (climb * far * far * (3f - 2f * far));
        }

        public Quaternion CourseRotation(Vector3 pass, Vector3 heading, float along)
        {
            return Quaternion.LookRotation(CoursePoint(pass, heading, along + 0.5f) - CoursePoint(pass, heading, along - 0.5f));
        }

        /// <summary>Sends it over 'pass' (world position) along 'heading' (horizontal, length 1). Call it right after creating it.</summary>
        public void Launch(Vector3 pass, Vector3 heading)
        {
            passPoint = pass;
            direction = heading;
            travelled = -farDistance;
        }

        private void Start()
        {
            Speed = cruise = TargetSpeed;   // already flying
            foreach (Transform part in GetComponentsInChildren<Transform>())
                if (part.name == propellerName) propeller = part;

            engine = AudioManager.AttachLoop(SfxKeys.PlaneEngine, transform, soundNear, soundFar);
            if (engine != null) engineVolume = engine.volume;
            SmokeTrail.Follow(transform, smokePoint);
        }

        private void FixedUpdate()
        {
            Speed = Mathf.MoveTowards(Speed, TargetSpeed, acceleration * Time.fixedDeltaTime);
            travelled += Speed * Time.fixedDeltaTime;
            if (travelled > farDistance)
            {
                Destroy(gameObject);
                return;
            }

            if (!IsFrozen) flightTime += Time.fixedDeltaTime;
            Body.MovePosition(CoursePoint(passPoint, direction, travelled));
            Body.MoveRotation(CourseRotation(passPoint, direction, travelled)
                              * Quaternion.Euler(0f, 0f, Mathf.Sin(flightTime * 1.1f) * rocking));
        }

        private void Update()
        {
            // The engine stops while the plane is frozen.
            engineLevel = Mathf.MoveTowards(engineLevel, IsFrozen ? 0f : 1f, Time.deltaTime / EngineFade);
            if (propeller != null) propeller.Rotate(0f, 0f, propellerSpeed * 360f * engineLevel * Time.deltaTime, Space.Self);
            UpdateSound();
        }

        private void UpdateSound()
        {
            if (engine == null) return;

            // Pause, death and menus stop the game time, not the sounds.
            bool paused = Time.timeScale <= 0f;
            if (paused && engine.isPlaying) engine.Pause();
            else if (!paused && !engine.isPlaying) engine.UnPause();
            if (paused) return;

            if (listener == null && Camera.main != null) listener = Camera.main.transform;
            float approach = listener == null ? 0f
                : Vector3.Dot(transform.forward, (listener.position - transform.position).normalized) * Speed;
            float effort = cruise > 0f ? Mathf.Clamp(0.85f + 0.15f * Speed / cruise, StallPitch, 1.2f) : 1f;
            engine.pitch = effort * (1f + approach * PitchPerSpeed) * Mathf.Lerp(StallPitch, 1f, engineLevel);
            engine.volume = engineVolume * engineLevel;
        }
    }
}
