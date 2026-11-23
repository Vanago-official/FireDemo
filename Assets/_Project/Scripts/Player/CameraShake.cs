using UnityEngine;

namespace FireDemo.Player
{
    /// <summary>
    /// Чиста логіка тремтіння камери: «трус» 0..1 згасає з часом, зсув — шум Перліна, сила — трус².
    /// Частота задається джерелом: удар — повільний поштовх, струм — дрібне тремтіння.
    /// Рахується локально у власника, нічого не синхронізує.
    /// </summary>
    public sealed class CameraShake
    {
        readonly PlayerMovementConfig _config;
        readonly float _seed;
        float _trauma;
        float _holdTrauma;
        float _holdUntil;
        float _holdBoost = 1f;
        float _frequency = 10f;
        float _time;
        float _phase;

        /// <summary>Поточний трус 0..1 (з утриманням).</summary>
        public float Trauma => Mathf.Max(_trauma, _time < _holdUntil ? _holdTrauma : 0f);

        /// <summary>Поворот камери (pitch, yaw, roll), градуси.</summary>
        public Vector3 Angles { get; private set; }

        /// <summary>Зсув камери, м.</summary>
        public Vector3 Offset { get; private set; }

        public CameraShake(PlayerMovementConfig config, float seed = 0f)
        {
            _config = config;
            _seed = seed * 100f;
        }

        /// <summary>Разовий поштовх: додає трус (до 1), що згасає.</summary>
        public void Add(float trauma, float frequency)
        {
            if (trauma <= 0f) return;
            if (trauma >= Trauma * 0.5f) _frequency = frequency;
            _trauma = Mathf.Clamp01(_trauma + trauma);
        }

        /// <summary>
        /// Тремтіння, що тримається <paramref name="seconds"/> с не слабше за <paramref name="trauma"/> (удар струмом, напір).
        /// <paramref name="trauma"/> більше 1 — підсилення понад звичайний максимум (кут і зсув × trauma²).
        /// </summary>
        public void Hold(float trauma, float frequency, float seconds)
        {
            if (trauma <= 0f || seconds <= 0f) return;
            if (_time >= _holdUntil || trauma >= _holdTrauma * _holdBoost)
            {
                _holdTrauma = Mathf.Clamp01(trauma);
                _holdBoost = Mathf.Max(1f, trauma);
                _frequency = frequency;
            }
            _holdUntil = Mathf.Max(_holdUntil, _time + seconds);
        }

        public void Step(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            _time += deltaTime;
            _trauma = Mathf.Max(0f, _trauma - _config.ShakeDecay * deltaTime);
            // Фаза накопичується — зміна частоти не дає стрибка шуму.
            _phase += _frequency * deltaTime;

            float t = Trauma;
            float boost = _time < _holdUntil && _holdTrauma >= _trauma ? _holdBoost : 1f;
            float power = t * t * boost * boost;
            if (power <= 1e-5f)
            {
                Angles = Vector3.zero;
                Offset = Vector3.zero;
                return;
            }
            float a = _config.ShakeMaxAngle * power;
            float o = _config.ShakeMaxOffset * power;
            Angles = new Vector3(Noise(1f) * a, Noise(2f) * a, Noise(3f) * a * 0.6f);
            Offset = new Vector3(Noise(4f) * o, Noise(5f) * o, 0f);
        }

        public void Reset()
        {
            _trauma = _holdTrauma = 0f;
            _holdUntil = 0f;
            _holdBoost = 1f;
            Angles = Vector3.zero;
            Offset = Vector3.zero;
        }

        // Шум −1..1 для окремого каналу.
        float Noise(float channel) => Mathf.PerlinNoise(_seed + channel * 17.3f, _phase) * 2f - 1f;
    }
}
