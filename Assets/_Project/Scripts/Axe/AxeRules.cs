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
        /// Кут змаху (градуси навколо локальної X) за нормованим часом 0..1 — нахил із <see cref="SwingPose"/>.
        /// Поза межами — 0.
        /// </summary>
        public static float SwingAngle(float t) => SwingPose(t).Euler.x;

        /// <summary>Частка змаху, коли лезо доходить до цілі (сервер б'є саме тоді).</summary>
        public const float StrikeMoment = 0.58f;
        const float WindUpEnd = 0.38f, HoldEnd = 0.46f;
        static readonly Vector3 WindUpOffset = new(0.03f, 0.14f, -0.14f);
        static readonly Vector3 HoldOffset = new(0.03f, 0.15f, -0.17f);
        static readonly Vector3 StrikeOffset = new(-0.02f, -0.08f, 0.28f);
        static readonly Vector3 WindUpEuler = new(-80f, 10f, -18f);
        static readonly Vector3 HoldEuler = new(-88f, 10f, -18f);
        static readonly Vector3 StrikeEuler = new(95f, -8f, 12f);

        /// <summary>Поза руків'я при змаху: поворот (x — нахил, y — дуга вбік, z — крен) і зсув, м.</summary>
        public struct Pose
        {
            public Vector3 Euler;
            public Vector3 Offset;
        }

        /// <summary>
        /// Поза змаху за нормованим часом 0..1: замах угору-назад (сповільнюється), коротке зависання вгорі,
        /// різкий удар униз з дугою вбік і ривком уперед (прискорюється), повернення з легким перехльостом.
        /// Безперервна; на 0 і 1 — нульова. Поза межами — нульова.
        /// </summary>
        public static Pose SwingPose(float t)
        {
            if (t <= 0f || t >= 1f) return default;
            if (t < WindUpEnd)
            {
                float k = EaseOut(t / WindUpEnd);
                return new Pose { Euler = WindUpEuler * k, Offset = WindUpOffset * k };
            }
            if (t < HoldEnd)
            {
                float k = Mathf.SmoothStep(0f, 1f, (t - WindUpEnd) / (HoldEnd - WindUpEnd));
                return new Pose { Euler = Vector3.Lerp(WindUpEuler, HoldEuler, k), Offset = Vector3.Lerp(WindUpOffset, HoldOffset, k) };
            }
            if (t < StrikeMoment)
            {
                float k = EaseIn((t - HoldEnd) / (StrikeMoment - HoldEnd));
                return new Pose { Euler = Vector3.Lerp(HoldEuler, StrikeEuler, k), Offset = Vector3.Lerp(HoldOffset, StrikeOffset, k) };
            }
            float r = ReturnCurve((t - StrikeMoment) / (1f - StrikeMoment));
            return new Pose { Euler = StrikeEuler * r, Offset = StrikeOffset * r };
        }

        /// <summary>
        /// Віддача від влучання через <paramref name="since"/> с (лезо відскакує й тремтить), за <paramref name="duration"/> с — 0.
        /// </summary>
        public static Pose RecoilPose(float since, float duration)
        {
            if (since < 0f || since >= duration || duration <= 0f) return default;
            float k = since / duration;
            float decay = (1f - k) * (1f - k);
            float wave = Mathf.Cos(since * 55f);
            return new Pose
            {
                Euler = new Vector3(-28f * decay * (0.6f + 0.4f * wave), 0f, 6f * decay * Mathf.Sin(since * 70f)),
                Offset = new Vector3(0f, 0.02f, -0.06f) * decay,
            };
        }

        /// <summary>1 → 0 з легким перехльостом за нуль (пружинка).</summary>
        static float ReturnCurve(float k)
        {
            k = Mathf.Clamp01(k);
            float ease = k * k * (3f - 2f * k);
            return (1f - ease) - 0.12f * Mathf.Sin(k * Mathf.PI) * k;
        }

        static float EaseOut(float k) => 1f - (1f - k) * (1f - k);
        static float EaseIn(float k) => k * k * k;
    }
}
