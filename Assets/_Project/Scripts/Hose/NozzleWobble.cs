using UnityEngine;

namespace FireDemo.Hose
{
    /// <summary>
    /// Чиста логіка наконечника в руках під напором: кут відносно прицілу — пружина з масою (руки тримають),
    /// напір розгойдує її плавним шумом і смикає різкими ривками; що вищий напір — то слабша хватка.
    /// Кути — градуси: x — yaw (праворуч +), y — pitch (униз +, як у камери).
    /// </summary>
    public sealed class NozzleWobble
    {
        const float MaxSubStep = 1f / 120f;

        readonly HoseConfig _config;
        readonly float _seed;
        Vector2 _angle;
        Vector2 _velocity;
        float _time;

        /// <summary>Відхилення наконечника від прицілу, градуси.</summary>
        public Vector2 Angle => _angle;

        /// <summary>Сила ривка в останньому кроці 0..1 (для тремтіння).</summary>
        public float Yank { get; private set; }

        public NozzleWobble(HoseConfig config, float seed)
        {
            _config = config;
            _seed = seed;
        }

        public void Step(float pressure, float deltaTime)
        {
            if (deltaTime <= 0f) return;
            pressure = Mathf.Clamp01(pressure);
            _time += deltaTime;

            // Плавне розгойдування.
            float tw = _time * _config.NozzleWobbleFrequency;
            var wobble = new Vector2(Mathf.PerlinNoise(tw, _seed) * 2f - 1f, Mathf.PerlinNoise(_seed, tw) * 2f - 1f);
            var torque = wobble * _config.NozzleWobbleTorque * pressure;

            // Ривки: шум вище порогу — короткий сильний поштовх у бік розгойдування.
            float ty = _time * _config.NozzleYankFrequency;
            float spike = Mathf.PerlinNoise(ty, _seed + 7.7f);
            float th = _config.NozzleYankThreshold;
            Yank = spike > th ? (spike - th) / (1f - th) * pressure : 0f;
            if (Yank > 0f)
            {
                var dir = wobble.sqrMagnitude > 1e-4f ? wobble.normalized : Vector2.right;
                torque += dir * _config.NozzleYankTorque * Yank;
            }

            // Струмінь задирає наконечник угору (pitch від'ємний).
            torque.y -= _config.NozzleRiseTorque * pressure;

            float k = _config.NozzleHoldStiffness * Mathf.Lerp(1f, _config.NozzleMinGrip, pressure);
            float c = 2f * _config.NozzleDamping * Mathf.Sqrt(k);
            int steps = Mathf.Max(1, Mathf.CeilToInt(deltaTime / MaxSubStep));
            float h = deltaTime / steps;
            for (int i = 0; i < steps; i++)
            {
                _velocity += (torque - k * _angle - c * _velocity) * h;
                _angle += _velocity * h;
                if (_angle.magnitude > _config.NozzleMaxAngle)
                {
                    _angle = _angle.normalized * _config.NozzleMaxAngle;
                    // Упор: швидкість назовні гаситься.
                    float outward = Vector2.Dot(_velocity, _angle.normalized);
                    if (outward > 0f) _velocity -= _angle.normalized * outward;
                }
            }
        }

        /// <summary>Куди дивиться наконечник у світі при поточному прицілі.</summary>
        public Vector3 Direction(Quaternion aim) => aim * Quaternion.Euler(_angle.y, _angle.x, 0f) * Vector3.forward;

        public void Reset()
        {
            _angle = _velocity = Vector2.zero;
            Yank = 0f;
        }
    }
}
