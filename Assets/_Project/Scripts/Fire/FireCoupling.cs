using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>Предмет для розрахунку зв'язків: вузол у сітці + габарити.</summary>
    public struct FireBodyShape
    {
        public int Node;
        public Bounds Bounds;
    }

    /// <summary>Як предмети обмінюються теплом з підлогою й між собою.</summary>
    public struct FireCouplingSettings
    {
        /// <summary>Наскільки за межами габаритів по горизонталі предмет ще торкається клітинок, м.</summary>
        public float CellReach;
        /// <summary>Клітинка нижче низу предмета не більше ніж на стільки — під ним (предмет на столі теж), м.</summary>
        public float CellBelow;
        /// <summary>Вага зв'язку з клітинкою під предметом.</summary>
        public float CellWeight;
        /// <summary>Найбільший проміжок між габаритами двох предметів, що ще гріють одне одного, м.</summary>
        public float ObjectReach;
        /// <summary>Вага зв'язку двох предметів впритул (спадає до 0 на краю ObjectReach).</summary>
        public float ObjectWeight;
    }

    /// <summary>
    /// Чиста логіка: зв'язки предметів (вузлів з габаритами) з клітинками під ними й з іншими предметами поруч.
    /// Для сталих предметів рахується один раз, для рухомих — щотіку.
    /// </summary>
    public sealed class FireCoupling
    {
        readonly float _cellSize;
        readonly Vector3[] _cells;
        readonly Dictionary<(int x, int z), List<int>> _columns = new();
        readonly List<int> _buffer = new();

        /// <param name="cellPositions">Позиції клітинок (індекс клітинки = індекс вузла).</param>
        public FireCoupling(Vector3[] cellPositions, int cellCount, float cellSize)
        {
            _cellSize = cellSize;
            _cells = cellPositions;
            for (int i = 0; i < cellCount; i++)
            {
                var key = (Mathf.RoundToInt(cellPositions[i].x / cellSize), Mathf.RoundToInt(cellPositions[i].z / cellSize));
                if (!_columns.TryGetValue(key, out var list)) _columns[key] = list = new List<int>();
                list.Add(i);
            }
        }

        /// <summary>Клітинки під предметом. Результат — у спільному буфері, дійсний до наступного виклику.</summary>
        public List<int> CellsUnder(Bounds bounds, in FireCouplingSettings s)
        {
            _buffer.Clear();
            float minX = bounds.min.x - s.CellReach, maxX = bounds.max.x + s.CellReach;
            float minZ = bounds.min.z - s.CellReach, maxZ = bounds.max.z + s.CellReach;
            float bottom = bounds.min.y;
            int x0 = Mathf.CeilToInt(minX / _cellSize), x1 = Mathf.FloorToInt(maxX / _cellSize);
            int z0 = Mathf.CeilToInt(minZ / _cellSize), z1 = Mathf.FloorToInt(maxZ / _cellSize);
            // Дрібний предмет між вузлами ґратки — береться найближча колона.
            if (x0 > x1) x0 = x1 = Mathf.RoundToInt(bounds.center.x / _cellSize);
            if (z0 > z1) z0 = z1 = Mathf.RoundToInt(bounds.center.z / _cellSize);
            for (int ix = x0; ix <= x1; ix++)
            for (int iz = z0; iz <= z1; iz++)
            {
                if (!_columns.TryGetValue((ix, iz), out var column)) continue;
                foreach (int c in column)
                {
                    float y = _cells[c].y;
                    if (y > bottom + 0.3f || y < bottom - s.CellBelow) continue;
                    _buffer.Add(c);
                }
            }
            return _buffer;
        }

        /// <summary>Вага зв'язку двох предметів за проміжком між габаритами (0 — не зв'язані).</summary>
        public static float ObjectLinkWeight(Bounds a, Bounds b, in FireCouplingSettings s)
        {
            float gap = Gap(a, b);
            if (gap > s.ObjectReach) return 0f;
            return s.ObjectWeight * (s.ObjectReach > 0f ? 1f - gap / s.ObjectReach * 0.8f : 1f);
        }

        /// <summary>Найменший проміжок між двома коробками (0 — перетинаються).</summary>
        public static float Gap(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dy = Mathf.Max(0f, Mathf.Max(a.min.y - b.max.y, b.min.y - a.max.y));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>Усі зв'язки набору предметів: з клітинками під кожним і попарно між собою.</summary>
        public void AddLinks(IReadOnlyList<FireBodyShape> bodies, in FireCouplingSettings s, List<FireEdge> edges)
        {
            for (int a = 0; a < bodies.Count; a++)
            {
                foreach (int c in CellsUnder(bodies[a].Bounds, s))
                    edges.Add(new FireEdge { A = c, B = bodies[a].Node, Weight = s.CellWeight });
                for (int b = a + 1; b < bodies.Count; b++)
                {
                    float w = ObjectLinkWeight(bodies[a].Bounds, bodies[b].Bounds, s);
                    if (w > 0f) edges.Add(new FireEdge { A = bodies[a].Node, B = bodies[b].Node, Weight = w });
                }
            }
        }
    }
}
