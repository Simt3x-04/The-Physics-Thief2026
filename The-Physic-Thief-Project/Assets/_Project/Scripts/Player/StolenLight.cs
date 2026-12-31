using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.Player
{
    /// <summary>
    /// The light of the attributes, each in its own color: a bright trail with thin strands turning around it.
    /// - Take: it leaves an object and is sucked into the open briefcase (copy).
    /// - Give: it comes out of the briefcase, or out of the hand, and goes into an object (paste). Several at the same time
    ///   open up like a fan.
    /// - Fuse: two lights that turn around each other in the air, become one ray (black, of ice, of fire) and go into an object (the combos).
    /// - Ball: the energy held in the open hand while a Velocity is being aimed.
    /// - Stored: the balls of energy inside the open briefcase, one for each slot, and Throw: one of them flies away.
    /// FirstPersonHandsAction moves it along with the hands. It is drawn by the camera of the hands, so it really passes
    /// between the two halves of the briefcase and in front of the palm.
    /// </summary>
    public class StolenLight : MonoBehaviour
    {
        /// <summary>Seconds until a light arrives, and until all of it is inside.</summary>
        public const float Travel = 0.3f;
        public const float Duration = 0.68f;
        /// <summary>The same for the shot of an aimed Velocity: quicker.</summary>
        public const float ShotTravel = 0.2f;
        public const float ShotDuration = 0.46f;

        /// <summary>The fusion: the two lights dance, close into one, and the ray leaves. Seconds until it arrives, and until it is over.</summary>
        public const float FuseTravel = FuseDance + FuseMerge + FuseShot;
        public const float FuseDuration = FuseTravel + 0.5f;
        private const float FuseDance = 0.72f;
        private const float FuseMerge = 0.2f;
        private const float FuseShot = 0.22f;

        private const string ShaderResource = "PhysicsThiefGlow";
        private const float FarthestObject = 4f;    // the camera of the hands does not see farther than 5 m
        private const float NearestObject = 0.5f;
        private const float BurstTime = 0.28f;      // sparks where the light goes in
        private const float TrailCover = 0.45f;
        private const float ThrowTravel = 0.34f;
        private const float ThrowDuration = 0.6f;
        private const float BallCover = 0.8f;       // the ball stays in front of the bright sky: it has to be more solid
        private const int Segments = 26;
        private const int Strands = 3;
        private const int Sparks = 14;
        private const int BurstSparks = 9;

        private class Stream
        {
            public Transform target;        // the object; null once destroyed: the light goes on to its last place
            public Vector3 localPoint;
            public Vector3 point;
            public Color color;
            public Color core;
            public float age;               // negative = still waiting
            public float travel;
            public float duration;
            public float seed;
            public bool outward;            // false = into the briefcase, true = into the object
            public bool fromHand;
            public bool thrown;             // out of the briefcase and away: 'point' is where it started, seen from the camera
            public Vector2 bend;            // how much it leaves the straight way, compared with its length
        }

        /// <summary>The property of a slot, as energy inside the open briefcase.</summary>
        public class StoredEnergy
        {
            public Color color;
            public float size;              // 0 = nothing, 1 = full
            public float shine;             // 0 = normal, 1 = the cursor is on it
            public Vector3 position;        // seen from the camera
        }

        private class Fusion
        {
            public Stream ray;              // the one they become: where it goes, and its age from the start of the dance
            public readonly Color[] colors = new Color[2];
            public readonly Color[] cores = new Color[2];
            public Color heart;
        }

        private readonly List<Stream> streams = new List<Stream>();
        private readonly List<Fusion> fusions = new List<Fusion>();
        private IReadOnlyList<StoredEnergy> stored;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> uvs = new List<Vector3>();    // z = how much it covers what is behind
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly Vector3[] line = new Vector3[Segments + 2];

        private readonly List<Color> ballColors = new List<Color>();
        private float ballSize;
        private float cover;            // of what is being drawn
        private float ballTime;

        private Camera worldView;       // sees the objects
        private Camera handsView;       // sees the hands, with another field of view
        private Mesh mesh;
        private MeshRenderer look;
        private Material material;

        /// <summary>True while some light has not finished yet.</summary>
        public bool IsBusy => streams.Count > 0 || fusions.Count > 0;

        public static StolenLight Create(Transform cameraTransform, int layer)
        {
            var go = new GameObject("StolenLight") { layer = layer };
            go.transform.SetParent(cameraTransform, false);
            return go.AddComponent<StolenLight>();
        }

        private void Awake()
        {
            worldView = transform.parent.GetComponent<Camera>();
            foreach (Camera view in transform.parent.GetComponentsInChildren<Camera>(true))
                if (view != worldView) handsView = view;

            mesh = new Mesh { name = "StolenLight" };
            mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;

            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null) shader = Shader.Find("Sprites/Default");
            material = new Material(shader) { name = "StolenLight (runtime)" };
            look = gameObject.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;
            look.enabled = false;
        }

        private void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }

        // ---------- what to show ----------

        /// <summary>
        /// Light from the point of 'target' that 'aim' looks at (its middle if the ray misses it) into the briefcase.
        /// It starts after 'delay' seconds.
        /// </summary>
        public void Take(PhysicalObject target, Ray aim, Color color, float delay)
        {
            if (target == null) return;
            Add(target, aim, color, delay, Travel, Duration);
        }

        /// <summary>
        /// Light into 'target', from the briefcase or from the hand. 'index' of 'count' lights that leave together: each
        /// one takes its own way.
        /// </summary>
        public void Give(PhysicalObject target, Ray aim, Color color, float delay, bool fromHand, int index, int count)
        {
            if (target == null) return;
            Stream stream = Add(target, aim, color, delay, fromHand ? ShotTravel : Travel, fromHand ? ShotDuration : Duration);
            stream.outward = true;
            stream.fromHand = fromHand;
            if (count < 2) return;
            float side = index / (count - 1f) * 2f - 1f;    // -1 = leftmost, 1 = rightmost
            stream.bend = new Vector2(side * 0.24f, (1f - side * side) * 0.14f - 0.04f);
        }

        /// <summary>
        /// Two lights leave together, turn around each other in the air and become a single ray that goes into 'target',
        /// with the color 'heart' in the middle and 'edge' around it.
        /// </summary>
        public void Fuse(PhysicalObject target, Ray aim, Color first, Color second, Color edge, Color heart, float delay, bool fromHand)
        {
            if (target == null) return;
            var fusion = new Fusion { ray = NewStream(target, aim, edge, delay, FuseTravel, FuseDuration), heart = Linear(heart) };
            fusion.ray.outward = true;
            fusion.ray.fromHand = fromHand;
            fusion.colors[0] = Linear(first);
            fusion.colors[1] = Linear(second);
            fusion.cores[0] = Core(first);
            fusion.cores[1] = Core(second);
            fusions.Add(fusion);
        }

        private Stream Add(PhysicalObject target, Ray aim, Color color, float delay, float travel, float duration)
        {
            Stream stream = NewStream(target, aim, color, delay, travel, duration);
            streams.Add(stream);
            return stream;
        }

        private static Stream NewStream(PhysicalObject target, Ray aim, Color color, float delay, float travel, float duration)
        {
            Vector3 point = PointOn(target, aim);
            return new Stream
            {
                target = target.transform,
                localPoint = target.transform.InverseTransformPoint(point),
                point = point,
                color = Linear(color),
                core = Core(color),
                age = -delay,
                travel = travel,
                duration = duration,
                seed = Random.Range(0f, 10f)
            };
        }

        /// <summary>Colors of the ball in the hand: the first one is the ball, the others turn around it.</summary>
        public void SetBallColors(List<Color> newColors)
        {
            ballColors.Clear();
            ballColors.AddRange(newColors);
            ballTime = 0f;
        }

        /// <summary>The balls to draw inside the briefcase (null = none).</summary>
        public void SetStored(IReadOnlyList<StoredEnergy> energies) => stored = energies;

        /// <summary>A ball leaves the briefcase, from 'start' (seen from the camera), and flies away over the view.</summary>
        public void Throw(Vector3 start, Color color)
        {
            streams.Add(new Stream
            {
                point = start,
                color = Linear(color),
                core = Core(color),
                travel = ThrowTravel,
                duration = ThrowDuration,
                seed = Random.Range(0f, 10f),
                outward = true,
                thrown = true
            });
        }

        /// <summary>0 = no ball, 1 = full size.</summary>
        public void SetBallSize(float size) => ballSize = size;

        public void Clear()
        {
            streams.Clear();
            fusions.Clear();
            stored = null;
            ballSize = 0f;
            if (look != null) look.enabled = false;
        }

        private static Vector3 PointOn(PhysicalObject target, Ray aim)
        {
            Collider[] parts = target.GetComponentsInChildren<Collider>();
            bool found = false;
            RaycastHit nearest = default;
            foreach (Collider part in parts)
            {
                if (!part.enabled || !part.Raycast(aim, out RaycastHit hit, 100f)) continue;
                if (!found || hit.distance < nearest.distance) nearest = hit;
                found = true;
            }
            if (found) return nearest.point;
            return parts.Length > 0 ? parts[0].bounds.center : target.transform.position;
        }

        // Vertex colors are used as they are: linear, like everything the shader works with.
        private static Color Linear(Color color) => color.linear;
        private static Color Core(Color color) => Color.Lerp(color, Color.white, 0.75f).linear;

        // ---------- every frame ----------

        /// <summary>
        /// Moves and redraws the light; 'mouth' is the opening of the briefcase and 'palm' the place of the ball (world
        /// positions). Returns how many lights have gone into the briefcase in this step.
        /// </summary>
        public int Step(float dt, Vector3 mouth, Vector3 palm)
        {
            int arrived = 0;
            vertices.Clear();
            uvs.Clear();
            colors.Clear();
            triangles.Clear();

            // Everything is built as seen from the camera: x right, y up, z forward.
            Vector3 briefcase = transform.InverseTransformPoint(mouth);
            Vector3 hand = transform.InverseTransformPoint(palm);
            ballTime += dt;
            cover = BallCover;
            if (ballSize > 0f && ballColors.Count > 0) DrawBall(hand);
            if (stored != null)
                for (int i = 0; i < stored.Count; i++) DrawStored(stored[i], i);
            cover = TrailCover;

            for (int i = streams.Count - 1; i >= 0; i--)
            {
                Stream stream = streams[i];
                float before = stream.age;
                stream.age += dt;
                if (!stream.outward && before < stream.travel && stream.age >= stream.travel) arrived++;
                if (stream.age >= stream.duration + BurstTime)
                {
                    streams.RemoveAt(i);
                    continue;
                }
                if (stream.target != null) stream.point = stream.target.TransformPoint(stream.localPoint);
                if (stream.age <= 0f) continue;

                if (stream.thrown)
                {
                    DrawThrown(stream);
                    continue;
                }

                Vector3 place = InHandsView(stream.point);
                if (stream.outward) Draw(stream, stream.fromHand ? hand : briefcase, place);
                else Draw(stream, place, briefcase);
            }

            for (int i = fusions.Count - 1; i >= 0; i--)
            {
                Stream ray = fusions[i].ray;
                ray.age += dt;
                if (ray.age >= ray.duration + BurstTime)
                {
                    fusions.RemoveAt(i);
                    continue;
                }
                if (ray.target != null) ray.point = ray.target.TransformPoint(ray.localPoint);
                if (ray.age > 0f) DrawFusion(fusions[i], ray.fromHand ? hand : briefcase, InHandsView(ray.point));
            }

            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.forward * 2f, Vector3.one * 20f);
            look.enabled = vertices.Count > 0;
            return arrived;
        }

        /// <summary>
        /// Where a point of the world has to be for the camera of the hands to show it in the same place of the screen:
        /// the two cameras have different fields of view, and that one only sees what is near.
        /// </summary>
        public Vector3 InHandsView(Vector3 world)
        {
            Vector3 p = transform.InverseTransformPoint(world);
            p.z = Mathf.Max(p.z, 0.05f);
            if (worldView != null && handsView != null)
            {
                float ratio = Mathf.Tan(handsView.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(worldView.fieldOfView * 0.5f * Mathf.Deg2Rad);
                p.x *= ratio;
                p.y *= ratio;
            }
            return p * (Mathf.Clamp(p.z, NearestObject, FarthestObject) / p.z);
        }

        /// <summary>Where a point seen from the camera is on the screen: (0, 0) = bottom left, (1, 1) = top right.</summary>
        public Vector2 OnScreen(Vector3 seen)
        {
            Camera view = handsView != null ? handsView : worldView;
            float height = 2f * Mathf.Max(seen.z, 0.01f) * Mathf.Tan((view != null ? view.fieldOfView : 60f) * 0.5f * Mathf.Deg2Rad);
            float width = height * Screen.width / Screen.height;
            return new Vector2(0.5f + seen.x / width, 0.5f + seen.y / height);
        }

        // ---------- the trail ----------

        private void Draw(Stream stream, Vector3 start, Vector3 end)
        {
            float age = stream.age;
            float head = Progress(age / stream.travel, stream.outward);
            float tail = Progress((age - (stream.duration - stream.travel)) / stream.travel, stream.outward);

            GetWay(stream, start, end, out Vector3 leave, out Vector3 enter);

            // Where it comes out: a flash on the object, a light that lasts as long as the trail inside the briefcase.
            if (stream.outward && !stream.fromHand)
                DrawInside(stream, start, Mathf.Clamp01(age / 0.05f) * (1f - Mathf.Clamp01((age - stream.duration + stream.travel) / 0.12f)));
            float flash = 1f - Mathf.Clamp01(age / 0.3f);
            if (flash > 0f && !stream.outward)
            {
                Glow(start, start.z * (0.1f + 0.12f * (1f - flash)), stream.color, 0.9f * flash);
                Glow(start, start.z * 0.05f, stream.core, flash);
            }

            if (tail < 1f && head > tail)
            {
                // A wide soft trail with a thin bright heart, and strands turning around it.
                SetLine(stream, start, leave, enter, end, tail, head, 0f, 0f);
                Strip(0.03f, 0.075f, stream.color, 0.5f, false);
                Strip(0.013f, 0.03f, stream.color, 0.9f, false);
                Strip(0.005f, 0.012f, stream.core, 1f, false);
                for (int i = 0; i < Strands; i++)
                {
                    SetLine(stream, start, leave, enter, end, tail, head, 1f, i * Mathf.PI * 2f / Strands);
                    Strip(0.003f, 0.009f, i == 0 ? stream.core : stream.color, 1f, false);
                }

                for (int i = 0; i < Sparks; i++)
                {
                    float s = head - (i + 0.5f) / Sparks * 0.75f - 0.03f * Mathf.Sin(stream.seed + i * 5f);
                    if (s <= tail || s >= 0.98f) continue;
                    Vector3 p = PointAt(stream, start, leave, enter, end, s, 1.7f, i * 2.4f);
                    float twinkle = 0.6f + 0.4f * Mathf.Sin(age * 45f + i * 1.7f);
                    Glow(p, 0.004f + 0.011f * p.z, stream.core, twinkle);
                }

                if (head < 1f)
                {
                    Vector3 front = PointAt(stream, start, leave, enter, end, head, 0f, 0f);
                    Glow(front, 0.025f + 0.05f * front.z, stream.color, 0.9f);
                    Glow(front, 0.01f + 0.02f * front.z, stream.core, 1f);
                }
            }

            // Where it goes in: light while it lasts, and a few sparks jumping out.
            float going = Mathf.Clamp01((age - stream.travel * 0.85f) / 0.06f) * (1f - Mathf.Clamp01((age - stream.duration + 0.05f) / 0.1f));
            if (stream.outward) DrawImpact(stream, end, going);
            else DrawInside(stream, end, going);
            DrawBurst(stream, end, (age - stream.travel) / BurstTime, stream.outward ? Mathf.Max(1f, end.z * 1.3f) : 1f);
        }

        /// <summary>Up out of the briefcase, over the view and away.</summary>
        private void DrawThrown(Stream stream)
        {
            Vector3 start = stream.point;
            Vector3 end = start + new Vector3(start.x * 2.2f, 1.25f, 0.55f);    // above the top of the screen
            Vector3 leave = start + new Vector3(0f, 0.06f, -0.09f);             // first toward the eyes
            Vector3 enter = start + new Vector3(start.x * 0.9f, 0.4f, 0.1f);
            float age = stream.age;
            float x = Mathf.Clamp01(age / stream.travel);
            float head = x * (0.4f + 0.6f * x);
            x = Mathf.Clamp01((age - stream.duration + stream.travel) / stream.travel);
            float tail = x * (0.4f + 0.6f * x);

            float flash = 1f - Mathf.Clamp01(age / 0.3f);
            Glow(start, 0.05f + 0.06f * (1f - flash), stream.color, 0.8f * flash);
            Glow(start, 0.03f * flash, stream.core, flash);
            DrawBurst(stream, start, age / BurstTime, 0.8f);
            if (tail >= 1f || head <= tail) return;

            SetLine(stream, start, leave, enter, end, tail, head, 0f, 0f);
            Strip(0.008f, 0.05f, stream.color, 0.5f, false);
            Strip(0.004f, 0.02f, stream.color, 0.9f, false);
            Strip(0.002f, 0.008f, stream.core, 1f, false);
            for (int i = 0; i < Strands; i++)
            {
                SetLine(stream, start, leave, enter, end, tail, head, 0.8f, i * Mathf.PI * 2f / Strands);
                Strip(0.001f, 0.006f, i == 0 ? stream.core : stream.color, 1f, false);
            }
            if (head >= 1f) return;
            Vector3 front = PointAt(stream, start, leave, enter, end, head, 0f, 0f);
            Glow(front, 0.05f, stream.color, 1f);
            Glow(front, 0.024f, stream.core, 1f);
        }

        private static void GetWay(Stream stream, Vector3 start, Vector3 end, out Vector3 leave, out Vector3 enter)
        {
            float length = Vector3.Distance(start, end);
            Vector3 aboveBriefcase = new Vector3(-0.05f, 0.2f, 0.08f);
            if (!stream.outward)
            {
                // It rises a little, then dives into the opening from above.
                leave = Vector3.Lerp(start, end, 0.35f) + Vector3.up * (0.12f * length);
                enter = end + aboveBriefcase;
            }
            else
            {
                // Up out of the opening, or straight from the palm, and then to the object.
                leave = stream.fromHand ? Vector3.Lerp(start, end, 0.25f) : start + aboveBriefcase;
                enter = Vector3.Lerp(start, end, 0.6f) + Vector3.up * ((stream.fromHand ? 0.04f : 0.1f) * length);
            }
            // As wide on the screen near the hands as near the object
            Vector3 aside = new Vector3(stream.bend.x, stream.bend.y, 0f);
            leave += aside * (leave.z * 0.6f);
            enter += aside * (enter.z * 0.75f);
        }

        // Into the briefcase: slow start, then faster and faster, sucked in. Into the object: thrown, fast at once.
        private static float Progress(float x, bool outward)
        {
            x = Mathf.Clamp01(x);
            return outward ? x * (1.25f - 0.25f * x) : x * (0.35f + 0.65f * x);
        }

        /// <summary>The inside of the briefcase lights up.</summary>
        private void DrawInside(Stream stream, Vector3 p, float amount)
        {
            if (amount <= 0f) return;
            float pulse = 0.85f + 0.15f * Mathf.Sin(stream.age * 40f);
            Glow(p, 0.085f * pulse, stream.color, 0.5f * amount);
            Glow(p + new Vector3(0f, 0.02f, -0.02f), 0.05f * pulse, stream.color, 0.6f * amount);
            Glow(p, 0.028f * pulse, stream.core, amount);
        }

        /// <summary>The object lights up where it is hit.</summary>
        private void DrawImpact(Stream stream, Vector3 p, float amount)
        {
            if (amount <= 0f) return;
            float pulse = 0.85f + 0.15f * Mathf.Sin(stream.age * 40f);
            float size = p.z * pulse;
            Glow(p, 0.16f * size, stream.color, 0.7f * amount);
            Glow(p, 0.06f * size, stream.core, amount);
        }

        private void DrawBurst(Stream stream, Vector3 p, float burst, float scale)
        {
            if (burst <= 0f || burst >= 1f) return;
            for (int i = 0; i < BurstSparks; i++)
            {
                float angle = stream.seed + i * 2.4f;
                float reach = (0.05f + 0.035f * Mathf.Sin(stream.seed * 3f + i * 7f)) * scale;
                Vector3 jump = new Vector3(Mathf.Cos(angle) * 0.8f, 0.55f + 0.45f * Mathf.Sin(angle * 1.3f), -0.25f) * reach;
                Vector3 fall = Vector3.down * (burst * burst * 0.05f * scale);
                Glow(p + jump * (2f - burst) * burst * 1.6f + fall, 0.007f * scale * (1f - burst * 0.6f), stream.core, 1f - burst);
            }
        }

        // ---------- the fusion ----------

        private static readonly Vector3 MeetingPoint = new Vector3(-0.12f, 0.27f, 0.95f);    // seen from the camera: up, so that the ray is seen coming down
        private const float DanceRadius = 0.27f;
        private const float DanceTurns = 2.25f;

        private void DrawFusion(Fusion fusion, Vector3 start, Vector3 end)
        {
            Stream ray = fusion.ray;
            float age = ray.age;

            // The dance: they rise, turn around each other wide and then closer and faster.
            float head = Mathf.Clamp01(age / FuseDance);
            head = head * (0.75f + 0.25f * head);
            float gather = Mathf.Clamp01((age - FuseDance) / FuseMerge);
            float tail = Mathf.Max(0f, head - 0.42f) + gather * 0.42f;
            if (tail < 0.99f)
            {
                cover = TrailCover;
                for (int i = 0; i < 2; i++)
                {
                    for (int k = 0; k < line.Length; k++) line[k] = DancePoint(start, i, Mathf.Lerp(tail, head, k / (float)Segments));
                    Strip(0.02f, 0.045f, fusion.colors[i], 0.55f, false);
                    Strip(0.009f, 0.02f, fusion.colors[i], 0.95f, false);
                    Strip(0.004f, 0.008f, fusion.cores[i], 1f, false);
                    Vector3 front = DancePoint(start, i, head);
                    Glow(front, 0.085f, fusion.colors[i], 0.9f);
                    Glow(front, 0.034f, fusion.cores[i], 1f);
                    for (int k = 0; k < 7; k++)
                    {
                        float s = head - (k + 0.5f) * 0.05f;
                        if (s <= tail) break;
                        Vector3 spark = DancePoint(start, i, s) + new Vector3(Mathf.Sin(k * 5f + age * 9f), Mathf.Cos(k * 3f + age * 7f), 0f) * 0.022f;
                        Glow(spark, 0.011f, fusion.cores[i], 0.8f);
                    }
                }
                DrawInside(ray, start, (1f - head) * Mathf.Clamp01(age / 0.05f) * (ray.fromHand ? 0f : 1f));
            }

            // They close into one: a flash, and what is left has another color.
            float born = Mathf.Clamp01((age - FuseDance * 0.92f) / (FuseMerge * 1.1f));
            float leaving = Mathf.Clamp01((age - FuseDance - FuseMerge) / 0.14f);
            if (born > 0f && leaving < 1f)
            {
                float size = born * (1f + 0.35f * Mathf.Sin(born * Mathf.PI)) * (1f - leaving);
                float flash = Mathf.Sin(Mathf.Clamp01((age - FuseDance * 0.92f) / 0.24f) * Mathf.PI);
                cover = TrailCover;
                Glow(MeetingPoint, 0.3f * size + 0.1f * flash, ray.color, 0.85f);
                Glow(MeetingPoint, 0.24f * flash, ray.core, 0.9f * flash);
                for (int k = 0; k < line.Length; k++)
                {
                    float angle = k / (float)Segments * Mathf.PI * 1.9f - age * 26f;
                    line[k] = MeetingPoint + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.42f, Mathf.Sin(angle) * 0.3f) * (0.155f * size);
                }
                Strip(0.012f * size, 0f, fusion.cores[0], 0.95f, true);
                Heart(MeetingPoint, 0.12f * size, fusion.heart);
                for (int k = 0; k < line.Length; k++)
                {
                    float angle = k / (float)Segments * Mathf.PI * 0.95f + Mathf.PI * 1.02f;
                    line[k] = MeetingPoint + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.42f, Mathf.Sin(angle) * 0.3f) * (0.155f * size);
                }
                Strip(0.012f * size, 0f, fusion.cores[1], 0.95f, true);     // passes in front
            }

            // The ray.
            float shot = age - FuseDance - FuseMerge;
            if (shot <= 0f) return;
            float first = Mathf.Clamp01(shot / FuseShot);
            float last = Mathf.Clamp01((age - ray.duration + FuseShot) / FuseShot);
            if (first > last)
            {
                Vector3 leave = Vector3.Lerp(MeetingPoint, end, 0.3f) + Vector3.up * 0.03f, enter = Vector3.Lerp(MeetingPoint, end, 0.7f);
                cover = 0.6f;
                SetLine(ray, MeetingPoint, leave, enter, end, last, first, 0f, 0f);
                Strip(0.05f, 0.075f, ray.color, 0.95f, false);
                cover = 1f;
                Strip(0.03f, 0.036f, fusion.heart, 1f, false);
                Strip(0.026f, 0.03f, fusion.heart, 1f, false);
                Strip(0.022f, 0.025f, fusion.heart, 1f, false);
                cover = TrailCover;
                for (int i = 0; i < Strands; i++)
                {
                    SetLine(ray, MeetingPoint, leave, enter, end, last, first, 1.5f, i * Mathf.PI * 2f / Strands);
                    Strip(0.003f, 0.008f, i == 0 ? ray.core : ray.color, 1f, false);
                }
                if (first < 1f)
                {
                    Vector3 front = PointAt(ray, MeetingPoint, leave, enter, end, first, 0f, 0f);
                    Glow(front, 0.03f + 0.09f * front.z, ray.color, 0.9f);
                    Heart(front, 0.015f + 0.045f * front.z, fusion.heart);
                }
            }
            cover = TrailCover;
            DrawImpact(ray, end, Mathf.Clamp01((shot - FuseShot * 0.85f) / 0.06f) * (1f - Mathf.Clamp01((age - ray.duration + 0.05f) / 0.1f)));
            DrawBurst(ray, end, (shot - FuseShot) / BurstTime, Mathf.Max(1f, end.z * 1.6f));
        }

        /// <summary>A full ball, that can also be black.</summary>
        private void Heart(Vector3 p, float radius, Color color)
        {
            float before = cover;
            cover = 1f;
            for (int i = 0; i < 3; i++) Glow(p, radius, color, 1f);   // one soft glow alone would let too much through
            cover = before;
        }

        /// <summary>Way of one of the two lights: 0 = start, 1 = the meeting point.</summary>
        private static Vector3 DancePoint(Vector3 start, int which, float s)
        {
            float rise = Mathf.Clamp01(s / 0.42f);
            rise = rise * (2f - rise);
            Vector3 low = start + new Vector3(0f, 0.16f, 0.1f);
            Vector3 middle = Vector3.Lerp(Vector3.Lerp(start, low, rise), Vector3.Lerp(low, MeetingPoint, rise), rise);

            float wide = Mathf.Clamp01(s / 0.36f);
            wide = wide * wide * (3f - 2f * wide);
            float close = Mathf.Clamp01((s - 0.4f) / 0.6f);
            float radius = DanceRadius * wide * (1f - close * close);
            float angle = which * Mathf.PI + Mathf.PI * 0.95f - Mathf.Pow(s, 1.25f) * DanceTurns * Mathf.PI * 2f;
            return middle + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.72f, Mathf.Sin(angle) * 0.7f) * radius;
        }

        // ---------- the ball ----------

        private void DrawBall(Vector3 center)
        {
            Color color = Linear(ballColors[0]);
            Color core = Core(ballColors[0]);
            float size = ballSize * (1f + 0.05f * Mathf.Sin(ballTime * 23f) + 0.03f * Mathf.Sin(ballTime * 41f));
            float shine = Mathf.Clamp01(ballSize * 1.5f);

            Glow(center, 0.15f * size, color, 0.4f * shine);
            Glow(center, 0.08f * size, color, shine);
            Glow(center, 0.065f * size, color, shine);
            Glow(center, 0.036f * size, core, shine);

            // Rings of energy: open circles, each one turning on its own axis.
            for (int i = 0; i < 4; i++)
            {
                float tilt = i * 0.8f + ballTime * (1.3f + 0.4f * i);
                float spin = ballTime * (7f + i) * (i % 2 == 0 ? 1f : -1f);
                Vector3 a = new Vector3(Mathf.Cos(tilt), Mathf.Sin(tilt), 0f);
                Vector3 b = new Vector3(-Mathf.Sin(tilt) * 0.45f, Mathf.Cos(tilt) * 0.45f, 0.89f);
                float radius = (0.052f + 0.006f * i) * size;
                for (int k = 0; k < line.Length; k++)
                {
                    float angle = spin + k / (float)Segments * 4.2f;
                    line[k] = center + (a * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * radius;
                }
                Strip(0.0045f * size, 0f, i % 2 == 0 ? core : color, 0.9f * shine, true);
            }

            // Sparks gathering into it.
            for (int i = 0; i < 12; i++)
            {
                float life = Mathf.Repeat(ballTime * 1.6f + i * 0.37f, 1f);
                float angle = i * 2.4f + life * 2.5f;
                float radius = Mathf.Lerp(0.15f, 0.02f, life * life) * size;
                Vector3 p = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0.35f * Mathf.Sin(i * 1.9f)) * radius;
                Glow(p, 0.0075f * size, core, shine * Mathf.Sin(life * Mathf.PI));
            }

            // The other attributes that will leave with it.
            for (int i = 1; i < ballColors.Count; i++)
            {
                float angle = ballTime * 5f + i * Mathf.PI * 2f / (ballColors.Count - 1);
                Vector3 p = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle) * 0.75f, Mathf.Sin(angle) * 0.5f) * (0.09f * size);
                Glow(p, 0.034f * size, Linear(ballColors[i]), shine);
                Glow(p, 0.013f * size, Core(ballColors[i]), shine);
            }
        }

        /// <summary>One of the balls resting in the briefcase: like the one in the hand, smaller and calmer.</summary>
        private void DrawStored(StoredEnergy energy, int index)
        {
            if (energy.size <= 0.01f) return;
            Color color = Linear(energy.color);
            Color core = Core(energy.color);
            float time = ballTime + index * 1.7f;
            float size = energy.size * (1f + 0.35f * energy.shine) * (1f + 0.04f * Mathf.Sin(time * 6f));
            Vector3 center = energy.position + new Vector3(0f, 0.003f * Mathf.Sin(time * 2.3f), 0f);

            Glow(center, 0.052f * size, color, 0.35f + 0.35f * energy.shine);
            Glow(center, 0.03f * size, color, 1f);
            Glow(center, 0.025f * size, color, 0.9f);
            Glow(center, 0.0135f * size, core, 0.9f);

            float speed = 1f + energy.shine;
            for (int i = 0; i < 2; i++)
            {
                float tilt = i * 1.5f + index + time * 0.7f;
                float spin = time * (2.6f + i) * (i == 0 ? 1f : -1f);
                Vector3 a = new Vector3(Mathf.Cos(tilt), Mathf.Sin(tilt), 0f);
                Vector3 b = new Vector3(-Mathf.Sin(tilt) * 0.45f, Mathf.Cos(tilt) * 0.45f, 0.89f);
                float radius = (0.0205f + 0.003f * i) * size;
                for (int k = 0; k < line.Length; k++)
                {
                    float angle = spin + k / (float)Segments * 4.2f;
                    line[k] = center + (a * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * radius;
                }
                Strip(0.0017f * size, 0f, i == 0 ? core : color, 0.9f, true);
            }

            // Sparks rising from it.
            for (int i = 0; i < 5; i++)
            {
                float life = Mathf.Repeat(time * 0.55f * speed + i * 0.37f, 1f);
                float angle = i * 2.4f + index + life * 2f;
                Vector3 p = center + new Vector3(Mathf.Cos(angle) * 0.02f, 0.045f * life, Mathf.Sin(angle) * 0.02f) * size;
                Glow(p, 0.0032f * size, core, Mathf.Sin(life * Mathf.PI));
            }
        }

        // ---------- shapes ----------

        /// <summary>Point of the way at 's' (0 = start, 1 = end), 'spread' away from its middle, turning around it.</summary>
        private static Vector3 PointAt(Stream stream, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float s, float spread, float phase)
        {
            float r = 1f - s;
            Vector3 p = a * (r * r * r) + b * (3f * r * r * s) + c * (3f * r * s * s) + d * (s * s * s);
            if (spread <= 0f) return p;

            float angle = stream.seed + phase + s * 9f - stream.age * 16f;
            float radius = spread * (0.008f + 0.035f * p.z) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(s));
            return p + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * radius;
        }

        private void SetLine(Stream stream, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float tail, float head, float spread, float phase)
        {
            for (int i = 0; i < line.Length; i++)
                line[i] = PointAt(stream, a, b, c, d, Mathf.Lerp(tail, head, i / (float)Segments), spread, phase);
        }

        /// <summary>
        /// A glowing strip along 'line'. Its width is 'near' plus 'far' for every meter from the camera, so that a trail can
        /// be seen far away too. Thin at the beginning, or at both ends.
        /// </summary>
        private void Strip(float near, float far, Color color, float alpha, bool bothEnds)
        {
            int first = vertices.Count;
            for (int i = 0; i <= Segments; i++)
            {
                float t = i / (float)Segments;
                Vector3 p = line[i];
                Vector3 side = Vector3.Cross(line[i + 1] - line[Mathf.Max(0, i - 1)], p).normalized;

                float width = near + far * p.z;
                float taper = bothEnds ? Mathf.Sin(t * Mathf.PI) : Mathf.Sqrt(Mathf.Clamp01(t * 3f)) * (0.55f + 0.45f * t);
                color.a = alpha * (bothEnds ? taper : Mathf.Clamp01(t * 2.5f));
                vertices.Add(p - side * (width * taper));
                vertices.Add(p + side * (width * taper));
                uvs.Add(new Vector3(0.5f, 0f, cover));
                uvs.Add(new Vector3(0.5f, 1f, cover));
                colors.Add(color);
                colors.Add(color);
                if (i == 0) continue;

                int v = first + i * 2;
                triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
                triangles.Add(v); triangles.Add(v - 1); triangles.Add(v + 1);
            }
        }

        private void Glow(Vector3 p, float radius, Color color, float alpha)
        {
            int v = vertices.Count;
            color.a = Mathf.Clamp01(alpha);
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2, y = i / 2;
                vertices.Add(p + new Vector3((x * 2f - 1f) * radius, (y * 2f - 1f) * radius, 0f));
                uvs.Add(new Vector3(x, y, cover));
                colors.Add(color);
            }
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 1);
            triangles.Add(v + 1); triangles.Add(v + 2); triangles.Add(v + 3);
        }
    }
}
