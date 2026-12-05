using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Build Feather / Lava Bucket / Anvil Prefab
    /// Turns one model folder (Tripo exports: one .fbx + Textures/xxx_basecolor.jpg) into a PO_ prop:
    ///  - URP material with the texture, no cameras / lights from the FBX, readable mesh (full copy/paste outline);
    ///  - a Prefab Variant of PO_Base_Dynamic or PO_Base_Static, box collider fitted to the model, physical properties;
    ///  - if the model is selected in the Hierarchy, it is replaced by the prefab in the same place and size.
    /// The .fbx file name doesn't matter: the smallest .fbx of the folder is used.
    /// </summary>
    public static class PropPrefabTool
    {
        private const string PrefabFolder = "Assets/_Project/Prefabs/PhysicalObjects";
        private const string DynamicBase = PrefabFolder + "/PO_Base_Dynamic.prefab";
        private const string StaticBase = PrefabFolder + "/PO_Base_Static.prefab";

        private class Prop
        {
            public string folder, prefab, displayName;
            public bool dynamic;
            public MaterialTag tag;
            public float mass, temperature, hardness;
            public float drag;          // dynamic only: air drag (a feather floats down)
            public bool burnsOnContact; // like the campfire
            public float smoothness = 0.2f;
            public bool doubleSided;
        }

        private static readonly Prop Feather = new Prop
        {
            folder = "Assets/_Project/Art/Items/piuma", prefab = "PO_Feather", displayName = "Feather",
            dynamic = true, tag = MaterialTag.Organic,
            mass = 0.01f,          // lighter than the paper ball (0.1)
            temperature = 20f,
            hardness = 0.5f,       // the softest object
            drag = 4f,             // drifts down slowly
            smoothness = 0.1f, doubleSided = true,
        };

        private static readonly Prop LavaBucket = new Prop
        {
            folder = "Assets/_Project/Art/Items/secchio lava", prefab = "PO_LavaBucket", displayName = "Lava bucket",
            dynamic = true,        // can be moved around, like the barrels
            tag = MaterialTag.Metal,
            mass = 40f,            // iron bucket full of lava
            temperature = 500f,    // the hottest value the game allows: copy it to set things on fire / melt metal
            hardness = 6f,
            burnsOnContact = true, // touching it hurts (ContactBurn, like the campfire)
            smoothness = 0.35f,
        };

        private static readonly Prop Anvil = new Prop
        {
            folder = "Assets/_Project/Art/Items/Incudine", prefab = "PO_Anvil", displayName = "Anvil",
            dynamic = true,        // movable: its mass is what makes it hard to throw
            tag = MaterialTag.Metal,
            mass = 300f,           // iron block: copy it to make something very heavy
            temperature = 20f,
            hardness = 10f,        // the hardest value
            smoothness = 0.4f,
        };

        [MenuItem("Tools/Physics Thief/Build Anvil Prefab (PO_Anvil)", false, 47)]
        public static void BuildAnvil() => Build(Anvil);

        [MenuItem("Tools/Physics Thief/Build Feather Prefab (PO_Feather)", false, 45)]
        public static void BuildFeather() => Build(Feather);

        [MenuItem("Tools/Physics Thief/Build Lava Bucket Prefab (PO_LavaBucket)", false, 46)]
        public static void BuildLavaBucket() => Build(LavaBucket);

        private static void Build(Prop prop)
        {
            string modelPath = Directory.Exists(prop.folder)
                ? Directory.GetFiles(prop.folder, "*.*", SearchOption.TopDirectoryOnly)
                    .Where(f => f.ToLower().EndsWith(".fbx")).OrderBy(f => new FileInfo(f).Length)
                    .Select(f => f.Replace('\\', '/')).FirstOrDefault()
                : null;
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prop.dynamic ? DynamicBase : StaticBase);
            var importer = modelPath != null ? AssetImporter.GetAtPath(modelPath) as ModelImporter : null;
            if (importer == null || basePrefab == null)
            {
                EditorUtility.DisplayDialog(prop.displayName, "Can't find an .fbx model in " + prop.folder + " (or the base prefab).", "OK");
                return;
            }
            if (new FileInfo(modelPath).Length > 90L * 1024 * 1024)
                Debug.LogWarning("[" + prop.prefab + "] " + modelPath + " is bigger than 90 MB: GitHub refuses files over 100 MB. Use a lighter version.");

            // 1) Material with the texture; no cameras / lights; readable mesh (smooth outline).
            Material mat = GetOrCreateMaterial(prop);
            var model0 = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            foreach (Renderer r in model0.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                    if (m != null && m != mat) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;
            importer.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);

            // The model placed in the scene (if selected) gives position, rotation and size.
            GameObject placed = Selection.activeGameObject;
            bool replacePlaced = placed != null && PrefabUtility.GetCorrespondingObjectFromOriginalSource(placed) == model;

            // 2) Base root + the model as a child, centred, resting on y = 0.
            var root = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            root.name = prop.prefab;
            Transform placeholder = root.transform.Find("Placeholder");
            if (placeholder != null) placeholder.gameObject.SetActive(false);

            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            visual.name = "Model";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = replacePlaced ? placed.transform.lossyScale : Vector3.one;

            Bounds b = WorldBounds(visual);
            visual.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);
            b = WorldBounds(visual);

            var box = root.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.enabled = true;
                box.center = b.center;
                box.size = Vector3.Max(b.size, Vector3.one * 0.01f);
            }

            SetProperties(root, prop);
            if (prop.burnsOnContact && root.GetComponent<ContactBurn>() == null) root.AddComponent<ContactBurn>();

            string prefabPath = PrefabFolder + "/" + prop.prefab + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);

            // 3) Swap the model in the scene for the prefab.
            if (replacePlaced)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, placed.scene);
                Undo.RegisterCreatedObjectUndo(instance, "Replace model with " + prop.prefab);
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
            Debug.Log("[" + prop.prefab + "] Saved " + prefabPath + " from " + Path.GetFileName(modelPath)
                      + (replacePlaced ? ", the one in the scene was replaced (save the scene)." : ". Drag it into the scene."));
        }

        private static Material GetOrCreateMaterial(Prop prop)
        {
            string path = prop.folder + "/" + prop.prefab + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            // The base color texture: Textures/*basecolor*, else any image of the folder.
            string tex = AssetDatabase.FindAssets("t:Texture2D", new[] { prop.folder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(p => p.ToLower().Contains("basecolor") ? 0 : 1).FirstOrDefault();
            var texture = tex != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(tex) : null;
            if (texture == null) Debug.LogWarning("[" + prop.prefab + "] No texture found in " + prop.folder);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
            mat.mainTexture = texture;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", prop.smoothness);
            if (prop.doubleSided && mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static void SetProperties(GameObject root, Prop prop)
        {
            var physObj = root.GetComponent<PhysicalObject>();
            if (physObj != null)
            {
                var so = new SerializedObject(physObj);
                so.FindProperty("displayName").stringValue = prop.displayName;
                so.FindProperty("material").enumValueIndex = (int)prop.tag;
                so.FindProperty("acceptsPastes").boolValue = true;

                var values = new[]
                {
                    new PropertyValue(AttributeType.Mass, prop.mass),
                    new PropertyValue(AttributeType.Velocity, 0f),
                    new PropertyValue(AttributeType.Temperature, prop.temperature),
                    new PropertyValue(AttributeType.Magnetism, 0f),
                    new PropertyValue(AttributeType.Hardness, prop.hardness),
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

            var rb = root.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.mass = Mathf.Max(0.01f, prop.mass);
                if (prop.drag > 0f) { rb.linearDamping = prop.drag; rb.angularDamping = prop.drag * 0.5f; }
            }
        }

        private static Bounds WorldBounds(GameObject go)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(go.transform.position, Vector3.one * 0.1f);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }
    }
}
