using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// One stage of the tutorial: a title, a hint at the bottom of the card and the tasks the player must complete.
    /// The stage ends when every task is done.
    /// </summary>
    internal class TutorialStage
    {
        public string Title;
        public string Hint;

        /// <summary>
        /// Optional set-up (e.g. spawn the target): called when the stage appears and then every frame while it runs,
        /// so it must do nothing when everything is already in place.
        /// </summary>
        public Action Maintain;

        /// <summary>Optional tips shown in turn in place of the hint, a few seconds each. Up to about 80 letters.</summary>
        public string[] Tips;

        /// <summary>Optional message shown under the health bar when the stage ends (OutroSeconds).</summary>
        public string Outro;

        public readonly List<TutorialTask> Tasks = new List<TutorialTask>();
    }

    /// <summary>
    /// One row of the card: the key caps to show, an action ("Move") and an optional detail line under it.
    /// Subclasses decide when the task is done and how full each key cap is.
    /// </summary>
    internal abstract class TutorialTask
    {
        public readonly string[] Keys;     // the labels of the key caps
        public readonly string Action;
        public readonly string Detail;     // may be null
        public bool Done { get; protected set; }

        protected TutorialTask(string[] keys, string action, string detail)
        {
            Keys = keys;
            Action = action;
            Detail = detail;
        }

        /// <summary>Reads this frame (only called while playing and while the task is not done) and updates Done.</summary>
        public abstract void Tick(Keyboard kb, float dt);

        /// <summary>How full key cap 'index' is, 0-1.</summary>
        public abstract float CapProgress(int index);
    }

    /// <summary>Done when every key has been pressed at least once. Each cap fills on its own key.</summary>
    internal sealed class PressKeysTask : TutorialTask
    {
        private readonly Key[] keys;
        private readonly bool[] pressed;

        public PressKeysTask(string action, Key[] keys, string[] names, string detail = null)
            : base(names, action, detail)
        {
            this.keys = keys;
            pressed = new bool[keys.Length];
        }

        public override void Tick(Keyboard kb, float dt)
        {
            bool all = true;
            for (int i = 0; i < keys.Length; i++)
            {
                if (kb[keys[i]].isPressed) pressed[i] = true;
                all &= pressed[i];
            }
            Done = all;
        }

        public override float CapProgress(int index) => pressed[index] ? 1f : 0f;
    }

    /// <summary>
    /// Done when the condition has been true for 'seconds' in total (not necessarily in one go). The caps fill up gradually.
    /// </summary>
    internal sealed class HoldTask : TutorialTask
    {
        private readonly Func<Keyboard, bool> condition;
        private readonly float seconds;
        private float held;

        public HoldTask(string action, string[] names, string detail, float seconds, Func<Keyboard, bool> condition)
            : base(names, action, detail)
        {
            this.seconds = seconds;
            this.condition = condition;
        }

        public override void Tick(Keyboard kb, float dt)
        {
            if (condition(kb)) held += dt;
            Done = held >= seconds;
        }

        public override float CapProgress(int index) => Mathf.Clamp01(held / seconds);
    }

    /// <summary>Done the first time the condition is true (e.g. a property has been copied). The caps fill when done.</summary>
    internal sealed class ConditionTask : TutorialTask
    {
        private readonly Func<bool> condition;

        public ConditionTask(string action, string[] names, string detail, Func<bool> condition)
            : base(names, action, detail)
        {
            this.condition = condition;
        }

        public override void Tick(Keyboard kb, float dt)
        {
            if (condition()) Done = true;
        }

        public override float CapProgress(int index) => Done ? 1f : 0f;
    }

    /// <summary>Progress driven by a 0-1 value (e.g. the health taken from the target); it never goes back. Done at 1.</summary>
    internal sealed class ProgressTask : TutorialTask
    {
        private readonly Func<float> progress;
        private float value;

        public ProgressTask(string action, string[] names, string detail, Func<float> progress)
            : base(names, action, detail)
        {
            this.progress = progress;
        }

        public override void Tick(Keyboard kb, float dt)
        {
            value = Mathf.Max(value, Mathf.Clamp01(progress()));
            Done = value >= 1f;
        }

        public override float CapProgress(int index) => value;
    }
}
