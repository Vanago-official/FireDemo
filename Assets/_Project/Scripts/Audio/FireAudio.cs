using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.Audio
{
    /// <summary>
    /// Звук вогню на кожній машині зі стану <see cref="FireSystem"/> (мережевий стан вузлів, без нового трафіку):
    /// кілька петель горіння стоять на найближчих до слухача скупченнях вогню (гучність — від їхньої сили),
    /// а переходи стану вузлів дають «вух» займання і шипіння гасіння.
    /// Вузлів сотні — стан переглядається не щокадру, а раз на <see cref="_scanInterval"/>.
    /// </summary>
    public sealed class FireAudio : MonoBehaviour
    {
        [SerializeField] GameContext _context;
        [SerializeField] FireSystem _fire;
        [Tooltip("Скільки петель горіння одночасно (найближчі скупчення).")]
        [SerializeField, Range(1, 8)] int _loops = 4;
        [Tooltip("Розмір клітинки, в яку збираються вузли одного скупчення, м.")]
        [SerializeField, Min(1f)] float _clusterSize = 4f;
        [Tooltip("Сила скупчення (сума інтенсивностей), за якої петля грає на повну.")]
        [SerializeField, Min(0.1f)] float _fullVolumeWeight = 6f;
        [Tooltip("Як часто переглядати стан вузлів, с.")]
        [SerializeField, Min(0.05f)] float _scanInterval = 0.2f;
        [Tooltip("Звуків займання / гасіння за один перегляд — не більше (решта мовчить).")]
        [SerializeField, Min(1)] int _eventsPerScan = 2;
        [Tooltip("Швидкість, з якою петля переїжджає до нового центру скупчення, 1/с.")]
        [SerializeField, Min(0.1f)] float _followRate = 3f;

        readonly Dictionary<(int, int, int), (Vector3 sum, float weight)> _clusters = new();
        readonly List<(Vector3 center, float weight, float score)> _ranked = new();
        readonly List<int> _ignited = new(), _extinguished = new();
        FireNodeState[] _previous = new FireNodeState[0];
        ISoundLoop[] _loopHandles;
        Vector3[] _loopPositions;
        float _nextScan;

        void OnDisable()
        {
            if (_loopHandles == null) return;
            foreach (var loop in _loopHandles) loop?.Release();
            _loopHandles = null;
        }

        void Update()
        {
            var sounds = _context != null ? _context.Sounds : null;
            if (sounds == null || _fire == null || !_fire.IsSpawned) return;
            if (_loopHandles == null) CreateLoops(sounds);
            if (_loopHandles == null) return;

            float dt = Time.deltaTime;
            if (Time.time >= _nextScan)
            {
                _nextScan = Time.time + _scanInterval;
                Scan(sounds);
            }

            // Петлі плавно їдуть до своїх скупчень.
            float k = 1f - Mathf.Exp(-_followRate * dt);
            for (int i = 0; i < _loopHandles.Length; i++)
            {
                var loop = _loopHandles[i];
                if (loop == null) continue;
                loop.Position = Vector3.Lerp(loop.Position, _loopPositions[i], k);
            }
        }

        void CreateLoops(ISoundPlayer sounds)
        {
            _loopHandles = new ISoundLoop[_loops];
            _loopPositions = new Vector3[_loops];
            for (int i = 0; i < _loops; i++)
            {
                _loopHandles[i] = sounds.StartLoop(SoundId.FireLoop, null);
                if (_loopHandles[i] == null)
                {
                    _loopHandles = null;
                    return;
                }
            }
        }

        void Scan(ISoundPlayer sounds)
        {
            int count = _fire.NodeCount;
            // Кількість вузлів змінилась (предмет з'явився / зник) — індекси зсунулись, тож без звуків переходів.
            // Поза раундом (скидання світу) переходи не озвучуємо.
            var game = _context.GameState;
            bool fresh = _previous.Length != count || (game != null && game.IsSpawned && game.State != GameState.Playing);
            if (_previous.Length != count) _previous = new FireNodeState[count];

            _clusters.Clear();
            _ignited.Clear();
            _extinguished.Clear();
            for (int i = 0; i < count; i++)
            {
                var state = _fire.GetNodeState(i, out float intensity);
                if (!fresh && state != _previous[i])
                {
                    if (state == FireNodeState.Burning) _ignited.Add(i);
                    else if (state == FireNodeState.Intact && _previous[i] == FireNodeState.Burning) _extinguished.Add(i);
                }
                _previous[i] = state;
                if (state != FireNodeState.Burning) continue;

                var position = _fire.NodePosition(i);
                var key = (Mathf.FloorToInt(position.x / _clusterSize), Mathf.FloorToInt(position.y / 3f),
                    Mathf.FloorToInt(position.z / _clusterSize));
                float weight = Mathf.Max(0.2f, intensity);
                _clusters.TryGetValue(key, out var c);
                _clusters[key] = (c.sum + position * weight, c.weight + weight);
            }

            var listener = ListenerPosition();
            PlayEvents(sounds, _ignited, SoundId.FireIgnite, listener);
            PlayEvents(sounds, _extinguished, SoundId.FireSizzle, listener);

            _ranked.Clear();
            foreach (var c in _clusters.Values)
            {
                var center = c.sum / c.weight;
                _ranked.Add((center, c.weight, c.weight / (1f + (center - listener).sqrMagnitude / 25f)));
            }
            _ranked.Sort((a, b) => b.score.CompareTo(a.score));

            for (int i = 0; i < _loopHandles.Length; i++)
            {
                var loop = _loopHandles[i];
                if (i < _ranked.Count)
                {
                    // Петля, що щойно ввімкнулась, з'являється одразу на місці, а не їде через пів карти.
                    if (loop.Volume <= 0.01f) loop.Position = _ranked[i].center;
                    _loopPositions[i] = _ranked[i].center;
                    float strength = Mathf.Clamp01(_ranked[i].weight / _fullVolumeWeight);
                    loop.Volume = Mathf.Lerp(0.35f, 1f, strength);
                    loop.Pitch = Mathf.Lerp(1.1f, 0.9f, strength);
                }
                else
                {
                    loop.Volume = 0f;
                }
            }
        }

        // Найближчі до слухача з подій перегляду.
        void PlayEvents(ISoundPlayer sounds, List<int> nodes, SoundId id, Vector3 listener)
        {
            if (nodes.Count == 0) return;
            nodes.Sort((a, b) => (_fire.NodePosition(a) - listener).sqrMagnitude
                .CompareTo((_fire.NodePosition(b) - listener).sqrMagnitude));
            int n = Mathf.Min(_eventsPerScan, nodes.Count);
            for (int i = 0; i < n; i++) sounds.Play(id, _fire.NodePosition(nodes[i]));
        }

        Vector3 ListenerPosition()
        {
            var cam = _context.MainCamera;
            return cam != null ? cam.transform.position : transform.position;
        }
    }
}
