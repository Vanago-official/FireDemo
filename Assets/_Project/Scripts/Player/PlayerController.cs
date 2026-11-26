using FireDemo.Core;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Тонкий адаптер <see cref="PlayerMotor"/> над <see cref="CharacterController"/>.
    /// Виконується лише на власнику: рух owner-authoritative, позицію й yaw
    /// іншим розсилає <c>NetworkTransform</c> (AuthorityMode = Owner).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : NetworkBehaviour
    {
        [SerializeField] PlayerMovementConfig _config;
        [SerializeField] PlayerInputReader _input;
        [Tooltip("Точка очей: сюди кріпиться камера, тут застосовується pitch.")]
        [SerializeField] Transform _head;
        [Tooltip("Візуальне тіло (капсула), масштабується під зріст.")]
        [SerializeField] Transform _body;
        [Tooltip("Фізичний стан (нокдаун): поки не Walking, керування вимкнене.")]
        [SerializeField] PlayerPhysicsBody _physicsBody;

        CharacterController _characterController;
        PlayerMotor _motor;
        float _yaw;
        float _pitch;
        IMovementModifier[] _modifiers;
        IMovementConstraint[] _constraints;
        IMovementPush[] _pushes;
        ILookDisturbance[] _lookDisturbances;
        bool _wasWalking = true;
        SettingsService _settings;
        GameContext _context;
        // Нахил голови (pitch) для інших машин: предмет у руках і рукавиці йдуть за поглядом. Пише власник.
        readonly NetworkVariable<float> _syncedPitch = new(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        float _remotePitch;
        // [Owner] Нормалі стін, у які вперлися за останній Move.
        readonly System.Collections.Generic.List<Vector3> _wallNormals = new();
        // [Owner] Телепорт, що чекає, поки тіло знову стане «ходячим» (у ragdoll тіло повернуло б гравця назад).
        bool _hasPendingTeleport;
        Vector3 _pendingPosition;
        float _pendingYaw;

        public Transform Head => _head;

        /// <summary>[Owner] Стан руху для «живої» камери.</summary>
        public PlayerMotor Motor => _motor;

        /// <summary>Чи гравець ходить (не нокдаун і не «на плечі»).</summary>
        public bool IsWalking => _physicsBody == null || _physicsBody.IsWalking;

        /// <summary>[Owner] Чи стоїть на землі (за CharacterController).</summary>
        public bool IsGrounded => _characterController.enabled && _characterController.isGrounded;

        void Awake()
        {
            _characterController = GetComponent<CharacterController>();
            _motor = new PlayerMotor(_config);
            _modifiers = GetComponents<IMovementModifier>();
            _constraints = GetComponents<IMovementConstraint>();
            _pushes = GetComponents<IMovementPush>();
            _lookDisturbances = GetComponents<ILookDisturbance>();
            ApplyHeight(_motor.CurrentHeight);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) GameEvents.RoundReset += ReturnToSpawn;
            if (!IsOwner) return;
            _input.Enable();
            _yaw = transform.eulerAngles.y;
            _pitch = 0f;
            _context = NetworkManager.GetComponent<GameContext>();
            _settings = _context != null ? _context.Settings : null;
        }

        // Множник чутливості з налаштувань гравця (без них — 1).
        float SensitivityMultiplier => _settings != null ? _settings.Settings.Sensitivity : 1f;

        public override void OnNetworkDespawn()
        {
            if (IsServer) GameEvents.RoundReset -= ReturnToSpawn;
            if (IsOwner) _input.Disable();
        }

        // [Server] Новий раунд — гравця на його точку спавну. Рух owner-authoritative,
        // тому переміщує сам власник за командою сервера.
        void ReturnToSpawn()
        {
            var context = NetworkManager.GetComponent<GameContext>();
            if (context == null) return;
            var points = context.SpawnPoints;
            int index = Net.SpawnPointSelector.Select(IndexOf(NetworkManager.ConnectedClientsIds, OwnerClientId), points.Length);
            if (index < 0 || points[index] == null) return;
            TeleportRpc(points[index].position, points[index].eulerAngles.y);
        }

        static int IndexOf(System.Collections.Generic.IReadOnlyList<ulong> ids, ulong id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] == id) return i;
            }
            return 0;
        }

        [Rpc(SendTo.Owner)]
        void TeleportRpc(Vector3 position, float yaw) => TeleportLocal(position, yaw);

        /// <summary>[Owner] Перемістити свого гравця (спавн, відновлення біля швидкої).</summary>
        /// <remarks>Якщо тіло зараз у ragdoll чи «на плечі», телепорт відкладається до повернення в режим ходьби:
        /// інакше Rigidbody наступного FixedUpdate поверне гравця туди, де він упав.</remarks>
        public void TeleportLocal(Vector3 position, float yaw)
        {
            if (!IsOwner) return;
            if (_physicsBody != null && _physicsBody.Mode != BodyMode.Walking)
            {
                _hasPendingTeleport = true;
                _pendingPosition = position;
                _pendingYaw = yaw;
                return;
            }
            _hasPendingTeleport = false;
            if (_physicsBody != null) _physicsBody.CancelGetUp();
            bool wasEnabled = _characterController.enabled;
            _characterController.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            // У фізичному стані чи «на плечі» CharacterController вимкнений — не вмикаємо його тут.
            _characterController.enabled = wasEnabled;
            _motor.ResetVelocity();
            _yaw = yaw;
            _pitch = 0f;
        }

        void Update()
        {
            if (!IsSpawned) return;
            // Чужий гравець: лише згладжений нахил голови з мережі.
            if (!IsOwner)
            {
                _remotePitch = Mathf.Lerp(_remotePitch, _syncedPitch.Value, 1f - Mathf.Exp(-20f * Time.deltaTime));
                _head.localRotation = Quaternion.Euler(_remotePitch, 0f, 0f);
                return;
            }
            // Далі — лише власник симулює свого гравця.

            // Хост починає раунд з лобі (Enter).
            if (IsHost && _input.StartRoundPressed && CursorLock.IsLocked)
            {
                var context = NetworkManager.GetComponent<GameContext>();
                if (context != null && context.GameState != null && context.GameState.State == GameState.Lobby)
                    context.GameState.RequestStartRoundRpc();
            }

            // Відкладений телепорт: тіло вже в режимі ходьби (можливо, ще підводиться — підйом скасується).
            if (_hasPendingTeleport && (_physicsBody == null || _physicsBody.Mode == BodyMode.Walking))
                TeleportLocal(_pendingPosition, _pendingYaw);

            // Нокдаун / несуть на плечі — тілом керує PlayerPhysicsBody.
            bool walking = _physicsBody == null || _physicsBody.IsWalking;
            if (!walking)
            {
                _motor.ClearLanding();
                _wasWalking = false;
                return;
            }
            if (!_wasWalking)
            {
                _wasWalking = true;
                _yaw = transform.eulerAngles.y;
                _motor.ResetVelocity();
            }

            float dt = Time.deltaTime;
            // Вибух: стоїмо, але оглядаємося; катсцена (камера не наша) — і огляд вимкнено.
            var cinematic = _context != null ? _context.Cinematic : null;
            bool cinematicLock = cinematic != null && cinematic.ControlsLocked;
            _input.Suspended = cinematicLock;
            bool controlsActive = CursorLock.IsLocked && !cinematicLock;
            bool lookActive = CursorLock.IsLocked && (cinematic == null || !cinematic.OwnsCamera);
            float speedMultiplier = 1f;
            bool canSprint = true;
            foreach (var m in _modifiers)
            {
                speedMultiplier *= m.SpeedMultiplier;
                canSprint &= m.CanSprint;
            }

            if (lookActive)
            {
                (_yaw, _pitch) = LookMath.Apply(_yaw, _pitch, _input.Look, _config.MouseSensitivity * SensitivityMultiplier, _config.MaxPitch);
                foreach (var d in _lookDisturbances)
                {
                    var look = d.LookDelta(dt);
                    _yaw += look.x;
                    _pitch = Mathf.Clamp(_pitch + look.y, -_config.MaxPitch, _config.MaxPitch);
                }
                transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
                _head.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
                if (Mathf.Abs(_pitch - _syncedPitch.Value) > 0.5f) _syncedPitch.Value = _pitch;
            }

            // Меню відкрите — ввід ігноруємо, але гравітація працює далі.
            var motorInput = controlsActive
                ? new MotorInput
                {
                    Move = _input.Move,
                    Sprint = _input.Sprint && canSprint,
                    Crouch = _input.Crouch,
                    JumpPressed = _input.JumpPressed,
                }
                : default;

            var push = Vector3.zero;
            foreach (var p in _pushes) push += p.PushAcceleration;
            Vector3 velocity = _motor.Step(motorInput, _yaw, _characterController.isGrounded, CanStandUp(), dt, speedMultiplier, push);
            ApplyHeight(_motor.CurrentHeight);

            var delta = velocity * dt;
            foreach (var c in _constraints) delta = c.Constrain(transform.position, delta);
            _wallNormals.Clear();
            var flags = _characterController.Move(delta);
            if ((flags & CollisionFlags.Above) != 0) _motor.CancelUpwardVelocity();
            // Вперся в стіну — прибираємо лише складову в стіну (ковзаємо вздовж без ривка).
            foreach (var normal in _wallNormals) _motor.ClipAgainst(normal);
            // Рукав не пускає — інерція не накопичується «в повідець».
            if (delta != velocity * dt) _motor.LimitHorizontal(_characterController.velocity);
        }

        // [Owner] Викликається з CharacterController.Move. Збираємо нормалі стін (не підлоги й не стелі).
        // Дотик нижче висоти сходинки — край порогу чи стик підлоги, який контролер переступає: це не стіна.
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (Mathf.Abs(hit.normal.y) >= 0.7f || _wallNormals.Count >= 8) return;
            if (hit.point.y - transform.position.y <= _characterController.stepOffset + 0.02f) return;
            _wallNormals.Add(hit.normal);
        }

        bool CanStandUp()
        {
            float missing = _config.StandingHeight - _motor.CurrentHeight;
            if (missing <= 0.001f) return true;

            float radius = _characterController.radius * 0.95f;
            Vector3 origin = transform.position + Vector3.up * (_motor.CurrentHeight - _characterController.radius);
            // Каст стартує всередині власного колайдера, тому сам себе не знаходить.
            return !Physics.SphereCast(origin, radius, Vector3.up, out _, missing,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        void ApplyHeight(float height)
        {
            // Pivot гравця — на рівні ніг.
            _characterController.height = height;
            _characterController.center = new Vector3(0f, height * 0.5f, 0f);
            _head.localPosition = new Vector3(0f, _motor.EyeHeight, 0f);
            if (_body != null)
            {
                // Стандартна капсула Unity має висоту 2 m.
                _body.localScale = new Vector3(_body.localScale.x, height * 0.5f, _body.localScale.z);
                _body.localPosition = new Vector3(0f, height * 0.5f, 0f);
            }
        }
    }
}
