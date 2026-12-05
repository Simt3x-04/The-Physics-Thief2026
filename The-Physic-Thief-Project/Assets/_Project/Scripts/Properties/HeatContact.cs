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

        private readonly Collider[] nearby = new Collider[128];
        private readonly Collider[] aroundBody = new Collider[64];
        private readonly HashSet<Component> victims = new HashSet<Component>();

        /// <summary>
        /// Deals 'damage' once to everything with health within 'reach' meters of the solid colliders in 'own'.
        /// </summary>
        public void Burn(Transform owner, Collider[] own, float reach, float damage)
        {
            if (damage <= 0f) return;

            victims.Clear();
            // One search around each collider: a single box around a big object (the train) would take in half the
            // scenery, fill the buffer and miss whoever is leaning on it.
            foreach (Collider part in own)
            {
                if (part == null || !part.enabled || part.isTrigger) continue;

                Bounds area = part.bounds;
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
                        : Touches(other, owner, reach);
                    if (!touching) continue;

                    victims.Add(victim);
                    if (victim is IDamageable body) body.TakeDamage(damage);
                    else ((HealthComponent)victim).TakeDamage(damage);
                }
            }
        }

        /// <summary>True if the box around the other body, widened by 'reach', meets one of the owner's colliders.</summary>
        private bool Touches(Collider other, Transform owner, float reach)
        {
            Bounds box = other.bounds;
            int count = Physics.OverlapBoxNonAlloc(box.center, box.extents + Vector3.one * reach, aroundBody,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            return AnyOf(count, owner);
        }

        private bool AnyOf(int count, Transform owner)
        {
            for (int i = 0; i < count; i++)
            {
                if (aroundBody[i].transform.IsChildOf(owner)) return true;
            }
            return false;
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
            return AnyOf(count, owner);
        }

        /// <summary>Prefers the real damage rules (player controller, enemies); falls back to a bare HealthComponent.</summary>
        private static Component FindVictim(Collider other)
        {
            if (other.GetComponentInParent<IDamageable>() is Component component) return component;
            return other.GetComponentInParent<HealthComponent>();
        }
    }
}
