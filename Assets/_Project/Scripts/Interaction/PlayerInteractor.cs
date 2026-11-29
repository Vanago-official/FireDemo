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
    /// 1/2/3, коліщатко — слот інвентаря (повторне натискання активного — порожні руки).
    /// ЛКМ/ПКМ з інструментом обробляє <see cref="ToolHolder"/>.
    /// Руки (<see cref="HeldItem"/>) — предмет активного слота або те, що не лягає в інвентар (шланг).
    /// Решта предметів слотів почеплені на гравця схованими (<see cref="PickupItem.IsStowed"/>).
    /// </summary>
    public sealed class PlayerInteractor : NetworkBehaviour, ILocalPlayerInfo, ICheckpointState, ICheckpointRelease
    {
        [SerializeField] InteractionConfig _config;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] ToolHolder _toolHolder;
        [Tooltip("Точка очей гравця (Head): звідси raycast і приціл.")]
        [SerializeField] Transform _eyes;
        [Tooltip("Фізичний стан гравця: збитий з ніг не взаємодіє (лише Q — відпустити).")]
        [SerializeField] PlayerPhysicsBody _physicsBody;

        readonly NetworkVariable<NetworkObjectReference> _held = new();
        readonly NetworkVariable<InventoryState> _inventory = new(InventoryState.New);

        // --- Власник ---
        ThrowCharge _throwCharge;
        TargetKind _targetKind;
        IInteractable _interactable;
        NetworkBehaviour _interactableBehaviour;
        PickupItem _targetPickup;
        IGrabbable _targetCarryable;
        IGrabbable _carrying;
        float _nextAimSend;
        GameContext _context;
        readonly Collider[] _assistBuffer = new Collider[16];
        IHandsBlocker[] _handsBlockers;
        IPromptProvider[] _promptProviders;

        public string TargetPrompt { get; private set; } = string.Empty;

        /// <summary>
        /// [Власник] ЛКМ цього кадру вже зайнята: інструмент у руках, предмет у руках, несеш чи можеш понести ціль.
        /// Інші компоненти гравця (схопити мотузку) беруть ЛКМ лише коли тут false.
        /// </summary>
        public bool WantsPrimary { get; private set; }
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

        /// <summary>Інвентар (на будь-якій машині).</summary>
        public InventoryState Inventory => _inventory.Value;

        public int InventorySlotCount => InventoryState.SlotCount;
        public int ActiveSlot => _inventory.Value.Active;

        public string SlotLabel(int index)
        {
            var item = ItemById(_inventory.Value[index]);
            return item != null ? item.DisplayName : string.Empty;
        }

        public Sprite SlotIcon(int index)
        {
            var item = ItemById(_inventory.Value[index]);
            return item != null ? item.Icon : null;
        }

        /// <summary>Чим зайняті руки: предмет слота, шланг / товариш або нічим.</summary>
        public HandsState Hands
        {
            get
            {
                var held = HeldItem;
                if (held != null) return held.CanStow ? HandsState.SlotItem : HandsState.Occupied;
                return HandsBlocked ? HandsState.Occupied : HandsState.Empty;
            }
        }

        PickupItem ItemById(ulong id)
        {
            if (id == InventoryState.Empty || NetworkManager == null) return null;
            return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj) ? obj.GetComponent<PickupItem>() : null;
        }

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

        // [Owner] Точка, куди влучив приціл на цілі (для анімації руки).
        Vector3 _targetPoint;

        /// <summary>
        /// [Owner] Гравець натиснув E на цілі: точка цілі у світі й чи це підбір предмета.
        /// Лише косметика (анімація руки); стан змінює сервер окремо.
        /// </summary>
        public event System.Action<Vector3, bool> Reached;

        // Очі стоячи (у корені гравця) — від них відкладається поза предмета в руках.
        Vector3 _eyesRest;
        bool _hasEyesRest;

        /// <summary>
        /// Поза предмета в руках: <paramref name="holdLocal"/> задано в осях гравця стоячи, а предмет повертається
        /// разом із поглядом (pitch голови) навколо очей і опускається з ними в присіді. На всіх машинах.
        /// </summary>
        /// <summary>Підбір: затримка й тривалість польоту предмета в руки, с (лише косметика).</summary>
        public float PickupFlyDelay => _config != null ? _config.PickupFlyDelay : 0f;
        public float PickupFlySeconds => _config != null ? _config.PickupFlySeconds : 0.01f;

        public void GetHoldPose(Vector3 holdLocal, out Vector3 position, out Quaternion rotation)
        {
            if (_eyes == null)
            {
                position = transform.TransformPoint(holdLocal);
                rotation = transform.rotation;
                return;
            }
            if (!_hasEyesRest)
            {
                _hasEyesRest = true;
                _eyesRest = transform.InverseTransformPoint(_eyes.position);
            }
            rotation = _eyes.rotation;
            position = _eyes.position + rotation * (holdLocal - _eyesRest);
        }

        public override void OnNetworkSpawn()
        {
            // Гравець щойно з'явився й стоїть — запам'ятовуємо висоту очей.
            if (_eyes != null)
            {
                _eyesRest = transform.InverseTransformPoint(_eyes.position);
                _hasEyesRest = true;
            }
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
                // Гравець вийшов з предметами — кладемо їх у світ, щоб не зникли разом із ним.
                DropHeld(Vector3.zero);
                DropStowed();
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

            // 1/2/3, коліщатко: слот інвентаря.
            if (canAct) HandleSlotInput();

            // E: двері/вікна/вимикачі або підбір.
            if (canAct && _input.InteractPressed)
            {
                switch (InteractionRules.ResolveUse(_targetKind, !CanPickUpTarget()))
                {
                    case UseAction.Interact:
                        InteractRpc(new NetworkBehaviourReference(_interactableBehaviour));
                        Reached?.Invoke(_targetPoint, false);
                        break;
                    case UseAction.PickUp:
                        StopCarrying();
                        PickupRpc(new NetworkObjectReference(_targetPickup.NetworkObject));
                        Reached?.Invoke(_targetPoint, true);
                        break;
                }
            }

            // ЛКМ з порожніми руками: нести предмет перед прицілом.
            if (canAct && _input.PrimaryPressed &&
                InteractionRules.ResolvePrimary(_targetKind, handsFull, holdingTool) == PrimaryAction.Carry)
            {
                _carrying = _targetCarryable;
                BeginCarryRpc(new NetworkBehaviourReference((NetworkBehaviour)_carrying), _eyes.position, _eyes.forward);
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
            // Те, що тримається міцно (кіт), не кидається й не скидається.
            if ((held != null && !held.KeepInHands) || _carrying != null)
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

        void HandleSlotInput()
        {
            var state = _inventory.Value;
            var hands = Hands;
            int next = state.Active;
            int pressed = _input.SlotPressed;
            if (pressed >= 0) next = InventoryRules.Select(state, hands, pressed);
            else
            {
                int scroll = _input.SlotScroll;
                if (scroll != 0) next = InventoryRules.Scroll(state, hands, scroll);
            }
            if (next == state.Active) return;

            // Дістаємо предмет у руки — несене на ЛКМ відпускаємо, кидок скасовуємо.
            if (next >= 0 && !state.IsEmpty(next)) StopCarrying();
            _throwCharge.Cancel();
            SelectSlotRpc((sbyte)next);
        }

        PickupPlan TargetPickupPlan() =>
            _targetPickup == null
                ? new PickupPlan(PickupKind.HandsFull)
                : InventoryRules.ResolvePickup(_inventory.Value, Hands, _targetPickup.CanStow);

        bool CanPickUpTarget() => TargetPickupPlan().CanPickUp;

        void ScanTarget(bool handsFull)
        {
            ClearTarget();

            if (!PhysicsQueries.RaycastIgnoring(transform, _eyes.position, _eyes.forward, _config.Reach, out var hit))
                return;

            // Точне влучання — пріоритет.
            _targetPoint = hit.point;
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
            if (bestCollider != null)
            {
                _targetPoint = bestCollider.ClosestPoint(hit.point);
                Resolve(bestCollider);
            }
        }

        // Стіни, підлога й гравці «магнітом» не цікаві — лише те, з чим можна щось зробити
        // (гравець — IInteractable, але лише коли збитий).
        static bool IsInteractiveCollider(Collider c) =>
            c.GetComponentInParent<PickupItem>() != null ||
            c.GetComponentInParent<IGrabbable>() != null ||
            c.GetComponentInParent<IInteractable>() is { CanInteract: true };

        /// <summary>[Owner] Об'єкт під прицілом, з яким можна щось зробити (null — нічого). Для обведення.</summary>
        public GameObject TargetObject { get; private set; }

        void ClearTarget()
        {
            TargetObject = null;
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
                // Окремо від E-взаємодії: двері й відчиняються на E, і хапаються на ЛКМ.
                if (_targetCarryable == null && nb is IGrabbable grabbable && grabbable.CanGrab(OwnerClientId))
                {
                    _targetCarryable = grabbable;
                    _targetKind |= TargetKind.Carryable;
                }
            }
            if (_targetKind != TargetKind.None)
            {
                TargetObject = _interactableBehaviour != null ? _interactableBehaviour.gameObject
                    : _targetPickup != null ? _targetPickup.gameObject
                    : (_targetCarryable as Component)?.gameObject;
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
            var plan = TargetPickupPlan();
            switch (InteractionRules.ResolveUse(_targetKind, !plan.CanPickUp))
            {
                case UseAction.Interact: target = "E — " + _interactable.Prompt; break;
                case UseAction.PickUp: target = "E — Pick up " + _targetPickup.DisplayName; break;
                case UseAction.HandsFull: target = plan.Kind == PickupKind.InventoryFull ? "Inventory full" : "Hands full"; break;
            }
            if (_carrying == null &&
                InteractionRules.ResolvePrimary(_targetKind, handsFull, holdingTool) == PrimaryAction.Carry)
            {
                string carry = "Hold LMB — Grab " + _targetCarryable.DisplayName;
                target = string.IsNullOrEmpty(target) ? carry : target + "\n" + carry;
            }
            WantsPrimary = held != null || _carrying != null ||
                           InteractionRules.ResolvePrimary(_targetKind, handsFull, holdingTool) != PrimaryAction.None;

            // Підказки інших компонентів гравця (мотузка тощо).
            _promptProviders ??= GetComponents<IPromptProvider>();
            foreach (var provider in _promptProviders)
            {
                string extra = provider.Prompt;
                if (string.IsNullOrEmpty(extra)) continue;
                target = string.IsNullOrEmpty(target) ? extra : target + "\n" + extra;
            }
            TargetPrompt = target;

            if (held == null)
                HeldPrompt = _carrying != null ? "Q — Drop · hold Q — Throw" : string.Empty;
            else
            {
                string tool = holdingTool ? held.Tool.UsageHint + "\n" : string.Empty;
                HeldPrompt = held.KeepInHands ? tool.TrimEnd('\n') : tool + "Q — Drop · hold Q — Throw";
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
            if (!CanActOnServer()) return;
            if (!target.TryGet(out NetworkObject obj, NetworkManager)) return;
            var item = obj.GetComponent<PickupItem>();
            if (item == null || item.IsHeld || !InReach(obj.gameObject)) return;

            PruneInventory();
            var plan = InventoryRules.ResolvePickup(_inventory.Value, Hands, item.CanStow);
            if (!plan.CanPickUp) return;
            // Несене на ЛКМ — відпускаємо (руки знадобляться).
            if (plan.Kind != PickupKind.StoreHidden && _serverCarrying != null)
            {
                _serverCarrying.EndGrab(OwnerClientId);
                _serverCarrying = null;
            }
            if (!item.TryAttach(NetworkObject, _config.HoldOffset)) return;

            var state = _inventory.Value;
            switch (plan.Kind)
            {
                case PickupKind.ToHands:
                    // Шланг: предмет з рук — назад у свій слот, руки порожні.
                    StowHeld();
                    state.Active = -1;
                    _inventory.Value = state;
                    TakeInHands(item);
                    break;

                case PickupKind.StoreAndActivate:
                    StowHeld();
                    state[plan.Slot] = obj.NetworkObjectId;
                    state.Active = (sbyte)plan.Slot;
                    _inventory.Value = state;
                    TakeInHands(item);
                    break;

                case PickupKind.StoreHidden:
                    item.SetStowed(true);
                    state[plan.Slot] = obj.NetworkObjectId;
                    _inventory.Value = state;
                    break;
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void SelectSlotRpc(sbyte index)
        {
            if (!CanActOnServer() || index < -1 || index >= InventoryState.SlotCount) return;
            // Шланг або товариш у руках — слоти не перемикаються.
            if (Hands == HandsState.Occupied) return;
            PruneInventory();

            var state = _inventory.Value;
            if (state.Active == index) return;
            var next = ItemById(state[index]);
            if (next != null && _serverCarrying != null)
            {
                _serverCarrying.EndGrab(OwnerClientId);
                _serverCarrying = null;
            }

            StowHeld();
            state.Active = index;
            _inventory.Value = state;
            if (next != null)
            {
                next.SetStowed(false);
                TakeInHands(next);
            }
        }

        /// <summary>[Server] Предмет (уже почеплений) — у руки, інструмент — екіпірувати.</summary>
        void TakeInHands(PickupItem item)
        {
            _held.Value = new NetworkObjectReference(item.NetworkObject);
            if (item.Tool != null) _toolHolder.Equip(item.Tool);
        }

        /// <summary>[Server] Предмет слота з рук — сховати в його слот. Шланг не чіпає.</summary>
        void StowHeld()
        {
            var held = HeldItem;
            if (held == null || !held.CanStow) return;
            _toolHolder.Unequip();
            _held.Value = default;
            held.SetStowed(true);
        }

        /// <summary>[Server] Прибрати зі слотів предмети, яких уже немає або які не на цьому гравцеві.</summary>
        void PruneInventory()
        {
            var state = _inventory.Value;
            bool changed = false;
            for (int i = 0; i < InventoryState.SlotCount; i++)
            {
                if (state.IsEmpty(i)) continue;
                var item = ItemById(state[i]);
                if (item != null && item.IsHeld && item.transform.parent == NetworkObject.transform) continue;
                state[i] = InventoryState.Empty;
                changed = true;
            }
            if (changed) _inventory.Value = state;
        }

        /// <summary>[Server] Викласти у світ усі сховані предмети слотів (гравець вийшов).</summary>
        void DropStowed()
        {
            var state = _inventory.Value;
            var origin = transform.TransformPoint(_config.HoldOffset);
            for (int i = 0; i < InventoryState.SlotCount; i++)
            {
                var item = ItemById(state[i]);
                if (item == null || !item.IsSpawned || !item.IsHeld) continue;
                item.Release(origin + transform.right * (0.3f * (i - 1)), transform.rotation, Vector3.zero);
            }
            _inventory.Value = InventoryState.New;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ThrowRpc(bool isThrow, float charge, Vector3 direction)
        {
            var item = HeldItem;
            if (item == null || item.KeepInHands) return;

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
                carryable.EndGrab(OwnerClientId);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void BeginCarryRpc(NetworkBehaviourReference target, Vector3 origin, Vector3 direction)
        {
            if (HeldItem != null || HandsBlocked || !CanActOnServer()) return;
            if (!target.TryGet(out NetworkBehaviour behaviour, NetworkManager)) return;
            if (behaviour is not IGrabbable grabbable || !InReach(behaviour.gameObject)) return;
            if (_serverCarrying != null && _serverCarrying != grabbable) _serverCarrying.EndGrab(OwnerClientId);
            if (grabbable.TryBeginGrab(OwnerClientId, origin, direction)) _serverCarrying = grabbable;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void CarryAimRpc(Vector3 origin, Vector3 direction)
        {
            if (_serverCarrying != null) _serverCarrying.UpdateAim(OwnerClientId, origin, direction);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void EndCarryRpc()
        {
            if (_serverCarrying != null) _serverCarrying.EndGrab(OwnerClientId);
            _serverCarrying = null;
        }

        IGrabbable _serverCarrying;

        /// <summary>
        /// [Server] Випустити все з рук (балансує, вдарило струмом, упав без сил). Те, що тримається міцно
        /// (<see cref="PickupItem.KeepInHands"/>), лишається в руках, якщо не <paramref name="evenKept"/> (втратив сили).
        /// </summary>
        public void ForceDropAll(bool evenKept = false)
        {
            if (!IsServer) return;
            var held = HeldItem;
            if (evenKept || held == null || !held.KeepInHands) DropHeld(Vector3.zero);
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;
        }

        /// <summary>
        /// [Server] Розкидати все: предмет з рук і всі сховані в слотах розлітаються в боки й уперед
        /// (<paramref name="carry"/> — швидкість гравця, <paramref name="speed"/> — розліт, м/с); схоплене ЛКМ відпускається.
        /// Інвентар порожній. Напр. підсковзнувся на калюжі.
        /// </summary>
        public void ScatterAll(Vector3 carry, float speed)
        {
            if (!IsServer) return;
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;

            var held = HeldItem;
            // Кота (міцно в руках) не впускаємо — розлітається лише решта.
            if (held == null || !held.KeepInHands) DropHeld(carry + ScatterVelocity(0, speed));
            var state = _inventory.Value;
            var origin = transform.TransformPoint(_config.HoldOffset);
            for (int i = 0; i < InventoryState.SlotCount; i++)
            {
                var item = ItemById(state[i]);
                if (item == null || item == held || !item.IsSpawned || !item.IsHeld) continue;
                var offset = transform.right * (0.35f * (i - 1)) + Vector3.up * 0.2f;
                item.Release(origin + offset, item.transform.rotation, carry + ScatterVelocity(i + 1, speed));
            }
            _inventory.Value = InventoryState.New;
        }

        // Розліт предмета k: віялом у боки й трохи вгору.
        Vector3 ScatterVelocity(int k, float speed)
        {
            float angle = (k * 137.5f + Random.Range(-25f, 25f)) * Mathf.Deg2Rad;
            var side = transform.right * Mathf.Cos(angle) + transform.forward * (0.5f + 0.5f * Mathf.Abs(Mathf.Sin(angle)));
            return side.normalized * speed + Vector3.up * speed * 0.6f;
        }

        /// <summary>
        /// [Server] Дати предмет одразу в руки (сюжет: кіт знову в руках після перемотки). Якщо його тримає інший
        /// гравець — той випускає; що було в руках цього — ховається у слот (або випадає, якщо в слот не лягає).
        /// </summary>
        public bool ServerGiveToHands(PickupItem item)
        {
            if (!IsServer || item == null || !item.IsSpawned) return false;
            if (HeldItem == item) return true;
            if (item.IsHeld)
            {
                var other = item.transform.parent != null ? item.transform.parent.GetComponent<PlayerInteractor>() : null;
                if (other == null) return false;
                other.ServerDropItem(item);
            }
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;
            var held = HeldItem;
            if (held != null)
            {
                if (held.CanStow) StowHeld();
                else DropHeld(Vector3.zero);
            }
            if (!item.TryAttach(NetworkObject, _config.HoldOffset)) return false;
            var state = _inventory.Value;
            state.Active = -1;
            _inventory.Value = state;
            TakeInHands(item);
            return true;
        }

        /// <summary>[Server] Випустити конкретний предмет з рук (якщо він у руках цього гравця).</summary>
        public void ServerDropItem(PickupItem item)
        {
            if (!IsServer || item == null || HeldItem != item) return;
            DropHeld(Vector3.zero);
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
            // Зі слота — слот звільняється, активним лишається (руки порожні).
            _inventory.Value = InventoryRules.Remove(_inventory.Value, item.NetworkObjectId);

            // Звідти, де предмет зараз у руках (з урахуванням погляду), — без стрибка при кидку.
            item.Release(item.transform.position, item.transform.rotation, velocity);
        }

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(InventoryState Inventory, ulong Held);

        /// <summary>[Server] Усе з рук і слотів — у світ (далі предмети ставить на місця чекпойнт).</summary>
        public void ReleaseForCheckpoint()
        {
            if (_serverCarrying != null) _serverCarrying.ForceRelease();
            _serverCarrying = null;
            DropHeld(Vector3.zero);
            DropStowed();
        }

        public object CaptureCheckpoint()
        {
            PruneInventory();
            var held = HeldItem;
            return new Checkpoint(_inventory.Value, held != null ? held.NetworkObjectId : InventoryState.Empty);
        }

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (Checkpoint)state;
            var inventory = InventoryState.New;
            inventory.Active = s.Inventory.Active;
            var held = context.Find<PickupItem>(s.Held);
            for (int i = 0; i < InventoryState.SlotCount; i++)
            {
                if (s.Inventory.IsEmpty(i)) continue;
                var item = context.Find<PickupItem>(s.Inventory[i]);
                if (item == null || !item.TryAttach(NetworkObject, _config.HoldOffset)) continue;
                inventory[i] = item.NetworkObjectId;
                if (item != held) item.SetStowed(true);
            }
            _inventory.Value = inventory;
            if (held == null) return;
            // Шланг і кіт — лише в руках, без слота.
            if (held.IsHeld ? held.transform.parent == transform : held.TryAttach(NetworkObject, _config.HoldOffset)) TakeInHands(held);
        }

        void HandleRoundReset()
        {
            // Предмети перестворює PropSpawner; руки просто звільняємо.
            _toolHolder.Unequip();
            _held.Value = default;
            _inventory.Value = InventoryState.New;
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
