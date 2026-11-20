using FireDemo.Fire;
using UnityEngine;

namespace FireDemo.Health
{
    /// <summary>
    /// Чиста логіка «гравець горить»: що його гасить, чи влучив струмінь, шкода й шанс розносу вогню.
    /// </summary>
    public static class BurnRules
    {
        /// <summary>Чи гасить агент гравця, що горить. Пісок — ні.</summary>
        public static bool Extinguishes(CoolingAgent agent) => agent != CoolingAgent.Sand;

        /// <summary>
        /// Чи влучив агент (відрізок <paramref name="from"/> → <paramref name="to"/> з радіусом дії
        /// <paramref name="radius"/>) у тіло-капсулу гравця (ноги в <paramref name="feet"/>).
        /// </summary>
        public static bool HitsBody(Vector3 feet, float height, float bodyRadius, Vector3 from, Vector3 to, float radius)
        {
            var bottom = feet + Vector3.up * bodyRadius;
            var top = feet + Vector3.up * Mathf.Max(bodyRadius, height - bodyRadius);
            return SegmentDistance(bottom, top, from, to) <= radius + bodyRadius;
        }

        /// <summary>
        /// Шкода за крок: у самому вогні — як від вогню, поза ним — від горіння.
        /// </summary>
        public static float Damage(bool inFire, float fireDamage, float burnPerSecond, float dt) =>
            inFire ? fireDamage : burnPerSecond * dt;

        /// <summary>Імовірність хоч однієї події за <paramref name="dt"/> с при частоті <paramref name="perSecond"/>.</summary>
        public static float ChanceInStep(float perSecond, float dt) =>
            perSecond <= 0f || dt <= 0f ? 0f : 1f - Mathf.Exp(-perSecond * dt);

        /// <summary>Найменша відстань між відрізками p1–q1 і p2–q2 (відрізок нульової довжини — точка).</summary>
        public static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            const float eps = 1e-8f;
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= eps && e <= eps) return r.magnitude;
            if (a <= eps)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > eps ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }
            return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
        }
    }
}
