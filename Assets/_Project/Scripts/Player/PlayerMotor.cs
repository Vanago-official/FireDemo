using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Намір гравця на один кадр.
    /// </summary>
    public struct MotorInput
    {
        /// <summary>WASD: x — вбік, y — вперед. Довжина ≤ 1.</summary>
        public Vector2 Move;
        public bool Sprint;
        public bool Crouch;
        /// <summary>Стрибок натиснуто саме в цьому кадрі.</summary>
        public bool JumpPressed;
    }

    /// <summary>
    /// Чиста логіка руху FP-гравця: розгін з інерцією, занос, керування в повітрі, стрибок, гравітація, присід.
    /// Горизонтальна швидкість живе у світових осях — інерція не крутиться разом із поглядом.
    /// Не знає про CharacterController — адаптер передає стан землі й стелі.
    /// </summary>
    public sealed class PlayerMotor
    {
        readonly PlayerMovementConfig _config;
        Vector3 _horizontal;
        // Швидкість від зовнішніх сил: окремий канал з інерцією, який розгін гравця не «з'їдає», а гасить лише тертя.
        Vector3 _external;
        bool _wasGrounded = true;
        float _airTime;

        /// <summary>Вертикальна швидкість, м/с (вгору — додатна).</summary>
        public float VerticalVelocity { get; private set; }

        /// <summary>Горизонтальна швидкість у світових осях (y = 0) разом із зовнішньою, м/с.</summary>
        public Vector3 HorizontalVelocity => _horizontal + _external;

        /// <summary>Швидкість від зовнішніх сил (віддача), м/с.</summary>
        public Vector3 ExternalVelocity => _external;

        /// <summary>Куди гравець хоче бігти (цільова горизонтальна швидкість останнього кроку), м/с.</summary>
        public Vector3 TargetVelocity { get; private set; }

        /// <summary>Поточний зріст капсули, м.</summary>
        public float CurrentHeight { get; private set; }

        /// <summary>Чи гравець зараз присів (або не може встати через стелю).</summary>
        public bool IsCrouching { get; private set; }

        /// <summary>Наскільки зараз заносить: 0 — тримає дорогу, 1 — повний занос.</summary>
        public float Skid { get; private set; }

        /// <summary>Швидкість падіння в момент приземлення, м/с (додатна); 0 — у цьому кроці не приземлився.</summary>
        public float LandingSpeed { get; private set; }

        public PlayerMotor(PlayerMovementConfig config)
        {
            _config = config;
            CurrentHeight = config.StandingHeight;
        }

        /// <summary>Висота очей від ніг, м.</summary>
        public float EyeHeight => Mathf.Max(0f, CurrentHeight - _config.EyeOffsetFromTop);

        /// <summary>
        /// Крок симуляції.
        /// </summary>
        /// <param name="input">Намір гравця.</param>
        /// <param name="yaw">Куди дивиться гравець (кут навколо Y), градуси.</param>
        /// <param name="isGrounded">Чи стоїть на землі.</param>
        /// <param name="canStandUp">Чи є місце над головою, щоб встати.</param>
        /// <param name="deltaTime">Час кадру, с.</param>
        /// <param name="speedMultiplier">Множник цільової швидкості (оглушення, ноша).</param>
        /// <param name="push">Зовнішнє прискорення (віддача шланга), м/с².</param>
        /// <returns>Швидкість у світових осях, м/с.</returns>
        public Vector3 Step(MotorInput input, float yaw, bool isGrounded, bool canStandUp, float deltaTime, float speedMultiplier = 1f,
            Vector3 push = default)
        {
            // Присід: тримаємо Ctrl або не можемо встати через стелю.
            IsCrouching = input.Crouch || (CurrentHeight < _config.StandingHeight - 0.001f && !canStandUp);
            float targetHeight = IsCrouching ? _config.CrouchHeight : _config.StandingHeight;
            CurrentHeight = Mathf.MoveTowards(CurrentHeight, targetHeight, _config.CrouchTransitionSpeed * deltaTime);

            Vector2 move = Vector2.ClampMagnitude(input.Move, 1f);
            float speed = SelectSpeed(move, input.Sprint) * speedMultiplier;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 target = rotation * new Vector3(move.x, 0f, move.y) * speed;
            push.y = 0f;

            TargetVelocity = target;
            StepHorizontal(target, isGrounded, deltaTime);
            StepExternal(push, isGrounded, deltaTime);

            // Вертикаль: стрибок лише з землі і не в присіді.
            LandingSpeed = 0f;
            if (isGrounded && VerticalVelocity <= 0f)
            {
                // Стик підлоги чи поріг: «у повітрі» кадр-два — це не приземлення (інакше камера смикається).
                float fall = Mathf.Max(0f, -VerticalVelocity);
                if (!_wasGrounded && (_airTime >= _config.LandingMinAirTime || fall >= _config.LandingMinSpeed))
                    LandingSpeed = fall;
                _airTime = 0f;
                VerticalVelocity = -_config.GroundStickSpeed;
                if (input.JumpPressed)
                {
                    // З присіду — теж стрибаємо, трохи нижче (і лишаємось присівши — пролізти у вікно).
                    float height = IsCrouching ? _config.CrouchJumpHeight : _config.JumpHeight;
                    VerticalVelocity = Mathf.Sqrt(2f * _config.Gravity * height);
                }
            }
            else
            {
                VerticalVelocity -= _config.Gravity * deltaTime;
                _airTime += deltaTime;
            }
            _wasGrounded = isGrounded;

            var horizontal = _horizontal + _external;
            return new Vector3(horizontal.x, VerticalVelocity, horizontal.z);
        }

        void StepHorizontal(Vector3 target, bool isGrounded, float deltaTime)
        {
            float accel;
            Skid = 0f;
            if (!isGrounded)
            {
                // У повітрі: слабке керування, без вводу — майже зберігаємо розбіг.
                accel = target.sqrMagnitude > 1e-4f ? _config.AirAcceleration : _config.AirDeceleration;
            }
            else if (target.sqrMagnitude < 1e-4f)
            {
                accel = _config.GroundDeceleration;
            }
            else
            {
                Skid = SkidAmount(_horizontal, target, _config);
                accel = _config.GroundAcceleration * Mathf.Lerp(1f, _config.SkidGrip, Skid);
            }
            _horizontal = Vector3.MoveTowards(_horizontal, target, accel * deltaTime);
        }

        void StepExternal(Vector3 acceleration, bool isGrounded, float deltaTime)
        {
            _external += acceleration * deltaTime;
            float friction = isGrounded ? _config.ExternalGroundFriction : _config.ExternalAirFriction;
            _external *= Mathf.Exp(-friction * deltaTime);
            if (_external.sqrMagnitude < 1e-6f) _external = Vector3.zero;
        }

        /// <summary>
        /// Сила заносу 0..1: що різкіший поворот відносно поточної швидкості і що вона більша — то сильніше.
        /// </summary>
        public static float SkidAmount(Vector3 current, Vector3 target, PlayerMovementConfig config)
        {
            float speed = current.magnitude;
            if (speed < 1e-3f || target.sqrMagnitude < 1e-6f) return 0f;
            float angle = Vector3.Angle(current, target);
            float byAngle = Mathf.InverseLerp(config.SkidStartAngle, 180f, angle);
            float bySpeed = Mathf.InverseLerp(config.SkidMinSpeed, config.SprintSpeed, speed);
            return byAngle * bySpeed;
        }

        /// <summary>
        /// Фактичний рух виявився меншим (вперся в стіну) — зрізаємо накопичену швидкість до фактичної,
        /// щоб після перешкоди не було ривка.
        /// </summary>
        public void LimitHorizontal(Vector3 actual)
        {
            actual.y = 0f;
            if (actual.sqrMagnitude < (_horizontal + _external).sqrMagnitude)
            {
                _horizontal = actual;
                _external = Vector3.zero;
            }
        }

        /// <summary>
        /// Вперся в стіну з нормаллю <paramref name="normal"/>: прибираємо лише складову швидкості в стіну —
        /// вздовж стіни гравець ковзає далі без втрати темпу.
        /// </summary>
        public void ClipAgainst(Vector3 normal)
        {
            normal.y = 0f;
            if (normal.sqrMagnitude < 1e-4f) return;
            normal.Normalize();
            float into = Vector3.Dot(_horizontal, normal);
            if (into < 0f) _horizontal -= normal * into;
            into = Vector3.Dot(_external, normal);
            if (into < 0f) _external -= normal * into;
        }

        /// <summary>Скинути інерцію (телепорт, вихід із фізичного стану).</summary>
        /// <summary>
        /// Забути приземлення. Поки тілом керує фізика (нокдаун), мотор не крокує, і без цього останнє
        /// приземлення «висіло» б щокадру — шкода від падіння знімалась би знову й знову.
        /// </summary>
        public void ClearLanding() => LandingSpeed = 0f;

        public void ResetVelocity()
        {
            LandingSpeed = 0f;
            _horizontal = Vector3.zero;
            _external = Vector3.zero;
            _airTime = 0f;
            TargetVelocity = Vector3.zero;
            VerticalVelocity = 0f;
        }

        /// <summary>
        /// Обнуляє вертикальну швидкість (наприклад, удар головою об стелю).
        /// </summary>
        public void CancelUpwardVelocity()
        {
            if (VerticalVelocity > 0f) VerticalVelocity = 0f;
        }

        float SelectSpeed(Vector2 move, bool sprint)
        {
            if (IsCrouching) return _config.CrouchSpeed;
            // Біг лише вперед: бокова чи задня «спринт-ходьба» виглядає дивно.
            if (sprint && move.y > 0.1f) return _config.SprintSpeed;
            return _config.WalkSpeed;
        }
    }
}
