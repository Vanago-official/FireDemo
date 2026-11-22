using System.Collections.Generic;
using FireDemo.Electric;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Electric
{
    public class LightningPathTests
    {
        [Test]
        public void Endpoints_Kept_AndPointCountIsPowerOfTwoPlusOne()
        {
            var points = new List<Vector3>();
            LightningPath.Build(points, Vector3.zero, new Vector3(4f, 0f, 0f), 4, 0.3f, new System.Random(1));
            Assert.AreEqual(17, points.Count);
            Assert.AreEqual(Vector3.zero, points[0]);
            Assert.AreEqual(new Vector3(4f, 0f, 0f), points[16]);
        }

        [Test]
        public void Offset_BoundedByJitter()
        {
            var points = new List<Vector3>();
            float length = 10f, jitter = 0.3f;
            LightningPath.Build(points, Vector3.zero, new Vector3(length, 0f, 0f), 6, jitter, new System.Random(7));
            // Сума зсувів усіх рівнів: L·j·(1 + 1/2 + 1/4 + …) < 2·L·j.
            foreach (var p in points)
                Assert.Less(new Vector2(p.y, p.z).magnitude, 2f * length * jitter + 1e-3f);
        }

        [Test]
        public void Plane_KeepsPointsInPlane()
        {
            var points = new List<Vector3>();
            LightningPath.Build(points, Vector3.zero, new Vector3(100f, 50f, 0f), 5, 0.4f, new System.Random(3), Vector3.forward);
            foreach (var p in points) Assert.AreEqual(0f, p.z, 1e-4f);
        }

        [Test]
        public void ZeroJitter_IsStraight()
        {
            var points = new List<Vector3>();
            LightningPath.Build(points, Vector3.zero, new Vector3(0f, 2f, 0f), 3, 0f, new System.Random(5));
            foreach (var p in points) Assert.AreEqual(0f, p.x, 1e-5f);
        }
    }
}
