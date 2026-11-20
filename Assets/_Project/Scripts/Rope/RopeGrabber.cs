using FireDemo.Core;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Rope
{
    /// <summary>
    /// Гравець хапає мотузку (рукав, дріт, шнур) у будь-якій точці: приціл біля мотузки, порожні руки —
    /// затиснути ЛКМ; відпустити ЛКМ — мотузка падає. Поки тримаєш — руки зайняті (<see cref="IHandsBlocker"/>).
    /// Власник: шукає мотузку під прицілом, шле намір і позицію руки (<see cref="HandPoint"/>, NetworkVariable власника).
    /// Сервер: перевіряє і віддає точку (<see cref="RopeHandle"/>). Компонент префаба гравця.
    /// </summary>
    public sealed class RopeGrabber : NetworkBehaviour, IHandsBlocker, IPromptProvider
    {
        [SerializeField] RopeConfig _config;
        [SerializeField] InteractionConfig _interaction;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [Tooltip("Точка очей гравця (Head).")]
        [SerializeField] Transform _eyes;

        // Де рука тримає мотузку: пише власник, читають усі (сервер — для перевірок, інші — для своєї симуляції).
        readonly NetworkVariable<Vector3> _hand = new(writePerm: NetworkVariableWritePermission.Owner);

        // Остання відома позиція руки (з NetworkVariable або з GrabRpc — RPC може обігнати змінну).
        Vector3 _lastHand;

        // Власник
        RopeHandle _target;
        int _targetPoint = -1;
        float _holdDistance;
        float _nextSend;

        /// <summary>Де рука, що тримає мотузку (будь-яка машина). У власника — щокадру з прицілу.</summary>
        public Vector3 HandPoint => IsOwner && _eyes != null ? LiveHand() : _lastHand;

        /// <summary>Тримає якусь мотузку (будь-яка машина).</summary>
        public bool IsGrabbing => Held != null;

        public bool HandsBlocked => IsGrabbing;

        public string Prompt
        {
            get
            {
                if (!IsOwner) return string.Empty;
                var held = Held;
                if (held != null) return "Release LMB — Drop " + held.DisplayName;
                return _target != null ? "Hold LMB — Grab " + _target.DisplayName : string.Empty;
            }
        }

        RopeHandle Held
        {
            get
            {
                foreach (var handle in RopeHandle.All)
                {
                    if (handle != null && handle.IsGrabbedBy(this)) return handle;
                }
                return null;
            }
        }

        // Рука — на відстані захоплення по прицілу, але не крізь підлогу чи стіну: інакше мотузку можна
        // «засунути» під землю (утримувана точка колізій не має).
        Vector3 LiveHand()
        {
            var origin = _eyes.position;
            var direction = _eyes.forward;
            if (PhysicsQueries.RaycastIgnoring(transform, origin, direction, _holdDistance + _config.HandSurfaceOffset, out var hit))
                return hit.point + hit.normal * _config.HandSurfaceOffset;
            return origin + direction * _holdDistance;
        }

        bool CanAct => _physicsBody == null || _physicsBody.IsWalking;

        public override void OnNetworkSpawn()
        {
            _lastHand = _hand.Value;
            _hand.OnValueChanged += HandleHandChanged;
        }

        void HandleHandChanged(Vector3 previous, Vector3 current) => _lastHand = current;

        // ================= Власник =================

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer) ServerCheck();
            if (!IsOwner || _input == null || !_input.IsEnabled) return;

            var held = Held;
            if (held != null)
            {
                _target = null;
                if (!_input.PrimaryHeld || !CanAct || !CursorLock.IsLocked)
                {
                    ReleaseRpc();
                    return;
                }
                if (Time.unscaledTime >= _nextSend)
                {
                    _nextSend = Time.unscaledTime + _interaction.AimSendInterval;
                    _hand.Value = LiveHand();
                }
                return;
            }

            ScanTarget();
            if (_target != null && _input.PrimaryPressed && CursorLock.IsLocked)
            {
                _hand.Value = LiveHand();
                GrabRpc(new NetworkBehaviourReference(_target), _targetPoint, _hand.Value);
            }
        }

        void ScanTarget()
        {
            _target = null;
            _targetPoint = -1;
            if (!CanAct || !CursorLock.IsLocked || _interactor.WantsPrimary || _interactor.Hands != HandsState.Empty) return;

            var origin = _eyes.position;
            var direction = _eyes.forward;
            float reach = _interaction.Reach;
            // Стіна перед мотузкою — не хапаємо крізь неї.
            float blocked = PhysicsQueries.RaycastIgnoring(transform, origin, direction, reach, out var hit) ? hit.distance : reach;

            float best = float.MaxValue;
            foreach (var handle in RopeHandle.All)
            {
                if (handle == null || handle.Runner == null || handle.IsGrabbed) continue;
                int point = handle.Runner.Simulation.ClosestToRay(origin, direction, reach, _config.GrabPickRadius, out float along);
                if (point < 0 || along > blocked + _config.GrabPickRadius || along >= best) continue;
                best = along;
                _target = handle;
                _targetPoint = point;
                _holdDistance = Mathf.Clamp(along, _config.GrabMinDistance, reach);
            }
        }

        // ================= Сервер =================

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void GrabRpc(NetworkBehaviourReference target, int point, Vector3 hand)
        {
            if (!CanAct || IsGrabbing) return;
            // Руки мають бути вільні: ні предмета, ні шланга, ні товариша.
            if (_interactor.Hands != HandsState.Empty) return;
            if (!target.TryGet(out RopeHandle handle, NetworkManager)) return;
            // Рука не далі за дальність від очей (із запасом на затримку).
            float reach = _interaction.Reach + _interaction.ServerReachTolerance;
            if ((hand - _eyes.position).sqrMagnitude > reach * reach) return;
            _lastHand = hand;
            handle.TryGrab(this, point, hand, reach);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ReleaseRpc()
        {
            var held = Held;
            if (held != null) held.Release(this);
        }

        // Збили з ніг — мотузка випадає з рук.
        void ServerCheck()
        {
            if (CanAct) return;
            var held = Held;
            if (held != null) held.Release(this);
        }

        public override void OnNetworkDespawn()
        {
            _hand.OnValueChanged -= HandleHandChanged;
            if (!IsServer) return;
            var held = Held;
            if (held != null) held.ForceRelease();
        }
    }
}
