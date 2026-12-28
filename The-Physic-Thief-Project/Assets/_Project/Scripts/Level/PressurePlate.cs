using System;
using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Audio;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Pressure plate (GDD 2.4 and 3.8): it is pressed while the objects resting on it weigh at least 'requiredMass'
    /// and it needs that condition continuously: when a pasted mass expires, the plate is released and the gate closes.
    /// An INVERTED plate wants the opposite: it is satisfied while it is NOT pressed, so whatever weighs on it has to be
    /// made light (or pushed away). An empty inverted plate is therefore satisfied.
    /// It only reads Rigidbody masses, so it works with any object and knows nothing about reactors or the scanner.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class PressurePlate : MonoBehaviour
    {
        [Tooltip("Optional: gate driven by this plate alone. Leave it empty when a PlatePuzzle uses the plate.")]
        [SerializeField] private Gate gate;
        [Tooltip("GDD 3.2: 500 kg or more crushes buttons.")]
        [SerializeField] private float requiredMass = 500f;
        [Tooltip("Off: satisfied while pressed. On: satisfied while raised (the weight on it must be made light).")]
        [SerializeField] private bool inverted;
        [Tooltip("How far above the top of the plate objects are detected, in meters.")]
        [SerializeField] private float detectionHeight = 0.3f;
        [SerializeField] private LayerMask detectionLayers = ~0;

        [Header("Visual (optional)")]
        [Tooltip("Optional child that sinks when the plate is pressed. If it has a BoxCollider, objects rest on it " +
                 "and are detected above it instead of above this object.")]
        [SerializeField] private Transform visual;
        [SerializeField] private float pressDepth = 0.08f;
        [Tooltip("How fast the visual sinks and rises, in meters per second.")]
        [SerializeField, Min(0.01f)] private float pressSpeed = 0.4f;

        private const float Skin = 0.05f;   // the detection box also reaches slightly into the plate, to catch resting objects

        private BoxCollider surface;        // what objects rest on
        private Rigidbody visualBody;
        private readonly HashSet<Rigidbody> bodies = new HashSet<Rigidbody>();
        private Vector3 visualStartPosition;

        /// <summary>True while enough mass is on the plate, whether it is inverted or not.</summary>
        public bool IsPressed { get; private set; }

        /// <summary>True while the plate is in the state it wants: pressed, or raised if it is inverted.</summary>
        public bool IsSatisfied => IsPressed != inverted;

        /// <summary>Total mass currently on the plate (kg), updated every physics step.</summary>
        public float CurrentMass { get; private set; }

        public event Action<bool> OnPressedChanged;

        private void Awake()
        {
            surface = GetComponent<BoxCollider>();
            if (visual == null) return;

            visualStartPosition = visual.localPosition;
            visualBody = visual.GetComponent<Rigidbody>();
            if (visual.TryGetComponent(out BoxCollider visualSurface)) surface = visualSurface;
        }

        private void Start()
        {
            if (gate != null) gate.SetOpen(IsSatisfied);
        }

        private void FixedUpdate()
        {
            // Box right above the plate: same footprint and rotation as the collider, 'detectionHeight' tall.
            Transform t = surface.transform;
            Vector3 size = Vector3.Scale(surface.size, t.lossyScale);
            Vector3 half = new Vector3(Mathf.Abs(size.x) * 0.5f, (detectionHeight + Skin) * 0.5f, Mathf.Abs(size.z) * 0.5f);
            Vector3 center = t.TransformPoint(surface.center) + t.up * (Mathf.Abs(size.y) * 0.5f + half.y - Skin);

            Collider[] hits = Physics.OverlapBox(center, half, t.rotation, detectionLayers, QueryTriggerInteraction.Ignore);

            bodies.Clear();
            float total = 0f;
            foreach (Collider hit in hits)
            {
                Rigidbody body = hit.attachedRigidbody;
                if (body == null || body.isKinematic) continue;   // only free objects weigh on the plate
                if (bodies.Add(body)) total += body.mass;
            }
            CurrentMass = total;

            SetPressed(total >= requiredMass);
            MoveVisual();
        }

        private void SetPressed(bool pressed)
        {
            if (pressed == IsPressed) return;
            IsPressed = pressed;
            AudioManager.PlayAt(SfxKeys.Plate, transform.position);

            if (gate != null) gate.SetOpen(IsSatisfied);
            OnPressedChanged?.Invoke(pressed);
        }

        private void MoveVisual()
        {
            if (visual == null) return;

            Vector3 target = visualStartPosition + (IsPressed ? Vector3.down * pressDepth : Vector3.zero);
            if (visual.localPosition == target) return;

            Vector3 next = Vector3.MoveTowards(visual.localPosition, target, pressSpeed * Time.fixedDeltaTime);
            // Through the Rigidbody (if any), so that whatever rests on the plate is carried along.
            if (visualBody != null) visualBody.MovePosition(visual.parent.TransformPoint(next));
            else visual.localPosition = next;
        }
    }
}
