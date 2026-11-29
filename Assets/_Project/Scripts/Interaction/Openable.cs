using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Interaction
{
    /// <summary>
    /// Двері, вікно, дверцята шафки: стулка на пружинному шарнірі.
    /// E — відчинити/зачинити: стулка розгойдується до цілі й відскакує від упорів.
    /// ЛКМ — схопити стулку в точці прицілу й тягати рукою (<see cref="IGrabbable"/>); відпустив за половиною ходу —
    /// лишається відчиненою. Удари тіл (кинутий ящик, уламок) розгойдують стулку.
    /// Двері (pushAway) відчиняються від гравця — у той бік, куди він дивиться.
    /// Кут рахує сервер і шле клієнтам (NetworkVariable); клієнти згладжують.
    /// Стулка — кінематичне тіло: штовхає предмети й лишається перешкодою для вогню.
    /// Тікає (<see cref="GameTicker"/>) лише поки стулка рухається чи її тримають: будять перемикання, захоплення,
    /// удари, а на клієнті — новий кут із сервера.
    /// </summary>
    public sealed class Openable : ToggleInteractable, IGrabbable, IShoveable, ITickable, ILateTickable, IFixedTickable, ICheckpointRelease
    {
        public const ulong NoGrabber = ulong.MaxValue;

        [SerializeField] OpenableConfig _config;
        [Tooltip("Шарнір: його локальний поворот анімується. Стулка — дочірній об'єкт.")]
        [SerializeField] Transform _hinge;
        [Tooltip("Кінематичне тіло шарніра (необов'язково): тоді стулка штовхає предмети.")]
        [SerializeField] Rigidbody _hingeBody;
        [Tooltip("Кут відчинення, градуси. Без pushAway знак задає напрямок.")]
        [SerializeField] float _openAngle = 95f;
        [Tooltip("Відчиняти від гравця (двері). Інакше — завжди в один бік (вікна, шафки).")]
        [SerializeField] bool _pushAway;
        [Tooltip("Назва для підказки: door, window, cabinet.")]
        [SerializeField] string _displayName = "door";

        readonly NetworkVariable<sbyte> _direction = new(1);
        readonly NetworkVariable<float> _netAngle = new();
        readonly NetworkVariable<ulong> _grabber = new(NoGrabber);

        GameTicker _ticker;
        Quaternion _closedRotation;
        float _angle, _velocity;
        float _leafWidth = 1f;

        // Звук (кожна машина сама з видимого кута)
        float _soundAngle;
        float _nextCreak;

        // Сервер: хто тягне
        Vector3 _aimOrigin, _aimDirection, _localGrabPoint;
        float _holdDistance;
        double _lastAimTime;

        public override string Prompt => (IsOn ? "Close " : "Open ") + _displayName;
        public string DisplayName => _displayName;
        public float Mass => _config.LeafMass;
        bool IsGrabbed => _grabber.Value != NoGrabber;

        protected override SoundId ToggleSound => SoundId.None;

        public bool CanGrab(ulong clientId) => IsSpawned && (!IsGrabbed || _grabber.Value == clientId);

        float StateTarget => _pushAway
            ? OpenableMotion.TargetAngle(IsOn, Mathf.Abs(_openAngle) * _direction.Value)
            : OpenableMotion.TargetAngle(IsOn, _openAngle);

        void Awake()
        {
            _closedRotation = _hinge.localRotation;
            var leaf = _hinge.GetComponentInChildren<Collider>();
            if (leaf != null)
            {
                var size = leaf.bounds.size;
                _leafWidth = Mathf.Max(0.2f, Mathf.Max(size.x, size.z));
            }
        }

        public override void OnNetworkSpawn()
        {
            // До base: він уже викликає OnStateChanged → Wake.
            _ticker = this.Ticker();
            base.OnNetworkSpawn();
            if (IsServer) GameEvents.RoundReset += ForceRelease;
            else
            {
                Apply(_netAngle.Value);
                _netAngle.OnValueChanged += OnNetAngleChanged;
            }
            Wake();
        }

        void OnNetAngleChanged(float previous, float current) => Wake();

        /// <summary>Почати тікати: сервер — пружина й звук, клієнт — згладжування й звук.</summary>
        void Wake()
        {
            if (_ticker == null) return;
            if (IsServer) _ticker.Add((IFixedTickable)this);
            else _ticker.Add((ITickable)this);
            _ticker.Add((ILateTickable)this);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            if (IsServer)
            {
                GameEvents.RoundReset -= ForceRelease;
                _grabber.Value = NoGrabber;
            }
            else _netAngle.OnValueChanged -= OnNetAngleChanged;
            if (_ticker == null) return;
            _ticker.Remove((ITickable)this);
            _ticker.Remove((ILateTickable)this);
            _ticker.Remove((IFixedTickable)this);
        }

        protected override void OnBeforeToggle(InteractionContext context, bool willBeOn)
        {
            // E, поки хтось тягне, — відпускає.
            ForceRelease();
            // Напрямок вибираємо лише при відчиненні; зачиняються двері туди ж, звідки відчинились.
            if (!_pushAway || !willBeOn) return;
            float userLocalZ = transform.InverseTransformPoint(context.EyePosition).z;
            _direction.Value = (sbyte)OpenableMotion.PushAwayDirection(userLocalZ);
        }

        protected override void OnStateChanged(bool isOn, bool instant)
        {
            Wake();
            if (!instant || !IsServer) return;
            _velocity = 0f;
            Apply(StateTarget);
            _netAngle.Value = _angle;
        }

        public void Tick(float dt)
        {
            // Клієнт: плавно до серверного кута.
            float target = _netAngle.Value;
            if (!IsSpawned || IsServer || Mathf.Abs(_angle - target) < 0.01f)
            {
                _ticker.Remove((ITickable)this);
                return;
            }
            float t = 1f - Mathf.Exp(-_config.ClientSmoothing * dt);
            Apply(Mathf.Lerp(_angle, target, t));
        }

        public void LateTick(float dt)
        {
            if (!IsSpawned || _config == null) return;
            float previous = _soundAngle;
            _soundAngle = _angle;
            // Стоїть і нікуди не їде — звук спить до наступного Wake.
            if (previous == _angle && !_ticker.Contains((IFixedTickable)this) && !_ticker.Contains((ITickable)this))
            {
                _ticker.Remove((ILateTickable)this);
                return;
            }
            if (dt <= 0f) return;
            float speed = Mathf.Abs(_angle - previous) / dt;
            var position = _hinge.position;

            // Грюк: щойно зачинилась на швидкості.
            if (Mathf.Abs(_angle) <= _config.ClosedAngle && Mathf.Abs(previous) > _config.ClosedAngle && speed >= _config.SlamSpeed)
            {
                float loud = Mathf.InverseLerp(_config.SlamSpeed, _config.SlamLoudSpeed, speed);
                this.PlaySound(SoundId.DoorSlam, position, Mathf.Lerp(0.35f, 1f, loud));
                return;
            }
            if (speed >= _config.CreakSpeed && Time.time >= _nextCreak)
            {
                _nextCreak = Time.time + _config.CreakInterval;
                this.PlaySound(SoundId.DoorCreak, position, Mathf.Clamp01(speed / (_config.CreakSpeed * 4f)), 0.9f + 0.2f * Mathf.InverseLerp(0f, 1f, _leafWidth));
            }
        }

        public void FixedTick(float dt)
        {
            if (!IsSpawned || !IsServer)
            {
                _ticker.Remove((IFixedTickable)this);
                return;
            }
            OpenableMotion.Limits(_openAngle, _pushAway, out float min, out float max);

            float target = StateTarget;
            float stiffness = _config.Stiffness;
            if (IsGrabbed && TryGrabTarget(min, max, out float grabTarget))
            {
                target = grabTarget;
                stiffness = _config.GrabStiffness;
            }

            if (Mathf.Abs(_angle - target) < 0.05f && Mathf.Abs(_velocity) < 0.5f)
            {
                // Спокій: стоїть на цілі — кут клієнтам, залишок швидкості в нуль, спимо до наступного Wake.
                if (_angle == target)
                {
                    if (IsGrabbed) return;
                    _velocity = 0f;
                    if (_netAngle.Value != _angle) _netAngle.Value = _angle;
                    _ticker.Remove((IFixedTickable)this);
                    return;
                }
                _velocity = 0f;
                Apply(target);
            }
            else
            {
                float angle = _angle;
                OpenableMotion.StepSpring(ref angle, ref _velocity, target, stiffness, _config.Damping,
                    min, max, _config.Bounce, _config.MaxSpeed, dt);
                Apply(angle);
            }

            if (Mathf.Abs(_netAngle.Value - _angle) > _config.SyncThreshold ||
                (_velocity == 0f && _netAngle.Value != _angle))
                _netAngle.Value = _angle;
        }

        void Apply(float angle)
        {
            _angle = angle;
            var local = _closedRotation * Quaternion.AngleAxis(angle, Vector3.up);
            if (IsServer && _hingeBody != null && _hingeBody.isKinematic)
            {
                // Кінематичне тіло — через MoveRotation: тоді стулка штовхає предмети, а не телепортується крізь них.
                var parent = _hinge.parent;
                _hingeBody.MoveRotation(parent != null ? parent.rotation * local : local);
            }
            else
            {
                _hinge.localRotation = local;
            }
        }

        // Система зачиненого шарніра (стулка вздовж +X).
        Quaternion ClosedWorldRotation => (_hinge.parent != null ? _hinge.parent.rotation : Quaternion.identity) * _closedRotation;

        // ---------- Чекпойнт (сервер) ----------

        sealed record Checkpoint(object Base, sbyte Direction, float Angle);

        public void ReleaseForCheckpoint() => ForceRelease();

        public override object CaptureCheckpoint() => new Checkpoint(base.CaptureCheckpoint(), _direction.Value, _angle);

        public override void RestoreCheckpoint(object state, CheckpointContext context)
        {
            var s = (Checkpoint)state;
            _direction.Value = s.Direction;
            base.RestoreCheckpoint(s.Base, context);
            _velocity = 0f;
            // Одразу на місце: MoveRotation штовхнув би предмети, що стоять на шляху стулки.
            _angle = s.Angle;
            _soundAngle = s.Angle;
            _hinge.localRotation = _closedRotation * Quaternion.AngleAxis(s.Angle, Vector3.up);
            if (_hingeBody != null) _hingeBody.rotation = _hinge.rotation;
            _netAngle.Value = s.Angle;
            Wake();
        }

        // ================= IGrabbable (сервер) =================

        public bool TryBeginGrab(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || !CanGrab(clientId)) return false;
            var direction = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            var ray = new Ray(aimOrigin, direction);
            bool found = false;
            var point = Vector3.zero;
            float best = float.MaxValue;
            foreach (var c in _hinge.GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled) continue;
                if (c.Raycast(ray, out var hit, 5f) && hit.distance < best)
                {
                    best = hit.distance;
                    point = hit.point;
                    found = true;
                }
            }
            if (!found) return false;

            _localGrabPoint = _hinge.InverseTransformPoint(point);
            _holdDistance = Mathf.Max(_config.GrabMinDistance, best);
            _grabber.Value = clientId;
            UpdateAim(clientId, aimOrigin, direction);
            Wake();
            return true;
        }

        public void UpdateAim(ulong clientId, Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (!IsServer || _grabber.Value != clientId) return;
            _aimOrigin = aimOrigin;
            _aimDirection = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            _lastAimTime = NetworkManager.ServerTime.Time;
        }

        public void EndGrab(ulong clientId)
        {
            if (!IsServer || _grabber.Value != clientId) return;
            ForceRelease();
        }

        /// <summary>[Server] Кинути стулку (Q з утриманням) — відпустити з розмахом у бік кидка.</summary>
        public void Throw(ulong clientId, Vector3 velocity)
        {
            if (!IsServer || _grabber.Value != clientId) return;
            var point = _hinge.TransformPoint(_localGrabPoint);
            ForceRelease();
            AddImpulse(velocity * _config.LeafMass, point);
        }

        public void ForceRelease()
        {
            if (!IsServer || !IsGrabbed) return;
            _grabber.Value = NoGrabber;
            // Відпустили — стулка лишається з того боку половини ходу, де її покинули.
            float open = Mathf.Abs(_openAngle);
            bool isOpen = Mathf.Abs(_angle) > open * 0.5f;
            if (isOpen && _pushAway) _direction.Value = (sbyte)(_angle >= 0f ? 1 : -1);
            SetState(isOpen);
        }

        bool TryGrabTarget(float min, float max, out float target)
        {
            target = _angle;
            if (NetworkManager.ServerTime.Time - _lastAimTime > _config.GrabTimeout)
            {
                ForceRelease();
                return false;
            }
            var hand = _aimOrigin + _aimDirection * _holdDistance;
            var grabPoint = _hinge.TransformPoint(_localGrabPoint);
            if ((hand - grabPoint).sqrMagnitude > _config.GrabBreakDistance * _config.GrabBreakDistance)
            {
                // Рука пішла далеко (за стіну, відбігли) — стулка вислизає.
                ForceRelease();
                return false;
            }
            // Кут, на який стулка має показувати на руку, з поправкою на те, що точку захоплення взяли не на осі +X.
            var closed = Quaternion.Inverse(ClosedWorldRotation);
            float handAngle = OpenableMotion.AngleTowards(closed * (hand - _hinge.position));
            float grabOffset = OpenableMotion.AngleTowards(_localGrabPoint);
            target = Mathf.Clamp(Mathf.DeltaAngle(0f, handAngle - grabOffset), min, max);
            return true;
        }

        // ================= Удари =================

        /// <summary>[Server] Удар по стулці: імпульс <paramref name="impulse"/> (Н·с) у точці <paramref name="point"/>.</summary>
        public void AddImpulse(Vector3 impulse, Vector3 point)
        {
            if (!IsServer || impulse.magnitude < _config.MinHitImpulse) return;
            ApplyImpulse(impulse, point);
        }

        /// <summary>[Server] Гравець уперся в стулку тілом: штовхаємо без порогу удару, щоб двері відчинялися навалом.</summary>
        public void Shove(ulong byClient, Vector3 impulse, Vector3 point, Vector3 pusherVelocity)
        {
            if (!IsServer || !IsSpawned) return;
            ApplyImpulse(impulse, point);
        }

        void ApplyImpulse(Vector3 impulse, Vector3 point)
        {
            var axis = _hinge.parent != null ? _hinge.parent.up : Vector3.up;
            var r = point - _hinge.position;
            // Момент інерції стулки навколо шарніра — як у пластини: m·w²/3.
            float inertia = _config.LeafMass * _leafWidth * _leafWidth / 3f;
            // Додатний кут навколо +Y — та ж система, що й Quaternion.AngleAxis(angle, up).
            float deltaOmega = Vector3.Dot(Vector3.Cross(r, impulse), axis) / inertia * Mathf.Rad2Deg;
            _velocity = Mathf.Clamp(_velocity + deltaOmega, -_config.MaxSpeed, _config.MaxSpeed);
            Wake();
        }

        /// <summary>[Server] Зіткнення стулки з тілом (від <see cref="OpenableContact"/>).</summary>
        internal void HandleCollision(Collision collision)
        {
            if (!IsServer || !IsSpawned) return;
            var other = collision.rigidbody;
            if (other == null || other.isKinematic || collision.contactCount == 0) return;
            var point = collision.GetContact(0).point;
            var impulse = collision.impulse;
            // Знак Collision.impulse залежить від порядку тіл — орієнтуємо від тіла до стулки.
            if (Vector3.Dot(impulse, point - other.worldCenterOfMass) < 0f) impulse = -impulse;
            AddImpulse(impulse, point);
        }
    }
}
