using System.Collections.Generic;
using FireDemo.Core;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Програвач звуків машини (<see cref="ISoundPlayer"/>): пул AudioSource для разових звуків і петель.
    /// Лежить на <c>[Network]</c> поруч із <see cref="GameContext"/> і реєструється в ньому.
    /// Звук далі за <see cref="SoundEntry.MaxDistance"/> від камери не грається; коли голоси скінчились —
    /// витісняється найменш важливий і найтихіший (<see cref="SoundRules.ChooseVoice"/>).
    /// Нічого не синхронізує.
    /// </summary>
    public sealed class SoundPool : MonoBehaviour, ISoundPlayer
    {
        [SerializeField] GameContext _context;
        [SerializeField] SoundLibrary _library;

        // Разові звуки.
        AudioSource[] _voices;
        bool[] _busy;
        int[] _priority;
        float[] _audibility;

        // Петлі.
        readonly List<Loop> _loops = new();
        readonly Stack<AudioSource> _freeLoopSources = new();
        int _loopSourcesCreated;

        readonly Dictionary<SoundId, float> _lastPlayed = new();
        readonly Dictionary<SoundId, int> _lastVariant = new();
        AnimationCurve _rolloff;

        public SoundLibrary Library => _library;

        void Awake()
        {
            if (_library == null)
            {
                Debug.LogWarning("[Audio] SoundPool has no SoundLibrary — sounds are off");
                return;
            }
            _rolloff = BuildRolloffCurve();
            int count = _library.OneShotVoices;
            _voices = new AudioSource[count];
            _busy = new bool[count];
            _priority = new int[count];
            _audibility = new float[count];
            for (int i = 0; i < count; i++) _voices[i] = CreateSource($"Voice {i}");
            for (int i = 0; i < _library.LoopVoices; i++) _freeLoopSources.Push(CreateSource($"Loop {i}", true));
            _loopSourcesCreated = _library.LoopVoices;
            if (_context != null) _context.Sounds = this;
        }

        void OnDestroy()
        {
            if (_context != null && ReferenceEquals(_context.Sounds, this)) _context.Sounds = null;
        }

        AudioSource CreateSource(string sourceName, bool loop = false)
        {
            var go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, _rolloff);
            return source;
        }

        static AnimationCurve BuildRolloffCurve()
        {
            const int samples = 12;
            var keys = new Keyframe[samples + 1];
            for (int i = 0; i <= samples; i++)
            {
                float x = i / (float)samples;
                keys[i] = new Keyframe(x, SoundRules.Rolloff(x));
            }
            var curve = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }

        Vector3 ListenerPosition()
        {
            var cam = _context != null ? _context.MainCamera : null;
            return cam != null ? cam.transform.position : Vector3.zero;
        }

        // ================= Разові звуки =================

        public void Play(SoundId id, Vector3 position, float volume = 1f, float pitch = 1f) =>
            PlayInternal(id, position, volume, pitch, false);

        public void Play2D(SoundId id, float volume = 1f) => PlayInternal(id, Vector3.zero, volume, 1f, true);

        void PlayInternal(SoundId id, Vector3 position, float volume, float pitch, bool force2D)
        {
            if (_voices == null || id == SoundId.None) return;
            var entry = _library.Get(id);
            if (entry == null || entry.Clips.Length == 0) return;

            float now = Time.unscaledTime;
            float last = _lastPlayed.TryGetValue(id, out var t) ? t : float.NegativeInfinity;
            if (!SoundRules.CooldownPassed(now, last, entry.Cooldown)) return;

            float spatial = force2D ? 0f : entry.Spatial;
            float gain = entry.Volume * volume * _library.MasterVolume;
            float distance = spatial > 0f ? Vector3.Distance(position, ListenerPosition()) : 0f;
            float audibility = SoundRules.Audibility(gain, distance, entry.MaxDistance, spatial);
            if (audibility <= 0.002f) return;

            RefreshBusy();
            int voice = SoundRules.ChooseVoice(_busy, _priority, _audibility, entry.Priority, audibility);
            if (voice < 0) return;

            var clip = PickClip(entry);
            if (clip == null) return;
            var source = _voices[voice];
            source.Stop();
            source.transform.position = position;
            source.clip = clip;
            source.volume = gain;
            source.pitch = Random.Range(entry.Pitch.x, entry.Pitch.y) * pitch;
            source.spatialBlend = spatial;
            source.maxDistance = entry.MaxDistance;
            source.priority = entry.Priority;
            source.Play();

            _busy[voice] = true;
            _priority[voice] = entry.Priority;
            _audibility[voice] = audibility;
            _lastPlayed[id] = now;
        }

        AudioClip PickClip(SoundEntry entry)
        {
            int previous = _lastVariant.TryGetValue(entry.Id, out var p) ? p : -1;
            int index = SoundRules.PickVariant(entry.Clips.Length, previous, Random.value);
            if (index < 0) return null;
            _lastVariant[entry.Id] = index;
            return entry.Clips[index];
        }

        void RefreshBusy()
        {
            for (int i = 0; i < _voices.Length; i++) _busy[i] = _voices[i].isPlaying;
        }

        // ================= Петлі =================

        public ISoundLoop StartLoop(SoundId id, Transform target)
        {
            if (_voices == null) return null;
            var entry = _library.Get(id);
            if (entry == null || entry.Clips.Length == 0) return null;
            var loop = new Loop(this, entry, target, PickClip(entry));
            _loops.Add(loop);
            return loop;
        }

        AudioSource RentLoopSource()
        {
            if (_freeLoopSources.Count > 0) return _freeLoopSources.Pop();
            if (_loopSourcesCreated >= _library.LoopVoices * 2) return null;
            _loopSourcesCreated++;
            return CreateSource($"Loop {_loopSourcesCreated - 1}", true);
        }

        void ReturnLoopSource(AudioSource source)
        {
            source.Stop();
            source.clip = null;
            _freeLoopSources.Push(source);
        }

        void LateUpdate()
        {
            if (_voices == null) return;
            float dt = Time.unscaledDeltaTime;
            var listener = ListenerPosition();
            for (int i = _loops.Count - 1; i >= 0; i--)
            {
                if (!_loops[i].Tick(dt, listener))
                    _loops.RemoveAt(i);
            }
        }

        /// <summary>
        /// Петля. Джерело береться з пулу, лише коли петлю чутно, і віддається, коли вона затихла
        /// чи пішла за межу чутності, — тож сотня тихих петель не займає голосів.
        /// </summary>
        sealed class Loop : ISoundLoop
        {
            readonly SoundPool _pool;
            readonly SoundEntry _entry;
            readonly Transform _target;
            readonly bool _hasTarget;
            readonly AudioClip _clip;
            AudioSource _source;
            float _volume, _pitch = 1f;
            bool _released;

            public float Volume { get; set; }
            public float Pitch { get; set; } = 1f;
            public Vector3 Position { get; set; }

            public Loop(SoundPool pool, SoundEntry entry, Transform target, AudioClip clip)
            {
                _pool = pool;
                _entry = entry;
                _target = target;
                _hasTarget = target != null;
                _clip = clip;
                if (_hasTarget) Position = target.position;
            }

            public void Release() => _released = true;

            /// <summary>false — петля завершилась і її треба прибрати.</summary>
            public bool Tick(float dt, Vector3 listener)
            {
                // Ціль знищено — згасаємо.
                if (_hasTarget && _target == null) _released = true;
                else if (_hasTarget) Position = _target.position;

                float targetVolume = _released ? 0f : Mathf.Max(0f, Volume);
                _volume = SoundRules.Approach(_volume, targetVolume, _pool._library.LoopVolumeRate, dt);
                _pitch = SoundRules.Approach(_pitch, Pitch, _pool._library.LoopPitchRate, dt);

                float gain = _volume * _entry.Volume * _pool._library.MasterVolume;
                float distance = Vector3.Distance(Position, listener);
                bool audible = SoundRules.Audibility(gain, distance, _entry.MaxDistance, _entry.Spatial) > 0.001f;

                if (audible && _source == null)
                {
                    _source = _pool.RentLoopSource();
                    if (_source != null)
                    {
                        _source.clip = _clip;
                        _source.spatialBlend = _entry.Spatial;
                        _source.maxDistance = _entry.MaxDistance;
                        _source.priority = _entry.Priority;
                        _source.time = Random.Range(0f, _clip.length * 0.9f);
                        _source.Play();
                    }
                }
                else if (!audible && _source != null)
                {
                    _pool.ReturnLoopSource(_source);
                    _source = null;
                }

                if (_source != null)
                {
                    _source.transform.position = Position;
                    _source.volume = gain;
                    _source.pitch = _pitch;
                }

                if (_released && _volume <= 0f)
                {
                    if (_source != null) _pool.ReturnLoopSource(_source);
                    _source = null;
                    return false;
                }
                return true;
            }
        }
    }
}
