using UnityEngine;
using TMPro;

namespace PhysicsThief.UI
{
    /// <summary>
    /// Visual-only: hides the slot number while the slot is locked (its LockedOverlay is showing).
    /// Reads the overlay state only; BriefcaseSlotView keeps setting the text as before.
    /// Remove this component to show the numbers on locked slots again.
    /// </summary>
    public class SlotNumberLockVisibility : MonoBehaviour
    {
        [SerializeField] private TMP_Text keyLabel;
        [SerializeField] private GameObject lockedOverlay;

        private void LateUpdate()
        {
            if (keyLabel == null || lockedOverlay == null) return;
            bool show = !lockedOverlay.activeSelf;
            if (keyLabel.enabled != show) keyLabel.enabled = show;
        }
    }
}
