using System;
using UnityEngine;
using PhysicsThief.Core;

namespace PhysicsThief.Properties.Reactors
{
    public enum HardnessState
    {
        Normal,
        Fragile,   // pasted hardness <= fragile threshold (1, 2, 3)
        Rigid      // pasted hardness >= rigid threshold
    }

    /// <summary>
    /// Hardness (GDD 3.2). Hardness is mostly DATA: the object's value is read by other systems (e.g. the damage
    /// formula, a projectile deciding whether it is blocked, fall damage on a soft surface).
    /// This reactor only adds what happens when a hardness is PASTED:
    /// - Fragile (&lt;= 3): the object shatters for good if it hits something fast enough (GDD 3.8). Enemies are the
    ///   exception: a soft enemy takes more damage from blows instead (DamageRules.Vulnerability).
    /// - From 4 up it survives the blow, and it is hard enough to shatter the fragile things it hits. Whatever is softer
    ///   (a feather, paper) shatters nothing, however fast it is; a pasted hardness counts.
    /// - Rigid (&gt;= 8): diamond-rigid, tinted. Bulletproof cover and stable bridges are decided by whoever reads IsRigid.
    /// The base hardness never triggers anything (a pillow does not shatter just because its hardness is 1), except on glass
    /// and ice, which are brittle from the start: they shatter without any paste, unless a higher hardness protects them.
    /// Things that are soft by nature (base hardness up to 3: a feather, paper) never shatter, not even with a low hardness
    /// pasted on them: they are already soft, and they just bounce off.
    /// </summary>
    public class HardnessReactor : ReactorBase
    {
        [Header("Thresholds (GDD 3.2)")]
        [Tooltip("Up to this hardness things are fragile: pasted on an object it makes it shatter, and nothing this soft can shatter anything else.")]
        [SerializeField] private float fragileThreshold = 3f;
        [SerializeField] private float rigidThreshold = 8f;

        [Header("Fragile objects")]
        [Tooltip("A fragile object (pasted hardness) shatters when it hits something at least this fast, in m/s.")]
        [SerializeField] private float shatterImpactSpeed = 4f;

        [Header("Tints (placeholder visuals)")]
        [SerializeField] private Color fragileTint = new Color(1f, 0.8f, 0.88f, 1f);
        [SerializeField] private Color rigidTint = new Color(0.7f, 0.95f, 1f, 1f);

        private ObjectTint tint;

        public HardnessState State { get; private set; }

        /// <summary>For other systems: based on the CURRENT hardness (base or pasted).</summary>
        public bool IsFragile => physObj.GetValue(AttributeType.Hardness) <= fragileThreshold;
        public bool IsRigid => physObj.GetValue(AttributeType.Hardness) >= rigidThreshold;

        /// <summary>True when a blow would shatter it now: brittle glass or ice, or a hard thing made fragile by a paste.</summary>
        private bool CanShatter
        {
            get
            {
                if (!IsFragile) return false;
                MaterialTag material = physObj.GetMaterial();
                if (material == MaterialTag.Glass || material == MaterialTag.Ice) return true;
                return physObj.GetBaseValue(AttributeType.Hardness) > fragileThreshold;   // soft by nature: it bounces
            }
        }

        /// <summary>For audio and particle effects.</summary>
        public event Action<HardnessState> OnHardnessStateChanged;

        protected override void Awake()
        {
            base.Awake();
            tint = ObjectTint.For(gameObject);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (tint != null) tint.Clear(this);
        }

        protected override void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (type != AttributeType.Hardness) return;

            // Only a pasted value triggers effects. When it expires the event arrives with the base value: back to normal.
            HardnessState next = physObj.HasOverride(AttributeType.Hardness) ? Resolve(newValue) : HardnessState.Normal;
            SetState(next);
        }

        private HardnessState Resolve(float hardness)
        {
            if (hardness <= fragileThreshold) return HardnessState.Fragile;
            if (hardness >= rigidThreshold) return HardnessState.Rigid;
            return HardnessState.Normal;
        }

        private void SetState(HardnessState next)
        {
            if (next == State) return;
            State = next;

            switch (next)
            {
                case HardnessState.Fragile: tint.Set(this, fragileTint); break;
                case HardnessState.Rigid: tint.Set(this, rigidTint); break;
                default: tint.Clear(this); break;
            }
            OnHardnessStateChanged?.Invoke(next);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!CanShatter) return;
            if (GetComponent<IDamageable>() != null) return;   // enemies are not shattered: they take damage (DamageRules)

            // Launched with a pasted velocity it shatters against anything. Otherwise something has to hit it, and a feather
            // or a ball of paper is too soft to break anything.
            PhysicalObject other = collision.collider.GetComponentInParent<PhysicalObject>();
            bool hitBySoftThing = other != null && other.GetValue(AttributeType.Hardness) <= fragileThreshold;
            if (hitBySoftThing && !physObj.HasOverride(AttributeType.Velocity)) return;

            if (collision.relativeVelocity.magnitude >= shatterImpactSpeed)
            {
                Destroy(gameObject);   // shattered objects stay destroyed (GDD 3.8). TODO: shatter particles and sound.
            }
        }
    }
}
