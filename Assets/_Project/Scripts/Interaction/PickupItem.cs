using FireDemo.Tools;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Предмет, який можна взяти в руки (E). У руках сервер чіпляє його до гравця
    /// (NetworkObject-парентинг), а кожна машина сама ставить предмет у точку рук відносно
    /// свого (інтерпольованого) гравця — без затримки й розсинхрону. Фізику симулює лише сервер.
    /// У неактивному слоті інвентаря предмет теж почеплений на гравця, але схований (<see cref="IsStowed"/>).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(NetworkRigidbody))]
    public sealed class PickupItem : NetworkBehaviour
    {
        [Tooltip("Назва для підказки: rock, axe, extinguisher.")]
        [SerializeField] string _displayName = "item";
        [Tooltip("Лягає в інвентар. Шланг і кінець дроту — ні: їх носять лише в руках.")]
        [SerializeField] bool _canStow = true;

        readonly NetworkVariable<bool> _isHeld = new();
        readonly NetworkVariable<Vector3> _holdLocalPosition = new();
        readonly NetworkVariable<bool> _isStowed = new();

        Rigidbody _body;
        NetworkRigidbody _networkBody;
        NetworkTransform _networkTransform;
        Collider[] _colliders;
        Renderer[] _renderers;
        CarryableBody _carryable;
        IReleaseHandler[] _releaseHandlers;

        public string DisplayName => _displayName;
        public bool IsHeld => _isHeld.Value;
        public bool CanStow => _canStow;

        /// <summary>Лежить у неактивному слоті інвентаря (схований на гравці).</summary>
        public bool IsStowed => _isStowed.Value;
        public Rigidbody Body => _body;

        /// <summary>Інструмент на цьому предметі, якщо є.</summary>
        public ITool Tool { get; private set; }

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _networkBody = GetComponent<NetworkRigidbody>();
            _networkTransform = GetComponent<NetworkTransform>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _renderers = GetComponentsInChildren<Renderer>(true);
            _carryable = GetComponent<CarryableBody>();
            Tool = GetComponent<ITool>();
            _releaseHandlers = GetComponents<IReleaseHandler>();
        }

        public override void OnNetworkSpawn()
        {
            _isHeld.OnValueChanged += HandleHeldChanged;
            _isStowed.OnValueChanged += HandleStowedChanged;
            ApplyHeld(_isHeld.Value);
            ApplyStowed(_isStowed.Value);
        }

        public override void OnNetworkDespawn()
        {
            _isHeld.OnValueChanged -= HandleHeldChanged;
            _isStowed.OnValueChanged -= HandleStowedChanged;
        }

        /// <summary>[Server] Сховати в слот (true) або дістати в руки (false). Лише для почепленого предмета.</summary>
        public void SetStowed(bool stowed)
        {
            if (!IsServer || !IsHeld || _isStowed.Value == stowed) return;
            _isStowed.Value = stowed;
        }

        /// <summary>[Server] Почепити предмет на гравця.</summary>
        public bool TryAttach(NetworkObject holder, Vector3 localOffset)
        {
            if (!IsServer || IsHeld) return false;

            // Хтось ніс його перед прицілом — забираємо (так можна передати предмет другу).
            if (_carryable != null) _carryable.ForceRelease();

            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _networkBody.SetIsKinematic(true);

            if (!NetworkObject.TrySetParent(holder, worldPositionStays: false))
            {
                _networkBody.SetIsKinematic(false);
                return false;
            }

            _isStowed.Value = false;
            _holdLocalPosition.Value = localOffset;
            transform.localPosition = localOffset;
            transform.localRotation = Quaternion.identity;
            _isHeld.Value = true;
            return true;
        }

        /// <summary>[Server] Відпустити предмет у світ з початковою швидкістю.</summary>
        public void Release(Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            if (!IsServer || !IsHeld) return;

            NetworkObject.TryRemoveParent(worldPositionStays: true);
            transform.SetPositionAndRotation(position, rotation);
            _isHeld.Value = false;
            _isStowed.Value = false;
            // Телепорт: клієнти ставлять предмет у нову точку одразу, без інтерполяції зі старої.
            if (_networkTransform != null) _networkTransform.Teleport(position, rotation, transform.localScale);

            _networkBody.SetIsKinematic(false);
            _body.position = position;
            _body.rotation = rotation;
            _body.linearVelocity = velocity;
            // Трохи обертання — щоб кинутий предмет виглядав живіше.
            _body.angularVelocity = Random.insideUnitSphere * 2f;
            // Предмет може сам задати політ (сокира летить із закрутом).
            foreach (var handler in _releaseHandlers) handler.OnReleased(velocity);
        }

        void LateUpdate()
        {
            // У руках позу задаємо самі (після NetworkTransform): предмет точно в руках
            // того гравця, якого бачить ця машина.
            if (!IsSpawned || !IsHeld || transform.parent == null) return;
            transform.localPosition = _holdLocalPosition.Value;
            transform.localRotation = Quaternion.identity;
        }

        void HandleHeldChanged(bool previous, bool current) => ApplyHeld(current);
        void HandleStowedChanged(bool previous, bool current) => ApplyStowed(current);

        // Схований предмет не малюється. forceRenderingOff не чіпає enabled, яким керують самі
        // інструменти (вода у відрі, частинки), — після «дістати» все як було.
        void ApplyStowed(bool stowed)
        {
            foreach (var r in _renderers)
            {
                if (r != null) r.forceRenderingOff = stowed;
            }
        }

        // Колайдери вимкнені в руках на всіх машинах: предмет не штовхає власника
        // і не перекриває приціл.
        void ApplyHeld(bool held)
        {
            foreach (var c in _colliders)
            {
                if (c != null) c.enabled = !held;
            }
        }
    }
}
