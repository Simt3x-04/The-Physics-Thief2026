using System;
using System.Collections;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Enemies;
using PhysicsThief.Items;
using PhysicsThief.Tutorial;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Chains the waves of a level on top of the WaveSpawner: each step starts when the previous one has been cleared,
    /// the last one being the final boss. A boss spawned by a step starts fighting at once.
    /// - "Snooze and retry": the enemies of the current step are removed and the step starts again; cleared steps stay
    ///   cleared (the player keeps the progress, like with a checkpoint).
    /// - A step can have a grace period before it: a quiet time to explore, that ends early when every slot upgrade of
    ///   the scene has been collected, and then a warning with a countdown (shown by WaveWarningUI).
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

            [Header("Before this wave")]
            [Tooltip("Quiet time after the previous wave (after the tutorial for the first step), in seconds. " +
                     "0 = the normal pause between waves.")]
            [Min(0f)] public float gracePeriod;
            [Tooltip("The grace period ends as soon as every slot upgrade of the scene has been collected.")]
            public bool endGraceWhenUpgradesCollected = true;
            [Tooltip("Seconds of 'another wave is coming' countdown before this wave starts. 0 = no warning.")]
            [Min(0f)] public float warningTime;
        }

        [SerializeField] private Step[] steps = new Step[0];

        [Header("Timing (seconds)")]
        [SerializeField, Min(0f)] private float firstWaveDelay = 3f;
        [Tooltip("Pause before a step without a grace period (the boss).")]
        [SerializeField, Min(0f)] private float pauseBetweenWaves = 10f;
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
        private bool hornSounded;   // every wave has one horn: with the countdown, or at its start if it has none

        /// <summary>Index of the current step; equal to StepCount once everything has been cleared.</summary>
        public int CurrentStep { get; private set; }
        public int StepCount => steps.Length;
        public bool AllCleared => CurrentStep >= steps.Length;

        /// <summary>Short name of a step for the run timer: the name of its wave, "Boss" for a boss.</summary>
        public string StepName(int index)
        {
            WaveData wave = index >= 0 && index < steps.Length ? steps[index].wave : null;
            if (wave == null) return "Wave " + (index + 1);
            foreach (WaveData.SpawnGroup group in wave.Groups)
                if (group != null && group.enemyPrefab is BossBase) return "Boss";
            return wave.DisplayName;
        }

        /// <summary>Seconds left of the grace period (0 when there is none).</summary>
        public float GraceTimeLeft { get; private set; }
        /// <summary>Seconds left before the announced wave starts (0 when no wave is being announced).</summary>
        public float WarningTimeLeft { get; private set; }

        /// <summary>Seconds before the next wave starts, its countdown included (0 while a wave is running).</summary>
        public float TimeToNextWave => GraceTimeLeft > 0f && !AllCleared ? GraceTimeLeft + steps[CurrentStep].warningTime : WarningTimeLeft;

        private SlotUpgradeItem[] upgrades = new SlotUpgradeItem[0];

        /// <summary>Slot upgrades placed in the scene. The duration upgrades are a bonus: they do not count.</summary>
        public int UpgradeCount => upgrades.Length;
        public int CollectedUpgrades
        {
            get
            {
                int collected = 0;
                foreach (SlotUpgradeItem item in upgrades)
                    if (item == null || item.IsCollected) collected++;
                return collected;
            }
        }

        private void Start()
        {
            // Collected items are only hidden, so these references stay valid.
            upgrades = FindObjectsByType<SlotUpgradeItem>(FindObjectsSortMode.None);
            subscribedTo = GameManager.Instance;
            if (subscribedTo != null) subscribedTo.OnRetryRequested += HandleRetry;
            // Not through Schedule: BeginRun may finish inside StartCoroutine and schedule the first wave itself.
            StartCoroutine(BeginRun());
        }

        /// <summary>
        /// The real game starts when the interactive tutorial is over (its own wave cleared): the run timer starts (it
        /// stops when the boss is killed) and the first wave comes after its grace period, or firstWaveDelay if it has none.
        /// </summary>
        private IEnumerator BeginRun()
        {
            while (InteractiveTutorial.IsRunning) yield return null;

            started = true;
            if (GameManager.Instance != null) GameManager.Instance.StartRunTimer();
            if (steps.Length > 0) Schedule(BreakThenStartStep(firstWaveDelay));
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
            BeginStep();
        }

        /// <summary>The time between two waves: grace period (or the normal pause), warning, then the wave.</summary>
        private IEnumerator BreakThenStartStep(float normalPause)
        {
            Step next = steps[CurrentStep];
            // A pause set on the wave itself counts more than the one of the step, and includes the countdown.
            bool ownBreak = next.wave != null && next.wave.HasOwnBreak;
            float grace = ownBreak ? Mathf.Max(0f, next.wave.BreakBefore - next.warningTime) : next.gracePeriod;
            if (grace > 0f)
            {
                GraceTimeLeft = grace;
                while (GraceTimeLeft > 0f && (ownBreak || !next.endGraceWhenUpgradesCollected || !AllUpgradesCollected()))
                {
                    yield return null;
                    GraceTimeLeft -= Time.deltaTime;
                }
                GraceTimeLeft = 0f;
            }
            else if (!ownBreak) yield return new WaitForSeconds(normalPause);

            WarningTimeLeft = next.warningTime;
            if (WarningTimeLeft > 0f) SoundHorn();
            while (WarningTimeLeft > 0f)
            {
                yield return null;
                WarningTimeLeft -= Time.deltaTime;
            }
            WarningTimeLeft = 0f;

            BeginStep();
        }

        /// <summary>False if the scene has no upgrades: the grace period then lasts its full time.</summary>
        private bool AllUpgradesCollected() => UpgradeCount > 0 && CollectedUpgrades >= UpgradeCount;

        private void BeginStep()
        {
            pending = null;
            if (AllCleared) return;

            Step step = steps[CurrentStep];
            if (step.spawner == null || step.wave == null)
            {
                Debug.LogError($"[WaveDirector] Step {CurrentStep + 1} has no spawner or no wave.", this);
                return;
            }

            running = step.spawner;
            running.WaveCompleted += HandleWaveCompleted;
            running.EnemySpawned += HandleEnemySpawned;
            if (!running.StartWave(step.wave)) Detach();
            else if (!hornSounded) SoundHorn();
            hornSounded = false;   // ready for the next wave, or for this one again after a retry
        }

        private void SoundHorn()
        {
            hornSounded = true;
            AudioManager.Play(SfxKeys.WaveWarning);
        }

        private void HandleEnemySpawned(EnemyBase enemy)
        {
            if (!(enemy is BossBase boss)) return;
            boss.Engage();
            AudioManager.SetMusic(MusicTrackId.Boss);
        }

        private void HandleWaveCompleted(WaveData wave)
        {
            Detach();
            CurrentStep++;
            AudioManager.SetMusic(AllCleared ? MusicTrackId.None : MusicTrackId.Ambient);
            if (!AllCleared) Schedule(BreakThenStartStep(pauseBetweenWaves));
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

            // No enemies around: the grace period and the countdown simply go on.
            if (GraceTimeLeft > 0f || WarningTimeLeft > 0f) return;

            if (running != null)
            {
                WaveSpawner spawner = running;
                Detach();
                spawner.StopWave(true);
                AudioManager.SetMusic(MusicTrackId.Ambient);   // the boss comes back with the wave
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
