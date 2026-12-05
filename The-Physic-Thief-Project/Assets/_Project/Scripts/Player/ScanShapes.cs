using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PhysicsThief.Core;
using PhysicsThief.Properties;

namespace PhysicsThief.Player
{
    /// <summary>
    /// The visible shape of a scannable object. Physics colliders are mostly boxes with a lot of empty air in them (a
    /// campfire, a rock), so the scanner also asks whether the crosshair is really on the model.
    /// The model's meshes are tested through hidden mesh colliders kept far below the map: the ray is moved into their
    /// space, so they never touch the game's physics and follow objects that move or spin.
    /// </summary>
    internal sealed class ScanShapes
    {
        public enum Result
        {
            Unknown,   // no usable shape: only the physics collider can tell
            Hit,
            Miss
        }

        private const int MaxTriangles = 80000;      // denser models would stall the game while their shape is prepared
        private static readonly Vector3 Storage = new Vector3(0f, -5000f, 0f);

        private readonly Dictionary<PhysicalObject, MeshFilter[]> parts = new Dictionary<PhysicalObject, MeshFilter[]>();
        private readonly Dictionary<(Mesh, Vector3), MeshCollider> proxies = new Dictionary<(Mesh, Vector3), MeshCollider>();
        private Transform container;

        /// <summary>
        /// Casts the ray against the visible model of the object. 'distance' is only meaningful for a Hit.
        /// </summary>
        public Result Raycast(PhysicalObject target, Ray ray, float maxDistance, out float distance)
        {
            distance = float.MaxValue;
            MeshFilter[] meshes = GetParts(target);
            if (meshes.Length == 0) return Result.Unknown;

            Vector3 end = ray.origin + ray.direction * maxDistance;
            bool tested = false;
            foreach (MeshFilter part in meshes)
            {
                if (part == null || !part.gameObject.activeInHierarchy) continue;
                MeshCollider proxy = GetProxy(part);
                tested = true;

                Transform real = part.transform;
                Vector3 from = proxy.transform.TransformPoint(real.InverseTransformPoint(ray.origin));
                Vector3 to = proxy.transform.TransformPoint(real.InverseTransformPoint(end));
                float length = Vector3.Distance(from, to);
                if (length <= 0f) continue;

                if (proxy.Raycast(new Ray(from, (to - from) / length), out RaycastHit hit, length))
                {
                    distance = Mathf.Min(distance, hit.distance / length * maxDistance);
                }
            }

            if (!tested) return Result.Unknown;
            return distance < float.MaxValue ? Result.Hit : Result.Miss;
        }

        public void Dispose()
        {
            if (container != null) Object.Destroy(container.gameObject);
            proxies.Clear();
            parts.Clear();
        }

        private MeshFilter[] GetParts(PhysicalObject target)
        {
            if (parts.TryGetValue(target, out MeshFilter[] cached)) return cached;

            var found = new List<MeshFilter>();
            // Living things keep their generous collider: they move, and aiming at them must stay easy.
            // Objects that come with mesh colliders (the train) are already accurate.
            if (target.GetComponent<HealthComponent>() == null && !HasMeshCollider(target))
            {
                // With levels of detail only the most detailed one counts.
                var skipped = new HashSet<Renderer>();
                foreach (LODGroup group in target.GetComponentsInChildren<LODGroup>())
                {
                    LOD[] levels = group.GetLODs();
                    for (int i = 1; i < levels.Length; i++) skipped.UnionWith(levels[i].renderers);
                    if (levels.Length > 0) skipped.ExceptWith(levels[0].renderers);
                }

                foreach (MeshFilter filter in target.GetComponentsInChildren<MeshFilter>())
                {
                    if (!filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled || skipped.Contains(renderer)) continue;
                    if (filter.GetComponentInParent<PhysicalObject>() != target || !IsUsable(filter.sharedMesh)) continue;
                    // Static batching replaces the mesh with a merged one: the real shape is gone, the collider decides.
                    if (renderer.isPartOfStaticBatch)
                    {
                        found.Clear();
                        break;
                    }
                    // Flames, glows and the like are see-through: aiming past them must reach what is behind.
                    Material material = renderer.sharedMaterial;
                    if (material != null && material.renderQueue >= (int)RenderQueue.Transparent) continue;
                    found.Add(filter);
                }
            }

            MeshFilter[] result = found.ToArray();
            parts[target] = result;
            return result;
        }

        private static bool HasMeshCollider(PhysicalObject target)
        {
            foreach (MeshCollider c in target.GetComponentsInChildren<MeshCollider>())
            {
                if (c.enabled) return true;   // imported models often carry a disabled one
            }
            return false;
        }

        private static bool IsUsable(Mesh mesh)
        {
            // A mesh without Read/Write cannot become a collider while the game runs.
            if (mesh == null || !mesh.isReadable) return false;

            long indices = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            return indices > 0 && indices / 3 <= MaxTriangles;
        }

        private MeshCollider GetProxy(MeshFilter part)
        {
            // Rounded: the scale read from a spinning object wobbles in the last digits.
            Vector3 scale = part.transform.lossyScale;
            scale = new Vector3(Mathf.Round(scale.x * 1000f), Mathf.Round(scale.y * 1000f), Mathf.Round(scale.z * 1000f)) / 1000f;
            var key = (part.sharedMesh, scale);
            if (proxies.TryGetValue(key, out MeshCollider proxy) && proxy != null) return proxy;

            if (container == null)
            {
                container = new GameObject("ScanShapes (hidden)").transform;
                container.position = Storage;
            }
            var holder = new GameObject(key.Item1.name) { layer = 2 };   // Ignore Raycast
            holder.transform.SetParent(container, false);
            holder.transform.localScale = key.Item2;
            proxy = holder.AddComponent<MeshCollider>();
            proxy.sharedMesh = key.Item1;
            proxies[key] = proxy;
            return proxy;
        }
    }
}
