using UnityEngine;
using PhysicsThief.Core;

namespace PhysicsThief.Enemies
{

    public interface Ipoisonable
    {
        void ApplyPoison(float dps, float duration);
    }

    /// <summary>Poison projectile fired by the hornet.</summary>
    public class PoisonDart : Projectile
    {
        private float poisonDps;
        private float poisonDuration;

        public void Launch(Vector3 direction, float damage, float poisonDps, float poisonDuration, GameObject owner)
        {
            this.poisonDps = poisonDps;
            this.poisonDuration = poisonDuration;
            base.Launch(direction, owner, damage);
        }

        protected override void OnHitTarget(IDamageable target, float amount)
        {
            HealthComponent hc = target is Component c ? c.GetComponentInParent<HealthComponent>() : null;
            if (hc != null) hc.MarkNextDamageAsPoison();
            base.OnHitTarget(target, amount);
            if (hc != null) hc.PoisonDamage(poisonDps, poisonDuration);
        }
    }
}
