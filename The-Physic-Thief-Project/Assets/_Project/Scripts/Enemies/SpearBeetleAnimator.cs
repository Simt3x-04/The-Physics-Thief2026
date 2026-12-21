using System;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Procedural animation of the Spear Beetle (its models have no bones).
    ///   Walk : waddles from side to side, always standing on the feet of one side.
    ///   Ram  : hops back leaning on its rear legs, then charges head down and hits with the horns.
    /// It decides only WHEN the horns hit: SpearBeetle applies the damage.
    /// It moves only the "Model" child, never the AI, the collider or the physics. The body is always lifted so that no
    /// foot goes under the ground, and the ram stops at the player instead of going through.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SpearBeetle))]
    public class SpearBeetleAnimator : MonoBehaviour
    {
        [Tooltip("The child that holds the model. Found automatically (named 'Model').")]
        [SerializeField] private Transform visual;

        [Header("Walk")]
        [Tooltip("Left + right steps per second at full speed.")]
        [SerializeField] private float stepsPerSecond = 4.4f;
        [SerializeField] private float swayAngle = 8f;
        [Tooltip("Degrees the head turns with every step.")]
        [SerializeField] private float swayTurn = 4f;
        [SerializeField] private float walkLean = 3f;

        [Header("Ram (seconds)")]
        [Tooltip("Leaning back: the time the player has to get away.")]
        [SerializeField] private float windupTime = 0.5f;
        [SerializeField] private float strikeTime = 0.13f;
        [SerializeField] private float recoverTime = 0.55f;

        [Header("Ram (pose)")]
        [SerializeField] private float windupLean = -17f;
        [SerializeField] private float strikeLean = 36f;
        [Tooltip("Meters it backs off before the ram.")]
        [SerializeField] private float windupBack = 0.45f;
        [Tooltip("Farthest it lunges when nobody is in the way (meters).")]
        [SerializeField] private float lunge = 0.35f;
        [Tooltip("The model stops this far from the center of the player.")]
        [SerializeField] private float playerRadius = 0.42f;

        // Shape of the two models, from the point on the ground under the center (y = up, z = forward), for scale 1 of the
        // "Model" child. Measured on the meshes, because they are not readable at runtime.
        // Front: the outline of the face and the horns seen from the side.
        private static readonly Vector3[] FrontArmored =
        {
            new Vector3(0f, 0.049f, 0.293f), new Vector3(0f, 0.142f, 0.295f), new Vector3(0f, 0.235f, 0.317f), new Vector3(0f, 0.328f, 0.358f),
            new Vector3(0f, 0.421f, 0.361f), new Vector3(0f, 0.514f, 0.358f), new Vector3(0f, 0.607f, 0.335f), new Vector3(0f, 0.700f, 0.319f),
            new Vector3(0f, 0.793f, 0.293f), new Vector3(0f, 0.887f, 0.256f), new Vector3(0f, 0.980f, 0.204f),
        };
        private static readonly Vector3[] FrontArmorless =
        {
            new Vector3(0f, 0.049f, 0.306f), new Vector3(0f, 0.142f, 0.354f), new Vector3(0f, 0.235f, 0.400f), new Vector3(0f, 0.328f, 0.440f),
            new Vector3(0f, 0.421f, 0.448f), new Vector3(0f, 0.514f, 0.438f), new Vector3(0f, 0.607f, 0.389f), new Vector3(0f, 0.700f, 0.339f),
            new Vector3(0f, 0.793f, 0.279f), new Vector3(0f, 0.887f, 0.218f), new Vector3(0f, 0.980f, 0.170f),
        };
        // Feet: the points that can touch the ground when the model leans.
        private static readonly Vector3[] FeetArmored =
        {
            new Vector3(0.025f, 0.013f, 0.280f), new Vector3(-0.006f, 0.005f, -0.332f), new Vector3(-0.306f, 0.001f, 0.013f), new Vector3(0.315f, 0.001f, -0.029f),
            new Vector3(-0.224f, 0.006f, 0.231f), new Vector3(0.242f, 0.002f, 0.195f), new Vector3(0.235f, 0.002f, -0.259f), new Vector3(-0.238f, 0.002f, -0.244f),
            new Vector3(0.021f, 0.001f, 0.243f), new Vector3(-0.206f, 0.010f, 0.247f), new Vector3(-0.001f, 0.000f, -0.308f), new Vector3(0.032f, 0.006f, 0.270f),
            new Vector3(-0.195f, 0.001f, 0.208f),
        };
        private static readonly Vector3[] FeetArmorless =
        {
            new Vector3(-0.054f, 0.017f, 0.293f), new Vector3(0.081f, 0.013f, -0.375f), new Vector3(-0.289f, 0.001f, 0.152f), new Vector3(0.317f, 0.005f, -0.191f),
            new Vector3(0.197f, 0.012f, 0.241f), new Vector3(-0.206f, 0.018f, -0.339f), new Vector3(0.160f, 0.011f, 0.261f), new Vector3(-0.265f, 0.000f, 0.181f),
            new Vector3(-0.307f, 0.012f, -0.139f), new Vector3(-0.064f, 0.009f, 0.279f), new Vector3(-0.180f, 0.018f, -0.358f),
        };

        private SpearBeetle beetle;
        private Rigidbody rb;
        private Vector3 ground;                 // point under the center of the body, in the space of the beetle
        private Vector3 restPos, restScale;     // restPos: from the ground point
        private Quaternion restRot;

        private float walk;                     // 0 = still, 1 = walking
        private float gait, breath;
        private float yieldBack;                // how far the body is held back so that it does not enter the player

        private float ramClock = -1f;           // seconds inside the ram, negative = not ramming
        private Action onHit;

        /// <summary>True for the whole ram, recovery included: the beetle must stand still.</summary>
        public bool IsRamming => ramClock >= 0f;
        /// <summary>True while it leans back: it can still turn toward the player.</summary>
        public bool IsWindingUp => ramClock >= 0f && ramClock < windupTime * 0.8f;
        public bool IsReady => visual != null && isActiveAndEnabled;

        private void Awake()
        {
            beetle = GetComponent<SpearBeetle>();
            rb = GetComponent<Rigidbody>();
            if (visual == null) visual = transform.Find("Model");
            if (visual == null)
            {
                Debug.LogWarning("[SpearBeetleAnimator] No 'Model' child: the beetle attacks without the animation.", this);
                enabled = false;
                return;
            }

            var capsule = GetComponent<CapsuleCollider>();
            ground = capsule != null ? capsule.center + Vector3.down * (capsule.height * 0.5f) : Vector3.zero;
            restPos = visual.localPosition - ground;
            restRot = visual.localRotation;
            restScale = visual.localScale;
            gait = UnityEngine.Random.value * Mathf.PI * 2f;
        }

        /// <summary>Starts a ram. 'hit' is called once, at the moment the horns arrive.</summary>
        public void Ram(Action hit)
        {
            ramClock = 0f;
            onHit = hit;
        }

        private void LateUpdate()
        {
            if (beetle.IsFrozen) { onHit = null; return; }          // stays in its pose, and the interrupted ram does not hurt
            if (beetle.IsDead || beetle.IsLaunched) onHit = null;

            float dt = Time.deltaTime;
            breath += dt;

            // --- walk ---
            Vector3 velocity = rb != null ? rb.linearVelocity : Vector3.zero;
            velocity.y = 0f;
            bool walking = !beetle.IsDead && !beetle.IsLaunched && !IsRamming;
            float pace = walking && beetle.Data != null ? Mathf.Clamp01(velocity.magnitude / Mathf.Max(0.1f, beetle.Data.MoveSpeed)) : 0f;
            walk = Mathf.Lerp(walk, pace, 1f - Mathf.Exp(-9f * dt));
            gait += dt * stepsPerSecond * Mathf.PI * Mathf.Lerp(0.5f, 1f, walk);

            float side = Mathf.Sin(gait);
            float roll = side * swayAngle * walk;
            float yaw = Mathf.Cos(gait) * swayTurn * walk;
            float pitch = walkLean * walk;
            float height = 1f + 0.012f * Mathf.Sin(breath * 2.4f) * (1f - walk);
            float forward = 0f, hop = 0f;

            // --- ram ---
            if (IsRamming)
            {
                ramClock += dt;
                RamPose(ramClock, out float lean, out forward, out hop, out float squash);
                pitch += lean;
                height *= squash;
                if (ramClock >= windupTime + strikeTime && onHit != null)
                {
                    Action hit = onHit;
                    onHit = null;
                    hit();
                }
                if (ramClock >= windupTime + strikeTime + recoverTime) ramClock = -1f;
            }

            Apply(pitch, yaw, roll, height, forward, hop, dt);
        }

        private void RamPose(float t, out float lean, out float forward, out float hop, out float squash)
        {
            hop = 0f;
            if (t < windupTime)
            {
                // Small hop back in the first part, then it holds the pose and crouches a little more
                float u = t / windupTime;
                float back = Smooth(Mathf.Clamp01(u / 0.65f));
                lean = windupLean * (0.9f * back + 0.1f * u);
                forward = -windupBack * (0.92f * back + 0.08f * u);
                hop = 0.07f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(u / 0.65f));
                squash = 1f - 0.07f * Smooth(Mathf.Clamp01((u - 0.45f) / 0.55f));
                return;
            }

            t -= windupTime;
            if (t < strikeTime)
            {
                float u = t / strikeTime;
                float e = u * u * (2f - u);        // accelerates until the hit
                lean = Mathf.Lerp(windupLean, strikeLean, e);
                forward = Mathf.Lerp(-windupBack, lunge, e);
                squash = Mathf.Lerp(0.93f, 1.04f, e);
                return;
            }

            // Bounces off, then settles
            float r = Mathf.Clamp01((t - strikeTime) / recoverTime);
            float shock = Mathf.Sin(Mathf.PI * Mathf.Clamp01(r / 0.3f));
            float home = Smooth(Mathf.Clamp01((r - 0.12f) / 0.88f));
            lean = Mathf.Lerp(strikeLean, 0f, home);
            forward = Mathf.Lerp(lunge, 0f, home);
            squash = Mathf.Lerp(1.04f, 1f, Mathf.Clamp01(r / 0.3f)) - 0.07f * shock;
        }

        // Turns and squashes the model around the ground point, then moves it so that it stands ON the ground
        // and IN FRONT of the player.
        private void Apply(float pitch, float yaw, float roll, float height, float forward, float hop, float dt)
        {
            Quaternion turn = Quaternion.Euler(pitch, yaw, -roll);
            float wide = 1f / Mathf.Sqrt(height);
            Vector3 scale = new Vector3(wide, height, wide);

            Vector3 size = restScale.y * scale;
            bool armor = !beetle.IsArmorShattered;

            float lowest = float.MaxValue;
            foreach (Vector3 foot in armor ? FeetArmored : FeetArmorless) lowest = Mathf.Min(lowest, (turn * Vector3.Scale(foot, size)).y);

            float room = RoomInFront();
            float reach = 0f;
            foreach (Vector3 point in armor ? FrontArmored : FrontArmorless) reach = Mathf.Max(reach, (turn * Vector3.Scale(point, size)).z);
            float needed = Mathf.Max(0f, forward + reach - room);
            // At once when it must give way, slowly when it comes back
            yieldBack = needed > yieldBack ? needed : Mathf.Lerp(yieldBack, needed, 1f - Mathf.Exp(-10f * dt));

            Vector3 move = new Vector3(0f, hop - lowest, forward - yieldBack);
            visual.localPosition = ground + move + turn * Vector3.Scale(restPos, scale);
            visual.localRotation = turn * restRot;
            visual.localScale = Vector3.Scale(restScale, scale);
        }

        // Meters from the center of the beetle to the player, if the player is in front of it.
        private float RoomInFront()
        {
            Transform player = beetle.Target;
            if (player == null || beetle.IsDead) return float.MaxValue;
            Vector3 to = transform.InverseTransformPoint(player.position);
            if (to.z <= 0f || Mathf.Abs(to.x) > 0.7f + playerRadius) return float.MaxValue;
            return to.z - playerRadius;
        }

        private static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
