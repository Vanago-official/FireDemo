using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>Дуга вихлюпу з відра: точка в момент часу під гравітацією, вибірка точок для променів.</summary>
    public static class SplashPath
    {
        public static Vector3 PositionAt(Vector3 origin, Vector3 velocity, float gravity, float time) =>
            origin + velocity * time + Vector3.down * (0.5f * gravity * time * time);

        /// <summary>
        /// Заповнює <paramref name="points"/> точками дуги з кроком <paramref name="step"/> с до
        /// <paramref name="maxTime"/> (включно з початком). Повертає кількість точок.
        /// </summary>
        public static int Sample(Vector3 origin, Vector3 velocity, float gravity, float step, float maxTime, Vector3[] points)
        {
            if (points == null || points.Length == 0 || step <= 0f) return 0;
            int count = Mathf.Min(points.Length, Mathf.FloorToInt(maxTime / step) + 1);
            for (int i = 0; i < count; i++) points[i] = PositionAt(origin, velocity, gravity, i * step);
            return count;
        }
    }
}
