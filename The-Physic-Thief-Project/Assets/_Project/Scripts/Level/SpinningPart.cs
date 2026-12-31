using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Turns one part of a prop (fan blades, a rotor, a wheel) while the rest stands still. The Velocity of the
    /// PhysicalObject on a parent is the speed of the part's rim in m/s, like the windmill: what the scanner copies is
    /// how fast it is really going, and pasting another velocity speeds it up or slows it down.
    /// </summary>
    public class SpinningPart : MonoBehaviour
    {
        [Tooltip("Axis of the part, in its own space.")]
        [SerializeField] private Vector3 axis = Vector3.up;
        [Tooltip("Distance from the axis to the rim, in meters.")]
        [SerializeField, Min(0.05f)] private float radius = 1f;

        /// <summary>Set by a prop that moves around (MovingProp): 1 = the rim turns at the Velocity of the object, 0 = still.</summary>
        public float SpeedScale { get; set; } = 1f;

        private PhysicalObject physObj;

        private void Awake()
        {
            physObj = GetComponentInParent<PhysicalObject>();
        }

        private void Update()
        {
            if (physObj == null) return;
            float degreesPerSecond = physObj.GetValue(AttributeType.Velocity) * SpeedScale / radius * Mathf.Rad2Deg;
            transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
