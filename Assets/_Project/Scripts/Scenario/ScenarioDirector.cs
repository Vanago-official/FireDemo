using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Health;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Мережевий адаптер <see cref="ScenarioTimeline"/>: вступ раунду (натовп, ракета, вибух, реакція, катсцена).
    /// Сервер пише лише час старту вступу і прапорець «пропущено»; кожна машина сама рахує
    /// поточний <see cref="Frame"/> за серверним часом — натовп, ракета, машини й камера рухаються локально.
    /// Сервер у мить влучання піднімає <see cref="MissionEvents.MissileImpact"/> (вогонь запалюють групи вогню)
    /// і збиває гравців ударною хвилею (за відстанню — пізніше й слабше).
    /// Музика: під час вступу — тиша, коли керування повертається — енергійний трек (локально на кожній машині).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class ScenarioDirector : NetworkBehaviour, ICinematicState
    {
        [SerializeField] ScenarioConfig _config;
        [SerializeField] GameContext _context;
        [Tooltip("Точка влучання ракети: на фасаді, forward — назовні.")]
        [SerializeField] Transform _explosionPoint;

        // Серверний час старту вступу; від'ємне — вступу немає (лобі).
        readonly NetworkVariable<double> _introStart = new(-1);
        readonly NetworkVariable<bool> _skipped = new(false);

        ScenarioTimeline _timeline;
        bool _vehiclesArrived;
        bool _exploded; // [Server]
        // [Server] Гравці, яких хвиля ще має збити: (коли, с від вибуху; хто; поштовх).
        readonly List<(float at, PlayerHealth health, Vector3 impulse)> _pendingKnocks = new();
        // Локально: чи йшов вступ (тиша), щоб увімкнути музику при поверненні керування.
        bool _introMusicMuted, _actionMusicStarted;
        // Локально: рація після влучання вже прозвучала в цьому раунді.
        bool _radioSaid;

        /// <summary>Що каже оператор після влучання (субтитр).</summary>
        public const string RadioText = "Сталася біда: шахед влучив у житловий будинок! Усередині люди — треба врятувати всіх!";

        /// <summary>Поточний стан вступу (на кожній машині). Поза мережевою сесією — Done (меню: машини стоять).</summary>
        public ScenarioFrame Frame { get; private set; }

        public ScenarioConfig Config => _config;
        public ScenarioTimeline Timeline => _timeline ??= ScenarioTimeline.FromConfig(_config);
        public Transform ExplosionPoint => _explosionPoint;

        /// <summary>Чи може цей гравець пропустити вступ (лише хост, лише поки вступ іде).</summary>
        public bool CanSkip => IsSpawned && IsHost && Frame.ControlsLocked;

        void Awake() => Frame = Timeline.Evaluate(double.PositiveInfinity, false);

        public override void OnNetworkSpawn()
        {
            if (_context != null) _context.AddCinematic(this);
            if (!IsServer) return;
            _introStart.Value = -1;
            _skipped.Value = false;
            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (_context != null) _context.RemoveCinematic(this);
            Frame = Timeline.Evaluate(double.PositiveInfinity, false);
            if (!IsServer) return;
            GameEvents.RoundStarted -= OnRoundStarted;
            GameEvents.RoundReset -= OnRoundReset;
        }

        void Update()
        {
            if (!IsSpawned)
            {
                Frame = Timeline.Evaluate(double.PositiveInfinity, false);
                return;
            }
            double start = _introStart.Value;
            double elapsed = start < 0 ? -1 : NetworkManager.ServerTime.Time - start;
            Frame = Timeline.Evaluate(elapsed, _skipped.Value);
            UpdateMusic();
            UpdateRadio();

            if (!IsServer) return;
            if (Frame.Exploded && !_exploded) Explode();
            // Машини доїхали (або вступ пропущено) — спорядження біля них з'являється.
            if (!_vehiclesArrived && _introStart.Value >= 0 && Frame.VehicleProgress >= 1f)
            {
                _vehiclesArrived = true;
                GameEvents.RaiseVehiclesArrived();
                Debug.Log("[Scenario] Vehicles arrived");
            }
            ProcessKnocks();
        }

        // Тиша під час вступу, енергійна музика — щойно гравцям повернули керування.
        void UpdateMusic()
        {
            var music = _context != null ? _context.Music : null;
            if (music == null) return;
            var phase = Frame.Phase;
            if (phase == ScenarioPhase.Idle)
            {
                _introMusicMuted = _actionMusicStarted = false;
                return;
            }
            if (phase != ScenarioPhase.Done)
            {
                if (_introMusicMuted) return;
                _introMusicMuted = true;
                _actionMusicStarted = false;
                music.Play(MusicTrack.None, 0.5f);
                return;
            }
            if (_actionMusicStarted) return;
            _actionMusicStarted = true;
            music.Play(MusicTrack.Action, 2f);
        }

        // Рація: один раз, через RadioDelay с після того, як вступ скінчився і гравцям повернуто керування (не під час
        // повтору). Після пропуску — одразу. Кожна машина сама, за серверним часом.
        void UpdateRadio()
        {
            var frame = Frame;
            if (frame.Phase == ScenarioPhase.Idle)
            {
                _radioSaid = false;
                return;
            }
            float at = _skipped.Value ? _config.RadioDelay : Timeline.End - Timeline.ExplosionTime + _config.RadioDelay;
            if (_radioSaid || !frame.Exploded || frame.Phase != ScenarioPhase.Done && !_skipped.Value || frame.SinceExplosion < at) return;
            _radioSaid = true;
            // Довго після вступу (під'єднався пізніше) — уже не актуально.
            if (frame.SinceExplosion > at + 3f && !_skipped.Value) return;
            _context?.Sounds?.Play2D(SoundId.VoiceRadioIntro);
            _context?.Subtitles?.Show("Оператор", RadioText, 7f);
        }

        // ---------- Сервер ----------

        void OnRoundStarted()
        {
            _introStart.Value = NetworkManager.ServerTime.Time;
            _skipped.Value = false;
            _exploded = false;
            _vehiclesArrived = false;
            _pendingKnocks.Clear();
            // Вступ не з'їдає час раунду.
            if (_context != null && _context.GameState != null) _context.GameState.ExtendRound(Timeline.End);
            Debug.Log($"[Scenario] Intro started ({Timeline.End:0.#} s)");
        }

        void OnRoundReset()
        {
            _introStart.Value = -1;
            _skipped.Value = false;
            _exploded = false;
            _pendingKnocks.Clear();
        }

        void Explode()
        {
            _exploded = true;
            MissionEvents.RaiseMissileImpact();
            Debug.Log("[Intro] Missile impact");
            // Пропущений вступ — без хвилі (гравці вже біжать гасити).
            if (_skipped.Value || _explosionPoint == null) return;
            var center = _explosionPoint.position;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null || !client.PlayerObject.TryGetComponent<PlayerHealth>(out var health)) continue;
                var away = health.transform.position - center;
                away.y = 0f;
                float distance = away.magnitude;
                if (distance > _config.KnockRadius) continue;
                var direction = distance > 0.1f ? away / distance : _explosionPoint.forward;
                float k = distance / _config.KnockRadius;
                float speed = Mathf.Lerp(_config.KnockImpulse.x, _config.KnockImpulse.y, k);
                _pendingKnocks.Add((distance / _config.KnockWaveSpeed, health, (direction + Vector3.up * 0.45f).normalized * speed));
            }
        }

        // Хвиля доходить до кожного гравця зі своєю затримкою.
        void ProcessKnocks()
        {
            for (int i = _pendingKnocks.Count - 1; i >= 0; i--)
            {
                var (at, health, impulse) = _pendingKnocks[i];
                if (Frame.SinceExplosion < at) continue;
                _pendingKnocks.RemoveAt(i);
                if (health != null) health.Knock(impulse, _config.KnockSeconds);
            }
        }

        /// <summary>Хост пропускає вступ (пробіл): усім одразу Done, час раунду — без решти вступу.</summary>
        [Rpc(SendTo.Server)]
        public void RequestSkipRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (_introStart.Value < 0 || _skipped.Value) return;
            double elapsed = NetworkManager.ServerTime.Time - _introStart.Value;
            if (elapsed >= Timeline.End) return;
            _skipped.Value = true;
            if (!_exploded) Explode();
            if (_context != null && _context.GameState != null) _context.GameState.ExtendRound(-(Timeline.End - elapsed));
            Debug.Log("[Scenario] Intro skipped by host");
        }

        // ---------- ICinematicState ----------

        public bool ControlsLocked => Frame.ControlsLocked;
        public bool OwnsCamera => Frame.OwnsCamera;

        public float CameraShake => Frame.Exploded && Frame.SinceExplosion < 5f
            ? _config.ExplosionShake * Mathf.Exp(-Frame.SinceExplosion * _config.ShakeFade)
            : 0f;
    }
}
