using UnityEngine;
using System.Collections.Generic;
using System;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Boss that throws the grades '5' (phase one) and '4' (phase two). A grade sent back by pasting a Velocity on it
    /// hurts the exam, or any enemy it hits, like a thrown object: the faster, the more (see Projectile.ReflectedDamage;
    /// the grades' own Mass and Hardness are set on their prefabs).
    /// </summary>
    public class MathExamMiniBoss : BossBase
    {
        [SerializeField] private Transform firePoint;

        private MathExamData examData;
        private bool isPhaseTwo;
        private float nextPatternTime;
        private int patternIndex;

        private readonly List<Projectile> volley = new List<Projectile>();
        private readonly List<Vector3> volleyDirections = new List<Vector3>(); 

        public bool IsPhaseTwo => isPhaseTwo;
        public int CurrentGrade => isPhaseTwo ? 4 : 5;
        public float SpeedMult => isPhaseTwo ? examData.PhaseTwoSpeedMult : 1f;

        public event System.Action<int> PhaseChanged;

        private float HPPercentage => healthComp.CurrentHP / healthComp.MaxHP;
        private float AttackInterval => examData.AttackInterval / SpeedMult;

        protected override void Awake()
        {
            base.Awake();
            examData = data as MathExamData;
            if(examData == null){
                Debug.LogError($"No MathExamData!");
                enabled = false;
            }
        }

        //private override IEnemyState CreateIdleState() => CreateCombatState();

        protected override void Update()
        {
            base.Update();
            UpdatePhase();
            Follow();
        }

        // The exam shoots from very far, so the combat state never walks: here it keeps coming after a player who
        // moves away. It runs after the state, which has just stopped the body.
        private void Follow()
        {
            if(IsDead || IsFrozen || IsLaunched || target == null) return;
            if(!(stateMachine.Current is CombatState)) return;   // only once the fight has started

            Vector3 away = target.position - transform.position;
            away.y = 0f;
            if(away.magnitude <= examData.FollowDistance) return;

            MoveTowards(target.position, examData.FollowSpeed * SpeedMult);
        }

        private void UpdatePhase()
        {
            if(isPhaseTwo || IsDead) return;
            if(HPPercentage <= examData.PhaseTwoHealthPercentage) EnterPhaseTwo();
        }

        private void EnterPhaseTwo()
        {
            isPhaseTwo = true;
            nextPatternTime = Mathf.Min(nextPatternTime, Time.time + AttackInterval);
            PhaseChanged?.Invoke(2);
        }

        public override void Attack()
        {
            if(IsDead || target == null || firePoint == null) return;
            if(DistanceToTarget() > data.AttackRange) return; 
            if(Time.time<nextPatternTime) return;

            int grade = CurrentGrade;
            switch (NextPattern())
            {
                case BossAttackPattern.Spread: FireSpread(grade, examData.SpreadCount(isPhaseTwo)); break;
                case BossAttackPattern.Radial: FireRadial(grade, examData.RadialCount);break;
                default: FireSingle(grade); break;
            }
            nextPatternTime = Time.time + AttackInterval;
        }

        private BossAttackPattern NextPattern()
        {
            BossAttackPattern[] cycle = examData.PatternCycle;
            if(cycle == null || cycle.Length == 0) return BossAttackPattern.Single;

            BossAttackPattern pattern = cycle[patternIndex % cycle.Length];
            patternIndex = (patternIndex + 1)%cycle.Length;
            return pattern;
        }

        public void FireSingle(int grade)
        {
            Projectile prefab = examData.GradePrefab(grade);
            if(prefab == null){Debug.LogWarning("Failed to load prefab"); return;}

            volley.Clear();
            volleyDirections.Clear();

            Vector3 direction = AimDirection();
            AddToVolley(prefab, firePoint.position, direction);
            LaunchVolley(grade);

        }
        public void FireSpread(int grade, int count)
        {
            Projectile prefab = examData.GradePrefab(grade);
            if(prefab == null){Debug.LogWarning("Failed to load prefab"); return;}

            volley.Clear();
            volleyDirections.Clear();

            Vector3 center = AimDirection();
            for(int i = 0; i<count; i++)
            {
                float angle = (i - (count -1)*0.5f)*examData.SpreadAngle;
                Vector3 direction = Quaternion.AngleAxis(angle,Vector3.up)*center;
                AddToVolley(prefab, firePoint.position, direction);
            }
            LaunchVolley(grade);
        }
        public void FireRadial(int grade, int count)
        {
            Projectile prefab = examData.GradePrefab(grade);
            if(prefab == null){Debug.LogWarning("Failed to load prefab"); return;}

            volley.Clear();
            volleyDirections.Clear();

            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            flatForward = flatForward.sqrMagnitude > 0.0001f ? flatForward.normalized : Vector3.forward;

            Vector3 center = new Vector3(transform.position.x, firePoint.position.y, transform.position.z);
            float step = 360f / count;

            for(int i = 0; i<count; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(i*step,Vector3.up)*flatForward;
                AddToVolley(prefab, center+direction*examData.RadialSpawnRadius, direction);
            }
            LaunchVolley(grade);
        }

        public Vector3 AimDirection()
        {
            Vector3 aimPoint = target.position + Vector3.up*eyeHeight;
            return (aimPoint- firePoint.position).normalized;
        }

        public void AddToVolley(Projectile prefab, Vector3 position, Vector3 direction)
        {
            volley.Add(Instantiate(prefab, position, Quaternion.LookRotation(direction)));
            volleyDirections.Add(direction);
        }

        public void LaunchVolley(int grade)
        {
            IgnoreCollisionsWithinVolley();

            float damage = examData.GradeDamage(grade);
            for(int i = 0; i<volley.Count; i++)
            {
                volley[i].Launch(volleyDirections[i], gameObject, damage);
            }
            volley.Clear();
            volleyDirections.Clear();
        }

        public void IgnoreCollisionsWithinVolley()
        {
            for(int i = 0; i<volley.Count; i++)
            {
                Collider[] a = volley[i].GetComponentsInChildren<Collider>();
                for(int j = 0; j<volley.Count; j++){
                    Collider[] b = volley[j].GetComponentsInChildren<Collider>();
                    foreach (Collider ca in a)
                        foreach(Collider cb in b)  
                            Physics.IgnoreCollision(ca,cb);  
                }
            }
        }
    }
}
