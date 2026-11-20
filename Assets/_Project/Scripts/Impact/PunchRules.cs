using UnityEngine;

namespace FireDemo.Impact
{
    /// <summary>Чиста логіка удару рукою: серія ударів по гравцю, ламке, анімація кулака.</summary>
    public static class PunchRules
    {
        /// <summary>Номер удару в серії по тому самому гравцю: пауза довша за <paramref name="window"/> — серія з початку.</summary>
        public static int NextCombo(int previousCount, float sinceLast, float window) =>
            sinceLast <= window ? Mathf.Max(0, previousCount) + 1 : 1;

        /// <summary>Чи цей удар серії збиває з ніг (<paramref name="knockAt"/> = 0 — ніколи).</summary>
        public static bool ComboKnocks(int count, int knockAt) => knockAt > 0 && count >= knockAt;

        /// <summary>Чи кулак ламає ціль із порогом <paramref name="minImpactImpulse"/> (як удар кинутим предметом).</summary>
        public static bool Breaks(float punchImpulse, float minImpactImpulse) =>
            ImpactRules.HitCount(punchImpulse, minImpactImpulse, 1) > 0;

        /// <summary>
        /// Виліт кулака вперед (0..1) за нормованим часом удару 0..1: швидко вперед (перша чверть), повільніше назад.
        /// Поза межами — 0.
        /// </summary>
        public static float FistExtension(float t)
        {
            if (t <= 0f || t >= 1f) return 0f;
            const float hit = 0.25f;
            if (t < hit) return Mathf.Sin(t / hit * Mathf.PI * 0.5f);
            float back = (t - hit) / (1f - hit);
            return 1f - back * back * (3f - 2f * back);
        }
    }
}
