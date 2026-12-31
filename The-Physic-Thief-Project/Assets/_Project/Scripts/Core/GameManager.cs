using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using PhysicsThief.UI;

namespace PhysicsThief.Core
{
    /// <summary>
    /// Persistent singleton: manages the global game flow (state, scenes, pause, death, ending).
    /// Must be placed as a root GameObject in the MainMenu scene (the first one in the Scene List).
    /// </summary>
    [DefaultExecutionOrder(-1000)]   // Instance must exist before the level objects subscribe to its events
    public class GameManager : Singleton<GameManager>
    {
        [Header("Scenes (must be in the Scene List of Build Profiles)")]
        [SerializeField] private string mainMenuScene = "MainMenu";
        [SerializeField] private string[] levelScenes;

        [Header("Tutorial")]
        [Tooltip("Show the 'How to play' guide (TutorialScreen) when a level finishes loading. H reopens it during play.")]
        [SerializeField] private bool showTutorialOnLevelStart = true;
        [Tooltip("Font of the guide: the same TMP font asset as the main menu (BBH Bogle SDF).")]
        [SerializeField] private TMP_FontAsset tutorialFont;

        public TMP_FontAsset TutorialFont => tutorialFont;

        [Header("Retry")]
        [Tooltip("What 'Snooze and retry' does before the first checkpoint (the end of the tutorial). On: it loads the level again, " +
                 "as in a new game. Off: the player respawns and keeps the progress. After a checkpoint he always keeps it.")]
        [SerializeField] private bool restartLevelOnRetry = true;

        /// <summary>True if "Snooze and retry" loads the level again instead of going back to the last checkpoint.</summary>
        public bool RestartLevelOnRetry => restartLevelOnRetry && !CheckpointReached;

        /// <summary>True once a wave has been cleared in this level: from then on a death only costs the wave being fought.</summary>
        public bool CheckpointReached { get; private set; }

        /// <summary>Called by the WaveDirector at the end of every wave, the one of the tutorial included.</summary>
        public void ReachCheckpoint()
        {
            CheckpointReached = true;
        }

        [Header("Status (read-only at runtime)")]
        [SerializeField] private int currentLevel;
        [SerializeField] private GameState gameState = GameState.MainMenu;

        public int CurrentLevel => currentLevel;
        public GameState State => gameState;

        // ── Run timer ────────────────────────────────────────────────────────
        // Counts only while the state is Playing: pause, death screen and loading do not count.
        private bool runTimerRunning;

        /// <summary>Seconds of play from the start of the level to the boss kill (or up to now, while running).</summary>
        public float RunTime { get; private set; }
        public bool IsRunTimerRunning => runTimerRunning;

        /// <summary>Starts the run timer from zero (called when the level starts).</summary>
        public void StartRunTimer()
        {
            RunTime = 0f;
            runTimerRunning = true;
        }

        /// <summary>Stops the run timer (called when the boss is killed): RunTime keeps the final time.</summary>
        public void StopRunTimer()
        {
            runTimerRunning = false;
        }

        /// <summary>Formats seconds as hh:mm:ss (e.g. 00:04:07).</summary>
        public static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(Mathf.Max(0f, seconds));
            return $"{total / 3600:00}:{total / 60 % 60:00}:{total % 60:00}";
        }

        private void Update()
        {
            if (runTimerRunning && gameState == GameState.Playing) RunTime += Time.deltaTime;
        }

        /// <summary>Triggered on every state change: HUDs, screens, and audio register here.</summary>
        public event Action<GameState> OnGameStateChanged;

        /// <summary>
        /// Triggered by "Snooze and retry" when the level is NOT restarted from scratch (see RestartLevelOnRetry):
        /// the LevelManager respawns the player and resets the area.
        /// </summary>
        public event Action OnRetryRequested;

        public void StartGame()
        {
            LoadLevel(0);
        }

        public void LoadLevel(int levelId)
        {
            if (gameState == GameState.Loading) return;

            if (levelScenes == null || levelId < 0 || levelId >= levelScenes.Length)
            {
                Debug.LogError($"[GameManager] Level {levelId} not configured");
                return;
            }

            currentLevel = levelId;
            StartCoroutine(LoadSceneRoutine(levelScenes[levelId], GameState.Playing));
        }

        public void LoadMainMenu()
        {
            if (gameState == GameState.Loading) return;
            StartCoroutine(LoadSceneRoutine(mainMenuScene, GameState.MainMenu));
        }

        private IEnumerator LoadSceneRoutine(string sceneName, GameState stateAfterLoad, bool allowTutorial = true)
        {
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"[GameManager] The scene '{sceneName}' is not in the Scene List.");
                yield break;
            }

            SetState(GameState.Loading);
            CheckpointReached = false;   // the scene starts again from scratch
            StopRunTimer();              // left in the middle of a run: its clock must not go on in the next one

            LoadingScreen.Show();
            yield return null;   // draw the loading indicator before the heavy work starts

            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
            while (!op.isDone)
            {
                LoadingScreen.SetProgress(op.progress);
                yield return null;
            }

            LoadingScreen.Hide();
            bool showTutorial = allowTutorial && stateAfterLoad == GameState.Playing && showTutorialOnLevelStart;
            SetState(showTutorial ? GameState.Tutorial : stateAfterLoad);
        }

        public void PauseGame()
        {
            if (gameState == GameState.Playing) SetState(GameState.Paused);
        }

        public void ResumeGame()
        {
            if (gameState == GameState.Paused) SetState(GameState.Playing);
        }
        /// <summary>Opens the "How to play" guide (H key, see TutorialScreen): gameplay freezes until it is closed.</summary>
        public void OpenTutorial()
        {
            if (gameState == GameState.Playing) SetState(GameState.Tutorial);
        }

        /// <summary>Closes the guide and goes back to playing.</summary>
        public void CloseTutorial()
        {
            if (gameState == GameState.Tutorial) SetState(GameState.Playing);
        }

        /// <summary>Called by the LevelManager when the player's HealthComponent.OnDied event fires: displays the death screen.</summary>
        public void ReportPlayerDeath()
        {
            if (gameState == GameState.Playing) SetState(GameState.GameOver);
        }

        /// <summary>Button "Play again" of the ending screen: a new run at once, without the guide.</summary>
        public void PlayAgain()
        {
            if (gameState != GameState.Ending) return;
            StartCoroutine(LoadSceneRoutine(SceneManager.GetActiveScene().name, GameState.Playing, allowTutorial: false));
        }

        /// <summary>Button "Snooze and retry" of the death screen.</summary>
        public void Retry()
        {
            if (gameState != GameState.GameOver) return;

            if (RestartLevelOnRetry)
            {
                // The guide has just been read: H opens it again.
                StartCoroutine(LoadSceneRoutine(SceneManager.GetActiveScene().name, GameState.Playing, allowTutorial: false));
                return;
            }

            SetState(GameState.Playing);
            OnRetryRequested?.Invoke();
        }

        /// <summary>After the victory over the boss: alarm, waking up, and final screen. TODO: alarm sound and fade.</summary>
        public void TriggerAlarmAwakeSequence()
        {
            SetState(GameState.Ending);
        }

        /// <summary>The ONLY point where the state changes: it manages time, the cursor, and notifies listeners.</summary>
        public void SetState(GameState newState)
        {
            if (gameState == newState) return;
            gameState = newState;

            // Paused, GameOver, Ending and Tutorial all freeze gameplay time.
            // Loading resets to 1 so async scene loads proceed even after a frozen state.
            bool frozen     = newState == GameState.Paused
                           || newState == GameState.GameOver
                           || newState == GameState.Ending
                           || newState == GameState.Tutorial;
            bool inGameplay = newState == GameState.Playing;

            if (newState == GameState.Loading) Time.timeScale = 1f;
            else                              Time.timeScale = frozen ? 0f : 1f;

            Cursor.lockState = inGameplay ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible   = !inGameplay;

            OnGameStateChanged?.Invoke(newState);
        }

        // ── Initial state policy ─────────────────────────────────────────────
        /// <summary>
        /// Applies cursor + timeScale for the serialised gameState so the very first frame
        /// is correct without an explicit SetState call.  Called by Awake in the surviving
        /// singleton instance.
        /// </summary>
        protected override void Awake()
        {
            base.Awake();
            if (Instance != this) return;   // duplicate — Singleton.Awake already destroys it

            bool frozen     = gameState == GameState.Paused
                           || gameState == GameState.GameOver
                           || gameState == GameState.Ending
                           || gameState == GameState.Tutorial;
            bool inGameplay = gameState == GameState.Playing;

            if (gameState == GameState.Loading) Time.timeScale = 1f;
            else                               Time.timeScale = frozen ? 0f : 1f;

            Cursor.lockState = inGameplay ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible   = !inGameplay;
        }
    }
}
