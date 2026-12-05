using UnityEngine;

namespace PhysicsThief.Enemies
{
    public enum BossAttackPattern {Single, Spread, Radial}
    [CreateAssetMenu(menuName = "Physics Thief/MathExamData", fileName = "MathExamData")]
    public class MathExamData:EnemyData{
        [Header("GradesProjectile")]
        [SerializeField] private Projectile gradeFourPrefab;
        [SerializeField] private Projectile gradeThreePrefab;
        [SerializeField] private float gradeThreeDamage = 25f;
        [SerializeField] private float gradeFourDamage = 15f;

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

        [Header("ReflectedProj")]
        [SerializeField] float minReflectedSpeed = 10f;
        [SerializeField] float minReflectedElasticity = 0.5f;
        [SerializeField] float reflectedDamageMultiplier = 1.5f;

       public float GradeFourDamage => gradeFourDamage;
        public float GradeThreeDamage => gradeThreeDamage;
        public float PhaseTwoHealthPercentage => phaseTwoHPPercentage;
        public float PhaseTwoSpeedMult => phaseTwoSpeedMult;
        public float AttackInterval => attackInterval;
        public BossAttackPattern[] PatternCycle => patternCycle;
        public float SpreadAngle => spreadAngle;
        public int RadialCount => radialCount;
        public float FollowDistance => followDistance;
        public float FollowSpeed => followSpeed;
        public float RadialSpawnRadius => radialSpawnRadius;
        public float MinReflectedSpeed => minReflectedSpeed;
        public float MinReflectedElasticity => minReflectedElasticity;
        public float ReflectedDamageMultiplier => reflectedDamageMultiplier;

        public Projectile GradePrefab(int grade) => grade == 3 ? gradeThreePrefab : gradeFourPrefab;
        public float GradeDamage(int grade) => grade == 3 ? gradeThreeDamage : gradeFourDamage;
        public int SpreadCount(bool phaseTwo) => phaseTwo ? spreadCountPhaseTwo : spreadCountPhaseOne;

        protected override void OnValidate()
        {
            base.OnValidate();
            gradeFourDamage = Mathf.Max(0f, gradeFourDamage);
            gradeThreeDamage = Mathf.Max(0f, gradeThreeDamage);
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
            minReflectedSpeed = Mathf.Max(0f, minReflectedSpeed);
            minReflectedElasticity = Mathf.Max(0f, minReflectedElasticity);
            reflectedDamageMultiplier = Mathf.Max(0f, reflectedDamageMultiplier);
        }
    }
}
