using UnityEngine;
using PhysicsThief.Player;

namespace PhysicsThief.Items
{
    /// <summary>
    /// "More slots" power-up (GDD 3.5: the briefcase grows from 2 to 5 slots). Walk into it: the briefcase gets
    /// 'slotsToAdd' more slots, up to 5. The HUD shows the new slot at once (BriefcaseModel.Changed).
    /// </summary>
    public class SlotUpgradeItem : BriefcaseUpgradeItem
    {
        [Tooltip("Slots added by this item. The briefcase never goes above 5.")]
        [SerializeField, Min(1)] private int slotsToAdd = 1;

        public int SlotsToAdd => slotsToAdd;

        protected override bool CanUpgrade(BriefcaseModel model)
        {
            return model.UnlockedSlots < BriefcaseModel.MaxSlotCount;
        }

        protected override void Upgrade(BriefcaseModel model)
        {
            model.UnlockSlots(model.UnlockedSlots + slotsToAdd);
        }

        protected override string UpgradedMessage(BriefcaseModel model)
        {
            return "Briefcase slot unlocked: " + model.UnlockedSlots + "/" + BriefcaseModel.MaxSlotCount + " slots";
        }

        protected override string AlreadyMaxedMessage(BriefcaseModel model)
        {
            return "All " + BriefcaseModel.MaxSlotCount + " briefcase slots are already unlocked";
        }
    }
}
