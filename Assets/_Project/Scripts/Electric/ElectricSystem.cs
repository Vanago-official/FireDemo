using System.Collections.Generic;
using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Health;
using FireDemo.Water;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// [Server] Струм у світі: збирає живі джерела (комп'ютери, фени в розетках, дроти), електризує
    /// калюжі, у яких лежить джерело, позначає електричний вогонь і б'є струмом гравців.
    /// Іскри від удару кожна машина малює сама (RPC з точкою).
    /// </summary>
    public sealed class ElectricSystem : NetworkBehaviour
    {
        [SerializeField] ElectricConfig _config;
        [SerializeField] PuddleSystem _puddles;
        [SerializeField] FireSystem _fire;
        [SerializeField] PowerComputer[] _computers = new PowerComputer[0];
        [SerializeField] PowerSocket[] _sockets = new PowerSocket[0];
        [Tooltip("Щиток, від якого живиться дріт опори.")]
        [SerializeField] ElectricPanel _wirePanel;
        [Tooltip("Звідки звисає дріт (верх опори).")]
        [SerializeField] Transform _wireAnchor;
        [Tooltip("Іскри удару струмом (локально, з пулу).")]
        [SerializeField] ParticleSystem _shockSparksPrefab;
        [SerializeField, Min(1)] int _shockBurstCount = 40;

        // Сервер
        readonly List<Vector3> _sources = new();
        readonly Dictionary<ulong, float> _nextShock = new();
        float _tickTimer;

        // Усі машини
        ParticleSystem[] _bursts;
        int _nextBurst;

        public ElectricConfig Config => _config;

        public override void OnNetworkSpawn()
        {
            _bursts = new ParticleSystem[3];
            for (int i = 0; i < _bursts.Length; i++)
            {
                _bursts[i] = Instantiate(_shockSparksPrefab, transform);
                _bursts[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }

            if (!IsServer) return;
            GameEvents.RoundStarted += HandleRoundStarted;
            GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (_bursts != null)
            {
                foreach (var b in _bursts)
                {
                    if (b != null) Destroy(b.gameObject);
                }
            }
            if (!IsServer) return;
            GameEvents.RoundStarted -= HandleRoundStarted;
            GameEvents.RoundReset -= HandleRoundReset;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            _tickTimer += Time.deltaTime;
            if (_tickTimer < _config.TickInterval) return;
            _tickTimer = 0f;

            CollectSources();
            UpdatePuddles();
            UpdateFire();
            ShockPlayersInPuddles();
        }

        // ================= API для фіч (сервер) =================

        /// <summary>[Server] Удар струмом: шкода, нокдаун, поштовх від джерела, іскри. З кулдауном.</summary>
        public bool Shock(PlayerHealth player, Vector3 from)
        {
            if (!IsServer || player == null) return false;
            ulong id = player.OwnerClientId;
            if (_nextShock.TryGetValue(id, out float next) && Time.time < next) return false;
            _nextShock[id] = Time.time + _config.ShockCooldown;

            var away = Vector3.ProjectOnPlane(player.transform.position - from, Vector3.up);
            if (away.sqrMagnitude < 0.01f) away = Random.insideUnitSphere;
            away = Vector3.ProjectOnPlane(away, Vector3.up).normalized;
            var impulse = (away + Vector3.up * 0.8f).normalized * _config.ShockImpulse;

            player.ApplyDamage(_config.ShockDamage);
            player.Knock(impulse, _config.ShockKnockSeconds);
            ShockRpc(player.transform.position + Vector3.up * 1f);
            Debug.Log($"[Electric] Player {id} shocked");
            return true;
        }

        /// <summary>
        /// [Server] Гравець гасить вогонь водою: якщо потрапив в електричний вогонь — шанс удару.
        /// </summary>
        public bool TryShockFromElectricalFire(PlayerHealth user, CoolingResult result, float dt, Vector3 firePoint)
        {
            if (!IsServer || !result.TouchedElectricalFire) return false;
            if (Random.value >= _config.FireShockChancePerSecond * dt) return false;
            return Shock(user, firePoint);
        }

        /// <summary>Чи вода в цій точці під струмом (наелектризована калюжа).</summary>
        public bool IsWaterElectrified(Vector3 point)
        {
            int i = _puddles != null ? _puddles.PuddleAt(point) : -1;
            return i >= 0 && _puddles.Get(i).Electrified;
        }

        // ================= Сервер =================

        void CollectSources()
        {
            _sources.Clear();
            foreach (var computer in _computers)
            {
                if (computer != null && computer.IsLive) _sources.Add(computer.transform.position);
            }
            foreach (var socket in _sockets)
            {
                if (socket == null || !socket.IsPowered) continue;
                var dryer = socket.Plugged;
                if (dryer != null) _sources.Add(dryer.transform.position);
            }

            bool wireLive = _wirePanel != null && _wirePanel.IsOn;
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                if (!obj.TryGetComponent<LiveWire>(out var wire)) continue;
                if (!wire.IsConfigured && _wireAnchor != null) wire.Configure(_wireAnchor.position);
                wire.SetLive(wireLive);
                if (wireLive) _sources.Add(wire.Tip);
            }
        }

        void UpdatePuddles()
        {
            if (_puddles == null) return;
            float margin = _config.SourceInPuddleMargin;
            for (int i = 0; i < _puddles.Count; i++)
            {
                bool electrified = false;
                foreach (var source in _sources)
                {
                    if (_puddles.PuddleAt(source, margin) == i)
                    {
                        electrified = true;
                        break;
                    }
                }
                _puddles.SetElectrified(i, electrified);
            }
        }

        void UpdateFire()
        {
            if (_fire == null) return;
            float sqr = _config.ElectricalFireRadius * _config.ElectricalFireRadius;
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                var node = _fire.NodePosition(i);
                bool electrical = false;
                foreach (var source in _sources)
                {
                    if ((source - node).sqrMagnitude <= sqr)
                    {
                        electrical = true;
                        break;
                    }
                }
                _fire.SetElectrical(i, electrical);
            }
        }

        void ShockPlayersInPuddles()
        {
            if (_puddles == null) return;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health == null || health.Condition == PlayerCondition.Carried) continue;
                int i = _puddles.PuddleAt(health.transform.position);
                if (i >= 0 && _puddles.Get(i).Electrified) Shock(health, _puddles.Get(i).Position);
            }
        }

        // Одне зі стартових вогнищ — біля увімкненого комп'ютера: у раунді завжди є електрична пожежа.
        void HandleRoundStarted()
        {
            if (_fire == null) return;
            foreach (var computer in _computers)
            {
                if (computer != null && computer.IsLive && _fire.IgniteAt(computer.transform.position, 2.5f))
                {
                    Debug.Log("[Electric] Electrical fire started near the computer");
                    break;
                }
            }
        }

        void HandleRoundReset() => _nextShock.Clear();

        // ================= Усі машини =================

        [Rpc(SendTo.ClientsAndHost)]
        void ShockRpc(Vector3 position)
        {
            var burst = _bursts[_nextBurst];
            _nextBurst = (_nextBurst + 1) % _bursts.Length;
            burst.transform.position = position;
            burst.Emit(_shockBurstCount);
        }
    }
}
