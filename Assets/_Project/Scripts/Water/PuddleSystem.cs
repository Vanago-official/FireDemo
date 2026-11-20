using System;
using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>Стан калюжі для мережі: позиція, радіус (крок 5 см), під струмом.</summary>
    public struct PuddleState : INetworkSerializeByMemcpy, IEquatable<PuddleState>
    {
        public Vector3 Position;
        public float Radius;
        public bool Electrified;

        public bool Equals(PuddleState other) =>
            Position == other.Position && Mathf.Approximately(Radius, other.Radius) && Electrified == other.Electrified;

        public override bool Equals(object obj) => obj is PuddleState other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Position, Radius, Electrified);
    }

    /// <summary>
    /// Мережевий адаптер <see cref="PuddleSimulation"/>. Воду додають лише на сервері
    /// (інструменти); калюжі гасять вогонь, що до них доповзає. Клієнти отримують калюжі
    /// через NetworkList і малюють їх самі (<see cref="PuddleVfx"/>).
    /// </summary>
    public sealed class PuddleSystem : NetworkBehaviour
    {
        const float RadiusStep = 0.05f;

        [SerializeField] PuddleConfig _config;
        [Tooltip("Вогонь, який гасять калюжі. Може бути порожнім.")]
        [SerializeField] FireSystem _fire;

        NetworkList<PuddleState> _puddles;

        // Сервер
        PuddleSimulation _simulation;
        float _tickTimer;

        public PuddleConfig Config => _config;
        public int Count => _puddles?.Count ?? 0;
        public PuddleState Get(int i) => _puddles[i];

        void Awake() => _puddles = new NetworkList<PuddleState>();

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            _simulation = new PuddleSimulation(_config);
            _puddles.Clear();
            GameEvents.RoundReset += HandleRoundReset;
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            GameEvents.RoundReset -= HandleRoundReset;
            _simulation = null;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer || _simulation == null || _simulation.Count == 0) return;
            _tickTimer += Time.deltaTime;
            if (_tickTimer < _config.TickInterval) return;
            float dt = _tickTimer;
            _tickTimer = 0f;

            _simulation.Tick(dt);
            if (_fire != null)
            {
                for (int i = 0; i < _simulation.Count; i++)
                {
                    var p = _simulation[i];
                    _fire.ApplyCooling(p.Position, p.Radius, _config.FireCoolingPerTick);
                }
            }
            Publish();
        }

        // ================= Сервер =================

        /// <summary>[Server] Вилити воду в точку на підлозі.</summary>
        public void AddWater(Vector3 point, float amount)
        {
            if (!IsServer || _simulation == null) return;
            if (_simulation.AddWater(point, amount) >= 0) Publish();
        }

        /// <summary>[Server] Калюжа під струмом (рахує система електрики).</summary>
        public void SetElectrified(int i, bool value)
        {
            if (!IsServer || _simulation == null || i >= _simulation.Count) return;
            if (_simulation[i].Electrified == value) return;
            _simulation.SetElectrified(i, value);
            Publish();
        }

        /// <summary>Калюжа, у якій точка (на будь-якій машині), або -1.</summary>
        public int PuddleAt(Vector3 point, float margin = 0f)
        {
            for (int i = 0; i < Count; i++)
            {
                var s = _puddles[i];
                var p = new PuddleSimulation.Puddle { Position = s.Position, Radius = s.Radius };
                if (PuddleSimulation.Contains(p, point, margin, _config.HeightTolerance)) return i;
            }
            return -1;
        }

        void HandleRoundReset()
        {
            _simulation.Clear();
            Publish();
        }

        void Publish()
        {
            while (_puddles.Count > _simulation.Count) _puddles.RemoveAt(_puddles.Count - 1);
            for (int i = 0; i < _simulation.Count; i++)
            {
                var p = _simulation[i];
                var state = new PuddleState
                {
                    Position = p.Position,
                    Radius = Mathf.Max(RadiusStep, Mathf.Round(p.Radius / RadiusStep) * RadiusStep),
                    Electrified = p.Electrified,
                };
                if (i >= _puddles.Count) _puddles.Add(state);
                else if (!_puddles[i].Equals(state)) _puddles[i] = state;
            }
        }
    }
}
