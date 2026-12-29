using UnityEngine;
using PhysicsThief.Audio;

namespace PhysicsThief.Level
{
    /// <summary>
    /// The quiet motor of a prop that travels around (toy car, helicopter): heard only from near, and it fades in softly
    /// while getting closer. It speeds up and slows down with the prop. The clip and its volume are in the AudioLibrary.
    /// </summary>
    public class MotorSound
    {
        private const float FadeTime = 1f;          // seconds to stop and start
        private const float StallPitch = 0.7f;
        private const float MaxPitch = 1.3f;
        private const float PitchSpeed = 0.8f;      // per second: a change of speed is never a jump

        private readonly AudioSource source;
        private readonly float volume;
        private float level;
        private float pitch = 1f;

        public MotorSound(string clipKey, Transform parent, float near, float far)
        {
            source = AudioManager.AttachLoop(clipKey, parent, near, far);
            if (source == null) return;     // no clip, or muted in the library

            volume = source.volume;
            source.volume = 0f;
            // Quieter and quieter with the distance, much sooner than with the straight line of the other sounds.
            float start = Mathf.Clamp(near / far, 0f, 0.95f);
            float slope = -2f / (1f - start);
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff,
                new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(start, 1f, 0f, slope), new Keyframe(1f, 0f, 0f, 0f)));
        }

        /// <summary>Call it every frame. 'effort' = speed compared with the usual one (1 = normal).</summary>
        public void Update(bool running, float effort)
        {
            if (source == null) return;

            // Pause, death and menus stop the game time, not the sounds.
            bool paused = Time.timeScale <= 0f;
            if (paused && source.isPlaying) source.Pause();
            else if (!paused && !source.isPlaying) source.UnPause();
            if (paused) return;

            level = Mathf.MoveTowards(level, running ? 1f : 0f, Time.deltaTime / FadeTime);
            float wanted = running ? Mathf.Clamp(0.75f + 0.25f * effort, StallPitch, MaxPitch) : StallPitch;
            pitch = Mathf.MoveTowards(pitch, wanted, PitchSpeed * Time.deltaTime);
            source.pitch = pitch;
            source.volume = volume * level;
        }
    }
}
