using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;

namespace PhysicsThief.Properties
{
    /// <summary>
    /// Finds who is touching a hot object and burns them: beside it, on top of it or below it.
    /// Gino's CharacterController is measured with its real size. Physics queries see it through a smaller proxy shape,
    /// so a plain overlap around the object misses someone who stands on it.
    /// </summary>
    internal sealed class HeatContact
    {
        // How far beyond 'reach' a body is still looked at before the precise check.
        private const float SearchMargin = 0.5f;

        private readonly Collider[] nearby = new Collider[64];
        private readonly Collider[] aroundBody = new Collider[64];
        private readonly HashSet<Component> victims = new HashSet<Component>();

        /// <summary>
        /// Deals 'damage' once to everything with health within 'reach' meters of the solid colliders in 'own'.
        /// </summary>
        public void Burn(Transform owner, Collider[] own, float reach, float damage)
        {
            if (damage <= 0f || !TryGetArea(own, out Bounds area)) return;

            Bounds touchArea = area;
            touchArea.Expand(reach * 2f);

            victims.Clear();
            int count = Physics.OverlapBoxNonAlloc(area.center, area.extents + Vector3.one * (reach + SearchMargin), nearby,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider other = nearby[i];
                if (other.transform.IsChildOf(owner)) continue;   // our own colliders

                Component victim = FindVictim(other);
                if (victim == null || victims.Contains(victim)) continue;   // a body with several colliders burns once

                bool touching = other is CharacterController character
                    ? Touches(character, owner, reach)
                    : touchArea.Intersects(other.bounds);
                if (!touching) continue;

                victims.Add(victim);
                if (victim is IDamageable body) body.TakeDamage(damage);
                else ((HealthComponent)victim).TakeDamage(damage);
            }
        }

        /// <summary>True if the character's capsule, as big as it really is, comes within 'reach' of the owner.</summary>
        private bool Touches(CharacterController character, Transform owner, float reach)
        {
            Transform t = character.transform;
            Vector3 scale = t.lossyScale;
            float radius = character.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float half = Mathf.Max(0f, character.height * Mathf.Abs(scale.y) * 0.5f - radius);
            Vector3 center = t.TransformPoint(character.center);

            int count = Physics.OverlapCapsuleNonAlloc(center + Vector3.up * half, center - Vector3.up * half,
                radius + character.skinWidth + reach, aroundBody, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (aroundBody[i].transform.IsChildOf(owner)) return true;
            }
            return false;
        }

        /// <summary>Prefers the real damage rules (player controller, enemies); falls back to a bare HealthComponent.</summary>
        private static Component FindVictim(Collider other)
        {
            if (other.GetComponentInParent<IDamageable>() is Component component) return component;
            return other.GetComponentInParent<HealthComponent>();
        }

        private static bool TryGetArea(Collider[] own, out Bounds area)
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
