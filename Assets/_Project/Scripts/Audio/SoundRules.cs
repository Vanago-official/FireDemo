using System;

namespace FireDemo.Audio
{
    /// <summary>Чиста логіка звуку: вибір варіанту, затухання з відстанню, кулдаун, витіснення голосів.</summary>
    public static class SoundRules
    {
        /// <summary>
        /// Випадковий варіант кліпу без повтору попереднього. random01 — у [0, 1).
        /// Для одного кліпу завжди 0; для порожнього списку — -1.
        /// </summary>
        public static int PickVariant(int count, int previous, float random01)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            random01 = Math.Clamp(random01, 0f, 0.99999f);
            if (previous < 0 || previous >= count) return (int)(random01 * count);
            // Обираємо серед count-1 інших і пропускаємо попередній.
            int pick = (int)(random01 * (count - 1));
            return pick >= previous ? pick + 1 : pick;
        }

        /// <summary>
        /// Крива затухання за відносною відстанню x = distance / maxDistance: швидко падає поблизу
        /// (як у природі), але плавно доходить до нуля на maxDistance, без обриву.
        /// </summary>
        public static float Rolloff(float x)
        {
            if (x <= 0f) return 1f;
            if (x >= 1f) return 0f;
            return (1f - x) / (1f + 8f * x);
        }

        /// <summary>Наскільки звук чутно слухачу (0..1): гучність × затухання. 2D-звук не затухає.</summary>
        public static float Audibility(float volume, float distance, float maxDistance, float spatial)
        {
            if (maxDistance <= 0f) return volume;
            float roll = Rolloff(distance / maxDistance);
            return volume * (1f - spatial + spatial * roll);
        }

        /// <summary>Чи вийшов кулдаун звуку (now — поточний час, lastPlayed — коли грав востаннє).</summary>
        public static bool CooldownPassed(float now, float lastPlayed, float cooldown) =>
            float.IsNegativeInfinity(lastPlayed) || now - lastPlayed >= cooldown;

        /// <summary>
        /// Котрий голос узяти під новий звук. busy[i] — голос грає; priority[i] (0 — найважливіший)
        /// і audibility[i] — звуку, що там грає. Спершу вільний; інакше — найменш важливий, а серед рівних —
        /// найтихіший, якщо новий не менш важливий і не тихіший за нього. -1 — новий звук пропускаємо.
        /// </summary>
        public static int ChooseVoice(bool[] busy, int[] priority, float[] audibility, int newPriority, float newAudibility)
        {
            int victim = -1;
            for (int i = 0; i < busy.Length; i++)
            {
                if (!busy[i]) return i;
                if (victim < 0 || priority[i] > priority[victim] ||
                    (priority[i] == priority[victim] && audibility[i] < audibility[victim]))
                    victim = i;
            }
            if (victim < 0) return -1;
            if (newPriority < priority[victim]) return victim;
            if (newPriority == priority[victim] && newAudibility > audibility[victim]) return victim;
            return -1;
        }

        /// <summary>Плавно наблизити current до target зі швидкістю rate (частка різниці за секунду).</summary>
        public static float Approach(float current, float target, float rate, float dt)
        {
            float k = 1f - MathF.Exp(-rate * dt);
            float next = current + (target - current) * k;
            return MathF.Abs(next - target) < 0.001f ? target : next;
        }
    }
}
