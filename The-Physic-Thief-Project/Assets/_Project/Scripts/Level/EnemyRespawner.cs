using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Enemies;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Brings the enemies back on "Snooze and retry" (the LevelManager moves the player to the last checkpoint): every
    /// enemy of the scene returns to its starting point with full health and no pasted property, the dead ones included,
    /// and flying projectiles disappear.
    /// Enemies need no setup, placing their prefab in the scene is enough: at load, before they wake up, an inactive copy
    /// of each one is stored, and on retry the enemies are replaced by fresh clones of those copies.
    /// </summary>
    [DefaultExecutionOrder(-500)]   // the copies must be taken before the Awake of the enemies
    public class EnemyRespawner : MonoBehaviour
    {
        private class EnemyPost
        {
            public GameObject template;
            public GameObject enemy;
            public Transform parent;
            public Vector3 position;
            public Quaternion rotation;
        }

        private readonly List<EnemyPost> posts = new List<EnemyPost>();
        private GameManager subscribedTo;

        /// <summary>How many enemies come back on every retry.</summary>
        public int EnemyCount => posts.Count;

        private void Awake()
        {
            var storage = new GameObject("EnemyTemplates");
            storage.transform.SetParent(transform, false);
            storage.SetActive(false);   // a clone created under an inactive object never wakes up

            foreach (EnemyBase enemy in FindObjectsByType<EnemyBase>(FindObjectsSortMode.None))
            {
                Transform t = enemy.transform;
                GameObject template = Instantiate(enemy.gameObject, t.position, t.rotation, storage.transform);
                template.name = enemy.name;
                posts.Add(new EnemyPost
                {
                    template = template,
                    enemy = enemy.gameObject,
                    parent = t.parent,
                    position = t.position,
                    rotation = t.rotation
                });
            }
        }

        // Start, not OnEnable: the GameManager certainly exists by now.
        private void Start()
        {
            subscribedTo = GameManager.Instance;
            if (subscribedTo != null) subscribedTo.OnRetryRequested += RespawnEnemies;
        }

        private void OnDestroy()
        {
            // The GameManager outlives the level.
            if (subscribedTo != null) subscribedTo.OnRetryRequested -= RespawnEnemies;
        }

        public void RespawnEnemies()
        {
            foreach (Projectile projectile in FindObjectsByType<Projectile>(FindObjectsSortMode.None))
            {
                Destroy(projectile.gameObject);
            }

            foreach (EnemyPost post in posts)
            {
                if (post.enemy != null)
                {
                    post.enemy.SetActive(false);   // Destroy waits for the end of the frame: no overlap with the new one
                    Destroy(post.enemy);
                }
                post.enemy = Instantiate(post.template, post.position, post.rotation, post.parent);
                post.enemy.name = post.template.name;
            }
        }
    }
}
