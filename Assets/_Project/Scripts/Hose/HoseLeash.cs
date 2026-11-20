using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Математика рукава: обмеження довжиною (по горизонталі від точки підключення)
    /// і точки лінії рукава для <c>LineRenderer</c>.
    /// </summary>
    public static class HoseLeash
    {
        /// <summary>
        /// Обрізає горизонтальний зсув так, щоб позиція не вийшла далі <paramref name="length"/>
        /// від <paramref name="anchor"/>. Якщо гравець уже далі (напр. відкинуло) — далі не пускає,
        /// але назад іти можна. Вертикаль не змінюється.
        /// </summary>
        public static Vector3 ConstrainDelta(Vector3 anchor, float length, Vector3 position, Vector3 delta)
        {
            var next = position + delta;
            var offset = Flat(next - anchor);
            float distance = offset.magnitude;
            if (distance <= length) return delta;

            float allowed = Mathf.Max(length, Flat(position - anchor).magnitude);
            if (distance <= allowed) return delta;

            var clamped = Flat(anchor) + offset / distance * allowed;
            return new Vector3(clamped.x - position.x, delta.y, clamped.z - position.z);
        }

        /// <summary>
        /// Швидкість тіла на рукаві: якщо тіло далі за довжину, прибирає складову «від точки»
        /// (по горизонталі). Інакше — без змін.
        /// </summary>
        public static Vector3 ConstrainVelocity(Vector3 anchor, float length, Vector3 position, Vector3 velocity)
        {
            var offset = Flat(position - anchor);
            float distance = offset.magnitude;
            if (distance <= length || distance < 1e-5f) return velocity;
            var outward = offset / distance;
            float away = Vector3.Dot(velocity, outward);
            return away > 0f ? velocity - outward * away : velocity;
        }

        /// <summary>
        /// Точки рукава від a до b: провисає параболою пропорційно вільній довжині, але не нижче
        /// <paramref name="groundY"/> — решта лежить на землі. Кінці точні.
        /// </summary>
        public static void FillPath(Vector3 a, Vector3 b, float length, float groundY, Vector3[] points)
        {
            int n = points.Length;
            float slack = Mathf.Max(0f, length - Vector3.Distance(a, b));
            float sag = Mathf.Min(slack * 0.5f, 3f);
            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 0f;
                var p = Vector3.Lerp(a, b, t);
                if (i > 0 && i < n - 1) p.y = Mathf.Max(groundY, p.y - sag * 4f * t * (1f - t));
                points[i] = p;
            }
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
