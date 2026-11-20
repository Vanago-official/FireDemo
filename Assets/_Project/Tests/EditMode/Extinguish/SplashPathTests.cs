using FireDemo.Extinguish;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Extinguish
{
    public class SplashPathTests
    {
        [Test]
        public void PositionAt_FollowsBallisticArc()
        {
            var p = SplashPath.PositionAt(Vector3.zero, new Vector3(0f, 2f, 4f), 10f, 1f);
            // z = 4·1, y = 2·1 − ½·10·1² = −3.
            Assert.AreEqual(4f, p.z, 1e-4f);
            Assert.AreEqual(-3f, p.y, 1e-4f);
        }

        [Test]
        public void Sample_StartsAtOriginAndRespectsLimits()
        {
            var points = new Vector3[8];
            var origin = new Vector3(1f, 2f, 3f);
            int count = SplashPath.Sample(origin, Vector3.forward, 9.81f, 0.1f, 0.5f, points);
            Assert.AreEqual(6, count);
            Assert.AreEqual(origin, points[0]);

            // Буфер менший за кількість кроків — не виходимо за межі.
            Assert.AreEqual(8, SplashPath.Sample(origin, Vector3.forward, 9.81f, 0.01f, 5f, points));
            Assert.AreEqual(0, SplashPath.Sample(origin, Vector3.forward, 9.81f, 0f, 1f, points));
        }

        [Test]
        public void Sample_FallsDown()
        {
            var points = new Vector3[16];
            int count = SplashPath.Sample(Vector3.zero, new Vector3(0f, 1f, 5f), 9.81f, 0.1f, 1f, points);
            Assert.Less(points[count - 1].y, 0f);
            Assert.Greater(points[count - 1].z, points[1].z);
        }
    }
}
