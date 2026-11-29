using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Interaction;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Building
{
    /// <summary>
    /// Важіль Ansul (система пожежогасіння поверху): E — вмикає спринклери на стелі. Катсцена → спринклери
    /// ллють справжню воду (<see cref="PuddleSystem"/>) і гасять усі групи вогню поверху назавжди.
    /// Обірвані дроти на підлозі (<see cref="FallenWire"/>) роблять цю воду смертельною, поки струм не вимкнуть.
    /// Стан — час натиску (серверний); краплі, звук, положення важеля кожна машина рахує сама.
    /// </summary>
    public sealed class AnsulLever : NetworkBehaviour, IInteractable, ICheckpointState
    {
        [SerializeField] BuildingConfig _config;
        [Tooltip("Поверх (для гасіння груп і подій місії).")]
        [SerializeField, Min(1)] int _floor = 2;
        [Tooltip("Катсцена, що грає на натиск (CutsceneDef id).")]
        [SerializeField] string _cutsceneId = "ansul_f2";
        [Tooltip("Ручка важеля (обертається навколо X).")]
        [SerializeField] Transform _handle;
        [SerializeField] float _handleAngle = 70f;
        [Tooltip("Головки спринклерів під стелею (forward — униз не обов'язково).")]
        [SerializeField] Transform[] _heads = new Transform[0];
        [Tooltip("Краплі під кожною головкою (локальний візуал).")]
        [SerializeField] ParticleSystem[] _drops = new ParticleSystem[0];
        [Tooltip("Кути зони поверху, яку заливають спринклери (охолодження).")]
        [SerializeField] Transform _areaMin, _areaMax;
        [SerializeField] FireSystem _fire;
        [SerializeField] PuddleSystem _puddles;
        [Tooltip("Калюжі у вузьких місцях (статичні, без фізики рідини). Є — спринклери не ллють фізичні калюжі.")]
        [SerializeField] AnsulPool[] _pools = new AnsulPool[0];

        readonly NetworkVariable<double> _pulledAt = new(-1.0);

        bool _extinguished;
        float _tickTimer;
        bool _showSpray;
        ISoundLoop _loop;

        bool Pulled => _pulledAt.Value >= 0.0;

        public string Prompt => Pulled ? string.Empty : "Потягнути Ansul (спринклери)";
        public bool CanInteract => IsSpawned && !Pulled;

        public override void OnNetworkSpawn()
        {
            _pulledAt.OnValueChanged += HandlePulledChanged;
            if (IsServer)
            {
                _pulledAt.Value = -1.0;
                GameEvents.RoundReset += HandleRoundReset;
            }
            ApplyHandle();
        }

        public override void OnNetworkDespawn()
        {
            _pulledAt.OnValueChanged -= HandlePulledChanged;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
            _loop?.Release();
            _loop = null;
        }

        public void Interact(InteractionContext context)
        {
            if (!IsServer || Pulled) return;
            _pulledAt.Value = NetworkManager.ServerTime.Time;
            _extinguished = false;
            Debug.Log($"[Building] Ansul pulled on floor {_floor} by player {context.ClientId}");
            var ctx = BuildingNet.Context(this);
            if (_config.AnsulCutscene && ctx != null && ctx.Cutscenes != null && !string.IsNullOrEmpty(_cutsceneId))
                ctx.Cutscenes.PlayServer(_cutsceneId);
        }

        void HandleRoundReset()
        {
            _pulledAt.Value = -1.0;
            _extinguished = false;
        }

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => (_pulledAt.Value, _extinguished);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var (pulledAt, extinguished) = ((double, bool))state;
            _pulledAt.Value = context.ShiftTime(pulledAt);
            _extinguished = extinguished;
            _tickTimer = 0f;
        }

        void HandlePulledChanged(double previous, double current)
        {
            ApplyHandle();
            if (current >= 0.0 && previous < 0.0) this.PlaySound(SoundId.LeverPull, transform.position);
        }

        void ApplyHandle()
        {
            if (_handle != null) _handle.localRotation = Quaternion.Euler(Pulled ? _handleAngle : -_handleAngle * 0.3f, 0f, 0f);
        }

        /// <summary>Секунд від старту спринклерів (від'ємне — ще не почали; NaN — важіль не тягнули).</summary>
        public float SinceSprayStart()
        {
            if (!Pulled || NetworkManager == null) return float.NaN;
            return (float)(NetworkManager.ServerTime.Time - _pulledAt.Value) - (_config != null ? _config.SprinklerDelay : 1.5f);
        }

        void Update()
        {
            if (!IsSpawned || _config == null) return;
            float since = SinceSprayStart();
            bool spraying = !float.IsNaN(since) && since >= 0f && since < _config.SprinklerDuration;
            UpdateVisuals(spraying);
            if (!IsServer || !spraying) return;

            if (!_extinguished)
            {
                _extinguished = true;
                if (_fire != null && _fire.Groups != null) _fire.Groups.ExtinguishFloor(_floor);
                MissionEvents.RaiseSprinklersTriggered(_floor);
            }

            _tickTimer += Time.deltaTime;
            if (_tickTimer < _config.SprinklerTick) return;
            float dt = _tickTimer;
            _tickTimer = 0f;
            Spray(dt);
        }

        // [Server] Вода з головок і охолодження всього поверху.
        void Spray(float dt)
        {
            if (_puddles != null && _pools.Length == 0)
            {
                foreach (var head in _heads)
                {
                    if (head == null) continue;
                    _puddles.EmitStream(head.position, Vector3.down * _config.SprinklerDropSpeed,
                        _config.SprinklerWaterPerSecond * dt, dt, 1.4f);
                }
            }
            if (_fire == null || _areaMin == null || _areaMax == null) return;
            var min = Vector3.Min(_areaMin.position, _areaMax.position);
            var max = Vector3.Max(_areaMin.position, _areaMax.position);
            float step = _config.SprinklerCoolingStep;
            float y = min.y + 0.3f;
            for (float x = min.x + step * 0.5f; x < max.x; x += step)
            for (float z = min.z + step * 0.5f; z < max.z; z += step)
                _fire.ApplyCooling(new Vector3(x, y, z), step * 0.8f, _config.SprinklerCoolingPerSecond * dt, CoolingAgent.Water);
        }

        void UpdateVisuals(bool spraying)
        {
            if (spraying != _showSpray)
            {
                _showSpray = spraying;
                foreach (var drops in _drops)
                {
                    if (drops == null) continue;
                    if (spraying) drops.Play(true);
                    else drops.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }
            if (_loop == null && spraying && _heads.Length > 0 && _heads[0] != null)
                _loop = this.Sounds().StartLoopOrNull(SoundId.SprinklerLoop, _heads[_heads.Length / 2]);
            if (_loop != null) _loop.Volume = spraying ? 1f : 0f;
        }
    }
}
