using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Траєкторія балістичної ракети: квадратична крива Безьє з висоти кількох сотень метрів круто вниз у будинок,
    /// з розгоном до кінця. Рамка точки влучання: x — уздовж фасаду, y — угору, z — назовні від стіни. Чиста логіка.
    /// </summary>
    public sealed class MissileFlight
    {
        readonly Vector3 _p0, _p1, _p2;
        readonly float _acceleration;

        public Vector3 Start => _p0;
        public Vector3 End => _p2;

        /// <param name="target">Точка влучання (на фасаді).</param>
        /// <param name="outward">Назовні від стіни (вертикальна складова відкидається).</param>
        /// <param name="start">Старт у рамці влучання (уздовж фасаду, угору, назовні), м.</param>
        /// <param name="control">Контрольна точка кривої в тій самій рамці, м.</param>
        /// <param name="endDepth">Наскільки за ціль (усередину будинку) закінчується політ, м.</param>
        /// <param name="acceleration">1 — рівна швидкість, більше — розгін під кінець.</param>
        public MissileFlight(Vector3 target, Vector3 outward, Vector3 start, Vector3 control, float endDepth, float acceleration)
        {
            outward.y = 0f;
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, outward).normalized;
            Vector3 At(Vector3 p) => target + side * p.x + Vector3.up * p.y + outward * p.z;
            _p0 = At(start);
            _p1 = At(control);
            // Кінець — усередині будинку і трохи нижче (ракета йде круто вниз).
            var dir = (target - _p1).normalized;
            _p2 = target + dir * Mathf.Max(0f, endDepth);
            _acceleration = Mathf.Max(1f, acceleration);
        }

        public static MissileFlight FromConfig(Vector3 target, Vector3 outward, ScenarioConfig c) =>
            new(target, outward, c.MissileStart, c.MissileControl, c.MissileEndDepth, c.MissileAcceleration);

        /// <summary>Параметр кривої за прогресом польоту (розгін).</summary>
        float Param(float progress) => Mathf.Pow(Mathf.Clamp01(progress), _acceleration);

        public Vector3 Evaluate(float progress)
        {
            float t = Param(progress);
            float u = 1f - t;
            return u * u * _p0 + 2f * u * t * _p1 + t * t * _p2;
        }

        /// <summary>Напрямок польоту (дотична), нормований.</summary>
        public Vector3 Direction(float progress)
        {
            float t = Param(progress);
            var d = 2f * (1f - t) * (_p1 - _p0) + 2f * t * (_p2 - _p1);
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.down;
        }
    }
}
