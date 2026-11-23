using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public sealed class SlipRulesTests
    {
        [Test]
        public void Walking_NeverSlips()
        {
            Assert.IsFalse(SlipRules.ShouldSlip(new Vector3(3f, 0f, 0f), 5.5f, 5f, 1f, 0f));
        }

        [Test]
        public void Running_SlipsByChance()
        {
            var run = new Vector3(0f, -2f, 7f);
            Assert.IsTrue(SlipRules.ShouldSlip(run, 5.5f, 0.15f, 0.1f, 0.01f));
            Assert.IsFalse(SlipRules.ShouldSlip(run, 5.5f, 0.15f, 0.1f, 0.5f));
        }

        [Test]
        public void Entry_SlipsOnlyOnStepIn()
        {
            var walk = new Vector3(3f, 0f, 0f);
            Assert.IsTrue(SlipRules.ShouldSlipOnEntry(false, true, walk, 2f, 0.75f, 0.5f));
            Assert.IsFalse(SlipRules.ShouldSlipOnEntry(false, true, walk, 2f, 0.75f, 0.8f), "25% — устояв");
            Assert.IsFalse(SlipRules.ShouldSlipOnEntry(true, true, walk, 2f, 0.75f, 0f), "уже в калюжі — без повторних перевірок");
            Assert.IsFalse(SlipRules.ShouldSlipOnEntry(false, false, walk, 2f, 0.75f, 0f));
            Assert.IsFalse(SlipRules.ShouldSlipOnEntry(false, true, new Vector3(0.5f, -3f, 0f), 2f, 0.75f, 0f), "стоїть / падає — ні");
        }

        [Test]
        public void Boost_MultipliesAndAddsAlongMotion()
        {
            var impulse = SlipRules.BoostImpulse(new Vector3(0f, -1f, 3f), 2f, 4f, 2.5f);
            Assert.AreEqual(0f, impulse.x, 1e-4f);
            Assert.AreEqual(10f, impulse.z, 1e-4f);
            Assert.AreEqual(2.5f, impulse.y, 1e-4f);
            Assert.AreEqual(2.5f, SlipRules.BoostImpulse(Vector3.zero, 2f, 4f, 2.5f).magnitude, 1e-4f);
        }

        [Test]
        public void Impulse_CarriesForwardAndUp()
        {
            var impulse = SlipRules.SlipImpulse(new Vector3(0f, -1f, 6f), 1.5f, 2f);
            Assert.AreEqual(9f, impulse.z, 1e-4f);
            Assert.AreEqual(2f, impulse.y, 1e-4f);
        }
    }
}
