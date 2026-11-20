using FireDemo.Health;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Health
{
    public class FallRulesTests
    {
        HealthConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<HealthConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void SoftLanding_NoDamage()
        {
            Assert.AreEqual(0f, FallRules.Damage(_config.FallDamageMinSpeed - 0.1f, _config));
            Assert.IsFalse(FallRules.Knocks(_config.FallDamageMinSpeed, _config));
        }

        [Test]
        public void HardLanding_DamagesPerSpeed()
        {
            float d = FallRules.Damage(_config.FallDamageMinSpeed + 2f, _config);
            Assert.AreEqual(2f * _config.FallDamagePerSpeed, d, 1e-4f);
        }

        [Test]
        public void VeryHard_Knocks_AndReportedSpeedIsCapped()
        {
            Assert.IsTrue(FallRules.Knocks(_config.FallKnockSpeed, _config));
            float capped = FallRules.Damage(_config.FallMaxReportedSpeed, _config);
            Assert.AreEqual(capped, FallRules.Damage(1000f, _config));
        }
    }
}
