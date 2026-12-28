using UnityEditor;
using UnityEngine;
using PhysicsThief.Enemies;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Tools > Physics Thief > Attach Scarabeo Model To Spear Beetle
    /// Puts the Scarabeo_Boss prefab (armored + armorless model + ScarabeoArmorSwap) inside SpearBeetlePrefab as the
    /// child "Model", scaled to the height of the beetle's capsule collider and standing on its bottom, removes the
    /// placeholder capsule mesh and links the ScarabeoArmorSwap to the SpearBeetle.
    /// Runs once automatically when Unity opens (skipped if the model is already there); the menu item rebuilds it.
    /// </summary>
    public static class SpearBeetleModelTool
    {
        private const string BeetlePrefabPath = "Assets/_Project/Prefabs/Enemies/SpearBeetlePrefab.prefab";
        private const string ModelPrefabPath = "Assets/_Project/Prefabs/Enemies/Scarabeo_Boss.prefab";
        private const string ModelChildName = "Model";

        [InitializeOnLoadMethod]
        private static void AutoAttachOnce()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                Attach(false);
            };
        }

        [MenuItem("Tools/Physics Thief/Attach Scarabeo Model To Spear Beetle")]
        public static void AttachFromMenu() => Attach(true);

        private static void Attach(bool interactive)
        {
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPrefabPath);
            if (modelPrefab == null || modelPrefab.GetComponent<ScarabeoArmorSwap>() == null)
            {
                if (interactive) Fail("Scarabeo_Boss prefab (with ScarabeoArmorSwap) not found at " + ModelPrefabPath +
                                      ".\nBuild it first with Tools > Physics Thief > Build Scarabeo Boss Prefab.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BeetlePrefabPath) == null)
            {
                if (interactive) Fail("SpearBeetlePrefab not found at " + BeetlePrefabPath);
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(BeetlePrefabPath);
            try
            {
                var beetle = root.GetComponent<SpearBeetle>();
                if (beetle == null) { if (interactive) Fail("SpearBeetlePrefab has no SpearBeetle component."); return; }

                Transform old = root.transform.Find(ModelChildName);
                if (old != null)
                {
                    if (!interactive) return;   // already done
                    Object.DestroyImmediate(old.gameObject);
                }

                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
                model.name = ModelChildName;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                FitToCollider(model, root);

                // The placeholder capsule is no longer needed: the collider stays, only the visible mesh goes.
                var capsuleRenderer = root.GetComponent<MeshRenderer>();
                if (capsuleRenderer != null) Object.DestroyImmediate(capsuleRenderer);
                var capsuleFilter = root.GetComponent<MeshFilter>();
                if (capsuleFilter != null) Object.DestroyImmediate(capsuleFilter);

                var so = new SerializedObject(beetle);
                so.FindProperty("armorSwap").objectReferenceValue = model.GetComponent<ScarabeoArmorSwap>();
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, BeetlePrefabPath);
                Debug.Log("Scarabeo model attached to " + BeetlePrefabPath);
                if (interactive)
                    EditorUtility.DisplayDialog("Spear Beetle", "Scarabeo model attached to SpearBeetlePrefab.", "OK");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Scales the model to the collider height and puts its bottom-center on the collider's bottom-center.</summary>
        private static void FitToCollider(GameObject model, GameObject root)
        {
            var capsule = root.GetComponent<CapsuleCollider>();
            if (capsule == null || !TryBounds(model, out Bounds mb) || mb.size.y < 0.0001f) return;

            // Computed from the capsule settings: Collider.bounds can be empty in a prefab-editing scene.
            Transform t = root.transform;
            float height = Mathf.Max(capsule.height, capsule.radius * 2f) * Mathf.Abs(t.lossyScale.y);
            Vector3 colliderBottom = t.TransformPoint(capsule.center) - Vector3.up * height * 0.5f;

            model.transform.localScale *= height / mb.size.y;

            TryBounds(model, out mb);
            Vector3 modelBottom = new Vector3(mb.center.x, mb.min.y, mb.center.z);
            model.transform.position += colliderBottom - modelBottom;
        }

        /// <summary>Bounds of the active renderers only (the armored model; the armorless one is hidden at start).</summary>
        private static bool TryBounds(GameObject go, out Bounds b)
        {
            var rs = go.GetComponentsInChildren<Renderer>(false);
            b = default;
            if (rs.Length == 0) return false;
            b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return true;
        }

        private static void Fail(string msg) => EditorUtility.DisplayDialog("Spear Beetle", msg, "OK");
    }
}
