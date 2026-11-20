using System.Collections.Generic;
using FireDemo.Health;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// [Server] Хто біжить по калюжі, з невеликим шансом підсковзується: падає (нокдаун) і його несе вперед.
    /// Швидкість гравця сервер рахує сам за зміною позиції (рух owner-authoritative, позиція синхронізована).
    /// Лежить на <c>[Game]</c> поруч із <see cref="PuddleSystem"/>.
    /// </summary>
    public sealed class PuddleSlip : NetworkBehaviour
    {
        [SerializeField] PuddleSystem _puddles;
        [SerializeField] PuddleConfig _config;

        readonly Dictionary<ulong, Vector3> _lastPositions = new();
        float _nextTick;
        float _lastTickTime;

        void Update()
        {
            if (!IsSpawned || !IsServer || _puddles == null || _puddles.Count == 0)
            {
                _lastPositions.Clear();
                return;
            }
            if (Time.time < _nextTick) return;
            float dt = _lastTickTime > 0f ? Time.time - _lastTickTime : _config.SlipTickInterval;
            _lastTickTime = Time.time;
            _nextTick = Time.time + _config.SlipTickInterval;
            if (dt <= 1e-4f) return;

            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var player = client.PlayerObject;
                if (player == null) continue;
                var position = player.transform.position;
                bool known = _lastPositions.TryGetValue(client.ClientId, out var last);
                _lastPositions[client.ClientId] = position;
                if (!known) continue;

                var velocity = (position - last) / dt;
                if (_puddles.PuddleAt(position) < 0) continue;
                if (!SlipRules.ShouldSlip(velocity, _config.SlipMinSpeed, _config.SlipChancePerSecond, dt, Random.value)) continue;

                var health = player.GetComponent<PlayerHealth>();
                if (health == null || !health.CanAct) continue;
                Debug.Log($"[Water] Player {client.ClientId} slipped on a puddle");
                health.Knock(SlipRules.SlipImpulse(velocity, _config.SlipSpeedMultiplier, _config.SlipLift), _config.SlipKnockSeconds);
            }
        }
    }
}
