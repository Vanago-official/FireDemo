using System.Collections.Generic;
using FireDemo.Axe;
using FireDemo.Health;
using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>
    /// Предмет, що б'є, коли сильно в щось влітає: ранить і збиває гравців, ламає <see cref="Breakable"/>
    /// (камінь розбиває вікно). Сила удару — імпульс зіткнення, тож важке б'є сильніше за легке.
    /// Того, хто тримає чи щойно кинув, не б'є. Усе рахує сервер. На динамічних пропах (не на сокирі — у неї свій кидок).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ImpactDamage : NetworkBehaviour
    {
        const ulong NoHolder = ulong.MaxValue;

        [SerializeField] ImpactConfig _config;
        [Tooltip("Множник сили удару по гравцях (шланг, що метляється, б'є часто — слабше).")]
        [SerializeField, Min(0f)] float _playerHitScale = 1f;

        Rigidbody _body;
        PickupItem _pickup;
        CarryableBody _carryable;
        ulong _holder = NoHolder;
        bool _isHeld;
        float _releasedAt = float.NegativeInfinity;
        // Швидкість тіла до кроку фізики: в OnCollisionEnter вона вже після зіткнення.
        Vector3 _lastVelocity;
        readonly Dictionary<int, float> _lastHit = new();

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
            _carryable = GetComponent<CarryableBody>();
        }

        // [Server] Стежимо, хто тримає предмет, щоб не бити його самого одразу після кидка.
        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            _lastVelocity = _body.isKinematic ? Vector3.zero : _body.linearVelocity;
            ulong holder = NoHolder;
            if (_pickup != null && _pickup.IsHeld && transform.parent != null)
            {
                var holderObject = transform.parent.GetComponentInParent<NetworkObject>();
                if (holderObject != null) holder = holderObject.OwnerClientId;
            }
            else if (_carryable != null && _carryable.IsCarried)
            {
                holder = _carryable.Carrier;
            }

            if (holder != NoHolder)
            {
                _holder = holder;
                _isHeld = true;
            }
            else if (_isHeld)
            {
                _isHeld = false;
                _releasedAt = Time.time;
            }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (!IsServer || !IsSpawned || _config == null) return;
            float speed = collision.relativeVelocity.magnitude;
            if (!ImpactRules.IsHit(speed, _config)) return;
            float impulse = collision.impulse.magnitude;
            // Імпульс зіткнення з CharacterController буває нульовим — оцінюємо з власної маси й швидкості.
            if (impulse < 1e-3f) impulse = _body.mass * speed;
            var collider = collision.collider;

            int key = collider.GetInstanceID();
            if (_lastHit.TryGetValue(key, out float last) && Time.time - last < _config.TargetCooldown) return;

            // Напрямок удару: куди летів предмет відносно цілі.
            var direction = -collision.relativeVelocity;

            var health = collider.GetComponentInParent<PlayerHealth>();
            if (health != null)
            {
                if (health.IsDown) return;
                if (!ImpactRules.CanHitPlayer(health.OwnerClientId, _holder, _isHeld, Time.time - _releasedAt, _config.ThrowerGraceSeconds))
                    return;
                // Б'є лише сам рух предмета в бік гравця: вбіг у ящик, що лежить, — не удар.
                float approach = ImpactRules.ApproachSpeed(_lastVelocity, health.transform.position - _body.position);
                if (!ImpactRules.IsHit(approach, _config)) return;
                float playerImpulse = _body.mass * approach * _playerHitScale;
                float damage = ImpactRules.PlayerDamage(playerImpulse, _config);
                // Уже збитого (лежить рагдолом) повторно не збиваємо — інакше удар за ударом він не встане.
                bool knock = health.Condition != PlayerCondition.Knocked && ImpactRules.Knocks(playerImpulse, _config);
                if (damage <= 0f && !knock) return;
                _lastHit[key] = Time.time;
                Debug.Log($"[Impact] {name} hit player {health.OwnerClientId}: {impulse:0.0} N·s, -{damage:0} HP{(knock ? ", knocked" : string.Empty)}");
                if (damage > 0f) health.ApplyDamage(damage);
                if (knock) health.Knock(ImpactRules.KnockVelocity(direction, _config.KnockPush), _config.KnockSeconds);
                return;
            }

            var breakable = collider.GetComponentInParent<Breakable>();
            int hits = breakable != null && !breakable.IsBroken
                ? ImpactRules.HitCount(impulse, breakable.MinImpactImpulse, _config.MaxHitsPerImpact)
                : 0;
            if (hits > 0)
            {
                _lastHit[key] = Time.time;
                var push = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.zero;
                bool broken = false;
                for (int i = 0; i < hits && !broken; i++) broken = breakable.Hit(push);
                Debug.Log($"[Impact] {name} hit {breakable.name}: {impulse:0.0} N·s = {hits} hit(s){(broken ? ", broken" : string.Empty)}");
            }

            if (_lastHit.Count > 64) _lastHit.Clear();
        }
    }
}
