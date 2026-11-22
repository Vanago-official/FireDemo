using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Мигалка спецмашини: два спалахи лівої лампи, потім два правої, по колу з періодом. Сирена: тиша до катсцени,
    /// наростає (машини наближаються), звучить до кінця повернення камери, далі тиша. Чиста логіка.
    /// </summary>
    public static class BeaconPattern
    {
        /// <summary>Яскравість лампи <paramref name="side"/> (0 — ліва, 1 — права) у момент <paramref name="time"/>: 0 або 1.</summary>
        public static float Lamp(float time, float period, int side, float offset = 0f)
        {
            if (period <= 0f) return 0f;
            float k = Mathf.Repeat((time + offset) / period, 1f);
            if (side != 0) k = Mathf.Repeat(k + 0.5f, 1f);
            // Два короткі спалахи в першій половині періоду.
            return k < 0.12f || (k >= 0.2f && k < 0.32f) ? 1f : 0f;
        }

        /// <summary>Гучність сирени 0..1 у кадрі вступу.</summary>
        public static float SirenVolume(ScenarioFrame f, ScenarioConfig c, float sinceCutsceneStart)
        {
            switch (f.Phase)
            {
                case ScenarioPhase.Cutscene:
                    return c.SirenVolume * Mathf.Clamp01(sinceCutsceneStart / c.SirenFadeIn);
                case ScenarioPhase.Return:
                    return c.SirenVolume * (1f - f.ReturnProgress);
                default:
                    return 0f;
            }
        }
    }
}
