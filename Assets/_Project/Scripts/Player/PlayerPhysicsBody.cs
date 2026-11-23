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
        [Tooltip("Обертання при поштовху, рад/с: тіло перекидається в бік поштовху (плюс трохи випадкового).")]
        [SerializeField, Min(0f)] float _tumble = 4f;

        [Header("Тіло в нокдауні")]
        [Tooltip("Тертя капсули: більше — менше ковзає, більше котиться.")]
        [SerializeField, Range(0f, 1f)] float _friction = 0.7f;
        [SerializeField, Range(0f, 1f)] float _bounciness = 0.15f;
        [Tooltip("Загасання обертання: тіло не крутиться дзиґою, а перекочується й зупиняється.")]
        [SerializeField, Min(0f)] float _angularDamping = 1.2f;
        [SerializeField, Min(0f)] float _linearDamping = 0.05f;
        [SerializeField, Min(1f)] float _maxAngularVelocity = 12f;
        [Tooltip("Удари тіла повільніші за це (м/с) — не події.")]
        [SerializeField, Min(0f)] float _impactMinSpeed = 2f;

        [Header("Підйом")]
        [Tooltip("За скільки тіло з лежачого стає вертикально, с.")]
        [SerializeField, Min(0f)] float _getUpSeconds = 0.6f;

        Rigidbody _body;
        CharacterController _characterController;
        Vector3 _pendingImpulse;
        float _pendingUntil;

        // [Owner] Підйом: тіло плавно стає вертикально, керування ще немає.
        bool _gettingUp;
        float _getUpTime;
        Vector3 _getUpFromPosition, _getUpToPosition;
        Quaternion _getUpFromRotation, _getUpToRotation;

        public BodyMode Mode { get; private set; } = BodyMode.Walking;

        /// <summary>Ходить і вже встав (у власника підйом теж рахується «не ходить»).</summary>
        public bool IsWalking => Mode == BodyMode.Walking && !_gettingUp;

        /// <summary>[Owner] Тіло в нокдауні вдарилось об щось; параметр — швидкість удару вздовж нормалі, м/с.</summary>
        public event System.Action<float> Impacted;

        IRagdollForce[] _ragdollForces;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _characterController = GetComponent<CharacterController>();
            _body.isKinematic = true;
            // Інтерполяція — лише в нокдауні: на ходьбі kinematic-тіло з інтерполяцією щокадру повертало
            // трансформ до своєї інтерпольованої пози поверх руху CharacterController — гравця смикало на бігу.
            _body.interpolation = RigidbodyInterpolation.None;
            _body.maxAngularVelocity = _maxAngularVelocity;
            _ragdollForces = GetComponents<IRagdollForce>();
            if (_ragdollCollider != null)
            {
                _ragdollCollider.enabled = false;
                _ragdollCollider.sharedMaterial = new PhysicsMaterial("PlayerRagdoll")
                {
                    dynamicFriction = _friction,
                    staticFriction = _friction,
                    bounciness = _bounciness,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Average,
                };
            }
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
                    _body.isKinematic = true;
                    _body.interpolation = RigidbodyInterpolation.None;
                    _ragdollCollider.enabled = false;
                    if (previous == BodyMode.Ragdoll && _getUpSeconds > 0f) BeginGetUp();
                    else
                    {
                        StandUp();
                        _characterController.enabled = true;
                    }
                    break;

                case BodyMode.Ragdoll:
                    _gettingUp = false;
                    _body.linearDamping = _linearDamping;
                    _body.angularDamping = _angularDamping;
                    var velocity = _characterController.enabled ? _characterController.velocity : Vector3.zero;
                    _characterController.enabled = false;
                    _ragdollCollider.enabled = true;
                    _body.isKinematic = false;
                    _body.interpolation = RigidbodyInterpolation.Interpolate;
                    _body.position = transform.position;
                    _body.rotation = transform.rotation;
                    _body.linearVelocity = velocity;
                    break;

                case BodyMode.Attached:
                    _gettingUp = false;
                    _characterController.enabled = false;
                    _ragdollCollider.enabled = false;
                    _body.isKinematic = true;
                    _body.interpolation = RigidbodyInterpolation.None;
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
            if (!IsSpawned || !IsOwner) return;
            if (Mode == BodyMode.Ragdoll && !_body.isKinematic)
            {
                foreach (var f in _ragdollForces)
                {
                    if (f.TryGetRagdollForce(out var acceleration, out var point))
                        _body.AddForceAtPosition(acceleration * _body.mass, point, ForceMode.Force);
                }
            }
            if (_pendingImpulse == Vector3.zero) return;
            if (Mode == BodyMode.Ragdoll)
            {
                _body.AddForce(_pendingImpulse, ForceMode.VelocityChange);
                // Перекидаємось у бік поштовху: вісь — перпендикуляр до нього в площині підлоги.
                var flat = Vector3.ProjectOnPlane(_pendingImpulse, Vector3.up);
                var axis = flat.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, flat.normalized) : Random.onUnitSphere;
                _body.AddTorque((axis + Random.insideUnitSphere * 0.4f) * _tumble, ForceMode.VelocityChange);
                _pendingImpulse = Vector3.zero;
            }
            else if (Time.time > _pendingUntil)
            {
                _pendingImpulse = Vector3.zero;
            }
        }

        void Update()
        {
            if (!_gettingUp) return;
            _getUpTime += Time.deltaTime;
            float k = Mathf.Clamp01(_getUpTime / _getUpSeconds);
            // Повільно на початку і в кінці — як людина, що підводиться.
            float s = k * k * (3f - 2f * k);
            transform.SetPositionAndRotation(
                Vector3.Lerp(_getUpFromPosition, _getUpToPosition, s),
                Quaternion.Slerp(_getUpFromRotation, _getUpToRotation, s));
            if (k < 1f) return;
            _gettingUp = false;
            _body.position = transform.position;
            _body.rotation = transform.rotation;
            _characterController.enabled = true;
        }

        /// <summary>[Owner] Перервати підйом і одразу стати на ноги (телепорт).</summary>
        public void CancelGetUp()
        {
            if (!_gettingUp) return;
            _gettingUp = false;
            transform.SetPositionAndRotation(_getUpToPosition, _getUpToRotation);
            _characterController.enabled = true;
        }

        // [Owner] Удари тіла в нокдауні — для тремтіння камери й шкоди від падіння.
        void OnCollisionEnter(Collision collision)
        {
            if (!IsOwner || Mode != BodyMode.Ragdoll || collision.contactCount == 0) return;
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(0).normal));
            if (speed >= _impactMinSpeed) Impacted?.Invoke(speed);
        }

        // Підйом: запам'ятовуємо, де лежимо, рахуємо, де стоятимемо, і плавно переходимо (Update).
        void BeginGetUp()
        {
            _getUpFromPosition = transform.position;
            _getUpFromRotation = transform.rotation;
            StandUp();
            _getUpToPosition = transform.position;
            _getUpToRotation = transform.rotation;
            transform.SetPositionAndRotation(_getUpFromPosition, _getUpFromRotation);
            _getUpTime = 0f;
            _gettingUp = true;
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
            if (!_body.isKinematic)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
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
