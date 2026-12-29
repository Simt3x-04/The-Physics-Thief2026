using System.Collections.Generic;
using UnityEngine;
using PhysicsThief.Properties;

namespace PhysicsThief.Audio
{
    /// <summary>
    /// ScriptableObject containing all the clips. Unity does not serialize Dictionaries; instead, use Lists
    /// and build lookup dictionaries at runtime.
    /// The game uses the asset Resources/AudioLibrary: drag the clips there, no scene has to be edited.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioLibrary", menuName = "Physics Thief/Audio Library")]
    public class AudioLibrarySO : ScriptableObject
    {
        [SerializeField] private List<SfxEntry> sfxClips = new List<SfxEntry>();
        [SerializeField] private List<VoiceLineEntry> voiceLines = new List<VoiceLineEntry>();
        [SerializeField] private List<PropertySoundEntry> propertySounds = new List<PropertySoundEntry>();
        [SerializeField] private List<MusicTrackEntry> musicTracks = new List<MusicTrackEntry>();

        private readonly Dictionary<string, SfxEntry> sfxByKey = new Dictionary<string, SfxEntry>();
        private readonly Dictionary<string, VoiceLineEntry> voiceByKey = new Dictionary<string, VoiceLineEntry>();
        private readonly Dictionary<AttributeType, PropertySoundEntry> propertyByType = new Dictionary<AttributeType, PropertySoundEntry>();
        private readonly Dictionary<MusicTrackId, MusicTrackEntry> musicById = new Dictionary<MusicTrackId, MusicTrackEntry>();

        private void OnEnable() => BuildLookups();

        // Clips and volumes changed in the Inspector are heard at once, also in Play Mode.
        private void OnValidate() => BuildLookups();

        private void BuildLookups()
        {
            sfxByKey.Clear();
            voiceByKey.Clear();
            propertyByType.Clear();
            musicById.Clear();

            foreach (SfxEntry entry in sfxClips)
                if (!string.IsNullOrEmpty(entry.key)) sfxByKey[entry.key] = entry;
            foreach (VoiceLineEntry entry in voiceLines)
                if (!string.IsNullOrEmpty(entry.cueKey)) voiceByKey[entry.cueKey] = entry;
            foreach (PropertySoundEntry entry in propertySounds) propertyByType[entry.type] = entry;
            foreach (MusicTrackEntry entry in musicTracks) musicById[entry.track] = entry;
        }

        public bool TryGetSfx(string key, out SfxEntry entry) => sfxByKey.TryGetValue(key, out entry);
        public bool TryGetVoiceLine(string cueKey, out VoiceLineEntry entry) => voiceByKey.TryGetValue(cueKey, out entry);
        public bool TryGetPropertySound(AttributeType type, out PropertySoundEntry entry) => propertyByType.TryGetValue(type, out entry);
        public bool TryGetMusicTrack(MusicTrackId track, out MusicTrackEntry entry) => musicById.TryGetValue(track, out entry);
    }
}
