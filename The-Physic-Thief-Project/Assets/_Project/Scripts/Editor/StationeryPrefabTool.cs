using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Build Stationery Prefabs (Pen pack)
    /// The stationery pack (Art/Items/Pen/文具.fbx) stores 19 objects in 4 meshes (one texture per mesh).
    /// This tool cuts every mesh into its separate pieces and saves ONE prefab per object
    /// (6 erasers, 3 rulers, a set square, scissors, 4 pens, a pencil case, a correction tape, 2 blue items):
    ///  - URP materials that use the .jpg textures (the .dds copies were removed: Unity can't read some of them);
    ///  - no cameras / lights from the FBX;
    ///  - each prefab is a Prefab Variant of PO_Base_Dynamic, box collider fitted to the object, sensible properties.
    ///  - meshes are saved in Art/Items/Pen/Meshes, prefabs in Prefabs/PhysicalObjects/Stationery.
    /// If the stationery model is selected in the Hierarchy, its scale is used for the prefabs.
    /// Tools > Physics Thief > Flip Stationery Textures: use it if the labels on the objects look scrambled.
    /// Tools > Physics Thief > Fix Stationery: for pieces already placed (inside-out meshes, pieces floating in the air).
    /// </summary>
    public static class StationeryPrefabTool
    {
        private const string ModelFolder = "Assets/_Project/Art/Items/Pen";
        private const string TextureFolder = ModelFolder + "/textures";
        private const string MaterialFolder = ModelFolder + "/Materials";
        private const string MeshFolder = ModelFolder + "/Meshes";
        private const string BasePrefabPath = "Assets/_Project/Prefabs/PhysicalObjects/PO_Base_Dynamic.prefab";
        private const string PrefabParent = "Assets/_Project/Prefabs/PhysicalObjects";
        private const string PrefabFolder = PrefabParent + "/Stationery";

        private struct Kind
        {
            public string name, displayName; public MaterialTag tag; public float mass, hardness;
            public Kind(string name, string displayName, MaterialTag tag, float mass, float hardness)
            { this.name = name; this.displayName = displayName; this.tag = tag; this.mass = mass; this.hardness = hardness; }
        }

        private struct Group
        {
            public string mesh, fbxMaterial, texture, material;
            public Kind[] kinds;   // the objects of this mesh, from the longest to the shortest
            public Kind fallback;  // used if the mesh has more pieces than expected
            public Group(string mesh, string fbxMaterial, string texture, string material, Kind fallback, params Kind[] kinds)
            { this.mesh = mesh; this.fbxMaterial = fbxMaterial; this.texture = texture; this.material = material; this.fallback = fallback; this.kinds = kinds; }
        }

        private static Kind Eraser(int n) => new Kind("PO_Eraser_" + n, "Eraser", MaterialTag.Generic, 0.05f, 2f);
        private static Kind Pen(int n) => new Kind("PO_Pen_" + n, "Pen", MaterialTag.Generic, 0.02f, 5f);

        // Which mesh uses which material / texture (read from the FBX file). The names are guesses from the sizes and textures.
        private static readonly Group[] Groups =
        {
            new Group("mesh_2_11.nr", "mat_2", "000002001BCE4AF8", "Stationery_Erasers", Eraser(0),
                Eraser(1), Eraser(2), Eraser(3), Eraser(4), Eraser(5), Eraser(6)),
            new Group("mesh_2_13.nr", "mat_3", "000002001BCEC3B8", "Stationery_Rulers",
                new Kind("PO_Ruler", "Ruler", MaterialTag.Wood, 0.05f, 4f),
                new Kind("PO_Ruler_Long", "Long ruler", MaterialTag.Wood, 0.1f, 4f),        // 33 cm
                new Kind("PO_SetSquare", "Set square", MaterialTag.Wood, 0.08f, 4f),        // triangle
                new Kind("PO_Ruler_Medium", "Ruler", MaterialTag.Metal, 0.05f, 6f),         // 22 cm, thin
                new Kind("PO_Ruler_Short", "Short ruler", MaterialTag.Generic, 0.02f, 3f)), // 11 cm
            new Group("mesh_2_15.nr", "mat_4", "000002001BB49D78", "Stationery_PensScissors", Pen(0),
                Pen(1), Pen(2), Pen(3), Pen(4),
                new Kind("PO_Scissors", "Scissors", MaterialTag.Metal, 0.1f, 7f)),
            new Group("mesh_2_17.nr", "mat_5", "0000020019C5F6F8", "Stationery_Blue",
                new Kind("PO_BlueItem", "Stationery", MaterialTag.Generic, 0.05f, 3f),
                new Kind("PO_PencilCase", "Pencil case", MaterialTag.Generic, 0.2f, 3f),
                new Kind("PO_BlueItem_A", "Stationery", MaterialTag.Generic, 0.05f, 3f),
                new Kind("PO_BlueItem_B", "Stationery", MaterialTag.Generic, 0.05f, 3f),
                new Kind("PO_CorrectionTape", "Correction tape", MaterialTag.Generic, 0.03f, 3f)),
        };

        // Made by the first version of this tool (whole groups): removed when the separate prefabs are built.
        private static readonly string[] OldPrefabs = { "PO_Eraser", "PO_Rulers", "PO_Scissors", "PO_CorrectionTape" };

        [MenuItem("Tools/Physics Thief/Build Stationery Prefabs (Pen pack)", false, 42)]
        public static void Build()
        {
            string modelPath = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder })
                .Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => p.ToLower().EndsWith(".fbx"));
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePrefabPath);
            if (modelPath == null || basePrefab == null)
            {
                EditorUtility.DisplayDialog("Stationery", "Can't find the model in " + ModelFolder + " or PO_Base_Dynamic.", "OK");
                return;
            }

            CreateFolder(ModelFolder, "Materials");
            CreateFolder(ModelFolder, "Meshes");
            CreateFolder(PrefabParent, "Stationery");

            // 1) Materials with the jpg textures, used by the FBX instead of its own (broken) ones.
            var importer = (ModelImporter)AssetImporter.GetAtPath(modelPath);
            foreach (Group g in Groups)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), g.fbxMaterial), GetOrCreateMaterial(g));
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;   // so the meshes can be cut into pieces
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

            // The model placed in the scene (if selected) gives the size.
            GameObject placed = Selection.activeGameObject;
            bool usePlaced = placed != null && PrefabUtility.GetCorrespondingObjectFromOriginalSource(placed) == model;
            Vector3 scale = usePlaced ? placed.transform.lossyScale : Vector3.one;

            // 2) One prefab per object.
            var temp = (GameObject)PrefabUtility.InstantiatePrefab(model);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = scale;
            var saved = new List<string>();
            try
            {
                foreach (Group g in Groups)
                {
                    MeshFilter source = temp.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == g.mesh);
                    if (source == null || source.sharedMesh == null) { Debug.LogWarning("[Stationery] Part not found in the model: " + g.mesh); continue; }

                    List<List<int>> pieces = SplitIntoObjects(source);
                    for (int i = 0; i < pieces.Count; i++)
                    {
                        Kind kind = i < g.kinds.Length ? g.kinds[i] : Numbered(g.fallback, i + 1);
                        BuildPrefab(kind, source, pieces[i], basePrefab);
                        saved.Add(kind.name);
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(temp);
            }

            foreach (string old in OldPrefabs)
            {
                string oldPath = PrefabParent + "/" + old + ".prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(oldPath) != null) AssetDatabase.DeleteAsset(oldPath);
            }
            AssetDatabase.SaveAssets();

            var folder = AssetDatabase.LoadAssetAtPath<Object>(PrefabFolder);
            Selection.activeObject = folder;
            EditorGUIUtility.PingObject(folder);
            Debug.Log("[Stationery] " + saved.Count + " separate prefabs saved in " + PrefabFolder + ": " + string.Join(", ", saved)
                      + ". If the labels look scrambled: Tools > Physics Thief > Flip Stationery Textures.");
        }

        /// <summary>Turns the textures upside down on the stationery materials (and back, if run again).</summary>
        [MenuItem("Tools/Physics Thief/Flip Stationery Textures", false, 43)]
        public static void FlipTextures()
        {
            int n = 0;
            foreach (Group g in Groups)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + "/" + g.material + ".mat");
                if (mat == null) continue;
                bool flipped = mat.GetTextureScale("_BaseMap").y < 0f;
                mat.SetTextureScale("_BaseMap", new Vector2(1f, flipped ? 1f : -1f));
                mat.SetTextureOffset("_BaseMap", new Vector2(0f, flipped ? 0f : 1f));
                EditorUtility.SetDirty(mat);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log(n == 0 ? "[Stationery] No materials yet: run 'Build Stationery Prefabs (Pen pack)' first."
                             : "[Stationery] Textures flipped on " + n + " materials.");
        }

        private static Kind Numbered(Kind k, int n) =>
            new Kind(k.name + "_" + n, k.displayName, k.tag, k.mass, k.hardness);

        private static void CreateFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        private static Material GetOrCreateMaterial(Group g)
        {
            string path = MaterialFolder + "/" + g.material + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TextureFolder + "/" + g.texture + ".jpg");
            if (tex == null) Debug.LogWarning("[Stationery] Texture not found: " + g.texture + ".jpg");
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            mat.mainTexture = tex;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.3f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Cuts a mesh into the objects it contains: triangles that touch belong to the same piece, and pieces whose
        /// boxes overlap (a pen and its cap, the parts of the scissors) make one object.
        /// Returns the triangle lists (indices into mesh.triangles / 3), longest object first.
        /// </summary>
        private static List<List<int>> SplitIntoObjects(MeshFilter source)
        {
            Mesh mesh = source.sharedMesh;
            Vector3[] v = mesh.vertices;
            int[] t = mesh.triangles;

            // Union-find over vertices; vertices at the same position (UV seams) are joined too.
            var parent = new int[v.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

            float q = Mathf.Max(mesh.bounds.size.magnitude * 1e-5f, 1e-7f);
            var byPosition = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = new Vector3Int(Mathf.RoundToInt(v[i].x / q), Mathf.RoundToInt(v[i].y / q), Mathf.RoundToInt(v[i].z / q));
                if (byPosition.TryGetValue(key, out int other)) Union(i, other); else byPosition[key] = i;
            }
            for (int i = 0; i < t.Length; i += 3) { Union(t[i], t[i + 1]); Union(t[i], t[i + 2]); }

            // Pieces (connected parts) with their world boxes.
            var pieceOf = new Dictionary<int, int>();
            var tris = new List<List<int>>();
            var boxes = new List<Bounds>();
            Matrix4x4 m = source.transform.localToWorldMatrix;
            for (int tri = 0; tri < t.Length / 3; tri++)
            {
                int root = Find(t[tri * 3]);
                if (!pieceOf.TryGetValue(root, out int p))
                {
                    p = tris.Count; pieceOf[root] = p;
                    tris.Add(new List<int>());
                    boxes.Add(new Bounds(m.MultiplyPoint3x4(v[t[tri * 3]]), Vector3.zero));
                }
                tris[p].Add(tri);
                Bounds b = boxes[p];
                for (int k = 0; k < 3; k++) b.Encapsulate(m.MultiplyPoint3x4(v[t[tri * 3 + k]]));
                boxes[p] = b;
            }

            // Pieces whose boxes overlap belong to the same object.
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int a = 0; a < boxes.Count && !merged; a++)
                    for (int b = a + 1; b < boxes.Count && !merged; b++)
                    {
                        if (!boxes[a].Intersects(boxes[b])) continue;
                        Bounds joined = boxes[a]; joined.Encapsulate(boxes[b]);
                        boxes[a] = joined; tris[a].AddRange(tris[b]);
                        boxes.RemoveAt(b); tris.RemoveAt(b);
                        merged = true;
                    }
            }

            return Enumerable.Range(0, tris.Count)
                .OrderByDescending(i => Mathf.Max(boxes[i].size.x, boxes[i].size.y, boxes[i].size.z))
                .Select(i => tris[i]).ToList();
        }

        /// <summary>A new mesh with only the given triangles of the source mesh (same local space).</summary>
        private static Mesh ExtractMesh(Mesh src, List<int> triangles, string name)
        {
            int[] t = src.triangles;
            Vector3[] pos = src.vertices; Vector3[] nrm = src.normals; Vector4[] tan = src.tangents;
            Vector2[] uv = src.uv; Vector2[] uv2 = src.uv2; Color[] col = src.colors;

            var remap = new Dictionary<int, int>();
            var order = new List<int>();
            var newTris = new int[triangles.Count * 3];
            for (int i = 0; i < triangles.Count; i++)
                for (int k = 0; k < 3; k++)
                {
                    int old = t[triangles[i] * 3 + k];
                    if (!remap.TryGetValue(old, out int idx)) { idx = order.Count; remap[old] = idx; order.Add(old); }
                    newTris[i * 3 + k] = idx;
                }

            var mesh = new Mesh { name = name };
            if (order.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(order.Select(i => pos[i]).ToList());
            if (nrm.Length == pos.Length) mesh.SetNormals(order.Select(i => nrm[i]).ToList());
            if (tan.Length == pos.Length) mesh.SetTangents(order.Select(i => tan[i]).ToList());
            if (uv.Length == pos.Length) mesh.SetUVs(0, order.Select(i => uv[i]).ToList());
            if (uv2.Length == pos.Length) mesh.SetUVs(1, order.Select(i => uv2[i]).ToList());
            if (col.Length == pos.Length) mesh.SetColors(order.Select(i => col[i]).ToList());
            mesh.SetTriangles(newTris, 0);
            if (nrm.Length != pos.Length) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            TurnOutward(mesh);
            return mesh;
        }

        /// <summary>
        /// The meshes of this pack are inside out (faces and normals point inwards): seen from outside they look hollow,
        /// and the copy/paste outline is pushed inwards and hidden. Turns the faces and normals outwards.
        /// Returns true if the mesh was flipped (false if it was already fine).
        /// </summary>
        private static bool TurnOutward(Mesh mesh)
        {
            Vector3[] pos = mesh.vertices;
            Vector3[] nrm = mesh.normals;
            if (pos.Length == 0 || nrm.Length != pos.Length) return false;

            Vector3 centre = mesh.bounds.center;
            float outward = 0f;
            for (int i = 0; i < pos.Length; i++) outward += Vector3.Dot(nrm[i], pos[i] - centre);
            if (outward >= 0f) return false;

            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] t = mesh.GetTriangles(sub);
                for (int i = 0; i < t.Length; i += 3) { int a = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = a; }
                mesh.SetTriangles(t, sub);
            }
            for (int i = 0; i < nrm.Length; i++) nrm[i] = -nrm[i];
            mesh.normals = nrm;
            if (mesh.uv.Length == pos.Length) mesh.RecalculateTangents();
            return true;
        }

        // ---------- fix the objects already placed ----------

        /// <summary>
        /// For the stationery already in the scene (keeps the prefabs and where you put them):
        ///  1) turns the inside-out meshes the right way (no more hollow look, full outline);
        ///  2) lets the stationery fall for a moment with physics, so each piece lies down on the floor / seat under it.
        /// Only the selected pieces are dropped if some are selected, otherwise all the stationery of the open scenes.
        /// </summary>
        [MenuItem("Tools/Physics Thief/Fix Stationery (hollow + drop onto floor-seats)", false, 44)]
        public static void FixPlaced()
        {
            int flipped = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(guid));
                if (mesh != null && TurnOutward(mesh)) { EditorUtility.SetDirty(mesh); flipped++; }
            }
            AssetDatabase.SaveAssets();

            int fitted = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder }))
                if (FitPrefab(AssetDatabase.GUIDToAssetPath(guid))) fitted++;
            AssetDatabase.SaveAssets();

            // The drop runs a moment later, once the pieces in the scene have the new colliders.
            GameObject[] selection = Selection.gameObjects;
            EditorApplication.delayCall += () =>
            {
                var bodies = Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                var all = bodies.Where(IsStationery).ToList();
                var selected = selection.Where(g => g != null).SelectMany(g => g.GetComponentsInChildren<Rigidbody>())
                    .Where(IsStationery).Distinct().ToList();
                var targets = selected.Count > 0 ? selected : all;

                int dropped = targets.Count > 0 ? Settle(targets) : 0;
                Debug.Log("[Stationery] " + flipped + " meshes turned the right way, " + fitted + " colliders fitted tightly, "
                          + dropped + " pieces put down on the seat / floor under them."
                          + (dropped > 0 ? " Ctrl/Cmd+Z undoes it. Save the scene to keep it." : ""));
            };
        }

        private static bool IsStationery(Rigidbody rb)
        {
            string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(rb.gameObject);
            return !string.IsNullOrEmpty(path) && path.StartsWith(PrefabFolder + "/");
        }

        /// <summary>
        /// Puts each piece down on the first surface under it (seat, floor, another piece), keeping its rotation.
        /// A box the size of the piece's collider is swept down from a bit above the piece, so a piece that sank a little
        /// into a seat or the floor comes back on top of it instead of falling through.
        /// </summary>
        private static int Settle(List<Rigidbody> targets, float lift = 0.3f)
        {
            Undo.RecordObjects(targets.Select(r => (Object)r.transform).ToArray(), "Put stationery down");
            Physics.SyncTransforms();
            int moved = 0;
            foreach (Rigidbody rb in targets)
            {
                Transform t = rb.transform;
                var box = rb.GetComponent<BoxCollider>();
                if (box == null) continue;

                Vector3 centre = t.TransformPoint(box.center);
                Vector3 s = t.lossyScale;
                Vector3 half = new Vector3(Mathf.Abs(box.size.x * s.x), Mathf.Abs(box.size.y * s.y), Mathf.Abs(box.size.z * s.z)) * 0.5f;
                Vector3 origin = centre + Vector3.up * lift;

                RaycastHit[] hits = Physics.BoxCastAll(origin, half * 0.98f, Vector3.down, t.rotation, lift + 5f, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                foreach (RaycastHit h in hits)
                {
                    if (h.collider.transform.IsChildOf(t)) continue;      // itself
                    if (h.distance <= 0f) continue;                        // already overlapping at the start: not a surface below
                    if (h.distance < best) best = h.distance;
                }
                if (best == float.MaxValue) continue;

                t.position += Vector3.down * (best - lift - 0.002f);
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                EditorUtility.SetDirty(t);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                Physics.SyncTransforms();
                moved++;
            }
            if (targets.Count > 0) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(targets[0].gameObject.scene);
            return moved;
        }

        // ---------- one-off repair ----------

        // Where the pieces were placed before the colliders were fitted (positions of their roots then), read from the
        // saved GameScene. The fit moved each piece's model down to its root, so some ended up inside the train floor,
        // and the drop then let them fall through it.
        private static readonly Dictionary<string, Vector3> PlacedBeforeFit = new Dictionary<string, Vector3>
        {
            { "PO_PencilCase",   new Vector3(312.06866f, 0.48f, 433.42935f) },
            { "PO_Ruler_Medium", new Vector3(322.35657f, 2.0831206f, 418.5533f) },
            { "PO_Eraser_4",     new Vector3(314.69742f, 1.67f, 432.7512f) },
            { "PO_Eraser_2",     new Vector3(316.64508f, 0.927f, 426.97412f) },
            { "PO_Pen_4",        new Vector3(323.0449f, 0.67f, 419.54727f) },
            { "PO_BlueItem_A",   new Vector3(326.39957f, 1.374f, 419.24173f) },
        };

        // The tilt every piece had inside the model (the "Model" child before the fit), with scale 100.
        private static readonly Quaternion OldTilt = new Quaternion(0.8773934f, 0.088672265f, 0.17822725f, -0.43652394f);
        private const float OldScale = 100f;

        /// <summary>
        /// Brings the stationery that fell under the train back where it was placed, then puts it down on the seat / floor.
        /// </summary>
        [MenuItem("Tools/Physics Thief/Repair Stationery Positions (fell under the train)", false, 45)]
        public static void RepairPositions()
        {
            var targets = Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(IsStationery).ToList();
            Undo.RecordObjects(targets.Select(r => (Object)r.transform).ToArray(), "Repair stationery positions");

            int restored = 0;
            foreach (Rigidbody rb in targets)
            {
                Transform t = rb.transform;
                string prefabName = Path.GetFileNameWithoutExtension(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(rb.gameObject));
                if (!PlacedBeforeFit.TryGetValue(prefabName, out Vector3 old)) continue;

                MeshFilter filter = rb.GetComponentInChildren<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;

                // How far above its root the piece's real bottom was with the old (too big) box.
                Vector3[] v = filter.sharedMesh.vertices;   // already tilted and scaled (baked)
                Quaternion back = Quaternion.Inverse(OldTilt);
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                float trueMin = float.MaxValue;
                foreach (Vector3 p in v)
                {
                    Vector3 o = back * p / OldScale;           // the vertex as it was in the old mesh
                    min = Vector3.Min(min, o); max = Vector3.Max(max, o);
                    trueMin = Mathf.Min(trueMin, p.y);
                }
                float looseMin = float.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                    looseMin = Mathf.Min(looseMin, (OldTilt * (corner * OldScale)).y);
                }
                float bottomAboveRoot = (trueMin - looseMin) * Mathf.Abs(t.lossyScale.y);

                // The new root is at the real bottom of the piece: put it where that bottom was.
                t.position = new Vector3(old.x, old.y + bottomAboveRoot, old.z);
                EditorUtility.SetDirty(t);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                restored++;
            }

            int settled = Settle(targets);
            Debug.Log("[Stationery] " + restored + " pieces put back where they were placed, " + settled
                      + " put down on the seat / floor under them. Ctrl/Cmd+Z undoes it. Save the scene to keep it.");
        }

        private static void BuildPrefab(Kind kind, MeshFilter source, List<int> triangles, GameObject basePrefab)
        {
            // Save the piece's mesh (replacing the one of an earlier run).
            string meshPath = MeshFolder + "/" + kind.name + ".asset";
            Mesh mesh = ExtractMesh(source.sharedMesh, triangles, kind.name);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                // Same asset (same id), new content: prefabs and scenes that use it stay linked.
                existing.Clear();
                existing.indexFormat = mesh.indexFormat;
                int n = mesh.vertexCount;
                existing.SetVertices(mesh.vertices);
                if (mesh.normals.Length == n) existing.SetNormals(mesh.normals);
                if (mesh.tangents.Length == n) existing.SetTangents(mesh.tangents);
                if (mesh.uv.Length == n) existing.SetUVs(0, mesh.uv);
                if (mesh.uv2.Length == n) existing.SetUVs(1, mesh.uv2);
                if (mesh.colors.Length == n) existing.SetColors(mesh.colors);
                existing.SetTriangles(mesh.triangles, 0);
                existing.RecalculateBounds();
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
            }
            else AssetDatabase.CreateAsset(mesh, meshPath);

            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            root.name = kind.name;

            Transform placeholder = root.transform.Find("Placeholder");
            if (placeholder != null) placeholder.gameObject.SetActive(false);

            // The object, with the same rotation/size it has in the model.
            var visual = new GameObject("Model");
            visual.transform.SetParent(root.transform, false);
            visual.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            visual.transform.localScale = source.transform.lossyScale;
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;

            // Centre it on the prefab root, resting on y = 0.
            Bounds b = renderer.bounds;
            visual.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = renderer.bounds;

            // Fit the base box collider to the object.
            var box = root.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.center = b.center;
                box.size = Vector3.Max(b.size, Vector3.one * 0.005f);
            }

            SetProperties(root, kind);

            string prefabPath = PrefabFolder + "/" + kind.name + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            FitPrefab(prefabPath);
        }

        /// <summary>
        /// The pieces of this pack sit tilted in the model, and a box around a tilted piece is much bigger than the piece
        /// (a pen got a 20 cm tall box): in the game the objects rested on that invisible box and seemed to float.
        /// Bakes the tilt and size into the mesh (the "Model" child gets no rotation and scale 1), then fits the box
        /// collider exactly around the piece, resting on y = 0. Returns true if the prefab changed.
        /// </summary>
        private static bool FitPrefab(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform model = root.transform.Find("Model");
                MeshFilter filter = model != null ? model.GetComponent<MeshFilter>() : null;
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null || !AssetDatabase.Contains(mesh)) return false;

                bool baked = model.localRotation != Quaternion.identity || model.localScale != Vector3.one;
                if (baked)
                {
                    Quaternion r = model.localRotation;
                    Vector3 sc = model.localScale;
                    Vector3[] v = mesh.vertices;
                    for (int i = 0; i < v.Length; i++) v[i] = r * Vector3.Scale(v[i], sc);
                    Vector3[] n = mesh.normals;
                    var inv = new Vector3(1f / sc.x, 1f / sc.y, 1f / sc.z);
                    for (int i = 0; i < n.Length; i++) n[i] = (r * Vector3.Scale(n[i], inv)).normalized;
                    mesh.vertices = v;
                    if (n.Length == v.Length) mesh.normals = n;
                    if (mesh.uv.Length == v.Length) mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    EditorUtility.SetDirty(mesh);
                    model.localRotation = Quaternion.identity;
                    model.localScale = Vector3.one;
                }

                Bounds mb = mesh.bounds;
                Vector3 newPos = new Vector3(-mb.center.x, -mb.min.y, -mb.center.z);
                var box = root.GetComponent<BoxCollider>();
                Vector3 newSize = Vector3.Max(mb.size, Vector3.one * 0.005f);
                Vector3 newCenter = new Vector3(0f, mb.size.y * 0.5f, 0f);
                bool changed = baked || (model.localPosition - newPos).sqrMagnitude > 1e-10f
                               || (box != null && ((box.size - newSize).sqrMagnitude > 1e-10f || (box.center - newCenter).sqrMagnitude > 1e-10f));
                if (!changed) return false;

                model.localPosition = newPos;
                if (box != null) { box.center = newCenter; box.size = newSize; }
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetProperties(GameObject root, Kind kind)
        {
            var physObj = root.GetComponent<PhysicalObject>();
            if (physObj == null) return;

            var so = new SerializedObject(physObj);
            so.FindProperty("displayName").stringValue = kind.displayName;
            so.FindProperty("material").enumValueIndex = (int)kind.tag;
            so.FindProperty("acceptsPastes").boolValue = true;

            var values = new[]
            {
                new PropertyValue(AttributeType.Mass, kind.mass),     // very light, like the paper ball
                new PropertyValue(AttributeType.Velocity, 0f),
                new PropertyValue(AttributeType.Temperature, 20f),    // room temperature
                new PropertyValue(AttributeType.Magnetism, 0f),
                new PropertyValue(AttributeType.Hardness, kind.hardness),
            };
            SerializedProperty list = so.FindProperty("baselineProperties");
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("type").enumValueIndex = (int)values[i].type;
                entry.FindPropertyRelative("value").floatValue = values[i].value;
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            var rb = root.GetComponent<Rigidbody>();
            if (rb != null) rb.mass = Mathf.Max(0.02f, kind.mass);
        }
    }
}
