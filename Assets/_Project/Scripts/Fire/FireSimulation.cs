using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Fire
{
    public enum FireNodeState : byte
    {
        Intact,
        Burning,
        BurntOut,
    }

    /// <summary>Підсумок одного охолодження (струмінь, вихлюп відра…).</summary>
    public struct CoolingResult
    {
        /// <summary>Скільки вузлів потрапило в радіус.</summary>
        public int NodesHit;
        /// <summary>Скільки вузлів, що горіли, погасло.</summary>
        public int Extinguished;
        /// <summary>Чи потрапив у радіус електричний вогонь, що горів.</summary>
        public bool TouchedElectricalFire;
    }

    /// <summary>
    /// Чиста логіка вогню: вузли з паливом і теплом, займання, поширення на сусідів,
    /// вигоряння, охолодження. Без Unity-об'єктів сцени — тестується в EditMode.
    /// Чи заважає щось (стіна, зачинені двері) між двома вузлами, питаємо ззовні на кожному тіку.
    /// </summary>
    public sealed class FireSimulation
    {
        /// <summary>Кількість рівнів інтенсивності при передачі по мережі.</summary>
        public const int IntensityLevels = 16;

        const byte EncodedIntact = 0;
        const byte EncodedBurntOut = 1;
        const byte EncodedBurningBase = 2;
        const byte EncodedElectricalBase = EncodedBurningBase + IntensityLevels;

        readonly FireConfig _config;
        readonly Vector3[] _positions;
        readonly float[] _maxFuel;
        readonly float[] _fuel;
        readonly float[] _heat;
        readonly float[] _intensity;
        readonly bool[] _electrical;
        readonly FireNodeState[] _state;
        readonly (int other, float weight)[][] _neighbours;
        readonly Func<int, int, bool> _isBlocked;
        readonly float[] _heatGain;

        /// <param name="positions">Позиції вузлів.</param>
        /// <param name="fuelScale">Множник палива для кожного вузла (null — усі 1).</param>
        /// <param name="isBlocked">Чи заважає щось між вузлами a і b (null — ніщо не заважає).</param>
        public FireSimulation(FireConfig config, Vector3[] positions, float[] fuelScale = null,
            Func<int, int, bool> isBlocked = null)
        {
            _config = config;
            _positions = positions;
            int n = positions.Length;
            _maxFuel = new float[n];
            _fuel = new float[n];
            _heat = new float[n];
            _intensity = new float[n];
            _electrical = new bool[n];
            _state = new FireNodeState[n];
            _heatGain = new float[n];
            _isBlocked = isBlocked;

            for (int i = 0; i < n; i++)
            {
                float scale = fuelScale != null && i < fuelScale.Length ? Mathf.Max(0f, fuelScale[i]) : 1f;
                _maxFuel[i] = config.BaseFuel * scale;
            }

            // Сусіди — за відстанню; вага лінійно спадає до 0 на краю радіуса.
            float radius = config.SpreadRadius;
            _neighbours = new (int, float)[n][];
            var buffer = new List<(int, float)>();
            for (int i = 0; i < n; i++)
            {
                buffer.Clear();
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    float d = Vector3.Distance(positions[i], positions[j]);
                    if (d < radius) buffer.Add((j, 1f - d / radius));
                }
                _neighbours[i] = buffer.ToArray();
            }

            Reset();
        }

        public int Count => _positions.Length;
        public Vector3 Position(int i) => _positions[i];
        public FireNodeState State(int i) => _state[i];
        public float Intensity(int i) => _intensity[i];
        public float Heat(int i) => _heat[i];
        public float Fuel(int i) => _fuel[i];

        /// <summary>Електричний вузол (поруч живе джерело струму). Задає власник симуляції.</summary>
        public bool IsElectrical(int i) => _electrical[i];
        public void SetElectrical(int i, bool value) => _electrical[i] = value;

        public int BurningCount
        {
            get
            {
                int count = 0;
                foreach (var s in _state) if (s == FireNodeState.Burning) count++;
                return count;
            }
        }

        /// <summary>Усі вузли цілі, з повним паливом і холодні.</summary>
        public void Reset()
        {
            for (int i = 0; i < Count; i++)
            {
                _state[i] = _maxFuel[i] > 0f ? FireNodeState.Intact : FireNodeState.BurntOut;
                _fuel[i] = _maxFuel[i];
                _heat[i] = 0f;
                _intensity[i] = 0f;
            }
        }

        /// <summary>Підпалити вузол. Лише цілий вузол з паливом.</summary>
        public bool Ignite(int i)
        {
            if (_state[i] != FireNodeState.Intact || _fuel[i] <= 0f) return false;
            _state[i] = FireNodeState.Burning;
            _intensity[i] = _config.StartIntensity;
            _heat[i] = 1f;
            return true;
        }

        /// <summary>Крок симуляції на dt секунд.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            int n = Count;
            Array.Clear(_heatGain, 0, n);

            // 1. Вогонь гріє цілих сусідів, якщо між ними нічого немає.
            for (int i = 0; i < n; i++)
            {
                if (_state[i] != FireNodeState.Burning) continue;
                float output = _config.SpreadHeat * _intensity[i];
                foreach (var (j, weight) in _neighbours[i])
                {
                    if (_state[j] != FireNodeState.Intact) continue;
                    if (_isBlocked != null && _isBlocked(i, j)) continue;
                    _heatGain[j] += output * weight;
                }
            }

            // 2. Оновлення вузлів.
            for (int i = 0; i < n; i++)
            {
                switch (_state[i])
                {
                    case FireNodeState.Burning:
                        _intensity[i] = Mathf.Min(1f, _intensity[i] + _config.IntensityGrowth * dt);
                        _fuel[i] -= _intensity[i] * dt;
                        if (_fuel[i] <= 0f)
                        {
                            _fuel[i] = 0f;
                            _intensity[i] = 0f;
                            _heat[i] = 0f;
                            _state[i] = FireNodeState.BurntOut;
                        }
                        break;

                    case FireNodeState.Intact:
                        _heat[i] = Mathf.Max(0f, _heat[i] + (_heatGain[i] - _config.HeatDecay) * dt);
                        if (_heat[i] >= 1f) Ignite(i);
                        break;
                }
            }
        }

        /// <summary>
        /// Охолодити вузли в радіусі: вогонь втрачає <paramref name="amount"/> інтенсивності
        /// (0 — гасне, паливо лишається, може спалахнути знову), цілі вузли втрачають тепло.
        /// </summary>
        public CoolingResult ApplyCooling(Vector3 point, float radius, float amount)
        {
            var result = new CoolingResult();
            if (amount <= 0f) return result;
            float sqr = radius * radius;
            for (int i = 0; i < Count; i++)
            {
                if ((_positions[i] - point).sqrMagnitude > sqr) continue;
                result.NodesHit++;
                switch (_state[i])
                {
                    case FireNodeState.Burning:
                        if (_electrical[i]) result.TouchedElectricalFire = true;
                        _intensity[i] -= amount;
                        if (_intensity[i] <= 0f)
                        {
                            _intensity[i] = 0f;
                            _heat[i] = 0f;
                            _state[i] = FireNodeState.Intact;
                            result.Extinguished++;
                        }
                        break;

                    case FireNodeState.Intact:
                        _heat[i] = Mathf.Max(0f, _heat[i] - amount);
                        break;
                }
            }
            return result;
        }

        /// <summary>Найближчий до точки вузол у радіусі, або -1.</summary>
        public int NearestNode(Vector3 point, float maxDistance)
        {
            int best = -1;
            float bestSqr = maxDistance * maxDistance;
            for (int i = 0; i < Count; i++)
            {
                float sqr = (_positions[i] - point).sqrMagnitude;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            return best;
        }

        // ---------- Мережеве кодування ----------

        /// <summary>
        /// Стан вузла в один байт: 0 — цілий, 1 — вигорів, 2..17 — горить (рівень інтенсивності),
        /// 18..33 — горить електричний вогонь.
        /// </summary>
        public byte Encode(int i) => Encode(_state[i], _intensity[i], _electrical[i]);

        public static byte Encode(FireNodeState state, float intensity, bool electrical = false)
        {
            switch (state)
            {
                case FireNodeState.Burning:
                    int level = Mathf.Clamp(Mathf.RoundToInt(intensity * (IntensityLevels - 1)), 0, IntensityLevels - 1);
                    return (byte)((electrical ? EncodedElectricalBase : EncodedBurningBase) + level);
                case FireNodeState.BurntOut:
                    return EncodedBurntOut;
                default:
                    return EncodedIntact;
            }
        }

        public static FireNodeState Decode(byte value, out float intensity) => Decode(value, out intensity, out _);

        public static FireNodeState Decode(byte value, out float intensity, out bool electrical)
        {
            intensity = 0f;
            electrical = false;
            if (value == EncodedIntact) return FireNodeState.Intact;
            if (value == EncodedBurntOut) return FireNodeState.BurntOut;
            electrical = value >= EncodedElectricalBase;
            int level = Mathf.Min(value - (electrical ? EncodedElectricalBase : EncodedBurningBase), IntensityLevels - 1);
            // Мінімальний рівень показуємо не нулем — вогонь же горить.
            intensity = Mathf.Max(1f / (IntensityLevels - 1), level / (float)(IntensityLevels - 1));
            return FireNodeState.Burning;
        }
    }
}
