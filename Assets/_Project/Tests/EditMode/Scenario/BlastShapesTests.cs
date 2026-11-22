using System.Collections.Generic;
using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class BlastShapesTests
    {
        static void AssertOutward(List<Vector3> vertices, List<int> triangles, Vector3 inside)
        {
            Assert.AreEqual(0, triangles.Count % 3);
            for (int t = 0; t < triangles.Count; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];
                Assert.GreaterOrEqual(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside), 0f,
                    "Лицьовий бік — назовні (контур рендерить задні грані)");
            }
        }

        [Test]
        public void Lumpy_IsRagged_WithinDepth()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            BlastShapes.Lumpy(7, 9, 0.5f, vertices, triangles);
            float min = float.MaxValue, max = 0f;
            foreach (var v in vertices)
            {
                min = Mathf.Min(min, v.magnitude);
                max = Mathf.Max(max, v.magnitude);
            }
            Assert.GreaterOrEqual(min, 0.25f - 1e-4f);
            Assert.LessOrEqual(max, 0.75f + 1e-4f);
            Assert.Greater(max - min, 0.1f, "Не куля — горби й западини");
            AssertOutward(vertices, triangles, Vector3.zero);
        }

        [Test]
        public void Lumpy_DifferentSeeds_DifferentShapes()
        {
            var a = new List<Vector3>();
            var b = new List<Vector3>();
            var t = new List<int>();
            BlastShapes.Lumpy(1, 9, 0.5f, a, t);
            BlastShapes.Lumpy(2, 9, 0.5f, b, t);
            Assert.AreEqual(a.Count, b.Count);
            Assert.AreNotEqual(a[5], b[5]);
        }

        [Test]
        public void Spike_PointsAlongZ_FromBase()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            BlastShapes.Spike(3, 7, 0.5f, vertices, triangles);
            Assert.AreEqual(new Vector3(0f, 0f, 1f), vertices[0], "Вістря");
            foreach (var v in vertices)
            {
                Assert.GreaterOrEqual(v.z, -1e-5f);
                Assert.LessOrEqual(v.z, 1f + 1e-5f);
            }
            AssertOutward(vertices, triangles, new Vector3(0f, 0f, 0.25f));
        }
    }
}
