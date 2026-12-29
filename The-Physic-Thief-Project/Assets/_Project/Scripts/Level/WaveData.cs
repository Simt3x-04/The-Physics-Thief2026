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
        [Tooltip("The whole wave comes out of the ground within a few seconds, all around the player and most of it in front of him. " +
                 "The cap and the times of the groups do not count then.")]
        [SerializeField] private bool spawnTogether;
        [Tooltip("Spawn Together: the first three come out near the player, in front of him, the others farther and farther up to " +
                 "about this distance (meters). The larger it is, the farther they are from each other.")]
        [Min(6f)] [SerializeField] private float spawnDistance = 28f;
        [Tooltip("Spawn Together: seconds between the first and the last enemy.")]
        [Min(0f)] [SerializeField] private float spawnWindow = 7f;
        [Tooltip("Seconds of pause before this wave, its 'another wave is coming' countdown included. " +
                 "It always lasts this long, whatever the player collects. Negative = the pause is the one set in the step of the WaveDirector.")]
        [SerializeField] private float breakBefore = -1f;
        [SerializeField] private List<SpawnGroup> groups = new List<SpawnGroup>();

        public string DisplayName => displayName;
        public int MaxAliveEnemies => maxAliveEnemies;
        public bool SpawnTogether => spawnTogether;
        public float SpawnDistance => spawnDistance;
        public float SpawnWindow => spawnWindow;
        public float BreakBefore => breakBefore;
        public bool HasOwnBreak => breakBefore >= 0f;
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
            spawnDistance = Mathf.Max(6f, spawnDistance);
            spawnWindow = Mathf.Max(0f, spawnWindow);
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
