using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Enemies;

namespace PhysicsThief.Abilities
{
    /// <summary>The small fire on an enemy that is burning. EnemyBase lights it, and it goes out with him.</summary>
    public class Flames : MonoBehaviour
    {
        private const float FadeTime = 0.3f;

        private static readonly Dictionary<EnemyBase, Flames> lit = new Dictionary<EnemyBase, Flames>();

        private FireAura fire;      // not here: Unity does not allow Random in the initializer of a component
        private GlowDrawer drawer;
        private EnemyBase enemy;
        private Collider body;
        private Vector3 center;
        private Vector3 half;
        private float strength;

        public static void On(EnemyBase enemy)
        {
            if (lit.ContainsKey(enemy)) return;
            var flames = new GameObject("Flames").AddComponent<Flames>();
            lit[enemy] = flames;
            flames.enemy = enemy;
            flames.body = enemy.GetComponentInChildren<Collider>();
            flames.center = Blast.Middle(enemy);
            flames.half = Vector3.Max(Vector3.one * 0.25f, flames.body != null ? flames.body.bounds.extents : Vector3.one * 0.5f) * 1.05f;
            flames.drawer = new GlowDrawer("Flames light");
            flames.fire = new FireAura();
        }

        private void OnDestroy()
        {
            lit.Remove(enemy);
            drawer?.Destroy();
        }

        private void LateUpdate()
        {
            bool burning = enemy != null && enemy.IsBurning;
            strength = Mathf.MoveTowards(strength, burning ? 1f : 0f, Time.deltaTime / FadeTime);
            if (!burning && strength <= 0f)
            {
                Destroy(gameObject);
                return;
            }
            if (enemy != null) center = body != null && body.enabled ? body.bounds.center : enemy.transform.position;
            fire.Advance(Time.deltaTime);
            if (!drawer.Begin(center)) return;
            fire.DrawFlames(drawer, center, half, 0.9f * strength, 20, false, 1.25f);
            fire.DrawFlames(drawer, center, half, 0.9f * strength, 20, true, 1.25f);
            drawer.End(6f);
        }
    }
}
