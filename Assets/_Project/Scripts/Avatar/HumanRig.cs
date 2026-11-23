using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>Поза / режим процедурної анімації людини.</summary>
    public enum HumanPose : byte
    {
        Idle,
        Walk,
        Run,
        /// <summary>Біжить у паніці: руки вгору, махає.</summary>
        Panic,
        /// <summary>Стоїть у шоці / закрилась руками.</summary>
        Cower,
        /// <summary>Б'ється: кулаки перед собою (удар — <see cref="HumanRig.TriggerPunch"/>).</summary>
        Fight,
        /// <summary>Без тями: тіло мляве (рух задає фізика або той, хто несе).</summary>
        KnockedOut,
        /// <summary>Несуть на плечі: висить.</summary>
        Carried,
        /// <summary>Махає рукою / кличе.</summary>
        Wave,
    }

    /// <summary>
    /// Процедурна анімація low-poly людини (пожежник або цивільний, NPC): хода за швидкістю, пози, погляд, удар.
    /// Модель (частини тіла) будує editor-білдер <c>HumanModelBuilder</c>; цей компонент лише рухає частини:
    /// кисті й стопи — на пружинах до цілей пози (<see cref="HumanPoseRules"/>), руки й ноги дотягує <see cref="LimbChain"/>.
    /// Лише візуал — мережевого стану не має (позу задає власник: NPC-мозок, вступ).
    /// Дешево: без алокацій, далекі NPC оновлюються раз на кілька кадрів, дуже далекі — не оновлюються.
    /// </summary>
    public sealed class HumanRig : MonoBehaviour
    {
        [SerializeField] AvatarConfig _config;
        [Tooltip("Корінь тіла (таз): підстрибує, присідає.")]
        [SerializeField] Transform _model;
        [Tooltip("Верх тіла з опорою в поясі: нахиляється.")]
        [SerializeField] Transform _upperBody;
        [SerializeField] Transform _headPivot;
        [SerializeField] Transform _handLeft;
        [SerializeField] Transform _handRight;
        [SerializeField] Transform _footLeft;
        [SerializeField] Transform _footRight;
        [Tooltip("Руки й ноги (ланцюги IK, Manual = true — рахує цей компонент).")]
        [SerializeField] LimbChain _limbs;

        // Спільна камера для LOD: шукаємо раз на кадр на всіх NPC.
        static Camera s_camera;
        static int s_cameraFrame = -1;
        static int s_nextLodSlot;

        HumanPose _pose = HumanPose.Idle;
        Vector3 _lastPosition, _velocity, _externalVelocity;
        float _externalVelocityTime = float.NegativeInfinity;
        bool _hasLast;
        float _phase, _drop, _torsoPitch;
        float _punchStart = float.NegativeInfinity;
        Vector3? _lookPoint;
        float _lookYaw, _lookPitch;
        int _lodSlot;
        float _pendingDt;

        // Кисті й стопи: позиція й швидкість пружини (у осях людини або у світі, коли мляве).
        readonly Vector3[] _limbPosition = new Vector3[4];
        readonly Vector3[] _limbVelocity = new Vector3[4];
        bool _limbsInWorld;

        public HumanPose Pose => _pose;

        /// <summary>Світова швидкість тіла (для ходи й нахилу). Без виклику — рахується з руху трансформа.</summary>
        public void SetMotion(Vector3 worldVelocity)
        {
            _externalVelocity = worldVelocity;
            _externalVelocityTime = Time.time;
        }

        public void SetPose(HumanPose pose) => _pose = pose;

        /// <summary>Дивитися на точку (голова й тулуб повертаються); null — прямо.</summary>
        public void LookAt(Vector3? worldPoint) => _lookPoint = worldPoint;

        /// <summary>Один удар кулаком (анімація).</summary>
        public void TriggerPunch() => _punchStart = Time.time;

        void Awake()
        {
            _lodSlot = s_nextLodSlot++;
            if (_limbs != null) _limbs.Manual = true;
        }

        void OnEnable() => _hasLast = false;

        void LateUpdate()
        {
            if (_config == null || _model == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // LOD за відстанню до камери.
            if (s_cameraFrame != Time.frameCount)
            {
                s_cameraFrame = Time.frameCount;
                s_camera = Camera.main;
            }
            if (s_camera != null)
            {
                float sqr = (s_camera.transform.position - transform.position).sqrMagnitude;
                if (sqr > _config.NpcCullDistance * _config.NpcCullDistance)
                {
                    _hasLast = false;
                    return;
                }
                if (sqr > _config.NpcLodDistance * _config.NpcLodDistance && _config.NpcLodFrames > 1)
                {
                    _pendingDt += dt;
                    if ((Time.frameCount + _lodSlot) % _config.NpcLodFrames != 0) return;
                    dt = _pendingDt;
                }
            }
            _pendingDt = 0f;
            Animate(Mathf.Min(dt, 0.1f));
        }

        void Animate(float dt)
        {
            var c = _config;
            var position = transform.position;
            if (!_hasLast || (position - _lastPosition).sqrMagnitude > 25f)
            {
                _hasLast = true;
                _lastPosition = position;
                _velocity = Vector3.zero;
                Snap();
                return;
            }

            var step = position - _lastPosition;
            _lastPosition = position;
            var raw = Time.time - _externalVelocityTime < 0.3f ? _externalVelocity : step / dt;
            float smooth = c.VelocitySmoothing > 0f ? 1f - Mathf.Exp(-dt / c.VelocitySmoothing) : 1f;
            _velocity = Vector3.Lerp(_velocity, raw, smooth);

            var localVelocity = transform.InverseTransformDirection(_velocity);
            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            var pose = HumanPoseRules.ResolveLocomotion(_pose, speed, c.NpcIdleSpeed, c.NpcRunSpeed);
            bool limp = pose == HumanPose.KnockedOut || pose == HumanPose.Carried;
            float swing = limp || pose == HumanPose.Cower ? 0f : AvatarRules.SwingAmount(speed, c.FullSwingSpeed);
            _phase = AvatarRules.AdvancePhase(_phase, Vector3.ProjectOnPlane(step, Vector3.up).magnitude, c.Stride);

            float punch = HumanPoseRules.PunchWeight((Time.time - _punchStart) / c.NpcPunchSeconds);
            var t = HumanPoseRules.Evaluate(pose, _phase, swing, Time.time + _lodSlot * 0.37f, punch,
                c.HandRest, c.FootRest, c.FootStride, c.FootLift, c.HandSwing, c.BodyBob,
                c.PanicWave, c.WaveFrequency, c.NpcPunchReach);

            // Тіло: присід, підстрибування, нахил.
            _drop = AvatarRules.Approach(_drop, t.Drop, c.CrouchSpeed, dt);
            _torsoPitch = AvatarRules.Approach(_torsoPitch, t.TorsoPitch, 8f, dt);
            if (limp)
            {
                _model.localPosition = Vector3.zero;
                _model.localRotation = Quaternion.identity;
            }
            else
            {
                var lean = AvatarRules.Lean(localVelocity, c.LeanPerSpeed, c.MaxLean);
                _model.localPosition = new Vector3(0f, t.Bob - _drop, 0f);
                _model.localRotation = Quaternion.Euler(lean.x * 0.5f, 0f, -lean.y);
            }

            // Погляд: голова й (менше) тулуб повертаються до точки.
            float yaw = 0f, pitch = 0f;
            if (_lookPoint.HasValue && !limp && _headPivot != null)
            {
                var local = transform.InverseTransformPoint(_lookPoint.Value);
                var head = transform.InverseTransformPoint(_headPivot.position);
                var d = local - head;
                yaw = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, -c.LookMaxYaw, c.LookMaxYaw);
                pitch = Mathf.Clamp(-Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg, -40f, 40f);
            }
            _lookYaw = AvatarRules.Approach(_lookYaw, yaw, c.LookSpeed, dt);
            _lookPitch = AvatarRules.Approach(_lookPitch, pitch, c.LookSpeed, dt);
            if (_upperBody != null) _upperBody.localRotation = Quaternion.Euler(_torsoPitch + _lookPitch * 0.25f, _lookYaw * 0.3f, 0f);
            if (_headPivot != null) _headPivot.localRotation = Quaternion.Euler(_lookPitch * 0.6f - _torsoPitch * 0.4f, _lookYaw * 0.7f, 0f);

            // Кисті й стопи на пружинах.
            SetLimbFrame(limp);
            var drop = Vector3.down * _drop;
            Spring(0, _handLeft, t.HandLeft + drop, true, limp, dt);
            Spring(1, _handRight, t.HandRight + drop, true, limp, dt);
            Spring(2, _footLeft, t.FootLeft, false, limp, dt);
            Spring(3, _footRight, t.FootRight, false, limp, dt);

            if (_limbs != null) _limbs.Solve();
        }

        void Spring(int index, Transform limb, Vector3 localTarget, bool hand, bool limp, float dt)
        {
            if (limb == null) return;
            var c = _config;
            if (limp)
            {
                var target = transform.TransformPoint(localTarget);
                AvatarRules.Spring(ref _limbPosition[index], ref _limbVelocity[index], target,
                    c.LimpStiffness, c.LimpDamping, Vector3.down * c.LimpGravity, dt);
                _limbPosition[index] = AvatarRules.LimitLag(_limbPosition[index], target, c.MaxLimbLag);
                limb.SetPositionAndRotation(_limbPosition[index], transform.rotation);
                return;
            }
            float k = hand ? c.HandStiffness : c.FootStiffness;
            float d = hand ? c.HandDamping : c.FootDamping;
            AvatarRules.Spring(ref _limbPosition[index], ref _limbVelocity[index], localTarget, k, d, Vector3.zero, dt);
            _limbPosition[index] = AvatarRules.LimitLag(_limbPosition[index], localTarget, c.MaxLimbLag);
            limb.SetPositionAndRotation(transform.TransformPoint(_limbPosition[index]), transform.rotation);
        }

        /// <summary>Перевести пружини кінцівок між осями людини і світом (позиція зберігається).</summary>
        void SetLimbFrame(bool world)
        {
            if (_limbsInWorld == world) return;
            for (int i = 0; i < 4; i++)
            {
                _limbPosition[i] = world ? transform.TransformPoint(_limbPosition[i]) : transform.InverseTransformPoint(_limbPosition[i]);
                _limbVelocity[i] = Vector3.zero;
            }
            _limbsInWorld = world;
        }

        void Snap()
        {
            var c = _config;
            _limbsInWorld = false;
            _limbPosition[0] = new Vector3(-c.HandRest.x, c.HandRest.y, c.HandRest.z);
            _limbPosition[1] = c.HandRest;
            _limbPosition[2] = new Vector3(-c.FootRest.x, c.FootRest.y, c.FootRest.z);
            _limbPosition[3] = c.FootRest;
            var limbs = new[] { _handLeft, _handRight, _footLeft, _footRight };
            for (int i = 0; i < 4; i++)
            {
                _limbVelocity[i] = Vector3.zero;
                if (limbs[i] != null) limbs[i].SetPositionAndRotation(transform.TransformPoint(_limbPosition[i]), transform.rotation);
            }
            if (_limbs != null) _limbs.Solve();
        }
    }
}
