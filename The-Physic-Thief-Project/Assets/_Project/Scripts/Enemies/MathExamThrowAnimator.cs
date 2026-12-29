using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Procedural animation of the Math Exam: it holds a number in each hand and throws it with the arm.
    ///   Idle  : hovers a little, both hands up with a number ready.
    ///   Throw : winds up behind the shoulder, whips the arm forward, lets the number go at the fastest point,
    ///           follows through and grabs a new one. The hands take turns.
    ///   Whirl : (radial attack) stretches both arms and turns once on itself, letting the numbers go all around.
    ///   Charge: leans back trembling, then rushes forward with the arms wide open.
    /// It decides only WHEN and FROM WHERE a number leaves the hand: MathExamMiniBoss creates the projectile.
    /// The arms are rubber-hose tubes: a chain of bones laid along a curve from the shoulder to the hand.
    /// It moves only the bones of the model, never the AI, the collider or the physics.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MathExamMiniBoss))]
    public class MathExamThrowAnimator : MonoBehaviour
    {
        private const int ArmBones = 8;   // 7 along the arm + the hand
        // Times of a throw at speed 1 (seconds)
        private const float WindupTime = 0.27f;
        private const float ReleaseTime = 0.42f;
        private const float RegrabTime = 0.62f;
        private const float ThrowTime = 0.86f;
        private const float WhirlReadyTime = 0.40f;
        private const float WhirlEndTime = 0.50f;

        [Header("Throw")]
        [Tooltip("1 = normal speed of the arm. Phase two also multiplies it by its own speed.")]
        [SerializeField] private float throwSpeed = 1f;
        [Tooltip("Seconds between two throws of the same attack (the hands take turns).")]
        [SerializeField] private float timeBetweenThrows = 0.43f;
        [Tooltip("Seconds of the full turn of the radial attack.")]
        [SerializeField] private float whirlDuration = 1.1f;

        [Header("Body")]
        [Tooltip("Degrees the body turns with the throwing arm.")]
        [SerializeField] private float twist = 17f;
        [Tooltip("Degrees the body leans back and then forward with the throw.")]
        [SerializeField] private float lean = 9f;
        [Tooltip("Degrees the sheet of paper bends.")]
        [SerializeField] private float paperBend = 7f;
        [SerializeField] private float hoverHeight = 0.035f;

        private struct Pose
        {
            public float time;
            public Vector3 hand;   // (outwards, up, forward) from the enemy's root, in meters
            public Vector3 dir;    // where the hand points
            public Vector3 face;   // where the front of the number looks

            public Pose(float t, Vector3 hand, Vector3 dir, Vector3 face)
            {
                time = t; this.hand = hand; this.dir = dir.normalized; this.face = face.normalized;
            }
        }

        private sealed class Arm
        {
            public float side;             // +1 = right (local +X), -1 = left
            public Transform[] bones;
            public Vector3[] restPos = new Vector3[ArmBones];
            public Quaternion[] restRot = new Quaternion[ArmBones];
            public Vector3[] pos = new Vector3[ArmBones];
            public float clock = -1f;      // time inside the throw, negative = not throwing
            public float angle;            // spread angle of the number it is throwing
            public bool released;
            public Transform number;       // the number in the hand (only its look, no physics)
            public Vector3 numberScale;
            public int numberGrade;
            public float grab;             // 0 = empty hand, 1 = number held
            public Vector3 handDir, face, handPos;
        }

        private static readonly Pose Hold = new Pose(0f, new Vector3(0.93f, 1.40f, 0.09f), new Vector3(0.30f, 0.93f, 0.2f), Vector3.forward);
        private static readonly Pose Spread = new Pose(0f, new Vector3(1.08f, 1.60f, -0.02f), new Vector3(0.80f, 0.60f, 0f), new Vector3(0.75f, 0f, 0.66f));

        private static readonly Pose[] Throw =
        {
            Hold,
            new Pose(0.13f, new Vector3(0.99f, 1.63f, -0.12f), new Vector3(0.22f, 0.95f, -0.15f), Vector3.forward),
            new Pose(WindupTime, new Vector3(0.95f, 1.83f, -0.33f), new Vector3(0.10f, 0.88f, -0.48f), new Vector3(0f, 0.45f, 0.9f)),
            new Pose(ReleaseTime, new Vector3(0.89f, 1.79f, 0.27f), new Vector3(0.02f, 0.86f, 0.50f), new Vector3(0f, -0.3f, 0.95f)),
            new Pose(0.54f, new Vector3(0.84f, 1.32f, 0.38f), new Vector3(-0.10f, -0.35f, 0.93f), new Vector3(0f, -0.9f, -0.3f)),
            new Pose(0.66f, new Vector3(0.87f, 1.18f, 0.22f), new Vector3(0.10f, 0.20f, 0.97f), new Vector3(0f, -0.6f, 0.6f)),
            new Pose(ThrowTime, Hold.hand, Hold.dir, Hold.face),
        };

        private struct Queued { public Arm arm; public float angle; }

        private MathExamMiniBoss boss;
        private Transform body, top, bottom;
        private Vector3 bodyPos, topPos, bottomPos;
        private Quaternion bodyRot, topRot, bottomRot;
        private Arm right, left;
        private bool rigged;

        private readonly Queue<Queued> queue = new Queue<Queued>();
        private float untilNextThrow;
        private float speed = 1f;
        private Action<Vector3, Quaternion, float> onRelease;
        private Arm lastArm;

        private float whirl = -1f;             // time inside the radial attack, negative = not whirling
        private int whirlCount, whirlDone;
        private float hover, limp;
        private float chargeLean, chargeArms;  // smoothed

        private readonly List<Flight> flights = new List<Flight>();
        private struct Flight { public Transform visual; public Quaternion from, to; public float t; }

        /// <summary>False if the model has no arm bones: the boss then shoots without the animation.</summary>
        public bool IsRigged => rigged;
        public bool IsBusy => queue.Count > 0 || whirl >= 0f || right.clock >= 0f || left.clock >= 0f;

        private void Awake()
        {
            boss = GetComponent<MathExamMiniBoss>();
            body = Find("Body"); top = Find("Top"); bottom = Find("Bottom");
            Arm a = FindArm("ArmA_"), b = FindArm("ArmB_");
            if (body == null || top == null || bottom == null || a == null || b == null)
            {
                Debug.LogWarning("[MathExamThrowAnimator] The model has no arm bones: the numbers leave from the Fire Point.", this);
                enabled = false;
                return;
            }

            right = a.side > 0f ? a : b;
            left = a.side > 0f ? b : a;
            Rest(body, out bodyPos, out bodyRot);
            Rest(top, out topPos, out topRot);
            Rest(bottom, out bottomPos, out bottomRot);
            hover = UnityEngine.Random.value * 10f;
            rigged = true;
        }

        private void Start()
        {
            // The culling box must also contain the stretched arms. Not taller: the health bar sits on top of it.
            foreach (SkinnedMeshRenderer skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Transform space = skin.rootBone != null ? skin.rootBone : skin.transform;
                Bounds box = skin.localBounds;
                foreach (Vector3 axis in new[] { transform.right, transform.forward })
                {
                    Vector3 v = space.InverseTransformVector(axis * 1.6f);
                    box.size = Vector3.Max(box.size, new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)) * 2f);
                }
                skin.localBounds = box;
            }
        }

        // ------------------------------------------------------------------ called by the boss

        /// <summary>One number per angle, one after the other, with alternating hands. 'release' gets position, rotation and angle.</summary>
        public void ThrowNumbers(IReadOnlyList<float> angles, float speedMult, Action<Vector3, Quaternion, float> release)
        {
            speed = Mathf.Max(0.1f, throwSpeed * speedMult);
            onRelease = release;
            for (int i = 0; i < angles.Count; i++)
            {
                // The hands take turns; a number that goes to one side leaves from the hand of that side
                lastArm = angles[i] > 0.01f ? right : angles[i] < -0.01f ? left : lastArm == right ? left : right;
                queue.Enqueue(new Queued { arm = lastArm, angle = angles[i] });
            }
            untilNextThrow = 0f;
        }

        /// <summary>Turns once and lets 'count' numbers go, evenly spaced. 'release' gets position, rotation and angle from the front.</summary>
        public void Whirl(int count, float speedMult, Action<Vector3, Quaternion, float> release)
        {
            speed = Mathf.Max(0.1f, throwSpeed * speedMult);
            onRelease = release;
            whirl = 0f;
            whirlCount = count;
            whirlDone = 0;
        }

        /// <summary>The number turns smoothly from how the hand held it to how it flies.</summary>
        public void SmoothFlight(Projectile projectile, Quaternion heldRotation)
        {
            if (projectile.transform.childCount == 0) return;
            Transform visual = projectile.transform.GetChild(0);
            Quaternion to = visual.localRotation;
            Quaternion from = Quaternion.Inverse(projectile.transform.rotation) * heldRotation * to;
            visual.localRotation = from;
            flights.Add(new Flight { visual = visual, from = from, to = to });
        }

        // ------------------------------------------------------------------ animation

        private void LateUpdate()
        {
            float dt = boss.IsFrozen ? 0f : Time.deltaTime;
            Fly(Time.deltaTime);
            if (boss.IsDead) Drop(dt);

            hover += dt;
            Advance(right, dt * speed);
            Advance(left, dt * speed);
            StartQueued(dt * speed);
            float yaw = AdvanceWhirl(dt * speed, out float spread);
            float windup = boss.ChargeWindup01;
            float ease = 1f - Mathf.Exp(-14f * dt);
            chargeLean = Mathf.Lerp(chargeLean, boss.IsRushing ? 34f : -24f * Smooth(windup * 1.6f), ease);
            chargeArms = Mathf.Lerp(chargeArms, boss.IsRushing ? 1f : 0.55f * windup, ease);
            spread = Mathf.Max(spread, chargeArms);

            // Body: turns and leans with the arms
            BodySwing(right, out float twistR, out float leanR);
            BodySwing(left, out float twistL, out float leanL);
            float alive = 1f - limp;
            float turn = (twistR - twistL) * twist + yaw;
            float pitch = (leanR + leanL) * lean + limp * 14f + chargeLean + windup * 2.5f * Mathf.Sin(hover * 60f);
            float sway = Mathf.Sin(hover * 1.9f) * alive;
            Vector3 bob = Vector3.up * (Mathf.Sin(hover * 2.6f) * hoverHeight * alive);
            Quaternion frame = Quaternion.Euler(pitch, turn, sway * 1.6f);

            Place(body, bodyPos + bob, frame * bodyRot);
            Bend(top, topPos, topRot, frame, bob, (leanR + leanL) * paperBend + sway * 1.2f + limp * 10f);
            Bend(bottom, bottomPos, bottomRot, frame, bob, (leanR + leanL) * -paperBend * 0.8f + Mathf.Sin(hover * 1.9f - 0.8f) * 2f * alive);

            PoseArm(right, frame, bob, spread);
            PoseArm(left, frame, bob, spread);

            Release(right);
            Release(left);
            ReleaseWhirl(yaw);
        }

        private void Advance(Arm arm, float dt)
        {
            if (arm.clock >= 0f)
            {
                arm.clock += dt;
                if (arm.clock >= ThrowTime) arm.clock = -1f;
            }

            // The hand grabs a new number after the follow-through
            bool canGrab = !boss.IsDead && (arm.clock < 0f || !arm.released || arm.clock > RegrabTime);
            if (arm.grab > 0f && arm.numberGrade != boss.CurrentGrade && arm.clock < 0f) arm.grab = 0f;   // phase two: other number
            if (!canGrab) return;
            if (arm.grab <= 0f) CreateNumber(arm);
            float grabTime = whirl >= 0f ? 0.4f * whirlDuration / Mathf.Max(1, whirlCount) * 2f : 0.2f;
            if (arm.number != null) arm.grab = Mathf.Min(1f, Mathf.Max(arm.grab, 0.001f) + dt / grabTime);
        }

        private void StartQueued(float dt)
        {
            untilNextThrow -= dt;
            if (queue.Count == 0 || untilNextThrow > 0f || whirl >= 0f) return;
            Arm arm = queue.Peek().arm;
            if (arm.clock >= 0f) return;   // still finishing its last throw

            arm.angle = queue.Dequeue().angle;
            arm.clock = 0f;
            arm.released = false;
            untilNextThrow = timeBetweenThrows;
        }

        /// <summary>Extra turn of the body (degrees) during the radial attack, and how much the arms are stretched out.</summary>
        private float AdvanceWhirl(float dt, out float spread)
        {
            spread = 0f;
            if (whirl < 0f) return 0f;
            whirl += dt;
            float end = WhirlReadyTime + whirlDuration;
            if (whirl >= end + WhirlEndTime)
            {
                whirl = -1f;
                return 0f;
            }

            float u = Mathf.Clamp01((whirl - WhirlReadyTime) / (whirlDuration + WhirlEndTime));
            spread = Smooth(whirl / (WhirlReadyTime * 0.8f)) * (1f - Smooth((u - 0.84f) / 0.16f));
            // Winds up the other way, then one full turn
            if (whirl < WhirlReadyTime) return -28f * Smooth(whirl / WhirlReadyTime);
            return Mathf.Lerp(-28f, 360f, EaseTurn(u));
        }

        // Soft start, constant speed, long soft stop
        private static float EaseTurn(float u)
        {
            const float a = 0.15f, b = 0.25f;
            float v = 1f / (1f - 0.5f * (a + b));
            if (u < a) return 0.5f * v * u * u / a;
            if (u < 1f - b) return v * (u - 0.5f * a);
            float r = 1f - u;
            return 1f - 0.5f * v * r * r / b;
        }

        private void BodySwing(Arm arm, out float turn, out float bend)
        {
            turn = bend = 0f;
            float t = arm.clock;
            if (t < 0f) return;
            // back while winding up, forward from the release on, then home
            float back = Smooth(t / (WindupTime * 0.85f)) * (1f - Smooth((t - WindupTime * 0.85f) / 0.17f));
            float front = Smooth((t - WindupTime * 0.85f) / 0.22f) * (1f - Smooth((t - 0.50f) / (ThrowTime - 0.50f)));
            turn = back - front;
            bend = front * 1.1f - back;
        }

        private void PoseArm(Arm arm, Quaternion frame, Vector3 bob, float spread)
        {
            Evaluate(arm.clock < 0f ? 0f : arm.clock, out Vector3 hand, out Vector3 dir, out Vector3 face);
            if (arm.clock < 0f)
            {
                float w = Mathf.Sin(hover * 2.6f - 0.7f + (arm.side > 0f ? 0f : 0.9f));
                hand += new Vector3(0.012f * w, 0.03f * w, 0f);
            }
            hand = Vector3.Lerp(hand, Spread.hand, spread);
            dir = Vector3.Slerp(dir, Spread.dir, spread);
            face = Vector3.Slerp(face, Spread.face, spread);
            hand = Mirror(hand, arm.side); dir = Mirror(dir, arm.side); face = Mirror(face, arm.side);

            // A curve that leaves the shoulder outwards (away from the paper) and arrives along the hand
            Vector3 a = arm.restPos[0], d = hand;
            float reach = Mathf.Max(0.36f, Vector3.Distance(a, d));
            Vector3 startDir = Vector3.Slerp((arm.restPos[1] - a).normalized, Mirror(new Vector3(1f, 0.12f, 0.05f).normalized, arm.side), 0.75f);
            Vector3 b = a + startDir * reach * 0.42f, c = d - dir * reach * 0.34f;
            float total = 0f;
            for (int i = 1; i < ArmBones; i++) total += Vector3.Distance(arm.restPos[i], arm.restPos[i - 1]);
            float along = 0f;
            for (int i = 0; i < ArmBones; i++)
            {
                if (i > 0) along += Vector3.Distance(arm.restPos[i], arm.restPos[i - 1]);
                Vector3 p = ArcPoint(a, b, c, d, along / total);
                arm.pos[i] = Vector3.Lerp(p, arm.restPos[i], limp);
            }

            // Each bone turns with the curve, without twisting around it
            Vector3 restT = (arm.restPos[1] - arm.restPos[0]).normalized, curT = (arm.pos[1] - arm.pos[0]).normalized;
            Quaternion restF = Quaternion.identity, curF = Quaternion.FromToRotation(restT, curT);
            for (int i = 0; i < ArmBones; i++)
            {
                Vector3 rt = Tangent(arm.restPos, i), ct = Tangent(arm.pos, i);
                restF = Quaternion.FromToRotation(restT, rt) * restF;
                curF = Quaternion.FromToRotation(curT, ct) * curF;
                restT = rt; curT = ct;
                Quaternion turn = curF * Quaternion.Inverse(restF);
                Place(arm.bones[i], bodyPos + bob + frame * (arm.pos[i] - bodyPos), frame * turn * arm.restRot[i]);
            }

            arm.handPos = bodyPos + bob + frame * (arm.pos[ArmBones - 1] - bodyPos);
            arm.handDir = frame * dir;
            arm.face = frame * face;
            PlaceNumber(arm);
        }

        private void PlaceNumber(Arm arm)
        {
            if (arm.number == null) return;
            bool show = arm.grab > 0.01f;
            if (arm.number.gameObject.activeSelf != show) arm.number.gameObject.SetActive(show);
            if (!show) return;

            // Pops into the hand: a bit too big, then right
            float g = arm.grab, size = g >= 1f ? 1f : Smooth(g) * (1f + 0.18f * Mathf.Sin(Mathf.PI * g));
            arm.number.localScale = arm.numberScale * size;
            Vector3 forward = Vector3.ProjectOnPlane(arm.face, arm.handDir).normalized;
            arm.number.SetPositionAndRotation(
                transform.TransformPoint(arm.handPos + arm.handDir * (FistRadius + NumberHalfHeight * size - Grip)),
                transform.rotation * Quaternion.LookRotation(forward, arm.handDir));
        }

        private const float FistRadius = 0.085f, NumberHalfHeight = 0.184f, Grip = 0.02f;

        private void CreateNumber(Arm arm)
        {
            int grade = boss.CurrentGrade;
            if (arm.number != null && arm.numberGrade == grade) return;
            if (arm.number != null) Destroy(arm.number.gameObject);

            arm.number = null;
            Projectile prefab = boss.NumberPrefab(grade);
            if (prefab == null || prefab.transform.childCount == 0) return;
            Transform look = prefab.transform.GetChild(0);   // only the model: no collider, no rigidbody
            arm.number = Instantiate(look.gameObject, transform).transform;
            arm.number.name = "NumberInHand";
            arm.numberScale = look.localScale;
            arm.numberGrade = grade;
            arm.number.localScale = Vector3.zero;
        }

        // ------------------------------------------------------------------ letting go

        private void Release(Arm arm)
        {
            if (arm.clock < ReleaseTime || arm.released) return;
            arm.released = true;
            LetGo(arm, arm.angle);
        }

        private void ReleaseWhirl(float yaw)
        {
            if (whirl < WhirlReadyTime) return;
            float step = 360f / whirlCount;
            // Every direction belongs to one hand (even = right, odd = left), which lets go when it points there
            while (whirlDone < whirlCount)
            {
                int next = -1;
                float nextYaw = float.MaxValue;
                for (int i = 0; i < whirlCount; i++)
                {
                    float at = Mathf.Repeat(i * step + (i % 2 == 0 ? -90f : 90f) + 0.01f, 360f);
                    if (at >= nextYaw || whirlReleased.Contains(i)) continue;
                    next = i; nextYaw = at;
                }
                if (next < 0 || yaw < Mathf.Min(nextYaw, 352f)) return;
                whirlReleased.Add(next);
                whirlDone++;
                LetGo(next % 2 == 0 ? right : left, next * step);
                if (whirlDone == whirlCount) whirlReleased.Clear();
            }
        }
        private readonly HashSet<int> whirlReleased = new HashSet<int>();

        private void LetGo(Arm arm, float angle)
        {
            if (boss.IsDead) return;
            Vector3 position = arm.number != null ? arm.number.position : transform.TransformPoint(arm.handPos);
            Quaternion rotation = arm.number != null ? arm.number.rotation : transform.rotation;
            arm.grab = 0f;
            if (arm.number != null) arm.number.gameObject.SetActive(false);
            onRelease?.Invoke(position, rotation, angle);
        }

        private void Drop(float dt)
        {
            queue.Clear();
            whirl = -1f;
            right.clock = left.clock = -1f;
            right.grab = Mathf.Max(0f, right.grab - dt * 6f);
            left.grab = Mathf.Max(0f, left.grab - dt * 6f);
            limp = Mathf.MoveTowards(limp, 1f, dt * 2.5f);
        }

        private void Fly(float dt)
        {
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                Flight f = flights[i];
                f.t += dt / 0.15f;
                if (f.visual != null) f.visual.localRotation = Quaternion.Slerp(f.from, f.to, Smooth(f.t));
                if (f.visual == null || f.t >= 1f) flights.RemoveAt(i);
                else flights[i] = f;
            }
        }

        // ------------------------------------------------------------------ helpers

        private static void Evaluate(float t, out Vector3 hand, out Vector3 dir, out Vector3 face)
        {
            int k = 0;
            while (k < Throw.Length - 2 && t > Throw[k + 1].time) k++;
            Pose a = Throw[k], b = Throw[k + 1];
            float h = b.time - a.time, u = Mathf.Clamp01((t - a.time) / h);
            hand = Hermite(a.hand, b.hand, Velocity(k, p => p.hand) * h, Velocity(k + 1, p => p.hand) * h, u);
            dir = Hermite(a.dir, b.dir, Velocity(k, p => p.dir) * h, Velocity(k + 1, p => p.dir) * h, u).normalized;
            face = Hermite(a.face, b.face, Velocity(k, p => p.face) * h, Velocity(k + 1, p => p.face) * h, u).normalized;
        }

        private static Vector3 Velocity(int k, Func<Pose, Vector3> of)
        {
            if (k == 0 || k == Throw.Length - 1) return Vector3.zero;
            return (of(Throw[k + 1]) - of(Throw[k - 1])) / (Throw[k + 1].time - Throw[k - 1].time);
        }

        private static Vector3 Hermite(Vector3 a, Vector3 b, Vector3 va, Vector3 vb, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return (2f * u3 - 3f * u2 + 1f) * a + (u3 - 2f * u2 + u) * va + (3f * u2 - 2f * u3) * b + (u3 - u2) * vb;
        }

        private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
        {
            float s = 1f - t;
            return s * s * s * a + 3f * s * s * t * b + 3f * s * t * t * c + t * t * t * d;
        }

        /// <summary>Point at a fraction of the LENGTH of the curve, so the arm stretches evenly.</summary>
        private static Vector3 ArcPoint(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float fraction)
        {
            const int steps = 24;
            float length = 0f;
            Vector3 last = a;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Bezier(a, b, c, d, i / (float)steps);
                length += Vector3.Distance(last, p);
                last = p;
            }
            float want = Mathf.Clamp01(fraction) * length;
            last = a;
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = Bezier(a, b, c, d, i / (float)steps);
                float l = Vector3.Distance(last, p);
                if (want <= l) return Vector3.Lerp(last, p, l > 0f ? want / l : 0f);
                want -= l;
                last = p;
            }
            return d;
        }

        private static Vector3 Tangent(Vector3[] p, int i) =>
            (p[Mathf.Min(i + 1, p.Length - 1)] - p[Mathf.Max(i - 1, 0)]).normalized;

        private static Vector3 Mirror(Vector3 v, float side) => new Vector3(v.x * side, v.y, v.z);

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void Bend(Transform bone, Vector3 pos, Quaternion rot, Quaternion frame, Vector3 bob, float degrees)
        {
            Place(bone, bodyPos + bob + frame * (pos - bodyPos), frame * Quaternion.Euler(degrees, 0f, 0f) * rot);
        }

        private void Place(Transform bone, Vector3 localPos, Quaternion localRot) =>
            bone.SetPositionAndRotation(transform.TransformPoint(localPos), transform.rotation * localRot);

        private void Rest(Transform bone, out Vector3 pos, out Quaternion rot)
        {
            pos = transform.InverseTransformPoint(bone.position);
            rot = Quaternion.Inverse(transform.rotation) * bone.rotation;
        }

        private Transform Find(string boneName)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == boneName) return t;
            }
            return null;
        }

        private Arm FindArm(string prefix)
        {
            var arm = new Arm { bones = new Transform[ArmBones] };
            for (int i = 0; i < ArmBones; i++)
            {
                arm.bones[i] = Find(prefix + i);
                if (arm.bones[i] == null) return null;
                Rest(arm.bones[i], out arm.restPos[i], out arm.restRot[i]);
            }
            arm.side = Mathf.Sign(arm.restPos[ArmBones - 1].x);
            return arm;
        }
    }
}
