using System.Linq;
using UnityEditor;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Build Train Prefab (PO_Train)
    /// Turns the TRAIN model into a solid, walk-in prop:
    ///  - the model gets a MeshCollider on every part (walls, floor, seats), so the player can't walk through it;
    ///  - the door meshes are hidden, so the doorways are open and the player gets in through the doors;
    ///  - saves Prefabs/PhysicalObjects/PO_Train (a Prefab Variant of PO_Base_Static, like the other PO_ props).
    /// If the train model is selected in the Hierarchy, it is replaced by PO_Train in the same place.
    /// </summary>
    public static class TrainPrefabTool
    {
        private const string ModelFolder = "Assets/_Project/Art/Items/TRAIN";
        private const string BasePrefabPath = "Assets/_Project/Prefabs/PhysicalObjects/PO_Base_Static.prefab";
        private const string PrefabPath = "Assets/_Project/Prefabs/PhysicalObjects/PO_Train.prefab";
        private static readonly string[] DoorParts = { "door_lf_ok", "doorlfok", "door_lf", "door_rf" };

        [MenuItem("Tools/Physics Thief/Build Train Prefab (PO_Train)", false, 40)]
        public static void Build()
        {
            string modelPath = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder })
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
            if (modelPath == null || basePrefab == null)
            {
                EditorUtility.DisplayDialog("Train", "Can't find the TRAIN model in " + ModelFolder + " or PO_Base_Static.", "OK");
                return;
            }

            // 1) Colliders on every mesh part of the model (and no cameras/lights from the FBX).
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            if (!importer.addCollider || importer.importCameras || importer.importLights)
            {
                importer.addCollider = true;
                importer.importCameras = false;
                importer.importLights = false;
                importer.SaveAndReimport();
            }
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

            // The train placed in the scene (if selected) gives position, rotation and size.
            GameObject placed = Selection.activeGameObject;
            bool replacePlaced = placed != null && PrefabUtility.GetCorrespondingObjectFromOriginalSource(placed) == model;

            // 2) Build the variant: PO_Base_Static root + the model as a child.
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            root.name = "PO_Train";

            // The base box collider would block the inside of the train: the mesh colliders replace it.
            var box = root.GetComponent<BoxCollider>();
            if (box != null) box.enabled = false;

            // Hide the grey placeholder cube of the base prefab.
            Transform placeholder = root.transform.Find("Placeholder");
            if (placeholder != null) placeholder.gameObject.SetActive(false);

            SetTrainProperties(root);

            var train = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            train.name = "Train";
            train.transform.localPosition = Vector3.zero;
            train.transform.localRotation = Quaternion.identity;
            train.transform.localScale = replacePlaced ? placed.transform.lossyScale : Vector3.one;

            // 3) Open the doors (hide the door panels so the doorways are free).
            int doors = 0;
            foreach (Transform t in train.GetComponentsInChildren<Transform>(true))
            {
                if (DoorParts.Contains(t.name)) { t.gameObject.SetActive(false); doors++; }
            }

            AddDoorSteps(root, modelPath);
            RemoveDoorGlass(root);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

            // 4) Swap the train in the scene for the prefab.
            if (replacePlaced)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, placed.scene);
                Undo.RegisterCreatedObjectUndo(instance, "Replace train with PO_Train");
                instance.transform.SetParent(placed.transform.parent, false);
                instance.transform.SetPositionAndRotation(placed.transform.position, placed.transform.rotation);
                instance.transform.SetSiblingIndex(placed.transform.GetSiblingIndex());
                Undo.DestroyObjectImmediate(placed);
                Selection.activeGameObject = instance;
            }
            else
            {
                Selection.activeObject = prefab;
            }

            EditorGUIUtility.PingObject(prefab);
            Debug.Log("[Train] Saved " + PrefabPath + " (mesh colliders on, " + doors + " door panels hidden, steps at the doors)"
                      + (replacePlaced ? ", train in the scene replaced." : "."));
        }

        /// <summary>
        /// Updates the PO_Train prefab that already exists (and every copy in the scenes, keeping their size):
        /// adds a staircase outside each open door, removes the glass left in the end doorways,
        /// so the player can walk in and out, and sets the train's properties.
        /// </summary>
        [MenuItem("Tools/Physics Thief/Fix Train Doors (PO_Train)", false, 41)]
        public static void FixExisting()
        {
            string modelPath = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder })
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (modelPath == null || AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
            {
                EditorUtility.DisplayDialog("Train", "PO_Train doesn't exist yet: run 'Build Train Prefab (PO_Train)' first.", "OK");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                SetTrainProperties(root);
                string result = AddDoorSteps(root, modelPath) + "; " + RemoveDoorGlass(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log("[Train] PO_Train updated: " + result);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
        }

        /// <summary>A train is huge, cold metal and very hard: scannable, and pastes work on it like on the other props.</summary>
        private static void SetTrainProperties(GameObject root)
        {
            var physObj = root.GetComponent<PhysicalObject>();
            if (physObj == null) return;

            var so = new SerializedObject(physObj);
            so.FindProperty("displayName").stringValue = "Train";
            so.FindProperty("material").enumValueIndex = (int)MaterialTag.Metal;
            so.FindProperty("acceptsPastes").boolValue = true;

            var values = new[]
            {
                new PropertyValue(AttributeType.Mass, 1000f),        // max mass: can't be pushed
                new PropertyValue(AttributeType.Velocity, 0f),       // parked
                new PropertyValue(AttributeType.Temperature, 15f),   // metal outside, a bit cold
                new PropertyValue(AttributeType.Magnetism, 0f),      // steel, but not a magnet
                new PropertyValue(AttributeType.Hardness, 9f),       // very hard (like the magnet / well)
            };
            SerializedProperty list = so.FindProperty("baselineProperties");
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("type").enumValueIndex = (int)values[i].type;
                item.FindPropertyRelative("value").floatValue = values[i].value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------- door steps ----------
        // Measured on the model (metres of the model, Z up, Y along the train):
        // the floor of every doorway is at Z -1.80, the bottom of the wheels (rails) at Z -5.11.
        private const float ModelFloorZ = -1.80f;
        private const float ModelRailZ = -5.11f;
        private const float ModelDoorSpan = 49.245f;    // distance between the centres of the front and rear doors
        private const float StepAngle = 38f;            // below the 45 degree slope limit of the player
        private const int StepCount = 8;

        private struct DoorInfo
        {
            public string part; public float centreZ; public float width; public float outerOffset; public int side;
            public DoorInfo(string part, float centreZ, float width, float outerOffset, int side)
            { this.part = part; this.centreZ = centreZ; this.width = width; this.outerOffset = outerOffset; this.side = side; }
        }

        // side: 0 = side door (goes out sideways), 1 = front end, -1 = rear end
        private static readonly DoorInfo[] OuterDoors =
        {
            new DoorInfo("door_lf_ok", 0.62f, 1.9f, 0.15f, 0),
            new DoorInfo("door_lf", 0.675f, 2.1f, 0.42f, 1),
            new DoorInfo("door_rf", 0.685f, 2.1f, 0.30f, -1),
        };

        /// <summary>
        /// Builds a staircase outside each door: grey metal steps you can see, plus one smooth invisible ramp
        /// (a box collider) on top of them that the player actually walks on. Replaces the old ones if run again.
        /// Works whatever the rotation/scale of the model, because the directions are read from the model parts.
        /// </summary>
        private static string AddDoorSteps(GameObject root, string modelPath)
        {
            Transform old = root.transform.Find("DoorSteps");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            var parts = root.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh != null)
                .GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
            string[] needed = { "door_lf", "door_rf", "door_lf_ok", "chassis_hi", "bogie_fron", "bogie_fron01" };
            string missing = string.Join(", ", needed.Where(n => !parts.ContainsKey(n)));
            if (missing.Length > 0) return "no steps added, parts not found: " + missing;

            Vector3 Centre(string n) => WorldBounds(parts[n].sharedMesh.bounds, parts[n].transform.localToWorldMatrix).center;

            Vector3 front = Centre("door_lf"), rear = Centre("door_rf");
            Vector3 along = (front - rear).normalized;                      // towards the front of the train
            float scale = (front - rear).magnitude / ModelDoorSpan;          // world units per model metre
            Vector3 body = Centre("chassis_hi");
            Vector3 wheels = (Centre("bogie_fron") + Centre("bogie_fron01")) * 0.5f;
            Vector3 up = Vector3.ProjectOnPlane(body - wheels, along).normalized;
            Vector3 sideOut = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(Centre("door_lf_ok") - body, along), up).normalized;

            Material stepMaterial = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<Material>()
                .OrderBy(m => m.name.StartsWith("metall") ? 0 : m.name.StartsWith("gelezo") ? 1 : 2).FirstOrDefault();

            var group = new GameObject("DoorSteps");
            group.transform.SetParent(root.transform, false);

            float slope = Mathf.Tan(StepAngle * Mathf.Deg2Rad);
            float drop = ModelFloorZ - ModelRailZ;                 // door floor -> ground, model metres
            float run = drop / slope;                              // horizontal length of the stairs
            float stepRun = run / StepCount, stepRise = drop / StepCount;
            const float sink = 0.4f;                               // steps and ramp go a bit into the ground

            foreach (DoorInfo door in OuterDoors)
            {
                Vector3 outDir = door.side == 0 ? sideOut : along * door.side;
                Vector3 across = Vector3.Cross(up, outDir).normalized;
                // top of the stairs: on the doorway floor, at the outer face of the train
                Vector3 top = Centre(door.part) + up * ((ModelFloorZ - door.centreZ) * scale) + outDir * (door.outerOffset * scale);

                var stairs = new GameObject("Steps_" + door.part);
                stairs.transform.SetParent(group.transform, false);
                stairs.transform.SetPositionAndRotation(top, Quaternion.LookRotation(outDir, up));

                // visible steps (no collider)
                for (int i = 0; i < StepCount - 1; i++)
                {
                    float stepTop = -(i + 1) * stepRise;
                    float bottom = -drop - sink;
                    GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(step.GetComponent<Collider>());
                    step.name = "Step" + (i + 1);
                    step.transform.SetParent(stairs.transform, false);
                    step.transform.localPosition = new Vector3(0f, (stepTop + bottom) * 0.5f, (i + 0.5f) * stepRun) * scale;
                    step.transform.localScale = new Vector3(door.width, stepTop - bottom, stepRun) * scale;
                    if (stepMaterial != null) step.GetComponent<MeshRenderer>().sharedMaterial = stepMaterial;
                }

                // walkable ramp along the step edges (invisible)
                var ramp = new GameObject("Ramp");
                ramp.transform.SetParent(stairs.transform, false);
                float rampRun = (drop + sink) / slope;
                Vector3 a = Vector3.zero, b = new Vector3(0f, -(drop + sink), rampRun);
                Vector3 dir = (b - a).normalized;
                ramp.transform.localPosition = (a + b) * 0.5f * scale;
                ramp.transform.localRotation = Quaternion.LookRotation(dir, Vector3.Cross(dir, Vector3.right));
                var box = ramp.AddComponent<BoxCollider>();
                float thickness = 0.3f;
                box.size = new Vector3(door.width, thickness, (b - a).magnitude) * scale;
                box.center = new Vector3(0f, -thickness * 0.5f, 0f) * scale;
            }
            return OuterDoors.Length + " staircases added (side door, front door, rear door)";
        }

        // ---------- door glass ----------
        // The "windows101" part of the model also has a glass pane inside the front and rear doorways
        // (it belonged to the door). The doors are hidden, but that glass stayed, with its MeshCollider,
        // so the player hit an invisible wall in the doorway. This copies the windows mesh without the
        // triangles that are inside a doorway and uses the copy for both the renderer and the collider.
        private const string NoDoorGlassFolder = "Assets/_Project/Art/Items/TRAIN";
        private static readonly string[] EndDoorParts = { "door_lf", "door_rf" };

        private static string RemoveDoorGlass(GameObject root)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            var doorways = filters.Where(f => EndDoorParts.Contains(f.name) && f.sharedMesh != null)
                .Select(f => { Bounds b = WorldBounds(f.sharedMesh.bounds, f.transform.localToWorldMatrix); b.Expand(0.01f); return b; })
                .ToList();
            if (doorways.Count == 0) return "door glass: door parts not found";

            int removed = 0;
            foreach (MeshFilter mf in filters)
            {
                if (mf.sharedMesh == null || !mf.name.StartsWith("windows") || EndDoorParts.Contains(mf.name)) continue;

                Mesh src = mf.sharedMesh;
                Vector3[] verts = src.vertices;
                Matrix4x4 m = mf.transform.localToWorldMatrix;
                bool InDoorway(int i) { Vector3 p = m.MultiplyPoint3x4(verts[i]); return doorways.Any(b => b.Contains(p)); }

                Mesh copy = Object.Instantiate(src);
                copy.name = src.name + "_NoDoorGlass";
                int cut = 0;
                for (int sub = 0; sub < src.subMeshCount; sub++)
                {
                    int[] tris = src.GetTriangles(sub);
                    var kept = new System.Collections.Generic.List<int>(tris.Length);
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        if (InDoorway(tris[i]) && InDoorway(tris[i + 1]) && InDoorway(tris[i + 2])) { cut++; continue; }
                        kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
                    }
                    copy.SetTriangles(kept, sub);
                }
                if (cut == 0) { Object.DestroyImmediate(copy); continue; }   // nothing in a doorway (or already fixed)

                string path = NoDoorGlassFolder + "/" + mf.name + "_NoDoorGlass.asset";
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(copy, path);
                mf.sharedMesh = copy;
                var col = mf.GetComponent<MeshCollider>();
                if (col != null) col.sharedMesh = copy;
                removed += cut;
            }
            AssetDatabase.SaveAssets();
            return removed > 0 ? "door glass removed (" + removed + " triangles)" : "no door glass left";
        }

        private static Bounds WorldBounds(Bounds local, Matrix4x4 m)
        {
            Vector3 c = local.center, e = local.extents;
            var b = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                b.Encapsulate(m.MultiplyPoint3x4(c + corner));
            }
            return b;
        }
    }
}
