using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Траєкторія шахеда до вікна вибуху: кубічна крива Безьє в площині «назовні від вікна / вгору»,
    /// пройдена рівномірно за довжиною дуги з розгоном наприкінці (пікірування). Чиста логіка.
    /// </summary>
    public sealed class ShahedFlight
    {
        const int Samples = 96;

        readonly Vector3 _p0, _p1, _p2, _p3;
        readonly float[] _distances = new float[Samples + 1];
        readonly float _acceleration;

        /// <summary>Довжина траєкторії, м.</summary>
        public float Length { get; }
        public Vector3 Start => _p0;
        public Vector3 End => _p3;

        /// <param name="target">Точка вибуху (перед вікном).</param>
        /// <param name="outward">Напрямок назовні від стіни (вертикальна складова відкидається).</param>
        /// <param name="start">Старт: (м назовні, м угору) відносно цілі.</param>
        /// <param name="controlA">Перша контрольна точка.</param>
        /// <param name="controlB">Друга контрольна точка.</param>
        /// <param name="endDepth">Наскільки за ціль (усередину будинку) закінчується політ, м.</param>
        /// <param name="acceleration">1 — рівна швидкість, більше — розгін під кінець.</param>
        public ShahedFlight(Vector3 target, Vector3 outward, Vector2 start, Vector2 controlA, Vector2 controlB,
            float endDepth, float acceleration)
        {
            outward.y = 0f;
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.forward;
            Vector3 At(Vector2 p) => target + outward * p.x + Vector3.up * p.y;
            _p0 = At(start);
            _p1 = At(controlA);
            _p2 = At(controlB);
            _p3 = target - outward * Mathf.Max(0f, endDepth);
            _acceleration = Mathf.Max(1f, acceleration);

            var previous = _p0;
            for (int i = 1; i <= Samples; i++)
            {
                var point = Bezier((float)i / Samples);
                _distances[i] = _distances[i - 1] + Vector3.Distance(previous, point);
                previous = point;
            }
            Length = _distances[Samples];
        }

        public static ShahedFlight FromConfig(Vector3 target, Vector3 outward, ScenarioConfig c) =>
            new(target, outward, c.FlightStart, c.FlightControlA, c.FlightControlB, c.FlightEndDepth, c.FlightAcceleration);

        /// <summary>Позиція на прогресі підльоту 0..1.</summary>
        public Vector3 Evaluate(float progress) => Bezier(ParamAt(DistanceAt(progress)));

        /// <summary>Напрямок польоту (одиничний) на прогресі 0..1.</summary>
        public Vector3 Direction(float progress)
        {
            var d = Derivative(ParamAt(DistanceAt(progress)));
            return d.sqrMagnitude > 1e-8f ? d.normalized : (_p3 - _p0).normalized;
        }

        /// <summary>Пройдена відстань на прогресі 0..1 (з розгоном).</summary>
        public float DistanceAt(float progress) => Length * Mathf.Pow(Mathf.Clamp01(progress), _acceleration);

        // Параметр кривої за довжиною дуги: лінійна інтерполяція таблиці.
        float ParamAt(float distance)
        {
            if (distance <= 0f) return 0f;
            if (distance >= Length) return 1f;
            int lo = 0, hi = Samples;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (_distances[mid] < distance) lo = mid;
                else hi = mid;
            }
            float span = _distances[hi] - _distances[lo];
            float k = span > 1e-6f ? (distance - _distances[lo]) / span : 0f;
            return (lo + k) / Samples;
        }

        Vector3 Bezier(float t)
        {
            float u = 1f - t;
            return u * u * u * _p0 + 3f * u * u * t * _p1 + 3f * u * t * t * _p2 + t * t * t * _p3;
        }

        Vector3 Derivative(float t)
        {
            float u = 1f - t;
            return 3f * u * u * (_p1 - _p0) + 6f * u * t * (_p2 - _p1) + 3f * t * t * (_p3 - _p2);
        }
    }
}
