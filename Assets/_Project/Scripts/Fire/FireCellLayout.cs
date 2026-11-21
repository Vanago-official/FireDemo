using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Fire
{
    /// <summary>Зона території для розкладки: прямокутник на рівні підлоги.</summary>
    public struct FireAreaBox
    {
        /// <summary>Центр на рівні підлоги.</summary>
        public Vector3 Center;
        /// <summary>Розмір по X і Z.</summary>
        public Vector2 Size;
        /// <summary>Індекс матеріалу в палітрі; &lt; 0 — зона прибирає клітинки.</summary>
        public int Material;
        /// <summary>Висота перевірки «тут стіна» над підлогою.</summary>
        public float SolidCheckHeight;
    }

    /// <summary>Клітинка території.</summary>
    public struct FireCell
    {
        public Vector3 Position;
        public int Material;
    }

    /// <summary>Можливий зв'язок двох клітинок (чи не заважає стіна — вирішують ззовні).</summary>
    public struct FireLink
    {
        public int A;
        public int B;
        public float Weight;
    }

    /// <summary>
    /// Чиста логіка: ділить зони на клітинки на спільній світовій ґратці (зони, що накладаються,
    /// не дублюють клітинок) і знаходить сусідів. Порядок клітинок детермінований — однаковий на всіх машинах.
    /// </summary>
    public static class FireCellLayout
    {
        /// <summary>Клітинка лежить трохи над підлогою — щоб промені й VFX не чіпляли плиту.</summary>
        public const float CellLift = 0.1f;

        /// <summary>Крок шару по висоті (рівні підлог округлюються до нього).</summary>
        const float LayerStep = 0.1f;

        /// <param name="isSolid">Чи зайнята колона клітинки стіною: (позиція клітинки, висота перевірки над підлогою).</param>
        public static List<FireCell> Generate(IReadOnlyList<FireAreaBox> areas, float cellSize, Func<Vector3, float, bool> isSolid = null)
        {
            var map = new Dictionary<(int x, int y, int z), (Vector3 pos, int material, float check)>();
            foreach (var area in areas)
            {
                int iy = Mathf.RoundToInt(area.Center.y / LayerStep);
                int x0 = Mathf.CeilToInt((area.Center.x - area.Size.x * 0.5f) / cellSize - 1e-4f);
                int x1 = Mathf.FloorToInt((area.Center.x + area.Size.x * 0.5f) / cellSize + 1e-4f);
                int z0 = Mathf.CeilToInt((area.Center.z - area.Size.y * 0.5f) / cellSize - 1e-4f);
                int z1 = Mathf.FloorToInt((area.Center.z + area.Size.y * 0.5f) / cellSize + 1e-4f);
                for (int ix = x0; ix <= x1; ix++)
                for (int iz = z0; iz <= z1; iz++)
                {
                    var key = (ix, iy, iz);
                    if (area.Material < 0)
                    {
                        map.Remove(key);
                        continue;
                    }
                    var pos = new Vector3(ix * cellSize, area.Center.y + CellLift, iz * cellSize);
                    map[key] = (pos, area.Material, area.SolidCheckHeight);
                }
            }

            var keys = new List<(int x, int y, int z)>(map.Keys);
            keys.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x != b.x ? a.x.CompareTo(b.x) : a.z.CompareTo(b.z));
            var cells = new List<FireCell>(keys.Count);
            foreach (var key in keys)
            {
                var (pos, material, check) = map[key];
                if (isSolid != null && isSolid(pos, check)) continue;
                cells.Add(new FireCell { Position = pos, Material = material });
            }
            return cells;
        }

        /// <summary>
        /// Сусіди: у шарі — 8 навколо (по діагоналі вага <paramref name="diagonalWeight"/>), між шарами — клітинка
        /// точно над (вага <paramref name="verticalWeight"/>, якщо підйом не більше <paramref name="maxRise"/>).
        /// Кожна пара — один раз.
        /// </summary>
        public static List<FireLink> Links(IReadOnlyList<FireCell> cells, float cellSize, float diagonalWeight, float verticalWeight, float maxRise)
        {
            var index = new Dictionary<(int x, int y, int z), int>(cells.Count);
            var columns = new Dictionary<(int x, int z), List<int>>();
            for (int i = 0; i < cells.Count; i++)
            {
                var key = Key(cells[i].Position, cellSize);
                index[key] = i;
                if (!columns.TryGetValue((key.x, key.z), out var column)) columns[(key.x, key.z)] = column = new List<int>();
                column.Add(i);
            }

            var links = new List<FireLink>(cells.Count * 4);
            var offsets = new (int dx, int dz, float w)[] { (1, 0, 1f), (0, 1, 1f), (1, 1, diagonalWeight), (1, -1, diagonalWeight) };
            for (int i = 0; i < cells.Count; i++)
            {
                var k = Key(cells[i].Position, cellSize);
                foreach (var (dx, dz, w) in offsets)
                {
                    if (w <= 0f) continue;
                    if (index.TryGetValue((k.x + dx, k.y, k.z + dz), out int j)) links.Add(new FireLink { A = i, B = j, Weight = w });
                }
            }

            if (verticalWeight > 0f)
            {
                foreach (var column in columns.Values)
                {
                    // Клітинки колони вже впорядковані за шаром (так їх видає Generate).
                    column.Sort((a, b) => cells[a].Position.y.CompareTo(cells[b].Position.y));
                    for (int c = 0; c + 1 < column.Count; c++)
                    {
                        int a = column[c], b = column[c + 1];
                        if (cells[b].Position.y - cells[a].Position.y <= maxRise)
                            links.Add(new FireLink { A = a, B = b, Weight = verticalWeight });
                    }
                }
            }
            return links;
        }

        static (int x, int y, int z) Key(Vector3 p, float cellSize) =>
            (Mathf.RoundToInt(p.x / cellSize), Mathf.RoundToInt((p.y - CellLift) / LayerStep), Mathf.RoundToInt(p.z / cellSize));
    }
}
