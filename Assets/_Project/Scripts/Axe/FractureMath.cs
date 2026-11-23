using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Axe
{
    /// <summary>
    /// Як розколоти пласку прямокутну річ на опуклі шматки і зробити з шматка об'ємний меш. Чиста логіка.
    /// <list type="bullet">
    /// <item><see cref="Radial"/> — скло: промені від точки удару, кільця тріщин; шматки покривають прямокутник без дір і накладань.</item>
    /// <item><see cref="Strip"/> — бетонна смуга (фасад): розрізи навскіс поперек довгої осі.</item>
    /// <item><see cref="Extrude"/> — опуклий багатокутник → призма з пласкими гранями.</item>
    /// </list>
    /// Координати — у площині шматка (x, y), прямокутник центрований у нулі, якщо не сказано інше.
    /// </summary>
    public static class FractureMath
    {
        const float MinArea = 1e-5f;

        /// <summary>
        /// Скло розміром <paramref name="size"/> (центроване в нулі) б'ється з точки <paramref name="impact"/>:
        /// <paramref name="rays"/> променів-тріщин (≥ 4) і <paramref name="rings"/> кілець (≥ 1). Біля удару — дрібні шматки,
        /// до країв — великі. Повертає опуклі багатокутники (проти годинникової стрілки) у <paramref name="result"/>.
        /// </summary>
        public static List<Vector2[]> Radial(Vector2 size, Vector2 impact, int rays, int rings, System.Random random,
            List<Vector2[]> result = null)
        {
            result ??= new List<Vector2[]>();
            rays = Mathf.Max(4, rays);
            rings = Mathf.Max(1, rings);
            var half = size * 0.5f;
            impact = new Vector2(Mathf.Clamp(impact.x, -half.x, half.x), Mathf.Clamp(impact.y, -half.y, half.y));

            // Найдальший кут — до нього мусить дістати останнє кільце.
            float far = 0f;
            foreach (var corner in new[] { new Vector2(-half.x, -half.y), new Vector2(half.x, -half.y), new Vector2(half.x, half.y), new Vector2(-half.x, half.y) })
                far = Mathf.Max(far, Vector2.Distance(corner, impact));
            far = Mathf.Max(far, 0.01f);

            // Кути променів з розкидом (сусідні не ближче за пів кроку — сектори опуклі).
            float step = 2f * Mathf.PI / rays;
            float start = Next(random) * step;
            var dirs = new Vector2[rays];
            for (int i = 0; i < rays; i++)
            {
                float a = start + step * i + (Next(random) - 0.5f) * step * 0.5f;
                dirs[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }

            // Точки на променях: кільця густіші біля удару; останнє — далеко за прямокутником.
            var points = new Vector2[rays, rings];
            for (int i = 0; i < rays; i++)
            {
                for (int k = 0; k < rings; k++)
                {
                    float r;
                    if (k == rings - 1) r = far * 4f;
                    else
                    {
                        float baseR = far * Mathf.Pow((k + 1f) / rings, 1.6f);
                        r = baseR * (0.75f + 0.5f * Next(random));
                    }
                    points[i, k] = impact + dirs[i] * r;
                }
            }
            // Радіуси мусять зростати вздовж променя.
            for (int i = 0; i < rays; i++)
            for (int k = 1; k < rings; k++)
            {
                float prev = Vector2.Distance(points[i, k - 1], impact);
                float cur = Vector2.Distance(points[i, k], impact);
                if (cur <= prev * 1.05f) points[i, k] = impact + dirs[i] * prev * 1.2f;
            }

            var cell = new List<Vector2>(4);
            for (int i = 0; i < rays; i++)
            {
                int j = (i + 1) % rays;
                for (int k = 0; k < rings; k++)
                {
                    cell.Clear();
                    if (k == 0)
                    {
                        cell.Add(impact);
                        cell.Add(points[i, 0]);
                        cell.Add(points[j, 0]);
                    }
                    else
                    {
                        cell.Add(points[i, k - 1]);
                        cell.Add(points[i, k]);
                        cell.Add(points[j, k]);
                        cell.Add(points[j, k - 1]);
                    }
                    var clipped = ClipToRect(cell, -half, half);
                    if (clipped != null) result.Add(clipped);
                }
            }
            return result;
        }

        /// <summary>
        /// Опуклі багатокутники → трикутники (віяло з випадкової вершини): гострі уламки скла замість «квадратиків»
        /// на краях шибки. Площа зберігається; вироджені трикутники (площа &lt; 1e-5) відкидаються.
        /// </summary>
        public static List<Vector2[]> Triangulate(List<Vector2[]> polygons, System.Random random, List<Vector2[]> result = null)
        {
            result ??= new List<Vector2[]>();
            foreach (var poly in polygons)
            {
                if (poly == null || poly.Length < 3) continue;
                if (poly.Length == 3)
                {
                    result.Add(poly);
                    continue;
                }
                int n = poly.Length;
                int apex = random.Next(n);
                for (int i = 1; i < n - 1; i++)
                {
                    var tri = new[] { poly[apex], poly[(apex + i) % n], poly[(apex + i + 1) % n] };
                    if (Mathf.Abs(Area(tri)) >= MinArea) result.Add(tri);
                }
            }
            return result;
        }

        /// <summary>
        /// Прямокутник <paramref name="rect"/> ріжеться на <paramref name="pieces"/> шматків поперек довшої сторони;
        /// кожен розріз навскіс (зсув країв до <paramref name="slant"/> частки ширини шматка). Опуклі чотирикутники.
        /// </summary>
        public static List<Vector2[]> Strip(Rect rect, int pieces, float slant, System.Random random, List<Vector2[]> result = null)
        {
            result ??= new List<Vector2[]>();
            pieces = Mathf.Max(1, pieces);
            bool alongX = rect.width >= rect.height;
            float length = alongX ? rect.width : rect.height;
            float pieceLength = length / pieces;

            // Розріз i (між шматками i-1 та i): позиції на двох довгих краях.
            var cutA = new float[pieces + 1];
            var cutB = new float[pieces + 1];
            cutA[0] = cutB[0] = 0f;
            cutA[pieces] = cutB[pieces] = length;
            for (int i = 1; i < pieces; i++)
            {
                float center = pieceLength * i + (Next(random) - 0.5f) * pieceLength * 0.3f;
                float tilt = (Next(random) - 0.5f) * 2f * slant * pieceLength * 0.5f;
                cutA[i] = center - tilt;
                cutB[i] = center + tilt;
            }

            Vector2 At(float along, bool sideB) => alongX
                ? new Vector2(rect.xMin + along, sideB ? rect.yMax : rect.yMin)
                : new Vector2(sideB ? rect.xMin : rect.xMax, rect.yMin + along);

            for (int i = 0; i < pieces; i++)
            {
                var poly = new[] { At(cutA[i], false), At(cutA[i + 1], false), At(cutB[i + 1], true), At(cutB[i], true) };
                MakeCounterClockwise(poly);
                if (Mathf.Abs(Area(poly)) > MinArea) result.Add(poly);
            }
            return result;
        }

        /// <summary>Площа зі знаком (додатна — проти годинникової стрілки).</summary>
        public static float Area(IReadOnlyList<Vector2> poly)
        {
            float a = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                var q = poly[(i + 1) % poly.Count];
                a += p.x * q.y - q.x * p.y;
            }
            return a * 0.5f;
        }

        /// <summary>Центр мас багатокутника.</summary>
        public static Vector2 Centroid(IReadOnlyList<Vector2> poly)
        {
            float a = 0f;
            var c = Vector2.zero;
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i];
                var q = poly[(i + 1) % poly.Count];
                float cross = p.x * q.y - q.x * p.y;
                a += cross;
                c += (p + q) * cross;
            }
            if (Mathf.Abs(a) < 1e-9f)
            {
                foreach (var p in poly) c += p;
                return c / Mathf.Max(1, poly.Count);
            }
            return c / (3f * a);
        }

        /// <summary>
        /// Опуклий багатокутник (у площині xy) → призма товщиною <paramref name="thickness"/> по z (від −t/2 до t/2),
        /// зсунута так, що центр мас — у нулі. Пласкі грані: свої вершини й нормалі на кожну грань.
        /// Повертає зсув (центр мас багатокутника) — де стоїть шматок у площині.
        /// </summary>
        public static Vector2 Extrude(IReadOnlyList<Vector2> poly, float thickness, List<Vector3> vertices, List<Vector3> normals,
            List<int> triangles)
        {
            vertices.Clear();
            normals.Clear();
            triangles.Clear();
            int n = poly.Count;
            var center = Centroid(poly);
            var local = new Vector2[n];
            for (int i = 0; i < n; i++) local[i] = poly[i] - center;
            if (Area(local) < 0f) System.Array.Reverse(local);
            float h = thickness * 0.5f;

            // Лицьові грані: віялом.
            AddCap(local, -h, Vector3.back, vertices, normals, triangles);
            AddCap(local, h, Vector3.forward, vertices, normals, triangles);

            // Бічні грані.
            for (int i = 0; i < n; i++)
            {
                var a = local[i];
                var b = local[(i + 1) % n];
                var edge = b - a;
                if (edge.sqrMagnitude < 1e-12f) continue;
                var normal = new Vector3(edge.y, -edge.x, 0f).normalized;
                AddQuad(new Vector3(a.x, a.y, -h), new Vector3(b.x, b.y, -h), new Vector3(b.x, b.y, h), new Vector3(a.x, a.y, h),
                    normal, vertices, normals, triangles);
            }
            return center;
        }

        static void AddCap(Vector2[] poly, float z, Vector3 normal, List<Vector3> vertices, List<Vector3> normals, List<int> triangles)
        {
            int first = vertices.Count;
            foreach (var p in poly)
            {
                vertices.Add(new Vector3(p.x, p.y, z));
                normals.Add(normal);
            }
            for (int i = 1; i < poly.Length - 1; i++)
                AddTriangle(first, first + i, first + i + 1, normal, vertices, triangles);
        }

        static void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, List<Vector3> vertices, List<Vector3> normals,
            List<int> triangles)
        {
            int first = vertices.Count;
            vertices.Add(a);
            vertices.Add(b);
            vertices.Add(c);
            vertices.Add(d);
            for (int i = 0; i < 4; i++) normals.Add(normal);
            AddTriangle(first, first + 1, first + 2, normal, vertices, triangles);
            AddTriangle(first, first + 2, first + 3, normal, vertices, triangles);
        }

        // Unity: лицьова грань — та, у якої cross(b−a, c−a) дивиться вздовж нормалі. Перевертаємо, якщо ні.
        static void AddTriangle(int a, int b, int c, Vector3 normal, List<Vector3> vertices, List<int> triangles)
        {
            var cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            triangles.Add(a);
            if (Vector3.Dot(cross, normal) >= 0f)
            {
                triangles.Add(b);
                triangles.Add(c);
            }
            else
            {
                triangles.Add(c);
                triangles.Add(b);
            }
        }

        /// <summary>Обрізати опуклий багатокутник прямокутником (Сатерленд — Ходжмен). null — нічого не лишилось.</summary>
        public static Vector2[] ClipToRect(IReadOnlyList<Vector2> poly, Vector2 min, Vector2 max)
        {
            var current = new List<Vector2>(poly);
            current = ClipEdge(current, p => p.x - min.x);
            current = ClipEdge(current, p => max.x - p.x);
            current = ClipEdge(current, p => p.y - min.y);
            current = ClipEdge(current, p => max.y - p.y);
            if (current.Count < 3) return null;
            var result = current.ToArray();
            MakeCounterClockwise(result);
            return Mathf.Abs(Area(result)) > MinArea ? result : null;
        }

        // Лишає частину, де inside(p) ≥ 0.
        static List<Vector2> ClipEdge(List<Vector2> poly, System.Func<Vector2, float> inside)
        {
            var output = new List<Vector2>(poly.Count + 2);
            if (poly.Count == 0) return output;
            var prev = poly[poly.Count - 1];
            float prevD = inside(prev);
            foreach (var cur in poly)
            {
                float curD = inside(cur);
                if (curD >= 0f)
                {
                    if (prevD < 0f) output.Add(Vector2.Lerp(prev, cur, prevD / (prevD - curD)));
                    output.Add(cur);
                }
                else if (prevD >= 0f) output.Add(Vector2.Lerp(prev, cur, prevD / (prevD - curD)));
                prev = cur;
                prevD = curD;
            }
            return output;
        }

        static void MakeCounterClockwise(Vector2[] poly)
        {
            if (Area(poly) < 0f) System.Array.Reverse(poly);
        }

        static float Next(System.Random random) => random != null ? (float)random.NextDouble() : 0.5f;
    }
}
