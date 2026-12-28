using UnityEngine;

namespace PhysicsThief.Level
{
    /// <summary>
    /// A cable on the ground that shows where a plate is and lights up while that plate is satisfied.
    /// The path is the one of the LineRenderer: edit its points in the Scene view.
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class PuzzleWire : MonoBehaviour
    {
        [SerializeField] private PressurePlate plate;
        [SerializeField] private Material offMaterial;
        [SerializeField] private Material onMaterial;

        private LineRenderer line;
        private bool lit;

        private void Awake()
        {
            line = GetComponent<LineRenderer>();
            Show(false);
        }

        private void Update()
        {
            bool satisfied = plate != null && plate.IsSatisfied;
            if (satisfied != lit) Show(satisfied);
        }

        private void Show(bool on)
        {
            lit = on;
            line.sharedMaterial = on ? onMaterial : offMaterial;
        }
    }
}
