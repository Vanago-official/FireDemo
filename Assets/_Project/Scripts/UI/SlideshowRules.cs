using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>
    /// Слайдшоу (чиста логіка): кожен слайд стоїть <c>hold</c> с, потім <c>fade</c> с плавно переходить у наступний.
    /// Час — ззовні; результат однаковий для однакового часу.
    /// </summary>
    public static class SlideshowRules
    {
        public readonly struct Frame
        {
            /// <summary>Поточний (нижній) слайд.</summary>
            public readonly int Current;
            /// <summary>Наступний (верхній, проявляється).</summary>
            public readonly int Next;
            /// <summary>Непрозорість наступного 0..1 (згладжена).</summary>
            public readonly float Blend;
            /// <summary>Прогрес «наїзду» поточного й наступного слайда 0..1 за весь час їхнього показу.</summary>
            public readonly float CurrentMotion, NextMotion;

            public Frame(int current, int next, float blend, float currentMotion, float nextMotion)
            {
                Current = current;
                Next = next;
                Blend = blend;
                CurrentMotion = currentMotion;
                NextMotion = nextMotion;
            }
        }

        public static Frame Evaluate(double time, int count, float hold, float fade)
        {
            if (count <= 0) return new Frame(-1, -1, 0f, 0f, 0f);
            hold = Mathf.Max(0.01f, hold);
            fade = Mathf.Max(0f, fade);
            if (count == 1)
            {
                float m = (float)(time % (hold + fade) / (hold + fade));
                return new Frame(0, 0, 0f, m, m);
            }
            double period = hold + fade;
            if (time < 0) time = 0;
            long step = (long)(time / period);
            float inStep = (float)(time - step * period);
            int current = (int)(step % count);
            int next = (current + 1) % count;
            float blend = inStep <= hold || fade <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, (inStep - hold) / fade);
            // Слайд видно fade (поява) + hold + fade (зникнення) — рух іде весь цей час.
            float life = hold + 2f * fade;
            float currentMotion = Mathf.Clamp01((fade + inStep) / life);
            float nextMotion = Mathf.Clamp01((inStep - hold) / life);
            return new Frame(current, next, blend, currentMotion, nextMotion);
        }
    }
}
