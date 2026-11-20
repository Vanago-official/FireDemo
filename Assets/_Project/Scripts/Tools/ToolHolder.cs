using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Tools
{
    /// <summary>
    /// Передає ЛКМ/ПКМ інструменту в руках гравця. Власник читає кнопки й шле намір,
    /// сервер викликає методи <see cref="ITool"/>. Що саме в руках, вирішує
    /// <c>PlayerInteractor</c> через <see cref="Equip"/>/<see cref="Unequip"/>.
    /// </summary>
    public sealed class ToolHolder : NetworkBehaviour
    {
        [SerializeField] Player.PlayerInputReader _input;
        [Tooltip("Точка очей гравця (Head).")]
        [SerializeField] Transform _eyes;
        [Tooltip("Як часто слати приціл, поки кнопка затиснута, с.")]
        [SerializeField, Min(0.02f)] float _aimSendInterval = 0.05f;
        [Tooltip("Фізичний стан гравця: збитий з ніг не натискає кнопки інструмента.")]
        [SerializeField] Player.PlayerPhysicsBody _physicsBody;

        // Сервер: що в руках. Власник: чи є інструмент (щоб знати, куди йде ЛКМ).
        readonly NetworkVariable<NetworkBehaviourReference> _tool = new();

        ITool _equipped;
        ToolUseContext _context;
        bool _primaryDown, _secondaryDown;
        float _nextAimSend;

        /// <summary>Інструмент у руках (на будь-якій машині), або null.</summary>
        public ITool Current =>
            _tool.Value.TryGet(out NetworkBehaviour nb, NetworkManager) ? nb as ITool : null;

        /// <summary>[Server] Взяти інструмент у руки.</summary>
        public void Equip(ITool tool)
        {
            if (!IsServer || tool == null) return;
            Unequip();
            _equipped = tool;
            _context = new ToolUseContext { UserClientId = OwnerClientId, AimOrigin = _eyes.position, AimDirection = _eyes.forward };
            _tool.Value = new NetworkBehaviourReference((NetworkBehaviour)tool);
            tool.Equip(_context);
        }

        /// <summary>[Server] Прибрати інструмент з рук (скинули, кинули, раунд скинуто).</summary>
        public void Unequip()
        {
            if (!IsServer || _equipped == null) return;
            var tool = _equipped;
            _equipped = null;
            _tool.Value = default;
            // Безпечно, навіть якщо об'єкт уже знищено (Unity null).
            if (tool is Object obj && obj == null) return;
            tool.PrimaryStop(_context);
            tool.SecondaryStop(_context);
            tool.Unequip();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) Unequip();
        }

        void Update()
        {
            // Лише власник читає ввід.
            if (!IsSpawned || !IsOwner || !_input.IsEnabled) return;

            bool active = CursorLock.IsLocked && Current != null && (_physicsBody == null || _physicsBody.IsWalking);
            if (!active)
            {
                // Меню відкрили чи інструмент зник — відпускаємо кнопки.
                if (_primaryDown) { _primaryDown = false; PrimaryRpc(false, _eyes.position, _eyes.forward); }
                if (_secondaryDown) { _secondaryDown = false; SecondaryRpc(false, _eyes.position, _eyes.forward); }
                return;
            }

            if (_input.PrimaryPressed) { _primaryDown = true; PrimaryRpc(true, _eyes.position, _eyes.forward); }
            if (_input.PrimaryReleased && _primaryDown) { _primaryDown = false; PrimaryRpc(false, _eyes.position, _eyes.forward); }
            if (_input.SecondaryPressed) { _secondaryDown = true; SecondaryRpc(true, _eyes.position, _eyes.forward); }
            if (_input.SecondaryReleased && _secondaryDown) { _secondaryDown = false; SecondaryRpc(false, _eyes.position, _eyes.forward); }

            // Приціл шлемо, поки кнопка затиснута або інструмент просить сам (наконечник шланга відкритий).
            bool wantsAim = _primaryDown || _secondaryDown || Current is IContinuousAimTool { WantsAim: true };
            if (wantsAim && Time.unscaledTime >= _nextAimSend)
            {
                _nextAimSend = Time.unscaledTime + _aimSendInterval;
                AimRpc(_eyes.position, _eyes.forward);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PrimaryRpc(bool down, Vector3 origin, Vector3 direction)
        {
            if (_equipped == null) return;
            UpdateContext(origin, direction);
            if (down) _equipped.PrimaryStart(_context);
            else _equipped.PrimaryStop(_context);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SecondaryRpc(bool down, Vector3 origin, Vector3 direction)
        {
            if (_equipped == null) return;
            UpdateContext(origin, direction);
            if (down) _equipped.SecondaryStart(_context);
            else _equipped.SecondaryStop(_context);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void AimRpc(Vector3 origin, Vector3 direction)
        {
            if (_equipped == null) return;
            UpdateContext(origin, direction);
            _equipped.AimUpdated(_context);
        }

        void UpdateContext(Vector3 origin, Vector3 direction)
        {
            _context.AimOrigin = origin;
            _context.AimDirection = direction.sqrMagnitude > 1e-6f ? direction.normalized : _eyes.forward;
        }
    }
}
