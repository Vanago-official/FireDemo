using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Фізичний предмет, який можна нести перед прицілом (ЛКМ з порожніми руками):
    /// ящики, а також предмети з руки — так їх можна піднести другу.
    /// Сервер тягне тіло до точки прицілу; важчі тягнуться повільніше.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CarryableBody : NetworkBehaviour
    {
        public const ulong NoCarrier = ulong.MaxValue;

        [SerializeField] InteractionConfig _config;
        [Tooltip("Назва для підказки: crate, rock…")]
        [SerializeField] string _displayName = "crate";

        readonly NetworkVariable<ulong> _carrier = new(NoCarrier);

        Rigidbody _body;
        Vector3 _aimOrigin, _aimDirection;
        float _holdDistance;
        double _lastAimTime;

        public string DisplayName => _displayName;
        public bool IsCarried => _carrier.Value != NoCarrier;
        public ulong Carrier => _carrier.Value;
        public float Mass => _body.mass;

        void Awake() => _body = GetComponent<Rigidbody>();

        public override void OnNetworkDespawn()
        {
            if (IsServer) _carrier.Value = NoCarrier;
        }

        /// <summary>[Server] Почати нести. Відстань фіксується на момент захоплення.</summary>
        public bool TryBeginCarry(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer) return false;
            if (IsCarried && Carrier != clientId) return false;

            _carrier.Value = clientId;
            _holdDistance = Mathf.Clamp(Vector3.Distance(aimOrigin, _body.worldCenterOfMass),
                _config.CarryMinDistance, _config.Reach);
            UpdateAim(clientId, aimOrigin, aimDirection);
            _body.WakeUp();
            return true;
        }

        /// <summary>[Server] Новий напрямок прицілу від того, хто несе.</summary>
        public void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || Carrier != clientId) return;
            _aimOrigin = aimOrigin;
            _aimDirection = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            _lastAimTime = NetworkManager.ServerTime.Time;
        }

        /// <summary>[Server] Перестати нести (лише той, хто несе).</summary>
        public void EndCarry(ulong clientId)
        {
            if (!IsServer || Carrier != clientId) return;
            ForceRelease();
        }

        /// <summary>[Server] Кинути те, що несеш (Q з утриманням), — відпустити з початковою швидкістю.</summary>
        public void Throw(ulong clientId, Vector3 velocity)
        {
            if (!IsServer || Carrier != clientId) return;
            ForceRelease();
            if (_body.isKinematic) return;
            _body.linearVelocity = velocity;
            _body.WakeUp();
        }

        /// <summary>[Server] Відпустити незалежно від того, хто несе.</summary>
        public void ForceRelease()
        {
            if (!IsServer) return;
            _carrier.Value = NoCarrier;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !IsCarried) return;

            // Немає оновлень прицілу (гравець вийшов, мережа «лягла») — відпускаємо.
            if (NetworkManager.ServerTime.Time - _lastAimTime > _config.CarryTimeout)
            {
                ForceRelease();
                return;
            }

            if (_body.isKinematic) return;

            var target = _aimOrigin + _aimDirection * _holdDistance;
            var center = _body.worldCenterOfMass;
            if ((target - center).sqrMagnitude > _config.CarryBreakDistance * _config.CarryBreakDistance)
            {
                // Застряг за стіною чи впав — відпускаємо, щоб не тягнути крізь світ.
                ForceRelease();
                return;
            }

            _body.linearVelocity = InteractionRules.CarryVelocity(center, target, _config.CarryGain,
                _config.CarryMaxSpeed, _body.mass, _config.CarryReferenceMass);
            // Гасимо обертання, щоб предмет не крутився в «руках».
            _body.angularVelocity *= 0.8f;
        }
    }
}
