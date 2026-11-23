using System.Collections.Generic;
using FireDemo.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Mission
{
    /// <summary>
    /// Програвач коротких катсцен посеред гри (<see cref="ICutscenePlayer"/>): обвал стелі, Ansul, фінал.
    /// Сервер пише id і серверний час старту; кожна машина сама рахує кадр і веде камеру сцени
    /// по точках <see cref="CutsceneDef"/> (From → To, погляд на LookAt), потім повертає камеру в голову гравця.
    /// Кіношні смуги — у UI місії.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed class CutscenePlayer : NetworkBehaviour, ICutscenePlayer, ICinematicState
    {
        [SerializeField] GameContext _context;
        [Tooltip("Корінь рівня — тут шукаються всі CutsceneDef (і ті, що додали інші фічі).")]
        [SerializeField] Transform _levelRoot;
        [Tooltip("Катсцени, знайдені білдером (на випадок, якщо рівень без кореня).")]
        [SerializeField] CutsceneDef[] _defs = new CutsceneDef[0];
        [Tooltip("Кіношні смуги згори й знизу.")]
        [SerializeField] RectTransform _barTop;
        [SerializeField] RectTransform _barBottom;
        [SerializeField] float _barHeight = 110f;
        [Tooltip("Політ камери назад у голову після катсцени, с.")]
        [SerializeField, Min(0.05f)] float _returnDuration = 0.8f;

        readonly NetworkVariable<FixedString64Bytes> _id = new();
        readonly NetworkVariable<double> _start = new(-1);

        readonly Dictionary<string, Shots> _byId = new();
        Pose _lastPose;
        bool _hasPose;
        float _bars;

        /// <summary>Кешовані точки кадрів однієї катсцени.</summary>
        sealed class Shots
        {
            public CutsceneDef Def;
            public Transform[] From, To, LookAt;
        }

        // Стан на цій машині (рахується в Update).
        Shots _current;
        int _shot = -1;
        float _shotProgress;
        float _returnProgress = -1f;

        public bool IsPlaying => _current != null;
        public string CurrentId => _current != null ? _current.Def.Id : null;

        void Awake() => Collect();

        void Collect()
        {
            _byId.Clear();
            var list = new List<CutsceneDef>(_defs);
            if (_levelRoot != null) list.AddRange(_levelRoot.GetComponentsInChildren<CutsceneDef>(true));
            foreach (var def in list)
            {
                if (def == null || string.IsNullOrEmpty(def.Id) || _byId.ContainsKey(def.Id)) continue;
                int count = def.ShotDurations != null ? def.ShotDurations.Length : 0;
                var shots = new Shots { Def = def, From = new Transform[count], To = new Transform[count], LookAt = new Transform[count] };
                for (int i = 0; i < count; i++)
                {
                    shots.From[i] = def.transform.Find($"Shot{i}_From");
                    shots.To[i] = def.transform.Find($"Shot{i}_To");
                    shots.LookAt[i] = def.transform.Find($"Shot{i}_LookAt");
                }
                _byId[def.Id] = shots;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (_context != null)
            {
                _context.Cutscenes = this;
                _context.AddCinematic(this);
            }
            if (!IsServer) return;
            _start.Value = -1;
            GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (_context != null)
            {
                if (ReferenceEquals(_context.Cutscenes, this)) _context.Cutscenes = null;
                _context.RemoveCinematic(this);
            }
            _current = null;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
        }

        /// <summary>[Server] Запустити катсцену за id для всіх.</summary>
        public void PlayServer(string cutsceneId)
        {
            if (!IsServer)
            {
                Debug.LogError("[Mission] PlayServer called on client");
                return;
            }
            if (string.IsNullOrEmpty(cutsceneId) || !_byId.ContainsKey(cutsceneId))
            {
                Debug.LogError($"[Mission] Unknown cutscene '{cutsceneId}'");
                return;
            }
            _id.Value = new FixedString64Bytes(cutsceneId);
            _start.Value = NetworkManager.ServerTime.Time;
            Debug.Log($"[Mission] Cutscene '{cutsceneId}' started");
        }

        /// <summary>Тривалість катсцени за id (0 — немає).</summary>
        public float DurationOf(string cutsceneId) =>
            cutsceneId != null && _byId.TryGetValue(cutsceneId, out var s) ? s.Def.TotalDuration : 0f;

        void HandleRoundReset() => _start.Value = -1;

        void Update()
        {
            _current = null;
            _shot = -1;
            _returnProgress = -1f;
            if (!IsSpawned || _start.Value < 0) return;
            if (!_byId.TryGetValue(_id.Value.ToString(), out var shots)) return;
            double elapsed = NetworkManager.ServerTime.Time - _start.Value;
            if (MissionRules.ShotAt(shots.Def.ShotDurations, elapsed, out _shot, out _shotProgress))
            {
                _current = shots;
                return;
            }
            double after = elapsed - shots.Def.TotalDuration;
            if (after >= 0 && after < _returnDuration && shots.Def.LockControls && _hasPose)
            {
                _current = shots;
                _returnProgress = (float)(after / _returnDuration);
            }
        }

        void LateUpdate()
        {
            UpdateBars();
            var camera = _context != null ? _context.MainCamera : null;
            if (camera == null || _current == null || !_current.Def.LockControls) return;
            var t = camera.transform;
            if (_shot >= 0)
            {
                _lastPose = Evaluate(_current, _shot, MissionRules.EaseInOut(_shotProgress), t);
                _hasPose = true;
                t.SetPositionAndRotation(_lastPose.position, _lastPose.rotation);
                return;
            }
            // Повернення: камера — дитина голови гравця; летимо з останнього кадру в голову.
            if (_returnProgress >= 0f && t.parent != null)
            {
                float k = MissionRules.EaseInOut(_returnProgress);
                var head = t.parent;
                t.SetPositionAndRotation(Vector3.Lerp(_lastPose.position, head.position, k),
                    Quaternion.Slerp(_lastPose.rotation, head.rotation, k));
            }
        }

        static Pose Evaluate(Shots s, int i, float k, Transform fallback)
        {
            var from = s.From[i];
            if (from == null) return new Pose(fallback.position, fallback.rotation);
            var to = s.To[i] != null ? s.To[i] : from;
            var position = Vector3.Lerp(from.position, to.position, k);
            var lookAt = s.LookAt[i];
            var rotation = lookAt != null && (lookAt.position - position).sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(lookAt.position - position, Vector3.up)
                : Quaternion.Slerp(from.rotation, to.rotation, k);
            return new Pose(position, rotation);
        }

        void UpdateBars()
        {
            float target = _current != null && _shot >= 0 && _current.Def.LockControls ? 1f : 0f;
            _bars = Mathf.MoveTowards(_bars, target, Time.deltaTime * 2.5f);
            float height = _barHeight * MissionRules.EaseInOut(_bars);
            if (_barTop != null) _barTop.sizeDelta = new Vector2(0f, height);
            if (_barBottom != null) _barBottom.sizeDelta = new Vector2(0f, height);
        }

        // ---------- ICinematicState ----------
        public bool ControlsLocked => _current != null && _current.Def.LockControls;
        public bool OwnsCamera => _current != null && _current.Def.LockControls;
        public float CameraShake => _current != null && _shot >= 0 ? _current.Def.Shake : 0f;
    }
}
