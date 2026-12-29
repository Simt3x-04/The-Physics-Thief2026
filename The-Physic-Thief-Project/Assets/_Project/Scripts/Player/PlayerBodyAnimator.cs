using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Player
{
    /// <summary>
    /// Animates Gino's body while the player moves: run / sprint, crouch, crouch-walk, slide and jump.
    /// Everything is computed from the real speed of the CharacterController, so the feet push against the ground at the
    /// speed the player actually moves, and the legs stop when the player is blocked by a wall.
    /// PlayerController adds it by itself at runtime: nothing has to be placed in the scene.
    /// (Add it by hand to the Player only if you want to change the values below.)
    /// Runs before PlayerController.LateUpdate, which puts the camera on the eye anchor.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public class PlayerBodyAnimator : MonoBehaviour
    {
        [Header("Run")]
        [Tooltip("Full cycles (two steps) per second at walk speed and at sprint speed.")]
        public float runCadence = 2.3f;
        public float sprintCadence = 2.9f;
        [Tooltip("How high the foot swings behind the body (meters). Too high and the calf goes through the back of the coat.")]
        public float kickHeight = 0.08f;
        [Tooltip("How far the foot points down while it swings (degrees).")]
        public float kickPitch = 40f;
        [Tooltip("How much of the body's up / down movement reaches the camera. 0 = perfectly still camera.")]
        [Range(0f, 1f)] public float cameraBob = 0.3f;
        [Tooltip("Moving sideways turns the body up to this angle toward the direction of movement (the camera does not turn).")]
        public float maxBodyYaw = 40f;

        [Header("Crouch")]
        [Tooltip("How far the hips go down (meters).")]
        public float crouchHipDrop = 0.18f;
        [Tooltip("How far the feet move in front of the hips while crouched (meters).")]
        public float crouchFootForward = 0.05f;
        [Tooltip("How far the camera goes down (meters).")]
        public float crouchEyeDrop = 0.36f;
        [Tooltip("Seconds needed to crouch or stand up.")]
        public float crouchTime = 0.12f;

        [Header("Ground")]
        [Tooltip("Layers the feet can stand on.")]
        public LayerMask groundLayers = Physics.DefaultRaycastLayers;

        /// <summary>Everything the pose depends on.</summary>
        public struct PoseState
        {
            public float phase;        // 0..1, one full cycle (two steps)
            public float move;         // 0 = standing, 1 = moving
            public float speed;        // m/s
            public float run;          // 0 = walk speed, 1 = sprint speed
            public float crouch;       // 0..1
            public float slide;        // 0..1
            public float air;          // 0..1
            public float bodyYaw;      // degrees
            public Vector2 stepDir;    // direction of movement in body space (x right, y forward)
            public float groundLeft, groundRight;   // ground height under each foot, relative to the player
            public Vector3 normalLeft, normalRight; // ground normals, player space
        }

        private class Leg
        {
            public Transform up, low, foot, toe;
            public Vector3 upRest, footRest, toeRest;   // rest positions, player space (meters)
            public Quaternion footRot;                  // rest rotation of the foot, player space
            public float side;                          // -1 left, +1 right
            public float phase;                         // offset in the cycle
        }

        private PlayerController player;
        private CharacterController controller;
        private Transform body, hips, spine, spine1, spine2, neck, head, eye;
        private Transform lArm, lFore, lHand, rArm, rFore, rHand;
        private Leg left, right;
        private readonly List<Transform> bones = new List<Transform>();
        private readonly List<Quaternion> restRot = new List<Quaternion>();
        private Quaternion bodyRestRot, rHandRestRot;
        private Vector3 hipsRest, eyeRest, lHandRest;
        private Vector3 palmInHand;
        private readonly Dictionary<Transform, Vector3> fingerAxes = new Dictionary<Transform, Vector3>();
        private bool ready;

        private PoseState state;

        /// <summary>Where the legs are in the run cycle, 0..1: the left foot lands at 0, the right one at 0.5 (used by PlayerAudio).</summary>
        public float StepPhase => state.phase;
        private float crouchVel, moveVel, airTimer;
        private Vector3 smoothVelocity;
        private readonly RaycastHit[] hits = new RaycastHit[8];

        private void Start() => Init();

        /// <summary>Finds the bones and stores the rest pose. Returns false if the skeleton is not there.</summary>
        public bool Init()
        {
            if (ready) return true;
            player = GetComponent<PlayerController>();
            controller = GetComponent<CharacterController>();

            // The first-person arms under the camera are a copy of the same skeleton: skip that copy.
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "mixamorig:Hips" || t.GetComponentInParent<Camera>(true) != null) continue;
                hips = t;
                break;
            }
            if (hips == null) return Fail("mixamorig:Hips not found under the player");
            body = hips.parent;

            var map = new Dictionary<string, Transform>();
            foreach (Transform t in hips.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("mixamorig:")) map[t.name.Substring("mixamorig:".Length)] = t;

            Transform Bone(string boneName)
            {
                map.TryGetValue(boneName, out Transform t);
                if (t != null) { bones.Add(t); restRot.Add(t.localRotation); }
                return t;
            }

            Bone("Hips");
            spine = Bone("Spine"); spine1 = Bone("Spine1"); spine2 = Bone("Spine2"); neck = Bone("Neck"); head = Bone("Head");
            lArm = Bone("LeftArm"); lFore = Bone("LeftForeArm"); lHand = Bone("LeftHand");
            rArm = Bone("RightArm"); rFore = Bone("RightForeArm"); rHand = Bone("RightHand");
            left = MakeLeg(Bone("LeftUpLeg"), Bone("LeftLeg"), Bone("LeftFoot"), Bone("LeftToeBase"), -1f, 0f);
            right = MakeLeg(Bone("RightUpLeg"), Bone("RightLeg"), Bone("RightFoot"), Bone("RightToeBase"), 1f, 0.5f);
            if (bones.Count != 20) return Fail("some mixamorig bones are missing");

            bodyRestRot = body.localRotation;
            hipsRest = ToPlayer(hips.position);
            lHandRest = ToPlayer(lHand.position);
            rHandRestRot = Quaternion.Inverse(transform.rotation) * rHand.rotation;
            eye = player != null ? player.eyeAnchor : null;
            if (eye != null) eyeRest = ToPlayer(eye.position);
            state.stepDir = Vector2.up;
            state.normalLeft = state.normalRight = Vector3.up;
            SetupLeftFingers(map);
            ready = true;
            return true;
        }

        private void SetupLeftFingers(Dictionary<string, Transform> map)
        {
            if (!map.TryGetValue("LeftHandIndex1", out Transform index) || !map.TryGetValue("LeftHandRing1", out Transform ring)
                || !map.TryGetValue("LeftHandIndex4", out Transform tip)) return;
            Vector3 along = (tip.position - index.position).normalized;
            Vector3 palm = Vector3.Cross(ring.position - index.position, along).normalized;
            // The arms hang down at rest: the palm is the side that looks at the body
            if (Vector3.Dot(palm, hips.position - index.position) < 0f) palm = -palm;
            palmInHand = Quaternion.Inverse(lHand.rotation) * palm;

            foreach (string finger in new[] { "Index", "Ring" })
                for (int k = 1; k <= 3; k++)
                {
                    if (!map.TryGetValue("LeftHand" + finger + k, out Transform bone)) continue;
                    bones.Add(bone);
                    restRot.Add(bone.localRotation);
                    fingerAxes[bone] = Quaternion.Inverse(bone.rotation) * Vector3.Cross(along, palm);
                }
        }

        private bool Fail(string reason)
        {
            Debug.LogWarning("[PlayerBodyAnimator] " + reason + ": the body will not animate.", this);
            enabled = false;
            return false;
        }

        private Leg MakeLeg(Transform up, Transform low, Transform foot, Transform toe, float side, float phase)
        {
            if (up == null || low == null || foot == null || toe == null) return null;
            return new Leg
            {
                up = up, low = low, foot = foot, toe = toe, side = side, phase = phase,
                upRest = ToPlayer(up.position), footRest = ToPlayer(foot.position), toeRest = ToPlayer(toe.position),
                footRot = Quaternion.Inverse(transform.rotation) * foot.rotation
            };
        }

        private Vector3 ToPlayer(Vector3 world) => Quaternion.Inverse(transform.rotation) * (world - transform.position);

        // ------------------------------------------------------------ State
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (!ready || dt <= 0f) return;   // paused: keep the last pose

            Vector3 v = Quaternion.Inverse(transform.rotation) * controller.velocity;
            v.y = 0f;
            smoothVelocity = Vector3.Lerp(smoothVelocity, v, 1f - Mathf.Exp(-14f * dt));
            float speed = smoothVelocity.magnitude;

            bool sliding = player != null && player.IsSliding;
            bool crouching = player != null && player.IsCrouching;

            state.speed = speed;
            state.run = player != null ? Mathf.InverseLerp(player.walkSpeed, player.sprintSpeed, speed) : 0f;
            state.crouch = Mathf.SmoothDamp(state.crouch, crouching || sliding ? 1f : 0f, ref crouchVel, crouchTime);
            state.slide = Mathf.MoveTowards(state.slide, sliding ? 1f : 0f, dt / 0.15f);
            float wantMove = sliding ? 0f : Mathf.Clamp01((speed - 0.15f) / 1.2f);
            state.move = Mathf.SmoothDamp(state.move, wantMove, ref moveVel, 0.07f);

            // Small steps down and slopes lose the ground contact for a few frames: that is not a jump.
            airTimer = controller.isGrounded ? 0f : airTimer + dt;
            state.air = Mathf.MoveTowards(state.air, airTimer > 0.09f ? 1f : 0f, dt / (airTimer > 0f ? 0.16f : 0.1f));

            // Moving sideways turns the body, moving backward runs the same cycle in reverse.
            float yaw = 0f;
            float angle = Mathf.Atan2(smoothVelocity.x, smoothVelocity.z) * Mathf.Rad2Deg;
            if (speed > 0.3f && !sliding)
            {
                float facing = Mathf.Abs(angle) > 100f ? Mathf.DeltaAngle(180f, angle) : angle;
                yaw = Mathf.Clamp(facing, -maxBodyYaw, maxBodyYaw);
            }
            state.bodyYaw = Mathf.Lerp(state.bodyYaw, yaw, 1f - Mathf.Exp(-10f * dt));
            if (speed > 0.3f)
            {
                float rel = (angle - state.bodyYaw) * Mathf.Deg2Rad;
                state.stepDir = new Vector2(Mathf.Sin(rel), Mathf.Cos(rel));
            }

            float advance = Cadence(state) * Mathf.Lerp(1f, 0.35f, state.air) * Mathf.Clamp01(state.move * 2f);
            state.phase = Mathf.Repeat(state.phase + advance * dt, 1f);

            SampleGround(left, ref state.groundLeft, ref state.normalLeft, dt);
            SampleGround(right, ref state.groundRight, ref state.normalRight, dt);
            ApplyPose(state);
        }

        private float Cadence(in PoseState s)
        {
            float f = Mathf.Lerp(runCadence, sprintCadence, s.run);
            f *= Mathf.Lerp(0.7f, 1f, Mathf.InverseLerp(1f, 6f, s.speed));
            return Mathf.Lerp(f, 2.1f, s.crouch);
        }

        private void SampleGround(Leg leg, ref float height, ref Vector3 normal, float dt)
        {
            float targetHeight = 0f;
            Vector3 targetNormal = Vector3.up;
            if (state.air < 0.5f)
            {
                Vector3 p = leg.toe.position;
                Vector3 origin = new Vector3(p.x, transform.position.y + 0.45f, p.z);
                int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 0.85f, groundLayers, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    if (hits[i].distance >= best || hits[i].normal.y < 0.6f) continue;
                    if (hits[i].collider.transform.IsChildOf(transform)) continue;
                    best = hits[i].distance;
                    targetHeight = Mathf.Clamp(hits[i].point.y - transform.position.y, -0.25f, 0.2f);
                    targetNormal = Quaternion.Inverse(transform.rotation) * hits[i].normal;
                }
            }
            float k = 1f - Mathf.Exp(-22f * dt);
            height = Mathf.Lerp(height, targetHeight, k);
            normal = Vector3.Slerp(normal, targetNormal, k);
        }

        // ------------------------------------------------------------ Pose
        /// <summary>Poses the skeleton. Depends only on "s", so single frames can also be checked in the editor.</summary>
        public void ApplyPose(in PoseState s)
        {
            for (int i = 0; i < bones.Count; i++) bones[i].localRotation = restRot[i];

            float c = s.crouch, stand = 1f - c, sl = s.slide;
            float m = s.move * (1f - s.air);
            float back = s.stepDir.y < 0f ? -1f : 1f;

            Quaternion yaw = Quaternion.Euler(0f, s.bodyYaw, 0f);
            Quaternion frame = transform.rotation * yaw;
            body.localRotation = yaw * bodyRestRot;

            // ---- Hips and spine ----
            float cycle = s.phase * Mathf.PI * 2f;
            float stride = Mathf.Cos(cycle);                               // +1 left leg in front, -1 right leg in front
            float weight = Mathf.Cos((s.phase - 0.09f) * Mathf.PI * 4f);   // +1 when a foot carries the weight, -1 in flight
            float bob = -weight * Mathf.Lerp(Mathf.Lerp(0.022f, 0.030f, s.run), 0.008f, c) * m;
            float ground = Mathf.Min(s.groundLeft, s.groundRight);
            float drop = Mathf.Lerp(Mathf.Lerp(0.035f, 0.045f, s.run) * m, crouchHipDrop, c) + 0.03f * sl;
            Vector3 hipsPos = hipsRest;
            hipsPos.y += ground - drop + bob;
            hipsPos.z += -0.075f * c - 0.06f * sl;
            hips.position = transform.position + frame * hipsPos;

            float lean = Mathf.Lerp(5f, 9f, s.run) * m * stand * back;
            float twist = stride * m * stand * back;
            Turn(hips, frame, lean * 0.5f + 12f * c - 16f * sl, 5f * twist, 2f * Mathf.Sin(cycle) * m * stand);
            Turn(spine, frame, lean * 0.25f + 8f * c, -3f * twist, 0f);
            Turn(spine1, frame, lean * 0.25f + 8f * c, -4f * twist, 0f);
            Turn(spine2, frame, 7f * c, -3f * twist, 0f);
            // The head keeps looking where the camera looks
            float headPitch = -lean * 0.5f - 17f * c + 8f * sl;
            Turn(neck, frame, headPitch, -s.bodyYaw * 0.5f, 0f);
            Turn(head, frame, headPitch, -s.bodyYaw * 0.5f, 0f);

            // ---- Legs ----
            PoseLeg(left, s, frame, s.groundLeft, yaw, s.normalLeft, m);
            PoseLeg(right, s, frame, s.groundRight, yaw, s.normalRight, m);

            // ---- Arms ----
            PoseLeftArm(s, frame, m, stride, ground);
            PoseRightArm(s, frame, m, stride, bob, ground);

            // ---- Eyes ---- (not turned with the body, and calmer than it)
            if (eye != null)
            {
                Vector3 e = eyeRest;
                e.y += -crouchEyeDrop * c + bob * cameraBob;
                e.z += 0.03f * c;
                eye.position = transform.position + transform.rotation * e;
            }
        }

        private void PoseLeg(Leg leg, in PoseState s, Quaternion frame, float ground, Quaternion yaw, Vector3 normal, float m)
        {
            float c = s.crouch, a = s.air;
            bool isLeft = leg.side < 0f;

            // Position of the toe joint. Standing or crouching still:
            Vector3 toe = leg.toeRest + new Vector3(leg.side * 0.035f, 0f, (isLeft ? 0.045f : -0.035f) + crouchFootForward) * c;
            toe = Vector3.Lerp(toe, leg.toeRest + new Vector3(leg.side * 0.03f, isLeft ? 0.02f : 0f, isLeft ? 0.20f : -0.02f), s.slide);
            float pitch = 0f;     // heel up, degrees
            float toeBend = 0f;   // toes flat on the ground while the heel is up

            if (m > 0.001f)
            {
                Gait(leg, s, out Vector3 gait, out float gaitPitch, out float gaitBend);
                toe = Vector3.Lerp(toe, gait, m);
                pitch = gaitPitch * m;
                toeBend = gaitBend * m;
            }

            // In the air: one leg in front, one behind
            if (a > 0.001f)
            {
                Vector3 jump = leg.toeRest + (isLeft ? new Vector3(0f, 0.13f, 0.07f) : new Vector3(0f, 0.07f, -0.10f));
                toe = Vector3.Lerp(toe, jump, a);
                pitch = Mathf.Lerp(pitch, isLeft ? 14f : 38f, a);
                toeBend *= 1f - a;
            }

            toe.y += ground;

            // The foot turns around the toes and follows the slope
            Quaternion slope = Quaternion.FromToRotation(Vector3.up, Quaternion.Inverse(yaw) * normal);
            Quaternion footTurn = slope * Quaternion.Euler(pitch, 0f, 0f);
            Vector3 ankle = toe + footTurn * (leg.footRest - leg.toeRest);

            Vector3 knee = leg.upRest + new Vector3(leg.side * (0.10f + 0.22f * c), -0.1f, 1f);
            SolveTwoBone(leg.up, leg.low, leg.foot, transform.position + frame * ankle, transform.position + frame * knee);
            leg.foot.rotation = frame * footTurn * leg.footRot;
            Turn(leg.toe, frame, -toeBend, 0f, 0f);
        }

        /// <summary>One foot in the run cycle: toe joint position in body space, heel pitch and toe bend.</summary>
        private void Gait(Leg leg, in PoseState s, out Vector3 toe, out float pitch, out float bend)
        {
            float c = s.crouch;
            float amp = Mathf.Lerp(Mathf.Lerp(0.8f, 0.86f, s.run), 0.55f, c) * Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.5f, 5f, s.speed));
            float front = 0.14f * amp, rear = -0.27f * amp;
            float sweep = front - rear;
            // Time on the ground = the time the body needs to pass over the foot, so the foot does not slide
            float duty = Mathf.Clamp(sweep * Cadence(s) / Mathf.Max(s.speed, 0.1f), 0.22f, 0.6f);
            float p = Mathf.Repeat(s.phase + leg.phase, 1f);
            float along, lift;

            if (p < duty)
            {
                // On the ground: the toes stay planted while the body passes over them, then the heel lifts
                float u = p / duty;
                along = Mathf.Lerp(front, rear, u);
                lift = 0f;
                pitch = 42f * amp * Smooth(Mathf.InverseLerp(0.4f, 1f, u));
                bend = pitch;
            }
            else
            {
                float u = (p - duty) / (1f - duty);
                float tangent = -sweep * Mathf.Min((1f - duty) / duty, 1.1f);
                along = Hermite(rear, front, tangent, tangent * 0.8f, u);
                float high = Mathf.Lerp(kickHeight, 0.05f, c) * amp;
                lift = high * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.85f)), 1.3f);
                pitch = SwingPitch(u, kickPitch) * amp;
                bend = 42f * amp * (1f - Smooth(Mathf.InverseLerp(0f, 0.35f, u)));
            }

            if (s.stepDir.y < 0f)   // backward: the heel stays low
            {
                pitch *= 0.45f;
                bend *= 0.45f;
            }

            toe = leg.toeRest;
            toe.y += lift;
            toe.z += along * s.stepDir.y + crouchFootForward * c;
            // Sideways steps are smaller, and a foot never crosses in front of the other one
            float outward = leg.side * (leg.toeRest.x + along * s.stepDir.x * 0.45f) + 0.03f * c;
            toe.x = leg.side * Mathf.Max(Mathf.Abs(leg.toeRest.x) - 0.02f, outward);
        }

        private void PoseLeftArm(in PoseState s, Quaternion frame, float m, float stride, float ground)
        {
            float c = s.crouch;
            float w = Mathf.Max(m, c, s.air);
            if (w <= 0.001f) return;

            // Swings opposite to the left leg: forward and up, then back past the hip
            float f = 0.5f - 0.5f * stride;
            Vector3 front = Vector3.Lerp(new Vector3(-0.19f, 0.73f, 0.17f), new Vector3(-0.17f, 0.80f, 0.20f), s.run);
            Vector3 rear = Vector3.Lerp(new Vector3(-0.26f, 0.66f, -0.06f), new Vector3(-0.27f, 0.69f, -0.12f), s.run);
            Vector3 target = Vector3.Lerp(lHandRest, Vector3.Lerp(rear, front, f), m);
            target = Vector3.Lerp(target, new Vector3(-0.36f, 0.74f, 0.05f), s.air);
            target = Vector3.Lerp(target, new Vector3(-0.32f, 0.54f, 0.15f + (f - 0.5f) * 0.06f * m), c);
            target.y += ground;

            Vector3 elbow = new Vector3(-0.55f, Mathf.Lerp(0.6f, 0.3f, c), -1f);
            SolveTwoBone(lArm, lFore, lHand, transform.position + frame * target, transform.position + frame * elbow);

            // Relaxed fist, thumb up: the palm looks at the body
            Vector3 fingers = lHand.position - lFore.position;
            Vector3 palm = Vector3.ProjectOnPlane(lHand.rotation * palmInHand, fingers);
            Vector3 inward = Vector3.ProjectOnPlane(frame * new Vector3(1f, -0.35f - 0.6f * c, 0f), fingers);
            float roll = Vector3.SignedAngle(palm, inward, fingers);
            lHand.rotation = Quaternion.AngleAxis(roll * 0.85f * w, fingers) * lHand.rotation;
            float curl = Mathf.Lerp(42f * Mathf.Max(m, 0.4f * s.air), 22f, c) * w;
            foreach (KeyValuePair<Transform, Vector3> finger in fingerAxes)
                finger.Key.localRotation *= Quaternion.AngleAxis(curl, finger.Value);
        }

        private void PoseRightArm(in PoseState s, Quaternion frame, float m, float stride, float bob, float ground)
        {
            // The right hand carries the bag: level, away from the coat and above the ground.
            float c = s.crouch;
            Vector3 target = new Vector3(0.325f, 0.60f, 0.01f);
            target = Vector3.Lerp(target, new Vector3(0.345f, 0.625f + bob * 0.6f, 0.02f + 0.04f * stride), m);
            target = Vector3.Lerp(target, new Vector3(0.36f, 0.64f, 0.02f), s.air);
            target = Vector3.Lerp(target, new Vector3(0.375f, 0.50f, 0.10f + 0.015f * stride * m), c);
            target.y += ground;

            target.x += 0.035f * Mathf.Abs(s.stepDir.x) * m * (1f - c);   // sideways steps push the coat toward the bag

            Vector3 elbow = new Vector3(0.7f, Mathf.Lerp(0.6f, 0.2f, c), -1f);
            SolveTwoBone(rArm, rFore, rHand, transform.position + frame * target, transform.position + frame * elbow);
            float level = Mathf.Lerp(8f, 16f, Mathf.Max(m, c)) + 3f * stride * m * (1f - c);
            rHand.rotation = frame * Quaternion.Euler(level, 0f, 0f) * rHandRestRot;
        }

        // ------------------------------------------------------------ Helpers
        private static float Smooth(float x) => x * x * (3f - 2f * x);

        private static float Hermite(float p0, float p1, float m0, float m1, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 + (3f * t2 - 2f * t3) * p1 + (t3 - t2) * m1;
        }

        /// <summary>Heel pitch while the foot is off the ground: kicks up behind, then opens for the landing.</summary>
        private static float SwingPitch(float u, float top)
        {
            if (u < 0.28f) return Mathf.Lerp(42f, top, Smooth(u / 0.28f));
            if (u < 0.60f) return Mathf.Lerp(top, 26f, Smooth((u - 0.28f) / 0.32f));
            if (u < 0.88f) return Mathf.Lerp(26f, -8f, Smooth((u - 0.60f) / 0.28f));
            return Mathf.Lerp(-8f, 0f, Smooth((u - 0.88f) / 0.12f));
        }

        /// <summary>Turns a bone by angles expressed in body space.</summary>
        private static void Turn(Transform bone, Quaternion frame, float x, float y, float z)
        {
            bone.rotation = frame * Quaternion.Euler(x, y, z) * Quaternion.Inverse(frame) * bone.rotation;
        }

        /// <summary>Two-bone IK: a = hip or shoulder, b = knee or elbow, c = foot or hand. The joint bends toward "hint".</summary>
        private static void SolveTwoBone(Transform a, Transform b, Transform c, Vector3 target, Vector3 hint)
        {
            float ab = Vector3.Distance(a.position, b.position);
            float bc = Vector3.Distance(b.position, c.position);
            Vector3 toTarget = target - a.position;
            if (toTarget.sqrMagnitude < 1e-8f) return;
            float dist = Mathf.Clamp(toTarget.magnitude, Mathf.Abs(ab - bc) + 0.001f, (ab + bc) * 0.999f);
            Vector3 dir = toTarget.normalized;
            Vector3 pole = Vector3.ProjectOnPlane(hint - a.position, dir).normalized;

            float along = (ab * ab - bc * bc + dist * dist) / (2f * dist);
            float side = Mathf.Sqrt(Mathf.Max(0f, ab * ab - along * along));
            Vector3 joint = a.position + dir * along + pole * side;

            a.rotation = Quaternion.FromToRotation(b.position - a.position, joint - a.position) * a.rotation;
            b.rotation = Quaternion.FromToRotation(c.position - b.position, a.position + dir * dist - b.position) * b.rotation;
        }
    }
}
