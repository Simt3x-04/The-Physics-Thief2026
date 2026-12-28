using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PhysicsThief.Enemies;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Build Scarabeo Boss Prefab
    /// Builds two prefabs in Assets/_Project/Prefabs/Enemies:
    ///  - Scarabeo_Boss: armored model + armorless model + ScarabeoArmorSwap (armor can be pulled away at runtime);
    ///  - Scarabeo_NoArmor: only the armorless model.
    /// Armored model = the current Scarabeo FBX. Armorless model = the model selected in the Project window,
    /// or else the newest other model inside Art/Enemies/Scarabeo. It is scaled and placed to match the armored one.
    /// </summary>
    public static class ScarabeoPrefabTool
    {
        private const string ArmoredGuid = "6d19925e2af12462791d50eb8bbdb967";
        private const string ModelFolder = "Assets/_Project/Art/Enemies/Scarabeo";
        private const string PrefabFolder = "Assets/_Project/Prefabs/Enemies";

        private const string BossPrefabPath = PrefabFolder + "/Scarabeo_Boss.prefab";
        private const string ArmorlessMaterialPath = ModelFolder + "/Scarabeo_NoArmor.mat";
        private const string ArmoredMaterialGuid = "3d38687e3c50b49aeb8c2e8a15bca8db"; // shiny-metal Scarabeo material

        // Builds the prefabs automatically once, the first time Unity opens with the armorless model imported.
        [InitializeOnLoadMethod]
        private static void AutoBuildOnce()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath) != null) return;
                string armoredPath = AssetDatabase.GUIDToAssetPath(ArmoredGuid);
                if (string.IsNullOrEmpty(armoredPath) || FindArmorless(armoredPath, false) == null) return;
                Build(false);
            };
        }

        [MenuItem("Tools/Physics Thief/Build Scarabeo Boss Prefab")]
        public static void BuildFromMenu() => Build(true);

        private static void Build(bool interactive)
        {
            string armoredPath = AssetDatabase.GUIDToAssetPath(ArmoredGuid);
            var armored = AssetDatabase.LoadAssetAtPath<GameObject>(armoredPath);
            if (armored == null) { Fail("Armored Scarabeo model not found."); return; }

            GameObject armorless = FindArmorless(armoredPath, interactive);
            if (armorless == null)
            {
                Fail("No armorless model found.\nImport the new model into " + ModelFolder +
                     " (or select it in the Project window) and run this again.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Enemies");

            // ---- Scarabeo_Boss (armored + armorless)
            var root = new GameObject("Scarabeo_Boss");
            var armoredGo = Spawn(armored, root.transform, "Armored");
            ApplyMaterial(armoredGo, AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(ArmoredMaterialGuid)));
            var armorlessGo = Spawn(armorless, root.transform, "Armorless");
            var bodyMat = GetArmorlessMaterial(armorless);
            ApplyMaterial(armorlessGo, bodyMat);
            MatchTo(armorlessGo, armoredGo);

            var swap = root.AddComponent<ScarabeoArmorSwap>();
            var so = new SerializedObject(swap);
            so.FindProperty("armoredModel").objectReferenceValue = armoredGo;
            so.FindProperty("armorlessModel").objectReferenceValue = armorlessGo;
            so.ApplyModifiedPropertiesWithoutUndo();
            armorlessGo.SetActive(false);

            var bossPrefab = PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
            Object.DestroyImmediate(root);

            // ---- Scarabeo_NoArmor (only the armorless model, same size)
            var root2 = new GameObject("Scarabeo_NoArmor");
            var refGo = Spawn(armored, root2.transform, "tmp");
            var body = Spawn(armorless, root2.transform, "Armorless");
            ApplyMaterial(body, bodyMat);
            MatchTo(body, refGo);
            Object.DestroyImmediate(refGo);
            PrefabUtility.SaveAsPrefabAsset(root2, PrefabFolder + "/Scarabeo_NoArmor.prefab");
            Object.DestroyImmediate(root2);

            AssetDatabase.SaveAssets();
            Debug.Log("Scarabeo prefabs built: " + BossPrefabPath + " (armorless model: " + AssetDatabase.GetAssetPath(armorless) + ")", bossPrefab);
            if (!interactive) return;
            Selection.activeObject = bossPrefab;
            EditorGUIUtility.PingObject(bossPrefab);
            EditorUtility.DisplayDialog("Scarabeo",
                "Done!\n\nArmorless model: " + AssetDatabase.GetAssetPath(armorless) +
                "\n\nPrefabs: Scarabeo_Boss and Scarabeo_NoArmor in " + PrefabFolder, "OK");
        }

        private static GameObject FindArmorless(string armoredPath, bool useSelection)
        {
            // 1) model selected in the Project window
            if (useSelection) foreach (var obj in Selection.objects)
            {
                string p = AssetDatabase.GetAssetPath(obj);
                if (!string.IsNullOrEmpty(p) && p != armoredPath && AssetImporter.GetAtPath(p) is ModelImporter)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(p);
            }
            // 2) newest other model in the Scarabeo folder
            string best = AssetDatabase.FindAssets("t:Model", new[] { ModelFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p != armoredPath)
                .OrderByDescending(p => File.GetLastWriteTimeUtc(p))
                .FirstOrDefault();
            return best == null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(best);
        }

        /// <summary>URP Lit material using the armorless model's basecolor texture (Textures folder next to the model).</summary>
        private static Material GetArmorlessMaterial(GameObject armorless)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(ArmorlessMaterialPath);
            if (mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(armorless)).Replace('\\', '/');
            Texture2D tex = AssetDatabase.FindAssets("t:Texture2D", new[] { folder + "/Textures" })
                .Select(g => AssetDatabase.GUIDToAssetPath(g))
                .Where(p => p.ToLowerInvariant().Contains("basecolor"))
                .Select(p => AssetDatabase.LoadAssetAtPath<Texture2D>(p))
                .FirstOrDefault();
            mat = new Material(shader) { name = "Scarabeo_NoArmor" };
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetFloat("_Smoothness", 0.3f);
            AssetDatabase.CreateAsset(mat, ArmorlessMaterialPath);
            return mat;
        }

        private static void ApplyMaterial(GameObject go, Material mat)
        {
            if (mat == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
        }

        private static GameObject Spawn(GameObject model, Transform parent, string name)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            go.name = name;
            go.transform.localPosition = Vector3.zero;
            return go;
        }

        /// <summary>Scales and moves 'target' so its height and bottom-center match 'reference'.</summary>
        private static void MatchTo(GameObject target, GameObject reference)
        {
            if (!TryBounds(reference, out Bounds rb) || !TryBounds(target, out Bounds tb)) return;
            float k = tb.size.y > 0.0001f ? rb.size.y / tb.size.y : 1f;
            target.transform.localScale *= k;
            TryBounds(target, out tb);
            Vector3 rBottom = new Vector3(rb.center.x, rb.min.y, rb.center.z);
            Vector3 tBottom = new Vector3(tb.center.x, tb.min.y, tb.center.z);
            target.transform.position += rBottom - tBottom;
        }

        private static bool TryBounds(GameObject go, out Bounds b)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            b = default;
            if (rs.Length == 0) return false;
            b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return true;
        }

        private static void Fail(string msg) => EditorUtility.DisplayDialog("Scarabeo", msg, "OK");
    }
}
