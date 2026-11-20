using UnityEngine;

namespace FireDemo.Avatar
{
    /// <summary>
    /// Чиста логіка процедурної анімації: фаза кроків, зсуви кінцівок, нахил, пружини.
    /// Боки: −1 — ліва кінцівка, +1 — права. Зсуви — у локальних осях гравця (+Z уперед).
    /// </summary>
    public static class AvatarRules
    {
        const float TwoPi = Mathf.PI * 2f;

        /// <summary>Просунути фазу кроків на пройдений шлях. Повний цикл (2π) — <paramref name="stride"/> метрів.</summary>
        public static float AdvancePhase(float phase, float distance, float stride)
        {
            if (stride <= 0f) return phase;
            phase += distance / stride * TwoPi;
            phase %= TwoPi;
            return phase < 0f ? phase + TwoPi : phase;
        }

        /// <summary>Розмах кроків 0..1 за швидкістю.</summary>
        public static float SwingAmount(float speed, float fullSpeed) =>
            fullSpeed > 0f ? Mathf.Clamp01(speed / fullSpeed) : 0f;

        /// <summary>Фаза кінцівки: права — у протифазі до лівої.</summary>
        static float SidePhase(float phase, int side) => side > 0 ? phase + Mathf.PI : phase;

        /// <summary>Зсув чобота від спокою: вперед-назад по синусу, піднімається лише в русі вперед.</summary>
        public static Vector3 FootOffset(float phase, int side, float swing, float stride, float lift)
        {
            float p = SidePhase(phase, side);
            return new Vector3(0f, Mathf.Max(0f, Mathf.Cos(p)) * lift * swing, Mathf.Sin(p) * stride * swing);
        }

        /// <summary>Зсув рукавиці: у протифазі до чобота свого боку, трохи піднімається на розмаху вперед.</summary>
        public static Vector3 HandOffset(float phase, int side, float swing, float amount)
        {
            float forward = -Mathf.Sin(SidePhase(phase, side)) * amount * swing;
            return new Vector3(0f, Mathf.Max(0f, forward) * 0.4f, forward);
        }

        /// <summary>Підстрибування тіла: по одному на кожен крок (sin² — без зламу кривої).</summary>
        public static float BodyBob(float phase, float swing, float amount)
        {
            float s = Mathf.Sin(phase);
            return s * s * amount * swing;
        }

        /// <summary>
        /// Нахил тіла за локальною швидкістю: x — уперед (pitch, °), y — убік (roll, °, додатний — вправо).
        /// </summary>
        public static Vector2 Lean(Vector3 localVelocity, float perSpeed, float max) => new(
            Mathf.Clamp(localVelocity.z * perSpeed, -max, max),
            Mathf.Clamp(localVelocity.x * perSpeed, -max, max));

        /// <summary>Зсув кінцівки в повітрі: руки вгору, ноги підібгані; у падінні — махає.</summary>
        public static Vector3 AirOffset(bool isHand, int side, float verticalSpeed, float time, float flailFrequency, float flailAmount)
        {
            var offset = isHand ? new Vector3(0f, 0.3f, 0.05f) : new Vector3(0f, 0.12f, -0.04f);
            if (verticalSpeed < 0f)
            {
                float fall = Mathf.Clamp01(-verticalSpeed / 6f);
                float p = time * flailFrequency + (side > 0 ? Mathf.PI : 0f) + (isHand ? Mathf.PI * 0.5f : 0f);
                offset += new Vector3(0f, Mathf.Sin(p), Mathf.Cos(p)) * (flailAmount * fall);
            }
            return offset;
        }

        /// <summary>
        /// Крок затухаючої пружини до цілі (напівнеявний Ейлер, підкроки ≤ 1/120 с — стабільно на низькому FPS).
        /// <paramref name="extraAcceleration"/> — напр. гравітація для кінцівок у нокдауні.
        /// </summary>
        public static void Spring(ref Vector3 position, ref Vector3 velocity, Vector3 target,
            float stiffness, float damping, Vector3 extraAcceleration, float dt)
        {
            if (dt <= 0f) return;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 12);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                var acceleration = (target - position) * stiffness - velocity * damping + extraAcceleration;
                velocity += acceleration * h;
                position += velocity * h;
            }
        }

        /// <summary>Не дати кінцівці відстати від цілі далі за <paramref name="maxLag"/> (телепорт, ривок).</summary>
        public static Vector3 LimitLag(Vector3 position, Vector3 target, float maxLag)
        {
            var offset = position - target;
            return offset.sqrMagnitude > maxLag * maxLag ? target + offset.normalized * maxLag : position;
        }

        /// <summary>Частка тривалості <see cref="ReachWeight"/>, за яку рука доходить до цілі.</summary>
        public const float ReachRiseShare = 0.3f;

        /// <summary>Наскільки рука вже дійшла до цілі: 0 → 1 за першу частку, далі 1 (і поза рухом — 1).</summary>
        public static float ReachRise(float t) =>
            t >= ReachRiseShare || float.IsNaN(t) ? 1f : t <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, t / ReachRiseShare);

        /// <summary>
        /// Вага руки, що тягнеться до цілі (E): швидко вперед (перша третина), коротко тримає, плавно назад.
        /// <paramref name="t"/> — частка тривалості 0..1; поза цим — 0.
        /// </summary>
        public static float ReachWeight(float t)
        {
            if (t <= 0f || t >= 1f) return 0f;
            const float reach = ReachRiseShare, hold = 0.5f;
            if (t < reach) return Mathf.SmoothStep(0f, 1f, t / reach);
            if (t < hold) return 1f;
            return Mathf.SmoothStep(1f, 0f, (t - hold) / (1f - hold));
        }

        /// <summary>Наблизити ціль руки на <paramref name="maxDistance"/> від плеча, якщо вона далі.</summary>
        public static Vector3 ClampReach(Vector3 shoulder, Vector3 point, float maxDistance)
        {
            var offset = point - shoulder;
            return offset.sqrMagnitude > maxDistance * maxDistance ? shoulder + offset.normalized * maxDistance : point;
        }

        /// <summary>Наблизити значення до цілі експоненційно зі швидкістю <paramref name="rate"/> (1/с).</summary>
        public static float Approach(float value, float target, float rate, float dt) =>
            Mathf.Lerp(value, target, 1f - Mathf.Exp(-rate * dt));
    }
}
