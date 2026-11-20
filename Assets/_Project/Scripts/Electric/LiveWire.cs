using FireDemo.Interaction;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Кінець дроту від опори — фізичний предмет на прив'язі (лежить разом з <c>PickupItem</c>).
    /// Живий, поки щиток опори зі струмом (задає <see cref="ElectricSystem"/>): іскрить.
    /// Далі за довжину дроту — вириває з рук і тягне назад до опори.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class LiveWire : NetworkBehaviour
    {
        const int LinePoints = 12;

        [SerializeField] ElectricConfig _config;
        [SerializeField] LineRenderer _line;
        [SerializeField] ParticleSystem _sparks;
        [Tooltip("Звідки дріт виходить з кінця.")]
        [SerializeField] Transform _tail;

        readonly NetworkVariable<Vector3> _anchor = new();
        readonly NetworkVariable<bool> _configured = new();
        readonly NetworkVariable<bool> _live = new();
        readonly Vector3[] _points = new Vector3[LinePoints];

        Rigidbody _body;
        PickupItem _pickup;

        public bool IsConfigured => _configured.Value;
        public bool IsLive => _live.Value;
        public Vector3 Tip => transform.position;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
        }

        /// <summary>[Server] Прив'язати до опори.</summary>
        public void Configure(Vector3 anchor)
        {
            if (!IsServer) return;
            _anchor.Value = anchor;
            _configured.Value = true;
        }

        /// <summary>[Server] Є струм чи ні.</summary>
        public void SetLive(bool live)
        {
            if (IsServer && _live.Value != live) _live.Value = live;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !_configured.Value) return;
            var anchor = _anchor.Value;
            var toAnchor = anchor - transform.position;
            float over = toAnchor.magnitude - _config.WireLength;
            if (over <= 0f) return;

            if (_pickup != null && _pickup.IsHeld)
            {
                // Натягнули дріт — вириває з рук.
                var holder = GetComponentInParent<PlayerInteractor>();
                if (holder != null) holder.ForceDropAll();
                return;
            }
            // Натягнутий дріт тягне кінець назад (сильніше, що далі).
            if (!_body.isKinematic)
                _body.AddForce(toAnchor.normalized * _config.WirePullAcceleration * Mathf.Min(1f + over, 3f), ForceMode.Acceleration);
        }

        void LateUpdate()
        {
            bool show = IsSpawned && _configured.Value;
            if (_line != null)
            {
                if (_line.enabled != show) _line.enabled = show;
                if (show)
                {
                    var tail = _tail != null ? _tail.position : transform.position;
                    CableMath.Fill(_anchor.Value, tail, _config.WireLength, _points);
                    _line.positionCount = LinePoints;
                    _line.SetPositions(_points);
                }
            }

            if (_sparks != null)
            {
                bool spark = show && _live.Value;
                if (spark && !_sparks.isPlaying) _sparks.Play(true);
                else if (!spark && _sparks.isPlaying) _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
