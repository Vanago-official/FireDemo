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

    /// <summary>Розкодований стан вузла (те, що бачать усі машини).</summary>
    public struct FireNodeView
    {
        public FireNodeState State;
        /// <summary>Сила вогню 0..1 (лише для Burning).</summary>
        public float Intensity;
        /// <summary>Нагрів цілого вузла 0..1 від порогу займання (тліє — дим).</summary>
        public float Heat;
        public bool Wet;
        public bool Electrical;
        /// <summary>Скільки вже згоріло 0..1 (обвуглення).</summary>
        public float Char;
    }

    /// <summary>Зв'язок двох вузлів для передачі тепла.</summary>
    public struct FireEdge
    {
        public int A;
        public int B;
        public float Weight;
        /// <summary>Між вузлами двері чи вікно — чи заважають, питаємо ззовні на кожному тіку.</summary>
        public bool Dynamic;
    }

    /// <summary>
    /// Чиста логіка вогню на графі вузлів (клітинки території, предмети): тепло, займання, поширення сусідам
    /// (вгору — сильніше), вигоряння, вологість, охолодження. Без Unity-об'єктів сцени — тестується в EditMode.
    /// Як горить вузол — його <see cref="FireMaterial"/> × множник палива (розмір предмета).
    /// Сталі зв'язки задаються в конструкторі; зв'язки рухомих предметів — щотіку (<see cref="SetTransientEdges"/>).
    /// </summary>
    public sealed class FireGrid
    {
        /// <summary>Кількість рівнів інтенсивності при передачі по мережі.</summary>
        public const int IntensityLevels = 16;
        /// <summary>Кількість рівнів нагріву цілого вузла при передачі по мережі.</summary>
        public const int HeatLevels = 8;
        /// <summary>Кількість рівнів обвуглення при передачі по мережі.</summary>
        public const int CharLevels = 16;

        // Байт стану: 0..15 — цілий (нагрів 0..7, +8 мокрий), 16/17 — вигорів (сухий/мокрий),
        // 32..47 — горить, 48..63 — горить електричний вогонь.
        const byte WetBit = 8;
        const byte EncodedBurntOut = 16;
        const byte EncodedBurningBase = 32;
        const byte EncodedElectricalBase = EncodedBurningBase + IntensityLevels;

        readonly FireConfig _config;
        readonly Vector3[] _positions;
        readonly FireMaterial[] _materials;
        readonly float[] _maxFuel;
        readonly float[] _radius;
        readonly List<FireEdge> _transient = new();
        readonly FireEdge[] _edges;
        readonly int[][] _adjacency;
        readonly Func<int, bool> _isEdgeBlocked;

        readonly float[] _fuel;
        readonly float[] _heat;
        readonly float[] _intensity;
        readonly float[] _wetness;
        readonly bool[] _electrical;
        readonly bool[] _eternal;
        readonly FireNodeState[] _state;
        readonly float[] _heatGain;
        readonly sbyte[] _edgeBlocked;
        readonly List<int> _burning = new();

        /// <param name="positions">Позиції вузлів (масив належить сітці; рухомі вузли — через <see cref="SetPosition"/>).</param>
        /// <param name="materials">Матеріал кожного вузла (null — не горить).</param>
        /// <param name="edges">Зв'язки між вузлами.</param>
        /// <param name="isEdgeBlocked">Чи заважає щось на динамічному зв'язку (індекс у <paramref name="edges"/>).</param>
        public FireGrid(FireConfig config, Vector3[] positions, FireMaterial[] materials, IReadOnlyList<FireEdge> edges,
            Func<int, bool> isEdgeBlocked = null)
        {
            _config = config;
            _positions = positions;
            _materials = materials;
            int n = positions.Length;
            _maxFuel = new float[n];
            _radius = new float[n];
            for (int i = 0; i < n; i++) _maxFuel[i] = materials[i] != null ? materials[i].Fuel : 0f;
            _fuel = new float[n];
            _heat = new float[n];
            _intensity = new float[n];
            _wetness = new float[n];
            _electrical = new bool[n];
            _eternal = new bool[n];
            _state = new FireNodeState[n];
            _heatGain = new float[n];
            _isEdgeBlocked = isEdgeBlocked;

            _edges = new FireEdge[edges?.Count ?? 0];
            for (int e = 0; e < _edges.Length; e++) _edges[e] = edges[e];
            _edgeBlocked = new sbyte[_edges.Length];

            var lists = new List<int>[n];
            for (int i = 0; i < n; i++) lists[i] = new List<int>();
            for (int e = 0; e < _edges.Length; e++)
            {
                lists[_edges[e].A].Add(e);
                lists[_edges[e].B].Add(e);
            }
            _adjacency = new int[n][];
            for (int i = 0; i < n; i++) _adjacency[i] = lists[i].ToArray();

            Reset();
        }

        public int Count => _positions.Length;
        public int EdgeCount => _edges.Length;
        public FireEdge Edge(int e) => _edges[e];
        public Vector3 Position(int i) => _positions[i];
        public FireMaterial Material(int i) => _materials[i];
        public FireNodeState State(int i) => _state[i];
        public float Intensity(int i) => _intensity[i];
        public float Heat(int i) => _heat[i];
        public float Fuel(int i) => _fuel[i];
        public float Wetness(int i) => _wetness[i];
        public float MaxFuel(int i) => _maxFuel[i];
        public float Radius(int i) => _radius[i];
        public bool IsFlammable(int i) => _maxFuel[i] > 0f;

        /// <summary>Скільки вже згоріло 0..1.</summary>
        public float Char01(int i) => _maxFuel[i] > 0f ? 1f - _fuel[i] / _maxFuel[i] : 0f;
        public int BurningCount => _burning.Count;

        /// <summary>Електричний вузол (поруч живе джерело струму). Задає власник симуляції.</summary>
        public bool IsElectrical(int i) => _electrical[i];
        public void SetElectrical(int i, bool value) => _electrical[i] = value;

        /// <summary>
        /// Вічний вузол (група вогню): горить, не витрачаючи паливо, — гасне лише від гасіння. Прапорець переживає <see cref="Reset"/>.
        /// </summary>
        public bool IsEternal(int i) => _eternal[i];
        public void SetEternal(int i, bool value) => _eternal[i] = value;

        float Ignition(int i) => _materials[i] != null ? _materials[i].IgnitionHeat : 1f;

        /// <summary>Усі вузли цілі, з повним паливом, холодні й сухі.</summary>
        public void Reset()
        {
            _burning.Clear();
            for (int i = 0; i < Count; i++)
            {
                _state[i] = FireNodeState.Intact;
                ResetState(i);
            }
            _transient.Clear();
        }

        void ResetState(int i)
        {
            _state[i] = FireNodeState.Intact;
            _fuel[i] = _maxFuel[i];
            _heat[i] = 0f;
            _intensity[i] = 0f;
            _wetness[i] = 0f;
            _electrical[i] = false;
        }

        /// <summary>
        /// Перепризначити вузол (слот рухомого предмета): матеріал, множник палива, позиція, радіус.
        /// Стан — з нуля. Матеріал null — слот порожній (не горить).
        /// </summary>
        public void SetNode(int i, FireMaterial material, float fuelScale, Vector3 position, float radius)
        {
            _materials[i] = material;
            _maxFuel[i] = material != null ? material.Fuel * Mathf.Max(0f, fuelScale) : 0f;
            _positions[i] = position;
            _radius[i] = Mathf.Max(0f, radius);
            _burning.Remove(i);
            ResetState(i);
        }

        /// <summary>Множник палива й радіус сталого вузла (предмет у сцені). Стан — з нуля.</summary>
        public void SetShape(int i, float fuelScale, float radius)
        {
            _maxFuel[i] = _materials[i] != null ? _materials[i].Fuel * Mathf.Max(0f, fuelScale) : 0f;
            _radius[i] = Mathf.Max(0f, radius);
            _burning.Remove(i);
            ResetState(i);
        }

        /// <summary>Стан вузла для чекпойнта (без матеріалу, позиції й прапорця «вічний»).</summary>
        public readonly struct NodeSnapshot
        {
            public readonly FireNodeState State;
            public readonly float Fuel, Heat, Intensity, Wetness;
            public readonly bool Electrical;

            public NodeSnapshot(FireNodeState state, float fuel, float heat, float intensity, float wetness, bool electrical)
            {
                State = state;
                Fuel = fuel;
                Heat = heat;
                Intensity = intensity;
                Wetness = wetness;
                Electrical = electrical;
            }
        }

        public NodeSnapshot CaptureNode(int i) =>
            new(_state[i], _fuel[i], _heat[i], _intensity[i], _wetness[i], _electrical[i]);

        public void RestoreNode(int i, in NodeSnapshot s)
        {
            bool was = _state[i] == FireNodeState.Burning, now = s.State == FireNodeState.Burning;
            if (was && !now) _burning.Remove(i);
            else if (now && !was) _burning.Add(i);
            _state[i] = s.State;
            _fuel[i] = Mathf.Min(s.Fuel, _maxFuel[i]);
            _heat[i] = s.Heat;
            _intensity[i] = s.Intensity;
            _wetness[i] = s.Wetness;
            _electrical[i] = s.Electrical;
        }

        /// <summary>Нова позиція рухомого вузла.</summary>
        public void SetPosition(int i, Vector3 position) => _positions[i] = position;

        /// <summary>Зв'язки рухомих предметів на цей тік (замінюють попередні).</summary>
        public void SetTransientEdges(IReadOnlyList<FireEdge> edges)
        {
            _transient.Clear();
            if (edges == null) return;
            for (int e = 0; e < edges.Count; e++) _transient.Add(edges[e]);
        }

        /// <summary>Підпалити вузол. Лише цілий, сухий вузол з паливом.</summary>
        public bool Ignite(int i)
        {
            if (_state[i] != FireNodeState.Intact || _fuel[i] <= 0f || _wetness[i] > 0f) return false;
            _state[i] = FireNodeState.Burning;
            _intensity[i] = _config.StartIntensity;
            _heat[i] = Ignition(i);
            _burning.Add(i);
            return true;
        }

        /// <summary>
        /// Примусово підпалити вузол (група вогню): навіть мокрий чи нагрітий; вигорілий — з повним паливом.
        /// Вузол, що вже горить, не чіпає. Повертає false лише для вузла без матеріалу.
        /// </summary>
        public bool ForceIgnite(int i, float intensity)
        {
            if (_maxFuel[i] <= 0f) return false;
            if (_state[i] == FireNodeState.Burning) return true;
            _state[i] = FireNodeState.Burning;
            _fuel[i] = Mathf.Max(_fuel[i], _maxFuel[i] * 0.5f);
            _wetness[i] = 0f;
            _intensity[i] = Mathf.Clamp01(intensity);
            _heat[i] = Ignition(i);
            _burning.Add(i);
            return true;
        }

        /// <summary>
        /// Погасити вузол повністю (спринклери, пісок на всю групу): лишається холодним і мокрим (<paramref name="wetness"/>).
        /// Повертає true, якщо вузол горів.
        /// </summary>
        public bool Extinguish(int i, float wetness)
        {
            bool wasBurning = _state[i] == FireNodeState.Burning;
            if (wasBurning)
            {
                _state[i] = FireNodeState.Intact;
                _intensity[i] = 0f;
                _burning.Remove(i);
            }
            if (_state[i] == FireNodeState.Intact) _heat[i] = 0f;
            _wetness[i] = Mathf.Min(_config.MaxWetness, Mathf.Max(_wetness[i], wetness));
            return wasBurning;
        }

        /// <summary>Крок симуляції на dt секунд.</summary>
        public void Tick(float dt)
        {
            if (dt <= 0f) return;
            int n = Count;
            Array.Clear(_heatGain, 0, n);
            Array.Clear(_edgeBlocked, 0, _edgeBlocked.Length);

            // 1. Вогонь гріє цілих сусідів, якщо між ними нічого немає; вгору — сильніше.
            // Без поширення (FireConfig.SpreadEnabled = false) — ніхто нікого не гріє.
            bool spread = _config.SpreadEnabled;
            if (spread)
            foreach (int i in _burning)
            {
                foreach (int e in _adjacency[i])
                {
                    var edge = _edges[e];
                    int j = edge.A == i ? edge.B : edge.A;
                    if (!CanReceive(j)) continue;
                    if (edge.Dynamic && IsBlocked(e)) continue;
                    Transfer(i, j, edge.Weight);
                }
            }
            if (spread)
            foreach (var edge in _transient)
            {
                if (_state[edge.A] == FireNodeState.Burning && CanReceive(edge.B)) Transfer(edge.A, edge.B, edge.Weight);
                else if (_state[edge.B] == FireNodeState.Burning && CanReceive(edge.A)) Transfer(edge.B, edge.A, edge.Weight);
            }

            // 2. Оновлення вузлів.
            for (int i = 0; i < n; i++)
            {
                switch (_state[i])
                {
                    case FireNodeState.Burning:
                        TickBurning(i, dt);
                        break;

                    case FireNodeState.Intact:
                        float gain = _heatGain[i] * dt;
                        if (_wetness[i] > 0f)
                        {
                            // Тепло спершу випаровує воду.
                            float evaporated = gain * _config.Evaporation;
                            float used = Mathf.Min(_wetness[i], evaporated);
                            _wetness[i] -= used;
                            gain = evaporated > 0f ? gain * (1f - used / evaporated) : gain;
                        }
                        _heat[i] = Mathf.Max(0f, _heat[i] + gain - _config.HeatDecay * dt);
                        Dry(i, dt);
                        if (spread && _heat[i] >= Ignition(i)) Ignite(i);
                        break;

                    default:
                        Dry(i, dt);
                        break;
                }
            }
            _burning.RemoveAll(i => _state[i] != FireNodeState.Burning);
        }

        bool CanReceive(int j) => _state[j] == FireNodeState.Intact && IsFlammable(j);

        void Transfer(int from, int to, float weight)
        {
            var material = _materials[from];
            float gain = _config.SpreadHeat * _intensity[from] * (material != null ? material.HeatOutput : 1f) * weight;
            if (_positions[to].y > _positions[from].y + 0.3f) gain *= _config.UpwardMultiplier;
            _heatGain[to] += gain;
        }

        void TickBurning(int i, float dt)
        {
            var material = _materials[i];
            float maxFuel = _maxFuel[i];
            // Догоряння: на останній частці палива вогонь слабне разом з ним.
            float cap = Mathf.Clamp01(_fuel[i] / Mathf.Max(0.001f, maxFuel * _config.BurnoutFraction));
            float growth = material != null ? material.Growth : 0.1f;
            _intensity[i] = _intensity[i] < cap ? Mathf.Min(cap, _intensity[i] + growth * dt) : cap;
            _intensity[i] = Mathf.Max(_intensity[i], 0.02f);
            if (!_eternal[i]) _fuel[i] -= _intensity[i] * dt;
            // Вода на вогні випаровується.
            _wetness[i] = Mathf.Max(0f, _wetness[i] - _intensity[i] * _config.Evaporation * dt);
            if (_fuel[i] <= 0f)
            {
                _fuel[i] = 0f;
                _intensity[i] = 0f;
                _heat[i] = 0f;
                _state[i] = FireNodeState.BurntOut;
            }
        }

        void Dry(int i, float dt) => _wetness[i] = Mathf.Max(0f, _wetness[i] - _config.DryRate * dt);

        bool IsBlocked(int e)
        {
            if (_isEdgeBlocked == null) return false;
            // Кеш на тік: один промінь на зв'язок, навіть якщо горять обидва боки.
            if (_edgeBlocked[e] == 0) _edgeBlocked[e] = _isEdgeBlocked(e) ? (sbyte)1 : (sbyte)-1;
            return _edgeBlocked[e] > 0;
        }

        /// <summary>
        /// Охолодити вузли в радіусі: вогонь втрачає <paramref name="amount"/> інтенсивності (0 — гасне, лишається жар,
        /// паливо — теж, може спалахнути знову), цілі вузли холонуть. Усі вузли в радіусі намокають (за агентом).
        /// </summary>
        public CoolingResult ApplyCooling(Vector3 point, float radius, float amount, CoolingAgent agent = CoolingAgent.Water)
        {
            var result = new CoolingResult();
            if (amount <= 0f) return result;
            float sqr = radius * radius;
            float wet = amount * _config.WetPerCooling(agent);
            for (int i = 0; i < Count; i++)
            {
                if (_radius[i] > 0f)
                {
                    float reach = radius + _radius[i];
                    if ((_positions[i] - point).sqrMagnitude > reach * reach) continue;
                }
                else if ((_positions[i] - point).sqrMagnitude > sqr) continue;
                result.NodesHit++;
                switch (_state[i])
                {
                    case FireNodeState.Burning:
                        if (_electrical[i]) result.TouchedElectricalFire = true;
                        _intensity[i] -= amount;
                        if (_intensity[i] <= 0f)
                        {
                            _intensity[i] = 0f;
                            _heat[i] = Ignition(i) * _config.ReigniteHeat;
                            _state[i] = FireNodeState.Intact;
                            _burning.Remove(i);
                            result.Extinguished++;
                        }
                        break;

                    case FireNodeState.Intact:
                        _heat[i] = Mathf.Max(0f, _heat[i] - amount);
                        break;
                }
                // Вогонь, що ще горить, не намокає — вода на ньому одразу випаровується (див. TickBurning).
                if (_state[i] != FireNodeState.Burning) _wetness[i] = Mathf.Min(_config.MaxWetness, _wetness[i] + wet);
            }
            return result;
        }

        /// <summary>Найближчий до точки вузол у радіусі, або -1. <paramref name="ignitableOnly"/> — лише ті, що можуть зайнятися.</summary>
        public int NearestNode(Vector3 point, float maxDistance, bool ignitableOnly = false)
        {
            int best = -1;
            float bestSqr = maxDistance * maxDistance;
            for (int i = 0; i < Count; i++)
            {
                if (ignitableOnly && (_state[i] != FireNodeState.Intact || _fuel[i] <= 0f || _wetness[i] > 0f)) continue;
                float d = Mathf.Max(0f, Vector3.Distance(_positions[i], point) - _radius[i]);
                float sqr = d * d;
                if (sqr <= bestSqr)
                {
                    bestSqr = sqr;
                    best = i;
                }
            }
            return best;
        }

        // ---------- Мережеве кодування ----------

        /// <summary>Стан вузла + обвуглення (старший байт, 0..15) — для мережі.</summary>
        public ushort EncodeWord(int i)
        {
            int level = Mathf.Clamp(Mathf.RoundToInt(Char01(i) * (CharLevels - 1)), 0, CharLevels - 1);
            if (_state[i] == FireNodeState.BurntOut) level = CharLevels - 1;
            return (ushort)(Encode(i) | (level << 8));
        }

        public static FireNodeView DecodeView(ushort word)
        {
            var view = DecodeView((byte)(word & 0xFF));
            view.Char = (word >> 8) / (float)(CharLevels - 1);
            return view;
        }

        /// <summary>Стан вузла в один байт (див. коментар до констант).</summary>
        public byte Encode(int i)
        {
            float heat01 = _state[i] == FireNodeState.Intact && IsFlammable(i) ? _heat[i] / Ignition(i) : 0f;
            return Encode(_state[i], _intensity[i], _electrical[i], heat01, _wetness[i] > 0f);
        }

        public static byte Encode(FireNodeState state, float intensity, bool electrical = false, float heat01 = 0f, bool wet = false)
        {
            switch (state)
            {
                case FireNodeState.Burning:
                    int level = Mathf.Clamp(Mathf.RoundToInt(intensity * (IntensityLevels - 1)), 0, IntensityLevels - 1);
                    return (byte)((electrical ? EncodedElectricalBase : EncodedBurningBase) + level);
                case FireNodeState.BurntOut:
                    return (byte)(EncodedBurntOut + (wet ? 1 : 0));
                default:
                    int heat = Mathf.Clamp(Mathf.FloorToInt(heat01 * HeatLevels), 0, HeatLevels - 1);
                    return (byte)(heat + (wet ? WetBit : 0));
            }
        }

        public static FireNodeState Decode(byte value, out float intensity) => Decode(value, out intensity, out _);

        public static FireNodeState Decode(byte value, out float intensity, out bool electrical)
        {
            var view = DecodeView(value);
            intensity = view.Intensity;
            electrical = view.Electrical;
            return view.State;
        }

        public static FireNodeView DecodeView(byte value)
        {
            var view = new FireNodeView();
            if (value >= EncodedBurningBase)
            {
                view.State = FireNodeState.Burning;
                view.Electrical = value >= EncodedElectricalBase;
                int level = Mathf.Min(value - (view.Electrical ? EncodedElectricalBase : EncodedBurningBase), IntensityLevels - 1);
                // Мінімальний рівень показуємо не нулем — вогонь же горить.
                view.Intensity = Mathf.Max(1f / (IntensityLevels - 1), level / (float)(IntensityLevels - 1));
                view.Heat = 1f;
                return view;
            }
            if (value >= EncodedBurntOut)
            {
                view.State = FireNodeState.BurntOut;
                view.Wet = value > EncodedBurntOut;
                return view;
            }
            view.State = FireNodeState.Intact;
            view.Wet = (value & WetBit) != 0;
            view.Heat = (value & (WetBit - 1)) / (float)(HeatLevels - 1);
            return view;
        }
    }
}
