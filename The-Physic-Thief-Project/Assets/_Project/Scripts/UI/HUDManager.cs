using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using PhysicsThief.Core;
using PhysicsThief.Items;
using PhysicsThief.Player;
using PhysicsThief.Properties;

namespace PhysicsThief.UI
{
    /// <summary>
    /// HUD view: health bar, briefcase slots, scanner panel, crosshair and short messages.
    /// It subscribes to events (health, briefcase, scanner): nobody calls the HUD directly.
    /// Data sources can be assigned in the Inspector OR from code with Bind(...) (e.g. when the player spawns).
    /// Fields marked "Optional" can be left empty.
    /// </summary>
    public class HUDManager : MonoBehaviour
    {
        private const float ScannerRefreshInterval = 0.1f;
        private static readonly Color LockedTextColor = new Color(0.47f, 0.53f, 0.63f, 1f);

        [Header("Data sources")]
        [SerializeField] private HealthComponent playerHealth;
        [SerializeField] private BriefcaseInventory inventory;
        [SerializeField] private PlayerScanner scanner;
        [Tooltip("Optional: the E-key interactor (prompt under the crosshair and interaction messages).")]
        [SerializeField] private PlayerInteractor interactor;

        [Header("Health")]
        [SerializeField] private Slider healthBar;
        [Tooltip("Optional: a second slider BEHIND the main one. It drains slowly after damage (the 'ghost' bar).")]
        [SerializeField] private Slider healthTrailBar;
        [SerializeField] private TMP_Text healthLabel;
        [SerializeField] private Color healthHighColor = new Color(0.30f, 0.85f, 0.40f, 1f);
        [SerializeField] private Color healthMidColor = new Color(0.98f, 0.80f, 0.20f, 1f);
        [SerializeField] private Color healthLowColor = new Color(0.92f, 0.25f, 0.25f, 1f);
        [Tooltip("How fast the main bar follows the real value.")]
        [SerializeField] private float healthBarSpeed = 8f;
        [Tooltip("Seconds before the ghost bar starts draining after damage.")]
        [SerializeField] private float trailDelay = 0.5f;
        [Tooltip("Ghost bar drain speed, as a fraction of max health per second.")]
        [SerializeField] private float trailDrainSpeed = 0.35f;

        [Header("Briefcase")]
        [SerializeField] private BriefcaseSlotView[] slotViews;
        [Tooltip("Five icons in this order: Mass, Velocity, Temperature, Magnetism, Hardness. Optional.")]
        [SerializeField] private Sprite[] attributeIcons;
        [Tooltip("Five colors in the same order. If empty, a default palette is used.")]
        [SerializeField] private Color[] attributeColors;

        [Header("Scanner")]
        [SerializeField] private GameObject scannerPanel;
        [SerializeField] private TMP_Text scannerTitle;
        [SerializeField] private TMP_Text scannerBody;
        [Tooltip("Optional: tinted while an object is being scanned.")]
        [SerializeField] private Image crosshair;
        [SerializeField] private Color crosshairIdleColor = new Color(1f, 1f, 1f, 0.6f);
        [SerializeField] private Color crosshairScanColor = new Color(0.13f, 0.83f, 0.93f, 1f);

        [Header("Messages")]
        [SerializeField] private TMP_Text messageLabel;
        [Tooltip("Optional: add a CanvasGroup to the message object to get a fade in/out.")]
        [SerializeField] private CanvasGroup messageGroup;
        [SerializeField] private float messageDuration = 2f;
        [SerializeField] private float messageFadeTime = 0.25f;

        [Header("Interaction prompt")]
        [Tooltip("Optional: stays visible while the player aims at something usable with E (e.g. 'E — Eat apple (+25 HP)').")]
        [SerializeField] private TMP_Text promptLabel;

        private Coroutine messageRoutine;
        private PhysicalObject shownTarget;
        private Image healthFill;
        private bool healthInitialized;
        private float maxHealth = 1f;
        private float targetHealth;
        private float shownHealth;
        private float trailHealth;
        private float timeSinceDamage;
        private float scannerRefreshTimer;
        private bool overlayShowsCooldown;   // keeps refreshing until the last copy cooldown on the panel is gone

        private void OnEnable()
        {
            healthFill = healthBar != null && healthBar.fillRect != null ? healthBar.fillRect.GetComponent<Image>() : null;
            Subscribe();
            RefreshAll();
            PowerUpItem.PickupMessage += ShowMessage;   // static: power-ups are not bound to a player
        }

        private void OnDisable()
        {
            Unsubscribe();
            PowerUpItem.PickupMessage -= ShowMessage;
        }

        /// <summary>Connects the HUD to a player (call it when the player is created). The interactor is optional.</summary>
        public void Bind(HealthComponent health, BriefcaseInventory briefcase, PlayerScanner playerScanner,
            PlayerInteractor playerInteractor = null)
        {
            Unsubscribe();
            playerHealth = health;
            inventory = briefcase;
            scanner = playerScanner;
            interactor = playerInteractor;

            if (isActiveAndEnabled)
            {
                Subscribe();
                RefreshAll();
            }
        }

        private void Subscribe()
        {
            if (playerHealth != null) playerHealth.OnHealthChanged += UpdateHealthBar;
            if (inventory != null) inventory.Changed += RefreshSlots;
            if (scanner != null)
            {
                scanner.OnTargetChanged += HandleTargetChanged;
                scanner.OnMessage += ShowMessage;
                scanner.OnPropertyCopied += HandlePropertyCopied;
            }
            if (interactor != null)
            {
                interactor.OnPromptChanged += ShowPrompt;
                interactor.OnMessage += ShowMessage;
                ShowPrompt(interactor.CurrentPrompt);   // the interactor only reports changes: show what is aimed at now
            }
        }

        private void Unsubscribe()
        {
            if (playerHealth != null) playerHealth.OnHealthChanged -= UpdateHealthBar;
            if (inventory != null) inventory.Changed -= RefreshSlots;
            if (scanner != null)
            {
                scanner.OnTargetChanged -= HandleTargetChanged;
                scanner.OnMessage -= ShowMessage;
                scanner.OnPropertyCopied -= HandlePropertyCopied;
            }
            if (interactor != null)
            {
                interactor.OnPromptChanged -= ShowPrompt;
                interactor.OnMessage -= ShowMessage;
            }
            ShowPrompt(null);
            if (shownTarget != null) shownTarget.OnPropertyValueChanged -= HandleTargetValueChanged;
            shownTarget = null;
        }

        private void RefreshAll()
        {
            healthInitialized = false;   // snap the bar to the current value instead of animating from zero
            if (playerHealth != null) UpdateHealthBar(playerHealth.CurrentHP, playerHealth.MaxHP);
            RefreshSlots();
            HideScannerOverlay();
            if (crosshair != null) crosshair.color = crosshairIdleColor;
        }

        private void Update()
        {
            // Unscaled time: the HUD keeps animating while the game is paused.
            float dt = Time.unscaledDeltaTime;
            AnimateHealth(dt);
            RefreshScannerTimers(dt);
        }

        // ---------- health ----------

        public void UpdateHealthBar(float current, float max)
        {
            if (!healthInitialized)
            {
                shownHealth = current;
                trailHealth = current;
                healthInitialized = true;
            }

            if (current < targetHealth) timeSinceDamage = 0f;      // took damage: restart the ghost-bar delay
            if (current > trailHealth) trailHealth = current;      // healed: the ghost bar never stays behind

            targetHealth = current;
            maxHealth = Mathf.Max(1f, max);

            healthBar.maxValue = maxHealth;
            if (healthTrailBar != null) healthTrailBar.maxValue = maxHealth;
            if (healthLabel != null) healthLabel.text = Mathf.CeilToInt(current) + " / " + Mathf.CeilToInt(max);
        }

        private void AnimateHealth(float dt)
        {
            if (!healthInitialized) return;

            shownHealth = Mathf.Lerp(shownHealth, targetHealth, 1f - Mathf.Exp(-healthBarSpeed * dt));
            healthBar.value = shownHealth;

            if (healthFill != null) healthFill.color = EvaluateHealthColor(shownHealth / maxHealth);

            if (healthTrailBar != null)
            {
                timeSinceDamage += dt;
                if (timeSinceDamage > trailDelay && trailHealth > shownHealth)
                {
                    trailHealth = Mathf.Max(shownHealth, trailHealth - trailDrainSpeed * maxHealth * dt);
                }
                healthTrailBar.value = trailHealth;
            }
        }

        /// <summary>Green when healthy, yellow around half, red when low.</summary>
        private Color EvaluateHealthColor(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return t < 0.5f
                ? Color.Lerp(healthLowColor, healthMidColor, t * 2f)
                : Color.Lerp(healthMidColor, healthHighColor, (t - 0.5f) * 2f);
        }

        // ---------- briefcase ----------

        public void RefreshSlots()
        {
            if (inventory == null) return;

            BriefcaseModel model = inventory.Model;

            // The next paste uses the selected slots, or the active slot if none is selected.
            bool anySelected = false;
            for (int i = 0; i < slotViews.Length; i++)
            {
                if (model.IsSelected(i)) anySelected = true;
            }

            for (int i = 0; i < slotViews.Length; i++)
            {
                PropertyValue? content = model.GetSlot(i);
                AttributeType type = content.HasValue ? content.Value.type : AttributeType.Mass;
                Sprite icon = content.HasValue ? IconFor(type) : null;

                bool pasteTarget = model.IsSelected(i)
                    || (!anySelected && i == model.ActiveSlotIndex && content.HasValue);

                slotViews[i].Render(i, content, icon, GetAttributeColor(type),
                    model.IsSlotUnlocked(i), i == model.ActiveSlotIndex, pasteTarget);
            }
        }

        private Sprite IconFor(AttributeType type)
        {
            int index = (int)type;
            return attributeIcons != null && index < attributeIcons.Length ? attributeIcons[index] : null;
        }

        /// <summary>Color of an attribute (Inspector palette if complete, otherwise the default one).</summary>
        public Color GetAttributeColor(AttributeType type)
        {
            int index = (int)type;
            return attributeColors != null && index < attributeColors.Length ? attributeColors[index] : AttributePalette.Get(type);
        }

        // ---------- scanner ----------

        private void HandleTargetChanged(PhysicalObject target)
        {
            if (shownTarget != null) shownTarget.OnPropertyValueChanged -= HandleTargetValueChanged;
            shownTarget = target;

            if (crosshair != null) crosshair.color = target != null ? crosshairScanColor : crosshairIdleColor;

            if (target == null)
            {
                HideScannerOverlay();
                return;
            }
            target.OnPropertyValueChanged += HandleTargetValueChanged;
            ShowScannerOverlay(target);
        }

        /// <summary>A value of the scanned object changed (pasted or expired): update the panel.</summary>
        private void HandleTargetValueChanged(AttributeType type, float value)
        {
            if (shownTarget != null) ShowScannerOverlay(shownTarget);
        }

        /// <summary>An attribute was just copied: show its copy cooldown on the panel at once.</summary>
        private void HandlePropertyCopied(AttributeType type)
        {
            if (shownTarget != null) ShowScannerOverlay(shownTarget);
        }

        /// <summary>
        /// While a pasted property or a copy cooldown is active, or the object has a live speed (a moving enemy),
        /// refresh the panel a few times per second so that the countdowns and the speed are up to date.
        /// </summary>
        private void RefreshScannerTimers(float dt)
        {
            if (shownTarget == null) return;

            scannerRefreshTimer -= dt;
            if (scannerRefreshTimer > 0f) return;
            scannerRefreshTimer = ScannerRefreshInterval;

            if (shownTarget.LiveVelocity != null || overlayShowsCooldown)
            {
                ShowScannerOverlay(shownTarget);
                return;
            }

            foreach (AttributeType type in Enum.GetValues(typeof(AttributeType)))
            {
                if (shownTarget.HasOverride(type))
                {
                    ShowScannerOverlay(shownTarget);
                    return;
                }
            }
        }

        /// <summary>
        /// Lists the five attributes (key number, name, value). A temporarily modified attribute is highlighted
        /// and shows its original value and remaining seconds; locked attributes are greyed out. An attribute on copy
        /// cooldown has a greyed label and the seconds left before it can be copied again ("wait 3.2s").
        /// </summary>
        public void ShowScannerOverlay(PhysicalObject target)
        {
            scannerPanel.SetActive(true);
            scannerTitle.text = target.DisplayName;
            overlayShowsCooldown = false;

            var sb = new StringBuilder();
            foreach (AttributeType type in Enum.GetValues(typeof(AttributeType)))
            {
                bool locked = inventory != null && !inventory.Model.IsAttributeUnlocked(type);
                float cooldown = target.GetCopyCooldown(type);
                bool coolingDown = cooldown > 0f;
                if (coolingDown) overlayShowsCooldown = true;

                Color labelColor = locked || coolingDown ? LockedTextColor : GetAttributeColor(type);
                string value = PropertyValue.Format(type, target.GetValue(type));

                sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(labelColor)).Append('>')
                  .Append((int)type + 1).Append("  ").Append(type.ToString().ToUpperInvariant()).Append("</color>");
                sb.Append("<pos=42%>");

                if (target.HasOverride(type))
                {
                    string seconds = target.GetRemainingTime(type).ToString("0.0", CultureInfo.InvariantCulture);
                    sb.Append("<color=#FACC15>").Append(value).Append("</color>")
                      .Append("  <color=#94A3B8>(").Append(PropertyValue.Format(type, target.GetBaseValue(type)))
                      .Append(")  ").Append(seconds).Append("s</color>");
                }
                else if (locked)
                {
                    sb.Append("<color=#").Append(ColorUtility.ToHtmlStringRGB(LockedTextColor)).Append('>').Append(value).Append("</color>");
                }
                else
                {
                    sb.Append(value);
                }

                if (coolingDown)
                {
                    sb.Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(LockedTextColor)).Append(">wait ")
                      .Append(cooldown.ToString("0.0", CultureInfo.InvariantCulture)).Append("s</color>");
                }
                sb.AppendLine();
            }
            scannerBody.text = sb.ToString();
        }

        public void HideScannerOverlay()
        {
            if (scannerPanel != null) scannerPanel.SetActive(false);
        }

        // ---------- interaction prompt ----------

        /// <summary>Shows the E prompt under the crosshair; null or empty hides it.</summary>
        public void ShowPrompt(string text)
        {
            if (promptLabel == null) return;

            // Toggle the component, not the GameObject: this also runs from OnDisable while the canvas is being deactivated.
            bool show = !string.IsNullOrEmpty(text);
            promptLabel.text = show ? text : string.Empty;
            promptLabel.enabled = show;
        }

        // ---------- messages ----------

        /// <summary>Short message (invalid actions, prompts). Fades out after messageDuration seconds.</summary>
        public void ShowMessage(string text)
        {
            if (messageLabel == null) return;
            if (messageRoutine != null) StopCoroutine(messageRoutine);
            messageRoutine = StartCoroutine(MessageRoutine(text));
        }

        /// <summary>Turns the result of a copy attempt into a message (nothing if it succeeded).</summary>
        public void ShowCopyResult(CopyResult result)
        {
            string message = result.ToMessage();
            if (message != null) ShowMessage(message);
        }

        private IEnumerator MessageRoutine(string text)
        {
            messageLabel.text = text;
            yield return FadeMessage(0f, 1f);
            yield return new WaitForSecondsRealtime(messageDuration);
            yield return FadeMessage(1f, 0f);
            messageLabel.text = string.Empty;
            messageRoutine = null;
        }

        private IEnumerator FadeMessage(float from, float to)
        {
            if (messageGroup == null) yield break;

            for (float t = 0f; t < messageFadeTime; t += Time.unscaledDeltaTime)
            {
                messageGroup.alpha = Mathf.Lerp(from, to, t / messageFadeTime);
                yield return null;
            }
            messageGroup.alpha = to;
        }
    }
}
