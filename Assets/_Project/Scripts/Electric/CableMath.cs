using UnityEngine;

namespace FireDemo.Electric
{
    /// <summary>Точки провислого кабелю між двома кінцями (парабола) — для LineRenderer.</summary>
    public static class CableMath
    {
        /// <summary>
        /// Заповнює <paramref name="points"/> точками від a до b. Провис — у середині, пропорційно
        /// «вільній» довжині: натягнутий кабель (відстань ≈ довжина) майже прямий.
        /// </summary>
        public static void Fill(Vector3 a, Vector3 b, float length, Vector3[] points)
        {
            int n = points.Length;
            float distance = Vector3.Distance(a, b);
            float slack = Mathf.Max(0f, length - distance);
            float sag = Mathf.Min(slack * 0.5f, 2f);
            for (int i = 0; i < n; i++)
            {
                float t = n > 1 ? i / (float)(n - 1) : 0f;
                var p = Vector3.Lerp(a, b, t);
                p.y -= sag * 4f * t * (1f - t);
                points[i] = p;
            }
        }
    }
}
