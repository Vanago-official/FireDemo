using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>
    /// Ламана блискавки між двома точками (midpoint displacement): кожен поділ зсуває середину відрізка
    /// вбік на випадкову відстань, що зменшується вдвічі з кожним рівнем. Чиста логіка — і для дуг
    /// на тілі (3D), і для блискавок на екрані (z = 0).
    /// </summary>
    public static class LightningPath
    {
        /// <summary>
        /// Точки блискавки від <paramref name="from"/> до <paramref name="to"/> у <paramref name="points"/> (очищується).
        /// Точок буде 2^<paramref name="levels"/> + 1. <paramref name="jitter"/> — максимальний зсув середини
        /// як частка довжини. <paramref name="plane"/> — нормаль площини зсуву (Vector3.zero — будь-який напрям ⟂ відрізку).
        /// </summary>
        public static void Build(List<Vector3> points, Vector3 from, Vector3 to, int levels, float jitter,
            System.Random random, Vector3 plane = default)
        {
            points.Clear();
            levels = Mathf.Clamp(levels, 0, 8);
            int count = (1 << levels) + 1;
            for (int i = 0; i < count; i++) points.Add(Vector3.zero);
            points[0] = from;
            points[count - 1] = to;

            float offset = Vector3.Distance(from, to) * jitter;
            for (int step = count - 1; step > 1; step /= 2)
            {
                for (int i = 0; i + step < count; i += step)
                {
                    var a = points[i];
                    var b = points[i + step];
                    var mid = (a + b) * 0.5f;
                    var side = Side(b - a, plane, random);
                    points[i + step / 2] = mid + side * (Signed(random) * offset);
                }
                offset *= 0.5f;
            }
        }

        /// <summary>Одиничний напрям, перпендикулярний <paramref name="dir"/> (у площині з нормаллю <paramref name="plane"/>, якщо задана).</summary>
        static Vector3 Side(Vector3 dir, Vector3 plane, System.Random random)
        {
            if (dir.sqrMagnitude < 1e-8f) return Vector3.zero;
            if (plane.sqrMagnitude > 1e-8f) return Vector3.Cross(plane, dir).normalized;
            var any = new Vector3(Signed(random), Signed(random), Signed(random));
            var side = Vector3.Cross(dir, any);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(dir, Vector3.right);
            return side.normalized;
        }

        static float Signed(System.Random random) => (float)random.NextDouble() * 2f - 1f;
    }
}
