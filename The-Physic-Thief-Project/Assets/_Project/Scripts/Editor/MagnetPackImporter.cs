using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PhysicsThief.EditorTools
{
    /// <summary>
    /// Import fix for Art/Items/Magnet/Magnet Pack.fbx.
    ///
    /// The pack contains five magnets, but the game only uses the U-shaped one. When the file is imported:
    ///   1. Every magnet except "U Shape Magnet" (and its N / S letters) is removed from the model.
    ///   2. The U magnet's faces point inwards in the source file, so from outside it looks hollow.
    ///      Its triangles and normals are flipped so it renders solid.
    ///   3. The U magnet is moved to the model's origin, so the pivot sits on the magnet itself.
    ///
    /// The .fbx file itself is not changed. To get the other magnets back, delete this script and reimport.
    /// </summary>
    public class MagnetPackImporter : AssetPostprocessor
    {
        private const string MagnetPackPath = "Assets/_Project/Art/Items/Magnet/Magnet Pack.fbx";
        private const string MagnetName = "U Shape Magnet";

        // Objects kept from the pack: the U magnet and its two letters.
        private static readonly HashSet<string> KeptObjects = new HashSet<string>
        {
            MagnetName, "Text.002", "Text.003"
        };

        private void OnPostprocessModel(GameObject root)
        {
            if (assetPath != MagnetPackPath) return;

            Transform magnet = root.transform.Find(MagnetName);
            if (magnet == null)
            {
                Debug.LogWarning($"[Magnet] '{MagnetName}' not found in {assetPath}, nothing changed.");
                return;
            }

            // 1. Remove the magnets we don't use.
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                if (!KeptObjects.Contains(child.name))
                    Object.DestroyImmediate(child.gameObject);
            }

            // 2. Turn the faces outwards.
            var meshFilter = magnet.GetComponent<MeshFilter>();
            if (meshFilter != null && meshFilter.sharedMesh != null)
                FlipFaces(meshFilter.sharedMesh);

            // 3. Put the magnet at the origin of the model, keeping the letters in the same place relative to it.
            Vector3 offset = magnet.localPosition;
            foreach (Transform child in root.transform)
                child.localPosition -= offset;
        }

        private static void FlipFaces(Mesh mesh)
        {
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] triangles = mesh.GetTriangles(s);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
                }
                mesh.SetTriangles(triangles, s);
            }

            Vector3[] normals = mesh.normals;
            for (int i = 0; i < normals.Length; i++)
                normals[i] = -normals[i];
            mesh.normals = normals;

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
        }
    }
}
