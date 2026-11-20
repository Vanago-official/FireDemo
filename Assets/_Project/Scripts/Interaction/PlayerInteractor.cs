using FireDemo.Core;
using FireDemo.Player;
using FireDemo.Tools;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Взаємодія гравця зі світом.
    /// Власник: raycast з очей, вибір дії (<see cref="InteractionRules"/>), RPC з наміром.
    /// Сервер: перевірка дальності, підбір/скидання/кидок, перенесення перед прицілом.
    /// E — взаємодія або підбір; ЛКМ (порожні руки) — нести; Q — скинути, утримання Q — кинути.
    /// ЛКМ/ПКМ з інструментом обробляє <see cref="ToolHolder"/>.
    /// </summary>
    public sealed class PlayerInteractor : NetworkBehaviour, ILocalPlayerInfo
    {
        [SerializeField] InteractionConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] ToolHolder _toolHolder;
        [Tooltip("Точка очей гравця (Head): звідси raycast і приціл.")]
        [SerializeField] Transform _eyes;
        [Tooltip("Фізичний стан гравця: збитий з ніг не взаємодіє (лише Q — відпустити).")]
        [SerializeField] PlayerPhysicsBody _physicsBody;

        readonly NetworkVariable<NetworkObjectReference> _held = new();

        // --- Власник ---
        ThrowCharge _throwCharge;
        TargetKind _targetKind;
        IInteractable _interactable;
        NetworkBehaviour _interactableBehaviour;
        PickupItem _targetPickup;
        CarryableBody _targetCarryable;
        CarryableBody _carrying;
        float _nextAimSend;
        GameContext _context;
        readonly Collider[] _assistBuffer = new Collider[16];
        IHandsBlocker[] _handsBlockers;

        public string TargetPrompt { get; private set; } = string.Empty;
        public string HeldPrompt { get; private set; } = string.Empty;
        public float ThrowCharge => _throwCharge != null ? _throwCharge.Charge(Time.unscaledTimeAsDouble) : 0f;

        public float ToolGauge
        {
            get
            {
                var held = HeldItem;
                if (held == null || held.Tool is not IToolGauge gauge) return -1f;
                return gauge.TryGetGauge(out float value) ? value : -1f;
            }
        }

        /// <summary>Предмет у руках (на будь-якій машині), або null.</summary>
        public PickupItem HeldItem =>
            _held.Value.TryGet(out NetworkObject obj, NetworkManager) ? obj.GetComponent<PickupItem>() : null;

        /// <summary>Руки зайняті не предметом (несе товариша тощо).</summary>
        public bool HandsBlocked
        {
            get
            {
                _handsBlockers ??= GetComponents<IHandsBlocker>();
                foreach (var b in _handsBlockers)
                {
                    if (b.HandsBlocked) return true;
                }
                return false;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += HandleRoundReset;
            if (!IsOwner) return;

            _throwCharge = new ThrowCharge(_config.TapThreshold, _config.MaxChargeTime);
            _context = NetworkManager.GetComponent<GameContext>();
            if (_context != null) _context.LocalPlayer = this;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                GameEvents.RoundReset -= HandleRoundReset;
                // Гравець вийшов з предметом — кладемо предмет у світ, щоб не зник разом із ним.
                DropHeld(Vector3.zero);
            }
            if (IsOwner && _context != null && ReferenceEquals(_context.LocalPlayer, this)) _context.LocalPlayer = null;
        }

        // ================= Власник =================

        void Update()
        {
            if (!IsSpawned || !IsOwner || !_input.IsEnabled) return;

            var held = HeldItem;
            bool handsFull = held != null || HandsBlocked;
            bool holdingTool = held != null && held.Tool != null;
            bool active = CursorLock.IsLocked;
            bool canAct = _physicsBody == null || _physicsBody.IsWalking;

            ScanTarget(handsFull);

            if (!active)
            {
                StopCarrying();
                _throwCharge.Cancel();
                UpdatePrompts(held, handsFull, holdingTool);
                return;
            }

            if (!canAct)
            {
                // Збитий з ніг: ні E, ні ЛКМ; Q (відпустити предмет) працює нижче.
                ClearTarget();
                StopCarrying();
            }

            // E: двері/вікна/вимикачі або підбір.
            if (canAct && _input.InteractPressed)
            {
                switch (InteractionRules.ResolveUse(_targetKind, handsFull))
                {
                    case UseAction.Interact:
                        InteractRpc(new NetworkBehaviourReference(_interactableBehaviour));
                        break;
                    case UseAction.PickUp:
                        StopCarrying();
                        PickupRpc(new NetworkObjectReference(_targetPickup.NetworkObject));
                        break;
                }
            }

            // ЛКМ з порожніми руками: нести предмет перед прицілом.
            if (canAct && _input.PrimaryPressed &&
                InteractionRules.ResolvePrimary(_targetKind, handsFull, holdingTool) == PrimaryAction.Carry)
            {
                _carrying = _targetCarryable;
                BeginCarryRpc(new NetworkBehaviourReference(_carrying), _eyes.position, _eyes.forward);
            }
            if (_carrying != null)
            {
                if (!_input.PrimaryHeld || handsFull || !_carrying.IsSpawned) StopCarrying();
                else if (Time.unscaledTime >= _nextAimSend)
                {
                    _nextAimSend = Time.unscaledTime + _config.AimSendInterval;
                    CarryAimRpc(_eyes.position, _eyes.forward);
                }
            }

            // Q: коротко — скинути, утримання — заряд і кидок.
            // Працює і для предмета в руках, і для того, що несеш на ЛКМ.
            if (held != null || _carrying != null)
            {
                if (_input.DropPressed) _throwCharge.Press(Time.unscaledTimeAsDouble);
                if (_input.DropReleased && _throwCharge.IsHolding)
                {
                    var release = _throwCharge.Release(Time.unscaledTimeAsDouble);
                    if (held != null)
                    {
                        ThrowRpc(release.IsThrow, release.Charge, _eyes.forward);
                    }
                    else
                    {
                        // Сервер сам відпускає тіло — EndCarryRpc не потрібен.
                        _carrying = null;
                        ThrowCarriedRpc(release.IsThrow, release.Charge, _eyes.forward);
                    }
                }
            }
            else
            {
                _throwCharge.Cancel();
            }

            UpdatePrompts(held, handsFull, holdingTool);
        }

        void ScanTarget(bool handsFull)
        {
            ClearTarget();

            if (!PhysicsQueries.RaycastIgnoring(transform, _eyes.position, _eyes.forward, _config.Reach, out var hit))
                return;

            // Точне влучання — пріоритет.
            if (Resolve(hit.collider)) return;

            // «Магніт»: промінь влучив у підлогу чи стіну поруч із предметом — беремо найближчий.
            int count = Physics.OverlapSphereNonAlloc(hit.point, _config.AimAssistRadius, _assistBuffer,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Collider bestCollider = null;
            for (int i = 0; i < count; i++)
            {
                var c = _assistBuffer[i];
                if (c == hit.collider || !IsInteractiveCollider(c)) continue;
                float d = (c.ClosestPoint(hit.point) - hit.point).sqrMagnitude;
                if (d < best && InteractionRules.IsInReach(_eyes.position, c.ClosestPoint(_eyes.position), _config.Reach))
                {
                    best = d;
                    bestCollider = c;
                }
            }
            if (bestCollider != null) Resolve(bestCollider);
        }

        // Стіни, підлога й гравці «магнітом» не цікаві — лише те, з чим можна щось зробити
        // (гравець — IInteractable, але лише коли збитий).
        static bool IsInteractiveCollider(Collider c) =>
            c.GetComponentInParent<PickupItem>() != null ||
            c.GetComponentInParent<CarryableBody>() != null ||
            c.GetComponentInParent<IInteractable>() is { CanInteract: true };

        void ClearTarget()
        {
            _targetKind = TargetKind.None;
            _interactable = null;
            _interactableBehaviour = null;
            _targetPickup = null;
            _targetCarryable = null;
        }

        /// <summary>Що можна зробити з цим колайдером. true — знайдено хоч щось.</summary>
        bool Resolve(Collider collider)
        {
            foreach (var nb in collider.GetComponentsInParent<NetworkBehaviour>())
            {
                if (_interactable == null && nb is IInteractable interactable && interactable.CanInteract)
                {
                    _interactable = interactable;
                    _interactableBehaviour = nb;
                    _targetKind |= TargetKind.Interactable;
                }
                else if (_targetPickup == null && nb is PickupItem pickup && !pickup.IsHeld)
                {
                    _targetPickup = pickup;
                    _targetKind |= TargetKind.Pickup;
                }
                else if (_targetCarryable == null && nb is CarryableBody carryable &&
                         (!carryable.IsCarried || carryable.Carrier == OwnerClientId))
                {
                    _targetCarryable = carryable;
                    _targetKind |= TargetKind.Carryable;
                }
            }
            return _targetKind != TargetKind.None;
        }

        void StopCarrying()
        {
            if (_carrying == null) return;
            _carrying = null;
            EndCarryRpc();
        }

        void UpdatePrompts(PickupItem held, bool handsFull, bool holdingTool)
        {
            string target = string.Empty;
            switch (InteractionRules.ResolveUse(_targetKind, handsFull))
            {
                case UseAction.Interact: target = "E — " + _interactable.Prompt; break;
                case UseAction.PickUp: target = "E — Pick up " + _targetPickup.DisplayName; break;
                case UseAction.HandsFull: target = "Hands full"; break;
            }
            if (_carrying == null &&
                InteractionRules.ResolvePrimary(_targetKind, handsFull, holdingTool) == PrimaryAction.Carry)
            {
                string carry = "Hold LMB — Carry " + _targetCarryable.DisplayName;
                target = string.IsNullOrEmpty(target) ? carry : target + "\n" + carry;
            }
            TargetPrompt = target;

            if (held == null)
                HeldPrompt = _carrying != null ? "Q — Drop · hold Q — Throw" : string.Empty;
            else
            {
                string tool = holdingTool ? held.Tool.UsageHint + "\n" : string.Empty;
                HeldPrompt = tool + "Q — Drop · hold Q — Throw";
            }
        }

        // ================= Сервер =================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void InteractRpc(NetworkBehaviourReference target)
        {
            if (!CanActOnServer()) return;
            if (!target.TryGet(out NetworkBehaviour nb, NetworkManager) || nb is not IInteractable interactable) return;
            if (!interactable.CanInteract || !InReach(nb.gameObject)) return;
            interactable.Interact(new InteractionContext { ClientId = OwnerClientId, EyePosition = _eyes.position });
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PickupRpc(NetworkObjectReference target)
        {
            if (HeldItem != null || HandsBlocked || !CanActOnServer()) return;
            if (!target.TryGet(out NetworkObject obj, NetworkManager)) return;
            var item = obj.GetComponent<PickupItem>();
            if (item == null || item.IsHeld || !InReach(obj.gameObject)) return;
            if (!item.TryAttach(NetworkObject, _config.HoldOffset)) return;

            _held.Value = new NetworkObjectReference(obj);
            if (item.Tool != null) _toolHolder.Equip(item.Tool);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ThrowRpc(bool isThrow, float charge, Vector3 direction)
        {
            var item = HeldItem;
            if (item == null) return;

            var dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
            Vector3 velocity = isThrow
                ? dir * InteractionRules.ThrowSpeed(charge, _config.ThrowSpeedMin, _config.ThrowSpeedMax,
                    item.Body.mass, _config.ThrowReferenceMass)
                : transform.forward * _config.DropSpeed;
            DropHeld(velocity);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ThrowCarriedRpc(bool isThrow, float charge, Vector3 direction)
        {
            var carryable = _serverCarrying;
            _serverCarrying = null;
            if (carryable == null) return;

            var dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : transform.forward;
            if (isThrow)
            {
                float speed = InteractionRules.ThrowSpeed(charge, _config.ThrowSpeedMin, _config.ThrowSpeedMax,
                    carryable.Mass, _config.ThrowReferenceMass);
                carryable.Throw(OwnerClientId, dir * speed);
            }
            else
            {
                carryable.EndCarry(OwnerClientId);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void BeginCarryRpc(NetworkBehaviourReference target, Vector3 origin, Vector3 direction)
        {
            if (HeldItem != null || HandsBlocked || !CanActOnServer()) return;
            if (!target.TryGet(out CarryableBody carryable, NetworkManager)) return;
            if (!InReach(carryable.gameObject)) return;
            carryable.TryBeginCarry(OwnerClientId, origin, direction);
            _serverCarrying = carryable;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void CarryAimRpc(Vector3 origin, Vector3 direction)
        {
            if (_serverCarrying != null) _serverCarrying.UpdateAim(OwnerClientId, origin, direction);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void EndCarryRpc()
        {
            if (_serverCarrying != null) _serverCarrying.EndCarry(OwnerClientId);
            _serverCarrying = null;
        }

        CarryableBody _serverCarrying;

        /// <summary>[Server] Випустити все з рук (гравець упав без сил).</summary>
        public void ForceDropAll()
        {
            if (!IsServer) return;
            DropHeld(Vector3.zero);
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;
        }

        // Режим тіла однаковий на всіх машинах (з мережевого стану), тож сервер теж його знає.
        bool CanActOnServer() => _physicsBody == null || _physicsBody.IsWalking;

        /// <summary>[Server] Відпустити предмет з рук з указаною швидкістю.</summary>
        void DropHeld(Vector3 velocity)
        {
            var item = HeldItem;
            _toolHolder.Unequip();
            _held.Value = default;
            if (item == null || !item.IsSpawned) return;

            var position = transform.TransformPoint(_config.HoldOffset);
            item.Release(position, transform.rotation, velocity);
        }

        void HandleRoundReset()
        {
            // Предмети перестворює PropSpawner; руки просто звільняємо.
            _toolHolder.Unequip();
            _held.Value = default;
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;
        }

        bool InReach(GameObject target)
        {
            float reach = _config.Reach + _config.ServerReachTolerance;
            var eyes = _eyes.position;
            foreach (var c in target.GetComponentsInChildren<Collider>())
            {
                if (c.enabled && InteractionRules.IsInReach(eyes, c.ClosestPoint(eyes), reach)) return true;
            }
            return InteractionRules.IsInReach(eyes, target.transform.position, reach);
        }
    }
}
