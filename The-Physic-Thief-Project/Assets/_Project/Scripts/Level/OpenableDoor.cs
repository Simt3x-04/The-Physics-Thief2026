using UnityEngine;
using PhysicsThief.Player;

namespace PhysicsThief.Level
{
    /// <summary>
    /// A closed door the player opens with E, like picking an apple (GDD 3.7). It only gives the order: the Gate on the
    /// same object turns the door. Once open it stays open and shows no prompt any more; restarting the level closes it.
    /// Setup: on the door, next to a Gate ('Open Offset' at zero, an 'Open Rotation') and a solid collider for the crosshair.
    /// </summary>
    [RequireComponent(typeof(Gate))]
    [DisallowMultipleComponent]
    public class OpenableDoor : MonoBehaviour, IInteractable
    {
        [Tooltip("Text under the crosshair while the door is closed.")]
        [SerializeField] private string prompt = "E — Open door";

        private Gate gate;

        private void Awake()
        {
            gate = GetComponent<Gate>();
        }

        public bool CanInteract(PlayerController player)
        {
            return !gate.IsOpen;
        }

        public string GetPrompt(PlayerController player)
        {
            return prompt;
        }

        public string Interact(PlayerController player)
        {
            gate.Open();
            return null;   // the door swinging open is feedback enough
        }
    }
}
