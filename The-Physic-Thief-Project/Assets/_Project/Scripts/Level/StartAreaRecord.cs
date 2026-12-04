using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Editor bookkeeping for Tools → Physics Thief → Start Area. Remembers what the layout tool hid or moved,
    /// so "Remove Start Area" can put everything back. Does nothing at runtime.
    /// </summary>
    public class StartAreaRecord : MonoBehaviour
    {
        public List<GameObject> hiddenObjects = new List<GameObject>();
        public Vector3 oldPlayerPosition;
        public Quaternion oldPlayerRotation = Quaternion.identity;
        public Vector3 oldSpawnPosition;
        public Quaternion oldSpawnRotation = Quaternion.identity;
        public bool hasSpawn;
        public string chosenHouse;
        public List<MeshFilter> trimmedFilters = new List<MeshFilter>();
        public List<Mesh> originalMeshes = new List<Mesh>();
    }
}
