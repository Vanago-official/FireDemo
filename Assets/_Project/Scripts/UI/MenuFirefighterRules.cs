using UnityEngine;

namespace FireDemo.UI
{
    /// <summary>Поза пожежника в меню в момент часу.</summary>
    public struct SmokingPose
    {
        /// <summary>0 — рука внизу, 1 — цигарка біля рота.</summary>
        public float HandToMouth;
        /// <summary>Сила затяжки 0..1 — розжарює вогник.</summary>
        public float Drag;
        /// <summary>Сила видиху 0..1 (спадає до кінця видиху); 0 — диму з рота немає.</summary>
        public float Exhale;
        /// <summary>Поворот голови вбік, градуси.</summary>
        public float HeadYaw;
        /// <summary>Підйом носка чобота, м.</summary>
        public float FootTap;
        /// <summary>Фаза дихання -1..1.</summary>
        public float Breath;
    }

    /// <summary>
    /// Цикл анімації пожежника в меню: рука з цигаркою до рота → затяжка → рука вниз → видих диму →
    /// пауза, у якій він через цикл то озирається, то постукує чоботом. Чиста логіка, без Unity-об'єктів сцени.
    /// </summary>
    public static class MenuFirefighterRules
    {
        public static SmokingPose Evaluate(float time, MenuFirefighterConfig c)
        {
            float period = Mathf.Max(1f, c.CyclePeriod);
            int cycle = Mathf.FloorToInt(time / period);
            float u = time - cycle * period;

            float dragStart = c.RaiseStart + c.RaiseDuration;
            float lowerStart = dragStart + c.DragDuration;
            float exhaleStart = lowerStart + c.LowerDuration * 0.5f;

            float raise = Smooth((u - c.RaiseStart) / c.RaiseDuration);
            float lower = Smooth((u - lowerStart) / c.LowerDuration);

            var pose = new SmokingPose
            {
                HandToMouth = raise * (1f - lower),
                Drag = Bump((u - dragStart) / c.DragDuration),
                Breath = Mathf.Sin(2f * Mathf.PI * time / Mathf.Max(0.5f, c.BreathPeriod)),
            };

            float exhale = (u - exhaleStart) / c.ExhaleDuration;
            if (exhale >= 0f && exhale < 1f) pose.Exhale = 1f - exhale;

            float idle = (u - c.IdleStart) / c.IdleDuration;
            if (idle >= 0f && idle < 1f)
            {
                // Непарні цикли — озирається (праворуч, потім ліворуч), парні — постукує чоботом.
                if ((cycle & 1) == 1) pose.HeadYaw = c.LookAngle * Mathf.Sin(2f * Mathf.PI * idle);
                else pose.FootTap = c.TapLift * Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * c.TapFrequency * idle * c.IdleDuration));
            }
            return pose;
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        // 0 → 1 → 0 на відрізку [0, 1], поза ним — 0.
        static float Bump(float x) => x <= 0f || x >= 1f ? 0f : Mathf.Sin(Mathf.PI * x);
    }
}
