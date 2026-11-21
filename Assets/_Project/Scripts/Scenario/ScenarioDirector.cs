using FireDemo.Axe;
using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Мережевий адаптер <see cref="ScenarioTimeline"/>: вступ раунду (вибух, реакція, катсцена).
    /// Сервер пише лише час старту вступу і прапорець «пропущено»; кожна машина сама рахує
    /// поточний <see cref="Frame"/> за серверним часом — машини, огородження й камера рухаються локально.
    /// Сервер у момент вибуху підпалює квартиру і вибиває вікно (мережеві системи вогню й Breakable).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class ScenarioDirector : NetworkBehaviour, ICinematicState
    {
        [SerializeField] ScenarioConfig _config;
        [SerializeField] GameContext _context;
        [SerializeField] FireSystem _fire;
        [Tooltip("Точка вибуху: перед вікном, forward — назовні.")]
        [SerializeField] Transform _explosionPoint;
        [Tooltip("Вікно, яке вибиває вибух (може бути порожнім).")]
        [SerializeField] Breakable _blastWindow;

        // Серверний час старту вступу; від'ємне — вступу немає (лобі).
        readonly NetworkVariable<double> _introStart = new(-1);
        readonly NetworkVariable<bool> _skipped = new(false);

        ScenarioTimeline _timeline;
        bool _exploded; // [Server]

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
            if (_context != null) _context.Cinematic = this;
            if (!IsServer) return;
            _introStart.Value = -1;
            _skipped.Value = false;
            GameEvents.RoundStarted += OnRoundStarted;
            GameEvents.RoundReset += OnRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (_context != null && ReferenceEquals(_context.Cinematic, this)) _context.Cinematic = null;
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

            if (!IsServer) return;
            if (Frame.Exploded && !_exploded) Explode();
        }

        // ---------- Сервер ----------

        void OnRoundStarted()
        {
            _introStart.Value = NetworkManager.ServerTime.Time;
            _skipped.Value = false;
            _exploded = false;
            // Вступ не з'їдає час раунду.
            if (_context != null && _context.GameState != null) _context.GameState.ExtendRound(Timeline.End);
            Debug.Log($"[Scenario] Intro started ({Timeline.End:0.#} s)");
        }

        void OnRoundReset()
        {
            _introStart.Value = -1;
            _skipped.Value = false;
            _exploded = false;
        }

        void Explode()
        {
            _exploded = true;
            if (_explosionPoint == null) return;
            var outward = _explosionPoint.forward;
            if (_blastWindow != null) _blastWindow.Hit(outward * 6f);

            // Підпал — у квартирі за вікном: точки вглиб і в боки, на висоті вузлів (біля підлоги).
            if (_fire != null)
            {
                var floor = _explosionPoint.position - Vector3.up * 1.45f;
                var side = Vector3.Cross(Vector3.up, outward).normalized;
                int lit = 0;
                for (int i = 0; i < _config.IgniteCount; i++)
                {
                    float depth = 1.5f + 1.5f * (i / 2);
                    float lateral = i == 0 ? 0f : (i % 2 == 0 ? 1.5f : -1.5f);
                    if (_fire.IgniteAt(floor - outward * depth + side * lateral, _config.IgniteRadius)) lit++;
                }
                Debug.Log($"[Scenario] Explosion: ignited {lit} nodes");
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
