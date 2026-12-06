#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using PhysicsThief.Core;
using PhysicsThief.Enemies;

namespace PhysicsThief.UI
{
    /// <summary>
    /// DEBUG ONLY (Editor and development builds): on-screen button + K key to drop every living boss to 30% HP.
    /// Spawns itself automatically, so it does not need to be placed in any scene.
    /// Damage goes through HealthComponent.TakeDamage, so health bars and phase changes react as in a real fight.
    /// </summary>
    public class BossDebugButton : MonoBehaviour
    {
        private const float TargetPercentage = 0.3f;
        private const float RefreshInterval = 0.5f;

        private BossBase[] bosses = new BossBase[0];
        private float nextRefreshTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            GameObject go = new GameObject("[Debug] Boss HP Button");
            go.AddComponent<BossDebugButton>();
            DontDestroyOnLoad(go);
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextRefreshTime)
            {
                bosses = FindObjectsByType<BossBase>(FindObjectsSortMode.None);
                nextRefreshTime = Time.unscaledTime + RefreshInterval;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb[Key.K].wasPressedThisFrame) SetBossesToTargetHealth();
        }

        private void OnGUI()
        {
            if (!HasLivingBoss()) return;

            Rect rect = new Rect(Screen.width - 210f, 10f, 200f, 32f);
            if (GUI.Button(rect, "DEBUG: Boss HP → 30% (K)")) SetBossesToTargetHealth();
        }

        private bool HasLivingBoss()
        {
            foreach (BossBase boss in bosses)
                if (boss != null && !boss.IsDead) return true;
            return false;
        }

        private void SetBossesToTargetHealth()
        {
            foreach (BossBase boss in bosses)
            {
                if (boss == null || boss.IsDead) continue;

                HealthComponent health = boss.GetComponent<HealthComponent>();
                if (health == null || health.IsDead) continue;

                float target = health.MaxHP * TargetPercentage;
                if (health.CurrentHP > target)
                {
                    health.TakeDamage(health.CurrentHP - target);
                    Debug.Log($"[Debug] {boss.name} HP set to {target:0.#}/{health.MaxHP:0.#}");
                }
            }
        }
    }
}
#endif
