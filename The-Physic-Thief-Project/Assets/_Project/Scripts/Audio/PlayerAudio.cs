using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Items;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.Audio
{
    /// <summary>
    /// The sounds of Gino: footsteps, jump, slide, damage, death, eating, copy and paste.
    /// It only listens to the events and the state of the other player scripts, which know nothing about it.
    /// The AudioManager adds it to the player of every scene.
    /// </summary>
    public class PlayerAudio : MonoBehaviour
    {
        private const float StepDistance = 2.4f;        // meters walked between two footsteps
        private const float CrouchStepDistance = 1.6f;
        private const float MinWalkSpeed = 0.5f;
        private const float MinJumpSpeed = 4f;          // upward speed that only a jump reaches

        // Poison and heat hurt a little at every frame: without a limit the sound would restart continuously.
        private const float SmallTickThreshold = 1f;    // same as DamageFlashOverlay
        private const float HitInterval = 0.25f;
        private const float TickInterval = 1f;

        private PlayerController player;
        private CharacterController body;
        private HealthComponent health;
        private PlayerScanner scanner;

        private float lastHP;
        private float lastHurtTime = -10f;
        private float walked;
        private bool wasRising;
        private bool wasSliding;

        // In Start, not in OnEnable: the other components of the player must be ready.
        private void Start()
        {
            player = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
            health = GetComponent<HealthComponent>();
            scanner = FindFirstObjectByType<PlayerScanner>();

            player.OnAppleEaten += HandleAppleEaten;
            if (health != null)
            {
                lastHP = health.CurrentHP;
                health.OnHealthChanged += HandleHealthChanged;
                health.OnDied += HandleDied;
            }
            if (scanner != null)
            {
                scanner.OnPropertyCopied += HandleCopied;
                scanner.OnPropertyPasted += HandlePasted;
            }
        }

        private void OnDestroy()
        {
            if (player != null) player.OnAppleEaten -= HandleAppleEaten;
            if (health != null)
            {
                health.OnHealthChanged -= HandleHealthChanged;
                health.OnDied -= HandleDied;
            }
            if (scanner != null)
            {
                scanner.OnPropertyCopied -= HandleCopied;
                scanner.OnPropertyPasted -= HandlePasted;
            }
        }

        // LateUpdate: the PlayerController has already moved the body in this frame.
        private void LateUpdate()
        {
            if (Time.timeScale == 0f || body == null) return;

            Vector3 velocity = body.velocity;

            bool rising = !body.isGrounded && velocity.y > MinJumpSpeed;
            if (rising && !wasRising) AudioManager.Play(SfxKeys.Jump);
            wasRising = rising;

            if (player.IsSliding && !wasSliding) AudioManager.Play(SfxKeys.Slide);
            wasSliding = player.IsSliding;

            velocity.y = 0f;
            float speed = velocity.magnitude;
            if (!body.isGrounded || player.IsSliding) return;
            if (speed < MinWalkSpeed)
            {
                walked = 0f;
                return;
            }

            walked += speed * Time.deltaTime;
            if (walked < (player.IsCrouching ? CrouchStepDistance : StepDistance)) return;
            walked = 0f;
            AudioManager.Play(SfxKeys.Footstep);
        }

        private void HandleHealthChanged(float current, float max)
        {
            float lost = lastHP - current;
            lastHP = current;
            if (lost <= 0f || current <= 0f) return;   // healed, or dead (HandleDied)

            float interval = lost < SmallTickThreshold ? TickInterval : HitInterval;
            if (Time.time < lastHurtTime + interval) return;
            lastHurtTime = Time.time;
            AudioManager.Play(SfxKeys.PlayerHurt);
        }

        private void HandleDied() => AudioManager.Play(SfxKeys.PlayerDeath);
        private void HandleAppleEaten(AppleItem apple) => AudioManager.Play(SfxKeys.Eat);
        private void HandlePasted() => AudioManager.Play(SfxKeys.Paste);

        private void HandleCopied(AttributeType type)
        {
            if (AudioManager.Instance != null) AudioManager.Instance.PlayPropertySFX(type, PropertyAudioEvent.Scan);
        }
    }
}
