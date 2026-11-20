using FireDemo.Extinguish;
using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>Чиста логіка розриву гідранта: шанс і зони гейзера / струменя патрубка.</summary>
    public static class HydrantBurst
    {
        /// <summary>
        /// Чи стався розрив за <paramref name="dt"/> с при шансі <paramref name="chancePerSecond"/> за секунду
        /// (не залежить від частоти тіків). <paramref name="random01"/> — випадкове 0..1.
        /// </summary>
        public static bool Roll(float chancePerSecond, float dt, float random01)
        {
            float p = Mathf.Clamp01(chancePerSecond);
            if (p <= 0f || dt <= 0f) return false;
            return random01 < 1f - Mathf.Pow(1f - p, dt);
        }

        /// <summary>Чи точка у стовпі гейзера: циліндр радіуса <paramref name="radius"/> від основи вгору.</summary>
        public static bool InColumn(Vector3 baseCenter, float radius, float height, Vector3 point)
        {
            float dy = point.y - baseCenter.y;
            if (dy < -0.5f || dy > height) return false;
            float dx = point.x - baseCenter.x, dz = point.z - baseCenter.z;
            return dx * dx + dz * dz <= radius * radius;
        }

        /// <summary>Чи точка у струмені: ближче за <paramref name="radius"/> до відрізка довжини <paramref name="length"/>.</summary>
        public static bool InJet(Vector3 origin, Vector3 direction, float length, float radius, Vector3 point)
        {
            if (length <= 0f || direction.sqrMagnitude < 1e-6f) return false;
            var end = origin + direction.normalized * length;
            return SprayMath.PassesNear(origin, end, point, radius, out _, out _);
        }

        /// <summary>Поштовх від точки <paramref name="from"/> до <paramref name="target"/> по горизонталі + вгору.</summary>
        public static Vector3 AwayImpulse(Vector3 from, Vector3 target, float up, float strength)
        {
            var away = target - from;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            return (away + Vector3.up * up).normalized * strength;
        }
    }
}
