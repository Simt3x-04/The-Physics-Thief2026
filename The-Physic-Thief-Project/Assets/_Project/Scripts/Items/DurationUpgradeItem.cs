using System.Globalization;
using UnityEngine;
using PhysicsThief.Player;

namespace PhysicsThief.Items
{
    /// <summary>
    /// "More time" power-up, the GDD's Overclock Module (GDD 3.5): walk into it and every property pasted from now on
    /// stays on the object 'secondsToAdd' seconds longer, from 3 s up to 7 s. Properties already pasted keep their timer.
    /// PlayerScanner reads the new value (BriefcaseModel.PropertyDuration) at every paste.
    /// </summary>
    public class DurationUpgradeItem : BriefcaseUpgradeItem
    {
        [Tooltip("Seconds added to the duration of pasted properties. The duration never goes above 7 s.")]
        [SerializeField, Min(0.1f)] private float secondsToAdd = 1f;

        public float SecondsToAdd => secondsToAdd;

        protected override bool CanUpgrade(BriefcaseModel model)
        {
            return model.PropertyDuration < BriefcaseModel.MaxDuration;
        }

        protected override void Upgrade(BriefcaseModel model)
        {
            model.UpgradeDuration(secondsToAdd);
        }

        protected override string UpgradedMessage(BriefcaseModel model)
        {
            return "Overclock: pasted properties last " + Seconds(model.PropertyDuration) + " s (max "
                   + Seconds(BriefcaseModel.MaxDuration) + " s)";
        }

        protected override string AlreadyMaxedMessage(BriefcaseModel model)
        {
            return "Pasted properties already last the maximum " + Seconds(BriefcaseModel.MaxDuration) + " s";
        }

        private static string Seconds(float value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }
}
