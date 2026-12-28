using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using PhysicsThief.Core;
using PhysicsThief.Level;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// Interactive tutorial: the first thing the player sees when a level starts. It runs the stages of TutorialStages one
    /// after the other on a card (TutorialCardView); a stage ends when all its tasks are done, with a short "Well done!".
    /// While it runs the WaveDirector waits (IsRunning): the real game (run timer and first wave) starts when the tutorial
    /// wave of the last stage has been cleared.
    ///
    /// The files of the folder:
    ///   InteractiveTutorial  - this flow: creation in the level, passage between stages, waves and run timer on hold.
    ///   TutorialStages       - the content of the stages (texts, keys, conditions). Add a stage there.
    ///   TutorialTasks        - the kinds of task: press keys, hold, condition, progress.
    ///   TutorialPlayerEvents - what the player has really done with the briefcase (copies, trashes, pastes, combos).
    ///   TutorialTarget       - the still carrot of the fight stage (prefab set on the LevelManager).
    ///   TutorialWave         - the standard wave of the last stage (wave and spawner set on the LevelManager).
    ///   TutorialCardView     - the card: layout, key caps, font, animations.
    ///
    /// Created by itself in every scene that has a LevelManager: no prefab or scene wiring, apart from the fight target.
    /// It lives in the level scene, so leaving the level (main menu, reload) removes it and a new level starts it again.
    /// </summary>
    public class InteractiveTutorial : MonoBehaviour
    {
        private const float PopWaitSeconds = 0.35f;   // lets the last key cap finish its pop before "Well done!"
        private const float WellDoneSeconds = 1.5f;
        private const float OutroSeconds = 5f;        // "Well done!" with a closing message (TutorialStage.Outro)
        private const float TipSeconds = 5f;          // each tip (and the hint before them) stays this long

        private static InteractiveTutorial active;

        /// <summary>
        /// True while the tutorial is still running: the WaveDirector waits for it to end (after the tutorial wave) to
        /// start the run timer and the first real wave.
        /// </summary>
        public static bool IsRunning => active != null && !active.finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        // Runs after the Awake of the scene objects and before their Start: the WaveDirector already sees IsRunning.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (active != null) return;
            if (FindFirstObjectByType<LevelManager>() == null) return;   // main menu: nothing to teach

            var root = new GameObject("InteractiveTutorial");
            SceneManager.MoveGameObjectToScene(root, scene);
            active = root.AddComponent<InteractiveTutorial>();
        }

        private readonly TutorialPlayerEvents player = new TutorialPlayerEvents();
        private TutorialTarget target;
        private TutorialWave wave;
        private TutorialCardView view;
        private float tipTimer;
        private int nextTip;
        private List<TutorialStage> stages;
        private int stageIndex;
        private bool completing;
        private bool finished;

        private TutorialStage Stage => stages[stageIndex];

        private void Awake()
        {
            view = new TutorialCardView(gameObject);
        }

        private void Start()
        {
            player.Hook(this);
            target = new TutorialTarget(this);
            wave = new TutorialWave(this);
            stages = TutorialStages.Build(player, target, wave);

            view.LoadFont();
            ShowStage(0);
            StartCoroutine(view.FadeIn());
        }

        private void OnDestroy()
        {
            if (active == this) active = null;
            player.Unhook();
            wave?.Dispose();
        }

        private void Update()
        {
            GameManager gm = GameManager.Instance;
            bool playing = gm == null || gm.State == GameState.Playing;

            // Hidden under the pause menu, the death screen and the "How to play" guide.
            view.SetVisible(playing && !finished);
            if (!playing || finished) return;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // DEBUG: T completes the whole tutorial at once. Not in the final build.
            if (Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame && Time.timeScale > 0f)
            {
                DebugSkip();
                return;
            }
            // DEBUG: N skips the current stage only. Not in the final build.
            if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame && Time.timeScale > 0f && !completing)
            {
                DebugSkipStage();
                return;
            }
            // DEBUG: B shows / hides the closing banner without completing anything. Not in the final build.
            if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame && !completing)
                view.ToggleBanner(stages[stages.Count - 1].Outro);
#endif

            view.Animate();
            if (completing) return;

            Keyboard kb = Keyboard.current;
            if (kb == null || Time.timeScale <= 0f) return;

            player.Tick(kb);
            Stage.Maintain?.Invoke();
            RotateTips();

            bool allDone = true;
            foreach (TutorialTask task in Stage.Tasks)
            {
                if (!task.Done) task.Tick(kb, Time.deltaTime);
                allDone &= task.Done;
            }

            if (allDone) StartCoroutine(CompleteStage());
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>DEBUG: goes straight to the next stage; from the last one, ends the tutorial.</summary>
        private void DebugSkipStage()
        {
            if (stageIndex + 1 >= stages.Count)
            {
                DebugSkip();
                return;
            }
            target.Remove();   // the still carrot, if this was the fight stage
            Debug.Log($"[InteractiveTutorial] Stage \"{Stage.Title}\" skipped (debug key N).", this);
            ShowStage(stageIndex + 1);
        }

        /// <summary>DEBUG: ends the tutorial now, from any stage, and removes its enemies. The real game starts.</summary>
        private void DebugSkip()
        {
            StopAllCoroutines();
            target.Remove();
            wave.Cancel();
            finished = true;
            view.SetVisible(false);
            Debug.Log("[InteractiveTutorial] Tutorial skipped (debug key).", this);
        }
#endif

        private void ShowStage(int index)
        {
            stageIndex = index;
            player.ResetCounts();   // what was done in an earlier stage does not count
            view.Show(Stage);
            tipTimer = 0f;
            nextTip = 0;
            Stage.Maintain?.Invoke();
        }

        /// <summary>The hint first, then the tips of the stage in turn (if it has any), TipSeconds each.</summary>
        private void RotateTips()
        {
            string[] tips = Stage.Tips;
            if (tips == null || tips.Length == 0) return;

            tipTimer += Time.deltaTime;
            if (tipTimer < TipSeconds) return;
            tipTimer = 0f;
            view.SetHint(tips[nextTip]);
            nextTip = (nextTip + 1) % tips.Length;
        }

        private IEnumerator CompleteStage()
        {
            completing = true;
            yield return new WaitForSeconds(PopWaitSeconds);

            view.ShowWellDone(Stage.Outro);
            yield return new WaitForSeconds(Stage.Outro != null ? OutroSeconds : WellDoneSeconds);
            yield return view.FadeOut();

            if (stageIndex + 1 < stages.Count)
            {
                ShowStage(stageIndex + 1);
                yield return view.FadeIn();
                completing = false;
            }
            else
            {
                finished = true;
            }
        }
    }
}
