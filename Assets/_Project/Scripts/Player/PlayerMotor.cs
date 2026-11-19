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
    /// Чиста логіка руху FP-гравця: швидкість, стрибок, гравітація, присід.
    /// Не знає про CharacterController — адаптер передає стан землі й стелі.
    /// </summary>
    public sealed class PlayerMotor
    {
        readonly PlayerMovementConfig _config;

        /// <summary>Вертикальна швидкість, м/с (вгору — додатна).</summary>
        public float VerticalVelocity { get; private set; }

        /// <summary>Поточний зріст капсули, м.</summary>
        public float CurrentHeight { get; private set; }

        /// <summary>Чи гравець зараз присів (або не може встати через стелю).</summary>
        public bool IsCrouching { get; private set; }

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
        /// <param name="isGrounded">Чи стоїть на землі.</param>
        /// <param name="canStandUp">Чи є місце над головою, щоб встати.</param>
        /// <param name="deltaTime">Час кадру, с.</param>
        /// <returns>Швидкість у локальних осях гравця (x — вбік, y — вгору, z — вперед), м/с.</returns>
        public Vector3 Step(MotorInput input, bool isGrounded, bool canStandUp, float deltaTime)
        {
            // Присід: тримаємо Ctrl або не можемо встати через стелю.
            IsCrouching = input.Crouch || (CurrentHeight < _config.StandingHeight - 0.001f && !canStandUp);
            float targetHeight = IsCrouching ? _config.CrouchHeight : _config.StandingHeight;
            CurrentHeight = Mathf.MoveTowards(CurrentHeight, targetHeight, _config.CrouchTransitionSpeed * deltaTime);

            Vector2 move = Vector2.ClampMagnitude(input.Move, 1f);
            float speed = SelectSpeed(move, input.Sprint);

            // Вертикаль: стрибок лише з землі і не в присіді.
            if (isGrounded && VerticalVelocity <= 0f)
            {
                VerticalVelocity = -_config.GroundStickSpeed;
                if (input.JumpPressed && !IsCrouching)
                    VerticalVelocity = Mathf.Sqrt(2f * _config.Gravity * _config.JumpHeight);
            }
            else
            {
                VerticalVelocity -= _config.Gravity * deltaTime;
            }

            return new Vector3(move.x * speed, VerticalVelocity, move.y * speed);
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
