using UnityEngine;
using System.Collections.Generic;
using System.Collections;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Boss that throws the grades '5' (phase one) and '4' (phase two) with its hands
    /// (MathExamThrowAnimator). A grade sent back by pasting a Velocity on it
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
        private MathExamThrowAnimator thrower;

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
            thrower = GetComponent<MathExamThrowAnimator>();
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
            bool byHand = thrower != null && thrower.IsRigged;
            if(byHand && thrower.IsBusy) return;

            int grade = CurrentGrade;
            BossAttackPattern pattern = NextPattern();
            if(byHand)
            {
                AttackByHand(pattern, grade);
                nextPatternTime = Time.time + AttackInterval;
                return;
            }

            switch (pattern)
            {
                case BossAttackPattern.Spread: FireSpread(grade, examData.SpreadCount(isPhaseTwo)); break;
                case BossAttackPattern.Radial: FireRadial(grade, examData.RadialCount);break;
                default: FireSingle(grade); break;
            }
            nextPatternTime = Time.time + AttackInterval;
        }

        /// <summary>The model of the number the hands hold.</summary>
        public Projectile NumberPrefab(int grade) => examData != null ? examData.GradePrefab(grade) : null;

        // Same patterns, but every number leaves from the hand at the moment the arm lets it go.
        private void AttackByHand(BossAttackPattern pattern, int grade)
        {
            var thrown = new List<Projectile>();
            switch (pattern)
            {
                case BossAttackPattern.Spread:
                    thrower.ThrowNumbers(SpreadAngles(examData.SpreadCount(isPhaseTwo)), SpeedMult,
                        (position, rotation, angle) => ThrowFromHand(grade, position, rotation,
                            Quaternion.AngleAxis(angle, Vector3.up) * AimDirectionFrom(position), thrown));
                    break;
                case BossAttackPattern.Radial:
                    thrower.Whirl(examData.RadialCount, SpeedMult,
                        (position, rotation, angle) => ThrowFromHand(grade, position, rotation,
                            Quaternion.AngleAxis(angle, Vector3.up) * FlatForward(), thrown));
                    break;
                default:
                    thrower.ThrowNumbers(new[] { 0f }, SpeedMult,
                        (position, rotation, angle) => ThrowFromHand(grade, position, rotation, AimDirectionFrom(position), thrown));
                    break;
            }
        }

        // From the outside to the center, left and right in turn
        private float[] SpreadAngles(int count)
        {
            var angles = new float[count];
            for(int i = 0; i<count; i++)
            {
                int slot = i % 2 == 0 ? count - 1 - i/2 : i/2;
                angles[i] = (slot - (count -1)*0.5f)*examData.SpreadAngle;
            }
            return angles;
        }

        private void ThrowFromHand(int grade, Vector3 position, Quaternion heldRotation, Vector3 direction, List<Projectile> thrown)
        {
            Projectile prefab = examData.GradePrefab(grade);
            if(prefab == null){Debug.LogWarning("Failed to load prefab"); return;}

            Projectile number = Instantiate(prefab, position, Quaternion.LookRotation(direction));
            // The hand is next to the body: for a moment the number must not bump into its own thrower
            StartCoroutine(IgnoreBodyFor(number, 0.3f));
            foreach(Projectile other in thrown)
                if(other != null) SetCollisions(number.gameObject, other.gameObject, true);
            thrown.Add(number);

            number.Launch(direction, gameObject, examData.GradeDamage(grade));
            thrower.SmoothFlight(number, heldRotation);
        }

        private IEnumerator IgnoreBodyFor(Projectile number, float seconds)
        {
            SetCollisions(number.gameObject, gameObject, true);
            yield return new WaitForSeconds(seconds);
            if(number != null) SetCollisions(number.gameObject, gameObject, false);   // a reflected number can hit it again
        }

        private static void SetCollisions(GameObject a, GameObject b, bool ignore)
        {
            foreach (Collider ca in a.GetComponentsInChildren<Collider>())
                foreach (Collider cb in b.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(ca, cb, ignore);
        }

        private Vector3 FlatForward()
        {
            Vector3 flatForward = transform.forward;
            flatForward.y = 0f;
            return flatForward.sqrMagnitude > 0.0001f ? flatForward.normalized : Vector3.forward;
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

            Vector3 flatForward = FlatForward();
            Vector3 center = new Vector3(transform.position.x, firePoint.position.y, transform.position.z);
            float step = 360f / count;

            for(int i = 0; i<count; i++)
            {
                Vector3 direction = Quaternion.AngleAxis(i*step,Vector3.up)*flatForward;
                AddToVolley(prefab, center+direction*examData.RadialSpawnRadius, direction);
            }
            LaunchVolley(grade);
        }

        public Vector3 AimDirection() => AimDirectionFrom(firePoint.position);

        private Vector3 AimDirectionFrom(Vector3 from)
        {
            if(target == null) return FlatForward();
            Vector3 aimPoint = target.position + Vector3.up*eyeHeight;
            return (aimPoint- from).normalized;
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
