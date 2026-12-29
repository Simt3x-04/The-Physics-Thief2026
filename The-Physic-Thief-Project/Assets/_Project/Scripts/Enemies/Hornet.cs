using UnityEngine;
using PhysicsThief.Audio;
using System.Collections;

namespace PhysicsThief.Enemies
{
    /// <summary>Flying hornet that attacks from a distance with poison darts.</summary>
    public class Hornet : EnemyBase
    {
        [SerializeField] private Transform firePoint;
        [SerializeField] private LayerMask groundMask = -0;
        [SerializeField] private float hoverHeight = 3f;
        private const float AltitudeGain = 5f;
        private const float MaxVerticalSpeed = 6f;
        private HornetData hornetData;
        private bool isStalled;
        private float flightBaseY;
        private float bobPhase;
        private float savedSpeed;
        private float savedHeight;
        private Coroutine stallCoroutine;

        protected override void Awake()
        {
            base.Awake();
            hornetData = data as HornetData;
            if(hornetData == null){
                Debug.LogError($"No hornetData", this);
                enabled = false;
            }
            if(rb != null)rb.useGravity = false;
            SetFlightHeight();
            bobPhase = Random.Range(0f, Mathf.PI*2f);
        }

        public override void Relocate(Vector3 position)
        {
            base.Relocate(position);
            if (hornetData != null) SetFlightHeight();
        }

        /// <summary>The hornet hovers at the data's height above the ground it is over now.</summary>
        private void SetFlightHeight()
        {
            flightBaseY = transform.position.y;
            if (TryFindGround(out RaycastHit hit))
            {
                flightBaseY = hit.point.y + hornetData.HoverHeight;
            }
            else
            {
                Debug.LogWarning("[Hornet] No ground found below: check the ground layer and the Ground Mask.", this);
            }
        }

        // The nearest surface below the hornet that is not the hornet itself (its own collider may be on a ground layer).
        // The ray starts just above the body, so that roofs and tree crowns higher up are ignored.
        private bool TryFindGround(out RaycastHit ground)
        {
            ground = default;
            bool found = false;
            RaycastHit[] hits = Physics.RaycastAll(transform.position + Vector3.up * 0.5f, Vector3.down, 200f,
                                                   groundMask, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit candidate in hits)
            {
                if (candidate.collider.transform.IsChildOf(transform)) continue;
                if (found && candidate.distance >= ground.distance) continue;
                ground = candidate;
                found = true;
            }
            return found;
        }

        public override IEnemyState CreateIdleState()
        {
            return new RoamState();
        }

        private void FixedUpdate()
        {
            if (rb == null || IsDead || IsEmerging) return;
            if (IsFrozen || IsPinned)
            {
                rb.useGravity = true;   // frozen or too heavy: the wings stall and it falls (GDD 4.2)
                return;
            }
            if (IsLaunched || isStalled) return;
            rb.useGravity = false;

            float bob = Mathf.Sin(Time.time * hornetData.BobFrequency * Mathf.PI * 2f + bobPhase) * hornetData.BobAmplitude;
            float targetY = flightBaseY + bob;

            Vector3 v = rb.linearVelocity;
            v.y = Mathf.Clamp((targetY - rb.position.y) * AltitudeGain, -MaxVerticalSpeed, MaxVerticalSpeed);
            rb.linearVelocity = v;
        }

        // Landing while too heavy kills it (it dies when it hits the ground, so that the fall is visible).
        // OnCollisionStay also covers a hornet that is already touching the ground when the mass is pasted.
        private void OnCollisionEnter(Collision collision) => DieIfCrashedByWeight(collision);
        private void OnCollisionStay(Collision collision) => DieIfCrashedByWeight(collision);

        private void DieIfCrashedByWeight(Collision collision)
        {
            if (IsDead || !IsPinned) return;                                  // only a pasted mass is lethal, not frost
            if (target != null && collision.transform.IsChildOf(target)) return;   // bumping into Gino is not the ground

            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.y < 0.5f) continue;        // walls and ceilings do not count
                healthComp.Die();
                return;
            }
        }

        public override void Attack()
        {
            if (target == null || isStalled) return;
            float distance = Vector3.Distance(transform.position, target.position);
            if (distance <= hornetData.AttackRange)
            {
                FireVenomDart();
            }
        }

        public void FireVenomDart(){
            PoisonDart dart = Instantiate(hornetData.VenomDartPrefab, firePoint.position, firePoint.rotation);
            Vector3 direction = ((target.position + Vector3.up * eyeHeight) - firePoint.position).normalized;
            dart.Launch(direction, hornetData.AttackDamage, hornetData.PoisonDps, hornetData.PoisonDuration, gameObject);
            PlayShot(SfxKeys.ShootDart, firePoint.position);
        }

        
        public void StallAndCrash(float duration){
            if(IsDead) return;
            if(stallCoroutine != null)StopCoroutine(stallCoroutine);
            stallCoroutine = StartCoroutine(StallRoutine(duration));
        }

        IEnumerator StallRoutine(float duration)
        {
            isStalled = true;
            Stop();
            yield return new WaitForSeconds(duration);
            isStalled = false;
            stallCoroutine = null;
        }
    }
}
