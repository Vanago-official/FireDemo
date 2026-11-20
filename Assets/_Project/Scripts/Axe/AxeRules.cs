using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>Чиста логіка сокири: шкода гравцю, міцність дощок, кут змаху.</summary>
    public static class AxeRules
    {
        /// <summary>
        /// Шкода від удару. Здоров'я більше <paramref name="killAtOrBelowFraction"/>·max — падає до
        /// <paramref name="leaveFraction"/>·max; інакше удар добиває (шкода = все здоров'я).
        /// Зі 100 HP: перший удар → 30, другий → 0.
        /// </summary>
        public static float Damage(float health, float maxHealth, float leaveFraction, float killAtOrBelowFraction)
        {
            if (health <= 0f) return 0f;
            if (health <= maxHealth * killAtOrBelowFraction + 1e-4f) return health;
            return Mathf.Max(0f, health - maxHealth * leaveFraction);
        }

        /// <summary>Зламано, якщо ударів не менше, ніж треба.</summary>
        public static bool IsBroken(int hits, int hitsToBreak) => hits >= Mathf.Max(1, hitsToBreak);

        /// <summary>
        /// Кут змаху (градуси навколо локальної X) за нормованим часом 0..1:
        /// замах назад, удар уперед, повернення. Поза межами — 0.
        /// </summary>
        public static float SwingAngle(float t)
        {
            if (t <= 0f || t >= 1f) return 0f;
            const float back = -45f, forward = 75f;
            if (t < 0.3f) return Mathf.Lerp(0f, back, t / 0.3f);
            if (t < 0.55f) return Mathf.Lerp(back, forward, (t - 0.3f) / 0.25f);
            return Mathf.Lerp(forward, 0f, (t - 0.55f) / 0.45f);
        }
    }
}
