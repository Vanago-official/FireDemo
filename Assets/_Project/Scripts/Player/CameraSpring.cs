using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Чиста логіка «живої» камери: нахил від бокового руху й заносу, присідання при приземленні,
    /// похитування від кроків. Усе на демпфованих пружинах. Рахується локально, нічого не синхронізує.
    /// </summary>
    public sealed class CameraSpring
    {
        const float MaxSubStep = 1f / 120f;

        readonly PlayerMovementConfig _config;
        float _dip;
        float _dipVelocity;
        float _roll;
        float _rollVelocity;
        float _bobPhase;
        float _bobAmplitude;

        /// <summary>Зсув камери в осях голови (x — вбік, y — вгору), м.</summary>
        public Vector3 Offset { get; private set; }

        /// <summary>Нахил (roll) камери, градуси.</summary>
        public float Roll => _roll;

        public CameraSpring(PlayerMovementConfig config) => _config = config;

        /// <summary>
        /// Крок.
        /// </summary>
        /// <param name="localVelocity">Горизонтальна швидкість в осях гравця (x — вбік, z — вперед), м/с.</param>
        /// <param name="skid">Сила заносу 0..1.</param>
        /// <param name="landingSpeed">Швидкість падіння, якщо саме приземлився (інакше 0), м/с.</param>
        /// <param name="isGrounded">Чи на землі (похитування лише тоді).</param>
        public void Step(Vector3 localVelocity, float skid, float landingSpeed, bool isGrounded, float deltaTime)
        {
            if (deltaTime <= 0f) return;
            if (landingSpeed > 0f) _dipVelocity -= landingSpeed * _config.CameraLandingKick;

            float k = _config.CameraSpringStiffness;
            float c = 2f * _config.CameraSpringDamping * Mathf.Sqrt(k);
            float lateral = localVelocity.x;
            float side = Mathf.Abs(lateral) > 1e-3f ? Mathf.Sign(lateral) : 0f;
            // Від'ємний roll навколо осі погляду — нахил праворуч.
            float targetRoll = Mathf.Clamp(-lateral * _config.CameraTiltPerSpeed - side * skid * _config.CameraSkidTilt,
                -_config.CameraMaxTilt, _config.CameraMaxTilt);
            // Нахил — м'якша пружина без перерегулювання, щоб не смикався на кожну зміну швидкості.
            float kRoll = k * _config.CameraTiltStiffnessScale;
            float cRoll = 2f * Mathf.Sqrt(kRoll);

            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / MaxSubStep));
            float h = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                _dipVelocity += (-k * _dip - c * _dipVelocity) * h;
                _dip += _dipVelocity * h;
                if (_dip < -_config.CameraMaxDip)
                {
                    _dip = -_config.CameraMaxDip;
                    if (_dipVelocity < 0f) _dipVelocity = 0f;
                }

                _rollVelocity += (-kRoll * (_roll - targetRoll) - cRoll * _rollVelocity) * h;
                _roll += _rollVelocity * h;
            }

            // Похитування: фаза — від пройденого шляху, амплітуда — від швидкості (плавно згасає з інерцією).
            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            float targetAmplitude = 0f;
            if (isGrounded && _config.SprintSpeed > 0f)
            {
                _bobPhase = Mathf.Repeat(_bobPhase + speed * _config.CameraBobPerMeter * Mathf.PI * deltaTime, Mathf.PI * 2f);
                targetAmplitude = _config.CameraBobAmplitude * Mathf.Clamp01(speed / _config.SprintSpeed);
            }
            // Амплітуда згладжена (стрибок / зупинка не обривають похитування), крива — гладка sin²
            // (|sin| мав злам у кожному кроці — камеру смикало).
            _bobAmplitude = Mathf.Lerp(_bobAmplitude, targetAmplitude, 1f - Mathf.Exp(-8f * deltaTime));
            float s = Mathf.Sin(_bobPhase);
            float bobY = -s * s * _bobAmplitude;
            float bobX = s * _bobAmplitude * 0.5f;

            Offset = new Vector3(bobX, _dip + bobY, 0f);
        }

        /// <summary>Повернути камеру в спокій (телепорт, вихід із фізичного стану).</summary>
        public void Reset()
        {
            _dip = _dipVelocity = _roll = _rollVelocity = _bobPhase = _bobAmplitude = 0f;
            Offset = Vector3.zero;
        }
    }
}
