using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Core
{
    /// <summary>Як прогрес кадру переходить у рух камери.</summary>
    public enum CinematicEase : byte
    {
        /// <summary>Плавний старт і плавна зупинка.</summary>
        InOut,
        Linear,
        /// <summary>Розгін: повільно на початку.</summary>
        In,
        /// <summary>Гальмування: швидко на початку.</summary>
        Out,
    }

    /// <summary>
    /// Чиста математика кінокамери: згладжування, плавна крива через точки (Catmull-Rom зі швидкістю за довжиною
    /// хорд — камера не «стрибає» на коротких відрізках), «ручна камера» (повільний шум кутів).
    /// </summary>
    public static class CinematicMath
    {
        public static float Ease(CinematicEase ease, float x)
        {
            x = Mathf.Clamp01(x);
            switch (ease)
            {
                case CinematicEase.Linear: return x;
                case CinematicEase.In: return x * x * x;
                case CinematicEase.Out:
                    float inv = 1f - x;
                    return 1f - inv * inv * inv;
                default: return x * x * (3f - 2f * x);
            }
        }

        /// <summary>
        /// Точка на плавній кривій через <paramref name="points"/> при <paramref name="t"/> 0..1. Крива проходить
        /// через усі точки; t ділиться між відрізками пропорційно їхній довжині. Одна точка — вона ж; дві — пряма.
        /// </summary>
        public static Vector3 Path(IReadOnlyList<Vector3> points, float t)
        {
            int n = points.Count;
            if (n == 0) return Vector3.zero;
            if (n == 1) return points[0];
            t = Mathf.Clamp01(t);
            if (n == 2) return Vector3.Lerp(points[0], points[1], t);

            float total = 0f;
            for (int i = 0; i < n - 1; i++) total += Vector3.Distance(points[i], points[i + 1]);
            if (total < 1e-5f) return points[0];

            float s = t * total, acc = 0f;
            for (int i = 0; i < n - 1; i++)
            {
                float length = Vector3.Distance(points[i], points[i + 1]);
                if (s > acc + length && i < n - 2)
                {
                    acc += length;
                    continue;
                }
                float u = length > 1e-5f ? Mathf.Clamp01((s - acc) / length) : 0f;
                var p1 = points[i];
                var p2 = points[i + 1];
                // На краях — віддзеркалена точка: крива починається й закінчується в крайніх точках без петлі.
                var p0 = i > 0 ? points[i - 1] : 2f * p1 - p2;
                var p3 = i + 2 < n ? points[i + 2] : 2f * p2 - p1;
                return CatmullRom(p0, p1, p2, p3, u);
            }
            return points[n - 1];
        }

        public static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u)
        {
            float u2 = u * u, u3 = u2 * u;
            return 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u2 + (3f * p1 - p0 - 3f * p2 + p3) * u3);
        }

        /// <summary>
        /// «Ручна камера»: кути (pitch, yaw, roll) у градусах, повільний шум у межах ±<paramref name="amplitude"/>.
        /// Детерміновано за часом — на всіх машинах однаково при однаковому часі.
        /// </summary>
        public static Vector3 Handheld(float time, float amplitude, float frequency = 0.6f)
        {
            if (amplitude <= 0f) return Vector3.zero;
            float t = time * frequency;
            float Noise(float offset) => (Mathf.PerlinNoise(t, offset) - 0.5f) * 2f * amplitude;
            return new Vector3(Noise(1.7f), Noise(9.3f), Noise(23.1f) * 0.5f);
        }

        /// <summary>Згасання «дзвоном»: 1 у мить <paramref name="age"/> = 0, плавно до 0 за <paramref name="duration"/>.</summary>
        public static float Decay(float age, float duration)
        {
            if (age < 0f || duration <= 0f || age >= duration) return 0f;
            float k = 1f - age / duration;
            return k * k;
        }
    }
}
