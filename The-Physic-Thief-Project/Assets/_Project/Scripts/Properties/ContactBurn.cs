using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;

namespace PhysicsThief.Properties
{
    /// <summary>
    /// A fire burns whoever touches it (the campfire): Gino and the enemies. The harm follows the CURRENT temperature of
    /// its PhysicalObject, with the same curve as a pasted heat (DamageRules): pasting cold on it makes it harmless for
    /// as long as the paste lasts.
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

        private readonly Collider[] touching = new Collider[32];
        private readonly HashSet<Component> victims = new HashSet<Component>();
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
            if (damage <= 0f || !TryGetArea(out Bounds area)) return;

            victims.Clear();
            int count = Physics.OverlapBoxNonAlloc(area.center, area.extents + Vector3.one * reach, touching, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (touching[i].transform.IsChildOf(transform)) continue;
                IDamageable damageable = touching[i].GetComponentInParent<IDamageable>();
                Component victim = damageable as Component;
                if (victim == null) victim = touching[i].GetComponentInParent<HealthComponent>();
                if (victim == null || !victims.Add(victim)) continue;   // a body with several colliders burns once

                if (victim is IDamageable body) body.TakeDamage(damage);
                else ((HealthComponent)victim).TakeDamage(damage);
            }
        }

        private bool TryGetArea(out Bounds area)
        {
            area = default;
            bool any = false;
            foreach (Collider c in own)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                if (!any) area = c.bounds;
                else area.Encapsulate(c.bounds);
                any = true;
            }
            return any;
        }
    }
}
