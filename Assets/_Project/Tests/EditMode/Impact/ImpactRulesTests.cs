using FireDemo.Impact;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Impact
{
    public class ImpactRulesTests
    {
        ImpactConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<ImpactConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void SlowContact_IsNotHit()
        {
            Assert.IsFalse(ImpactRules.IsHit(_config.MinImpactSpeed - 0.1f, _config));
            Assert.IsTrue(ImpactRules.IsHit(_config.MinImpactSpeed, _config));
        }

        [Test]
        public void Damage_GrowsWithImpulse_AndIsCapped()
        {
            Assert.AreEqual(0f, ImpactRules.PlayerDamage(_config.PlayerDamageThreshold, _config));
            Assert.AreEqual(10f * _config.DamagePerImpulse, ImpactRules.PlayerDamage(_config.PlayerDamageThreshold + 10f, _config), 1e-4f);
            Assert.AreEqual(_config.MaxDamage, ImpactRules.PlayerDamage(1000f, _config));
        }

        [Test]
        public void StrongHit_Knocks()
        {
            Assert.IsFalse(ImpactRules.Knocks(_config.KnockImpulseThreshold - 1f, _config));
            Assert.IsTrue(ImpactRules.Knocks(_config.KnockImpulseThreshold, _config));
        }

        [Test]
        public void HitCount_ScalesWithImpulse_Capped_ZeroMeansNever()
        {
            Assert.AreEqual(0, ImpactRules.HitCount(8f, 10f, 3));
            Assert.AreEqual(1, ImpactRules.HitCount(12f, 10f, 3));
            Assert.AreEqual(2, ImpactRules.HitCount(25f, 10f, 3));
            Assert.AreEqual(3, ImpactRules.HitCount(1000f, 10f, 3));
            Assert.AreEqual(0, ImpactRules.HitCount(1000f, 0f, 3));
        }

        [Test]
        public void Thrower_ProtectedWhileHeld_AndDuringGrace()
        {
            Assert.IsFalse(ImpactRules.CanHitPlayer(1, 1, true, 10f, 0.3f));
            Assert.IsFalse(ImpactRules.CanHitPlayer(1, 1, false, 0.1f, 0.3f));
            Assert.IsTrue(ImpactRules.CanHitPlayer(1, 1, false, 0.5f, 0.3f));
            Assert.IsTrue(ImpactRules.CanHitPlayer(2, 1, true, 0f, 0.3f));
        }

        [Test]
        public void KnockVelocity_IsHorizontalPlusLift()
        {
            var v = ImpactRules.KnockVelocity(new Vector3(0f, -5f, 2f), 4f);
            Assert.AreEqual(4f, v.magnitude, 1e-4f);
            Assert.Greater(v.z, 0f);
            Assert.Greater(v.y, 0f);
        }

        [Test]
        public void Bump_NeedsSpeed_AndCooldown()
        {
            Assert.IsTrue(ImpactRules.BumpKnocks(_config.BumpKnockSpeed, 100f, _config));
            Assert.IsFalse(ImpactRules.BumpKnocks(_config.BumpKnockSpeed - 0.5f, 100f, _config));
            Assert.IsFalse(ImpactRules.BumpKnocks(_config.BumpKnockSpeed, 0.1f, _config));
        }

        [Test]
        public void RestingItem_PlayerRunsIntoIt_NoApproach()
        {
            Assert.AreEqual(0f, ImpactRules.ApproachSpeed(Vector3.zero, Vector3.forward), 1e-5f);
        }

        [Test]
        public void ItemFlyingAway_NoApproach()
        {
            Assert.AreEqual(0f, ImpactRules.ApproachSpeed(new Vector3(0f, 0f, -6f), Vector3.forward), 1e-5f);
        }

        [Test]
        public void ThrownItem_ApproachIsSpeedTowardPlayer()
        {
            Assert.AreEqual(6f, ImpactRules.ApproachSpeed(new Vector3(0f, 0f, 6f), new Vector3(0f, 0.5f, 2f)), 1e-4f);
        }

        [Test]
        public void FallingItem_CountsDownwardSpeed()
        {
            Assert.AreEqual(5f, ImpactRules.ApproachSpeed(new Vector3(0f, -5f, 0f), Vector3.zero), 1e-4f);
        }
    }
}
