using UnityEngine;

namespace FireDemo.Extinguish
{
    /// <summary>Геометрія струменя: де він проходить повз вогонь.</summary>
    public static class SprayMath
    {
        /// <summary>
        /// Найближча до <paramref name="point"/> точка відрізка a → b; <paramref name="along"/> — відстань від a.
        /// </summary>
        public static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 point, out float along)
        {
            var ab = b - a;
            float length = ab.magnitude;
            if (length < 1e-5f)
            {
                along = 0f;
                return a;
            }
            var dir = ab / length;
            along = Mathf.Clamp(Vector3.Dot(point - a, dir), 0f, length);
            return a + dir * along;
        }

        /// <summary>
        /// Чи струмінь a → b проходить ближче за <paramref name="radius"/> від точки.
        /// <paramref name="along"/> — де саме (від a), <paramref name="closest"/> — точка на струмені.
        /// </summary>
        public static bool PassesNear(Vector3 a, Vector3 b, Vector3 point, float radius, out float along, out Vector3 closest)
        {
            closest = ClosestPointOnSegment(a, b, point, out along);
            return (closest - point).sqrMagnitude <= radius * radius;
        }
    }
}
