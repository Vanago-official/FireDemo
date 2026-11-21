using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>
    /// Логіка смужки HUD. Наздоганяння: при падінні заливка падає одразу, а світлий слід стоїть паузу
    /// й наздоганяє; при зростанні слід (аванс) стрибає одразу, а заливка доростає після паузи.
    /// Плюс пульс на низькому значенні й струс від шкоди. Чиста логіка.
    /// </summary>
    public static class HudBarRules
    {
        /// <summary>
        /// Рух <paramref name="current"/> до <paramref name="target"/>: стоїть <paramref name="delay"/> с від останньої
        /// зміни, далі йде зі швидкістю <paramref name="speed"/> (частка смужки за секунду), не проскакуючи ціль.
        /// </summary>
        public static float Chase(float current, float target, float sinceChange, float delay, float speed, float dt)
        {
            if (sinceChange < delay) return current;
            return Mathf.MoveTowards(current, target, speed * dt);
        }

        /// <summary>Слід (світла частина): вище за ціль — наздоганяє вниз; нижче — одразу стрибає вгору.</summary>
        public static float Ghost(float ghost, float target, float sinceChange, float delay, float speed, float dt)
            => target >= ghost ? target : Chase(ghost, target, sinceChange, delay, speed, dt);

        /// <summary>Заливка: вище за ціль — одразу падає; нижче — доростає після паузи.</summary>
        public static float Fill(float fill, float target, float sinceChange, float delay, float speed, float dt)
            => target <= fill ? target : Chase(fill, target, sinceChange, delay, speed, dt);

        /// <summary>
        /// Чи перезапускати паузу наздоганяння на цій зміні: лише якщо перед нею була тиша — не менше
        /// <paramref name="quietTime"/> с і <paramref name="quietFrames"/> кадрів без змін (окремий удар).
        /// Безперервна зміна (жар, відновлення костюма) паузу не скидає — інакше вона не скінчилася б,
        /// поки значення повзе. Кадри — щоб і на низькому FPS щокадрові зміни не здавалися «тишею».
        /// </summary>
        public static bool RestartsDelay(float sinceLastChange, int framesSinceLastChange, float quietTime, int quietFrames)
            => sinceLastChange >= quietTime && framesSinceLastChange >= quietFrames;

        /// <summary>Пульс 0..1 на низькому значенні (нижче порогу, але не нуль), інакше 0.</summary>
        public static float Pulse(float value, float threshold, float time, float frequency)
        {
            if (value <= 0f || value >= threshold) return 0f;
            float wave = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * frequency * time);
            // Що нижче значення, то сильніше.
            float strength = 1f - value / threshold;
            return wave * Mathf.Lerp(0.4f, 1f, strength);
        }

        /// <summary>Зсув струсу (px) через <paramref name="since"/> с після удару: затухаюча синусоїда, 0 після <paramref name="duration"/>.</summary>
        public static float Shake(float since, float duration, float amplitude, float frequency)
        {
            if (since < 0f || since >= duration) return 0f;
            float decay = 1f - since / duration;
            return amplitude * decay * decay * Mathf.Sin(2f * Mathf.PI * frequency * since);
        }
    }
}
