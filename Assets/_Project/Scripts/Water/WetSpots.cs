using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Чиста логіка мокрих плям: краплі, що влучили поруч на ту саму поверхню, збільшують одну пляму;
    /// пляма якийсь час мокра, далі висихає. Немає вільного місця — замінюється найсухіша.
    /// Позиції — у тих координатах, які дає викликач (світові; для рухомих предметів він сам їх оновлює).
    /// </summary>
    public sealed class WetSpots
    {
        public struct Spot
        {
            public bool Active;
            public Vector3 Position;
            public Vector3 Normal;
            /// <summary>Радіус плями, м.</summary>
            public float Size;
            /// <summary>1 — щойно намокла, 0 — висохла.</summary>
            public float Wetness;
            /// <summary>Довжина патьоків 0..1.</summary>
            public float Drip;
            public float SinceHit;
        }

        /// <summary>Нормалі ближче за це (косинус) — та сама поверхня.</summary>
        const float SameSurfaceDot = 0.8f;

        readonly WaterVfxConfig _config;
        readonly Spot[] _spots;

        public WetSpots(WaterVfxConfig config)
        {
            _config = config;
            _spots = new Spot[Mathf.Max(1, config.MaxSpots)];
        }

        public int Capacity => _spots.Length;
        public Spot this[int i] => _spots[i];

        /// <summary>Крапля влучила в точку. Повертає індекс плями; <paramref name="created"/> — чи це нова пляма.</summary>
        public int Hit(Vector3 point, Vector3 normal, out bool created)
        {
            int target = FindMergeTarget(point, normal);
            created = target < 0;
            if (created)
            {
                target = FreeOrDriest();
                _spots[target] = new Spot
                {
                    Active = true,
                    Position = point,
                    Normal = normal,
                    Size = _config.SpotMinSize,
                };
            }
            else
            {
                _spots[target].Size = Mathf.Min(_config.SpotMaxSize, _spots[target].Size + _config.SpotGrowPerHit);
            }
            _spots[target].Wetness = 1f;
            _spots[target].SinceHit = 0f;
            return target;
        }

        /// <summary>Патьоки ростуть, поки пляма мокра; після витримки пляма висихає.</summary>
        public void Tick(float dt)
        {
            for (int i = 0; i < _spots.Length; i++)
            {
                if (!_spots[i].Active) continue;
                ref var s = ref _spots[i];
                s.SinceHit += dt;
                if (s.Wetness > 0.5f) s.Drip = Mathf.Min(1f, s.Drip + _config.DripSpeed * dt);
                if (s.SinceHit > _config.SpotHoldSeconds)
                    s.Wetness -= dt / _config.SpotDrySeconds;
                if (s.Wetness <= 0f) s = default;
            }
        }

        /// <summary>Пляма рухається разом із предметом.</summary>
        public void Move(int i, Vector3 position, Vector3 normal)
        {
            _spots[i].Position = position;
            _spots[i].Normal = normal;
        }

        public void Remove(int i) => _spots[i] = default;

        public void Clear()
        {
            for (int i = 0; i < _spots.Length; i++) _spots[i] = default;
        }

        int FindMergeTarget(Vector3 point, Vector3 normal)
        {
            int best = -1;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < _spots.Length; i++)
            {
                var s = _spots[i];
                if (!s.Active || Vector3.Dot(s.Normal, normal) < SameSurfaceDot) continue;
                float reach = s.Size + _config.MergeDistance;
                float sqr = (s.Position - point).sqrMagnitude;
                if (sqr <= reach * reach && sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            return best;
        }

        int FreeOrDriest()
        {
            int driest = 0;
            for (int i = 0; i < _spots.Length; i++)
            {
                if (!_spots[i].Active) return i;
                // Однаково мокрі — замінюємо ту, у яку найдовше не влучали.
                var s = _spots[i];
                var d = _spots[driest];
                if (s.Wetness < d.Wetness || (Mathf.Approximately(s.Wetness, d.Wetness) && s.SinceHit > d.SinceHit))
                    driest = i;
            }
            return driest;
        }
    }
}
