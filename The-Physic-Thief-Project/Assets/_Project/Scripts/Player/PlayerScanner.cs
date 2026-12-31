using System;
using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Core;
using PhysicsThief.Abilities;
using PhysicsThief.Properties;

namespace PhysicsThief.Player
{
    /// <summary>
    /// Briefcase scanner (GDD 3.1). Hold right click to scan; while scanning, keys 1-5 copy the attribute of the
    /// aimed object into the first free slot; without scanning, keys 1-5 select slots; left click pastes the selected ones.
    /// X opens the briefcase to discard something (BriefcaseDiscard): meanwhile the scanner does nothing.
    /// After a copy, the same attribute of the same object is on cooldown for a few seconds (its other attributes are not),
    /// so one scan cannot fill several slots with the same value, e.g. the campfire's Temperature.
    /// When the selected slots include Velocity, pasting becomes "hold and release": hold the left click on the
    /// object, aim at where it should go, release to launch it there. It talks to the HUD only through events.
    /// A paste empties the slots at once, but it acts on the object when its light gets there (see PasteVisual).
    /// </summary>
    public class PlayerScanner : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform rayOrigin;
        [SerializeField] private BriefcaseInventory inventory;
        [SerializeField] private PlayerInputHandler input;

        [Header("Scanning")]
        [SerializeField] private float rayDistance = 15f;
        [SerializeField] private LayerMask scanLayer = ~0;

        [Header("Copy cooldown")]
        [Tooltip("Seconds before the same attribute can be copied again from the same object. Its other attributes " +
                 "stay copyable meanwhile. 0 turns the cooldown off.")]
        [SerializeField, Min(0f)] private float copyCooldown = 5f;

        [Header("Moving targets (birds)")]
        [Tooltip("Seconds the scanner keeps a bird after the crosshair has slipped off it.")]
        [SerializeField, Min(0f)] private float lockGraceTime = 1f;
        [Tooltip("While the crosshair stays this close (degrees), the lock ignores whatever is behind the bird.")]
        [SerializeField, Range(0f, 45f)] private float lockKeepAngle = 8f;
        [Tooltip("Looking further away than this (degrees) lets go of the bird at once.")]
        [SerializeField, Range(0f, 60f)] private float lockBreakAngle = 20f;
        [Tooltip("How much of the bird's own motion drags the view along (0 = none, 1 = glued).")]
        [SerializeField, Range(0f, 1f)] private float followStrength = 0.6f;
        [Tooltip("How quickly the view is pulled toward the bird (higher = stronger).")]
        [SerializeField, Min(0f)] private float pullRate = 3f;
        [Tooltip("Fastest the view can be dragged (degrees per second): the mouse always wins.")]
        [SerializeField, Min(0f)] private float maxPullSpeed = 60f;

        [Header("Velocity aiming")]
        [Tooltip("How far the aim ray looks for a target. If nothing is hit, the object is launched along the view direction.")]
        [SerializeField] private float aimMaxDistance = 100f;
        [SerializeField] private LayerMask aimLayers = ~0;
        [Tooltip("Aiming at a surface at least this flat (0 = wall, 1 = perfect floor) launches the object horizontally instead of into the ground.")]
        [SerializeField, Range(0f, 1f)] private float floorNormalThreshold = 0.7f;

        private readonly RaycastHit[] scanHits = new RaycastHit[32];
        private readonly ScanShapes shapes = new ScanShapes();
        private PhysicalObject aimTarget;

        // The bird the scanner is holding on to (null if none).
        private PhysicalObject lockedTarget;
        private Collider lockedCollider;
        private float lockTimeLeft;
        private Vector2 lastBearing;   // yaw and pitch of the bird last frame
        private PlayerController controller;

        public PhysicalObject CurrentTarget { get; private set; }
        public bool IsAiming => aimTarget != null;

        /// <summary>Right click is held and the scanner is looking for something to read (false in menus and while aiming).</summary>
        public bool IsScanning => input != null && input.ScanHeld && !IsAiming && !IsGameFrozen && !BriefcaseOpen;

        internal BriefcaseInventory Inventory => inventory;
        internal PlayerInputHandler Input => input;

        /// <summary>Set by BriefcaseDiscard while Gino looks into the briefcase: no scanning, selecting or pasting.</summary>
        public bool BriefcaseOpen { get; set; }

        /// <summary>The object waiting for a Velocity paste while the left click is held (null otherwise).</summary>
        public PhysicalObject AimTarget => aimTarget;

        /// <summary>Scanned object (null when right click is released or nothing is aimed at).</summary>
        public event Action<PhysicalObject> OnTargetChanged;

        /// <summary>Short messages for invalid actions ("No free slot...").</summary>
        public event Action<string> OnMessage;

        /// <summary>An attribute was really copied into the briefcase (drives the hand animation).</summary>
        public event Action<AttributeType> OnPropertyCopied;

        /// <summary>The selected slots were really pasted onto an object (drives the hand animation).</summary>
        public event Action OnPropertyPasted;

        /// <summary>An attribute was discarded from the open briefcase.</summary>
        public event Action OnPropertyTrashed;

        /// <summary>Same moment as OnPropertyPasted, with the object that received the paste (drives the blue outline).</summary>
        public event Action<PhysicalObject> OnPastedOnto;

        /// <summary>
        /// Shows a paste (the light that goes from the hands to the object) and returns the seconds until it reaches the
        /// object: the properties act then. 'launched' = a Velocity that was aimed. Nobody shows it: they act at once.
        /// </summary>
        public Func<PhysicalObject, IReadOnlyList<PropertyValue>, bool, float> PasteVisual { get; set; }

        /// <summary>Properties on their way to an object.</summary>
        private class Delivery
        {
            public PhysicalObject target;
            public List<PropertyValue> properties;
            public Vector3 direction;
            public float duration;
            public float timeLeft;
            public bool launched;
            public Vector3 localPoint;     // where the player was aiming, on the object
            public Combo combo;
        }

        private readonly List<Delivery> deliveries = new List<Delivery>();

        /// <summary>While aiming a velocity: object position and the point it will be launched towards.</summary>
        public event Action<Vector3, Vector3> OnAimUpdated;
        public event Action OnAimEnded;

        private void Awake()
        {
            if (rayOrigin == null) rayOrigin = transform;
            // The input handler can sit on this object or on any parent (e.g. the Player root).
            if (input == null) input = GetComponentInParent<PlayerInputHandler>();
            // Green outline while copying, blue outline when pasting.
            if (GetComponent<CopyPasteOutline>() == null) gameObject.AddComponent<CopyPasteOutline>();
            // X: the open briefcase.
            if (GetComponent<BriefcaseDiscard>() == null) gameObject.AddComponent<BriefcaseDiscard>();
        }

        private void OnEnable()
        {
            input.NumberPressed += HandleNumber;
            input.PastePressed += HandlePaste;
        }

        private void OnDisable()
        {
            input.NumberPressed -= HandleNumber;
            input.PastePressed -= HandlePaste;
            if (IsAiming) EndAim();
            ReleaseLock();
        }

        private void Update()
        {
            if (IsGameFrozen) return;   // no scanning and no aim release while a menu is up
            UpdateDeliveries();

            PhysicalObject found = null;
            if (IsScanning)
            {
                found = HoldLock(ScanTarget());
            }
            else
            {
                ReleaseLock();
                if (input.ScanHeld && !BriefcaseOpen) found = ScanTarget();   // aiming a velocity: the view must stay free
            }
            // ReferenceEquals, not !=: Unity says a destroyed object equals null, so with != the HUD would never hear
            // that the scanned object is gone (a dead enemy, a burned barrel) and its panel would stay on screen.
            if (!ReferenceEquals(found, CurrentTarget))
            {
                CurrentTarget = found;
                OnTargetChanged?.Invoke(found);
            }

            if (IsAiming) UpdateAiming();
        }

        // ---------- scan / copy ----------

        /// <summary>
        /// The thing under the crosshair: its PhysicalObject, or null if there is none or a wall is in the way.
        /// A model that is really under the crosshair wins over the empty air of another object's collider (the rock seen
        /// past a campfire). If no model is, the nearest collider counts, so small and thin things stay easy to aim at.
        /// Trigger colliders count, so liquids (water is a trigger so that things can pass through it) can be scanned,
        /// while zones and checkpoints, which have no PhysicalObject, never block the scan.
        /// </summary>
        public PhysicalObject ScanTarget()
        {
            int count = Physics.RaycastNonAlloc(rayOrigin.position, rayOrigin.forward, scanHits, rayDistance, scanLayer, QueryTriggerInteraction.Collide);

            System.Array.Sort(scanHits, 0, count, ByDistance);

            Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
            PhysicalObject nearest = null;   // by collider alone
            PhysicalObject seen = null;      // by the visible model
            float seenDistance = float.MaxValue;
            bool first = true;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = scanHits[i];
                if (hit.distance >= seenDistance) break;   // nothing further can be in front of what is already seen

                PhysicalObject candidate = hit.collider.GetComponentInParent<PhysicalObject>();
                if (hit.collider.isTrigger && candidate == null) continue;   // zones never block the scan
                if (candidate != null && !candidate.IsScannable) candidate = null;   // e.g. a dead enemy: just a solid body

                if (first) nearest = candidate;
                first = false;
                if (candidate == null) break;   // a solid surface without a PhysicalObject blocks the scan

                ScanShapes.Result shape = shapes.Raycast(candidate, ray, rayDistance, out float distance);
                if (shape == ScanShapes.Result.Unknown) distance = hit.distance;
                if (shape != ScanShapes.Result.Miss && distance < seenDistance)
                {
                    seen = candidate;
                    seenDistance = distance;
                }
            }
            return seen != null ? seen : nearest;
        }

        private static readonly System.Collections.Generic.IComparer<RaycastHit> ByDistance =
            System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private void OnDestroy() => shapes.Dispose();

        // ---------- holding on to moving targets ----------

        /// <summary>
        /// Given what is under the crosshair right now, returns what the scanner shows: a bird that was hit stays
        /// scanned for a moment after it slips away, and the view is dragged after it.
        /// </summary>
        private PhysicalObject HoldLock(PhysicalObject direct)
        {
            if (direct != null && direct == lockedTarget && IsSlippery(direct))
            {
                lockTimeLeft = lockGraceTime;
            }
            else if (lockedTarget != null)
            {
                lockTimeLeft -= Time.deltaTime;
                Vector3 toBird = lockedCollider.bounds.center - rayOrigin.position;
                float angle = Vector3.Angle(rayOrigin.forward, toBird);
                bool lost = lockTimeLeft <= 0f || angle > lockBreakAngle || !IsSlippery(lockedTarget)
                            || !lockedTarget.IsScannable || IsHidden(lockedTarget, toBird)
                            || (direct != null && angle > lockKeepAngle);   // the player moved on to something else
                if (lost) ReleaseLock();
            }
            else
            {
                ReleaseLock();   // also forgets a destroyed bird
            }

            if (lockedTarget == null)
            {
                if (direct == null || !IsSlippery(direct)) return direct;
                lockedTarget = direct;
                lockedCollider = direct.GetComponentInChildren<Collider>();
                if (lockedCollider == null) { ReleaseLock(); return direct; }
                lockTimeLeft = lockGraceTime;
                lastBearing = Bearing(lockedCollider.bounds.center - rayOrigin.position);
            }

            DragView();
            return lockedTarget;
        }

        private void ReleaseLock()
        {
            lockedTarget = null;
            lockedCollider = null;
            lockTimeLeft = 0f;
        }

        /// <summary>Turns the view after the locked bird: part of its own motion, plus a soft pull toward it.</summary>
        private void DragView()
        {
            Vector2 bearing = Bearing(lockedCollider.bounds.center - rayOrigin.position);
            Vector2 motion = new Vector2(Mathf.DeltaAngle(lastBearing.x, bearing.x), bearing.y - lastBearing.y) * followStrength;
            lastBearing = bearing;

            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (controller == null || Time.deltaTime <= 0f) return;

            Vector2 view = Bearing(rayOrigin.forward) + motion;
            Vector2 error = new Vector2(Mathf.DeltaAngle(view.x, bearing.x), bearing.y - view.y);
            Vector2 turn = motion + error * (1f - Mathf.Exp(-pullRate * Time.deltaTime));
            turn = Vector2.ClampMagnitude(turn, maxPullSpeed * Time.deltaTime);
            controller.NudgeView(turn.x, turn.y);
        }

        /// <summary>Yaw and pitch (degrees, positive looks down) of a direction.</summary>
        private static Vector2 Bearing(Vector3 direction)
        {
            float flat = new Vector2(direction.x, direction.z).magnitude;
            return new Vector2(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, -Mathf.Atan2(direction.y, flat) * Mathf.Rad2Deg);
        }

        private static bool IsSlippery(PhysicalObject target)
        {
            return target.TryGetComponent(out ISlipperyScanTarget slippery) && slippery.IsSlippery;
        }

        /// <summary>True if something solid stands between the scanner and the target.</summary>
        private bool IsHidden(PhysicalObject target, Vector3 toTarget)
        {
            int count = Physics.RaycastNonAlloc(rayOrigin.position, toTarget.normalized, scanHits, toTarget.magnitude, scanLayer, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hit = scanHits[i].collider.transform;
                if (!hit.IsChildOf(target.transform) && hit.root != transform.root) return true;
            }
            return false;
        }

        /// <summary>
        /// Copies the attribute of the scanned object into the first free slot. True if it worked.
        /// Refused while that attribute of that object is still on cooldown from the previous copy.
        /// </summary>
        public bool CopyProperty(AttributeType type)
        {
            PhysicalObject target = CurrentTarget;
            if (target == null)
            {
                OnMessage?.Invoke("Hold right click and aim at an object to copy");
                return false;
            }

            float wait = target.GetCopyCooldown(type);
            if (wait > 0f)
            {
                OnMessage?.Invoke(type + " of " + target.DisplayName + " is recharging - wait " + Mathf.CeilToInt(wait) + "s");
                return false;
            }

            CopyResult result = inventory.Model.TryAdd(new PropertyValue(type, target.GetValue(type)));
            string message = result.ToMessage();
            if (message != null) OnMessage?.Invoke(message);
            if (result != CopyResult.Success) return false;   // nothing taken: no cooldown

            // Started before the event, so the HUD that listens to it already shows the cooldown.
            target.StartCopyCooldown(type, copyCooldown);
            OnPropertyCopied?.Invoke(type);
            return true;
        }

        // ---------- paste ----------

        /// <summary>
        /// Left click on the aimed object. Pastes at once, unless the selection contains Velocity:
        /// then it starts aiming and the paste happens when the button is released.
        /// </summary>
        public bool PasteProperty()
        {
            // The paste goes where the scanner label is: a held bird counts even if it has just slipped off the crosshair.
            PhysicalObject target = lockedTarget != null ? lockedTarget : ScanTarget();
            if (target == null)
            {
                OnMessage?.Invoke("Aim at an object to paste");
                return false;
            }
            if (target.transform.root == transform.root)
            {
                OnMessage?.Invoke("Gino cannot paste on himself");
                return false;
            }
            if (!target.AcceptsPastes)
            {
                // Checked before anything is consumed: the slots stay as they are.
                OnMessage?.Invoke(target.DisplayName + " can only be scanned: nothing pasted");
                return false;
            }

            if (!inventory.Model.HasSelection)
            {
                OnMessage?.Invoke(inventory.Model.IsEmpty ? "Nothing to paste - copy an attribute first" : "Select what to paste first: keys 1-5");
                return false;
            }

            if (SelectionContainsVelocity())
            {
                if (!target.AcceptsVelocity)
                {
                    OnMessage?.Invoke(target.DisplayName + " cannot be moved: nothing pasted");
                    return false;
                }

                aimTarget = target;
                if (target.TryGetComponent(out IVelocityAimTarget aimed)) aimed.OnVelocityAimStarted();   // e.g. a projectile stops
                OnMessage?.Invoke("Aim where it should go, then release to launch");
                return true;
            }
            return ApplySelected(target, Vector3.zero, false);
        }

        /// <summary>Consumes the selected slots and sends them to the target.</summary>
        private bool ApplySelected(PhysicalObject target, Vector3 launchDirection, bool launched)
        {
            var taken = inventory.Model.ConsumeSelected();
            if (taken.Count == 0)
            {
                if (launched) EndVelocityAim(target);   // the slots were deselected while aiming
                OnMessage?.Invoke("Nothing to paste - copy an attribute first");
                return false;
            }

            var delivery = new Delivery
            {
                target = target,
                properties = taken,
                direction = launchDirection,
                duration = inventory.Model.PropertyDuration,
                launched = launched,
                localPoint = target.transform.InverseTransformPoint(AimedPoint(target))
            };
            delivery.combo = Combos.Find(taken, target);
            if (delivery.combo != Combo.None) OnMessage?.Invoke(Combos.Message(delivery.combo));
            if (PasteVisual != null) delivery.timeLeft = PasteVisual(target, taken, launched);
            if (delivery.timeLeft > 0f) deliveries.Add(delivery);
            else Deliver(delivery);

            OnPropertyPasted?.Invoke();
            OnPastedOnto?.Invoke(target);
            return true;
        }

        /// <summary>The point of the target under the crosshair, or its middle if the crosshair is not on it any more.</summary>
        private Vector3 AimedPoint(PhysicalObject target)
        {
            var ray = new Ray(rayOrigin.position, rayOrigin.forward);
            Collider[] parts = target.GetComponentsInChildren<Collider>();
            float nearest = float.MaxValue;
            Vector3 point = parts.Length > 0 ? parts[0].bounds.center : target.transform.position;
            foreach (Collider part in parts)
            {
                if (!part.enabled || !part.Raycast(ray, out RaycastHit hit, 200f) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private void UpdateDeliveries()
        {
            for (int i = deliveries.Count - 1; i >= 0; i--)
            {
                Delivery delivery = deliveries[i];
                delivery.timeLeft -= Time.deltaTime;
                if (delivery.timeLeft > 0f) continue;
                deliveries.RemoveAt(i);
                Deliver(delivery);
            }
        }

        /// <summary>The light has reached the object: now the properties act on it.</summary>
        private void Deliver(Delivery delivery)
        {
            if (delivery.target == null) return;   // destroyed meanwhile
            if (delivery.launched) EndVelocityAim(delivery.target);
            foreach (PropertyValue property in delivery.properties)
            {
                if (Combos.Uses(delivery.combo, property.type)) continue;   // used up by the combo
                delivery.target.ApplyProperty(property.type, property.value, delivery.duration, delivery.direction);
                if (property.type == AttributeType.Temperature && property.value >= HeatAura.LeastTemperature)
                    HeatAura.Kindle(delivery.target, delivery.target.transform.TransformPoint(delivery.localPoint), delivery.duration);
            }
            StartCombo(delivery);
        }

        private void StartCombo(Delivery delivery)
        {
            switch (delivery.combo)
            {
                case Combo.BurningHole:
                case Combo.BlackHole:
                    Vector3 hit = delivery.target.transform.TransformPoint(delivery.localPoint);
                    BlackHole.Open(delivery.target, hit, rayOrigin.position, ValueOf(delivery, AttributeType.Magnetism), delivery.duration, delivery.launched,
                        delivery.combo == Combo.BurningHole ? ValueOf(delivery, AttributeType.Temperature) : 0f);
                    break;
                case Combo.Cannon:
                    MagneticCannon.Load(delivery.target, delivery.launched ? delivery.direction : rayOrigin.forward);
                    break;
                case Combo.Shatter:
                    Shatter.Freeze(delivery.target, ValueOf(delivery, AttributeType.Temperature), delivery.launched);
                    break;
                case Combo.Balloon:
                    Balloon.Tie(delivery.target);
                    break;
            }
        }

        private static float ValueOf(Delivery delivery, AttributeType type)
        {
            foreach (PropertyValue property in delivery.properties)
                if (property.type == type) return property.value;
            return 0f;
        }

        private bool SelectionContainsVelocity() => SelectedAttributes().Contains(AttributeType.Velocity);

        /// <summary>The attributes that the next paste would use: those in the selected slots.</summary>
        public List<AttributeType> SelectedAttributes()
        {
            var result = new List<AttributeType>();
            BriefcaseModel model = inventory.Model;
            for (int i = 0; i < model.UnlockedSlots; i++)
            {
                PropertyValue? slot = model.GetSlot(i);
                if (model.IsSelected(i) && slot.HasValue) result.Add(slot.Value.type);
            }
            return result;
        }

        // ---------- velocity aiming (hold and release) ----------

        private void UpdateAiming()
        {
            if (aimTarget == null)   // the target was destroyed while aiming
            {
                EndAim();
                return;
            }

            Vector3 objectPosition = aimTarget.transform.position;
            Vector3 aimPoint = ComputeAimPoint(aimTarget, objectPosition);
            OnAimUpdated?.Invoke(objectPosition, aimPoint);

            if (!input.PasteHeld)   // button released: launch
            {
                Vector3 direction = aimPoint - objectPosition;
                if (direction.sqrMagnitude < 0.0001f) direction = rayOrigin.forward;

                // An object that was stopped for the aim (a projectile) stays still until the velocity gets to it.
                PhysicalObject target = aimTarget;
                aimTarget = null;
                OnAimEnded?.Invoke();
                ApplySelected(target, direction.normalized, true);
            }
        }

        /// <summary>
        /// Where the crosshair points: the first surface hit (ignoring the aimed object itself), or a far point
        /// along the view direction when nothing is hit (horizon, sky). Floors are flattened to the object's height
        /// so the object slides along the ground instead of digging into it.
        /// </summary>
        private Vector3 ComputeAimPoint(PhysicalObject ignored, Vector3 objectPosition)
        {
            Vector3 origin = rayOrigin.position;
            Vector3 forward = rayOrigin.forward;

            RaycastHit[] hits = Physics.RaycastAll(origin, forward, aimMaxDistance, aimLayers, QueryTriggerInteraction.Ignore);

            bool found = false;
            RaycastHit best = default;
            float bestDistance = float.MaxValue;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.GetComponentInParent<PhysicalObject>() == ignored) continue;   // the object does not block its own aim
                if (hit.distance < bestDistance)
                {
                    best = hit;
                    bestDistance = hit.distance;
                    found = true;
                }
            }

            if (!found) return origin + forward * aimMaxDistance;

            Vector3 point = best.point;
            if (best.normal.y > floorNormalThreshold) point.y = objectPosition.y;
            return point;
        }

        private void EndAim()
        {
            PhysicalObject released = aimTarget;
            aimTarget = null;
            EndVelocityAim(released);
            OnAimEnded?.Invoke();
        }

        private static void EndVelocityAim(PhysicalObject released)
        {
            // Unity's null check: a target destroyed while aiming is not told anything.
            if (released != null && released.TryGetComponent(out IVelocityAimTarget aimed)) aimed.OnVelocityAimEnded();
        }

        // ---------- input ----------

        // Pause, death and ending screens freeze time: the briefcase must ignore input meanwhile,
        // otherwise the click on "Resume" or "Retry" would also paste on the aimed object.
        private static bool IsGameFrozen => Time.timeScale == 0f;

        private void HandleNumber(int index)
        {
            if (IsGameFrozen || BriefcaseOpen) return;

            if (input.ScanHeld)
            {
                CopyProperty((AttributeType)index);
            }
            else if (!inventory.Model.ToggleSelected(index) && inventory.Model.IsSlotUnlocked(index))
            {
                OnMessage?.Invoke("Slot " + (index + 1) + " is empty");
            }
        }

        private void HandlePaste() { if (!IsGameFrozen && !BriefcaseOpen) PasteProperty(); }

        /// <summary>Throws away what is in the slot. False if there is nothing.</summary>
        public bool Discard(int slot)
        {
            if (!inventory.Model.Consume(slot).HasValue) return false;
            OnPropertyTrashed?.Invoke();
            return true;
        }

        /// <summary>A short message on the HUD.</summary>
        public void ShowMessage(string message) => OnMessage?.Invoke(message);
    }
}
