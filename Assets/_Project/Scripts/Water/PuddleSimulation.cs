using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Чиста логіка калюж: вода додається в точку — або доливається в калюжу поруч, або
    /// утворює нову. Радіус плавно росте до розміру, що відповідає об'єму (розтікання).
    /// Калюжі не висихають до кінця раунду.
    /// </summary>
    public sealed class PuddleSimulation
    {
        public struct Puddle
        {
            public Vector3 Position;
            public float Volume;
            public float Radius;
            public bool Electrified;
        }

        readonly PuddleConfig _config;
        readonly List<Puddle> _puddles = new();

        public PuddleSimulation(PuddleConfig config) => _config = config;

        public int Count => _puddles.Count;
        public Puddle this[int i] => _puddles[i];

        /// <summary>Радіус, до якого розтечеться калюжа з таким об'ємом.</summary>
        public float TargetRadius(float volume) =>
            Mathf.Clamp(_config.RadiusPerSqrtVolume * Mathf.Sqrt(Mathf.Max(0f, volume)), _config.MinRadius, _config.MaxRadius);

        /// <summary>
        /// Додати воду в точку на підлозі. Повертає індекс калюжі, куди вона потрапила (-1 — не додано).
        /// </summary>
        public int AddWater(Vector3 point, float amount)
        {
            if (amount <= 0f) return -1;

            int target = FindMergeTarget(point);
            if (target < 0 && _puddles.Count >= _config.MaxPuddles) target = Nearest(point);

            if (target >= 0)
            {
                var p = _puddles[target];
                p.Volume += amount;
                _puddles[target] = p;
                return target;
            }

            _puddles.Add(new Puddle { Position = point, Volume = amount, Radius = _config.MinRadius });
            return _puddles.Count - 1;
        }

        /// <summary>Розтікання: радіус наближається до цільового.</summary>
        public void Tick(float dt)
        {
            for (int i = 0; i < _puddles.Count; i++)
            {
                var p = _puddles[i];
                p.Radius = Mathf.MoveTowards(p.Radius, TargetRadius(p.Volume), _config.SpreadSpeed * dt);
                _puddles[i] = p;
            }
        }

        public void SetElectrified(int i, bool value)
        {
            var p = _puddles[i];
            p.Electrified = value;
            _puddles[i] = p;
        }

        /// <summary>Чи точка (ноги гравця, предмет) у калюжі. Повертає індекс або -1.</summary>
        public int PuddleAt(Vector3 point) => PuddleAt(point, 0f);

        public int PuddleAt(Vector3 point, float margin)
        {
            for (int i = 0; i < _puddles.Count; i++)
            {
                if (Contains(_puddles[i], point, margin, _config.HeightTolerance)) return i;
            }
            return -1;
        }

        public void Clear() => _puddles.Clear();

        public static bool Contains(Puddle p, Vector3 point, float margin, float heightTolerance)
        {
            if (Mathf.Abs(point.y - p.Position.y) > heightTolerance) return false;
            float dx = point.x - p.Position.x, dz = point.z - p.Position.z;
            float r = p.Radius + margin;
            return dx * dx + dz * dz <= r * r;
        }

        // Вода біля краю калюжі доливається в неї, а не робить нову поруч.
        int FindMergeTarget(Vector3 point)
        {
            for (int i = 0; i < _puddles.Count; i++)
            {
                if (Contains(_puddles[i], point, _config.MergeMargin, _config.HeightTolerance)) return i;
            }
            return -1;
        }

        int Nearest(Vector3 point)
        {
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < _puddles.Count; i++)
            {
                float sqr = (_puddles[i].Position - point).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            return best;
        }
    }
}
