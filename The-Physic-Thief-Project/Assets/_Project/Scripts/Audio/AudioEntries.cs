using System;
using UnityEngine;
using UnityEngine.Audio;
using PhysicsThief.Properties;

namespace PhysicsThief.Audio
{
    public enum MusicTrackId { None, Menu, Ambient, Boss }

    public enum PropertyAudioEvent { Scan, Paste, Expire, Reaction }

    /// <summary>The keys used by the scripts. Each one has a row in the AudioLibrary asset, where the clips are assigned.</summary>
    public static class SfxKeys
    {
        public const string Click = "ui_click";
        public const string Copy = "copy";
        public const string CopyCold = "copy_cold";
        public const string CopyHot = "copy_hot";
        public const string Paste = "paste";
        public const string Trash = "trash";
        public const string Expire = "expire";
        public const string Tick = "tick";
        public const string PlayerHurt = "player_hurt";
        public const string PlayerDeath = "player_death";
        public const string Footstep = "footstep";
        public const string Jump = "jump";
        public const string Slide = "slide";
        public const string Eat = "eat";
        public const string Heal = "heal";
        public const string PowerUp = "power_up";
        public const string EnemyHit = "enemy_hit";
        public const string EnemyDeath = "enemy_death";
        public const string Gate = "gate";
        public const string Plate = "plate";
        public const string WaveWarning = "wave_warning";
        public const string PlaneEngine = "plane_engine";
        public const string Helicopter = "helicopter";
        public const string ToyCar = "toy_car";
        public const string Emerge = "emerge";
        public const string ShootKernel = "shoot_kernel";
        public const string ShootDart = "shoot_dart";
        public const string ShootGrade = "shoot_grade";
        public const string BlackHole = "black_hole";
        public const string BlackHoleEnd = "black_hole_end";
        public const string IceFreeze = "ice_freeze";
        public const string IceShatter = "ice_shatter";
        public const string BalloonRise = "balloon_rise";
        public const string Fireball = "fireball";
        public const string CannonCharge = "cannon_charge";
        public const string CannonShot = "cannon_shot";
        public const string HeatAura = "heat_aura";
        public const string MeltAway = "melt_away";
        public const string CrumbleAway = "crumble_away";
    }

    [Serializable]
    public struct SfxEntry
    {
        public string key;
        [Tooltip("One is picked at random each time. Empty = no sound.")]
        public AudioClip[] clips;
        [Tooltip("Random pitch between X and Y. 1 = as recorded.")]
        public Vector2 pitchRange;
        [Tooltip("0 = muted: the clips stay here for when you want them back.")]
        [Range(0f, 1f)] public float volume;

        public float Volume => volume;
        // A pitch range left at zero counts as "not set".
        public float RandomPitch() =>
            pitchRange.x > 0f && pitchRange.y > 0f ? UnityEngine.Random.Range(pitchRange.x, pitchRange.y) : 1f;
        public AudioClip RandomClip() =>
            clips != null && clips.Length > 0 ? clips[UnityEngine.Random.Range(0, clips.Length)] : null;
    }

    [Serializable]
    public struct VoiceLineEntry
    {
        public string cueKey;
        public AudioClip clip;
        [TextArea] public string subtitle;
    }

    /// <summary>Optional: a different sound per attribute. An empty clip falls back to the common copy / paste / expire sound.</summary>
    [Serializable]
    public struct PropertySoundEntry
    {
        public AttributeType type;
        public AudioClip scanClip;
        public AudioClip pasteClip;
        public AudioClip expireClip;
        public AudioClip reactionClip;
        public AnimationCurve pitchCurve;
        [Range(0f, 1f)] public float volume;

        public float Volume => volume;

        public AudioClip ClipFor(PropertyAudioEvent audioEvent)
        {
            switch (audioEvent)
            {
                case PropertyAudioEvent.Scan: return scanClip;
                case PropertyAudioEvent.Paste: return pasteClip;
                case PropertyAudioEvent.Expire: return expireClip;
                default: return reactionClip;
            }
        }
    }

    [Serializable]
    public struct MusicTrackEntry
    {
        public MusicTrackId track;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume;
        [Tooltip("Seconds to fade from the previous track to this one.")]
        public float crossFadeDuration;
        public AudioMixerSnapshot snapshot;

        public float Volume => volume;
    }
}
