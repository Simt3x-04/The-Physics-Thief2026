using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace PhysicsThief.Level
{
    /// <summary>
    /// Plays an animation clip in a loop forever, without needing an Animator Controller.
    /// Useful for props whose model comes with its own animation (e.g. the campfire flames).
    ///
    /// SETUP:
    ///   1. Drag the animated model (e.g. Campfire_anim) into the scene.
    ///   2. Add this LoopingAnimation component to its root object.
    ///      The clip is taken from the model automatically; you can also assign it by hand.
    ///   3. Press Play.
    /// </summary>
    public class LoopingAnimation : MonoBehaviour
    {
        [Tooltip("Animation to loop. Filled in automatically from the model when the component is added.")]
        [SerializeField] private AnimationClip clip;

        [Tooltip("1 = normal speed, 2 = twice as fast.")]
        [SerializeField, Min(0f)] private float speed = 1f;

        [Tooltip("Start at a random point of the clip, so copies of the same prop don't move in sync.")]
        [SerializeField] private bool randomStart = true;

        private PlayableGraph graph;
        private AnimationClipPlayable clipPlayable;

        private void Start()
        {
            if (clip == null)
            {
                Debug.LogWarning($"{name}: LoopingAnimation has no clip assigned.", this);
                enabled = false;
                return;
            }

            var animator = GetComponentInChildren<Animator>();
            if (animator == null) animator = gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;

            graph = PlayableGraph.Create($"{name} Loop");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

            var output = AnimationPlayableOutput.Create(graph, "Loop", animator);
            clipPlayable = AnimationClipPlayable.Create(graph, clip);
            clipPlayable.SetApplyFootIK(false);
            clipPlayable.SetTime(randomStart ? Random.Range(0f, clip.length) : 0f);
            output.SetSourcePlayable(clipPlayable);

            graph.Play();
        }

        private void Update()
        {
            if (!graph.IsValid()) return;

            clipPlayable.SetSpeed(speed);
            double t = clipPlayable.GetTime();
            if (t >= clip.length) clipPlayable.SetTime(t % clip.length);
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }

#if UNITY_EDITOR
        // Called when the component is added: grab the animation that comes with the model.
        private void Reset()
        {
            FindClip();
        }

        [ContextMenu("Find Clip From Model")]
        private void FindClip()
        {
            var source = UnityEditor.PrefabUtility.GetCorrespondingObjectFromOriginalSource(gameObject);
            if (source == null) return;

            string path = UnityEditor.AssetDatabase.GetAssetPath(source);
            foreach (var asset in UnityEditor.AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
            {
                if (asset is AnimationClip found && !found.name.StartsWith("__preview__"))
                {
                    clip = found;
                    return;
                }
            }
        }
#endif
    }
}
