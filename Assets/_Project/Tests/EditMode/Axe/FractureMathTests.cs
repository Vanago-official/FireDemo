using System.Collections.Generic;
using FireDemo.Axe;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Axe
{
    public class FractureMathTests
    {
        static float TotalArea(List<Vector2[]> polygons)
        {
            float sum = 0f;
            foreach (var p in polygons) sum += FractureMath.Area(p);
            return sum;
        }

        static void AssertConvexCcw(Vector2[] poly)
        {
            Assert.GreaterOrEqual(poly.Length, 3);
            Assert.Greater(FractureMath.Area(poly), 0f, "Проти годинникової стрілки");
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Length];
                var c = poly[(i + 2) % poly.Length];
                float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                Assert.GreaterOrEqual(cross, -1e-5f, "Опуклий");
            }
        }

        [Test]
        public void Radial_CoversPaneExactly_WithConvexPieces([Values(1, 2, 3, 4, 5)] int seed)
        {
            var size = new Vector2(1.6f, 1.1f);
            var random = new System.Random(seed);
            var impact = new Vector2((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f);
            var pieces = FractureMath.Radial(size, impact, 7, 3, random);

            Assert.Greater(pieces.Count, 7);
            Assert.AreEqual(size.x * size.y, TotalArea(pieces), 1e-3f, "Шматки покривають шибку без дір і накладань");
            foreach (var p in pieces)
            {
                AssertConvexCcw(p);
                foreach (var v in p)
                {
                    Assert.LessOrEqual(Mathf.Abs(v.x), size.x * 0.5f + 1e-4f);
                    Assert.LessOrEqual(Mathf.Abs(v.y), size.y * 0.5f + 1e-4f);
                }
            }
        }

        [Test]
        public void Radial_ImpactInCorner_StillCovers()
        {
            var size = new Vector2(2f, 1f);
            var pieces = FractureMath.Radial(size, new Vector2(5f, -5f), 5, 2, new System.Random(3));
            Assert.AreEqual(2f, TotalArea(pieces), 1e-3f);
        }

        [Test]
        public void Strip_CoversRect_WithConvexQuads()
        {
            var rect = new Rect(5f, 0f, 0.42f, 3.6f);
            var pieces = FractureMath.Strip(rect, 3, 0.7f, new System.Random(9));
            Assert.AreEqual(3, pieces.Count);
            Assert.AreEqual(rect.width * rect.height, TotalArea(pieces), 1e-4f);
            foreach (var p in pieces) AssertConvexCcw(p);
        }

        [Test]
        public void Extrude_CentersOnCentroid_AndFacesPointOutward()
        {
            var square = new[] { new Vector2(1f, 1f), new Vector2(3f, 1f), new Vector2(3f, 2f), new Vector2(1f, 2f) };
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            var center = FractureMath.Extrude(square, 0.2f, vertices, normals, triangles);

            Assert.AreEqual(2f, center.x, 1e-5f);
            Assert.AreEqual(1.5f, center.y, 1e-5f);
            Assert.AreEqual(4 + 4 + 4 * 4, vertices.Count, "Дві кришки + чотири бічні грані");
            Assert.AreEqual((2 + 2 + 4 * 2) * 3, triangles.Count);
            for (int t = 0; t < triangles.Count; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];
                var cross = Vector3.Cross(b - a, c - a);
                Assert.Greater(Vector3.Dot(cross, normals[triangles[t]]), 0f, "Грань дивиться вздовж своєї нормалі");
                // Нормаль — назовні від центру призми.
                Assert.Greater(Vector3.Dot((a + b + c) / 3f, normals[triangles[t]]), 0f);
            }
        }

        [Test]
        public void Triangulate_OnlyTriangles_AreaKept()
        {
            var random = new System.Random(7);
            var cells = FractureMath.Radial(new Vector2(1.2f, 1.6f), new Vector2(0.1f, -0.2f), 7, 3, random);
            float before = 0f;
            foreach (var c in cells) before += Mathf.Abs(FractureMath.Area(c));
            var tris = FractureMath.Triangulate(cells, random);
            float after = 0f;
            foreach (var t in tris)
            {
                Assert.AreEqual(3, t.Length);
                Assert.Greater(FractureMath.Area(t), 0f, "трикутник проти годинникової стрілки");
                after += FractureMath.Area(t);
            }
            Assert.Greater(tris.Count, cells.Count);
            Assert.AreEqual(before, after, 1e-3f);
        }
    }
}
