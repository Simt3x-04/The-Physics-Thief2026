using System.Collections.Generic;
using UnityEngine;

namespace PhysicsThief.Enemies
{
    public enum BossAttackPattern {Single, Spread, Radial, Charge}
    [CreateAssetMenu(menuName = "Physics Thief/MathExamData", fileName = "MathExamData")]
    public class MathExamData:EnemyData{
        [Header("GradesProjectile")]
        [SerializeField] private Projectile gradeFivePrefab;
        [SerializeField] private Projectile gradeFourPrefab;
        [SerializeField] private float gradeFourDamage = 25f;
        [SerializeField] private float gradeFiveDamage = 15f;

        [Header("Phases")]
        [Range(0.0f, 1.0f)][SerializeField] private float phaseTwoHPPercentage = 0.5f;
        [SerializeField] private float phaseTwoSpeedMult = 1.5f;

        [Header ("Attack Rhythm")]
        [SerializeField] private float attackInterval = 2.5f;
        [SerializeField] private BossAttackPattern[] patternCycle =
        {
            BossAttackPattern.Single,
            BossAttackPattern.Single,
            BossAttackPattern.Spread,
            BossAttackPattern.Single,
            BossAttackPattern.Single,
            BossAttackPattern.Radial
        };

        [Header("Spread Attack")]
        [SerializeField] private int spreadCountPhaseOne = 3;
        [SerializeField] private int spreadCountPhaseTwo = 5;
        [Range(0f, 90f)] [SerializeField] private float spreadAngle = 15f;

        [Header("Radial Attack")] 
        [SerializeField] private int radialCount = 12;
        [SerializeField] private float radialSpawnRadius = 1f;

        [Header("Following")]
        [Tooltip("During the fight the exam walks after the player when farther than this (meters).")]
        [SerializeField] private float followDistance = 14f;
        [Tooltip("Speed (m/s) while following. Gino walks at 7: he can still get away.")]
        [SerializeField] private float followSpeed = 2.5f;
        [Tooltip("Speed (m/s) at which it circles around the player once it is near enough. 0 = it stands still.")]
        [SerializeField] private float strafeSpeed;

        [Header("Aim")]
        [Tooltip("How much it aims ahead of a player who is running: 0 = where he is, 1 = exactly where he will be.")]
        [Range(0f, 1f)] [SerializeField] private float leadPhaseOne;
        [Range(0f, 1f)] [SerializeField] private float leadPhaseTwo;

        [Header("Charge Attack")]
        [SerializeField] private float chargeDamage = 20f;
        [SerializeField] private float chargeSpeed = 15f;
        [Tooltip("Seconds it leans back before the charge: the time to get out of the way.")]
        [SerializeField] private float chargeWindup = 0.75f;
        [Tooltip("Longest charge, in seconds. It goes straight and stops against the obstacles.")]
        [SerializeField] private float chargeTime = 0.9f;
        [SerializeField] private float chargeKnockback = 11f;

        [Header("Phase two: help")]
        [Tooltip("These come out of the ground around it at the beginning of phase two, and vanish when it dies.")]
        [SerializeField] private Helpers[] helpers = new Helpers[0];

        [System.Serializable]
        public struct Helpers
        {
            public EnemyBase prefab;
            [Min(0)] public int count;
        }

        // Grades sent back by the player hurt like thrown objects (Projectile.ReflectedDamage): their Mass and Hardness
        // are on the PhysicalObject of the grade prefabs, not here.

       public float GradeFiveDamage => gradeFiveDamage;
        public float GradeFourDamage => gradeFourDamage;
        public float PhaseTwoHealthPercentage => phaseTwoHPPercentage;
        public float PhaseTwoSpeedMult => phaseTwoSpeedMult;
        public float AttackInterval => attackInterval;
        public BossAttackPattern[] PatternCycle => patternCycle;
        public float SpreadAngle => spreadAngle;
        public int RadialCount => radialCount;
        public float FollowDistance => followDistance;
        public float FollowSpeed => followSpeed;
        public float RadialSpawnRadius => radialSpawnRadius;
        public float StrafeSpeed => strafeSpeed;
        public float Lead(bool phaseTwo) => phaseTwo ? leadPhaseTwo : leadPhaseOne;
        public float ChargeDamage => chargeDamage;
        public float ChargeSpeed => chargeSpeed;
        public float ChargeWindup => chargeWindup;
        public float ChargeTime => chargeTime;
        public float ChargeKnockback => chargeKnockback;

        /// <summary>One entry for each enemy to call, the different kinds in turn.</summary>
        public List<EnemyBase> HelperPrefabs()
        {
            var all = new List<EnemyBase>();
            bool added = true;
            for (int round = 0; added; round++)
            {
                added = false;
                foreach (Helpers kind in helpers)
                {
                    if (kind.prefab == null || round >= kind.count) continue;
                    all.Add(kind.prefab);
                    added = true;
                }
            }
            return all;
        }

        public Projectile GradePrefab(int grade) => grade == 4 ? gradeFourPrefab : gradeFivePrefab;
        public float GradeDamage(int grade) => grade == 4 ? gradeFourDamage : gradeFiveDamage;
        public int SpreadCount(bool phaseTwo) => phaseTwo ? spreadCountPhaseTwo : spreadCountPhaseOne;

        protected override void OnValidate()
        {
            base.OnValidate();
            gradeFiveDamage = Mathf.Max(0f, gradeFiveDamage);
            gradeFourDamage = Mathf.Max(0f, gradeFourDamage);
            phaseTwoHPPercentage = Mathf.Clamp01(phaseTwoHPPercentage);
            phaseTwoSpeedMult = Mathf.Max(1f, phaseTwoSpeedMult);
            attackInterval = Mathf.Max(0.1f, attackInterval);
            spreadCountPhaseOne = Mathf.Max(1, spreadCountPhaseOne);
            spreadCountPhaseTwo = Mathf.Max(1, spreadCountPhaseTwo);
            spreadAngle = Mathf.Clamp(spreadAngle, 0f, 90f);
            radialCount = Mathf.Max(1, radialCount);
            followDistance = Mathf.Max(0f, followDistance);
            followSpeed = Mathf.Max(0f, followSpeed);
            radialSpawnRadius = Mathf.Max(0f, radialSpawnRadius);
            strafeSpeed = Mathf.Max(0f, strafeSpeed);
            chargeDamage = Mathf.Max(0f, chargeDamage);
            chargeSpeed = Mathf.Max(0f, chargeSpeed);
            chargeWindup = Mathf.Max(0f, chargeWindup);
            chargeTime = Mathf.Max(0f, chargeTime);
            chargeKnockback = Mathf.Max(0f, chargeKnockback);
        }
    }
}
