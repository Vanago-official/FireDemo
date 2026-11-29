using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Фізичне тіло, яке можна схопити ЛКМ з порожніми руками (ящики, уламки, предмети з руки — щоб піднести другу).
    /// Хапається в точці, куди дивишся, і висить на пружині від руки (<see cref="InteractionRules.GrabForce"/>):
    /// сила прикладається в точці захоплення, тож тіло гойдається, а важке відстає й волочиться.
    /// Усе рахує сервер; тікає (<see cref="GameTicker"/>) лише поки несуть.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CarryableBody : NetworkBehaviour, IGrabbable, IFixedTickable, ICheckpointRelease
    {
        public const ulong NoCarrier = ulong.MaxValue;

        [SerializeField] InteractionConfig _config;
        [Tooltip("Назва для підказки: crate, rock…")]
        [SerializeField] string _displayName = "crate";

        readonly NetworkVariable<ulong> _carrier = new(NoCarrier);

        Rigidbody _body;
        Vector3 _aimOrigin, _aimDirection;
        Vector3 _localGrabPoint;
        Vector3 _lastTarget, _targetVelocity;
        bool _hasLastTarget;
        float _holdDistance;
        double _lastAimTime;

        public string DisplayName => _displayName;
        public bool IsCarried => _carrier.Value != NoCarrier;
        public ulong Carrier => _carrier.Value;
        public float Mass => _body.mass;

        public bool CanGrab(ulong clientId) => !IsCarried || Carrier == clientId;

        void Awake() => _body = GetComponent<Rigidbody>();

        public override void OnNetworkDespawn()
        {
            if (IsServer) _carrier.Value = NoCarrier;
            this.Ticker()?.Remove(this);
        }

        /// <summary>[Server] Схопити в точці прицілу. Відстань від очей фіксується на момент захоплення.</summary>
        public bool TryBeginGrab(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || !CanGrab(clientId)) return false;

            var direction = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            var point = GrabPoint(aimOrigin, direction);
            _localGrabPoint = transform.InverseTransformPoint(point);
            _holdDistance = Mathf.Clamp(Vector3.Distance(aimOrigin, point), _config.CarryMinDistance, _config.Reach);
            _carrier.Value = clientId;
            _hasLastTarget = false;
            UpdateAim(clientId, aimOrigin, direction);
            _body.WakeUp();
            // Тікає лише поки несуть.
            this.Ticker()?.Add(this);
            return true;
        }

        // Куди влучає приціл на цьому тілі; промах (aim assist) — найближча точка до променя, далі — центр мас.
        Vector3 GrabPoint(Vector3 origin, Vector3 direction)
        {
            var ray = new Ray(origin, direction);
            float best = float.MaxValue;
            var point = _body.worldCenterOfMass;
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                if (c.Raycast(ray, out var hit, _config.Reach + _config.ServerReachTolerance) && hit.distance < best)
                {
                    best = hit.distance;
                    point = hit.point;
                }
            }
            if (best < float.MaxValue) return point;

            // Не влучили: точка поверхні, найближча до точки променя навпроти центру мас.
            var along = origin + direction * Mathf.Max(0f, Vector3.Dot(point - origin, direction));
            float closest = float.MaxValue;
            foreach (var c in GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                var p = c.ClosestPoint(along);
                float d = (p - along).sqrMagnitude;
                if (d < closest) { closest = d; point = p; }
            }
            return point;
        }

        /// <summary>[Server] Новий приціл від того, хто тримає.</summary>
        public void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || Carrier != clientId) return;
            _aimOrigin = aimOrigin;
            _aimDirection = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            _lastAimTime = NetworkManager.ServerTime.Time;
        }

        /// <summary>[Server] Відпустити (лише той, хто тримає).</summary>
        public void EndGrab(ulong clientId)
        {
            if (!IsServer || Carrier != clientId) return;
            ForceRelease();
        }

        /// <summary>[Server] Кинути (Q з утриманням): відпустити з додатковою швидкістю — інерція руки зберігається.</summary>
        public void Throw(ulong clientId, Vector3 velocity)
        {
            if (!IsServer || Carrier != clientId) return;
            ForceRelease();
            if (_body.isKinematic) return;
            // Розмах руки теж іде в кидок.
            _body.linearVelocity = velocity + _body.linearVelocity * 0.5f;
            _body.WakeUp();
        }

        /// <summary>[Server] Відпустити незалежно від того, хто тримає.</summary>
        public void ForceRelease()
        {
            if (!IsServer) return;
            _carrier.Value = NoCarrier;
        }

        public void ReleaseForCheckpoint() => ForceRelease();

        public void FixedTick(float dt)
        {
            if (!IsSpawned || !IsServer || !IsCarried)
            {
                this.Ticker()?.Remove(this);
                return;
            }

            // Немає оновлень прицілу (гравець вийшов, мережа «лягла») — відпускаємо.
            if (NetworkManager.ServerTime.Time - _lastAimTime > _config.CarryTimeout)
            {
                ForceRelease();
                return;
            }

            if (_body.isKinematic) return;

            var target = _aimOrigin + _aimDirection * _holdDistance;
            // Швидкість руки (приціл приходить ривками ~20 Гц — згладжуємо), щоб згасання не гальмувало на бігу.
            if (_hasLastTarget) _targetVelocity = Vector3.Lerp(_targetVelocity, (target - _lastTarget) / dt, 0.25f);
            else _targetVelocity = Vector3.zero;
            _lastTarget = target;
            _hasLastTarget = true;

            var point = transform.TransformPoint(_localGrabPoint);
            var offset = target - point;
            if (offset.sqrMagnitude > _config.CarryBreakDistance * _config.CarryBreakDistance)
            {
                // Застрягло за стіною чи зачепилося — вислизає з рук.
                ForceRelease();
                return;
            }

            var force = InteractionRules.GrabForce(offset, _body.GetPointVelocity(point) - _targetVelocity,
                Physics.gravity, _body.mass, _config.GrabStiffness, _config.GrabDamping, _config.GrabMaxForce);
            _body.AddForceAtPosition(force, point, ForceMode.Force);
            // Трохи гасимо обертання: тіло гойдається на руці, але не крутиться дзиґою.
            _body.angularVelocity *= Mathf.Clamp01(1f - _config.GrabAngularDamping * dt);
        }
    }
}
