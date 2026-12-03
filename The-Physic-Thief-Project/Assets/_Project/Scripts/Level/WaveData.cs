using System;
using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Enemies;

namespace PhysicsThief.Level
{
    /// <summary>
    /// One wave of enemies: a list of groups spawned one after the other.
    /// Read-only at runtime: the WaveSpawner keeps the mutable state (alive enemies, progress).
    /// </summary>
    [CreateAssetMenu(menuName = "Physics Thief/WaveData", fileName = "NewWaveData")]
    public class WaveData : ScriptableObject
    {
        [Serializable]
        public class SpawnGroup
        {
            [Tooltip("Enemy prefab (must have an EnemyBase component, e.g. CornSoldier, Hornet).")]
            public EnemyBase enemyPrefab;

            [Tooltip("How many enemies of this type to spawn.")]
            [Min(1)] public int count = 1;

            [Tooltip("Seconds between two enemies of this group.")]
            [Min(0f)] public float spawnInterval = 0.5f;

            [Tooltip("Seconds to wait before this group starts (after the previous group finished spawning).")]
            [Min(0f)] public float delayBeforeGroup;
        }

        [SerializeField] private string displayName = "Wave";
        [Tooltip("Max enemies alive at the same time. When reached, the next enemy spawns only after one dies. 0 = no cap.")]
        [Min(0)] [SerializeField] private int maxAliveEnemies = 4;
        [SerializeField] private List<SpawnGroup> groups = new List<SpawnGroup>();

        public string DisplayName => displayName;
        public int MaxAliveEnemies => maxAliveEnemies;
        public IReadOnlyList<SpawnGroup> Groups => groups;

        /// <summary>Total enemies of the wave (only groups with a prefab count).</summary>
        public int TotalEnemies
        {
            get
            {
                int total = 0;
                foreach (SpawnGroup g in groups)
                    if (g != null && g.enemyPrefab != null) total += g.count;
                return total;
            }
        }

        private void OnValidate()
        {
            maxAliveEnemies = Mathf.Max(0, maxAliveEnemies);
            foreach (SpawnGroup g in groups)
            {
                if (g == null) continue;
                g.count = Mathf.Max(1, g.count);
                g.spawnInterval = Mathf.Max(0f, g.spawnInterval);
                g.delayBeforeGroup = Mathf.Max(0f, g.delayBeforeGroup);
            }
        }
    }
}
