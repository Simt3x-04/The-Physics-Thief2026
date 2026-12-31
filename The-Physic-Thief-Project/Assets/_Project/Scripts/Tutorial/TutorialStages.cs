using System.Collections.Generic;
using UnityEngine.InputSystem;
using PhysicsThief.UI;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// The content of the tutorial, in order. To add a stage: build it here and add it to the list; the card, the
    /// "Well done!" and the passage to the next stage are handled by InteractiveTutorial.
    ///
    /// Stage 1 - Movement: W A S D (each key once), Space (jump), Shift held while moving (sprint), C held (crouch).
    /// Stage 2 - Copy properties: right click held on an object (scan), then a number key that really copies a property
    ///           into the briefcase, and one discarded from the open briefcase (X).
    /// Stage 3 - Paste properties: a slot selected with its number, then left click that really pastes a property onto an object, and a Velocity pasted with
    ///           hold, aim and release.
    /// Stage 4 - Combo: two full slots selected together (number keys, not scanning), then pasted with one click.
    /// Stage 5 - Fight: a still carrot (TutorialTarget) appears in front of the player, who hits it with launched objects
    ///           until it is defeated.
    /// Stage 6 - First wave: a standard wave of three carrots (TutorialWave), with tips on good combos.
    ///
    /// The tips explain the properties while the player uses them. They follow the rules of DamageRules, HardnessReactor and
    /// EnemyBase: in an impact speed and hardness weigh the most, up to hardness 3 things shatter, a soft target takes more
    /// damage, 100+ burns organic enemies (carrots are Organic), 0 or less freezes, a huge mass pins.
    /// </summary>
    internal static class TutorialStages
    {
        private const float SprintHoldSeconds = 0.4f;
        private const float CrouchHoldSeconds = 0.1f;
        private const float ScanHoldSeconds = 0.3f;

        public static List<TutorialStage> Build(TutorialPlayerEvents player, TutorialTarget target, TutorialWave wave)
        {
            return new List<TutorialStage>
            {
                Movement(),
                Copy(player),
                Paste(player),
                Combo(player),
                Fight(target),
                Wave(wave)
            };
        }

        private static TutorialStage Movement()
        {
            var stage = new TutorialStage { Title = "Movement" };
            stage.Tasks.Add(new PressKeysTask("Move",
                new[] { Key.W, Key.A, Key.S, Key.D }, new[] { "W", "A", "S", "D" }));
            stage.Tasks.Add(new PressKeysTask("Jump", new[] { Key.Space }, new[] { "Space" }));
            stage.Tasks.Add(new HoldTask("Sprint", new[] { "Shift" }, "Hold while moving", SprintHoldSeconds,
                kb => (kb[Key.LeftShift].isPressed || kb[Key.RightShift].isPressed) && AnyMoveKey(kb)));
            stage.Tasks.Add(new HoldTask("Crouch", new[] { "C" }, "Hold", CrouchHoldSeconds,
                kb => kb[Key.C].isPressed));
            return stage;
        }

        // Scanning = right click held with an object under the crosshair (the scanner panel shows its properties);
        // copying = a number pressed while scanning, and the property really landed in the briefcase.
        private static TutorialStage Copy(TutorialPlayerEvents player)
        {
            var stage = new TutorialStage
            {
                Title = "Copy properties",
                Hint = "Copy a property, then discard it",
                Tips = new[]
                {
                    "Velocity is how fast an object flies when you launch it",
                    "Hardness goes from 1 to 10: the harder an object, the more its hits hurt",
                    "Mass is the weight: a heavy object hits harder than a light one",
                    "Things that move have Velocity to copy, rocks and metal have Hardness"
                }
            };
            stage.Tasks.Add(new HoldTask("Scan", new[] { MouseIcons.RightKey }, "Hold on an object", ScanHoldSeconds,
                kb => player.IsScanningSomething));
            stage.Tasks.Add(new ConditionTask("Copy", new[] { "1-5" }, "Press a number while scanning",
                () => player.Copied > 0));
            stage.Tasks.Add(new ConditionTask("Discard", new[] { "X" }, "Open the bag, click a property",
                () => player.Trashed > 0));
            return stage;
        }

        // Pasting = left click on an object with a property in the briefcase (for a Velocity it happens on release, once
        // the object has been launched). The briefcase may be empty after the discard of stage 2, hence the hint.
        private static TutorialStage Paste(TutorialPlayerEvents player)
        {
            var stage = new TutorialStage
            {
                Title = "Paste properties",
                Hint = "Copy a property, paste it on another object",
                Tips = new[]
                {
                    "To launch: copy a Velocity, hold the button on an object, aim the arrow, release",
                    "More Velocity = a faster throw and more damage",
                    "With Hardness 3 or less an object breaks when it hits something, from 4 up it holds"
                }
            };
            stage.Tasks.Add(new ConditionTask("Select", new[] { "1-5" }, "Pick a full slot, not scanning",
                () => player.SelectedFullSlots > 0 || player.Pasted > 0));
            stage.Tasks.Add(new ConditionTask("Paste", new[] { MouseIcons.LeftKey }, "Click on an object",
                () => player.Pasted > 0));
            stage.Tasks.Add(new ConditionTask("Launch", new[] { MouseIcons.LeftKey }, "Velocity: hold, aim, release",
                () => player.VelocitiesLaunched > 0));
            return stage;
        }

        // Without scanning, the number keys toggle the selection of the slots, and a paste uses every selected slot at once.
        private static TutorialStage Combo(TutorialPlayerEvents player)
        {
            var stage = new TutorialStage
            {
                Title = "Combo",
                Hint = "Paste several properties at once",
                Tips = new[]
                {
                    "Velocity makes it fly, Hardness makes it hurt: together they are a deadly shot",
                    "A soft object does little damage even when it is fast: add Hardness"
                }
            };
            stage.Tasks.Add(new ConditionTask("Select", new[] { "1-5" }, "Select two different properties",
                () => player.SelectedFullSlots >= 2));
            stage.Tasks.Add(new ConditionTask("Combine", new[] { MouseIcons.LeftKey }, "Paste them on one object",
                () => player.Combos > 0));
            return stage;
        }

        // A carrot that never moves nor attacks; objects launched at it (pasted velocity) hurt it, until it is defeated.
        private static TutorialStage Fight(TutorialTarget target)
        {
            var stage = new TutorialStage
            {
                Title = "Fight",
                Hint = "Launch objects at the carrot",
                Maintain = target.Maintain,
                Tips = new[]
                {
                    "Paste a Velocity on an object near you and aim it at the carrot",
                    "Too little damage? Use a faster Velocity, or add Hardness to the object",
                    "Paste a low Hardness on the carrot: every hit will hurt it more"
                }
            };
            stage.Tasks.Add(new ConditionTask("Hit", new[] { MouseIcons.LeftKey }, "Launch something at the carrot",
                () => target.WasHit));
            stage.Tasks.Add(new ProgressTask("Defeat", new[] { "HP" }, "Keep hitting until it falls",
                () => target.DamageTaken));
            return stage;
        }

        // A real wave of carrots (they move and attack), with tips on good combos in turn at the bottom of the card.
        private static TutorialStage Wave(TutorialWave wave)
        {
            var stage = new TutorialStage
            {
                Title = "Your first wave",
                Hint = "Use everything you learned",
                Outro = "Defeat all the waves to free Gino!",
                Maintain = wave.Maintain,
                Tips = new[]
                {
                    "Hardness + Velocity on the same object = a deadly shot",
                    "Paste a low Hardness on a carrot, then hit it: it takes more damage",
                    "Temperature 100 or more sets carrots on fire",
                    "Temperature 0 or less freezes them",
                    "A huge Mass pins them to the ground",
                    "Hurt? Press E on an apple to heal"
                }
            };
            stage.Tasks.Add(new ProgressTask("Clear", new[] { "Wave" }, "Defeat every carrot",
                () => wave.Progress));
            return stage;
        }

        private static bool AnyMoveKey(Keyboard kb) =>
            kb[Key.W].isPressed || kb[Key.A].isPressed || kb[Key.S].isPressed || kb[Key.D].isPressed;
    }
}
