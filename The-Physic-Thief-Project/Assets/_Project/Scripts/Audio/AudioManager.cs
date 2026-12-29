using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PhysicsThief.Core;
using PhysicsThief.Player;
using PhysicsThief.Properties;
using PhysicsThief.UI;

namespace PhysicsThief.Audio
{
    /// <summary>
    /// Persistent singleton: SFX, Gino's TTS voices, music with cross-fade, and spatial sounds.
    /// It creates itself when the game starts and reads the clips from Resources/AudioLibrary, so no scene has to
    /// contain it. In every scene it adds the click sound to the buttons and a PlayerAudio to the player.
    /// Other scripts use the static helpers (Play, PlayAt, PlayClipAt, SetMusic): they do nothing without a manager,
    /// and a sound without a clip is simply silent.
    /// The master volume is the one of UISettings (AudioListener.volume); the music also follows UISettings.MusicVolume.
    /// </summary>
    public class AudioManager : Singleton<AudioManager>
    {
        private const string LibraryPath = "AudioLibrary";   // Assets/_Project/Resources/AudioLibrary.asset
        private const int EffectSources = 16;                // sounds that can play at the same time
        private const float MinDistance = 3f;                // spatial sounds: full volume up to here...
        private const float MaxDistance = 40f;               // ...and silent from here on
        private const float DefaultFade = 1.5f;
        private const float MaxFadeStep = 0.05f;             // a long loading frame must not skip the fade

        // Plates and gates move to their starting position in the first instants of a level: that is not an event to hear.
        private const float SettleTime = 0.5f;

        [SerializeField] private AudioLibrarySO audioLibrary;

        private AudioSource voiceSource;
        private readonly AudioSource[] musicSources = new AudioSource[2];   // two, to fade from one track to the other
        private readonly float[] musicLevels = new float[2];                // their volumes before the player's setting
        private AudioSource[] effectSources;
        private int nextEffect;

        private MusicTrackId currentTrack = MusicTrackId.None;
        private Coroutine crossFade;
        private GameManager subscribedTo;
        private bool levelStarting;   // a scene is loading: the ambient music starts when the game does

        // ---------- helpers for the other scripts ----------

        public static void Play(string clipKey)
        {
            if (Instance != null) Instance.PlaySFX(clipKey);
        }

        public static void PlayAt(string clipKey, Vector3 position)
        {
            if (Instance != null) Instance.PlaySpatialSFX(clipKey, position);
        }

        /// <summary>Like PlayAt, for a sound that is heard only near it: full volume up to 'near' meters, silent from 'far' on.</summary>
        public static void PlayNear(string clipKey, Vector3 position, float near, float far)
        {
            if (Instance != null) Instance.PlayEntry(clipKey, 0f, position, near, far);
        }

        /// <summary>Plays 'clip' at a point of the world, or the sound of 'fallbackKey' if the clip is not assigned.</summary>
        public static void PlayClipAt(AudioClip clip, string fallbackKey, Vector3 position)
        {
            if (Instance == null) return;
            if (clip != null) Instance.PlayClip(clip, 1f, 1f, position);
            else Instance.PlaySpatialSFX(fallbackKey, position);
        }

        /// <summary>
        /// A looping sound that stays on 'parent' until it is destroyed (an engine): full volume up to 'near' meters,
        /// silent from 'far' on. Null if there is no clip or it is muted in the library.
        /// </summary>
        public static AudioSource AttachLoop(string clipKey, Transform parent, float near, float far)
        {
            if (Instance == null || !Instance.audioLibrary.TryGetSfx(clipKey, out SfxEntry entry)) return null;
            AudioClip clip = entry.RandomClip();
            if (clip == null || entry.Volume <= 0f) return null;

            AudioSource source = Instance.CreateSource(clipKey);
            source.transform.SetParent(parent, false);
            source.minDistance = near;
            source.maxDistance = far;
            source.spatialBlend = 1f;
            source.loop = true;
            source.clip = clip;
            source.volume = entry.Volume;
            source.Play();
            return source;
        }

        public static void SetMusic(MusicTrackId track)
        {
            if (Instance != null) Instance.SetMusicTrack(track);
        }

        // ---------- setup ----------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateIfMissing()
        {
            if (Instance == null) new GameObject("AudioManager").AddComponent<AudioManager>();
        }

        protected override void Awake()
        {
            base.Awake();
            if (Instance != this) return;   // duplicate: Singleton.Awake already destroys it

            if (audioLibrary == null) audioLibrary = Resources.Load<AudioLibrarySO>(LibraryPath);
            if (audioLibrary == null)
            {
                Debug.LogWarning($"[AudioManager] No AudioLibrary asset at Resources/{LibraryPath}: the game stays silent.");
                audioLibrary = ScriptableObject.CreateInstance<AudioLibrarySO>();
            }

            voiceSource = CreateSource("Voice");
            for (int i = 0; i < musicSources.Length; i++)
            {
                musicSources[i] = CreateSource("Music " + i);
                musicSources[i].loop = true;
                SetMusicLevel(i, 0f);
            }

            effectSources = new AudioSource[EffectSources];
            for (int i = 0; i < effectSources.Length; i++) effectSources[i] = CreateSource("Effect " + i);
        }

        private AudioSource CreateSource(string sourceName)
        {
            var child = new GameObject(sourceName);
            child.transform.SetParent(transform, false);
            AudioSource source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = MinDistance;
            source.maxDistance = MaxDistance;
            source.dopplerLevel = 0f;
            return source;
        }

        private void Start()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            UISettings.OnMusicVolumeChanged += HandleMusicVolume;
            SetUpScene();

            bool inMenu = GameManager.Instance != null && GameManager.Instance.State == GameState.MainMenu;
            SetMusicTrack(inMenu ? MusicTrackId.Menu : MusicTrackId.Ambient);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UISettings.OnMusicVolumeChanged -= HandleMusicVolume;
            if (subscribedTo != null) subscribedTo.OnGameStateChanged -= HandleGameState;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode) => SetUpScene();

        private void SetUpScene()
        {
            if (subscribedTo == null && GameManager.Instance != null)
            {
                subscribedTo = GameManager.Instance;
                subscribedTo.OnGameStateChanged += HandleGameState;
            }

            foreach (Button button in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                button.onClick.RemoveListener(PlayClick);   // never twice on a button that survives the scene change
                button.onClick.AddListener(PlayClick);
            }

            PlayerController player = FindFirstObjectByType<PlayerController>();
            if (player != null && player.GetComponent<PlayerAudio>() == null) player.gameObject.AddComponent<PlayerAudio>();
        }

        private void PlayClick() => PlaySFX(SfxKeys.Click);

        // The boss music is started and stopped by the WaveDirector.
        private void HandleGameState(GameState state)
        {
            switch (state)
            {
                case GameState.Loading:
                    levelStarting = true;
                    break;
                case GameState.MainMenu:
                    levelStarting = false;
                    SetMusicTrack(MusicTrackId.Menu);
                    break;
                case GameState.Playing:
                case GameState.Tutorial:
                    if (!levelStarting) break;   // back from a pause: the music goes on
                    levelStarting = false;
                    SetMusicTrack(MusicTrackId.Ambient);
                    break;
                case GameState.Ending:
                    SetMusicTrack(MusicTrackId.None);   // only the alarm clock
                    break;
            }
        }

        // ---------- effects and voice ----------

        /// <summary>Plays a sound that has no place in the world (UI, the player himself).</summary>
        public void PlaySFX(string clipKey, float pitchVariation = 0f) => PlayEntry(clipKey, pitchVariation, null);

        /// <summary>Plays a sound at a point of the world: it gets quieter with the distance.</summary>
        public void PlaySpatialSFX(string clipKey, Vector3 position) => PlayEntry(clipKey, 0f, position);

        public void PlayVoiceTTS(string cueKey)
        {
            if (!audioLibrary.TryGetVoiceLine(cueKey, out VoiceLineEntry entry) || entry.clip == null) return;
            voiceSource.clip = entry.clip;   // a new line interrupts the previous one
            voiceSource.Play();
        }

        /// <summary>The sound of an attribute, or the common copy / paste / expire sound if it has none of its own.</summary>
        public void PlayPropertySFX(AttributeType type, PropertyAudioEvent audioEvent, Vector3? position = null)
        {
            if (audioLibrary.TryGetPropertySound(type, out PropertySoundEntry entry) && entry.ClipFor(audioEvent) != null)
            {
                PlayClip(entry.ClipFor(audioEvent), entry.Volume, 1f, position);
                return;
            }

            switch (audioEvent)
            {
                case PropertyAudioEvent.Scan: PlayEntry(SfxKeys.Copy, 0f, position); break;
                case PropertyAudioEvent.Paste: PlayEntry(SfxKeys.Paste, 0f, position); break;
                case PropertyAudioEvent.Expire: PlayEntry(SfxKeys.Expire, 0f, position); break;
            }
        }

        private void PlayEntry(string clipKey, float pitchVariation, Vector3? position, float near = MinDistance, float far = MaxDistance)
        {
            if (!audioLibrary.TryGetSfx(clipKey, out SfxEntry entry)) return;
            float pitch = entry.RandomPitch() + Random.Range(-pitchVariation, pitchVariation);
            PlayClip(entry.RandomClip(), entry.Volume, pitch, position, near, far);
        }

        private void PlayClip(AudioClip clip, float volume, float pitch, Vector3? position, float near = MinDistance, float far = MaxDistance)
        {
            if (clip == null || volume <= 0f) return;   // no clip yet, or muted in the library
            if (position.HasValue && Time.timeSinceLevelLoad < SettleTime) return;

            AudioSource source = NextEffectSource();
            source.transform.position = position ?? Vector3.zero;
            source.spatialBlend = position.HasValue ? 1f : 0f;
            source.minDistance = near;      // the sources are shared: always set
            source.maxDistance = far;
            source.clip = clip;
            source.volume = volume;
            source.pitch = pitch;
            source.Play();
        }

        /// <summary>A free source or, if all of them are playing, the next one in turn.</summary>
        private AudioSource NextEffectSource()
        {
            for (int i = 0; i < effectSources.Length; i++)
            {
                nextEffect = (nextEffect + 1) % effectSources.Length;
                if (!effectSources[nextEffect].isPlaying) return effectSources[nextEffect];
            }
            nextEffect = (nextEffect + 1) % effectSources.Length;
            return effectSources[nextEffect];
        }

        // ---------- music ----------

        /// <summary>Fades to another track (None = silence). Asking for the track that is already playing does nothing.</summary>
        public void SetMusicTrack(MusicTrackId track)
        {
            if (track == currentTrack) return;

            audioLibrary.TryGetMusicTrack(track, out MusicTrackEntry next);
            if (track == MusicTrackId.Boss && next.clip == null) return;   // no boss music yet: the ambient one goes on

            currentTrack = track;
            if (crossFade != null) StopCoroutine(crossFade);
            crossFade = StartCoroutine(CrossFadeRoutine(next));
        }

        /// <summary>Uses unscaled time: the music also fades while the game is paused.</summary>
        private IEnumerator CrossFadeRoutine(MusicTrackEntry next)
        {
            // If a fade was interrupted both sources are playing: the quieter one is replaced.
            int from = musicLevels[0] >= musicLevels[1] ? 0 : 1;
            int to = 1 - from;

            float duration = next.crossFadeDuration > 0f ? next.crossFadeDuration : DefaultFade;
            float fromLevel = musicLevels[from];
            float toLevel = next.clip != null ? next.Volume : 0f;

            musicSources[to].Stop();
            SetMusicLevel(to, 0f);
            musicSources[to].clip = next.clip;
            if (next.clip != null) musicSources[to].Play();
            if (next.snapshot != null) next.snapshot.TransitionTo(duration);

            for (float t = 0f; t < duration; t += Mathf.Min(Time.unscaledDeltaTime, MaxFadeStep))
            {
                SetMusicLevel(from, Mathf.Lerp(fromLevel, 0f, t / duration));
                SetMusicLevel(to, Mathf.Lerp(0f, toLevel, t / duration));
                yield return null;
            }

            musicSources[from].Stop();
            SetMusicLevel(from, 0f);
            SetMusicLevel(to, toLevel);
            crossFade = null;
        }

        private void SetMusicLevel(int index, float level)
        {
            musicLevels[index] = level;
            musicSources[index].volume = level * UISettings.MusicVolume;
        }

        /// <summary>The slider of the Options panel has moved: heard at once, also in the middle of a fade.</summary>
        private void HandleMusicVolume(float value)
        {
            for (int i = 0; i < musicSources.Length; i++) SetMusicLevel(i, musicLevels[i]);
        }
    }
}
