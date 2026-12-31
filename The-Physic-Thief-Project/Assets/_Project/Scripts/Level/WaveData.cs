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
        [Tooltip("The wave comes out of the ground around the player, most of it in front of him, one enemy after the other. " +
                 "The times of the groups do not count then; the cap does: with it the others wait until there is room.")]
        [SerializeField] private bool spawnTogether;
        [Tooltip("Spawn Together: the first three come out near the player, in front of him, the others farther and farther up to " +
                 "about this distance (meters). The larger it is, the farther they are from each other.")]
        [Min(6f)] [SerializeField] private float spawnDistance = 28f;
        [Tooltip("Spawn Together: seconds between the first and the last enemy.")]
        [Min(0f)] [SerializeField] private float spawnWindow = 7f;
        [Tooltip("Seconds (more or less) an enemy looks around before it starts hunting the player. It notices him earlier if it sees " +
                 "him, is hit or has something pasted on it. 0 = it hunts him from the moment it appears.")]
        [Min(0f)] [SerializeField] private float noticeDelay;
        [Tooltip("Seconds of pause before this wave, its 'another wave is coming' countdown included. " +
                 "With every upgrade collected only the countdown is left. Negative = the pause is the one set in the step of the WaveDirector.")]
        [SerializeField] private float breakBefore = -1f;
        [SerializeField] private List<SpawnGroup> groups = new List<SpawnGroup>();

        public string DisplayName => displayName;
        public int MaxAliveEnemies => maxAliveEnemies;
        public bool SpawnTogether => spawnTogether;
        public float SpawnDistance => spawnDistance;
        public float SpawnWindow => spawnWindow;
        public float NoticeDelay => noticeDelay;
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
            noticeDelay = Mathf.Max(0f, noticeDelay);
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
