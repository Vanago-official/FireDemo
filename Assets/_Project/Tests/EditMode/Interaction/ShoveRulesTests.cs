using FireDemo.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Interaction
{
    public class ShoveRulesTests
    {
        [Test]
        public void Closing_TakesLargerOfMomentumAndIntent()
        {
            float c = ShoveRules.ClosingSpeed(new Vector3(0, 0, 1), new Vector3(0, 0, 4), Vector3.zero, Vector3.forward);
            Assert.AreEqual(4f, c, 1e-4f);
        }

        [Test]
        public void Closing_SubtractsTargetVelocity()
        {
            float c = ShoveRules.ClosingSpeed(new Vector3(0, 0, 5), Vector3.zero, new Vector3(0, 0, 2), Vector3.forward);
            Assert.AreEqual(3f, c, 1e-4f);
        }

        [Test]
        public void LightBody_GetsPlayerSpeed()
        {
            var i = ShoveRules.Impulse(2f, 5f, Vector3.forward, 40f, 0.3f);
            Assert.AreEqual(10f, i.z, 1e-4f);
        }

        [Test]
        public void HeavyBody_LimitedByStrength()
        {
            var i = ShoveRules.Impulse(100f, 5f, Vector3.forward, 40f, 0.3f);
            Assert.AreEqual(40f, i.magnitude, 1e-4f);
        }

        [Test]
        public void Slow_NoShove()
        {
            Assert.AreEqual(Vector3.zero, ShoveRules.Impulse(2f, 0.1f, Vector3.forward, 40f, 0.3f));
        }
    }
}
