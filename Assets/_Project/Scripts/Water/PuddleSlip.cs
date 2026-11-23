using System.Collections.Generic;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// [Server] Хто ступив у калюжу чи піну на ходу, з шансом <see cref="PuddleConfig.SlipEntryChance"/> підсковзується:
    /// усі предмети з рук і слотів розлітаються, швидкість різко зростає (ривок уперед) і гравець падає (нокдаун).
    /// Перевірка — один раз на вхід у рідину; наступна — після того, як вийшов з неї.
    /// Швидкість гравця сервер рахує сам за зміною позиції (рух owner-authoritative, позиція синхронізована).
    /// Лежить на <c>[Game]</c> поруч із <see cref="PuddleSystem"/>. Рідини з <see cref="PuddleConfig.Slippery"/> = false не рахуються.
    /// </summary>
    public sealed class PuddleSlip : NetworkBehaviour
    {
        [SerializeField] PuddleSystem _puddles;
        [SerializeField] PuddleConfig _config;
        [Tooltip("Інші рідини, на яких теж ковзають (піна).")]
        [SerializeField] PuddleSystem[] _otherLiquids = new PuddleSystem[0];

        readonly Dictionary<ulong, Vector3> _lastPositions = new();
        readonly Dictionary<ulong, bool> _inLiquid = new();
        float _nextTick;
        float _lastTickTime;

        void Update()
        {
            if (!IsSpawned || !IsServer || !AnyLiquid())
            {
                _lastPositions.Clear();
                _inLiquid.Clear();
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
                bool inLiquid = LiquidAt(position);
                _inLiquid.TryGetValue(client.ClientId, out bool wasIn);
                _inLiquid[client.ClientId] = inLiquid;
                if (!known) continue;

                var velocity = (position - last) / dt;
                if (!SlipRules.ShouldSlipOnEntry(wasIn, inLiquid, velocity, _config.SlipEntryMinSpeed, _config.SlipEntryChance,
                        Random.value)) continue;

                var health = player.GetComponent<PlayerHealth>();
                if (health == null || !health.CanAct) continue;
                Debug.Log($"[Water] Player {client.ClientId} slipped on a puddle");
                var impulse = SlipRules.BoostImpulse(velocity, _config.SlipBoostMultiplier, _config.SlipBoostAdd, _config.SlipLift);
                // Спершу розкидати предмети (з руху гравця), потім збити з ніг і понести.
                var interactor = player.GetComponent<PlayerInteractor>();
                if (interactor != null) interactor.ScatterAll(new Vector3(velocity.x, 0f, velocity.z), _config.SlipDropSpeed);
                health.Knock(impulse, _config.SlipKnockSeconds);
            }
        }

        bool AnyLiquid()
        {
            if (Slippery(_puddles) && _puddles.HasWater) return true;
            foreach (var p in _otherLiquids)
                if (Slippery(p) && p.HasWater) return true;
            return false;
        }

        bool LiquidAt(Vector3 position)
        {
            if (Slippery(_puddles) && _puddles.HasWater && _puddles.WaterAt(position)) return true;
            foreach (var p in _otherLiquids)
                if (Slippery(p) && p.HasWater && p.WaterAt(position)) return true;
            return false;
        }

        // Рідина без прапорця Slippery (піна з порошкового вогнегасника) не збиває з ніг.
        static bool Slippery(PuddleSystem p) => p != null && (p.Config == null || p.Config.Slippery);
    }
}
