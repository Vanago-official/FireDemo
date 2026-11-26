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

        /// <summary>
        /// Шкода від удару, що належить до того самого падіння, у якому найсильніший удар досі був
        /// <paramref name="previousPeak"/> м/с: лише різниця (приземлення + відскок тіла — одна шкода, а не дві).
        /// </summary>
        public static float ComboDamage(float speed, float previousPeak, HealthConfig config) =>
            Mathf.Max(0f, Damage(speed, config) - Damage(previousPeak, config));

        /// <summary>Чи такий удар збиває з ніг.</summary>
        public static bool Knocks(float speed, HealthConfig config) =>
            Mathf.Min(speed, config.FallMaxReportedSpeed) >= config.FallKnockSpeed;
    }
}
