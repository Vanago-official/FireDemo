using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Interaction;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Точка підключення шланга: гідрант або пожежна машина (in-scene NetworkObject).
    /// E зі шлангом у руках — підключити (вентиль відкривається); інакше E — відкрити / закрити вентиль.
    /// Один шланг на точку. Від'єднати — E на з'єднанні (<see cref="HoseCoupling"/>) або скидання раунду;
    /// вентиль при цьому лишається, як був: відкритий — вода б'є з патрубка і збиває тих, хто поруч у струмені.
    /// Гідрант (<c>_canBurst</c>) з невеликим шансом розривається, поки вентиль відкритий: вибух відкидає
    /// гравців і відриває шланг, далі до кінця раунду б'є гейзер — калюжа, гасіння поруч, підкидання.
    /// Усю логіку рахує сервер; частинки кожна машина вмикає сама за станом.
    /// </summary>
    public sealed class HoseConnector : NetworkBehaviour, IInteractable, ICheckpointState, ICheckpointRelease
    {
        [SerializeField] HoseConfig _config;
        [Tooltip("Назва для підказки: hydrant, fire truck.")]
        [SerializeField] string _displayName = "hydrant";
        [Tooltip("Звідки виходить рукав; forward — куди б'є вода з відкритого патрубка.")]
        [SerializeField] Transform _outlet;
        [Tooltip("Ручка вентиля: повертається, коли вентиль відкритий. Може бути порожнім.")]
        [SerializeField] Transform _valveHandle;
        [Tooltip("Чи може розірватися (гідрант — так, машина — ні).")]
        [SerializeField] bool _canBurst;
        [Tooltip("Струмінь з відкритого патрубка (дитина _outlet).")]
        [SerializeField] ParticleSystem _outletJet;
        [Tooltip("Гейзер після розриву (дивиться вгору). Може бути порожнім, якщо не розривається.")]
        [SerializeField] ParticleSystem _geyser;

        readonly NetworkVariable<bool> _valveOpen = new();
        readonly NetworkVariable<NetworkObjectReference> _hose = new();
        readonly NetworkVariable<bool> _burst = new();

        Quaternion _handleClosed;

        // Сервер
        float _nextTick;
        FireSystem _fire;
        PuddleSystem _puddles;
        readonly Dictionary<ulong, float> _nextKnock = new();

        public string DisplayName => _displayName;
        public bool IsValveOpen => _valveOpen.Value;
        public bool IsBurst => _burst.Value;
        public Vector3 Outlet => _outlet != null ? _outlet.position : transform.position;

        /// <summary>Центр кола рукава (на землі).</summary>
        public Vector3 Anchor => transform.position;

        /// <summary>Підключений шланг (на будь-якій машині), або null.</summary>
        public HoseTool Hose =>
            _hose.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<HoseTool>() : null;

        /// <summary>Вода б'є з відкритого патрубка (шланга немає, вентиль відкритий, не розірвано).</summary>
        bool OutletOpen => _valveOpen.Value && !_burst.Value && _hose.Value.Equals(default(NetworkObjectReference));

        void Awake()
        {
            if (_valveHandle != null) _handleClosed = _valveHandle.localRotation;
        }

        public override void OnNetworkSpawn()
        {
            _burst.OnValueChanged += HandleBurstChanged;
            if (IsServer)
            {
                var context = NetworkManager.GetComponent<GameContext>();
                var game = context != null ? context.GameState : null;
                if (game != null)
                {
                    _fire = game.GetComponent<FireSystem>();
                    _puddles = game.GetComponent<PuddleSystem>();
                }
                GameEvents.RoundReset += HandleRoundReset;
            }
            ApplyVfx();
        }

        public override void OnNetworkDespawn()
        {
            _burst.OnValueChanged -= HandleBurstChanged;
            if (IsServer) GameEvents.RoundReset -= HandleRoundReset;
            _jetLoop?.Release();
            _jetLoop = null;
        }

        // ---------- IInteractable ----------

        public string Prompt
        {
            get
            {
                if (_burst.Value) return $"{Capitalized} is broken — can't shut off";
                var held = LocalHeldHose();
                if (Hose == null && held != null && !held.IsConnected) return $"Connect hose to {_displayName}";
                return _valveOpen.Value ? $"Close {_displayName} valve" : $"Open {_displayName} valve";
            }
        }

        public bool CanInteract => IsSpawned;

        public void Interact(InteractionContext context)
        {
            if (!IsServer || _burst.Value) return;

            // Шланг у руках і точка вільна — підключити (вентиль відкривається).
            if (Hose == null && NetworkManager.ConnectedClients.TryGetValue(context.ClientId, out var client) &&
                client.PlayerObject != null)
            {
                var hose = HeldHose(client.PlayerObject);
                if (hose != null && !hose.IsConnected)
                {
                    _hose.Value = new NetworkObjectReference(hose.NetworkObject);
                    hose.ConnectTo(this);
                    _valveOpen.Value = true;
                    Debug.Log($"[Hose] Hose connected to {_displayName}, valve opened");
                    return;
                }
            }

            _valveOpen.Value = !_valveOpen.Value;
            Debug.Log($"[Hose] {_displayName} valve {(_valveOpen.Value ? "opened" : "closed")}");
        }

        /// <summary>Чи можна зараз від'єднати: шланг підключений і не «переміг» (на будь-якій машині).</summary>
        public bool CanDisconnect
        {
            get
            {
                var hose = Hose;
                return hose != null && !hose.IsOverpowered;
            }
        }

        // ================= Сервер =================

        /// <summary>[Server] Від'єднати шланг. Вентиль лишається, як був: відкритий — вода піде з патрубка.</summary>
        public void Disconnect()
        {
            if (!IsServer || !CanDisconnect) return;
            DetachHose();
            Debug.Log($"[Hose] Hose disconnected from {_displayName}{(_valveOpen.Value ? " — water gushes from the outlet" : string.Empty)}");
        }

        void DetachHose()
        {
            var hose = Hose;
            _hose.Value = default;
            if (hose != null) hose.Disconnect();
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerUpdate();
            if (_valveHandle != null)
                _valveHandle.localRotation = _valveOpen.Value ? _handleClosed * Quaternion.Euler(0f, 90f, 0f) : _handleClosed;
            ApplyVfx();
        }

        void ServerUpdate()
        {
            // Шланг зник (перестворили предмети) — точка вільна.
            if (!_hose.Value.Equals(default(NetworkObjectReference)) && Hose == null) _hose.Value = default;

            if (Time.time < _nextTick) return;
            float dt = _config.ConnectorTickInterval;
            _nextTick = Time.time + dt;

            if (_canBurst && !_burst.Value && _valveOpen.Value &&
                HydrantBurst.Roll(_config.BurstChancePerSecond, dt, Random.value))
            {
                Burst();
            }

            if (_burst.Value) GeyserTick(dt);
            else if (OutletOpen) OutletTick(dt);
        }

        /// <summary>[Server] Удар (сокира) — розрив гідранта з шансом <paramref name="chance"/>. true — розірвало.</summary>
        public bool TryBurst(float chance)
        {
            if (!IsServer || !_canBurst || _burst.Value || Random.value >= chance) return false;
            Burst();
            return true;
        }

        // Розрив: вибух відкидає всіх поруч, шланг відривається, вентиль більше не закрити.
        void Burst()
        {
            _burst.Value = true;
            _valveOpen.Value = true;
            DetachHose();
            Debug.Log($"[Hose] {Capitalized} burst!");

            var center = Anchor + Vector3.up * 0.5f;
            float radius = _config.BlastRadius;
            foreach (var health in Players())
            {
                if ((health.transform.position - Anchor).sqrMagnitude > radius * radius) continue;
                var impulse = HydrantBurst.AwayImpulse(center, health.transform.position, 0.8f, _config.BlastImpulse);
                health.Knock(impulse, _config.BlastKnockSeconds);
                _nextKnock[health.OwnerClientId] = Time.time + _config.WaterKnockCooldown;
            }
        }

        // Гейзер: вода падає довкола (калюжа), гасить вогонь поруч, підкидає тих, хто над ним.
        void GeyserTick(float dt)
        {
            if (_fire != null && _config.GeyserCoolingRadius > 0f)
            {
                _fire.ApplyCooling(Anchor, _config.GeyserCoolingRadius, _config.GeyserCoolingPerSecond * dt);
                _fire.ReportAgent(Anchor, Anchor + Vector3.up * 3f, _config.GeyserCoolingRadius, CoolingAgent.Water);
            }

            // Вода летить стовпом угору й падає дощем довкола (до GeyserSplashRadius), далі тече калюжею.
            if (_puddles != null && _config.GeyserWaterPerSecond > 0f)
            {
                float up = _config.GeyserLaunchSpeed;
                float flight = 2f * up / Mathf.Max(0.1f, _puddles.Fluid.Gravity);
                var offset = Random.insideUnitCircle * (_config.GeyserSplashRadius / Mathf.Max(0.1f, flight));
                var velocity = new Vector3(offset.x, up * Random.Range(0.85f, 1f), offset.y);
                _puddles.EmitStream(Anchor + Vector3.up * 1.15f, velocity, _config.GeyserWaterPerSecond * dt, dt,
                    _config.GeyserSplashRadius / Mathf.Max(0.1f, flight));
            }

            foreach (var health in Players())
            {
                var chest = health.transform.position + Vector3.up * 0.9f;
                if (!HydrantBurst.InColumn(Anchor, _config.GeyserRadius, _config.GeyserHeight, chest)) continue;
                var away = HydrantBurst.AwayImpulse(Anchor, chest, 0f, 1f) * 0.25f;
                TryKnock(health, (Vector3.up + away).normalized * _config.GeyserLiftImpulse, _config.GeyserKnockSeconds);
            }
        }

        // Відкритий патрубок: струмінь гасить і лишає калюжу; ближніх у струмені збиває.
        void OutletTick(float dt)
        {
            var origin = Outlet;
            var direction = _outlet != null ? _outlet.forward : transform.forward;
            // Краплі стартують трохи попереду патрубка — не всередині колайдера гідранта.
            var flow = new StreamFlow
            {
                Nozzle = origin + direction * 0.15f,
                Velocity = direction * _config.OutletStreamSpeed,
                Water = _config.OutletWaterPerSecond * dt,
                Duration = dt,
                Spread = 0.6f,
            };
            HoseWater.Pour(_fire, _puddles, transform, origin, direction, _config.OutletRange,
                _config.OutletCoolingRadius, _config.OutletCoolingPerSecond * dt, flow);

            foreach (var health in Players())
            {
                var body = health.transform.position + Vector3.up * 0.6f;
                // Струмінь на висоті патрубка; гравець — капсула ~1.8 м, тож радіус щедрий.
                if (!HydrantBurst.InJet(origin, direction, _config.OutletKnockRange, 0.9f, body)) continue;
                TryKnock(health, HydrantBurst.AwayImpulse(origin, body, 0.3f, _config.OutletKnockImpulse), _config.OutletKnockSeconds);
            }
        }

        void TryKnock(PlayerHealth health, Vector3 impulse, float seconds)
        {
            ulong id = health.OwnerClientId;
            if (_nextKnock.TryGetValue(id, out float next) && Time.time < next) return;
            _nextKnock[id] = Time.time + _config.WaterKnockCooldown;
            health.Knock(impulse, seconds);
        }

        IEnumerable<PlayerHealth> Players()
        {
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health != null && !health.IsDown) yield return health;
            }
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(bool Valve, bool Burst, ulong Hose);

        public void ReleaseForCheckpoint() => DetachHose();

        public object CaptureCheckpoint() =>
            new Checkpoint(_valveOpen.Value, _burst.Value, Hose != null ? Hose.NetworkObjectId : ulong.MaxValue);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (Checkpoint)state;
            _valveOpen.Value = s.Valve;
            _burst.Value = s.Burst;
            var hose = context.Find<HoseTool>(s.Hose);
            _hose.Value = hose != null ? new NetworkObjectReference(hose.NetworkObject) : default;
            if (hose != null) hose.ConnectTo(this);
            _nextKnock.Clear();
        }

        void HandleRoundReset()
        {
            _hose.Value = default;
            _valveOpen.Value = false;
            _burst.Value = false;
            _nextKnock.Clear();
        }

        // ================= Усі машини =================

        void HandleBurstChanged(bool previous, bool current)
        {
            // Спалах бризок у момент вибуху.
            if (current && !previous && _geyser != null) _geyser.Emit(60);
            if (current && !previous) this.PlaySound(SoundId.CanisterBurst, transform.position, 1f, 0.7f);
        }

        ISoundLoop _jetLoop;

        void ApplyVfx()
        {
            SetEmitting(_outletJet, IsSpawned && OutletOpen);
            SetEmitting(_geyser, IsSpawned && _burst.Value);
            ApplySound();
        }

        // Одна петля на з'єднання: гейзер після розриву або струмінь відкритого патрубка.
        void ApplySound()
        {
            bool geyser = IsSpawned && _burst.Value;
            bool jet = IsSpawned && OutletOpen;
            if (_jetLoop == null)
            {
                if (!geyser && !jet) return;
                _jetLoop = this.Sounds().StartLoopOrNull(SoundId.GeyserLoop, transform);
                if (_jetLoop == null) return;
            }
            _jetLoop.Volume = geyser ? 1f : jet ? 0.6f : 0f;
            _jetLoop.Pitch = geyser ? 1f : 1.25f;
        }

        static void SetEmitting(ParticleSystem particles, bool on)
        {
            if (particles == null) return;
            if (on && !particles.isEmitting) particles.Play(true);
            else if (!on && particles.isEmitting) particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        string Capitalized => string.IsNullOrEmpty(_displayName) ? _displayName : char.ToUpper(_displayName[0]) + _displayName.Substring(1);

        HoseTool LocalHeldHose()
        {
            var local = NetworkManager != null ? NetworkManager.LocalClient : null;
            return local != null && local.PlayerObject != null ? HeldHose(local.PlayerObject) : null;
        }

        static HoseTool HeldHose(NetworkObject player)
        {
            var interactor = player.GetComponent<PlayerInteractor>();
            var held = interactor != null ? interactor.HeldItem : null;
            return held != null ? held.GetComponent<HoseTool>() : null;
        }
    }
}
