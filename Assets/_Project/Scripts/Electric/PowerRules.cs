using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>Правила живлення будинку: поверх точки, розетка приладу, відстань до проводки. Чиста логіка.</summary>
    public static class PowerRules
    {
        /// <summary>
        /// Поверх, на якому точка: найвищий поверх, чия підлога не вище за точку (з допуском), або -1 (нижче за перший).
        /// <paramref name="floorBases"/> — висоти підлог за зростанням.
        /// </summary>
        public static int FloorAt(float[] floorBases, float y, float tolerance = 0.3f)
        {
            int floor = -1;
            for (int i = 0; i < floorBases.Length; i++)
            {
                if (floorBases[i] - tolerance <= y) floor = i;
            }
            return floor;
        }

        /// <summary>Прилад у розетці, поки його не відтягли далі за <paramref name="range"/> від місця (по горизонталі).</summary>
        public static bool IsPlugged(Vector3 home, Vector3 position, float range)
        {
            var d = position - home;
            d.y = 0f;
            return d.sqrMagnitude <= range * range && Mathf.Abs(position.y - home.y) < 2f;
        }

        /// <summary>Горизонтальна відстань від точки до відрізка; <paramref name="t"/> — параметр найближчої точки (0..1).</summary>
        public static float DistanceXZ(Vector3 point, Vector3 a, Vector3 b, out float t)
        {
            var p = new Vector2(point.x, point.z);
            var a2 = new Vector2(a.x, a.z);
            var ab = new Vector2(b.x, b.z) - a2;
            float lengthSqr = ab.sqrMagnitude;
            t = lengthSqr < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a2, ab) / lengthSqr);
            return Vector2.Distance(p, a2 + ab * t);
        }

        /// <summary>
        /// Куди перескакує вогонь уздовж проводки: на <paramref name="distance"/> від точки <paramref name="t"/>
        /// у бік довшого залишку відрізка (щоб не впертися в кінець).
        /// </summary>
        public static Vector3 SpreadPoint(Vector3 a, Vector3 b, float t, float distance)
        {
            float length = Vector3.Distance(a, b);
            if (length < 1e-4f) return a;
            float step = distance / length;
            float next = t <= 0.5f ? t + step : t - step;
            return Vector3.Lerp(a, b, Mathf.Clamp01(next));
        }
    }
}
