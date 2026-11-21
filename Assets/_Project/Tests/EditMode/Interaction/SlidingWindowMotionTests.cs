using FireDemo.Interaction;
using NUnit.Framework;

namespace FireDemo.Tests.Interaction
{
    public class SlidingWindowMotionTests
    {
        [Test]
        public void Target_OpenIsTravel_ClosedIsZero()
        {
            Assert.AreEqual(1.2f, SlidingWindowMotion.Target(true, 1.2f), 1e-5f);
            Assert.AreEqual(0f, SlidingWindowMotion.Target(false, 1.2f), 1e-5f);
        }

        [Test]
        public void Step_ReachesTargetWithoutOvershoot()
        {
            float offset = 0f;
            for (int i = 0; i < 200; i++)
            {
                offset = SlidingWindowMotion.Step(offset, 1.2f, 1.6f, 0.02f);
                Assert.LessOrEqual(offset, 1.2f + 1e-5f);
            }
            Assert.AreEqual(1.2f, offset, 1e-4f);
        }

        [Test]
        public void Step_SlowsNearTarget()
        {
            float far = SlidingWindowMotion.Step(0f, 1.2f, 1.6f, 0.02f);
            float near = SlidingWindowMotion.Step(1.15f, 1.2f, 1.6f, 0.02f) - 1.15f;
            Assert.Less(near, far);
        }
    }
}
