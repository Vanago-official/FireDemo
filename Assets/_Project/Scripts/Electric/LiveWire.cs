using FireDemo.Core;
using FireDemo.Interaction;
using FireDemo.Rope;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Кінець дроту від опори — фізичний предмет на прив'язі (лежить разом з <c>PickupItem</c>).
    /// Живий, поки щиток опори зі струмом (задає <see cref="ElectricSystem"/>): іскрить.
    /// Далі за довжину дроту — вириває з рук і тягне назад до опори. Дріт — фізична мотузка
    /// (<see cref="RopeRunner"/>, кожна машина симулює сама): чіпляється за кути й предмети, зачеплений «коротшає».
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class LiveWire : NetworkBehaviour, ICheckpointState
    {
        const int LinePoints = 12;

        [SerializeField] ElectricConfig _config;
        [SerializeField] LineRenderer _line;
        [SerializeField] ParticleSystem _sparks;
        [Tooltip("Звідки дріт виходить з кінця.")]
        [SerializeField] Transform _tail;
        [SerializeField] RopeConfig _rope;
        [Tooltip("Дріт можна схопити в будь-якій точці.")]
        [SerializeField] RopeHandle _handle;

        readonly NetworkVariable<Vector3> _anchor = new();
        readonly NetworkVariable<bool> _configured = new();
        readonly NetworkVariable<bool> _live = new();
        readonly Vector3[] _points = new Vector3[LinePoints];

        Rigidbody _body;
        PickupItem _pickup;
        RopeRunner _wire;

        public bool IsConfigured => _configured.Value;
        public bool IsLive => _live.Value;
        public Vector3 Tip => transform.position;

        void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _pickup = GetComponent<PickupItem>();
        }

        public override void OnNetworkSpawn()
        {
            _wire = new RopeRunner(_rope, _line != null ? _line.widthMultiplier * 0.5f : 0.025f, _config.WireStiffness);
            _wire.SetIgnore(transform);
            if (_handle != null) _handle.Bind(_wire);
        }

        public override void OnNetworkDespawn()
        {
            _wire?.Dispose();
            _wire = null;
            _hum?.Release();
            _hum = null;
        }

        ISoundLoop _hum;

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

        // ---------- Чекпойнт (сервер) ----------

        public object CaptureCheckpoint() => (_anchor.Value, _configured.Value, _live.Value);

        public void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var (anchor, configured, live) = ((Vector3, bool, bool))state;
            _anchor.Value = anchor;
            _configured.Value = configured;
            _live.Value = live;
        }

        void FixedUpdate()
        {
            if (!IsSpawned || !_configured.Value) return;
            var anchor = _anchor.Value;
            // Дріт симулює кожна машина.
            if (_wire != null) _wire.Step(anchor, TailPosition, _config.WireLength, Time.fixedDeltaTime);
            if (!IsServer) return;

            // Натягнутий — від останнього зачепу (кут, стовп, ящик) лишилось менше дроту.
            var pivot = anchor;
            float remaining = _config.WireLength;
            if (_wire != null) _wire.GetLeash(anchor, _config.WireLength, out pivot, out remaining);
            var toAnchor = pivot - transform.position;
            float over = toAnchor.magnitude - remaining;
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

        Vector3 TailPosition => _tail != null ? _tail.position : transform.position;

        void LateUpdate()
        {
            bool show = IsSpawned && _configured.Value;
            if (_line != null)
            {
                if (_line.enabled != show) _line.enabled = show;
                if (show)
                {
                    var tail = TailPosition;
                    if (_wire == null || !_wire.Draw(_line, _anchor.Value, tail))
                    {
                        CableMath.Fill(_anchor.Value, tail, _config.WireLength, _points);
                        _wire?.DrawPoints(_line, _points, LinePoints);
                    }
                }
            }

            if (_sparks != null)
            {
                bool spark = show && _live.Value;
                if (spark && !_sparks.isPlaying) _sparks.Play(true);
                else if (!spark && _sparks.isPlaying) _sparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            // Живий дріт гуде й потріскує на кінці.
            bool live = show && _live.Value;
            if (_hum == null && live) _hum = this.Sounds().StartLoopOrNull(SoundId.ElectricHumLoop, _tail != null ? _tail : transform);
            if (_hum != null) _hum.Volume = live ? 1f : 0f;
        }
    }
}
