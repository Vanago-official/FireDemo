using FireDemo.Core;
using FireDemo.Fire;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// [Server] Командна частина здоров'я: нагрів гравців від вогню, відновлення біля швидкої,
    /// поразка, коли всі гравці лежать. Лежить на мережевому об'єкті гри.
    /// </summary>
    public sealed class HealthSystem : NetworkBehaviour
    {
        [SerializeField] HealthConfig _config;
        [SerializeField] FireSystem _fire;
        [Tooltip("Точки біля швидкої: сюди несуть товариша, тут він встає (поворот — з Transform).")]
        [SerializeField] Transform[] _ambulancePoints = new Transform[0];

        float _heatTimer;
        GameContext _context;

        public override void OnNetworkSpawn()
        {
            if (IsServer) _context = NetworkManager.GetComponent<GameContext>();
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            var gameState = _context != null ? _context.GameState : null;
            if (gameState == null || gameState.State != GameState.Playing) return;

            _heatTimer += Time.deltaTime;
            bool heatTick = _heatTimer >= _config.HeatTickInterval;
            if (heatTick) _heatTimer = 0f;

            int players = 0, down = 0;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                if (client.PlayerObject == null) continue;
                var health = client.PlayerObject.GetComponent<PlayerHealth>();
                if (health == null) continue;
                players++;

                if (heatTick && !health.IsDown) health.TickHeat(ExposureAt(health.transform.position), _config.HeatTickInterval);
                if (health.IsDown) down++;

                var carrier = client.PlayerObject.GetComponent<PlayerCarrier>();
                if (carrier != null) TryReviveAtAmbulance(carrier);
            }

            if (players > 0 && down == players)
            {
                Debug.Log("[Health] Everyone is down — defeat");
                gameState.EndRound(RoundOutcome.Defeat);
            }
        }

        /// <summary>Найсильніший нагрів від вузлів, що горять (0..1).</summary>
        float ExposureAt(Vector3 position)
        {
            if (_fire == null) return 0f;
            // Гравця міряємо від рівня ніг до середини тіла — вузли лежать на підлозі.
            var point = position + Vector3.up * 0.5f;
            float best = 0f;
            for (int i = 0; i < _fire.NodeCount; i++)
            {
                if (_fire.GetNodeState(i, out float intensity) != FireNodeState.Burning) continue;
                float d = Vector3.Distance(point, _fire.NodePosition(i));
                best = Mathf.Max(best, SuitHeat.Exposure(d, intensity, _config.FireContactRadius, _config.FireHeatRadius));
                if (best >= 1f) break;
            }
            return best;
        }

        void TryReviveAtAmbulance(PlayerCarrier carrier)
        {
            var carried = carrier.Carried;
            if (carried == null) return;
            var position = carrier.transform.position;
            foreach (var point in _ambulancePoints)
            {
                if (point == null) continue;
                if ((point.position - position).sqrMagnitude > _config.AmbulanceRadius * _config.AmbulanceRadius) continue;
                carrier.ReleaseRevived();
                carried.ReviveAt(point.position, point.eulerAngles.y);
                return;
            }
        }
    }
}
