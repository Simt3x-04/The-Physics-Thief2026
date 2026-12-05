using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Core;

namespace PhysicsThief.UI
{
    /// <summary>
    /// TEMPORARY: health testing, independent of the rest of the game. REMOVE once integrated into the game.
    /// H = -10 HP | J = +25 HP
    /// (Briefcase slots are unlocked only by the power-ups; slot copying, usage and discarding belong to the PlayerScanner.)
    /// </summary>
    public class HudDebugInput : MonoBehaviour
    {
        [SerializeField] private HealthComponent health;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb[Key.H].wasPressedThisFrame) health.TakeDamage(10f);
            if (kb[Key.J].wasPressedThisFrame) health.Heal(25f);
        }
    }
}
