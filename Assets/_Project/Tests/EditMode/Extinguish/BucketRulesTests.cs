using FireDemo.Extinguish;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Extinguish
{
    public sealed class BucketRulesTests
    {
        [Test]
        public void SplashPose_RestAtEnds_TipsForwardAtSplash()
        {
            Assert.AreEqual(Vector3.zero, BucketRules.SplashPose(0f).Euler);
            Assert.AreEqual(Vector3.zero, BucketRules.SplashPose(1f).Euler);
            Assert.Less(BucketRules.SplashPose(0.2f).Euler.x, 0f, "замах — горлом до себе");
            Assert.Greater(BucketRules.SplashPose(0.5f).Euler.x, 90f, "перекинуте вперед");
        }

        [Test]
        public void SplashAndScoop_AreContinuous()
        {
            AssertContinuous(BucketRules.SplashPose);
            AssertContinuous(BucketRules.ScoopPose);
        }

        [Test]
        public void Slosh_TiltsAgainstAcceleration_AndSettles()
        {
            Vector2 tilt = Vector2.zero, velocity = Vector2.zero;
            for (int i = 0; i < 30; i++)
                BucketRules.StepSlosh(ref tilt, ref velocity, new Vector2(5f, 0f), 0.02f, 60f, 5f, 2.2f, 22f);
            Assert.Less(tilt.x, 0f, "розгін уперед — вода хлюпає назад");
            for (int i = 0; i < 500; i++)
                BucketRules.StepSlosh(ref tilt, ref velocity, Vector2.zero, 0.02f, 60f, 5f, 2.2f, 22f);
            Assert.Less(tilt.magnitude, 0.5f, "заспокоюється");
        }

        static void AssertContinuous(System.Func<float, BucketRules.Pose> pose)
        {
            var previous = pose(0.0001f);
            for (int i = 1; i < 1000; i++)
            {
                var p = pose(i / 1000f);
                Assert.Less((p.Euler - previous.Euler).magnitude, 15f, $"стрибок кута на t={i / 1000f}");
                Assert.Less((p.Offset - previous.Offset).magnitude, 0.05f, $"стрибок зсуву на t={i / 1000f}");
                previous = p;
            }
            Assert.Less(previous.Euler.magnitude, 1f);
        }
    }
}
