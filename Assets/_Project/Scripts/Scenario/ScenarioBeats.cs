using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Що показувати зараз: шахед (у підльоті чи в сповільненому повторі), «вік» вибуху для світла й екрана,
    /// обвідні спалаху й відтінку вулиці. Чиста логіка над <see cref="ScenarioFrame"/> і <see cref="ScenarioConfig"/>.
    /// </summary>
    public static class ScenarioBeats
    {
        /// <summary>Тривалість наростання спалаху, с.</summary>
        public const float FlashRise = 0.06f;

        /// <summary>Кадр катсцени — повтор вибуху.</summary>
        public static bool IsReplay(ScenarioFrame f, ScenarioConfig c) =>
            f.Phase == ScenarioPhase.Cutscene && c.ReplayShot >= 0 && f.Shot == c.ReplayShot
            && c.ShotDurations != null && c.ReplayShot < c.ShotDurations.Length;

        /// <summary>Прогрес польоту шахеда для показу 0..1; −1 — шахеда не видно.</summary>
        public static float DroneProgress(ScenarioFrame f, ScenarioConfig c)
        {
            if (f.Phase == ScenarioPhase.Calm && f.Approaching) return f.Approach;
            if (IsReplay(f, c) && f.ShotProgress < c.ReplayLead)
                return 1f - c.ReplayFlightSpan * (1f - f.ShotProgress / c.ReplayLead);
            return -1f;
        }

        /// <summary>
        /// Секунд від вибуху, який зараз видно (справжній чи повтор у катсцені, у сповільненому часі);
        /// −1 — вибуху ще (або в повторі — ще) немає.
        /// </summary>
        public static float BlastAge(ScenarioFrame f, ScenarioConfig c, out bool replay)
        {
            replay = IsReplay(f, c);
            if (replay)
            {
                if (f.ShotProgress < c.ReplayLead) return -1f;
                return (f.ShotProgress - c.ReplayLead) * c.ShotDurations[c.ReplayShot] * c.ReplaySpeed;
            }
            return f.Exploded ? f.SinceExplosion : -1f;
        }

        /// <summary>Яскравість спалаху 0..1: швидке наростання, потім кубічне згасання до нуля за <paramref name="duration"/> с.</summary>
        public static float FlashEnvelope(float age, float duration)
        {
            if (age < 0f || age >= duration) return 0f;
            float rise = Mathf.Clamp01(age / FlashRise);
            float x = 1f - age / duration;
            return rise * x * x * x;
        }

        /// <summary>Сила відтінку вулиці 0..1: квадратичне згасання до нуля за <paramref name="duration"/> с.</summary>
        public static float TintEnvelope(float age, float duration)
        {
            if (age < 0f || age >= duration) return 0f;
            float x = 1f - age / duration;
            return Mathf.Clamp01(age / FlashRise) * x * x;
        }

        /// <summary>Білий спалах на екрані 0..1 (дуже короткий).</summary>
        public static float ScreenFlash(float age) => age < 0f ? 0f : Mathf.Exp(-age * 6f);

        /// <summary>Гучність гудіння шахеда на прогресі підльоту.</summary>
        public static float BuzzVolume(float progress, ScenarioConfig c) =>
            Mathf.Lerp(c.BuzzVolumeStart, c.BuzzVolumeEnd, Mathf.Pow(Mathf.Clamp01(progress), c.BuzzVolumePower));
    }
}
