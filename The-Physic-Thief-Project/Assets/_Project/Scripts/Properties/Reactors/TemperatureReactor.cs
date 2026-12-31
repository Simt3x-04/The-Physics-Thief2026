using System;
using UnityEngine;
using PhysicsThief.Abilities;

namespace PhysicsThief.Properties.Reactors
{
    /// <summary>What the heat is currently doing to an object.</summary>
    public enum ThermalState
    {
        Normal,
        Frozen,       // water -> solid ice (reversible)
        Evaporated,   // water -> gone for a while (reversible)
        Hot,          // superheated metal, hurts on contact (reversible)
        Burning,      // wood / paper on fire: when the heat is over it goes to dust (irreversible)
        Melting       // metal about to melt: when the heat is over it does (irreversible)
    }

    /// <summary>
    /// Reacts to a PASTED temperature (GDD 3.2), depending on the object's MaterialTag:
    /// Water: &lt;= 0 freezes (becomes solid), &gt;= 100 evaporates.  Wood / Paper: &gt;= 100 ignites.
    /// Metal: &gt;= 70 superheats, &gt;= 500 melts.  Other materials do nothing visible.
    /// Reversible effects revert when the pasted value expires (GDD 3.8); burning and melting do not: the object stays for as
    /// long as the heat lasts, and then it is gone for good (see BurnAway).
    /// Whatever its material, an object heated by a paste to 100 C or more also burns whoever touches it.
    /// The object's own BASE temperature never triggers anything (boiling water stays water, a hot stove stays a stove).
    /// Freezing enemies is up to the enemy scripts (EnemyBase.OnPhysicsAltered), not to this reactor.
    /// </summary>
    public class TemperatureReactor : ReactorBase
    {
        [Header("Thresholds (GDD 3.2, degrees C)")]
        [SerializeField] private float freezeThreshold = 0f;
        [SerializeField] private float superheatThreshold = 70f;
        [SerializeField] private float boilThreshold = 100f;
        [SerializeField] private float ignitionThreshold = 100f;
        [SerializeField] private float meltThreshold = 500f;

        [Header("Superheated metal")]
        [Tooltip("Placeholder damage per second to whatever touches hot metal. Tune with the group.")]
        [SerializeField] private float contactDamagePerSecond = 10f;
        [Tooltip("Meters around the metal where touching still counts.")]
        [SerializeField] private float contactSkin = 0.1f;

        [Header("Touching a heated object (any material)")]
        [Tooltip("Damage per second = DamageRules.HeatDamagePerPaste(pasted temperature) times this. At 500 C: about 11 per second.")]
        [SerializeField, Min(0f)] private float heatDamageFactor = 0.65f;
        [Tooltip("Seconds between two burns.")]
        [SerializeField, Min(0.05f)] private float heatInterval = 0.5f;

        [Header("Tints (placeholder visuals until real effects exist)")]
        [SerializeField] private Color frozenTint = new Color(0.65f, 0.88f, 1f, 1f);
        [SerializeField] private Color hotTint = new Color(1f, 0.35f, 0.15f, 1f);
        [SerializeField] private Color burningTint = new Color(1f, 0.55f, 0.1f, 1f);
        [SerializeField] private Color meltingTint = new Color(1f, 0.85f, 0.55f, 1f);

        private Renderer[] renderers;
        private Collider[] colliders;
        private bool[] originalIsTrigger;
        private ObjectTint tint;
        private Rigidbody heldBody;
        private readonly HeatContact contact = new HeatContact();
        private bool burnsOnItsOwn;   // a ContactBurn already hurts according to the current temperature
        private float heatTimer;
        private bool consumed;   // burning / melting cannot be undone
        private bool isGone;
        private BurnAway burnAway;

        public ThermalState State { get; private set; }

        /// <summary>For audio and particle effects.</summary>
        public event Action<ThermalState> OnThermalStateChanged;

        protected override void Awake()
        {
            base.Awake();
            renderers = GetComponentsInChildren<Renderer>();
            colliders = GetComponentsInChildren<Collider>();
            tint = ObjectTint.For(gameObject);
            burnsOnItsOwn = GetComponent<ContactBurn>() != null;

            originalIsTrigger = new bool[colliders.Length];
            for (int i = 0; i < colliders.Length; i++) originalIsTrigger[i] = colliders[i].isTrigger;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            ClearTint();
        }

        protected override void HandlePropertyChange(AttributeType type, float newValue)
        {
            if (type != AttributeType.Temperature) return;
            if (consumed)
            {
                ThermalState now = physObj.HasOverride(AttributeType.Temperature) ? Resolve(physObj.GetMaterial(), newValue) : ThermalState.Normal;
                if (now != ThermalState.Burning && now != ThermalState.Melting) Disappear();
                return;
            }

            // Only a pasted temperature triggers effects. When it expires the event arrives with the base value: back to normal.
            ThermalState next = physObj.HasOverride(AttributeType.Temperature)
                ? Resolve(physObj.GetMaterial(), newValue)
                : ThermalState.Normal;
            SetState(next);
        }

        /// <summary>Which thermal state a material is in at a given pasted temperature.</summary>
        private ThermalState Resolve(MaterialTag material, float temperature)
        {
            switch (material)
            {
                case MaterialTag.Water:
                    if (temperature <= freezeThreshold) return ThermalState.Frozen;
                    if (temperature >= boilThreshold) return ThermalState.Evaporated;
                    break;
                case MaterialTag.Wood:
                case MaterialTag.Paper:
                    if (temperature >= ignitionThreshold) return ThermalState.Burning;
                    break;
                case MaterialTag.Metal:
                    if (temperature >= meltThreshold) return ThermalState.Melting;
                    if (temperature >= superheatThreshold) return ThermalState.Hot;
                    break;
            }
            return ThermalState.Normal;
        }

        private void SetState(ThermalState next)
        {
            if (next == State) return;

            ExitState(State);
            State = next;
            EnterState(next);
            OnThermalStateChanged?.Invoke(next);
        }

        private void EnterState(ThermalState state)
        {
            switch (state)
            {
                case ThermalState.Frozen:
                    SetTint(frozenTint);
                    for (int i = 0; i < colliders.Length; i++) colliders[i].isTrigger = false;   // liquid (trigger) becomes a solid walkway
                    break;
                case ThermalState.Evaporated:
                    SetRenderingOff(true);
                    SetCollidersEnabled(false);
                    HoldBody(true);   // without colliders a free body would fall out of the map
                    break;
                case ThermalState.Hot:
                    SetTint(hotTint);
                    break;
                case ThermalState.Burning:
                    consumed = true;
                    burnAway = BurnAway.Begin(physObj, false);
                    if (burnAway == null) SetTint(burningTint);
                    break;
                case ThermalState.Melting:
                    consumed = true;
                    burnAway = BurnAway.Begin(physObj, true);
                    if (burnAway == null) SetTint(meltingTint);
                    break;
            }
        }

        private void ExitState(ThermalState state)
        {
            switch (state)
            {
                case ThermalState.Frozen:
                    ClearTint();
                    for (int i = 0; i < colliders.Length; i++) colliders[i].isTrigger = originalIsTrigger[i];
                    break;
                case ThermalState.Evaporated:
                    SetRenderingOff(false);
                    SetCollidersEnabled(true);
                    HoldBody(false);
                    break;
                case ThermalState.Hot:
                    ClearTint();
                    break;
            }
        }

        /// <summary>The heat is over: destroyed and melted objects stay destroyed (GDD 3.8).</summary>
        private void Disappear()
        {
            if (isGone) return;
            isGone = true;
            if (burnAway != null) burnAway.Finish();
            else Destroy(gameObject);
        }

        /// <summary>
        /// Hurts whatever touches a heated object. It uses overlap checks instead of collision callbacks,
        /// so it also works for static objects and for kinematic characters (the player).
        /// </summary>
        private void FixedUpdate()
        {
            if (burnsOnItsOwn) return;

            if (State == ThermalState.Hot)   // superheated metal: steady damage from 70 C up
            {
                contact.Burn(transform, colliders, contactSkin, contactDamagePerSecond * Time.fixedDeltaTime);
                return;
            }

            // Only a pasted heat: hot rocks, burning wood and so on.
            float damage = physObj.HasOverride(AttributeType.Temperature)
                ? DamageRules.HeatDamagePerPaste(physObj.GetValue(AttributeType.Temperature)) * heatDamageFactor * heatInterval
                : 0f;
            if (damage <= 0f)
            {
                heatTimer = heatInterval;   // the next heat burns at the first touch
                return;
            }

            heatTimer += Time.fixedDeltaTime;
            if (heatTimer < heatInterval) return;
            heatTimer = 0f;
            contact.Burn(transform, colliders, contactSkin, damage);
        }

        // Freezes the Rigidbody (if any) while the object is gone, then gives it back as it was.
        private void HoldBody(bool hold)
        {
            if (hold)
            {
                Rigidbody body = GetComponent<Rigidbody>();
                if (body == null || body.isKinematic) return;
                body.isKinematic = true;
                heldBody = body;
            }
            else if (heldBody != null)
            {
                heldBody.isKinematic = false;
                heldBody = null;
            }
        }

        // ---------- visual helpers ----------

        private void SetTint(Color color)
        {
            tint.Set(this, color);
        }

        private void ClearTint()
        {
            if (tint != null) tint.Clear(this);
        }

        /// <summary>forceRenderingOff is separate from Renderer.enabled, so it does not clash with the timer bar's flicker.</summary>
        private void SetRenderingOff(bool off)
        {
            for (int i = 0; i < renderers.Length; i++) renderers[i].forceRenderingOff = off;
        }

        private void SetCollidersEnabled(bool state)
        {
            for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = state;
        }
    }
}
