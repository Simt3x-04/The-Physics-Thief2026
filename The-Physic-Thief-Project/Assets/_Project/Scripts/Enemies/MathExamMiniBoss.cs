using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Player;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// It never leaves the player alone: it runs after him, circles around him, aims where he is going and charges at him.
    /// At half health phase two starts: faster, stronger, and three carrots and three hornets come out of the ground to help it.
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

        private const float ProjectileSpeed = 12f;      // of the grades, to aim ahead
        private const float ChargeNearest = 3f;         // closer or farther than this it throws instead of charging
        private const float ChargeFarthest = 15f;
        private const float ChargeReach = 1.6f;
        private const float ChargeRest = 0.45f;

        // The charge: negative = not charging, then seconds since it started leaning back
        private float chargeClock = -1f;
        private Vector3 chargeDirection;
        private bool chargeHit;
        private float restUntil;

        private float circling = 1f;                    // around the player: 1 or -1
        private float nextTurn;
        private Vector3 lastTargetPosition;
        private Vector3 targetVelocity;                 // smoothed

        /// <summary>True from the moment it leans back until it stops.</summary>
        public bool IsCharging => chargeClock >= 0f;
        /// <summary>For the animation: 0-1 while it leans back, then 0. </summary>
        public float ChargeWindup01 => IsCharging && chargeClock < examData.ChargeWindup ? chargeClock / examData.ChargeWindup : 0f;
        public bool IsRushing => IsCharging && chargeClock >= examData.ChargeWindup;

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
            TrackTarget();
            base.Update();
            UpdatePhase();
            if(IsCharging) UpdateCharge();
            else Follow();
        }

        // The exam shoots from very far, so the combat state never walks: here it keeps coming after a player who
        // moves away or hides, and circles around him when it is near. It runs after the state, which has just stopped the body.
        private void Follow()
        {
            if(IsDead || IsFrozen || IsLaunched || target == null) return;
            if(!(stateMachine.Current is CombatState)) return;   // only once the fight has started

            if(Time.time < restUntil) return;

            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if(distance > examData.FollowDistance || !HasFreeWay())
            {
                ChaseTarget(examData.FollowSpeed * SpeedMult, false);
                return;
            }
            if(examData.StrafeSpeed <= 0f || distance < 0.1f) return;

            // Around him, changing side now and then or when something is in the way; too near, it opens the circle a little
            Vector3 inward = toTarget / distance;
            Vector3 side = Vector3.Cross(Vector3.up, inward) * circling;
            EnemyPathfinder paths = EnemyPathfinder.Current;
            bool blocked = paths != null && paths.IsReady && !paths.IsLineFree(transform.position, transform.position + side * 1.6f);
            if(blocked || IsDetouring || Time.time >= nextTurn)
            {
                if(Time.time >= nextTurn || blocked) circling = -circling;
                nextTurn = Time.time + Random.Range(1.6f, 3.6f);
                side = Vector3.Cross(Vector3.up, inward) * circling;
            }
            float wanted = examData.FollowDistance * 0.7f;
            Vector3 way = side + inward * Mathf.Clamp((distance - wanted) * 0.35f, -0.6f, 0.6f);
            MoveTowards(transform.position + way, examData.StrafeSpeed * SpeedMult, false);
        }

        // ---------- the charge ----------

        private bool CanCharge()
        {
            if(rb == null || !HasFreeWay()) return false;
            float distance = DistanceToTarget();
            return distance > ChargeNearest && distance < ChargeFarthest;
        }

        private void UpdateCharge()
        {
            if(IsDead || IsFrozen || IsLaunched || IsPinned || target == null)
            {
                EndCharge();
                return;
            }

            chargeClock += Time.deltaTime * SpeedMult;
            if(chargeClock < examData.ChargeWindup)
            {
                // Leaning back: the last moment to see where he is going
                Stop();
                Vector3 toTarget = AimPoint(transform.position, examData.ChargeSpeed) - transform.position;
                toTarget.y = 0f;
                if(toTarget.sqrMagnitude > 0.01f) chargeDirection = toTarget.normalized;
                return;
            }
            if(chargeClock >= examData.ChargeWindup + examData.ChargeTime)
            {
                EndCharge();
                return;
            }

            EnemyPathfinder paths = EnemyPathfinder.Current;
            if(paths != null && paths.IsReady && !paths.IsLineFree(transform.position, transform.position + chargeDirection * 1.4f))
            {
                EndCharge();    // a wall
                return;
            }
            rb.linearVelocity = chargeDirection * examData.ChargeSpeed + Vector3.up * rb.linearVelocity.y;
            HitWithCharge();
        }

        private void HitWithCharge()
        {
            Vector3 toTarget = target.position - transform.position;
            if(chargeHit || Mathf.Abs(toTarget.y) > 1.6f) return;
            toTarget.y = 0f;
            if(toTarget.magnitude > ChargeReach) return;

            chargeHit = true;
            target.GetComponentInParent<IDamageable>()?.TakeDamage(examData.ChargeDamage);
            PlayerController player = target.GetComponentInParent<PlayerController>();
            if(player != null) player.Knockback(chargeDirection * examData.ChargeKnockback + Vector3.up * 5f);
            EndCharge();
        }

        private void EndCharge()
        {
            chargeClock = -1f;
            restUntil = Time.time + ChargeRest;
            nextPatternTime = Time.time + AttackInterval * 0.6f;
            Stop();
        }

        // ---------- aiming ahead ----------

        private void TrackTarget()
        {
            if(target == null || Time.deltaTime <= 0f) return;
            Vector3 velocity = (target.position - lastTargetPosition) / Time.deltaTime;
            lastTargetPosition = target.position;
            velocity.y = 0f;
            if(velocity.sqrMagnitude > 900f) velocity = Vector3.zero;    // first frame, or teleported to a checkpoint
            targetVelocity = Vector3.Lerp(targetVelocity, velocity, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }

        /// <summary>Where the player will be when something this fast gets there from 'from'.</summary>
        private Vector3 AimPoint(Vector3 from, float speed)
        {
            float lead = examData.Lead(isPhaseTwo);
            if(lead <= 0f || speed <= 0f) return target.position;
            float flight = Mathf.Min(1.2f, Vector3.Distance(from, target.position) / speed);
            return target.position + targetVelocity * (flight * lead);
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
            CallForHelp(examData.HelperPrefabs());
        }

        public override void Attack()
        {
            if(IsDead || target == null || firePoint == null) return;
            if(DistanceToTarget() > data.AttackRange) return; 
            if(Time.time<nextPatternTime || IsCharging) return;
            bool byHand = thrower != null && thrower.IsRigged;
            if(byHand && thrower.IsBusy) return;

            int grade = CurrentGrade;
            BossAttackPattern pattern = NextPattern();
            if(pattern == BossAttackPattern.Charge)
            {
                if(CanCharge())
                {
                    chargeClock = 0f;
                    chargeHit = false;
                    return;
                }
                pattern = BossAttackPattern.Spread;     // too far, too near, or a wall between them
            }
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
            PlayShot(SfxKeys.ShootGrade, position);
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
            Vector3 aimPoint = AimPoint(from, ProjectileSpeed) + Vector3.up*eyeHeight;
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
            PlayShot(SfxKeys.ShootGrade, firePoint.position);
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
