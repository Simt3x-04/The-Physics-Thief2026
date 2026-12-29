using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Player;

namespace PhysicsThief.Items
{
    /// <summary>
    /// A power-up that upgrades the briefcase (GDD 3.5): walk into it to take it.
    /// - It upgrades the player's BriefcaseInventory and then disappears for good.
    /// - If the upgrade is already at its maximum, the item stays where it is and a message says why.
    /// - Upgrades are kept after death and Retry (GDD 2.2): the BriefcaseModel is never reset, and a taken item never comes back.
    /// Setup: put it on any object with a collider; the collider is made a trigger and a kinematic Rigidbody is added,
    /// so the player's CharacterController always gets the trigger event.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class BriefcaseUpgradeItem : PowerUpItem
    {
        [Header("Idle animation")]
        [Tooltip("Degrees per second around the vertical axis, so the item reads as a pickup. 0 = still.")]
        [SerializeField] private float spinSpeed = 90f;

        protected virtual void Reset()
        {
            ConfigurePhysics();
        }

        protected virtual void Awake()
        {
            ConfigurePhysics();
        }

        private void ConfigurePhysics()
        {
            foreach (Collider c in GetComponents<Collider>()) c.isTrigger = true;

            Rigidbody body = GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
        }

        private void Update()
        {
            if (spinSpeed != 0f) transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        public override void OnCollect(PlayerController player)
        {
            if (IsCollected || player == null) return;

            HealthComponent health = player.GetComponent<HealthComponent>();
            if (health != null && health.IsDead) return;

            BriefcaseInventory inventory = player.GetComponent<BriefcaseInventory>();
            if (inventory == null)
            {
                Debug.LogWarning($"[{GetType().Name}] '{player.name}' has no BriefcaseInventory: nothing to upgrade.", this);
                return;
            }

            BriefcaseModel model = inventory.Model;
            if (!CanUpgrade(model))
            {
                Notify(AlreadyMaxedMessage(model));   // keep the item: it may matter later, and the player sees why
                return;
            }

            Upgrade(model);
            Notify(UpgradedMessage(model));
            AudioManager.Play(SfxKeys.PowerUp);
            MarkCollected();
        }

        /// <summary>False when the upgrade is already at its maximum.</summary>
        protected abstract bool CanUpgrade(BriefcaseModel model);

        protected abstract void Upgrade(BriefcaseModel model);

        protected abstract string UpgradedMessage(BriefcaseModel model);

        protected abstract string AlreadyMaxedMessage(BriefcaseModel model);
    }
}
