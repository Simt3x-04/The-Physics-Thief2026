using PhysicsThief.Core;
using PhysicsThief.Properties;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    /// <summary>Beetle with a spear that patrols the corridors (melee).
    /// It starts armored: the armor breaks only when a magnetism is pasted on it or when its health drops below
    /// ArmorBreakHealthPercentage (50%). The ScarabeoArmorSwap child shows the armor flying off.</summary>
    public class SpearBeetle : EnemyBase
    {
        [Header("Visuals")]
        [Tooltip("Armored / armorless model (child Scarabeo_Boss prefab). Found among the children if left empty.")]
        [SerializeField] private ScarabeoArmorSwap armorSwap;

        private SpearBeetleData spearBeetleData;
        private IDamageable targetDamageable;
        private bool isArmorShattered;
        public bool IsArmorShattered => isArmorShattered;

        protected override void Awake()
        {
            base.Awake();
            spearBeetleData = data as SpearBeetleData;
            if(spearBeetleData == null){
                Debug.LogError($"No spearBeetleData", this);
                enabled = false;
            }
            if(armorSwap == null) armorSwap = GetComponentInChildren<ScarabeoArmorSwap>(true);
        }

        // The health check listens to the HealthComponent, so every kind of damage counts (hits, fire, poison, debug keys),
        // not only the hits that go through TakeDamage below.
        protected override void OnEnable()
        {
            base.OnEnable();
            if (healthComp != null) healthComp.OnHealthChanged += CheckArmorBreakByHealth;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (healthComp != null) healthComp.OnHealthChanged -= CheckArmorBreakByHealth;
        }

        private void CheckArmorBreakByHealth(float current, float max)
        {
            if (IsDead || isArmorShattered || spearBeetleData == null || max <= 0f) return;
            if (current / max < spearBeetleData.ArmorBreakHealthPercentage) ShatterArmor("health below " + spearBeetleData.ArmorBreakHealthPercentage * 100f + "%");
        }

        public override IEnemyState CreateIdleState() => new RoamState();

        public override void TakeDamage(float damage)
        {
            if (IsDead) return;
            float reduction = isArmorShattered ? spearBeetleData.ShatteredDamageReduction : spearBeetleData.ArmorDamageReduction;
            base.TakeDamage(damage * (1f - reduction));   // the armor break is checked in CheckArmorBreakByHealth
        }

        public override void Attack(){
          if(target == null || DistanceToTarget() > data.AttackRange) return;

          if(targetDamageable == null) targetDamageable = target.GetComponentInParent<IDamageable>();
          targetDamageable?.TakeDamage(data.AttackDamage);
        }

        /// <summary>A pasted magnetism pulls the metal armor off.</summary>
        public override void OnPhysicsAltered(AttributeType type, float newValue)
        {
            base.OnPhysicsAltered(type, newValue);
            if (IsDead || !physObj.HasOverride(type)) return;
            if (type == AttributeType.Magnetism && newValue > 0f) ShatterArmor("magnetism pasted");
        }

        public void ShatterArmor() => ShatterArmor("ShatterArmor called");

        private void ShatterArmor(string reason)
        {
            if(isArmorShattered) return;
            isArmorShattered = true;
            Debug.Log($"[SpearBeetle] {name} lost its armor ({reason})", this);

            if(armorSwap == null) armorSwap = GetComponentInChildren<ScarabeoArmorSwap>(true);
            if(armorSwap == null) { Debug.LogWarning($"[SpearBeetle] {name} has no ScarabeoArmorSwap model: the armor cannot be shown flying off", this); return; }
            armorSwap.RemoveArmor(target);   // the armor flies toward the player
        }
    }
}
