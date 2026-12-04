using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Turns a wheel (the windmill's blades) at a constant speed. The Velocity of its PhysicalObject is the speed of the
    /// blade tips in m/s: what the scanner reads and copies is exactly how fast the wheel is going.
    /// </summary>
    [RequireComponent(typeof(PhysicalObject))]
    public class SpinningWheel : MonoBehaviour
    {
        [Tooltip("Axis of the wheel, in its own space.")]
        [SerializeField] private Vector3 axis = Vector3.right;
        [Tooltip("Distance from the hub to the tip of a blade, in meters.")]
        [SerializeField, Min(0.1f)] private float radius = 3.5f;

        private PhysicalObject physObj;

        private void Awake()
        {
            physObj = GetComponent<PhysicalObject>();
        }

        private void Update()
        {
            float degreesPerSecond = physObj.GetValue(AttributeType.Velocity) / radius * Mathf.Rad2Deg;
            transform.Rotate(axis, degreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
