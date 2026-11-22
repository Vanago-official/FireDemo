using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>Що показати на екрані цього кадру: віньєтка, її колір, спалах експозиції, відтінок.</summary>
    public struct ScreenEffectFrame
    {
        public float Vignette;
        public Color VignetteColor;
        public float Exposure;
        public Color Tint;
    }

    /// <summary>
    /// Логіка екранних ефектів стану гравця: жар від вогню підсилює віньєтку (теплий відтінок),
    /// мало здоров'я — червона віньєтка з серцебиттям, гравець горить — помаранчева мерехтлива віньєтка й теплий кадр,
    /// удар струмом — синій спалах. Чиста логіка.
    /// </summary>
    public static class ScreenEffectRules
    {
        /// <summary>Сила «малого здоров'я» 0..1: 0 — на порозі й вище, 1 — здоров'я 0.</summary>
        public static float LowHealth(float health01, float threshold)
        {
            if (threshold <= 0f || health01 >= threshold) return 0f;
            return Mathf.Clamp01(1f - Mathf.Max(0f, health01) / threshold);
        }

        /// <summary>Частота пульсу, ударів/с: від мінімуму на порозі до максимуму при здоров'ї 0.</summary>
        public static float PulseRate(float lowHealth, float bpmMin, float bpmMax) =>
            Mathf.Lerp(bpmMin, bpmMax, Mathf.Clamp01(lowHealth)) / 60f;

        /// <summary>
        /// Серцебиття 0..1 за фазою (дробова частина — позиція в ударі): два поштовхи «тук-тук»,
        /// далі пауза.
        /// </summary>
        public static float Heartbeat(float phase)
        {
            float p = phase - Mathf.Floor(phase);
            float first = Bump(p, 0.08f, 0.07f);
            float second = Bump(p, 0.3f, 0.08f) * 0.6f;
            return Mathf.Clamp01(Mathf.Max(first, second));
        }

        static float Bump(float x, float center, float width)
        {
            float d = (x - center) / width;
            return Mathf.Exp(-d * d);
        }

        /// <summary>
        /// Кадр ефектів. <paramref name="heat"/> — жар 0..1 (згладжений), <paramref name="pulsePhase"/> —
        /// фаза серцебиття, <paramref name="shock"/> — сила удару струмом 0..1 (1 — щойно вдарило).
        /// </summary>
        public static ScreenEffectFrame Evaluate(ScreenEffectsConfig c, float heat, float health01, float pulsePhase, float shock)
            => Evaluate(c, heat, health01, pulsePhase, shock, 0f, 0f);

        /// <summary>
        /// Кадр ефектів з горінням: <paramref name="burn"/> — сила 0..1 (плавно з'являється й гасне),
        /// <paramref name="flicker"/> — мерехтіння полум'я −1..1.
        /// </summary>
        public static ScreenEffectFrame Evaluate(ScreenEffectsConfig c, float heat, float health01, float pulsePhase, float shock,
            float burn, float flicker)
        {
            float heatT = Mathf.InverseLerp(c.HeatThreshold, 1f, Mathf.Clamp01(heat));
            float vignette = Mathf.Lerp(c.BaseVignette, Mathf.Max(c.BaseVignette, c.HeatVignette), heatT);
            var color = Color.Lerp(Color.black, c.HeatColor, heatT);

            float low = LowHealth(health01, c.LowHealthThreshold);
            if (low > 0f)
            {
                float lowVignette = Mathf.Lerp(c.LowHealthVignetteMin, c.LowHealthVignetteMax, low)
                                    + c.PulseDepth * Heartbeat(pulsePhase);
                vignette = Mathf.Max(vignette, lowVignette);
                // Червоний перебиває жар уже з перших відсотків під порогом.
                color = Color.Lerp(color, c.LowHealthColor, Mathf.Clamp01(low * 4f));
            }

            // Горить: помаранчева віньєтка мерехтить, кадр теплішає. Мало здоров'я лишається червоним поверх.
            burn = Mathf.Clamp01(burn);
            if (burn > 0f)
            {
                float burnVignette = c.BurnVignette + c.BurnFlicker * Mathf.Clamp(flicker, -1f, 1f);
                vignette = Mathf.Lerp(vignette, Mathf.Max(vignette, burnVignette), burn);
                if (low <= 0f) color = Color.Lerp(color, c.BurnColor, burn);
            }

            shock = Mathf.Clamp01(shock);
            vignette = Mathf.Lerp(vignette, Mathf.Max(vignette, c.ShockVignette), shock);
            color = Color.Lerp(color, c.ShockVignetteColor, shock);

            return new ScreenEffectFrame
            {
                Vignette = Mathf.Clamp01(vignette),
                VignetteColor = color,
                Exposure = c.ShockFlashExposure * shock * shock,
                Tint = Color.Lerp(Color.Lerp(Color.white, c.BurnTint, burn), c.ShockTint, shock),
            };
        }
    }
}
