using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Items;
using PhysicsThief.Player;
using PhysicsThief.Properties;
using PhysicsThief.UI;

namespace PhysicsThief.Audio
{
    /// <summary>
    /// The sounds of Gino: footsteps, jump, slide, damage, death, eating and healing, copy, paste and discard.
    /// It only listens to the events and the state of the other player scripts, which know nothing about it.
    /// The AudioManager adds it to the player of every scene.
    /// </summary>
    public class PlayerAudio : MonoBehaviour
    {
        private const float MinStepInterval = 0.12f;    // shorter than a step at full speed (0.17 s)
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
        private FirstPersonHandsAction hands;
        private PlayerBodyAnimator legs;

        private float lastHP;
        private float lastHurtTime = -10f;
        private float lastStepTime = -10f;
        private int lastFoot;
        private bool wasWalking;
        private bool wasRising;
        private bool wasSliding;

        // In Start, not in OnEnable: the other components of the player must be ready.
        private void Start()
        {
            player = GetComponent<PlayerController>();
            body = GetComponent<CharacterController>();
            health = GetComponent<HealthComponent>();
            scanner = FindFirstObjectByType<PlayerScanner>();
            hands = FindFirstObjectByType<FirstPersonHandsAction>();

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
                scanner.OnPropertyTrashed += HandleTrashed;
            }
            if (hands != null) hands.OnActionFinished += HandleHandsFinished;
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
                scanner.OnPropertyTrashed -= HandleTrashed;
            }
            if (hands != null) hands.OnActionFinished -= HandleHandsFinished;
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
            UpdateFootsteps(velocity.magnitude);
        }

        /// <summary>A step as soon as Gino starts moving (or lands), then one each time a foot touches the ground.</summary>
        private void UpdateFootsteps(float speed)
        {
            if (legs == null) legs = GetComponent<PlayerBodyAnimator>();   // added by PlayerController.Start
            int foot = legs != null && legs.StepPhase >= 0.5f ? 1 : 0;   // the left foot lands at 0, the right one at 0.5
            bool footLands = foot != lastFoot;
            lastFoot = foot;

            bool walking = body.isGrounded && !player.IsSliding && speed >= MinWalkSpeed;
            bool starting = walking && !wasWalking;
            wasWalking = walking;

            if (!walking || !(starting || footLands) || Time.time < lastStepTime + MinStepInterval) return;
            lastStepTime = Time.time;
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
        private void HandleTrashed() => AudioManager.Play(SfxKeys.Trash);

        private void HandleHandsFinished(FirstPersonHandsAction.ActionType action, int attribute)
        {
            if (action == FirstPersonHandsAction.ActionType.Eat) AudioManager.Play(SfxKeys.Heal);
        }

        /// <summary>Like its icon, the temperature has three sounds: freezing, burning hot, and the normal one in between.</summary>
        private void HandleCopied(AttributeType type)
        {
            if (type == AttributeType.Temperature && scanner.CurrentTarget != null)
            {
                float degrees = scanner.CurrentTarget.GetValue(type);
                if (degrees <= PropertyIcons.ColdMax) { AudioManager.Play(SfxKeys.CopyCold); return; }
                if (degrees >= PropertyIcons.HotMin) { AudioManager.Play(SfxKeys.CopyHot); return; }
            }
            if (AudioManager.Instance != null) AudioManager.Instance.PlayPropertySFX(type, PropertyAudioEvent.Scan);
        }
    }
}
