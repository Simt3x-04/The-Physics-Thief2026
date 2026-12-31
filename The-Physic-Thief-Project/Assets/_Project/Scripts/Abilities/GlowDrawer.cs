using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// Draws effects of light (and of darkness) in the world, built in code at every frame: round glows, strips that always
    /// face the camera and full discs. What is added first is behind. One mesh and one material (PhysicsThiefGlow).
    /// </summary>
    public class GlowDrawer
    {
        private const string ShaderResource = "PhysicsThiefGlow";
        private static Material material;

        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector3> uvs = new List<Vector3>();       // z = how much it covers what is behind
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly GameObject holder;
        private readonly Mesh mesh;
        private readonly MeshRenderer look;
        private Vector3 origin, right, up;

        /// <summary>Position of the camera in this frame.</summary>
        public Vector3 Eye { get; private set; }

        /// <summary>How much what is drawn from now on covers what is behind it: 0 = only adds light, 1 = all.</summary>
        public float Cover { get; set; }

        public GlowDrawer(string name)
        {
            if (material == null)
            {
                Shader shader = Resources.Load<Shader>(ShaderResource);
                if (shader == null) shader = Shader.Find("Sprites/Default");
                material = new Material(shader) { name = "World glow (runtime)" };
            }
            holder = new GameObject(name);
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            look = holder.AddComponent<MeshRenderer>();
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;
        }

        public void Destroy()
        {
            if (holder != null) Object.Destroy(holder);
            if (mesh != null) Object.Destroy(mesh);
        }

        /// <summary>Starts a new frame around 'center'. False if there is no camera to draw for.</summary>
        public bool Begin(Vector3 center)
        {
            vertices.Clear();
            uvs.Clear();
            colors.Clear();
            triangles.Clear();
            Camera view = Camera.main;
            look.enabled = view != null;
            if (view == null) return false;
            Eye = view.transform.position;
            right = view.transform.right;
            up = view.transform.up;
            origin = center;
            holder.transform.position = center;
            return true;
        }

        public void End(float size)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (size * 2f));
        }

        public void Glow(Vector3 p, float radius, Color color, float alpha)
        {
            if (alpha <= 0.003f || radius <= 0f) return;
            color.a = Mathf.Clamp01(alpha);
            int v = vertices.Count;
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2, y = i / 2;
                Add(p + (right * (x * 2f - 1f) + up * (y * 2f - 1f)) * radius, x, y, color);
            }
            triangles.Add(v); triangles.Add(v + 2); triangles.Add(v + 1);
            triangles.Add(v + 1); triangles.Add(v + 2); triangles.Add(v + 3);
        }

        /// <summary>A large soft glow that fades out toward the ground instead of being cut by it.</summary>
        public void Halo(Vector3 p, float radius, Color color, float alpha, float ground)
        {
            const int sides = 28, rings = 7;
            if (alpha <= 0.003f || radius <= 0f) return;
            int v = vertices.Count;
            for (int r = 0; r <= rings; r++)
            {
                float from = r / (float)rings;
                float soft = (1f - from * from) * (1f - from * from);
                for (int i = 0; i <= sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    Vector3 q = p + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * (radius * from);
                    color.a = Mathf.Clamp01(alpha * soft * AboveGround(q.y, ground, p.y));
                    Add(q, 0.5f, 0.5f, color);
                    if (r == 0 || i == 0) continue;
                    int k = v + r * (sides + 1) + i, back = k - sides - 1;
                    triangles.Add(back - 1); triangles.Add(back); triangles.Add(k - 1);
                    triangles.Add(k - 1); triangles.Add(back); triangles.Add(k);
                }
            }
        }

        /// <summary>1 at the height of the middle of the effect and above, 0 on the ground.</summary>
        public static float AboveGround(float y, float ground, float middle)
        {
            float t = Mathf.Clamp01((y - ground) / Mathf.Max(0.1f, middle - ground));
            return t * t * (3f - 2f * t);
        }

        /// <summary>A full disc that faces the camera, with a sharp edge.</summary>
        public void Disc(Vector3 p, float radius, Color color, float alpha)
        {
            const int sides = 48;
            Vector3 toEye = (Eye - p).normalized;
            Vector3 a = Vector3.Cross(up, toEye).normalized, b = Vector3.Cross(toEye, a);
            color.a = Mathf.Clamp01(alpha);
            int v = vertices.Count;
            Add(p, 0.5f, 0.5f, color);
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                Add(p + (a * Mathf.Cos(angle) + b * Mathf.Sin(angle)) * radius, 0.5f, 0.5f, color);
                if (i == 0) continue;
                triangles.Add(v); triangles.Add(v + i); triangles.Add(v + i + 1);
            }
        }

        /// <summary>One flat triangle, the same color all over.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color, float alpha)
        {
            if (alpha <= 0.003f) return;
            color.a = Mathf.Clamp01(alpha);
            int v = vertices.Count;
            Add(a, 0.5f, 0.5f, color);
            Add(b, 0.5f, 0.5f, color);
            Add(c, 0.5f, 0.5f, color);
            triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + 2);
        }

        /// <summary>A strip along the points of 'line' as wide as 'widths', that faces the camera.</summary>
        public void Strip(IReadOnlyList<Vector3> line, IReadOnlyList<float> widths, IReadOnlyList<float> alphas, int count, Color color)
        {
            int first = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                Vector3 p = line[i];
                Vector3 along = line[Mathf.Min(i + 1, count - 1)] - line[Mathf.Max(i - 1, 0)];
                Vector3 side = Vector3.Cross(along, Eye - p).normalized * widths[i];
                Join(first, i, p - side, p + side, color, alphas[i]);
            }
        }

        /// <summary>A strip between two lines: it lies where they are, it does not turn to the camera.</summary>
        public void Band(IReadOnlyList<Vector3> from, IReadOnlyList<Vector3> to, IReadOnlyList<float> alphas, int count, Color color)
        {
            int first = vertices.Count;
            for (int i = 0; i < count; i++) Join(first, i, from[i], to[i], color, alphas[i]);
        }

        private void Join(int first, int i, Vector3 a, Vector3 b, Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            Add(a, 0.5f, 0f, color);
            Add(b, 0.5f, 1f, color);
            if (i == 0) return;
            int v = first + i * 2;
            triangles.Add(v - 2); triangles.Add(v - 1); triangles.Add(v);
            triangles.Add(v); triangles.Add(v - 1); triangles.Add(v + 1);
        }

        private void Add(Vector3 p, float u, float v, Color color)
        {
            vertices.Add(p - origin);
            uvs.Add(new Vector3(u, v, Cover));
            colors.Add(color);
        }

        /// <summary>Height of the ground under a point, for what lies on it.</summary>
        public static float GroundHeight(Vector3 p, float fallback)
        {
            Terrain terrain = Terrain.activeTerrain;
            return terrain != null ? terrain.SampleHeight(p) + terrain.transform.position.y : fallback;
        }
    }
}
