using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Як розрізати зламану коробку (двері, дошку, ящик) на уламки-дошки. Чиста логіка.
    /// Ріже вздовж найдовшої осі на рівні частини; найтонший бік уламка — не товщий за maxThickness.
    /// </summary>
    public static class FragmentSlicer
    {
        /// <summary>
        /// Розмір уламка (у метрах) і центри уламків у нормованих локальних координатах коробки
        /// (-0.5..0.5 по кожній осі; для <c>Transform.TransformPoint</c> коробки-куба з масштабом = розмір).
        /// </summary>
        public static Vector3 Slice(Vector3 size, int count, float maxThickness, Vector3[] centers)
        {
            count = Mathf.Clamp(count, 1, centers.Length);
            int longAxis = LongestAxis(size);

            var piece = size;
            piece[longAxis] = size[longAxis] / count;
            int thinAxis = ShortestAxis(piece);
            piece[thinAxis] = Mathf.Min(piece[thinAxis], Mathf.Max(0.01f, maxThickness));

            for (int i = 0; i < count; i++)
            {
                var c = Vector3.zero;
                c[longAxis] = -0.5f + (i + 0.5f) / count;
                centers[i] = c;
            }
            return piece;
        }

        /// <summary>Маса уламка: густина × об'єм, у межах [min, max].</summary>
        public static float Mass(Vector3 size, float density, float min, float max) =>
            Mathf.Clamp(Mathf.Abs(size.x * size.y * size.z) * density, min, max);

        static int LongestAxis(Vector3 v)
        {
            v = Abs(v);
            return v.x >= v.y && v.x >= v.z ? 0 : v.y >= v.z ? 1 : 2;
        }

        static int ShortestAxis(Vector3 v)
        {
            v = Abs(v);
            return v.x <= v.y && v.x <= v.z ? 0 : v.y <= v.z ? 1 : 2;
        }

        static Vector3 Abs(Vector3 v) => new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
