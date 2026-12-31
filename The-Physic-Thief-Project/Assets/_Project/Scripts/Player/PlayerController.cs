using PhysicsThief.Items;
using PhysicsThief.Core;
using PhysicsThief.UI;
using System.Collections;
using UnityEngine;

namespace PhysicsThief.Player
{
    /// <summary>
    /// Gino: first-person movement, jumping, melee attack, eating apples, respawning.
    /// Does not handle scanning (PlayerScanner) or inventory (BriefcaseInventory).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour, IDamageable
    {

        [Header("Movement")]
        [SerializeField] private float moveSpeed = 5f;
        [SerializeField] private float jumpForce = 6f;
        [SerializeField] private float lookSensitivity = 0.1f;

        [Header("Fight")]
        [SerializeField] private float meleeDamage = 10f;
        [SerializeField] private float meleeRange = 2f;
        [SerializeField] private LayerMask meleeLayers;

        [Header("Sources")]
        [SerializeField] private HealthComponent healthComp;
        [SerializeField] private PlayerScanner scanner;
        [SerializeField] private BriefcaseInventory briefcase;
        [SerializeField] private PlayerInputHandler input;
        [SerializeField] private Transform cameraRoot;
        private CharacterController controller;
        private Vector3 playerVelocity;
        private bool groundedPlayer;

        [Header("Movement")]
        public float walkSpeed = 5.0f;
        public float sprintSpeed = 9.0f;
        public float slideSpeed = 12.0f;
        public float crouchSpeed = 2.5f;

        public float jumpHeight = 1.2f;
        public float gravityValue = -29.43f;
        public float mouseSensitivity = 2.0f;

        private float currentSpeed;

        // Being thrown back (see Knockback): fades out by itself, and meanwhile walking counts less.
        private const float KnockbackFade = 16f;        // m/s lost every second
        private const float FullControlBelow = 4f;      // from this speed down the player is taking back control
        private Vector3 knockbackVelocity;

        [Header("First Person Camera")]
        [Tooltip("Anchor for the eye position. Drag in the head bone (e.g. mixamorig:Head), or create an empty object under the head, between the eyes. Leave empty to use the height / forward values below.")]
        public Transform eyeAnchor;

        [Tooltip("Offset from the anchor (character local space: X left/right, Y up/down, Z front/back).")]
        public Vector3 eyeAnchorOffset = Vector3.zero;

        [Tooltip("Used when eyeAnchor is not set: camera height above the feet. Can be changed in the Inspector at runtime.")]
        public float cameraHeight = 1.43f;

        [Tooltip("Used when eyeAnchor is not set: forward offset of the camera.")]
        public float cameraForwardOffset = 0.15f;

        [Tooltip("Models that block the view (head, hair...). They only cast shadows and the player does not see them.")]
        public Renderer[] hideFromFirstPerson;

        [Header("Look Up / Down")]
        [Tooltip("Maximum angle when looking up.")]
        public float maxLookUp = 85f;

        [Tooltip("Maximum angle when looking down. If too large, you see inside the body through the collar.")]
        public float maxLookDown = 70f;

        [Tooltip("How far the eyes move forward when looking all the way down (like bending the neck), so you see the chest and feet instead of the inside of the collar.")]
        public float lookDownForwardShift = 0.25f;

        [Tooltip("How far the eyes move down when looking all the way down.")]
        public float lookDownDropShift = 0.05f;

        private Transform cameraTransform;
        private float verticalRotation;
        private float normalCameraHeight;

        // False while the game is paused, the death screen is up, or a menu has focus (see SetInputEnabled).
        private bool inputEnabled = true;

        // The mouse is ignored for a moment when the level starts or gameplay resumes: the movement made to press Play or
        // close a menu (and the jump of the cursor when it gets locked) would otherwise turn the view to the ground.
        private const float LookDelayAtStart = 0.5f;
        private const float LookDelayAfterMenu = 0.1f;
        private const float MaxLookDelayStep = 0.05f;   // a long loading frame must not use up the whole delay
        private float lookDelay = LookDelayAtStart;
        private bool gameplayStarted;

        private const float GroundStickVelocity = -2f;
        private const float CoyoteTime = 0.12f;
        private float coyoteTimer;

        [Header("View Control (for scripted actions)")]
        [Tooltip("When true the view cannot be rotated.")]
        public bool lookLocked;

        [HideInInspector] public float pitchOverrideWeight;   // 0 = normal view, 1 = use pitchOverride
        [HideInInspector] public float pitchOverride;
        [HideInInspector] public float actionForwardShift = 0.03f;

        [Header("Crouch and Slide")]
        public float slideDuration = 0.75f;
        public float slideHeight = 1.0f;

        private bool isSliding;
        private bool isCrouching;
        private float slideTimer;
        private Vector3 slideDirection;
        private float normalHeight;
        private float feetHeight;   // bottom of the capsule: it must not move when the height changes

        /// <summary>Read by PlayerBodyAnimator.</summary>
        public bool IsSliding => isSliding;
        public bool IsCrouching => isCrouching;

        /// <summary>Fired when an apple has really been eaten. FirstPersonHandsAction plays the eating animation from it.</summary>
        public event System.Action<AppleItem> OnAppleEaten;

        void Start()
        {
            controller = GetComponent<CharacterController>();
            if (healthComp == null) healthComp = GetComponent<HealthComponent>();

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                Debug.LogError(
                    "No active camera tagged MainCamera found: check the Main Camera.",
                    this
                );

                enabled = false;
                return;
            }

            cameraTransform = mainCamera.transform;

            // The camera follows the character when it moves and turns left / right.
            cameraTransform.SetParent(transform, false);
            cameraTransform.localPosition =
                new Vector3(0f, cameraHeight, cameraForwardOffset);
            cameraTransform.localRotation = Quaternion.identity;

            mainCamera.nearClipPlane = 0.03f;

            normalHeight = controller.height;
            feetHeight = controller.center.y - controller.height * 0.5f;

            // Run, crouch and jump animation of the body.
            if (GetComponent<PlayerBodyAnimator>() == null) gameObject.AddComponent<PlayerBodyAnimator>();
            normalCameraHeight = cameraHeight;

            // Hide the models that block the first-person view, but keep their shadows.
            if (hideFromFirstPerson != null)
            {
                foreach (Renderer r in hideFromFirstPerson)
                {
                    if (r != null)
                    {
                        r.shadowCastingMode =
                            UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    }
                }
            }

            Cursor.lockState = CursorLockMode.Locked;
        }

        void Update()
        {
            if (!inputEnabled)
            {
                // Paused / dead / in a menu: no look, no walking. Gravity still settles the body.
                SettleWithoutInput();
                return;
            }

            // Vertical mouse movement rotates only the camera.
            // UISettings.MouseSensitivity is the multiplier chosen in the Options panel (1.0 = the default feel).
            float sensitivity = mouseSensitivity * UISettings.MouseSensitivity;
            bool ignoreMouse = lookLocked || lookDelay > 0f;
            if (lookDelay > 0f) lookDelay -= Mathf.Min(Time.unscaledDeltaTime, MaxLookDelayStep);
            else gameplayStarted = true;

            float mouseX = ignoreMouse ? 0f : Input.GetAxis("Mouse X") * sensitivity;
            float mouseY = ignoreMouse ? 0f : Input.GetAxis("Mouse Y") * sensitivity;

            verticalRotation -= mouseY;
            verticalRotation = Mathf.Clamp(verticalRotation, -maxLookUp, maxLookDown);
            // The final camera angle is set in LateUpdate (an action can temporarily override it).

            // Horizontal mouse movement rotates the whole character.
            transform.Rotate(Vector3.up * mouseX);

            groundedPlayer = controller.isGrounded;

            // A small constant push keeps the capsule touching the ground. With 0 the per-frame fall can be smaller
            // than CharacterController.minMoveDistance at high frame rates, and isGrounded starts flickering.
            if (groundedPlayer && playerVelocity.y < 0f)
            {
                playerVelocity.y = GroundStickVelocity;
            }

            // Short grace window: a jump still works if the ground contact is lost for a few frames (slopes, edges).
            if (groundedPlayer) coyoteTimer = CoyoteTime;
            else coyoteTimer -= Time.deltaTime;

            if (currentSpeed.Equals(sprintSpeed)
                && Input.GetKeyDown(KeyCode.C)
                && groundedPlayer
                && !isSliding)
            {
                StartCoroutine(StartSlide());
            }

            Vector3 move = Vector3.zero;

            if (isSliding)
            {
                slideTimer -= Time.deltaTime;

                currentSpeed = Mathf.Lerp(
                    slideSpeed,
                    walkSpeed,
                    slideTimer / slideDuration
                );

                move = slideDirection;

                if (slideTimer <= 0f)
                {
                    EndSlide();
                }
            }
            else
            {
                if (Input.GetKey(KeyCode.C))
                {
                    isCrouching = true;
                    SetCapsuleHeight(slideHeight);
                    currentSpeed = crouchSpeed;
                }
                else if (isCrouching && CanStandUp())
                {
                    isCrouching = false;
                    SetCapsuleHeight(normalHeight);
                }

                if (!isCrouching)
                {
                    currentSpeed = Input.GetKey(KeyCode.LeftShift)
                        ? sprintSpeed
                        : walkSpeed;
                }

                float moveX = Input.GetAxis("Horizontal");
                float moveZ = Input.GetAxis("Vertical");

                // Clamped: walking diagonally must not be faster than walking straight (it also stretched the jumps).
                move = Vector3.ClampMagnitude(transform.right * moveX + transform.forward * moveZ, 1f);
            }

            if (Input.GetButtonDown("Jump")
                && coyoteTimer > 0f
                && !isSliding)
            {
                // Assigned, not added: the jump height does not depend on the current fall speed.
                playerVelocity.y =
                    Mathf.Sqrt(jumpHeight * -3.0f * gravityValue);
                coyoteTimer = 0f;
            }

            playerVelocity.y += gravityValue * Time.deltaTime;

            float control = 1f - Mathf.Clamp01(knockbackVelocity.magnitude / FullControlBelow);

            // One single Move per frame: isGrounded reports the last call, so walking and falling go together.
            controller.Move((move * currentSpeed * control + knockbackVelocity + playerVelocity) * Time.deltaTime);
            FadeKnockback();
        }

        void LateUpdate()
        {
            // Final camera pitch: normally the mouse's verticalRotation, blended toward pitchOverride during an action.
            float effectivePitch = Mathf.Lerp(verticalRotation, pitchOverride, pitchOverrideWeight);
            cameraTransform.localRotation = Quaternion.Euler(effectivePitch, 0f, 0f);

            if (eyeAnchor != null)
            {
                // The camera follows the eye anchor (it moves with the animation, so a crouch animation lowers the camera too).
                Vector3 anchorLocal =
                    transform.InverseTransformPoint(eyeAnchor.position);

                // When looking down, move the eyes forward and down, like bending the neck.
                float lookDown01 = maxLookDown > 0f
                    ? Mathf.Clamp01(effectivePitch / maxLookDown)
                    : 0f;
                float bend = Mathf.Sin(lookDown01 * Mathf.PI * 0.5f);
                float forwardShift = Mathf.Lerp(lookDownForwardShift, actionForwardShift, pitchOverrideWeight);
                Vector3 neckBend = new Vector3(
                    0f,
                    -lookDownDropShift * bend,
                    forwardShift * bend
                );

                cameraTransform.localPosition = anchorLocal + eyeAnchorOffset + neckBend;
                return;
            }

            // Lower the camera while crouching and sliding.
            float heightDifference = normalHeight - controller.height;
            float targetHeight = cameraHeight - heightDifference;

            cameraTransform.localPosition =
                new Vector3(0f, targetHeight, cameraForwardOffset);
        }

        private IEnumerator StartSlide()
        {
            isSliding = true;
            slideTimer = slideDuration;
            SetCapsuleHeight(slideHeight);

            float moveX = Input.GetAxis("Horizontal");
            float moveZ = Input.GetAxis("Vertical");

            slideDirection =
                transform.right * moveX + transform.forward * moveZ;

            if (slideDirection == Vector3.zero)
            {
                slideDirection = transform.forward;
            }

            slideDirection.Normalize();

            yield return new WaitForSeconds(slideDuration);

            if (Input.GetKey(KeyCode.C))
            {
                isSliding = false;
                isCrouching = true;
            }
            else
            {
                EndSlide();
            }
        }

        /// <summary>
        /// Changes the capsule from the top: the feet stay on the ground.
        /// (Changing only the height shrinks it from both ends, and the body sank half a meter into the ground.)
        /// </summary>
        private void SetCapsuleHeight(float height)
        {
            Vector3 center = controller.center;
            center.y = feetHeight + height * 0.5f;
            controller.height = height;
            controller.center = center;
        }

        /// <summary>False while something low is above the head: Gino stays crouched instead of going through it.</summary>
        private bool CanStandUp()
        {
            float radius = controller.radius * 0.9f;
            Vector3 origin = transform.position + Vector3.up * (feetHeight + controller.height - radius);
            foreach (RaycastHit hit in Physics.SphereCastAll(origin, radius, Vector3.up, normalHeight - controller.height,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                // distance 0 = already touching at the start (ground, walls beside the player): not a ceiling
                if (hit.distance > 0f && !hit.collider.transform.IsChildOf(transform)) return false;
            }
            return true;
        }

        private void EndSlide()
        {
            isSliding = false;
            isCrouching = false;
            SetCapsuleHeight(normalHeight);
        }

        /// <summary>TODO: Sign up for input events and healthComp.OnDied.</summary>
        private void OnEnable() { }

        /// <summary>TODO: unsubscribe from the same events.</summary>
        private void OnDisable() { }
        public void Jump() { }

        /// <summary>TODO: Perform a raycast/overlap in front of the player and apply `meleeDamage` to any `IDamageable` objects.</summary>
        public void MeleeAttack() { }

        /// <summary>
        /// Eats an apple (GDD 3.6 and 4.2): heals through the HealthComponent, which caps the value at MaxHP.
        /// Refused while dead, at full health, or while gameplay input is off (pause, death screen, menus).
        /// Only decides and heals: the apple removes itself when the result is Eaten (AppleItem.Collect).
        /// </summary>
        public AppleEatResult EatApple(AppleItem apple, out float healedAmount)
        {
            healedAmount = 0f;
            if (healthComp == null) healthComp = GetComponent<HealthComponent>();
            if (healthComp == null) return AppleEatResult.NoHealthComponent;
            if (apple == null) return AppleEatResult.AppleUnavailable;

            bool gameplayActive = inputEnabled && Time.timeScale > 0f;
            AppleEatResult result = AppleEatRules.Evaluate(apple.IsAvailable, gameplayActive,
                healthComp.IsDead, healthComp.CurrentHP, healthComp.MaxHP);
            if (result != AppleEatResult.Eaten) return result;

            float before = healthComp.CurrentHP;
            healthComp.Heal(apple.HealAmount);   // fires OnHealthChanged: the HUD health bar updates from that event
            healedAmount = healthComp.CurrentHP - before;
            OnAppleEaten?.Invoke(apple);
            return result;
        }

        /// <summary>Teleports Gino to a checkpoint and restores his health.</summary>
        public void Respawn(Vector3 checkpointPosition)
        {
            if (controller == null) controller = GetComponent<CharacterController>();

            // A CharacterController overwrites transform.position while it is enabled: switch it off for the teleport.
            controller.enabled = false;
            transform.position = checkpointPosition;
            controller.enabled = true;

            playerVelocity = Vector3.zero;
            knockbackVelocity = Vector3.zero;
            if (isSliding || isCrouching) EndSlide();
            if (healthComp != null) healthComp.ResetHealth();
        }

        /// <summary>
        /// Turns the view a little on top of the mouse (the scanner following a bird). Degrees; positive pitch looks down.
        /// </summary>
        public void NudgeView(float yawDegrees, float pitchDegrees)
        {
            if (!inputEnabled || lookLocked) return;

            transform.Rotate(Vector3.up * yawDegrees);
            verticalRotation = Mathf.Clamp(verticalRotation + pitchDegrees, -maxLookUp, maxLookDown);
        }

        /// <summary>
        /// Blocks look and movement input (pause, death screen, menus). HUDTestIntegration calls it on every game-state change:
        /// the look code reads the mouse without Time.deltaTime, so without this the camera would keep turning while paused.
        /// </summary>
        public void SetInputEnabled(bool acceptInput)
        {
            if (acceptInput && !inputEnabled) lookDelay = gameplayStarted ? LookDelayAfterMenu : LookDelayAtStart;
            inputEnabled = acceptInput;
        }

        private void SettleWithoutInput()
        {
            groundedPlayer = controller.isGrounded;
            if (groundedPlayer && playerVelocity.y < 0f) playerVelocity.y = 0f;

            playerVelocity.y += gravityValue * Time.deltaTime;
            controller.Move((knockbackVelocity + playerVelocity) * Time.deltaTime);
            FadeKnockback();
        }

        /// <summary>Throws Gino back (the toy car running into him). The horizontal part fades out in about half a second.</summary>
        public void Knockback(Vector3 velocity)
        {
            knockbackVelocity = new Vector3(velocity.x, 0f, velocity.z);
            playerVelocity.y = velocity.y;
            coyoteTimer = 0f;   // no jump while he is being thrown
        }

        private void FadeKnockback()
        {
            knockbackVelocity = Vector3.MoveTowards(knockbackVelocity, Vector3.zero, KnockbackFade * Time.deltaTime);
        }

        /// <summary>TODO: Disable input, play the death TTS voice line, and notify the `GameManager`.</summary>
        private void OnDeath() { }
        public void TakeDamage(float amount)
        {
            if (healthComp != null) healthComp.TakeDamage(amount);
        }
    }
}