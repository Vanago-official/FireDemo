using UnityEngine;

namespace FireDemo.Jelly
{
    /// <summary>
    /// Чиста логіка желе: деформація — симетрична матриця E на затухаючій пружині; меш малюється з матрицею
    /// (I + E) навколо центру. Поштовх стискає вздовж напрямку зміни швидкості й розширює впоперек
    /// (слід E = 0 — об'єм майже зберігається), а пружина далі розгойдує стиснення ↔ розтягнення.
    /// </summary>
    public static class JellyRules
    {
        /// <summary>Найбільший крок інтегрування пружини, с (стабільність за низького FPS).</summary>
        const float MaxSubstep = 1f / 120f;

        /// <summary>
        /// Форма деформації «стиснути вздовж <paramref name="direction"/>»: +1 по осі, −½ упоперек (слід 0).
        /// Множник −a стискає вісь на a і розширює поперечні на a/2.
        /// </summary>
        public static Sym3 AxisShape(Vector3 direction)
        {
            if (direction.sqrMagnitude < 1e-8f) return default;
            var n = Sym3.Outer(direction.normalized);
            return n * 1.5f - Sym3.Identity * 0.5f;
        }

        /// <summary>
        /// Швидкість деформації (1/с), яку дає поштовх: пікова деформація ≈ <paramref name="sensitivity"/> на кожен м/с
        /// понад поріг (до <paramref name="maxDeform"/>). Пружина з частотою √k перетворює швидкість у пік як v/√k.
        /// </summary>
        public static float KickRate(float deltaSpeed, float threshold, float sensitivity, float maxDeform, float stiffness)
        {
            float excess = deltaSpeed - threshold;
            if (excess <= 0f) return 0f;
            float peak = Mathf.Min(excess * sensitivity, maxDeform);
            return peak * Mathf.Sqrt(Mathf.Max(stiffness, 1e-4f));
        }

        /// <summary>Поштовх: стискає вздовж <paramref name="deltaVelocity"/> зі швидкістю <paramref name="rate"/>.</summary>
        public static void Kick(ref Sym3 rate, Vector3 deltaVelocity, float kickRate)
        {
            if (kickRate <= 0f) return;
            rate += AxisShape(deltaVelocity) * -kickRate;
        }

        /// <summary>Крок затухаючої пружини: E'' = −k·E − c·E'. Напівнеявний Ейлер з підкроками.</summary>
        public static void Step(ref Sym3 deform, ref Sym3 rate, float stiffness, float damping, float deltaTime)
        {
            if (deltaTime <= 0f) return;
            int steps = Mathf.Clamp(Mathf.CeilToInt(deltaTime / MaxSubstep), 1, 16);
            float h = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                rate += (deform * -stiffness - rate * damping) * h;
                deform += rate * h;
            }
        }

        /// <summary>Обмежує деформацію: норма не більше <paramref name="max"/> (желе не вивертається навиворіт).</summary>
        public static Sym3 Clamp(Sym3 deform, float max)
        {
            float norm = deform.Norm;
            return norm > max && norm > 1e-6f ? deform * (max / norm) : deform;
        }

        /// <summary>Чи деформація згасла настільки, що можна малювати меш звичайно.</summary>
        public static bool IsAtRest(Sym3 deform, Sym3 rate, float epsilon) =>
            deform.Norm < epsilon && rate.Norm < epsilon * 10f;

        /// <summary>Світова матриця деформації: (I + E) навколо точки <paramref name="center"/>.</summary>
        public static Matrix4x4 DeformMatrix(Sym3 e, Vector3 center)
        {
            var m = Matrix4x4.identity;
            m.m00 = 1f + e.XX; m.m01 = e.XY; m.m02 = e.XZ;
            m.m10 = e.XY; m.m11 = 1f + e.YY; m.m12 = e.YZ;
            m.m20 = e.XZ; m.m21 = e.YZ; m.m22 = 1f + e.ZZ;
            // Центр лишається на місці: t = c − (I + E)·c = −E·c.
            var t = -e.Multiply(center);
            m.m03 = t.x; m.m13 = t.y; m.m23 = t.z;
            return m;
        }

        /// <summary>Переміщення за кадр, швидше за <paramref name="maxSpeed"/>, — телепорт (респавн), не удар.</summary>
        public static bool IsTeleport(Vector3 displacement, float deltaTime, float maxSpeed) =>
            deltaTime > 0f && displacement.sqrMagnitude > maxSpeed * maxSpeed * deltaTime * deltaTime;
    }

    /// <summary>
    /// Шукає «удари» у швидкості точки: різку зміну відносно повільно наздоганяючої опорної швидкості.
    /// Спрацьовує на піку (кадр, коли різниця почала спадати): на сервері удар — один кадр, а на клієнті
    /// інтерпольований <c>NetworkTransform</c> розмазує його на кілька кадрів — пік ловить обидва.
    /// </summary>
    public struct ImpactDetector
    {
        Vector3 _reference;
        Vector3 _peakDelta;
        float _peak;
        bool _armed;
        bool _initialized;

        /// <summary>Скинути на швидкість <paramref name="velocity"/> (телепорт, увімкнення).</summary>
        public void Reset(Vector3 velocity)
        {
            _reference = velocity;
            _peakDelta = Vector3.zero;
            _peak = 0f;
            _armed = false;
            _initialized = true;
        }

        /// <summary>
        /// Новий замір швидкості. true — щойно минув пік удару; <paramref name="delta"/> — зміна швидкості в піку.
        /// <paramref name="followSeconds"/> — за скільки опорна швидкість наздоганяє поточну (гравітація, розгін — не удар).
        /// </summary>
        public bool Step(Vector3 velocity, float deltaTime, float followSeconds, float threshold, out Vector3 delta)
        {
            delta = Vector3.zero;
            if (!_initialized) Reset(velocity);

            var d = velocity - _reference;
            float magnitude = d.magnitude;
            if (_armed && magnitude < _peak)
            {
                delta = _peakDelta;
                Reset(velocity);
                return true;
            }

            if (magnitude >= threshold && magnitude >= _peak)
            {
                _armed = true;
                _peak = magnitude;
                _peakDelta = d;
            }

            float t = followSeconds > 0f ? 1f - Mathf.Exp(-deltaTime / followSeconds) : 1f;
            _reference = Vector3.Lerp(_reference, velocity, t);
            return false;
        }
    }
}
