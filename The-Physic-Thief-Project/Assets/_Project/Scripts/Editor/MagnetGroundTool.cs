using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Makes a placed object (the big U magnet) look like it crashed into the ground:
    /// menu  Tools > Physics Thief > Magnet > Plant Selected Magnet In Ground.
    ///
    /// HOW TO USE:
    ///   1. Place the magnet upright (legs down) where you want it, at the size you want.
    ///   2. Select it and run the menu item.
    ///      - It leans the magnet a little and sinks the legs into the ground.
    ///      - It piles dirt around each leg and adds rocks, small pebbles, grass tufts and clovers
    ///        from the StylizedEnvironment pack.
    ///      Everything new goes under one object called "[magnet name] Ground".
    ///   3. Run it again to get a different random pile. The magnet is first put back where you placed it,
    ///      so it is never tilted twice.
    ///      Ctrl/Cmd+Z undoes the whole step.
    /// </summary>
    public static class MagnetGroundTool
    {
        private const string MenuPath = "Tools/Physics Thief/Magnet/Plant Selected Magnet In Ground";
        private const string DirtMaterialPath = "Assets/_Project/Art/Items/Magnet/M_MagnetDirt.mat";
        private const string DirtLayerPath = "Assets/_Project/Art/Environment/StylizedEnvironment/Art/Terrain/LightSoil.terrainlayer";
        private const string RockPrefabFolder = "Assets/_Project/Art/Environment/StylizedEnvironment/Art/Prefabs/";
        private static readonly string[] RockPrefabs = { "Rock01", "Rock02", "Rock03", "Rock04" };
        private const string VegetationFolder = "Assets/_Project/Art/Environment/StylizedEnvironment/Art/Vegetation/Prefabs/";
        private static readonly string[] GrassPrefabs =
        {
            VegetationFolder + "Grass/Grass.prefab",
            VegetationFolder + "GroundVegetation/GrassSmall.prefab",
            VegetationFolder + "GroundVegetation/GrassSmall.prefab",
        };
        private static readonly string[] CloverPrefabs =
        {
            VegetationFolder + "GroundVegetation/TrefleGroup.prefab",
            VegetationFolder + "GroundVegetation/TrefleGroup01.prefab",
        };

        private const float LeanBackAngle = 18f;   // degrees, leaning backwards
        private const float LeanSideAngle = 7f;    // degrees, leaning to one side
        private const float SinkFraction = 0.22f;  // part of the magnet's height that goes under ground
        private const string OriginalPoseName = "Original Magnet Pose";

        // Amounts per leg. Sizes below are fractions of the magnet's height.
        private const int RocksPerLeg = 7;
        private const int PebblesPerLeg = 30;
        private const int GrassPerLeg = 12;
        private const int CloversPerLeg = 3;

        [MenuItem(MenuPath, true)]
        private static bool CanPlant() => Selection.activeGameObject != null && GetBody(Selection.activeGameObject) != null;

        [MenuItem(MenuPath)]
        private static void Plant()
        {
            GameObject magnet = Selection.activeGameObject;
            MeshFilter body = GetBody(magnet);

            Undo.SetCurrentGroupName("Plant Magnet In Ground");
            int undoGroup = Undo.GetCurrentGroup();
            Undo.RecordObject(magnet.transform, "Plant Magnet In Ground");

            // Running again: put the magnet back where it was first placed, then redo everything.
            string groundName = magnet.name + " Ground";
            GameObject oldGround = GameObject.Find(groundName);
            if (oldGround != null)
            {
                Transform pose = oldGround.transform.Find(OriginalPoseName);
                if (pose != null)
                    magnet.transform.SetPositionAndRotation(pose.position, pose.rotation);
                else // made by an older version of this tool: just stand the magnet up again
                    magnet.transform.rotation = Quaternion.Euler(0f, magnet.transform.eulerAngles.y, 0f);
                Undo.DestroyObjectImmediate(oldGround);
            }
            Vector3 originalPosition = magnet.transform.position;
            Quaternion originalRotation = magnet.transform.rotation;

            List<Vector3> vertices = WorldVertices(body);
            Bounds bounds = BoundsOf(vertices);
            Vector3 widthAxis = WidthAxis(vertices, bounds.center);
            Vector3 depthAxis = Vector3.Cross(widthAxis, Vector3.up).normalized;
            float h = bounds.size.y;

            // Lean the magnet around the middle of its feet, then push it into the ground.
            Vector3 feet = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            magnet.transform.RotateAround(feet, widthAxis, LeanBackAngle);
            magnet.transform.RotateAround(feet, depthAxis, LeanSideAngle);
            vertices = WorldVertices(body);
            bounds = BoundsOf(vertices);
            float groundY = GroundHeight(bounds.center, magnet);
            magnet.transform.position += Vector3.up * (groundY - h * SinkFraction - bounds.min.y);
            vertices = WorldVertices(body);
            bounds = BoundsOf(vertices);

            // Find where each leg comes out of the ground.
            var legs = FindLegs(vertices, bounds, widthAxis, groundY, h);

            var groundRoot = new GameObject(groundName);
            Undo.RegisterCreatedObjectUndo(groundRoot, "Plant Magnet In Ground");
            groundRoot.transform.position = new Vector3(bounds.center.x, groundY, bounds.center.z);

            // Remember the original pose so running the tool again starts from it.
            var originalPose = new GameObject(OriginalPoseName);
            originalPose.transform.SetParent(groundRoot.transform, false);
            originalPose.transform.SetPositionAndRotation(originalPosition, originalRotation);

            // Dirt: a big mound on each leg with two smaller lumps, and a lower one between the legs.
            Material dirt = GetDirtMaterial();
            var mounds = new List<Transform>();
            foreach (var (center, _) in legs)
            {
                mounds.Add(AddMound(groundRoot.transform, center, h * 0.8f, h * 0.3f, dirt));
                for (int i = 0; i < 2; i++)
                {
                    Vector2 d = Random.insideUnitCircle.normalized * h * Random.Range(0.2f, 0.35f);
                    mounds.Add(AddMound(groundRoot.transform, center + new Vector3(d.x, 0f, d.y),
                        h * Random.Range(0.35f, 0.5f), h * Random.Range(0.15f, 0.22f), dirt));
                }
            }

            Vector3 middle = (legs[0].center + legs[1].center) * 0.5f;
            float legGap = Vector3.Distance(legs[0].center, legs[1].center);
            var bridge = AddMound(groundRoot.transform, middle, 1f, 1f, dirt);
            bridge.rotation = Quaternion.LookRotation(depthAxis, Vector3.up);
            bridge.localScale = new Vector3(legGap + h * 0.5f, h * 0.18f, h * 0.55f);
            mounds.Add(bridge);

            // Rocks, pebbles, grass and clovers, sitting on top of the dirt.
            var placer = new Placer(groundRoot.transform, mounds, groundY);
            foreach (var (center, _) in legs)
            {
                for (int i = 0; i < RocksPerLeg; i++)
                    placer.Add(RockPrefabFolder + Pick(RockPrefabs) + ".prefab", center, h * 0.15f, h * 0.6f,
                        h * Random.Range(0.07f, 0.16f), fullRotation: true, sink: 0.25f, keepColliders: true);

                for (int i = 0; i < PebblesPerLeg; i++)
                    placer.Add(RockPrefabFolder + Pick(RockPrefabs) + ".prefab", center, h * 0.05f, h * 0.7f,
                        h * Random.Range(0.02f, 0.05f), fullRotation: true, sink: 0.15f, keepColliders: false);

                for (int i = 0; i < GrassPerLeg; i++)
                    placer.Add(Pick(GrassPrefabs), center, h * 0.3f, h * 0.75f,
                        h * Random.Range(0.18f, 0.32f), fullRotation: false, sink: 0.05f, keepColliders: false);

                for (int i = 0; i < CloversPerLeg; i++)
                    placer.Add(Pick(CloverPrefabs), center, h * 0.5f, h * 0.85f,
                        h * Random.Range(0.12f, 0.18f), fullRotation: false, sink: 0f, keepColliders: false);
            }

            // Some pebbles and grass between the legs too.
            for (int i = 0; i < 14; i++)
                placer.Add(RockPrefabFolder + Pick(RockPrefabs) + ".prefab", middle, 0f, legGap * 0.5f,
                    h * Random.Range(0.02f, 0.06f), fullRotation: true, sink: 0.15f, keepColliders: false);
            for (int i = 0; i < 4; i++)
                placer.Add(Pick(GrassPrefabs), middle, h * 0.2f, legGap * 0.6f,
                    h * Random.Range(0.15f, 0.25f), fullRotation: false, sink: 0.05f, keepColliders: false);

            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(magnet.scene);
            Selection.activeGameObject = magnet;
            Debug.Log($"[Magnet] Planted '{magnet.name}'. Dirt, rocks and grass are under '{groundName}'.");
        }

        // The biggest mesh in the selection is the magnet itself (the N / S letters are small).
        private static MeshFilter GetBody(GameObject root)
        {
            MeshFilter best = null;
            float bestSize = 0f;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                var r = mf.GetComponent<Renderer>();
                float size = r != null ? r.bounds.size.sqrMagnitude : 0f;
                if (size > bestSize) { best = mf; bestSize = size; }
            }
            return best;
        }

        private static List<Vector3> WorldVertices(MeshFilter mf)
        {
            var list = new List<Vector3>();
            foreach (var v in mf.sharedMesh.vertices)
                list.Add(mf.transform.TransformPoint(v));
            return list;
        }

        private static Bounds BoundsOf(List<Vector3> points)
        {
            var b = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) b.Encapsulate(p);
            return b;
        }

        // Horizontal direction going from one leg to the other (main axis of the shape seen from above).
        private static Vector3 WidthAxis(List<Vector3> points, Vector3 center)
        {
            float xx = 0f, xz = 0f, zz = 0f;
            foreach (var p in points)
            {
                float dx = p.x - center.x, dz = p.z - center.z;
                xx += dx * dx; xz += dx * dz; zz += dz * dz;
            }
            float angle = 0.5f * Mathf.Atan2(2f * xz, xx - zz);
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private static float GroundHeight(Vector3 point, GameObject ignore)
        {
            var terrain = Terrain.activeTerrain;
            float best = float.NegativeInfinity;
            if (terrain != null)
                best = terrain.SampleHeight(point) + terrain.transform.position.y;

            foreach (var hit in Physics.RaycastAll(point + Vector3.up * 500f, Vector3.down, 1000f))
            {
                if (hit.transform.IsChildOf(ignore.transform)) continue;
                if (hit.collider is TerrainCollider) continue;
                if (hit.point.y < point.y + 1f && hit.point.y > best) best = hit.point.y;
            }
            return float.IsNegativeInfinity(best) ? point.y : best;
        }

        private static List<(Vector3 center, float size)> FindLegs(List<Vector3> vertices, Bounds bounds,
            Vector3 widthAxis, float groundY, float height)
        {
            float band = height * 0.08f;
            var sides = new[] { new List<Vector3>(), new List<Vector3>() };
            foreach (var v in vertices)
            {
                if (Mathf.Abs(v.y - groundY) > band) continue;
                int side = Vector3.Dot(v - bounds.center, widthAxis) < 0f ? 0 : 1;
                sides[side].Add(v);
            }

            float width = Vector3.Dot(bounds.size, new Vector3(Mathf.Abs(widthAxis.x), 0f, Mathf.Abs(widthAxis.z)));
            var legs = new List<(Vector3, float)>();
            for (int s = 0; s < 2; s++)
            {
                if (sides[s].Count == 0)
                {
                    float sign = s == 0 ? -1f : 1f;
                    Vector3 guess = bounds.center + widthAxis * (sign * width * 0.4f);
                    legs.Add((new Vector3(guess.x, groundY, guess.z), width * 0.15f));
                    continue;
                }
                var b = BoundsOf(sides[s]);
                float size = Mathf.Max(b.size.x, b.size.z, height * 0.05f);
                legs.Add((new Vector3(b.center.x, groundY, b.center.z), size));
            }
            return legs;
        }

        // A dirt mound: a flattened sphere, half under the ground.
        private static Transform AddMound(Transform parent, Vector3 center, float diameter, float height, Material dirt)
        {
            var mound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(mound.GetComponent<Collider>());
            mound.name = "Dirt";
            mound.transform.SetParent(parent, true);
            mound.transform.position = center;
            mound.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            mound.transform.localScale = new Vector3(
                diameter * Random.Range(0.9f, 1.1f), height * 2f, diameter * Random.Range(0.9f, 1.1f));
            mound.GetComponent<Renderer>().sharedMaterial = dirt;
            Undo.RegisterCreatedObjectUndo(mound, "Plant Magnet In Ground");
            return mound.transform;
        }

        private static string Pick(string[] options) => options[Random.Range(0, options.Length)];

        /// <summary>Places prefabs around a point, on top of the dirt mounds or the ground.</summary>
        private class Placer
        {
            private readonly Transform parent;
            private readonly List<Transform> mounds;
            private readonly float groundY;

            public Placer(Transform parent, List<Transform> mounds, float groundY)
            {
                this.parent = parent;
                this.mounds = mounds;
                this.groundY = groundY;
            }

            public void Add(string prefabPath, Vector3 around, float minDistance, float maxDistance, float size,
                bool fullRotation, float sink, bool keepColliders)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (prefab == null) return;

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                Undo.RegisterCreatedObjectUndo(go, "Plant Magnet In Ground");

                Vector2 dir = Random.insideUnitCircle.normalized;
                Vector3 position = around + new Vector3(dir.x, 0f, dir.y) * Random.Range(minDistance, maxDistance);
                position.y = SurfaceHeight(position);

                go.transform.rotation = fullRotation
                    ? Random.rotation
                    : Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f));

                // Scale relative to the magnet's legs, whatever size the prefab is.
                go.transform.position = position;
                var renderer = go.GetComponentInChildren<Renderer>();
                float current = renderer != null ? Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.y, renderer.bounds.size.z) : 1f;
                go.transform.localScale *= size / Mathf.Max(current, 0.0001f);
                go.transform.position += Vector3.down * size * sink;

                if (!keepColliders)
                {
                    foreach (var col in go.GetComponentsInChildren<Collider>())
                        Undo.DestroyObjectImmediate(col);
                }
            }

            // Height of the top of the dirt mounds at this point (mounds are scaled spheres), or the ground.
            private float SurfaceHeight(Vector3 p)
            {
                float best = groundY;
                foreach (var mound in mounds)
                {
                    Vector3 local = mound.InverseTransformPoint(p);
                    float r2 = local.x * local.x + local.z * local.z;
                    if (r2 >= 0.25f) continue;
                    Vector3 top = mound.TransformPoint(new Vector3(local.x, Mathf.Sqrt(0.25f - r2), local.z));
                    best = Mathf.Max(best, top.y);
                }
                return best;
            }
        }

        private static Material GetDirtMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(DirtMaterialPath);
            bool isNew = material == null;
            if (isNew) material = new Material(Shader.Find("Universal Render Pipeline/Lit"));

            // Light soil texture tinted brown.
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(DirtLayerPath);
            if (layer != null)
            {
                material.SetTexture("_BaseMap", layer.diffuseTexture);
                material.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
                if (layer.normalMapTexture != null)
                {
                    material.SetTexture("_BumpMap", layer.normalMapTexture);
                    material.EnableKeyword("_NORMALMAP");
                }
            }
            material.SetColor("_BaseColor", new Color(0.55f, 0.37f, 0.24f));
            material.SetFloat("_Smoothness", 0.05f);

            if (isNew) AssetDatabase.CreateAsset(material, DirtMaterialPath);
            else EditorUtility.SetDirty(material);
            return material;
        }
    }
}
