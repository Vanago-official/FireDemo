using System.Collections.Generic;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// Гравця можна збити з ніг, вбігши в нього з розгону. Поштовх приходить від <see cref="PlayerShove"/> товариша.
    /// Повільніше — товариш просто стоїть стіною (рух owner-authoritative, його позицію не чіпаємо). На префабі гравця.
    /// </summary>
    public sealed class PlayerBump : NetworkBehaviour, IShoveable
    {
        [SerializeField] ImpactConfig _config;
        [SerializeField] PlayerHealth _health;

        // [Server] Коли кожен гравець востаннє збив цього.
        readonly Dictionary<ulong, float> _lastBump = new();

        public float Mass => _config.PlayerMass;

        /// <summary>[Server] Інший гравець вбіг у цього.</summary>
        public void Shove(ulong byClient, Vector3 impulse, Vector3 point, Vector3 pusherVelocity)
        {
            if (!IsServer || !IsSpawned || byClient == OwnerClientId || _health == null || !_health.CanAct) return;

            var direction = transform.position - point;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) direction = pusherVelocity;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-4f) return;
            direction.Normalize();

            float closing = Vector3.Dot(pusherVelocity, direction);
            float since = _lastBump.TryGetValue(byClient, out float last) ? Time.time - last : float.MaxValue;
            if (!ImpactRules.BumpKnocks(closing, since, _config)) return;

            _lastBump[byClient] = Time.time;
            Debug.Log($"[Impact] Player {byClient} ran into player {OwnerClientId} at {closing:0.0} m/s — knocked down");
            _health.Knock(ImpactRules.KnockVelocity(direction, closing * _config.BumpPushPerSpeed), _config.BumpKnockSeconds);
        }
    }
}
