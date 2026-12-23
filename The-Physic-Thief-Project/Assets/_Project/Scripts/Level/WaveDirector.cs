using System;
using System.Collections;
using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Tutorial;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Chains the waves of a level on top of the WaveSpawner: each step starts when the previous one has been cleared,
    /// the last one being the final boss. A boss spawned by a step starts fighting at once.
    /// - "Snooze and retry": the enemies of the current step are removed and the step starts again; cleared steps stay
    ///   cleared (the player keeps the progress, like with a checkpoint).
    /// - When the last step is cleared the ending screen is shown (optional).
    /// Setup: use Tools > Physics Thief > Add Gameplay To Open Scene, or add this component by hand and fill 'Steps'
    /// with a WaveSpawner (Start On Play unticked) and a WaveData each. A spawner can be used by several steps.
    /// </summary>
    public class WaveDirector : MonoBehaviour
    {
        [Serializable]
        public class Step
        {
            [Tooltip("Where this wave spawns: its spawn points are the ones of this spawner.")]
            public WaveSpawner spawner;
            public WaveData wave;
        }

        [SerializeField] private Step[] steps = new Step[0];

        [Header("Timing (seconds)")]
        [SerializeField, Min(0f)] private float firstWaveDelay = 3f;
        [SerializeField, Min(0f)] private float pauseBetweenWaves = 5f;
        [Tooltip("Breathing space after 'Snooze and retry' before the current wave starts again.")]
        [SerializeField, Min(0f)] private float retryDelay = 3f;

        [Header("Ending")]
        [SerializeField] private bool endGameAfterLastWave = true;
        [Tooltip("Time to watch the boss die before the ending screen.")]
        [SerializeField, Min(0f)] private float endingDelay = 2.5f;

        private Coroutine pending;
        private WaveSpawner running;
        private GameManager subscribedTo;
        private bool started;   // false while the interactive tutorial holds the waves

        /// <summary>Index of the current step; equal to StepCount once everything has been cleared.</summary>
        public int CurrentStep { get; private set; }
        public int StepCount => steps.Length;
        public bool AllCleared => CurrentStep >= steps.Length;

        private void Start()
        {
            subscribedTo = GameManager.Instance;
            if (subscribedTo != null) subscribedTo.OnRetryRequested += HandleRetry;
            // Not through Schedule: BeginRun may finish inside StartCoroutine and schedule the first wave itself.
            StartCoroutine(BeginRun());
        }

        /// <summary>
        /// The real game starts when the interactive tutorial is over (its own wave cleared): the run timer starts (it
        /// stops when the boss is killed) and the first wave comes after firstWaveDelay.
        /// </summary>
        private IEnumerator BeginRun()
        {
            while (InteractiveTutorial.IsRunning) yield return null;

            started = true;
            if (GameManager.Instance != null) GameManager.Instance.StartRunTimer();
            if (steps.Length > 0) Schedule(StartCurrentStep(firstWaveDelay));
        }

        private void OnDestroy()
        {
            // The GameManager outlives the level.
            if (subscribedTo != null) subscribedTo.OnRetryRequested -= HandleRetry;
            Detach();
        }

        private void Schedule(IEnumerator routine)
        {
            if (pending != null) StopCoroutine(pending);
            pending = StartCoroutine(routine);
        }

        private IEnumerator StartCurrentStep(float delay)
        {
            yield return new WaitForSeconds(delay);
            pending = null;
            if (AllCleared) yield break;

            Step step = steps[CurrentStep];
            if (step.spawner == null || step.wave == null)
            {
                Debug.LogError($"[WaveDirector] Step {CurrentStep + 1} has no spawner or no wave.", this);
                yield break;
            }

            running = step.spawner;
            running.WaveCompleted += HandleWaveCompleted;
            running.EnemySpawned += HandleEnemySpawned;
            if (!running.StartWave(step.wave)) Detach();
        }

        private void HandleEnemySpawned(EnemyBase enemy)
        {
            if (enemy is BossBase boss) boss.Engage();
        }

        private void HandleWaveCompleted(WaveData wave)
        {
            Detach();
            CurrentStep++;
            if (!AllCleared) Schedule(StartCurrentStep(pauseBetweenWaves));
            else
            {
                // Last step = the boss is dead: stop the clock now, not after the ending delay
                if (GameManager.Instance != null) GameManager.Instance.StopRunTimer();
                if (endGameAfterLastWave) Schedule(EndGame());
            }
        }

        private IEnumerator EndGame()
        {
            yield return new WaitForSeconds(endingDelay);
            pending = null;
            if (GameManager.Instance != null) GameManager.Instance.TriggerAlarmAwakeSequence();
        }

        private void HandleRetry()
        {
            if (!started || steps.Length == 0) return;   // still in the tutorial: no wave to restart
            if (AllCleared)
            {
                // Died in the short time between the last kill and the ending screen.
                if (endGameAfterLastWave) Schedule(EndGame());
                return;
            }

            if (running != null)
            {
                WaveSpawner spawner = running;
                Detach();
                spawner.StopWave(true);
            }
            Schedule(StartCurrentStep(retryDelay));
        }

        private void Detach()
        {
            if (running != null)
            {
                running.WaveCompleted -= HandleWaveCompleted;
                running.EnemySpawned -= HandleEnemySpawned;
            }
            running = null;
        }
    }
}
