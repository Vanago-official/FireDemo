using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Water;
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
        [Tooltip("Водойми (ставок, колодязь): гравець, що горить, гасне, коли в них стоїть. Кран — ні.")]
        [SerializeField] WaterSource[] _waterBodies = new WaterSource[0];

        float _heatTimer;
        GameContext _context;

        public override void OnNetworkSpawn()
        {
            if (!IsServer) return;
            _context = NetworkManager.GetComponent<GameContext>();
            if (_fire != null) _fire.AgentApplied += HandleAgentApplied;
            PlayerHealth.Revived += HandleRevived;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && _fire != null) _fire.AgentApplied -= HandleAgentApplied;
            if (IsServer) PlayerHealth.Revived -= HandleRevived;
        }

        // [Server] Гравця підняли: вогонь довкола гасне, щоб він не ліг знову одразу.
        void HandleRevived(PlayerHealth health, Vector3 position)
        {
            if (_fire == null || _config.ReviveClearRadius <= 0f) return;
            _fire.ApplyCooling(position, _config.ReviveClearRadius, 10f, CoolingAgent.Water);
            Debug.Log($"[Health] Cleared fire around revived player {health.OwnerClientId}");
        }

        // [Server] Струмінь води чи порошку влучив у гравця, що горить, — гасне. Пісок — ні.
        void HandleAgentApplied(Vector3 from, Vector3 to, float radius, CoolingAgent agent)
        {
            if (!BurnRules.Extinguishes(agent)) return;
            foreach (var client in NetworkManager.ConnectedClientsList)
            {
                var health = client.PlayerObject != null ? client.PlayerObject.GetComponent<PlayerHealth>() : null;
                if (health == null || !health.IsBurning) continue;
                if (BurnRules.HitsBody(health.transform.position, _config.BurnBodyHeight, _config.BurnBodyRadius, from, to, radius))
                    health.Extinguish(agent.ToString().ToLowerInvariant());
            }
        }

        // [Server] Гравець, що горить: у водоймі — гасне, інакше часом підпалює вогонь поруч.
        void TickBurning(PlayerHealth health, float dt)
        {
            var feet = health.transform.position;
            foreach (var body in _waterBodies)
            {
                if (body == null || !body.Conductive) continue;
                if (!WaterConduction.Contains(body.Body, feet, 0f)) continue;
                health.Extinguish(body.DisplayName);
                return;
            }
            if (_fire != null && Random.value < BurnRules.ChanceInStep(_config.BurnSpreadPerSecond, dt)
                && _fire.IgniteAt(feet, _config.BurnSpreadRadius))
                Debug.Log($"[Fire] Burning player {health.OwnerClientId} set fire nearby");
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
                if (heatTick && health.IsBurning) TickBurning(health, _config.HeatTickInterval);
                if (health.IsDown) down++;

                var carrier = client.PlayerObject.GetComponent<PlayerCarrier>();
                if (carrier != null) TryReviveAtAmbulance(carrier);
                if (!health.IsDown && NearAmbulance(health.transform.position))
                    health.Heal(_config.AmbulanceHealPerSecond * Time.deltaTime);
            }

            if (players > 0 && down == players)
            {
                // Місія показує поразку сама (екран, перемотка). Без місії — звичайна поразка раунду.
                var mission = _context != null ? _context.Mission : null;
                if (mission == null || !mission.HandleTeamDown())
                {
                    Debug.Log("[Health] Everyone is down — defeat");
                    gameState.EndRound(RoundOutcome.Defeat);
                }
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

        bool NearAmbulance(Vector3 position)
        {
            float r2 = _config.AmbulanceHealRadius * _config.AmbulanceHealRadius;
            foreach (var point in _ambulancePoints)
            {
                if (point != null && (point.position - position).sqrMagnitude <= r2) return true;
            }
            return false;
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
