using PhysicsThief.Core;
using PhysicsThief.Properties;
using PhysicsThief.Properties.Reactors;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    /// <summary>Beetle with a spear that patrols the corridors (melee). It rams the player with its horns
    /// (SpearBeetleAnimator): the damage comes when the horns hit, so the player can get away in time.
    /// It starts armored: the armor is torn off by any magnet within reach (or a magnetism pasted on the beetle itself), or
    /// breaks when its health drops below ArmorBreakHealthPercentage (50%). The ScarabeoArmorSwap child shows the armor flying off.</summary>
    public class SpearBeetle : EnemyBase, IMagnetizable
    {
        [Header("Visuals")]
        [Tooltip("Armored / armorless model (child Scarabeo_Boss prefab). Found among the children if left empty.")]
        [SerializeField] private ScarabeoArmorSwap armorSwap;

        [Header("Ram")]
        [Tooltip("When the horns arrive, the player is hit up to this far beyond the attack range.")]
        [SerializeField] private float ramExtraReach = 0.3f;
        [Tooltip("When the horns arrive, the player is hit only inside this angle in front of the beetle (total degrees).")]
        [SerializeField] private float ramAngle = 100f;

        private SpearBeetleAnimator ramAnimator;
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
            ramAnimator = GetComponent<SpearBeetleAnimator>();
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
        public override IEnemyState CreateCombatState() => new SpearBeetleCombatState(ramAnimator);

        public override void TakeDamage(float damage)
        {
            if (IsDead) return;
            float reduction = isArmorShattered ? spearBeetleData.ShatteredDamageReduction : spearBeetleData.ArmorDamageReduction;
            base.TakeDamage(damage * (1f - reduction));   // the armor break is checked in CheckArmorBreakByHealth
        }

        public override void Attack(){
          if(target == null || DistanceToTarget() > data.AttackRange) return;

          if(ramAnimator != null && ramAnimator.IsReady) ramAnimator.Ram(RamHit);
          else DamageTarget();   // no model to animate: hit at once
        }

        // Called by the animation when the horns arrive.
        private void RamHit(){
          if(IsDead || IsFrozen || target == null || DistanceToTarget() > data.AttackRange + ramExtraReach) return;
          Vector3 toTarget = target.position - transform.position;
          toTarget.y = 0f;
          if(Vector3.Angle(transform.forward, toTarget) > ramAngle * 0.5f) return;
          DamageTarget();
        }

        private void DamageTarget(){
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

        /// <summary>A magnet nearby tears the metal armor off and the armor flies to it.</summary>
        public void FeelMagnet(Transform magnet, Vector3 center, bool isPasted)
        {
            if (IsDead || IsEmerging || isArmorShattered) return;
            ShatterArmor("magnet nearby: " + magnet.name, magnet);
        }

        public void ShatterArmor() => ShatterArmor("ShatterArmor called");

        /// <summary>The armor flies to 'pulledBy', or to the player if there is no magnet.</summary>
        private void ShatterArmor(string reason, Transform pulledBy = null)
        {
            if(isArmorShattered) return;
            isArmorShattered = true;
            Debug.Log($"[SpearBeetle] {name} lost its armor ({reason})", this);

            if(armorSwap == null) armorSwap = GetComponentInChildren<ScarabeoArmorSwap>(true);
            if(armorSwap == null) { Debug.LogWarning($"[SpearBeetle] {name} has no ScarabeoArmorSwap model: the armor cannot be shown flying off", this); return; }
            armorSwap.RemoveArmor(pulledBy != null ? pulledBy : target);
        }
    }
}
