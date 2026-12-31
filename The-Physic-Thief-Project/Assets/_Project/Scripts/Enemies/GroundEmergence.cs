using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// An enemy comes out of the ground: the earth swells and trembles, then it bursts out in a shower of dirt, with a hop.
    /// Until it has landed it neither moves nor attacks, and it cannot be touched. Works with every enemy: it moves the
    /// whole object, not its model. Built in code; the WaveSpawner starts it right after creating the enemy.
    /// </summary>
    public class GroundEmergence : MonoBehaviour
    {
        private const float RiseTime = 0.85f;
        private const float LandTime = 0.28f;
        private const float Hop = 0.35f;            // how high it jumps over the ground
        private const float MoundHeight = 0.32f;
        private const float MoundSinkTime = 1.4f;
        private static readonly Color Earth = new Color(0.42f, 0.27f, 0.15f, 1f);

        private static Mesh moundMesh, clodMesh;
        private static Material earthMaterial;

        private readonly List<Collider> bodies = new List<Collider>();
        private EnemyBase enemy;
        private Rigidbody body;
        private Transform mound;
        private Vector3 surface;        // where the enemy will stand
        private Vector3 ground;         // the point of the ground under it
        private float depthBelow, radius, warning, age;
        private float nextCrumble;
        private bool burst, landed;

        /// <summary>'warning' = seconds the ground trembles before the enemy bursts out.</summary>
        public static void Begin(EnemyBase enemy, float warning)
        {
            enemy.gameObject.AddComponent<GroundEmergence>().Hide(enemy, warning);
        }

        private void Hide(EnemyBase owner, float seconds)
        {
            enemy = owner;
            warning = seconds;
            body = GetComponent<Rigidbody>();
            surface = transform.position;

            Bounds size = new Bounds(surface, Vector3.zero);
            foreach (Collider part in GetComponentsInChildren<Collider>())
            {
                if (!part.enabled || part.isTrigger) continue;
                if (bodies.Count == 0) size = part.bounds;
                else size.Encapsulate(part.bounds);
                bodies.Add(part);
            }
            foreach (Renderer look in GetComponentsInChildren<Renderer>())
                if (look.enabled) size.Encapsulate(look.bounds);
            foreach (Collider part in bodies) part.enabled = false;

            ground = new Vector3(surface.x, bodies.Count > 0 ? size.min.y : surface.y, surface.z);
            depthBelow = size.max.y - ground.y + MoundHeight + 0.2f;
            radius = Mathf.Clamp(Mathf.Max(size.extents.x, size.extents.z), 0.5f, 1.1f);

            enemy.IsEmerging = true;
            if (body != null) body.isKinematic = true;
            Place(-depthBelow);
            CreateMound();
        }

        private void Update()
        {
            if (landed)
            {
                SinkMound();
                return;
            }
            if (enemy.IsDead)
            {
                Land();
                return;
            }

            age += Time.deltaTime;
            if (age < warning)
            {
                // The earth swells, shaking harder and harder
                float swell = age / warning;
                float shake = 0.05f * swell * Mathf.Sin(age * 70f);
                mound.position = ground + new Vector3(shake, 0f, shake * 0.6f);
                mound.localScale = new Vector3(radius, MoundHeight * swell * (1f + 0.12f * Mathf.Sin(age * 45f)), radius) * (0.6f + 0.4f * swell);
                if (age >= nextCrumble)
                {
                    nextCrumble = age + 0.13f;
                    Clods(ground + Vector3.up * (MoundHeight * swell * 0.6f), 2, 1.3f, 0.6f);
                }
                return;
            }

            if (!burst)
            {
                burst = true;
                DeathPuff.Spawn(ground + Vector3.up * 0.3f, radius * 1.5f, new Color(0.62f, 0.45f, 0.29f, 0.9f));
                Clods(ground + Vector3.up * 0.2f, 16, 4.2f, 1f);
                mound.position = ground;
                mound.localScale = new Vector3(radius * 1.15f, MoundHeight * 0.55f, radius * 1.15f);
            }

            float t = age - warning;
            if (t < RiseTime)
            {
                // Fast at first, slowing down up to the top of the hop
                float up = 1f - t / RiseTime;
                Place(Mathf.Lerp(Hop, -depthBelow, up * up));
            }
            else if (t < RiseTime + LandTime)
            {
                float down = (t - RiseTime) / LandTime;
                Place(Hop * (1f - down * down));
            }
            else Land();
        }

        private void Place(float height)
        {
            transform.position = surface + Vector3.up * height;
            if (body != null) body.position = transform.position;
        }

        private void Land()
        {
            landed = true;
            age = 0f;
            Place(0f);
            foreach (Collider part in bodies)
                if (part != null) part.enabled = !enemy.IsDead;
            if (body != null) body.isKinematic = enemy.IsDead;
            enemy.IsEmerging = false;
        }

        private void SinkMound()
        {
            age += Time.deltaTime;
            if (mound != null)
            {
                float left = 1f - Mathf.Clamp01(age / MoundSinkTime);
                mound.localScale = new Vector3(radius * 1.15f, MoundHeight * 0.55f * left, radius * 1.15f);
            }
            if (age >= MoundSinkTime) Destroy(this);
        }

        private void OnDestroy()
        {
            if (mound != null) Destroy(mound.gameObject);
        }

        // ---------- the earth ----------

        private void CreateMound()
        {
            var heap = new GameObject("Mound");
            mound = heap.transform;
            mound.position = ground;
            mound.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            mound.localScale = new Vector3(radius, 0.01f, radius) * 0.6f;
            heap.AddComponent<MeshFilter>().sharedMesh = MoundMesh();
            heap.AddComponent<MeshRenderer>().sharedMaterial = EarthMaterial();
        }

        /// <summary>Little lumps of earth thrown up in the air.</summary>
        private static void Clods(Vector3 position, int count, float speed, float size)
        {
            var thrown = new GameObject("Clods");
            thrown.transform.position = position;
            thrown.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);     // the cone points up
            var particles = thrown.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.95f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f * size, 0.15f * size);
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.gravityModifier = 1.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.3f;

            ParticleSystem.SizeOverLifetimeModule shrink = particles.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f)));

            var look = thrown.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Mesh;
            look.mesh = ClodMesh();
            look.sharedMaterial = EarthMaterial();
            particles.Play();
        }

        private static Material EarthMaterial()
        {
            if (earthMaterial != null) return earthMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            earthMaterial = new Material(shader) { name = "Earth (runtime)", color = Earth };
            if (earthMaterial.HasProperty("_Smoothness")) earthMaterial.SetFloat("_Smoothness", 0f);
            return earthMaterial;
        }

        /// <summary>A lumpy heap with radius 1 and height 1; its edge goes a little under the ground.</summary>
        private static Mesh MoundMesh()
        {
            if (moundMesh != null) return moundMesh;
            const int rings = 5, sides = 14;
            var vertices = new List<Vector3> { Vector3.up };
            for (int r = 1; r <= rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    float angle = s * Mathf.PI * 2f / sides, from = r / (float)rings;
                    float lump = 1f + 0.13f * Mathf.Sin(angle * 3f + r) + 0.08f * Mathf.Sin(angle * 7f + r * 2f);
                    float high = Mathf.Cos(from * Mathf.PI * 0.5f) * (1f + 0.15f * Mathf.Sin(angle * 5f + r * 3f)) - 0.12f * from;
                    vertices.Add(new Vector3(Mathf.Cos(angle) * from * lump, high, Mathf.Sin(angle) * from * lump));
                }
            var triangles = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                triangles.AddRange(new[] { 0, 1 + next, 1 + s });
                for (int r = 0; r < rings - 1; r++)
                {
                    int a = 1 + r * sides + s, b = 1 + r * sides + next;
                    triangles.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                }
            }
            return moundMesh = Faceted("Mound", vertices, triangles);
        }

        private static Mesh ClodMesh()
        {
            if (clodMesh != null) return clodMesh;
            var vertices = new List<Vector3>
            {
                new Vector3(0f, 0.55f, 0.05f), new Vector3(0.5f, 0f, 0.1f), new Vector3(0.05f, -0.05f, 0.5f),
                new Vector3(-0.55f, 0.05f, 0f), new Vector3(0f, 0f, -0.45f), new Vector3(0.05f, -0.45f, 0f)
            };
            var triangles = new List<int> { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 };
            return clodMesh = Faceted("Clod", vertices, triangles);
        }

        // Every triangle with its own corners: flat faces, like the rest of the island
        private static Mesh Faceted(string meshName, List<Vector3> points, List<int> triangles)
        {
            var corners = new Vector3[triangles.Count];
            var order = new int[triangles.Count];
            for (int i = 0; i < order.Length; i++)
            {
                corners[i] = points[triangles[i]];
                order[i] = i;
            }
            var mesh = new Mesh { name = meshName, vertices = corners, triangles = order };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
