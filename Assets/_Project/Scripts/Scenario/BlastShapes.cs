using System.Collections.Generic;
using UnityEngine;

namespace FireDemo.Scenario
{
    /// <summary>
    /// Меші мультяшного вибуху без сторонніх асетів. Чиста логіка (списки вершин і трикутників).
    /// <list type="bullet">
    /// <item><see cref="Lumpy"/> — «пом'ята» куля: сфера з горбами й западинами (рваний силует клубу).</item>
    /// <item><see cref="Spike"/> — язик полум'я: гострий конус з рваною основою, основа в нулі, вістря на +z.</item>
    /// </list>
    /// </summary>
    public static class BlastShapes
    {
        /// <summary>
        /// Куля радіуса ~0.5 (діаметр ~1, як у вбудованої сфери) з <paramref name="lumps"/> горбами: радіус у кожному
        /// напрямку = 0.5 · (1 + горби − западини), у межах 0.5 · [1 − depth, 1 + depth].
        /// </summary>
        public static void Lumpy(int seed, int lumps, float depth, List<Vector3> vertices, List<int> triangles,
            int rings = 10, int segments = 16)
        {
            vertices.Clear();
            triangles.Clear();
            var random = new System.Random(seed);
            var dirs = new Vector3[Mathf.Max(1, lumps)];
            var weights = new float[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
            {
                dirs[i] = RandomDirection(random);
                // Чергуються горби (+) і западини (−).
                weights[i] = (i % 3 == 2 ? -0.6f : 1f) * (0.5f + 0.5f * (float)random.NextDouble());
            }

            float Radius(Vector3 dir)
            {
                float r = 0f;
                for (int i = 0; i < dirs.Length; i++)
                {
                    float d = Mathf.Max(0f, Vector3.Dot(dir, dirs[i]));
                    r += weights[i] * d * d * d * d;
                }
                return 0.5f * (1f + Mathf.Clamp(r, -1f, 1f) * depth);
            }

            // Полюси + кільця (UV-сфера).
            vertices.Add(Vector3.up * Radius(Vector3.up));
            for (int ring = 1; ring < rings; ring++)
            {
                float theta = Mathf.PI * ring / rings;
                for (int s = 0; s < segments; s++)
                {
                    float phi = 2f * Mathf.PI * s / segments;
                    var dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    vertices.Add(dir * Radius(dir));
                }
            }
            vertices.Add(Vector3.down * Radius(Vector3.down));
            int bottom = vertices.Count - 1;

            for (int s = 0; s < segments; s++)
            {
                int next = (s + 1) % segments;
                Tri(triangles, 0, 1 + next, 1 + s);
                int last = 1 + (rings - 2) * segments;
                Tri(triangles, bottom, last + s, last + next);
            }
            for (int ring = 0; ring < rings - 2; ring++)
            {
                int a = 1 + ring * segments, b = a + segments;
                for (int s = 0; s < segments; s++)
                {
                    int next = (s + 1) % segments;
                    Tri(triangles, a + s, a + next, b + s);
                    Tri(triangles, a + next, b + next, b + s);
                }
            }
            OrientOutward(vertices, triangles, Vector3.zero);
        }

        /// <summary>
        /// Язик полум'я: <paramref name="sides"/> граней, основа радіуса ~0.5 у площині z = 0 з рваним краєм
        /// (зуби до <paramref name="jag"/>), вістря в (0, 0, 1) з невеликим зламом убік.
        /// </summary>
        public static void Spike(int seed, int sides, float jag, List<Vector3> vertices, List<int> triangles)
        {
            vertices.Clear();
            triangles.Clear();
            var random = new System.Random(seed);
            sides = Mathf.Max(3, sides);
            // Злам посередині — язик не ідеально прямий.
            var bend = new Vector3(((float)random.NextDouble() - 0.5f) * 0.3f, ((float)random.NextDouble() - 0.5f) * 0.3f, 0.5f);
            vertices.Add(new Vector3(0f, 0f, 1f));
            for (int i = 0; i < sides; i++)
            {
                float a = 2f * Mathf.PI * i / sides;
                float r = 0.5f * (i % 2 == 0 ? 1f : 1f - jag * (float)random.NextDouble());
                vertices.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
            }
            int mid = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                var b = vertices[1 + i];
                vertices.Add(bend + new Vector3(b.x, b.y, 0f) * 0.45f);
            }
            vertices.Add(Vector3.zero);
            int center = vertices.Count - 1;
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                // Основа → злам → вістря.
                Tri(triangles, 1 + i, mid + i, 1 + j);
                Tri(triangles, 1 + j, mid + i, mid + j);
                Tri(triangles, mid + i, 0, mid + j);
                // Денце.
                Tri(triangles, center, 1 + i, 1 + j);
            }
            OrientOutward(vertices, triangles, new Vector3(0f, 0f, 0.25f));
        }

        /// <summary>
        /// Розвертає трикутники так, щоб лицьовий бік (Unity: cross(b−a, c−a)) дивився від <paramref name="inside"/>.
        /// Форма має бути «зіркою» відносно цієї точки.
        /// </summary>
        public static void OrientOutward(List<Vector3> vertices, List<int> triangles, Vector3 inside)
        {
            for (int t = 0; t < triangles.Count; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];
                var normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, (a + b + c) / 3f - inside) < 0f)
                    (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
            }
        }

        static void Tri(List<int> triangles, int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        static Vector3 RandomDirection(System.Random random)
        {
            float z = (float)random.NextDouble() * 2f - 1f;
            float a = (float)random.NextDouble() * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(r * Mathf.Cos(a), r * Mathf.Sin(a), z);
        }
    }
}
