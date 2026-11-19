using FireDemo.UI;
using NUnit.Framework;

namespace FireDemo.Tests.UI
{
    public class FpsMeterTests
    {
        [Test]
        public void BeforeInterval_NoUpdate()
        {
            var meter = new FpsMeter(0.5f);
            Assert.IsFalse(meter.Tick(0.1f));
            Assert.AreEqual(0f, meter.Fps);
        }

        [Test]
        public void SteadyFrames_GiveAverage()
        {
            var meter = new FpsMeter(0.5f);
            bool updated = false;
            for (int i = 0; i < 30; i++) updated |= meter.Tick(1f / 60f);
            Assert.IsTrue(updated);
            Assert.AreEqual(60f, meter.Fps, 0.5f);
        }

        [Test]
        public void WorstFrame_IsReported()
        {
            var meter = new FpsMeter(0.5f);
            meter.Tick(0.01f);
            meter.Tick(0.1f);
            meter.Tick(0.4f);
            Assert.AreEqual(400f, meter.WorstFrameMs, 1e-3f);
        }

        [Test]
        public void InvalidInterval_FallsBackToDefault()
        {
            var meter = new FpsMeter(0f);
            Assert.IsFalse(meter.Tick(0.4f));
            Assert.IsTrue(meter.Tick(0.2f));
        }
    }
}
