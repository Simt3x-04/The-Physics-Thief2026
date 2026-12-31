using UnityEngine;
using PhysicsThief.Abilities;
using PhysicsThief.Audio;
using PhysicsThief.Core;
using PhysicsThief.Properties;
using PhysicsThief.Properties.Reactors;

namespace PhysicsThief.Enemies
{
    /// <summary>
    /// Base class of the enemies. It USES (does not inherit from) PhysicalObject and HealthComponent: composition
    /// instead of inheritance, so enemies stay flexible.
    /// </summary>
    [RequireComponent(typeof(HealthComponent), typeof(PhysicalObject))]
    public abstract class EnemyBase : MonoBehaviour, IDamageable
    {
        [SerializeField] protected HealthComponent healthComp;
        [SerializeField] protected PhysicalObject physObj;
        [SerializeField] protected EnemyData data;

        [SerializeField] protected LayerMask obstacleMask;
        [SerializeField] protected float eyeHeight = 1f;
        [SerializeField] protected string targetTag ="Player";

        [Header("Pasted properties (GDD 3.2 and 4.2)")]
        [Tooltip("A pasted mass of at least this much pins the enemy down: it cannot walk or charge.")]
        [SerializeField] protected float groundedMass = 200f;
        [Tooltip("A pasted temperature of at most this freezes the enemy: no movement and no attacks.")]
        [SerializeField] protected float freezeTemperature = 0f;
        // A pasted temperature of DamageRules.IgnitionTemperature or more burns a flammable enemy (Organic, Wood, Paper)
        // while the paste lasts; the hotter, the more it hurts (DamageRules.HeatDamagePerPaste).
        private float burnDamagePerSecond;
        private float fireUntil;        // set on fire by something hot nearby, see Ignite
        [Tooltip("Seconds between death and the enemy disappearing.")]
        [SerializeField] protected float deathDelay = 1.5f;
        [SerializeField] private Color frozenTint = new Color(0.65f, 0.88f, 1f, 1f);
        [SerializeField] private Color burningTint = new Color(1f, 0.55f, 0.1f, 1f);

        [Header("Stuck recovery")]
        [Tooltip("Seconds of walking with almost no progress (against a wall, a fence...) before the enemy changes direction.")]
        [SerializeField] protected float stuckTime = 1f;
        [Tooltip("Below this fraction of the expected distance the enemy counts as stuck (0.25 = less than a quarter).")]
        [Range(0f, 1f)] [SerializeField] protected float stuckProgressRatio = 0.25f;
        [Tooltip("Seconds the enemy walks in the new direction before going back to its goal.")]
        [SerializeField] protected float detourTime = 1.2f;
        [Tooltip("How far ahead a new direction must be free of obstacles to be chosen.")]
        [SerializeField] protected float detourProbeDistance = 2f;

        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private readonly RaycastHit[] probeHits = new RaycastHit[8];
        private float nextAttackTime;

        private const float HitSoundInterval = 0.2f;   // steady damage (hot metal) must not restart the sound at every step
        private float nextHitSoundTime;

        // Stuck detection: progress measured over windows of 'stuckTime' while MoveTowards is called every frame
        private int lastMoveFrame = -10;
        private float stuckWindowTimer;
        private Vector3 stuckWindowStart;
        private float detourUntil;
        private Vector3 detourDirection;

        /// <summary>True while the enemy is walking around an obstacle it got stuck on.</summary>
        public bool IsDetouring => Time.time < detourUntil;
        /// <summary>The direction of the current detour (flat, normalized). Only meaningful while IsDetouring.</summary>
        public Vector3 DetourDirection => detourDirection;

        public bool IsFrozen { get; private set; }
        /// <summary>Too heavy to move, because of a pasted mass.</summary>
        public bool IsPinned { get; private set; }
        public bool IsBurning { get; private set; }
        /// <summary>
        /// A velocity is pasted, or a black hole has got hold of it: physics (RigidbodyReactor, BlackHole) moves the enemy, so
        /// the AI must not touch it.
        /// </summary>
        public bool IsLaunched => physObj != null && physObj.HasOverride(AttributeType.Velocity) || Time.time < caughtUntil;

        /// <summary>Called at every physics step by the black hole that pulls it.</summary>
        public void Catch() => caughtUntil = Time.time + 0.1f;
        private float caughtUntil = -1f;

        protected EnemyStateMachine stateMachine = new EnemyStateMachine();
        protected Transform target;
        protected Rigidbody rb;

        public EnemyData Data=> data;
        public Transform Target => target;
        public EnemyStateMachine StateMachine => stateMachine;

        public Vector3 HomePosition {get; private set;}

        public bool IsDead { get; protected set; }

        /// <summary>
        /// A target for practice (tutorial): no AI at all, so it never moves, chases or attacks; it still takes damage,
        /// reacts to pasted properties and dies like any enemy.
        /// </summary>
        public bool IsTrainingDummy { get; private set; }

        /// <summary>
        /// It always knows where the player is and never gives up, from anywhere on the map: every enemy of a wave.
        /// The others (tests, enemies placed by hand) still have to see him first.
        /// </summary>
        public bool IsHunting { get; private set; }

        /// <summary>Still coming out of the ground (GroundEmergence): it does nothing until it has landed.</summary>
        public bool IsEmerging { get; internal set; }

        public void Hunt()
        {
            if (IsHunting) return;
            IsHunting = true;
            Hunters.Add(this);
        }

        // Kept apart from each other while they run, see ChaseTarget.
        private static readonly System.Collections.Generic.List<EnemyBase> Hunters = new System.Collections.Generic.List<EnemyBase>();
        private const float ElbowRoom = 3.2f;

        /// <summary>
        /// Asks the wave for these enemies around this one. They leave with it when it dies.
        /// </summary>
        public event System.Action<EnemyBase, System.Collections.Generic.IReadOnlyList<EnemyBase>> CalledForHelp;
        protected void CallForHelp(System.Collections.Generic.IReadOnlyList<EnemyBase> prefabs) => CalledForHelp?.Invoke(this, prefabs);

        /// <summary>Turns the AI off for good (see IsTrainingDummy). Call it right after spawning the enemy.</summary>
        public void MakeTrainingDummy()
        {
            IsTrainingDummy = true;
            stateMachine.ChangeState(null, this);
            Stop();
        }

        /// <summary>Fired once when the enemy dies. Used by WaveSpawner to know when a wave is cleared.</summary>
        public event System.Action<EnemyBase> Died;

        /// <summary>Fetches the missing references and sets up the health from the enemy data.</summary>
        protected virtual void Awake() { 
            if(healthComp == null) healthComp = GetComponent<HealthComponent>();
            if (physObj == null) physObj = GetComponent<PhysicalObject>();
            rb = GetComponent<Rigidbody>();
            physObj.LiveVelocity = CurrentSpeed;   // copying the Velocity of an enemy takes how fast it is going right now
            HomePosition = transform.position;

            if(data == null){
                Debug.LogError("No EnemyData");
                enabled = false;
                return;
            }

            healthComp.Initialize(data.MaxHP);
        }

        protected virtual void Start(){
            if (IsTrainingDummy) return;
            IEnemyState idle = CreateIdleState();
            if(idle!=null) stateMachine.ChangeState(idle, this);
        }

        public virtual IEnemyState CreateIdleState(){
            return null;
        }

        public virtual IEnemyState CreateCombatState(){
            return new CombatState();
        }

        protected virtual void OnEnable()
        {
            if (healthComp != null) healthComp.OnDied += Die;
            if (physObj != null) physObj.OnPropertyValueChanged += OnPhysicsAltered;
        }

        protected virtual void OnDisable()
        {
            if (healthComp != null) healthComp.OnDied -= Die;
            if (physObj != null) physObj.OnPropertyValueChanged -= OnPhysicsAltered;
        }

        /// <summary>Runs the AI. It pauses while the enemy is frozen or flying with a pasted velocity.</summary>
        protected virtual void Update()
        {
            if (IsDead || IsEmerging) return;
            if (fireUntil > 0f && Time.time >= fireUntil)
            {
                fireUntil = 0f;
                IsBurning = false;
                UpdateTint();
            }
            if (IsBurning) healthComp.TakeDamage(burnDamagePerSecond * Time.deltaTime);   // fire ignores armor
            if (IsDead || IsFrozen || IsLaunched || IsTrainingDummy) return;
            stateMachine.Tick(this);
        }

        /// <summary>Applies the damage reduction of the enemy data (armor), then damages the health.</summary>
        public virtual void TakeDamage(float amount)
        {
            if (IsDead) return;
            healthComp.TakeDamage(data.ApplyDamageReduction(amount));

            if (IsDead || Time.time < nextHitSoundTime) return;   // killed: Die has played the death sound
            nextHitSoundTime = Time.time + HitSoundInterval;
            AudioManager.PlayClipAt(data.HitSfx, SfxKeys.EnemyHit, transform.position);
        }

        /// <summary>The sound of a shot, heard only near the enemy.</summary>
        protected void PlayShot(string clipKey, Vector3 from) =>
            AudioManager.PlayNear(clipKey, from, EnemyData.ShotSoundNear, data.ShotSoundFar);

        // Horizontal speed (falling does not count), rounded so that the scanner shows a clean number.
        private float CurrentSpeed()
        {
            if (rb == null || IsDead) return 0f;
            Vector3 velocity = rb.linearVelocity;
            velocity.y = 0f;
            return Mathf.Round(velocity.magnitude * 10f) / 10f;
        }

        protected void AcquireTarget(){
            if(target!=null) return;
            GameObject found = GameObject.FindGameObjectWithTag(targetTag);
            if(found != null) target = found.transform;
        }

        public float DistanceToTarget(){
            return target == null ? float.MaxValue : Vector3.Distance(transform.position, target.position);
        }

        /// <summary>True if nothing on the obstacle layers stands between the eyes. The enemy and the target never block.</summary>
        public bool HasLineOfSight()
        {
            if (target == null) return false;
            Vector3 from = transform.position + Vector3.up * eyeHeight;
            Vector3 toEyes = target.position + Vector3.up * eyeHeight - from;
            float distance = toEyes.magnitude;
            if (distance < 0.0001f) return true;

            int count = Physics.RaycastNonAlloc(from, toEyes / distance, sightHits, distance, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = sightHits[i].collider.transform;
                if (!hit.IsChildOf(transform) && !hit.IsChildOf(target)) return false;
            }
            return true;
        }

        public bool TrySpotTarget(){
            AcquireTarget();
            if(target == null) return false;
            if(IsHunting) return true;
            if(DistanceToTarget() > data.DetectionRange) return false;

            Vector3 toTarget = target. position - transform.position;
            toTarget.y = 0f;
            Vector3 forward = transform.forward;
            forward.y = 0f;

            if(toTarget.sqrMagnitude > 0.0001f && forward.sqrMagnitude > 0.0001f){
                if(Vector3.Angle(forward, toTarget) > data.ViewAngle*0.5f) return false;
            }

            return HasLineOfSight();
        }

        public void FaceTarget(float turnSpeed){
            if(target == null || IsFrozen) return;

            Vector3 dir = target.position - transform.position;
            dir.y = 0f;
            if(dir.sqrMagnitude < 0.0001f) return;

            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed*Time.deltaTime);
        }

        /// <summary>Puts the enemy somewhere else, at rest; it also becomes the center of its roaming.</summary>
        public virtual void Relocate(Vector3 position)
        {
            transform.position = position;
            HomePosition = position;
            if (rb != null)
            {
                rb.position = position;
                if (!rb.isKinematic) rb.linearVelocity = Vector3.zero;
            }
        }

        /// <summary>Raised every time the enemy attacks (used by the animation scripts).</summary>
        public event System.Action OnAttack;

        public bool TryAttack(){
            if(IsDead || IsFrozen || IsLaunched || Time.time < nextAttackTime) return false;
            nextAttackTime = Time.time + data.AttackCooldown;
            Attack();
            OnAttack?.Invoke();
            return true;
        }

        /// <summary>
        /// Goes after the player, around whatever is in the way (EnemyPathfinder), without piling up with the others.
        /// Without a pathfinder, or without a way to him, it goes straight.
        /// </summary>
        public void ChaseTarget(float speed, bool turn = true)
        {
            if (target == null) return;
            Vector3 point = target.position;
            EnemyPathfinder paths = EnemyPathfinder.Current;
            if (IsHunting && paths != null && !paths.TryGetNextPoint(transform.position, target.position, out point)) point = target.position;

            Vector3 way = point - transform.position;
            way.y = 0f;
            MoveTowards(transform.position + (way.normalized + AwayFromOthers()).normalized, speed, turn);
        }

        /// <summary>True if nothing one cannot walk through is between the enemy and the player.</summary>
        public bool HasFreeWay()
        {
            EnemyPathfinder paths = EnemyPathfinder.Current;
            return target != null && (paths == null || !paths.IsReady || paths.IsLineFree(transform.position, target.position));
        }

        private Vector3 AwayFromOthers()
        {
            Vector3 push = Vector3.zero;
            for (int i = Hunters.Count - 1; i >= 0; i--)
            {
                EnemyBase other = Hunters[i];
                if (other == null || other.IsDead)
                {
                    Hunters.RemoveAt(i);
                    continue;
                }
                if (other == this) continue;
                Vector3 away = transform.position - other.transform.position;
                if (Mathf.Abs(away.y) > 2f) continue;       // a hornet over a beetle
                away.y = 0f;
                float distance = away.magnitude;
                if (distance < ElbowRoom && distance > 0.01f) push += away / distance * (1f - distance / ElbowRoom);
            }
            return Vector3.ClampMagnitude(push, 0.8f);
        }

        /// <summary>Walks toward a point. With 'turn' false it keeps looking where it was looking.</summary>
        public void MoveTowards(Vector3 destination, float speed, bool turn = true){
            if(IsLaunched) return;
            if(IsFrozen || IsPinned){
                Stop();
                return;
            }
            Vector3 dir = destination - transform.position;
            dir.y = 0f;
            if(dir.sqrMagnitude < 0.0001f){
                Stop(); 
                return;
            }
            dir.Normalize();

            dir = AvoidGettingStuck(dir, speed);

            if(rb != null){
                Vector3 v = dir*speed;
                v.y = rb.linearVelocity.y;
                rb.linearVelocity = v;
            }
            else{
                transform.position += dir*speed*Time.deltaTime;
            }

            if(turn) transform.rotation = Quaternion.LookRotation(dir);
        }

        /// <summary>
        /// Called every frame the enemy walks. If over 'stuckTime' it covered less than 'stuckProgressRatio' of the
        /// distance it should have, something blocks it: it walks in a free side direction for 'detourTime', then goes
        /// back to the direction it wanted. Returns the direction to actually walk in.
        /// </summary>
        private Vector3 AvoidGettingStuck(Vector3 wanted, float speed)
        {
            // A new walk (it was not walking last frame, e.g. after a pause or an attack): start measuring again
            bool alreadyMoved = Time.frameCount == lastMoveFrame;   // twice in this frame: the boss
            if (Time.frameCount > lastMoveFrame + 1) RestartStuckWindow();
            lastMoveFrame = Time.frameCount;

            if (IsDetouring) return detourDirection;

            if (!alreadyMoved) stuckWindowTimer += Time.deltaTime;
            if (stuckWindowTimer < stuckTime || speed <= 0f) return wanted;

            Vector3 moved = transform.position - stuckWindowStart;
            moved.y = 0f;
            bool stuck = moved.magnitude < speed * stuckWindowTimer * stuckProgressRatio;
            RestartStuckWindow();
            if (!stuck) return wanted;

            detourDirection = PickDetourDirection(wanted);
            detourUntil = Time.time + detourTime;
            return detourDirection;
        }

        private void RestartStuckWindow()
        {
            stuckWindowTimer = 0f;
            stuckWindowStart = transform.position;
        }

        /// <summary>A side direction (left or right, in random order, then backwards) with no obstacle right ahead.</summary>
        private Vector3 PickDetourDirection(Vector3 wanted)
        {
            float side = Random.value < 0.5f ? 1f : -1f;
            float[] angles = { 90f * side, -90f * side, 135f * side, -135f * side };
            foreach (float angle in angles)
            {
                Vector3 candidate = Quaternion.Euler(0f, angle, 0f) * wanted;
                if (IsDirectionFree(candidate)) return candidate;
            }
            return -wanted;   // boxed in: back off the way it came
        }

        private bool IsDirectionFree(Vector3 direction)
        {
            Vector3 from = transform.position + Vector3.up * (eyeHeight * 0.5f);
            int count = Physics.RaycastNonAlloc(from, direction, probeHits, detourProbeDistance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = probeHits[i].collider.transform;
                if (hit.IsChildOf(transform)) continue;                       // its own body
                if (target != null && hit.IsChildOf(target)) continue;        // the player is not an obstacle to avoid
                return false;
            }
            return true;
        }

        public void Stop()
        {
            if (rb != null && !IsLaunched && !rb.isKinematic) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        }

        public abstract void Attack();

        /// <summary>Switches the AI off, lets the body drop and removes the enemy after 'deathDelay'.</summary>
        protected virtual void Die()
        {
            if (IsDead) return;
            IsDead = true;
            physObj.IsScannable = false;   // the scanner panel closes at once, and no slot can be wasted on the body
            IsBurning = false;
            IsFrozen = false;
            IsPinned = false;
            UpdateTint();

            stateMachine.ChangeState(null, this);
            StopAllCoroutines();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                rb.useGravity = true;
            }
            enabled = false;
            Destroy(gameObject, deathDelay);
            Died?.Invoke(this);
            AudioManager.PlayClipAt(data != null ? data.DeathSfx : null, SfxKeys.EnemyDeath, transform.position);
            // TODO: death effects (EnemyData.DeathVfx).
        }

        /// <summary>
        /// Called whenever a property of this enemy changes (pasted, or back to its base value when the paste expires).
        /// As with the reactors, only a PASTED value has an effect. Mass and velocity also reach the Rigidbody through
        /// RigidbodyReactor; magnetism and hardness are handled by their reactors.
        /// </summary>
        public virtual void OnPhysicsAltered(AttributeType type, float newValue)
        {
            if (IsDead) return;
            bool pasted = physObj.HasOverride(type);

            if (type == AttributeType.Mass)
            {
                IsPinned = pasted && newValue >= groundedMass;
                if (IsPinned) Stop();
            }
            else if (type == AttributeType.Temperature)
            {
                if (!pasted && fireUntil > Time.time) return;   // the fire of something else goes on
                fireUntil = 0f;
                IsFrozen = pasted && newValue <= freezeTemperature;
                if (IsFrozen) Stop();
                float heat = pasted && IsFlammable ? DamageRules.HeatDamagePerPaste(newValue) : 0f;
                IsBurning = heat > 0f;
                if (IsBurning) burnDamagePerSecond = heat / Mathf.Max(0.1f, physObj.GetDuration(type));
                UpdateTint();
            }
        }

        /// <summary>
        /// Something very hot nearby (HeatAura, the burning black hole) sets it on fire: it burns as if that temperature had
        /// been pasted on it for that time. Nothing happens if it is frozen, burning already or made of something that does not burn.
        /// </summary>
        public void Ignite(float temperature, float duration)
        {
            if (IsDead || IsEmerging || IsFrozen || IsBurning || !IsFlammable) return;
            float heat = DamageRules.HeatDamagePerPaste(temperature);
            if (heat <= 0f) return;
            duration = Mathf.Max(0.1f, duration);
            burnDamagePerSecond = heat / duration;
            fireUntil = Time.time + duration;
            IsBurning = true;
            UpdateTint();
        }

        private bool IsFlammable
        {
            get
            {
                MaterialTag material = physObj.GetMaterial();
                return material == MaterialTag.Organic || material == MaterialTag.Wood || material == MaterialTag.Paper;
            }
        }

        // Placeholder visuals until there are real frost and fire effects.
        private void UpdateTint()
        {
            if (IsBurning)
            {
                ObjectTint.For(gameObject).Set(this, burningTint);
                Flames.On(this);
            }
            else if (IsFrozen) ObjectTint.For(gameObject).Set(this, frozenTint);
            else
            {
                ObjectTint tint = GetComponent<ObjectTint>();
                if (tint != null) tint.Clear(this);
            }
        }

        protected virtual void OnDrawGizmosSelected(){
            if(data == null) return;
            Vector3 center = Application.isPlaying ? HomePosition : transform.position;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(center, data.RoamRadius);

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, data.DetectionRange);
            Vector3 left = Quaternion.Euler(0f, -data.ViewAngle*0.5f, 0f)*transform.forward;
            Vector3 right = Quaternion.Euler(0f, data.ViewAngle*0.5f, 0f)*transform.forward;
            Gizmos.DrawRay(transform.position, left*data.DetectionRange);
            Gizmos.DrawRay(transform.position, right*data.DetectionRange);
        }
    }
}