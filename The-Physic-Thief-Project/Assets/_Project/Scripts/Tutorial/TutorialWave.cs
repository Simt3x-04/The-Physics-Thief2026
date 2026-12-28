using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Level;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// The wave of the last stage: a normal wave (LevelManager.TutorialWave, three AngryCarrots) run by a normal
    /// WaveSpawner (LevelManager.TutorialWaveSpawner), so it has everything a standard wave has: spawn points away from
    /// the player, a cap on the enemies alive at once, full AI, the "Enemies left" counter and "Wave cleared!".
    /// On "Snooze and retry" the enemies of the wave are removed and the wave starts again, like the WaveDirector does.
    /// </summary>
    internal class TutorialWave
    {
        private const float RetryDelay = 3f;

        private readonly Object context;   // for the warning in the Console
        private WaveSpawner spawner;
        private WaveData wave;
        private GameManager subscribedTo;
        private bool started;
        private bool warned;
        private float restartAt = -1f;

        public TutorialWave(Object context)
        {
            this.context = context;
        }

        public bool IsCleared { get; private set; }
        public int Defeated { get; private set; }
        public int Total => wave != null ? wave.TotalEnemies : 0;

        /// <summary>Share of the wave defeated, 0-1.</summary>
        public float Progress => IsCleared ? 1f : Total > 0 ? (float)Defeated / Total : 0f;

        /// <summary>Starts the wave the first time; after a retry, starts it again once the breathing time is over.</summary>
        public void Maintain()
        {
            if (IsCleared) return;
            if (!started) Begin();
            else if (restartAt >= 0f && Time.time >= restartAt) Restart();
        }

        /// <summary>Stops the wave and removes its enemies (tutorial skipped).</summary>
        public void Cancel()
        {
            if (!started || IsCleared) return;
            Dispose();
            spawner.StopWave(true);
        }

        public void Dispose()
        {
            if (subscribedTo != null) subscribedTo.OnRetryRequested -= HandleRetry;
            if (spawner != null)
            {
                spawner.EnemyKilled -= HandleEnemyKilled;
                spawner.WaveCompleted -= HandleWaveCompleted;
            }
        }

        private void Begin()
        {
            LevelManager level = Object.FindFirstObjectByType<LevelManager>();
            spawner = level != null ? level.TutorialWaveSpawner : null;
            wave = level != null ? level.TutorialWave : null;
            if (spawner == null || wave == null)
            {
                if (!warned)
                    Debug.LogWarning("[InteractiveTutorial] No tutorial wave or wave spawner on the LevelManager: " +
                                     "the last stage cannot be completed.", context);
                warned = true;
                return;
            }

            started = true;
            spawner.EnemyKilled += HandleEnemyKilled;
            spawner.WaveCompleted += HandleWaveCompleted;
            subscribedTo = GameManager.Instance;
            if (subscribedTo != null) subscribedTo.OnRetryRequested += HandleRetry;
            StartWave();
        }

        private void HandleEnemyKilled(EnemyBase enemy) => Defeated++;

        private void HandleWaveCompleted(WaveData completed)
        {
            if (completed != wave) return;
            IsCleared = true;
            Dispose();
        }

        // The player died during the wave: clear it and start it again after a short breath.
        private void HandleRetry()
        {
            if (IsCleared) return;
            spawner.StopWave(true);
            Defeated = 0;
            restartAt = Time.time + RetryDelay;
        }

        private void Restart()
        {
            restartAt = -1f;
            if (!spawner.IsRunning) StartWave();
        }

        private void StartWave()
        {
            if (spawner.StartWave(wave)) AudioManager.Play(SfxKeys.WaveWarning);
        }
    }
}
