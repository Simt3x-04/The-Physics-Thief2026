using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;
using PhysicsThief.Enemies;
using PhysicsThief.Properties;

namespace PhysicsThief.Abilities
{
    /// <summary>
    /// The fire around an object with a high temperature pasted on it. It lasts as long as the paste, follows the object
    /// (with a Velocity it is a ball of fire that flies) and sets fire to the enemies around. They burn as if the same
    /// temperature had been pasted on them: DamageRules.HeatDamagePerPaste, spread over the duration. PlayerScanner lights it.
    /// </summary>
    public class HeatAura : MonoBehaviour
    {
        // ---------- tune it here ----------
        public const float LeastTemperature = DamageRules.IgnitionTemperature;   // 100 degrees
        private const float WarmReach = 2.5f;           // meters from the object, at 100 degrees...
        private const float HotReach = 4f;              // ...and at 500

        private const float FadeIn = 0.3f, FadeOut = 0.4f;
        private const float LargeObject = 2.5f;         // half size: on anything larger the fire is where it was hit
        private const float SearchInterval = 0.15f;

        private static readonly List<HeatAura> all = new List<HeatAura>();
        private static readonly List<EnemyBase> around = new List<EnemyBase>();

        private readonly HashSet<EnemyBase> done = new HashSet<EnemyBase>();
        private FireAura fire;      // not here: Unity does not allow Random in the initializer of a component
        private GlowDrawer drawer;
        private Light glare;
        private PhysicalObject host;
        private EnemyBase hostEnemy;
        private Collider hostCollider;
        private bool isLarge;
        private Vector3 localPoint;     // of the fire, on a large object
        private Vector3 center;
        private Vector3 half;
        private float reach;
        private float temperature;
        private float duration;
        private float strength;
        private float nextSearch;
        private bool ending;

        /// <summary>'hit' is the point of the object that was aimed at. The heat must have been pasted already.</summary>
        public static void Kindle(PhysicalObject target, Vector3 hit, float duration)
        {
            if (target.GetMaterial() == MaterialTag.Water) return;     // it evaporates
            HeatAura aura = all.Find(a => a.host == target && !a.ending);
            if (aura == null)
            {
                aura = new GameObject("HeatAura").AddComponent<HeatAura>();
                all.Add(aura);
                aura.host = target;
                aura.hostEnemy = target.GetComponent<EnemyBase>();
                aura.hostCollider = target.GetComponentInChildren<Collider>();
                Vector3 size = aura.hostCollider != null ? aura.hostCollider.bounds.extents : Vector3.one * 0.5f;
                aura.isLarge = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) > LargeObject;
                aura.half = aura.isLarge ? Vector3.one * 0.8f : new Vector3(Mathf.Max(0.25f, size.x), Mathf.Max(0.25f, size.y), Mathf.Max(0.25f, size.z));
                aura.drawer = new GlowDrawer("HeatAura light");
                aura.fire = new FireAura();
            }
            if (aura.isLarge) aura.localPoint = target.transform.InverseTransformPoint(hit);
            aura.duration = duration;
            aura.done.Clear();      // pasted again: a new fire
            aura.Follow();
            AudioManager.PlayNear(SfxKeys.HeatAura, aura.center, 5f, 28f);
        }

        /// <summary>
        /// Sets fire to the enemies within 'reach' that are not burning yet, unless there is a wall in between. Those in 'done'
        /// have already had it from this fire: each one burns once only.
        /// </summary>
        public static void Spread(Vector3 center, float reach, float temperature, float duration, EnemyBase host, HashSet<EnemyBase> done)
        {
            Blast.FindAround(center, reach, host, around);
            foreach (EnemyBase enemy in around)
            {
                if (enemy.IsBurning || done.Contains(enemy) || !Blast.CanReach(center, Blast.Middle(enemy))) continue;
                enemy.Ignite(temperature, duration);
                if (enemy.IsBurning) done.Add(enemy);
            }
        }

        private void Start()
        {
            glare = gameObject.AddComponent<Light>();
            glare.type = LightType.Point;
            glare.color = new Color(1f, 0.55f, 0.2f);
            glare.intensity = 0f;
            glare.shadows = LightShadows.None;
        }

        private void OnDestroy()
        {
            all.Remove(this);
            drawer?.Destroy();
        }

        private void Follow()
        {
            if (host == null) return;
            if (isLarge) center = host.transform.TransformPoint(localPoint);
            else center = hostCollider != null && hostCollider.enabled ? hostCollider.bounds.center : host.transform.position;
            if (ending) return;
            temperature = host.GetValue(AttributeType.Temperature);
            float hot = Mathf.InverseLerp(LeastTemperature, DamageRules.MaxTemperature, temperature);
            reach = Mathf.Max(half.x, half.z) + Mathf.Lerp(WarmReach, HotReach, hot);
        }

        private void FixedUpdate()
        {
            if (ending) return;
            if (host == null || !host.HasOverride(AttributeType.Temperature) || host.GetValue(AttributeType.Temperature) < LeastTemperature
                || hostEnemy != null && hostEnemy.IsDead)
            {
                ending = true;
                return;
            }
            Follow();
            if (Time.time < nextSearch) return;
            nextSearch = Time.time + SearchInterval;
            Spread(center, reach, temperature, duration, hostEnemy, done);
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            strength = Mathf.MoveTowards(strength, ending ? 0f : 1f, dt / (ending ? FadeOut : FadeIn));
            if (ending && strength <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            Follow();
            transform.position = center;
            if (glare != null)
            {
                glare.range = reach + 2f;
                glare.intensity = 4f * strength * (0.85f + 0.15f * Mathf.Sin(Time.time * 23f));
            }

            fire.Advance(dt);
            if (!drawer.Begin(center)) return;
            float ground = GlowDrawer.GroundHeight(center, center.y - half.y);
            float grown = strength * (2f - strength);       // it flares up from the object
            float low = Mathf.Clamp01(1.5f - (center.y - half.y - ground) / reach);      // in flight nothing burns on the ground
            fire.DrawHeat(drawer, center, ground, reach * grown, strength * low, false);
            // The ball of fire: a hot glow, tongues behind the object and in front of it
            float size = (half.x + half.y + half.z) / 3f;
            float beat = 1f + 0.06f * Mathf.Sin(Time.time * 9f) + 0.04f * Mathf.Sin(Time.time * 23f);
            Vector3 egg = half * (0.7f + 0.5f * grown);
            drawer.Cover = 0.35f;
            drawer.Halo(center, size * 3.4f * beat * grown, FireAura.Flame, 0.75f * strength, Mathf.Min(ground, center.y - 0.3f));
            drawer.Halo(center, size * 2.1f * beat * grown, FireAura.Yellow, 0.6f * strength, Mathf.Min(ground, center.y - 0.3f));
            fire.DrawFlames(drawer, center, egg, strength, 60, false, 1.45f);
            fire.DrawFlames(drawer, center, egg, strength, 60, true, 1.45f);
            drawer.End(reach + 4f);
        }
    }
}
