using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.Tutorial
{
    /// <summary>
    /// What the player has really done with the briefcase, counted from the scanner's events and the briefcase content.
    /// The counts are reset at every stage (ResetCounts), so what was done in an earlier stage does not count.
    /// </summary>
    internal class TutorialPlayerEvents
    {
        public PlayerScanner Scanner { get; private set; }
        public BriefcaseInventory Briefcase { get; private set; }

        public int Copied { get; private set; }               // properties copied into the briefcase
        public int Trashed { get; private set; }              // properties thrown away with X
        public int Pasted { get; private set; }               // pastes onto an object (any kind)
        public int VelocitiesLaunched { get; private set; }   // velocity pastes (hold, aim, release)
        public int Combos { get; private set; }               // pastes of two or more properties at once

        /// <summary>True while right click is held with an object under the crosshair.</summary>
        public bool IsScanningSomething => Scanner != null && Scanner.CurrentTarget != null;

        /// <summary>Slots that are selected and hold a property (they would all go in the next paste).</summary>
        public int SelectedFullSlots
        {
            get
            {
                if (Briefcase == null) return 0;
                BriefcaseModel model = Briefcase.Model;
                int count = 0;
                for (int i = 0; i < model.UnlockedSlots; i++)
                    if (model.IsSelected(i) && model.GetSlot(i).HasValue) count++;
                return count;
            }
        }

        private int aimReleaseFrame = -1;
        private int filledLastFrame;

        public void Hook(Object context)
        {
            Briefcase = Object.FindFirstObjectByType<BriefcaseInventory>();
            Scanner = Object.FindFirstObjectByType<PlayerScanner>();
            if (Scanner == null)
            {
                Debug.LogWarning("[InteractiveTutorial] No PlayerScanner in the scene: the briefcase stages cannot be completed.",
                                 context);
                return;
            }
            Scanner.OnPropertyCopied += HandleCopied;
            Scanner.OnPropertyPasted += HandlePasted;
            Scanner.OnAimEnded += HandleAimEnded;
        }

        public void Unhook()
        {
            if (Scanner == null) return;
            Scanner.OnPropertyCopied -= HandleCopied;
            Scanner.OnPropertyPasted -= HandlePasted;
            Scanner.OnAimEnded -= HandleAimEnded;
        }

        public void ResetCounts()
        {
            Copied = Trashed = Pasted = VelocitiesLaunched = Combos = 0;
        }

        /// <summary>
        /// Call once per frame while playing. There is no "trashed" event: X counts when a property left the briefcase in
        /// the same frame X was pressed (the input handler and the scanner run before the tutorial). A paste empties
        /// slots too, but on a click.
        /// </summary>
        public void Tick(Keyboard kb)
        {
            if (Briefcase == null) return;
            int filled = FilledSlots();
            if (filled < filledLastFrame && kb[Key.X].wasPressedThisFrame) Trashed++;
            filledLastFrame = filled;
        }

        private int FilledSlots()
        {
            BriefcaseModel model = Briefcase.Model;
            int count = 0;
            for (int i = 0; i < model.UnlockedSlots; i++)
                if (model.GetSlot(i).HasValue) count++;
            return count;
        }

        private void HandleCopied(AttributeType type) => Copied++;

        // A velocity paste ends its aim and is applied in the same frame (PlayerScanner.UpdateAiming): an aim that ends
        // without a paste (target destroyed, scanner disabled) does not count.
        private void HandleAimEnded() => aimReleaseFrame = Time.frameCount;

        private void HandlePasted()
        {
            Pasted++;
            if (aimReleaseFrame == Time.frameCount) VelocitiesLaunched++;

            // The slots are already emptied when this event fires: compare with the count of the last frame.
            if (Briefcase != null && filledLastFrame - FilledSlots() >= 2) Combos++;
        }
    }
}
