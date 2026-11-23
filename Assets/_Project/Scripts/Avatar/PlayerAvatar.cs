using FireDemo.Health;
using FireDemo.Impact;
using FireDemo.Interaction;
using FireDemo.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireDemo.Avatar
{
    /// <summary>
    /// Процедурна анімація желейного пожежника: тіло підстрибує й нахиляється, рукавиці й чоботи
    /// «літають» окремо на пружинах (кроки, стрибок, присід, предмет у руках, удар, нокдаун).
    /// Рахується локально на кожній машині з руху трансформа (у чужих — з NetworkTransform);
    /// синхронізується лише присід (<see cref="_crouching"/>, пише власник).
    /// Власник бачить свої рукавиці в кадрі (відносно очей), решту моделі — лише тінню.
    /// </summary>
    [DefaultExecutionOrder(100)] // Після PickupItem: рукавиці ставимо на предмет уже в його позі цього кадру.
    public sealed class PlayerAvatar : NetworkBehaviour
    {
        [SerializeField] AvatarConfig _config;
        [Tooltip("Корінь тіла моделі (тулуб, голова): підстрибує, нахиляється, присідає.")]
        [SerializeField] Transform _model;
        [Tooltip("Верх тіла (тулуб, голова) з опорою в поясі — нахиляється за поглядом.")]
        [SerializeField] Transform _upperBody;
        [Tooltip("Опора голови — нахиляється за поглядом поверх тулуба.")]
        [SerializeField] Transform _headPivot;
        [SerializeField] Transform _handLeft;
        [SerializeField] Transform _handRight;
        [SerializeField] Transform _footLeft;
        [SerializeField] Transform _footRight;
        [Tooltip("Точка очей (Head) — для рукавиць від першої особи.")]
        [SerializeField] Transform _eyes;
        [SerializeField] PlayerController _controller;
        [SerializeField] PlayerPhysicsBody _physicsBody;
        [SerializeField] PlayerInputReader _input;
        [SerializeField] PlayerInteractor _interactor;
        [SerializeField] PlayerCarrier _carrier;
        [SerializeField] PlayerPunch _punch;
        [Tooltip("Рукави від першої особи (передпліччя до рукавиць): увімкнені лише у власника.")]
        [SerializeField] GameObject _viewArms;

        readonly NetworkVariable<bool> _crouching = new(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        struct Limb
        {
            public Transform Transform;
            // Позиція й швидкість пружини — в осях Frame (null — світ). Пружина в осях тіла не відстає
            // від нього на бігу й поворотах; світові осі — лише в нокдауні (бовтання з гравітацією).
            public Vector3 Position, Velocity;
            public Transform Frame;
            public int Side;
            public bool IsHand;
        }

        Limb[] _limbs;
        Vector3 _lastPosition, _velocity;
        bool _hasLast;
        float _phase, _crouch;

        // Рука до цілі (E): точка у світі, коли почали, чи обидві руки (підбір).
        Vector3 _reachPoint;
        float _reachStart = float.NegativeInfinity;
        bool _reachBoth;
        // Звідки рукавиці почали тягнутися (світ) — щоб при підборі прийти до предмета, а не стрибнути.
        readonly Vector3[] _reachFrom = new Vector3[2];
        // Предмет у руках минулого кадру — щоб помітити підбір у чужого гравця і без RPC.
        PickupItem _lastHeld;

        void Awake()
        {
            _limbs = new[]
            {
                new Limb { Transform = _handLeft, Side = -1, IsHand = true },
                new Limb { Transform = _handRight, Side = 1, IsHand = true },
                new Limb { Transform = _footLeft, Side = -1 },
                new Limb { Transform = _footRight, Side = 1 },
            };
        }

        public override void OnNetworkSpawn()
        {
            _hasLast = false;
            if (_viewArms != null) _viewArms.SetActive(IsOwner);
            if (!IsOwner) return;
            if (_interactor != null) _interactor.Reached += HandleReached;
            // Свої рукавиці — біля камери: тінь від них виглядала б дивно.
            foreach (var hand in new[] { _handLeft, _handRight })
            {
                if (hand == null) continue;
                foreach (var r in hand.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_interactor != null) _interactor.Reached -= HandleReached;
        }

        // [Owner] Натиснув E — тягнемося одразу, іншим показуємо через RPC (лише косметика).
        void HandleReached(Vector3 point, bool pickUp)
        {
            StartReach(point, pickUp);
            ReachRpc(point, pickUp);
        }

        [Rpc(SendTo.NotOwner)]
        void ReachRpc(Vector3 point, bool bothHands) => StartReach(point, bothHands);

        void StartReach(Vector3 point, bool bothHands)
        {
            _reachPoint = point;
            _reachBoth = bothHands;
            _reachStart = Time.time;
            for (int i = 0; i < 2; i++)
                _reachFrom[i] = _limbs[i].Transform != null ? _limbs[i].Transform.position : transform.position;
        }

        /// <summary>Ціль руки, що тягнеться (світ), і вага 0..1; 0 — ця рука не тягнеться.</summary>
        float ReachTarget(int side, out Vector3 point)
        {
            point = default;
            if (side < 0 && !_reachBoth) return 0f;
            float w = AvatarRules.ReachWeight((Time.time - _reachStart) / _config.ReachSeconds);
            if (w <= 0f) return 0f;
            var shoulder = transform.TransformPoint(new Vector3(side * 0.25f, 1.15f - _crouch * _config.CrouchDrop, 0f));
            var target = _reachBoth ? _reachPoint + transform.right * (side * 0.12f) : _reachPoint;
            point = AvatarRules.ClampReach(shoulder, target, _config.ReachMaxDistance);
            return w;
        }

        void LateUpdate()
        {
            if (_config == null || _model == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            if (IsSpawned && IsOwner && _controller != null && _controller.Motor != null
                && _crouching.Value != _controller.Motor.IsCrouching)
                _crouching.Value = _controller.Motor.IsCrouching;

            var position = transform.position;
            if (!_hasLast || (position - _lastPosition).sqrMagnitude > 25f)
            {
                // Перший кадр чи телепорт: кінцівки одразу на місце.
                _hasLast = true;
                _lastPosition = position;
                _velocity = Vector3.zero;
                Snap();
                return;
            }

            var raw = (position - _lastPosition) / dt;
            var horizontalStep = Vector3.ProjectOnPlane(position - _lastPosition, Vector3.up).magnitude;
            _lastPosition = position;
            float smooth = _config.VelocitySmoothing > 0f ? 1f - Mathf.Exp(-dt / _config.VelocitySmoothing) : 1f;
            _velocity = Vector3.Lerp(_velocity, raw, smooth);

            var mode = _physicsBody != null ? _physicsBody.Mode : BodyMode.Walking;
            if (mode == BodyMode.Walking) AnimateWalking(dt, horizontalStep);
            else AnimateLimp(dt);
        }

        void AnimateWalking(float dt, float horizontalStep)
        {
            var c = _config;
            var localVelocity = transform.InverseTransformDirection(_velocity);
            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            bool airborne = Mathf.Abs(_velocity.y) > c.AirborneSpeed;
            float swing = airborne ? 0f : AvatarRules.SwingAmount(speed, c.FullSwingSpeed);
            if (!airborne) _phase = AvatarRules.AdvancePhase(_phase, horizontalStep, c.Stride);
            _crouch = AvatarRules.Approach(_crouch, _crouching.Value ? 1f : 0f, c.CrouchSpeed, dt);
            float drop = _crouch * c.CrouchDrop;

            // Тіло: підстрибування, присід, нахил у бік руху.
            var lean = AvatarRules.Lean(localVelocity, c.LeanPerSpeed, c.MaxLean);
            _model.localPosition = new Vector3(0f, AvatarRules.BodyBob(_phase, swing, c.BodyBob) - drop, 0f);
            _model.localRotation = Quaternion.Euler(lean.x, 0f, -lean.y);

            // Тулуб і голова нахиляються за поглядом (pitch голови синхронізується).
            float pitch = _eyes != null ? Mathf.DeltaAngle(0f, _eyes.localEulerAngles.x) : 0f;
            if (_upperBody != null) _upperBody.localRotation = Quaternion.Euler(pitch * c.TorsoPitchShare, 0f, 0f);
            if (_headPivot != null) _headPivot.localRotation = Quaternion.Euler(pitch * c.HeadPitchShare, 0f, 0f);

            var held = _interactor != null ? _interactor.HeldItem : null;
            // Чужий гравець щойно підняв предмет, а RPC ще не прийшов (чи загубився) — тягнемося самі.
            if (held != null && held != _lastHeld && !(IsSpawned && IsOwner) && Time.time - _reachStart > c.ReachSeconds)
                StartReach(held.transform.position, true);
            _lastHeld = held;
            bool carrying = _carrier != null && _carrier.IsCarrying;
            float punch = _punch != null ? _punch.FistExtension : 0f;
            bool viewHands = IsSpawned && IsOwner && _eyes != null;
            bool grabbing = viewHands && held == null && _input != null && _input.PrimaryHeld && punch <= 0f;

            for (int i = 0; i < _limbs.Length; i++)
            {
                ref var limb = ref _limbs[i];
                if (limb.Transform == null) continue;

                // Предмет у руках: рукавиці тримають його жорстко, без пружини — не відстають.
                if (limb.IsHand && held != null)
                {
                    var item = held.transform;
                    var grip = item.position + item.right * (limb.Side * c.GripHalfWidth);
                    var gripRotation = item.rotation;
                    // Предмет з анімованим хватом (сокира, відро): рукавиці на руків'ї, рухаються зі змахом.
                    if (held.TryGetComponent<IHandGrip>(out var handGrip) && handGrip.TryGetGrip(limb.Side > 0 ? 1 : -1, out var p, out var r))
                    {
                        grip = p;
                        gripRotation = r;
                    }
                    // Щойно підняв: рукавиці спершу доходять до предмета (він ще лежить), далі несуть його.
                    if (_reachBoth)
                    {
                        float rise = AvatarRules.ReachRise((Time.time - _reachStart) / c.ReachSeconds);
                        if (rise < 1f) grip = Vector3.Lerp(_reachFrom[limb.Side > 0 ? 1 : 0], grip, rise);
                    }
                    limb.Transform.SetPositionAndRotation(grip, gripRotation);
                    SetFrame(ref limb, null);
                    limb.Position = grip;
                    limb.Velocity = Vector3.zero;
                    continue;
                }

                Vector3 target;
                Transform frame = transform;
                if (!limb.IsHand)
                {
                    var offset = airborne
                        ? AvatarRules.AirOffset(false, limb.Side, _velocity.y, Time.time, c.FlailFrequency, c.FlailAmount)
                        : AvatarRules.FootOffset(_phase, limb.Side, swing, c.FootStride, c.FootLift);
                    target = Mirror(c.FootRest, limb.Side) + offset;
                }
                else if (viewHands)
                {
                    frame = _eyes;
                    if (limb.Side > 0 && punch > 0f)
                        target = c.ViewPunchStart + Vector3.forward * (punch * _punch.FistTravel);
                    else if (limb.Side > 0 && grabbing)
                        target = c.GrabReach;
                    else
                    {
                        var bob = new Vector3(0f, AvatarRules.BodyBob(_phase, swing, c.ViewBob) - c.ViewBob * swing * 0.5f,
                            AvatarRules.HandOffset(_phase, limb.Side, swing, c.ViewBob).z);
                        target = Mirror(c.ViewHandRest, limb.Side) + bob;
                    }
                }
                else if (limb.Side > 0 && punch > 0f)
                {
                    target = Mirror(c.HandRest, 1) + new Vector3(-0.2f, 0.45f - drop, 0.1f + punch * _punch.FistTravel * 1.5f);
                }
                else
                {
                    var offset = carrying ? Mirror(c.CarryRaise, limb.Side)
                        : airborne ? AvatarRules.AirOffset(true, limb.Side, _velocity.y, Time.time, c.FlailFrequency, c.FlailAmount)
                        : AvatarRules.HandOffset(_phase, limb.Side, swing, c.HandSwing);
                    target = Mirror(c.HandRest, limb.Side) + offset + Vector3.down * drop;
                }

                SetFrame(ref limb, frame);
                float k = limb.IsHand ? c.HandStiffness : c.FootStiffness;
                float d = limb.IsHand ? c.HandDamping : c.FootDamping;
                AvatarRules.Spring(ref limb.Position, ref limb.Velocity, target, k, d, Vector3.zero, dt);
                limb.Position = AvatarRules.LimitLag(limb.Position, target, c.MaxLimbLag);
                var world = frame.TransformPoint(limb.Position);

                // E: рука тягнеться до цілі напряму, поверх пружини (через пружину за 0.25 с вона
                // ледь рушала — збоку анімацію не було видно).
                if (limb.IsHand)
                {
                    float reach = ReachTarget(limb.Side, out var reachPoint);
                    if (reach > 0f) world = Vector3.Lerp(world, reachPoint, reach);
                }
                limb.Transform.SetPositionAndRotation(world, frame.rotation);
            }
        }

        /// <summary>Перевести пружину кінцівки в інші осі (позиція зберігається, швидкість гаситься).</summary>
        static void SetFrame(ref Limb limb, Transform frame)
        {
            if (limb.Frame == frame) return;
            var world = limb.Frame != null ? limb.Frame.TransformPoint(limb.Position) : limb.Position;
            limb.Position = frame != null ? frame.InverseTransformPoint(world) : world;
            limb.Velocity = Vector3.zero;
            limb.Frame = frame;
        }

        // Нокдаун чи «на плечі»: тіло котиться разом із трансформом, кінцівки бовтаються.
        void AnimateLimp(float dt)
        {
            var c = _config;
            _model.localPosition = Vector3.zero;
            _model.localRotation = Quaternion.identity;
            if (_upperBody != null) _upperBody.localRotation = Quaternion.identity;
            if (_headPivot != null) _headPivot.localRotation = Quaternion.identity;
            _crouch = 0f;
            var gravity = Vector3.down * c.LimpGravity;
            for (int i = 0; i < _limbs.Length; i++)
            {
                ref var limb = ref _limbs[i];
                if (limb.Transform == null) continue;
                SetFrame(ref limb, null);
                var target = transform.TransformPoint(Mirror(limb.IsHand ? c.HandRest : c.FootRest, limb.Side));
                AvatarRules.Spring(ref limb.Position, ref limb.Velocity, target, c.LimpStiffness, c.LimpDamping, gravity, dt);
                limb.Position = AvatarRules.LimitLag(limb.Position, target, c.MaxLimbLag);
                limb.Transform.position = limb.Position;
                limb.Transform.rotation = transform.rotation;
            }
        }

        void Snap()
        {
            for (int i = 0; i < _limbs.Length; i++)
            {
                ref var limb = ref _limbs[i];
                if (limb.Transform == null) continue;
                var rest = limb.IsHand ? _config.HandRest : _config.FootRest;
                limb.Frame = null;
                limb.Position = transform.TransformPoint(Mirror(rest, limb.Side));
                limb.Velocity = Vector3.zero;
                limb.Transform.SetPositionAndRotation(limb.Position, transform.rotation);
            }
        }

        // Поза в конфігу — для правої кінцівки; ліва — дзеркально по X.
        static Vector3 Mirror(Vector3 right, int side) => new(right.x * side, right.y, right.z);
    }
}
