using UnityEngine;

namespace PhysicsThief.Properties
{
    /// <summary>
    /// A fire burns whoever touches it (the campfire, the lava bucket): Gino and the enemies. The harm follows the CURRENT
    /// temperature of its PhysicalObject, with the same curve as a pasted heat (DamageRules): pasting cold on it makes it
    /// harmless for as long as the paste lasts.
    /// </summary>
    [RequireComponent(typeof(PhysicalObject))]
    public class ContactBurn : MonoBehaviour
    {
        [Tooltip("Damage per second = DamageRules.HeatDamagePerPaste(temperature) times this. At 450 C and 0.65: about 10 per second.")]
        [SerializeField, Min(0f)] private float damageFactor = 0.65f;
        [Tooltip("How close (meters) counts as touching: a body cannot enter the solid collider of the fire.")]
        [SerializeField, Min(0f)] private float reach = 0.25f;
        [Tooltip("Seconds between two burns.")]
        [SerializeField, Min(0.05f)] private float interval = 0.5f;

        private readonly HeatContact contact = new HeatContact();
        private PhysicalObject physObj;
        private Collider[] own;
        private float timer;

        private void Awake()
        {
            physObj = GetComponent<PhysicalObject>();
            own = GetComponentsInChildren<Collider>();
        }

        private void FixedUpdate()
        {
            timer += Time.fixedDeltaTime;
            if (timer < interval) return;
            timer = 0f;

            float damage = DamageRules.HeatDamagePerPaste(physObj.GetValue(AttributeType.Temperature)) * damageFactor * interval;
            contact.Burn(transform, own, reach, damage);
        }
    }
}
