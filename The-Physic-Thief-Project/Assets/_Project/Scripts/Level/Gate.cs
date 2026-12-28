using UnityEngine;
using PhysicsThief.Audio;

namespace PhysicsThief.Level
{
    /// <summary>
    /// A gate that slides (default: up) and/or turns to an open position and back. It can be driven by a mechanism
    /// (SetOpen, e.g. a PressurePlate or a PlatePuzzle) or unlocked by the LevelManager (Open).
    /// For a hinged door whose pivot is on the hinge: 'Open Offset' at zero and an 'Open Rotation'.
    /// </summary>
    public class Gate : MonoBehaviour
    {
        [SerializeField] private int gateID;
        [Tooltip("Where the gate goes when open, relative to its closed position (default: up by 3.2 m).")]
        [SerializeField] private Vector3 openOffset = new Vector3(0f, 3.2f, 0f);
        [SerializeField] private float moveSpeed = 4f;
        [Tooltip("How much the gate is turned when open, relative to its closed rotation (degrees). Zero for sliding gates.")]
        [SerializeField] private Vector3 openRotation = Vector3.zero;
        [Tooltip("Degrees per second.")]
        [SerializeField] private float turnSpeed = 120f;

        private Vector3 closedPosition;
        private Quaternion closedRotation;
        private bool isOpen;

        public int GateID => gateID;
        public bool IsOpen => isOpen;

        private void Awake()
        {
            closedPosition = transform.position;
            closedRotation = transform.localRotation;
        }

        private void Update()
        {
            Vector3 target = isOpen ? closedPosition + openOffset : closedPosition;
            transform.position = Vector3.MoveTowards(transform.position, target, moveSpeed * Time.deltaTime);

            Quaternion targetRotation = isOpen ? closedRotation * Quaternion.Euler(openRotation) : closedRotation;
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, targetRotation, turnSpeed * Time.deltaTime);
        }

        public void Open() { SetOpen(true); }
        public void Close() { SetOpen(false); }

        public void SetOpen(bool open)
        {
            if (open == isOpen) return;
            isOpen = open;
            AudioManager.PlayAt(SfxKeys.Gate, transform.position);
        }
    }
}
