using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Items
{
    /// <summary>
    /// The apple held in the first-person hand while Gino eats it. It is built from the meshes and materials of the apple
    /// on the tree, and every Bite() really cuts a piece out of it, until only the core is left.
    /// Each bite is a group of small spheres (teeth marks). The points of the mesh that fall inside a sphere are pushed
    /// toward the center of the apple, but never deeper than the core. Purely visual: no colliders, no gameplay.
    /// </summary>
    public class BittenApple
    {
        private const int Subdivisions = 8;      // the apple on the tree has few triangles: too few to cut a bite
        private const int RampSize = 256;
        private const float ColorSharpness = 6f;
        private const float Rim = 0.05f;         // the flesh starts a little outside the bite: a clean edge on the skin

        private static readonly Color Flesh = new Color(1f, 0.97f, 0.80f);
        private static readonly Color FleshEdge = new Color(0.98f, 0.87f, 0.56f);

        private readonly GameObject root;
        private readonly GameObject leaf;
        private readonly Mesh mesh;
        private readonly Material material;
        private readonly Texture2D ramp;
        private readonly Vector3[] skin;         // the whole apple
        private readonly Vector3[] points;       // the apple as it is now
        private readonly Vector2[] uv;           // x = 0.5 is the edge of a bite: below it is skin, above it is flesh
        private readonly float[] cut;            // how deep each point is inside the bites (negative = outside)
        private readonly float radius;

        public Transform Transform => root.transform;
        public int BiteCount { get; private set; }

        /// <summary>Copies the look of "source" (the visual of an AppleItem). Returns null if it has no usable mesh.</summary>
        public static BittenApple Create(Transform source, Transform parent, int layer)
        {
            if (source == null) return null;

            // The biggest mesh is the body of the apple, the others are stem and leaf.
            MeshFilter body = null;
            float biggest = 0f;
            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<MeshRenderer>() == null) continue;
                float size = filter.sharedMesh.bounds.size.sqrMagnitude;
                if (size <= biggest) continue;
                biggest = size;
                body = filter;
            }
            if (body == null || !body.sharedMesh.isReadable) return null;
            return new BittenApple(source, body, parent, layer);
        }

        private BittenApple(Transform source, MeshFilter body, Transform parent, int layer)
        {
            root = new GameObject("BittenApple") { layer = layer };
            root.transform.SetParent(parent, false);

            foreach (MeshFilter filter in source.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer original = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || original == null) continue;

                GameObject part = new GameObject(filter.name) { layer = layer };
                part.transform.SetParent(root.transform, false);
                Matrix4x4 toSource = source.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                part.transform.localPosition = toSource.GetColumn(3);
                part.transform.localRotation = toSource.rotation;
                part.transform.localScale = toSource.lossyScale;

                MeshRenderer renderer = part.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                MeshFilter partFilter = part.AddComponent<MeshFilter>();
                if (filter != body)
                {
                    partFilter.sharedMesh = filter.sharedMesh;
                    renderer.sharedMaterials = original.sharedMaterials;
                    if (filter.name.Contains("Leaf")) leaf = part;
                    continue;
                }

                mesh = Subdivide(filter.sharedMesh, out skin);
                partFilter.sharedMesh = mesh;
                material = new Material(original.sharedMaterial);
                Color red = material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : Color.red;
                ramp = MakeRamp(red);
                material.SetTexture("_BaseMap", ramp);
                material.SetColor("_BaseColor", Color.white);
                renderer.sharedMaterial = material;
            }

            points = (Vector3[])skin.Clone();
            uv = new Vector2[skin.Length];
            cut = new float[skin.Length];
            Vector3 extents = mesh.bounds.extents;
            radius = Mathf.Max(extents.x, extents.z);
            Restore();
        }

        /// <summary>Makes the apple whole again.</summary>
        public void Restore()
        {
            BiteCount = 0;
            skin.CopyTo(points, 0);
            for (int i = 0; i < cut.Length; i++)
            {
                cut[i] = -1f;
                uv[i] = Vector2.zero;
            }
            if (leaf != null) leaf.SetActive(true);
            Upload();
        }

        /// <summary>
        /// Takes one bite. "direction" points from the center of the apple to the middle of the bite (apple space, y = stem),
        /// "size" is relative to the radius of the apple.
        /// </summary>
        public void Bite(Vector3 direction, float size = 0.62f)
        {
            Carve(direction, size);
            BiteCount++;
            Upload();
        }

        /// <summary>The last bite: everything that is left around the core goes too.</summary>
        public void BiteToCore()
        {
            for (int ring = -1; ring <= 1; ring++)
                for (int i = 0; i < 6; i++)
                    Carve(Quaternion.Euler(0f, i * 60f + ring * 30f, 0f) * new Vector3(0f, ring * 0.42f, 1f), 0.66f);
            if (leaf != null) leaf.SetActive(false);
            BiteCount++;
            Upload();
        }

        public void SetVisible(bool visible) => root.SetActive(visible);

        public void Destroy()
        {
            Object.Destroy(root);
            Object.Destroy(mesh);
            Object.Destroy(material);
            Object.Destroy(ramp);
        }

        private void Carve(Vector3 direction, float size)
        {
            direction.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            Vector3 up = Vector3.Cross(direction, side);
            float r = size * radius;

            // One mouthful and the marks of the teeth along its upper and lower edge
            CutSphere(direction * radius, r);
            for (int row = -1; row <= 1; row += 2)
                for (int i = -1; i <= 1; i++)
                {
                    Vector3 offset = side * (i * 0.52f) + up * (row * (0.70f - 0.14f * Mathf.Abs(i)));
                    CutSphere(direction * (radius * 0.98f) + offset * r, r * 0.42f);
                }
        }

        private void CutSphere(Vector3 center, float r)
        {
            for (int i = 0; i < skin.Length; i++)
            {
                float full = skin[i].magnitude;
                if (full < 1e-5f) continue;
                Vector3 dir = skin[i] / full;

                float inside = (r - Vector3.Distance(skin[i], center)) / radius;
                float core = Mathf.Min(full, CoreRadius(dir));
                // At the top and bottom the core reaches the skin, which stays on it
                float limit = Mathf.Min(inside, (full - core) / radius - Rim);
                if (limit > cut[i]) cut[i] = limit;
                if (inside <= 0f) continue;

                // Where the line from the center of the apple enters the sphere
                float along = Vector3.Dot(dir, center);
                float d = along * along - center.sqrMagnitude + r * r;
                if (d <= 0f) continue;
                float depth = Mathf.Max(core, along - Mathf.Sqrt(d));
                if (depth < points[i].magnitude) points[i] = dir * depth;
            }
        }

        /// <summary>Distance from the center to the surface of the core: a thin column, wider at the two ends.</summary>
        private float CoreRadius(Vector3 dir)
        {
            float flat = Mathf.Sqrt(Mathf.Max(1e-4f, 1f - dir.y * dir.y));
            return radius * Mathf.Lerp(0.24f, 0.46f, dir.y * dir.y) / flat;
        }

        private void Upload()
        {
            for (int i = 0; i < uv.Length; i++) uv[i].x = Mathf.Clamp01(0.5f + (cut[i] + Rim) * ColorSharpness * 0.5f);
            mesh.vertices = points;
            mesh.uv = uv;
            mesh.RecalculateNormals();
        }

        private static Texture2D MakeRamp(Color red)
        {
            Texture2D texture = new Texture2D(RampSize, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int i = 0; i < RampSize; i++)
            {
                float x = (i + 0.5f) / RampSize;
                texture.SetPixel(i, 0, x < 0.5f ? red : Color.Lerp(FleshEdge, Flesh, (x - 0.5f) / 0.12f));
            }
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>Splits every triangle in Subdivisions x Subdivisions flat pieces: same shape, more points.</summary>
        private static Mesh Subdivide(Mesh source, out Vector3[] vertices)
        {
            Vector3[] v = source.vertices;
            int[] t = source.triangles;
            List<Vector3> outV = new List<Vector3>();
            List<int> outT = new List<int>();
            Dictionary<Vector3Int, int> known = new Dictionary<Vector3Int, int>();   // shared points: no cracks

            int Add(Vector3 p)
            {
                Vector3Int key = Vector3Int.RoundToInt(p * 20000f);
                if (known.TryGetValue(key, out int index)) return index;
                known[key] = outV.Count;
                outV.Add(p);
                return outV.Count - 1;
            }

            const int n = Subdivisions;
            for (int k = 0; k < t.Length; k += 3)
            {
                Vector3 a = v[t[k]], ab = (v[t[k + 1]] - a) / n, ac = (v[t[k + 2]] - a) / n;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n - i; j++)
                    {
                        int p = Add(a + ab * i + ac * j), q = Add(a + ab * (i + 1) + ac * j), r = Add(a + ab * i + ac * (j + 1));
                        outT.Add(p); outT.Add(q); outT.Add(r);
                        if (j >= n - i - 1) continue;
                        outT.Add(q); outT.Add(Add(a + ab * (i + 1) + ac * (j + 1))); outT.Add(r);
                    }
            }

            vertices = outV.ToArray();
            Mesh mesh = new Mesh { name = "BittenApple" };
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.triangles = outT.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
