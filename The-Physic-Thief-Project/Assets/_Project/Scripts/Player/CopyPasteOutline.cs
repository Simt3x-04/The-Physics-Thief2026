using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PhysicsThief.Properties;

namespace PhysicsThief.Player
{
    /// <summary>
    /// Shows a thin outline only during the copy / paste moment, never as a permanent highlight:
    /// - green on the object scanned with right click (the one you can copy from), with a short pulse when a copy succeeds;
    /// - blue on the object that receives a paste (for a short time after the paste, and while aiming a Velocity paste).
    /// Added automatically by PlayerScanner, so no scene setup is needed. Colors and widths can be tuned in the Inspector
    /// while playing (the component appears next to PlayerScanner).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerScanner))]
    public class CopyPasteOutline : MonoBehaviour
    {
        private const string ShaderResource = "PhysicsThiefOutline";
        private const string CopyName = "CopyPasteOutline (auto)";

        [Header("Colors")]
        [SerializeField] private Color copyColor = new Color(0.25f, 1f, 0.25f, 1f);
        [SerializeField] private Color pasteColor = new Color(0.2f, 0.6f, 1f, 1f);

        [Header("Width (pixels at 1080p)")]
        [SerializeField, Range(0.5f, 10f)] private float width = 3f;
        [Tooltip("Extra width of the short pulse played when a copy succeeds.")]
        [SerializeField, Range(0f, 10f)] private float copyPulseExtraWidth = 3f;
        [SerializeField] private float copyPulseTime = 0.25f;

        [Header("Paste")]
        [Tooltip("How long the blue outline stays on the object after a paste (seconds).")]
        [SerializeField] private float pasteShowTime = 0.8f;
        [Tooltip("The last part of that time, during which the outline gets thinner and disappears.")]
        [SerializeField] private float pasteFadeTime = 0.3f;

        private static Material maskMaterial;
        private static Material outlineMaterial;
        private static bool shaderMissingLogged;
        private static readonly Dictionary<Mesh, Mesh> smoothMeshes = new Dictionary<Mesh, Mesh>();
        private static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int WidthId = Shader.PropertyToID("_OutlineWidth");

        private PlayerScanner scanner;
        private readonly List<Entry> entries = new List<Entry>();
        private MaterialPropertyBlock block;

        private class Entry
        {
            public PhysicalObject target;
            public ObjectOutline outline;
            public float copyPulseUntil = -1f;
            public float pasteUntil = -1f;
        }

        private void Awake()
        {
            scanner = GetComponent<PlayerScanner>();
            block = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            scanner.OnPropertyCopied += HandleCopied;
            scanner.OnPastedOnto += HandlePasted;
        }

        private void OnDisable()
        {
            scanner.OnPropertyCopied -= HandleCopied;
            scanner.OnPastedOnto -= HandlePasted;
            for (int i = entries.Count - 1; i >= 0; i--) RemoveAt(i);
        }

        private void HandleCopied(AttributeType type)
        {
            Entry entry = GetOrCreate(scanner.CurrentTarget);
            if (entry != null) entry.copyPulseUntil = Time.time + copyPulseTime;
        }

        private void HandlePasted(PhysicalObject target)
        {
            Entry entry = GetOrCreate(target);
            if (entry != null) entry.pasteUntil = Time.time + pasteShowTime;
        }

        private void LateUpdate()
        {
            PhysicalObject copyTarget = scanner.CurrentTarget;   // only set while right click is held on an object
            PhysicalObject aimTarget = scanner.AimTarget;        // only set while aiming a Velocity paste
            GetOrCreate(copyTarget);
            GetOrCreate(aimTarget);

            float now = Time.time;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                Entry e = entries[i];
                if (e.target == null) { RemoveAt(i); continue; }   // destroyed (burned, killed...)

                bool aiming = ReferenceEquals(e.target, aimTarget);
                bool pasting = aiming || now < e.pasteUntil;
                bool copying = ReferenceEquals(e.target, copyTarget) || now < e.copyPulseUntil;

                Color color;
                float w;
                if (pasting)
                {
                    color = pasteColor;
                    float left = e.pasteUntil - now;
                    w = (!aiming && pasteFadeTime > 0f && left < pasteFadeTime) ? width * Mathf.Clamp01(left / pasteFadeTime) : width;
                }
                else if (copying)
                {
                    color = copyColor;
                    float pulse = copyPulseTime > 0f ? Mathf.Clamp01((e.copyPulseUntil - now) / copyPulseTime) : 0f;
                    w = width + copyPulseExtraWidth * pulse;
                }
                else
                {
                    RemoveAt(i);
                    continue;
                }

                block.SetColor(ColorId, color);
                block.SetFloat(WidthId, w);
                e.outline.Sync(block);
            }
        }

        private Entry GetOrCreate(PhysicalObject target)
        {
            if (target == null) return null;
            foreach (Entry e in entries)
            {
                if (ReferenceEquals(e.target, target)) return e;
            }

            if (!LoadMaterials()) return null;

            var entry = new Entry { target = target, outline = new ObjectOutline(target, maskMaterial, outlineMaterial) };
            entries.Add(entry);
            return entry;
        }

        private void RemoveAt(int index)
        {
            entries[index].outline.Dispose();
            entries.RemoveAt(index);
        }

        private static bool LoadMaterials()
        {
            if (maskMaterial != null && outlineMaterial != null) return true;

            Shader shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null)
            {
                if (!shaderMissingLogged) Debug.LogWarning("[CopyPasteOutline] Shader 'Resources/" + ShaderResource + "' not found: no outline.");
                shaderMissingLogged = true;
                return false;
            }

            // Drawn first: marks every pixel covered by the object (all its parts) in the stencil buffer, invisibly.
            maskMaterial = new Material(shader) { name = "CopyPasteOutline Mask (runtime)", hideFlags = HideFlags.HideAndDontSave };
            maskMaterial.SetFloat("_StencilComp", (float)CompareFunction.Always);
            maskMaterial.SetFloat("_StencilPass", (float)StencilOp.Replace);
            maskMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
            maskMaterial.SetFloat("_ColorMask", 0f);
            maskMaterial.SetFloat("_OutlineWidth", 0f);
            maskMaterial.renderQueue = (int)RenderQueue.Transparent + 100;

            // Drawn after all masks: the enlarged object, only outside the marked pixels, so only the outer ring shows.
            outlineMaterial = new Material(shader) { name = "CopyPasteOutline (runtime)", hideFlags = HideFlags.HideAndDontSave };
            outlineMaterial.SetFloat("_StencilComp", (float)CompareFunction.NotEqual);
            outlineMaterial.SetFloat("_StencilPass", (float)StencilOp.Keep);
            // Always on top: otherwise the floor in front of an object would cut the ring at its feet.
            outlineMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
            outlineMaterial.SetFloat("_ColorMask", 15f);
            outlineMaterial.renderQueue = (int)RenderQueue.Transparent + 110;
            return true;
        }

        /// <summary>
        /// A copy of the mesh with averaged normals, so that hard edges (cubes, low poly props) give a closed outline
        /// instead of separate pieces. Meshes without Read/Write enabled are used as they are.
        /// </summary>
        private static Mesh GetOutlineMesh(Mesh source)
        {
            if (source == null) return null;
            if (smoothMeshes.TryGetValue(source, out Mesh cached) && cached != null) return cached;
            if (!source.isReadable) return source;

            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            if (normals == null || normals.Length != vertices.Length) return source;

            var sums = new Dictionary<Vector3, Vector3>(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                sums.TryGetValue(vertices[i], out Vector3 sum);
                sums[vertices[i]] = sum + normals[i];
            }
            var smooth = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 n = sums[vertices[i]];
                smooth[i] = n.sqrMagnitude > 1e-8f ? n.normalized : normals[i];
            }

            Mesh copy = Instantiate(source);
            copy.name = source.name + " (outline)";
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.normals = smooth;
            smoothMeshes[source] = copy;
            return copy;
        }

        /// <summary>
        /// The outline renderers of one object: for each of its mesh renderers, one invisible mask copy and one
        /// outline copy (children of that renderer), removed when the highlight ends.
        /// </summary>
        private class ObjectOutline
        {
            private readonly List<Renderer> sources = new List<Renderer>();
            private readonly List<Renderer> masks = new List<Renderer>();
            private readonly List<Renderer> copies = new List<Renderer>();

            public ObjectOutline(PhysicalObject target, Material mask, Material outline)
            {
                foreach (Renderer source in target.GetComponentsInChildren<Renderer>())
                {
                    if (source.gameObject.name == CopyName) continue;   // an outline of another highlight

                    Mesh mesh;
                    if (source is MeshRenderer meshRenderer)
                    {
                        if (meshRenderer.isPartOfStaticBatch) continue;   // its mesh is the combined level mesh
                        MeshFilter filter = source.GetComponent<MeshFilter>();
                        mesh = filter != null ? GetOutlineMesh(filter.sharedMesh) : null;
                    }
                    else if (source is SkinnedMeshRenderer skinned)
                    {
                        mesh = GetOutlineMesh(skinned.sharedMesh);
                    }
                    else
                    {
                        continue;   // particles, lines, sprites, UI: no outline
                    }
                    if (mesh == null) continue;

                    sources.Add(source);
                    masks.Add(CreateCopy(source, mesh, mask));
                    copies.Add(CreateCopy(source, mesh, outline));
                }
            }

            private static Renderer CreateCopy(Renderer source, Mesh mesh, Material material)
            {
                var go = new GameObject(CopyName);
                go.layer = source.gameObject.layer;
                go.transform.SetParent(source.transform, false);

                Renderer copy;
                if (source is SkinnedMeshRenderer skinned)
                {
                    var skinnedCopy = go.AddComponent<SkinnedMeshRenderer>();
                    skinnedCopy.sharedMesh = mesh;
                    skinnedCopy.bones = skinned.bones;
                    skinnedCopy.rootBone = skinned.rootBone;
                    skinnedCopy.localBounds = skinned.localBounds;
                    skinnedCopy.updateWhenOffscreen = skinned.updateWhenOffscreen;
                    skinnedCopy.quality = skinned.quality;
                    copy = skinnedCopy;
                }
                else
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    copy = go.AddComponent<MeshRenderer>();
                }

                copy.sharedMaterials = Repeat(material, mesh.subMeshCount);
                copy.shadowCastingMode = ShadowCastingMode.Off;
                copy.receiveShadows = false;
                copy.lightProbeUsage = LightProbeUsage.Off;
                copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
                copy.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                copy.renderingLayerMask = source.renderingLayerMask;
                return copy;
            }

            /// <summary>Follows the object (hidden / flickering renderers, blend shapes) and applies color and width.</summary>
            public void Sync(MaterialPropertyBlock block)
            {
                for (int i = 0; i < copies.Count; i++)
                {
                    Renderer source = sources[i];
                    if (source == null) continue;

                    Follow(source, masks[i]);
                    Follow(source, copies[i]);
                    if (copies[i] != null) copies[i].SetPropertyBlock(block);   // color and width: outline only, the mask stays at 0
                }
            }

            private static void Follow(Renderer source, Renderer copy)
            {
                if (copy == null) return;
                copy.enabled = source.enabled;
                if (source is SkinnedMeshRenderer skinned && copy is SkinnedMeshRenderer skinnedCopy && skinned.sharedMesh != null)
                {
                    int count = Mathf.Min(skinned.sharedMesh.blendShapeCount, skinnedCopy.sharedMesh.blendShapeCount);
                    for (int b = 0; b < count; b++) skinnedCopy.SetBlendShapeWeight(b, skinned.GetBlendShapeWeight(b));
                }
            }

            public void Dispose()
            {
                foreach (Renderer copy in copies)
                {
                    if (copy != null) UnityEngine.Object.Destroy(copy.gameObject);
                }
                foreach (Renderer mask in masks)
                {
                    if (mask != null) UnityEngine.Object.Destroy(mask.gameObject);
                }
                copies.Clear();
                masks.Clear();
                sources.Clear();
            }

            private static Material[] Repeat(Material material, int count)
            {
                var materials = new Material[Mathf.Max(1, count)];
                for (int i = 0; i < materials.Length; i++) materials[i] = material;
                return materials;
            }
        }
    }
}
