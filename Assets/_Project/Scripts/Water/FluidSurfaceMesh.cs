using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Water
{
    /// <summary>
    /// Чиста логіка поверхні рідини: кожна частинка на підлозі «розмазує» свою воду м'яким ядром
    /// на дрібну сітку вершин (по горизонталі, окремо для кожного поверху/рівня). Товщина в вершині —
    /// сума від усіх частинок поруч, тож краплі, що зблизились, мають спільну товщину й зливаються
    /// в одну пляму; край малює шейдер за порогом. Сітка — лише носій вершин: край інтерполюється
    /// між ними й ламається шумом. Де вода була, лишається мокрий слід, що висихає.
    /// </summary>
    public sealed class FluidSurfaceMesh
    {
        public struct Settings
        {
            /// <summary>Крок вершин, м.</summary>
            public float Spacing;
            /// <summary>Радіус ядра частинки, м.</summary>
            public float Radius;
            /// <summary>Товщина спокійної калюжі, л/м²: товщина 1 у вершині = звичайна калюжа.</summary>
            public float RestThickness;
            /// <summary>Поріг «тут вода» (у частках спокійної товщини).</summary>
            public float Threshold;
            /// <summary>Висота «рівня»: частинки на різних поверхах не змішуються, м.</summary>
            public float LevelHeight;
            /// <summary>За скільки висихає слід, с.</summary>
            public float TrailSeconds;
            /// <summary>Наскільки схил товщини нахиляє нормаль (опуклий край).</summary>
            public float Bulge;
            /// <summary>Підйом поверхні над підлогою, м.</summary>
            public float Lift;
        }

        readonly Settings _s;
        readonly float _norm;
        readonly NodeMap _nodes = new();

        // Вершина кадру. Масив структур, а не списки: у Mono індексатор List — помітна частка ціни.
        struct Node
        {
            public long Key;
            public float Thickness;
            public float Weight;
            public float YSum;
            public float Electric;
            public float Wet;
        }

        Node[] _node = new Node[4096];
        int _nodeCount;
        // Мокрий слід минулого кадру: ключ вершини, мокрість, висота.
        List<long> _trailKeys = new();
        List<float> _trailWet = new();
        List<float> _trailY = new();
        List<long> _nextKeys = new();
        List<float> _nextWet = new();
        List<float> _nextY = new();

        public readonly List<Vector3> Vertices = new();
        public readonly List<Vector3> Normals = new();
        public readonly List<Vector2> Uv0 = new();
        public readonly List<Vector2> Uv1 = new();
        public readonly List<int> Triangles = new();

        public FluidSurfaceMesh(Settings settings)
        {
            _s = settings;
            // Ядро poly6 на площині (інтеграл = 1): товщина в л/м².
            _norm = 4f / (Mathf.PI * Mathf.Pow(settings.Radius, 8f));
        }

        public int NodeCount => _nodeCount;
        public int TrailCount => _trailKeys.Count;

        /// <summary>Почати новий кадр: прибрати товщину минулого.</summary>
        public void Begin()
        {
            _nodes.Clear();
            _nodeCount = 0;
        }

        /// <summary>Додати частинку на підлозі: позиція, об'єм (л), чи під струмом.</summary>
        public void Splat(Vector3 position, float volume, bool electrified)
        {
            float r = _s.Radius, s = _s.Spacing, r2 = r * r;
            int level = Level(position.y);
            int x0 = Mathf.CeilToInt((position.x - r) / s), x1 = Mathf.FloorToInt((position.x + r) / s);
            int z0 = Mathf.CeilToInt((position.z - r) / s), z1 = Mathf.FloorToInt((position.z + r) / s);
            for (int ix = x0; ix <= x1; ix++)
            {
                float dx = ix * s - position.x;
                for (int iz = z0; iz <= z1; iz++)
                {
                    float dz = iz * s - position.z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 >= r2) continue;
                    float t = r2 - d2;
                    float w = t * t * t * _norm;
                    // Спершу AddNode (може збільшити масив), потім посилання.
                    int n = AddNode(Key(ix, iz, level));
                    ref var node = ref _node[n];
                    node.Thickness += volume * w;
                    node.Weight += w;
                    node.YSum += w * position.y;
                    if (electrified) node.Electric += w;
                }
            }
        }

        /// <summary>Зібрати меш кадру; <paramref name="dt"/> — для висихання сліду.</summary>
        public void Build(float dt)
        {
            float rest = Mathf.Max(1e-4f, _s.RestThickness);

            // Слід минулого кадру висихає; де його вже не покриває вода — окрема вершина (y — де вода була).
            float dry = _s.TrailSeconds > 0f ? dt / _s.TrailSeconds : 1f;
            for (int t = 0; t < _trailKeys.Count; t++)
            {
                float wet = _trailWet[t] - dry;
                if (wet <= 0f) continue;
                int n = _nodes.Get(_trailKeys[t]);
                if (n < 0)
                {
                    n = AddNode(_trailKeys[t]);
                    _node[n].YSum = _trailY[t];
                    _node[n].Weight = 1f;
                }
                if (wet > _node[n].Wet) _node[n].Wet = wet;
            }
            // Де зараз вода — мокро повністю. Новий слід — усі мокрі вершини.
            _nextKeys.Clear();
            _nextWet.Clear();
            _nextY.Clear();
            float wetFrom = _s.Threshold * rest;
            for (int n = 0; n < _nodeCount; n++)
            {
                ref var node = ref _node[n];
                if (node.Thickness >= wetFrom) node.Wet = 1f;
                if (node.Wet <= 0f) continue;
                _nextKeys.Add(node.Key);
                _nextWet.Add(node.Wet);
                _nextY.Add(node.YSum / node.Weight);
            }
            (_trailKeys, _nextKeys) = (_nextKeys, _trailKeys);
            (_trailWet, _nextWet) = (_nextWet, _trailWet);
            (_trailY, _nextY) = (_nextY, _trailY);

            Vertices.Clear();
            Normals.Clear();
            Uv0.Clear();
            Uv1.Clear();
            Triangles.Clear();
            for (int n = 0; n < _nodeCount; n++)
            {
                var node = _node[n];
                Unpack(node.Key, out int ix, out int iz, out int level);
                float f = node.Thickness / rest;
                float y = node.Weight > 0f ? node.YSum / node.Weight : 0f;
                float gx = Thickness(ix + 1, iz, level, rest) - Thickness(ix - 1, iz, level, rest);
                float gz = Thickness(ix, iz + 1, level, rest) - Thickness(ix, iz - 1, level, rest);
                Vertices.Add(new Vector3(ix * _s.Spacing, y + _s.Lift, iz * _s.Spacing));
                Normals.Add(new Vector3(-gx * _s.Bulge, 1f, -gz * _s.Bulge).normalized);
                Uv0.Add(new Vector2(f, node.Wet));
                Uv1.Add(new Vector2(node.Weight > 0f && node.Thickness > 0f ? node.Electric / node.Weight : 0f, 0f));
            }

            float visible = _s.Threshold * 0.2f;
            for (int n = 0; n < _nodeCount; n++)
            {
                Unpack(_node[n].Key, out int ix, out int iz, out int level);
                int a = _nodes.Get(Key(ix + 1, iz, level));
                if (a < 0) continue;
                int b = _nodes.Get(Key(ix, iz + 1, level));
                if (b < 0) continue;
                int c = _nodes.Get(Key(ix + 1, iz + 1, level));
                if (c < 0) continue;
                // Порожні клітинки (ні води, ні сліду) не малюємо.
                if (Mathf.Max(Mathf.Max(Uv0[n].x, Uv0[a].x), Mathf.Max(Uv0[b].x, Uv0[c].x)) < visible &&
                    Mathf.Max(Mathf.Max(Uv0[n].y, Uv0[a].y), Mathf.Max(Uv0[b].y, Uv0[c].y)) <= 0f) continue;
                Triangles.Add(n);
                Triangles.Add(b);
                Triangles.Add(c);
                Triangles.Add(n);
                Triangles.Add(c);
                Triangles.Add(a);
            }
        }

        /// <summary>Товщина в точці (у частках спокійної калюжі) — після <see cref="Build"/>; для тестів і запитів.</summary>
        public float ThicknessAt(Vector3 point)
        {
            int ix = Mathf.RoundToInt(point.x / _s.Spacing), iz = Mathf.RoundToInt(point.z / _s.Spacing);
            return Thickness(ix, iz, Level(point.y), Mathf.Max(1e-4f, _s.RestThickness));
        }

        public void ClearTrail()
        {
            _trailKeys.Clear();
            _trailWet.Clear();
            _trailY.Clear();
        }

        float Thickness(int ix, int iz, int level, float rest)
        {
            int n = _nodes.Get(Key(ix, iz, level));
            return n >= 0 ? _node[n].Thickness / rest : 0f;
        }

        int Level(float y) => Mathf.FloorToInt((y + _s.LevelHeight * 0.3f) / _s.LevelHeight);

        int AddNode(long key)
        {
            int n = _nodes.GetOrAdd(key, _nodeCount);
            if (n < _nodeCount) return n;
            if (_nodeCount == _node.Length) System.Array.Resize(ref _node, _node.Length * 2);
            _node[n] = new Node { Key = key };
            _nodeCount++;
            return n;
        }

        /// <summary>
        /// Ключ вершини → номер: відкрита адресація з лінійним пробуванням у масивах (Dictionary тут
        /// уп'ятеро повільніший, а запитів — десятки тисяч за кадр). Очищення — зміною «покоління».
        /// </summary>
        sealed class NodeMap
        {
            long[] _keys = new long[4096];
            int[] _values = new int[4096];
            int[] _stamp = new int[4096];
            int _generation = 1;
            int _count;
            int _mask = 4095;

            public void Clear()
            {
                _count = 0;
                if (++_generation == int.MaxValue)
                {
                    System.Array.Clear(_stamp, 0, _stamp.Length);
                    _generation = 1;
                }
            }

            static int Hash(long key)
            {
                ulong h = (ulong)key * 0x9E3779B97F4A7C15UL;
                return (int)(h >> 40);
            }

            public int Get(long key)
            {
                for (int i = Hash(key) & _mask; ; i = (i + 1) & _mask)
                {
                    if (_stamp[i] != _generation) return -1;
                    if (_keys[i] == key) return _values[i];
                }
            }

            /// <summary>Номер ключа; якщо ключа нема — записати <paramref name="value"/> і повернути його.</summary>
            public int GetOrAdd(long key, int value)
            {
                if ((_count + 1) * 2 > _keys.Length) Grow();
                for (int i = Hash(key) & _mask; ; i = (i + 1) & _mask)
                {
                    if (_stamp[i] != _generation)
                    {
                        _stamp[i] = _generation;
                        _keys[i] = key;
                        _values[i] = value;
                        _count++;
                        return value;
                    }
                    if (_keys[i] == key) return _values[i];
                }
            }

            void Grow()
            {
                var keys = _keys;
                var values = _values;
                var stamp = _stamp;
                int generation = _generation;
                int size = keys.Length * 2;
                _keys = new long[size];
                _values = new int[size];
                _stamp = new int[size];
                _mask = size - 1;
                _generation = 1;
                _count = 0;
                for (int i = 0; i < keys.Length; i++)
                {
                    if (stamp[i] == generation) GetOrAdd(keys[i], values[i]);
                }
            }
        }

        const int Bias = 1 << 20;

        static long Key(int ix, int iz, int level) =>
            ((long)(ix + Bias) << 42) | ((long)(iz + Bias) << 21) | (long)(level + Bias);

        static void Unpack(long key, out int ix, out int iz, out int level)
        {
            const long mask = (1L << 21) - 1;
            ix = (int)((key >> 42) & mask) - Bias;
            iz = (int)((key >> 21) & mask) - Bias;
            level = (int)(key & mask) - Bias;
        }
    }
}
