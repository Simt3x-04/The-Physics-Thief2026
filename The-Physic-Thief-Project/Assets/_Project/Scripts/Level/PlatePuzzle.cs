using UnityEngine;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Opens a gate when ALL its plates are satisfied at the same time (PressurePlate.IsSatisfied): a normal plate wants
    /// weight, an inverted one wants it gone. Leave the 'Gate' of the plates empty: only the puzzle drives it.
    /// </summary>
    public class PlatePuzzle : MonoBehaviour
    {
        [SerializeField] private PressurePlate[] plates = new PressurePlate[0];
        [SerializeField] private Gate gate;
        [Tooltip("On: once solved the gate stays open, so the player is never locked in when a pasted mass expires. " +
                 "Off: the gate closes as soon as a plate is no longer satisfied.")]
        [SerializeField] private bool staysOpen = true;

        /// <summary>True once the plates have all been satisfied together (and, if 'Stays Open' is off, still are).</summary>
        public bool IsSolved { get; private set; }

        private void FixedUpdate()
        {
            if (IsSolved && staysOpen) return;

            bool solved = AllSatisfied();
            if (solved == IsSolved) return;

            IsSolved = solved;
            if (gate != null) gate.SetOpen(solved);
        }

        private bool AllSatisfied()
        {
            if (plates.Length == 0) return false;
            foreach (PressurePlate plate in plates)
            {
                if (plate == null || !plate.IsSatisfied) return false;
            }
            return true;
        }
    }
}
