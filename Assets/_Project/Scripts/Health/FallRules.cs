using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Чиста логіка шкоди від падіння й ударів тілом.
    /// </summary>
    public static class FallRules
    {
        /// <summary>Шкода від удару зі швидкістю <paramref name="speed"/> (м/с).</summary>
        public static float Damage(float speed, HealthConfig config)
        {
            speed = Mathf.Min(speed, config.FallMaxReportedSpeed);
            return Mathf.Max(0f, (speed - config.FallDamageMinSpeed) * config.FallDamagePerSpeed);
        }

        /// <summary>Чи такий удар збиває з ніг.</summary>
        public static bool Knocks(float speed, HealthConfig config) =>
            Mathf.Min(speed, config.FallMaxReportedSpeed) >= config.FallKnockSpeed;
    }
}
