using UnityEngine;
using System.Collections.Generic;
using System;
using UnityEditor.Build;
using NUnit.Framework;

namespace PhysicsThief.Enemies
{
    /// <summary>Mini-boss che lancia voti '4' e '5'. I proiettili riflessi con alta velocita'/elasticita' lo danneggiano.</summary>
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
        public int CurrentGrade => isPhaseTwo ? 3:4;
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

        public void FireSingle(int grade){}
        public void FireSpread(int grade, int count){}
        public void FireRadial(int grade, int count){}
    }
}
