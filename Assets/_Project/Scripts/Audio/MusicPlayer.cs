using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Музика цієї машини (<see cref="IMusicPlayer"/>): два 2D-джерела з кросфейдом. Лежить на <c>[Network]</c>
    /// поруч із <see cref="GameContext"/> і <see cref="NetworkManager"/>, реєструється в <see cref="GameContext.Music"/>.
    /// Сам вмикає ambient у меню і тишу на вході в гру / при поверненні в лобі (<see cref="MusicRules.AutoTrack"/>);
    /// решту треків вмикають сценарій і місія. Загальна гучність — через <see cref="AudioListener.volume"/> (налаштування).
    /// Нічого не синхронізує: кожна машина вирішує сама зі стану гри.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour, IMusicPlayer
    {
        [System.Serializable]
        struct TrackClip
        {
            public MusicTrack Track;
            public AudioClip Clip;
            [Range(0f, 1f)] public float Volume;
        }

        [SerializeField] GameContext _context;
        [SerializeField] TrackClip[] _tracks = new TrackClip[0];
        [Tooltip("Загальна гучність музики відносно звуків.")]
        [SerializeField, Range(0f, 1f)] float _masterVolume = 0.55f;

        AudioSource _a, _b;
        AudioSource _incoming, _outgoing;
        float _incomingWeight = 1f, _outgoingWeight;
        float _incomingVolume, _outgoingVolume, _fade = 1.5f;
        NetworkManager _network;
        bool _wasRunning;
        GameState? _previousState;
        bool _initialized;

        public MusicTrack Current { get; private set; } = MusicTrack.None;

        void Awake()
        {
            _a = CreateSource("MusicA");
            _b = CreateSource("MusicB");
            _incoming = _a;
            _outgoing = _b;
            _network = GetComponent<NetworkManager>();
        }

        void OnEnable()
        {
            if (_context != null) _context.Music = this;
        }

        void OnDisable()
        {
            if (_context != null && ReferenceEquals(_context.Music, this)) _context.Music = null;
        }

        AudioSource CreateSource(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.priority = 0;
            source.volume = 0f;
            source.ignoreListenerPause = true;
            return source;
        }

        public void Play(MusicTrack track, float fadeSeconds = 1.5f)
        {
            if (track == Current) return;
            Current = track;
            _fade = Mathf.Max(0f, fadeSeconds);

            // Нове — у вільне джерело; поточне стає тим, що згасає (з тієї гучності, яку мало).
            (_incoming, _outgoing) = (_outgoing, _incoming);
            _outgoingWeight = _incomingWeight;
            _outgoingVolume = _incomingVolume;
            _incomingWeight = 0f;
            _incoming.Stop();
            _incoming.clip = null;
            _incomingVolume = 0f;

            if (track != MusicTrack.None && TryGet(track, out var clip, out float volume))
            {
                _incoming.clip = clip;
                _incomingVolume = volume;
                _incoming.Play();
            }
            Debug.Log($"[Audio] Music -> {track}");
        }

        bool TryGet(MusicTrack track, out AudioClip clip, out float volume)
        {
            foreach (var t in _tracks)
            {
                if (t.Track != track || t.Clip == null) continue;
                clip = t.Clip;
                volume = t.Volume <= 0f ? 1f : t.Volume;
                return true;
            }
            clip = null;
            volume = 0f;
            Debug.LogWarning($"[Audio] No music clip for {track}");
            return false;
        }

        void Update()
        {
            UpdateAuto();
            (_incomingWeight, _outgoingWeight) = MusicRules.Crossfade(_incomingWeight, _outgoingWeight, Time.unscaledDeltaTime, _fade);
            _incoming.volume = _incomingWeight * _incomingVolume * _masterVolume;
            _outgoing.volume = _outgoingWeight * _outgoingVolume * _masterVolume;
            if (_outgoingWeight <= 0f && _outgoing.isPlaying) _outgoing.Stop();
        }

        void UpdateAuto()
        {
            bool running = _network != null && _network.IsListening;
            var gameState = _context != null ? _context.GameState : null;
            GameState? state = running && gameState != null && gameState.IsSpawned ? gameState.State : null;
            MusicTrack? auto;
            if (!_initialized)
            {
                _initialized = true;
                auto = running ? MusicTrack.None : MusicTrack.MenuAmbient;
            }
            else
            {
                auto = MusicRules.AutoTrack(_wasRunning, running, _previousState, state);
            }
            if (auto.HasValue) Play(auto.Value, auto.Value == MusicTrack.MenuAmbient ? 2.5f : 1.2f);
            _wasRunning = running;
            _previousState = state;
        }
    }
}
