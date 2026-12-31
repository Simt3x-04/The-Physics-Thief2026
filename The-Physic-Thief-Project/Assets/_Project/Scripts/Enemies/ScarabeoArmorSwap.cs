using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Scarabeo boss: swaps the armored model for the armorless one when the armor is pulled away.
    /// Call RemoveArmor(pullTarget) from gameplay (e.g. when the player absorbs the armor):
    /// the armored model is sucked toward pullTarget while shrinking, then the armorless model stays.
    /// </summary>
    public class ScarabeoArmorSwap : MonoBehaviour
    {
        [Header("Models (children of this object)")]
        [SerializeField] private GameObject armoredModel;
        [SerializeField] private GameObject armorlessModel;

        [Header("Pull-away effect")]
        [Tooltip("Seconds the armor takes to fly to the pull target.")]
        [SerializeField] private float pullDuration = 0.6f;
        [Tooltip("A target farther away takes longer, so that the armor is seen flying: average speed in m/s.")]
        [SerializeField] private float pullSpeed = 14f;
        [Tooltip("Used when RemoveArmor() is called without a target: the armor flies up this far.")]
        [SerializeField] private float defaultPullHeight = 3f;
        [Tooltip("Small bounce of the body when it loses the armor.")]
        [SerializeField] private float bodyPop = 0.15f;

        [Header("Events")]
        public UnityEvent onArmorLost;

        public bool HasArmor { get; private set; } = true;
        public bool IsPulling { get; private set; }

        private GameObject flyingShell;     // no longer a child of the beetle while it flies

        private void Awake()
        {
            SetArmored(true);
        }

        // The beetle has died and is gone before its armor arrived.
        private void OnDestroy()
        {
            if (flyingShell != null) Destroy(flyingShell);
        }

        /// <summary>Removes the armor, flying it up and away.</summary>
        public void RemoveArmor() => RemoveArmor(null);

        /// <summary>Removes the armor, flying it toward pullTarget (e.g. the player's hands).</summary>
        public void RemoveArmor(Transform pullTarget)
        {
            if (!HasArmor || IsPulling) return;
            if (armoredModel == null || armorlessModel == null)
            {
                Debug.LogWarning($"[ScarabeoArmorSwap] {name}: armored or armorless model not assigned", this);
                return;
            }
            if (!isActiveAndEnabled)
            {
                SetArmored(false);   // no coroutine possible: swap at once
                onArmorLost?.Invoke();
                return;
            }
            StartCoroutine(PullArmor(pullTarget));
        }

        /// <summary>Puts the armor back instantly (e.g. on checkpoint reset).</summary>
        public void RestoreArmor()
        {
            StopAllCoroutines();
            IsPulling = false;
            SetArmored(true);
        }

        private void SetArmored(bool armored)
        {
            HasArmor = armored;
            if (armoredModel != null) armoredModel.SetActive(armored);
            if (armorlessModel != null) armorlessModel.SetActive(!armored);
        }

        private IEnumerator PullArmor(Transform pullTarget)
        {
            IsPulling = true;
            HasArmor = false;

            Transform shell = armoredModel.transform;
            Transform parent = shell.parent;
            Vector3 localPos = shell.localPosition;
            Quaternion localRot = shell.localRotation;
            Vector3 localScale = shell.localScale;

            armorlessModel.SetActive(true);
            shell.SetParent(null, true);
            flyingShell = shell.gameObject;
            Collider pullBody = pullTarget != null ? pullTarget.GetComponentInChildren<Collider>() : null;
            Vector3 startPos = shell.position;
            Vector3 startScale = shell.localScale;
            Vector3 fallbackEnd = startPos + Vector3.up * defaultPullHeight;
            Vector3 bodyScale = armorlessModel.transform.localScale;

            Vector3 end = fallbackEnd;
            if (pullTarget != null) end = pullBody != null ? pullBody.bounds.center : pullTarget.position;
            float duration = Mathf.Max(0.01f, pullDuration, Vector3.Distance(startPos, end) / Mathf.Max(0.1f, pullSpeed));

            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / duration;
                float e = t * t; // ease-in: slow start, then sucked away fast
                if (pullTarget != null) end = pullBody != null ? pullBody.bounds.center : pullTarget.position;   // gone meanwhile: where it was
                shell.position = Vector3.Lerp(startPos, end, e);
                shell.localScale = Vector3.Lerp(startScale, startScale * 0.05f, e);
                shell.Rotate(Vector3.up, 540f * Time.deltaTime, Space.World);

                // body bounce
                float pop = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * bodyPop;
                armorlessModel.transform.localScale = bodyScale * (1f + pop);
                yield return null;
            }

            armoredModel.SetActive(false);
            flyingShell = null;
            shell.SetParent(parent, false);
            shell.localPosition = localPos;
            shell.localRotation = localRot;
            shell.localScale = localScale;
            armorlessModel.transform.localScale = bodyScale;

            IsPulling = false;
            onArmorLost?.Invoke();
        }

        [ContextMenu("Test: Remove Armor")]
        private void TestRemoveArmor() => RemoveArmor();

        [ContextMenu("Test: Restore Armor")]
        private void TestRestoreArmor() => RestoreArmor();
    }
}
