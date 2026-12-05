using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Makes a bird (e.g. the seagull) circle in the air while looping its wing-flap animation.
    ///
    /// SETUP:
    ///   1. Drag the bird model into the scene and place it where it should fly.
    ///      That spot (plus Height) becomes the center of the circle.
    ///   2. Add this BirdFlight component to the bird's root object.
    ///      The flap clip is taken from the model automatically; you can also assign it by hand.
    ///   3. Press Play. If the bird flies sideways or backwards, change Model Yaw Offset
    ///      (try 90, -90 or 180).
    ///
    /// The flight path is drawn as a yellow circle in the Scene view when the bird is selected.
    /// </summary>
    public class BirdFlight : MonoBehaviour
    {
        [Header("Wings")]
        [Tooltip("Wing-flap animation. Filled in automatically from the model when the component is added.")]
        [SerializeField] private AnimationClip flapClip;

        [Tooltip("1 = normal speed, 2 = twice as fast.")]
        [SerializeField, Min(0f)] private float flapSpeed = 1f;

        [Header("Circling")]
        [Tooltip("Radius of the circle, in meters.")]
        [SerializeField, Min(0.1f)] private float radius = 6f;

        [Tooltip("Extra height of the circle above the placed position.")]
        [SerializeField] private float height = 0f;

        [Tooltip("Flying speed, in meters per second.")]
        [SerializeField, Min(0f)] private float speed = 4f;

        [Tooltip("Fly clockwise (seen from above) instead of counter-clockwise.")]
        [SerializeField] private bool clockwise = false;

        [Tooltip("How much the bird gently rises and falls while flying.")]
        [SerializeField, Min(0f)] private float bobAmount = 0.4f;

        [Tooltip("How fast it rises and falls.")]
        [SerializeField, Min(0f)] private float bobSpeed = 0.5f;

        [Tooltip("How much the bird tilts into the turn, in degrees.")]
        [SerializeField] private float bankAngle = 15f;

        [Tooltip("Turns the model if it does not face the flying direction (try 90, -90 or 180).")]
        [SerializeField] private float modelYawOffset = 0f;

        /// <summary>Flying speed along the circle, in m/s.</summary>
        public float Speed => speed;

        private Vector3 center;
        private float angle;
        private float bobTime;
        private PlayableGraph graph;
        private AnimationClipPlayable clipPlayable;
        private bool hasClip;

        private void Start()
        {
            center = transform.position + Vector3.up * height;

            // Random starting point so several birds don't move in sync.
            angle = Random.Range(0f, Mathf.PI * 2f);
            bobTime = Random.Range(0f, 10f);

            StartFlapping();
        }

        private void StartFlapping()
        {
            if (flapClip == null)
            {
                Debug.LogWarning($"{name}: BirdFlight has no flap clip, wings will not move.", this);
                return;
            }

            var animator = GetComponentInChildren<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;

            graph = PlayableGraph.Create($"{name} Flap");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            var output = AnimationPlayableOutput.Create(graph, "Flap", animator);
            clipPlayable = AnimationClipPlayable.Create(graph, flapClip);
            clipPlayable.SetApplyFootIK(false);
            clipPlayable.SetSpeed(flapSpeed);
            clipPlayable.SetTime(Random.Range(0f, flapClip.length));
            output.SetSourcePlayable(clipPlayable);

            graph.Play();
            hasClip = true;
        }

        private void Update()
        {
            // Keep the flap animation looping.
            if (hasClip)
            {
                clipPlayable.SetSpeed(flapSpeed);
                double t = clipPlayable.GetTime();
                if (t >= flapClip.length) clipPlayable.SetTime(t % flapClip.length);
            }

            // Move around the circle.
            float direction = clockwise ? -1f : 1f;
            angle += direction * (speed / radius) * Time.deltaTime;
            bobTime += Time.deltaTime;

            Vector3 offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            float bob = Mathf.Sin(bobTime * bobSpeed * Mathf.PI * 2f) * bobAmount;
            transform.position = center + offset + Vector3.up * bob;

            // Face the flying direction and tilt into the turn.
            Vector3 forward = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * direction;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up)
                                 * Quaternion.Euler(0f, 0f, bankAngle * direction)
                                 * Quaternion.Euler(0f, modelYawOffset, 0f);
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 c = Application.isPlaying ? center : transform.position + Vector3.up * height;
            Gizmos.color = Color.yellow;
            const int segments = 48;
            Vector3 previous = c + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                Vector3 next = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

#if UNITY_EDITOR
        // Called when the component is added: grab the animation that comes with the model.
        private void Reset()
        {
            FindFlapClip();
        }

        [ContextMenu("Find Flap Clip From Model")]
        private void FindFlapClip()
        {
            var source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(gameObject);
            if (source == null) return;

            string path = UnityEditor.AssetDatabase.GetAssetPath(source);
            foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
            {
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    flapClip = clip;
                    return;
                }
            }
        }
#endif
    }
}
