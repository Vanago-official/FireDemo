using FireDemo.Intro;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Intro
{
    public class CrowdRulesTests
    {
        static CrowdWalker Walker(float laneX = 9f, float z0 = -10f, float z1 = 10f) => new()
        {
            LaneX = laneX, MinZ = z0, MaxZ = z1, WalkSpeed = 1f, RunSpeed = 6f, Phase = 0f, Freeze = 0.8f,
        };

        [Test]
        public void Walk_PingPongs_WithinBounds()
        {
            var w = Walker();
            for (float t = 0f; t < 100f; t += 0.37f)
            {
                var p = CrowdRules.WalkPosition(w, t, out var v);
                Assert.That(p.z, Is.InRange(-10f - 1e-3f, 10f + 1e-3f));
                Assert.AreEqual(9f, p.x, 1e-5f);
                Assert.AreEqual(1f, Mathf.Abs(v.z), 1e-5f);
            }
            Assert.AreEqual(-5f, CrowdRules.WalkPosition(w, 5f, out _).z, 1e-4f, "Іде від MinZ");
            Assert.AreEqual(5f, CrowdRules.WalkPosition(w, 25f, out var back).z, 1e-4f, "Розвернувся біля MaxZ");
            Assert.Less(back.z, 0f);
        }

        [Test]
        public void Alert_Freezes_ThenRunsAwayFromImpact_ThenGone()
        {
            var w = Walker();
            float alert = 15f; // z на тривозі = 5 (повертається від MaxZ)
            var before = CrowdRules.Walker(w, 14f, alert, 0f, 48f);
            Assert.AreEqual(CrowdState.Walk, before.State);

            var frozen = CrowdRules.Walker(w, 15.5f, alert, 0f, 48f);
            Assert.AreEqual(CrowdState.Freeze, frozen.State);
            Assert.AreEqual(5f, frozen.Position.z, 1e-4f, "Завмер, де застала тривога");

            var running = CrowdRules.Walker(w, 17f, alert, 0f, 48f);
            Assert.AreEqual(CrowdState.Run, running.State);
            Assert.Greater(running.Position.z, 5f, "Тікає геть від місця влучання (z = 0)");
            Assert.AreEqual(6f, running.Velocity.magnitude, 1e-4f);

            var gone = CrowdRules.Walker(w, 40f, alert, 0f, 48f);
            Assert.AreEqual(CrowdState.Gone, gone.State);
        }

        [Test]
        public void NoAlert_KeepsWalking()
        {
            var pose = CrowdRules.Walker(Walker(), 1000f, float.PositiveInfinity, 0f, 48f);
            Assert.AreEqual(CrowdState.Walk, pose.State);
        }

        [Test]
        public void Runner_WaitsInside_ThenRunsToStreet_ThenAlongIt()
        {
            var r = new CrowdRunner
            {
                Start = new Vector3(11f, 0f, 0f), Waypoint = new Vector3(2f, 0f, 2f), StartTime = 20f, RunSpeed = 5f,
            };
            Assert.AreEqual(CrowdState.Waiting, CrowdRules.Runner(r, 19f, 48f).State);
            var first = CrowdRules.Runner(r, 20.5f, 48f);
            Assert.AreEqual(CrowdState.Run, first.State);
            Assert.Less(first.Position.x, 11f, "Вибігає на вулицю");
            var second = CrowdRules.Runner(r, 24f, 48f);
            Assert.AreEqual(CrowdState.Run, second.State);
            Assert.AreEqual(2f, second.Position.x, 1e-3f, "Далі — уздовж вулиці");
            Assert.Greater(second.Position.z, 2f);
            Assert.AreEqual(CrowdState.Gone, CrowdRules.Runner(r, 60f, 48f).State);
        }
    }
}
