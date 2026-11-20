using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Player
{
    public enum BodyMode : byte
    {
        /// <summary>Звичайна ходьба на CharacterController.</summary>
        Walking,
        /// <summary>Фізичний стан: тіло-капсула на Rigidbody, без керування.</summary>
        Ragdoll,
        /// <summary>Тіло прикріплене до чогось (товариш несе на плечі): без фізики й колайдерів.</summary>
        Attached,
    }

    /// <summary>
    /// Перемикає гравця між ходьбою і фізичним станом. Режим задає інша система
    /// (на всіх машинах однаково, з мережевого стану). Рух owner-authoritative, тому
    /// фізику симулює лише власник; інші бачать результат через NetworkTransform.
    /// Сервер штовхає тіло через <see cref="SendImpulse"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(CharacterController))]
    public sealed class PlayerPhysicsBody : NetworkBehaviour
    {
        [Tooltip("Капсула фізичного стану (вимкнена під час ходьби).")]
        [SerializeField] CapsuleCollider _ragdollCollider;
        [Tooltip("Скільки чекати режиму Ragdoll для імпульсу, що прийшов раніше за стан, с.")]
        [SerializeField, Min(0f)] float _pendingImpulseTimeout = 1f;
        [Tooltip("Випадкове обертання при поштовху, рад/с — щоб падіння виглядало смішніше.")]
        [SerializeField, Min(0f)] float _tumble = 4f;

        Rigidbody _body;
        CharacterController _characterController;
        Vector3 _pendingImpulse;
        float _pendingUntil;

        public BodyMode Mode { get; private set; } = BodyMode.Walking;
        public bool IsWalking => Mode == BodyMode.Walking;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _characterController = GetComponent<CharacterController>();
            _body.isKinematic = true;
            if (_ragdollCollider != null) _ragdollCollider.enabled = false;
        }

        /// <summary>Перейти в режим (викликається на всіх машинах).</summary>
        public void SetMode(BodyMode mode)
        {
            if (mode == Mode) return;
            var previous = Mode;
            Mode = mode;

            if (!IsOwner)
            {
                // Чужий гравець: колайдер CharacterController лишається для променів (взаємодія),
                // крім «на плечі» — щоб не штовхав носія.
                _characterController.enabled = mode != BodyMode.Attached;
                return;
            }

            switch (mode)
            {
                case BodyMode.Walking:
                    StandUp();
                    _body.isKinematic = true;
                    _ragdollCollider.enabled = false;
                    _characterController.enabled = true;
                    break;

                case BodyMode.Ragdoll:
                    var velocity = _characterController.enabled ? _characterController.velocity : Vector3.zero;
                    _characterController.enabled = false;
                    _ragdollCollider.enabled = true;
                    _body.isKinematic = false;
                    _body.position = transform.position;
                    _body.rotation = transform.rotation;
                    _body.linearVelocity = velocity;
                    break;

                case BodyMode.Attached:
                    _characterController.enabled = false;
                    _ragdollCollider.enabled = false;
                    _body.isKinematic = true;
                    break;
            }
        }

        /// <summary>[Server] Штовхнути гравця (діє, коли він у фізичному стані).</summary>
        public void SendImpulse(Vector3 impulse)
        {
            if (!IsServer) return;
            ImpulseRpc(impulse);
        }

        [Rpc(SendTo.Owner)]
        void ImpulseRpc(Vector3 impulse)
        {
            // Імпульс може прийти раніше за зміну стану (RPC швидші за NetworkVariable).
            _pendingImpulse += impulse;
            _pendingUntil = Time.time + _pendingImpulseTimeout;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsOwner || _pendingImpulse == Vector3.zero) return;
            if (Mode == BodyMode.Ragdoll)
            {
                _body.AddForce(_pendingImpulse, ForceMode.VelocityChange);
                _body.AddTorque(Random.insideUnitSphere * _tumble, ForceMode.VelocityChange);
                _pendingImpulse = Vector3.zero;
            }
            else if (Time.time > _pendingUntil)
            {
                _pendingImpulse = Vector3.zero;
            }
        }

        // Встаємо там, де лежить тіло: вертикально, з тим самим напрямком погляду, ногами на землі.
        void StandUp()
        {
            var center = transform.TransformPoint(_ragdollCollider.center);
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(transform.up, Vector3.up);
            float yaw = forward.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(forward).eulerAngles.y : transform.eulerAngles.y;

            // Pivot — біля ніг, а тіло могло лягти будь-як: шукаємо землю під центром тіла.
            var position = center + Vector3.down * _ragdollCollider.radius;
            if (Core.PhysicsQueries.RaycastIgnoring(transform, center, Vector3.down, 3f, out var hit))
                position = hit.point + Vector3.up * 0.02f;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            _body.position = position;
            _body.rotation = transform.rotation;
        }
    }

    /// <summary>
    /// Компонент гравця, що впливає на швидкість ходьби (оглушення, важка ноша).
    /// <see cref="PlayerController"/> множить швидкість на всі модифікатори.
    /// </summary>
    public interface IMovementModifier
    {
        float SpeedMultiplier { get; }
        bool CanSprint { get; }
    }
}
