using System;
using UnityEngine;
using PhysicsThief.Player;

namespace PhysicsThief.Items
{
    /// <summary>
    /// A foundation of collectibles that boost the player.
    /// By default the player picks it up by walking into it: the item needs a trigger collider, and when the player
    /// enters it OnCollect is called. A subclass that is picked up another way (apples, with E) overrides OnTriggerEnter.
    /// Feedback for the HUD goes through the static PickupMessage event (nobody calls the HUD directly).
    /// </summary>
    public abstract class PowerUpItem : MonoBehaviour
    {
        [SerializeField] protected string itemName;

        public string ItemName => itemName;

        /// <summary>True once the item has been taken: it never gives its bonus twice.</summary>
        public bool IsCollected { get; private set; }

        /// <summary>Short text for the HUD ("Briefcase slot unlocked: 3/5 slots"). HUDManager listens to it.</summary>
        public static event Action<string> PickupMessage;

        /// <summary>
        /// Walk-in pickup: only the player's own body (the CharacterController on the Player root) counts, so one step
        /// in gives one pickup even if the player has more colliders. Props, enemies and projectiles are ignored.
        /// </summary>
        protected virtual void OnTriggerEnter(Collider other)
        {
            if (IsCollected) return;

            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player != null && other.gameObject == player.gameObject) OnCollect(player);
        }

        public abstract void OnCollect(PlayerController player);

        /// <summary>Marks the item as taken and hides it for good (not destroyed, so references stay valid).</summary>
        protected void MarkCollected()
        {
            IsCollected = true;
            gameObject.SetActive(false);
        }

        protected static void Notify(string message)
        {
            if (!string.IsNullOrEmpty(message)) PickupMessage?.Invoke(message);
        }
    }
}
