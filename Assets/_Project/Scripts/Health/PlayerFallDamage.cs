using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Шкода від падіння й ударів тілом у нокдауні. Рух owner-authoritative, тож швидкість приземлення знає лише
    /// власник — він шле її серверу, а сервер рахує шкоду. На префабі гравця.
    /// </summary>
    public sealed class PlayerFallDamage : NetworkBehaviour
    {
        [SerializeField] HealthConfig _config;
        [SerializeField] PlayerController _controller;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [SerializeField] PlayerHealth _health;
        [SerializeField] PlayerFeedback _feedback;

        float _lastSent = float.NegativeInfinity;
        float _lastApplied = float.NegativeInfinity;

        public override void OnNetworkSpawn()
        {
            if (IsOwner && _physicsBody != null) _physicsBody.Impacted += Report;
        }

        public override void OnNetworkDespawn()
        {
            if (_physicsBody != null) _physicsBody.Impacted -= Report;
        }

        // [Owner] Приземлення на ногах.
        void Update()
        {
            if (!IsSpawned || !IsOwner || _controller == null || _controller.Motor == null) return;
            float landing = _controller.Motor.LandingSpeed;
            if (landing > 0f) Report(landing);
        }

        // [Owner] Будь-який удар: приземлення або тіло в нокдауні об щось.
        void Report(float speed)
        {
            if (speed < _config.FallDamageMinSpeed || Time.time - _lastSent < _config.FallCooldown) return;
            _lastSent = Time.time;
            if (_feedback != null) _feedback.LocalShake(Mathf.Clamp01(speed / 25f), 14f);
            FallRpc(speed);
        }

        [Rpc(SendTo.Server)]
        void FallRpc(float speed)
        {
            if (!IsServer || _health == null || _health.IsDown) return;
            if (Time.time - _lastApplied < _config.FallCooldown) return;
            _lastApplied = Time.time;
            float damage = FallRules.Damage(speed, _config);
            if (damage <= 0f) return;
            bool knock = FallRules.Knocks(speed, _config) && _health.CanAct;
            Debug.Log($"[Health] Player {OwnerClientId} hit the ground at {speed:0.0} m/s: -{damage:0} HP{(knock ? ", knocked" : string.Empty)}");
            _health.ApplyDamage(damage);
            if (knock) _health.Knock(Vector3.zero, _config.FallKnockSeconds);
        }
    }
}
