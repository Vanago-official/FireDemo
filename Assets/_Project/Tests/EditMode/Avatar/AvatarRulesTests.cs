using FireDemo.Avatar;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Avatar
{
    public class AvatarRulesTests
    {
        [Test]
        public void AdvancePhase_FullStride_IsFullCycle()
        {
            float phase = AvatarRules.AdvancePhase(1f, 1.5f, 1.5f);
            Assert.AreEqual(1f, phase, 1e-4f);
        }

        [Test]
        public void AdvancePhase_StaysInRange()
        {
            float phase = AvatarRules.AdvancePhase(6f, 10f, 1.5f);
            Assert.That(phase, Is.GreaterThanOrEqualTo(0f).And.LessThan(Mathf.PI * 2f));
        }

        [Test]
        public void AdvancePhase_ZeroStride_KeepsPhase()
        {
            Assert.AreEqual(2f, AvatarRules.AdvancePhase(2f, 1f, 0f));
        }

        [Test]
        public void SwingAmount_ClampedToOne()
        {
            Assert.AreEqual(0.5f, AvatarRules.SwingAmount(3f, 6f), 1e-5f);
            Assert.AreEqual(1f, AvatarRules.SwingAmount(20f, 6f));
            Assert.AreEqual(0f, AvatarRules.SwingAmount(1f, 0f));
        }

        [Test]
        public void FootOffset_FeetAreInAntiphase()
        {
            var left = AvatarRules.FootOffset(Mathf.PI * 0.5f, -1, 1f, 0.3f, 0.15f);
            var right = AvatarRules.FootOffset(Mathf.PI * 0.5f, 1, 1f, 0.3f, 0.15f);
            Assert.AreEqual(0.3f, left.z, 1e-5f);
            Assert.AreEqual(-0.3f, right.z, 1e-5f);
        }

        [Test]
        public void FootOffset_NoSwing_IsZero()
        {
            Assert.AreEqual(Vector3.zero, AvatarRules.FootOffset(1.3f, 1, 0f, 0.3f, 0.15f));
        }

        [Test]
        public void FootOffset_NeverBelowRest()
        {
            for (float p = 0f; p < Mathf.PI * 2f; p += 0.1f)
                Assert.That(AvatarRules.FootOffset(p, 1, 1f, 0.3f, 0.15f).y, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void HandOffset_OppositeToFootOfSameSide()
        {
            const float phase = Mathf.PI * 0.5f;
            var foot = AvatarRules.FootOffset(phase, -1, 1f, 0.3f, 0.15f);
            var hand = AvatarRules.HandOffset(phase, -1, 1f, 0.2f);
            Assert.That(Mathf.Sign(hand.z), Is.EqualTo(-Mathf.Sign(foot.z)));
        }

        [Test]
        public void BodyBob_TwoBumpsPerCycle_NonNegative()
        {
            Assert.AreEqual(0f, AvatarRules.BodyBob(0f, 1f, 0.06f), 1e-6f);
            Assert.AreEqual(0.06f, AvatarRules.BodyBob(Mathf.PI * 0.5f, 1f, 0.06f), 1e-6f);
            Assert.AreEqual(0.06f, AvatarRules.BodyBob(Mathf.PI * 1.5f, 1f, 0.06f), 1e-6f);
        }

        [Test]
        public void Lean_IsClamped_AndFollowsVelocity()
        {
            var lean = AvatarRules.Lean(new Vector3(2f, 0f, 100f), 2f, 14f);
            Assert.AreEqual(14f, lean.x, 1e-5f);
            Assert.AreEqual(4f, lean.y, 1e-5f);
        }

        [Test]
        public void AirOffset_RisingHandsUp_NoFlail()
        {
            var a = AvatarRules.AirOffset(true, 1, 3f, 0f, 14f, 0.12f);
            var b = AvatarRules.AirOffset(true, 1, 3f, 1.7f, 14f, 0.12f);
            Assert.That(a.y, Is.GreaterThan(0f));
            Assert.AreEqual(a, b);
        }

        [Test]
        public void AirOffset_FallingFlails()
        {
            var a = AvatarRules.AirOffset(true, 1, -6f, 0f, 14f, 0.12f);
            var b = AvatarRules.AirOffset(true, 1, -6f, 0.1f, 14f, 0.12f);
            Assert.AreNotEqual(a, b);
        }

        [Test]
        public void Spring_ConvergesToTarget_EvenWithLargeStep()
        {
            var position = Vector3.zero;
            var velocity = Vector3.zero;
            var target = new Vector3(1f, 2f, 3f);
            for (int i = 0; i < 60; i++)
                AvatarRules.Spring(ref position, ref velocity, target, 600f, 40f, Vector3.zero, 0.1f);
            Assert.AreEqual(0f, Vector3.Distance(position, target), 1e-3f);
        }

        [Test]
        public void Spring_WithGravity_SagsBelowTarget()
        {
            var position = Vector3.zero;
            var velocity = Vector3.zero;
            for (int i = 0; i < 200; i++)
                AvatarRules.Spring(ref position, ref velocity, Vector3.zero, 60f, 5f, Vector3.down * 6f, 0.02f);
            Assert.AreEqual(-0.1f, position.y, 1e-3f);
        }

        [Test]
        public void LimitLag_PullsFarLimbToRadius()
        {
            var limited = AvatarRules.LimitLag(new Vector3(5f, 0f, 0f), Vector3.zero, 0.6f);
            Assert.AreEqual(new Vector3(0.6f, 0f, 0f), limited);
            var near = new Vector3(0.2f, 0f, 0f);
            Assert.AreEqual(near, AvatarRules.LimitLag(near, Vector3.zero, 0.6f));
        }

        [Test]
        public void ReachWeight_OutsideDuration_IsZero()
        {
            Assert.AreEqual(0f, AvatarRules.ReachWeight(-0.1f));
            Assert.AreEqual(0f, AvatarRules.ReachWeight(0f));
            Assert.AreEqual(0f, AvatarRules.ReachWeight(1f));
            Assert.AreEqual(0f, AvatarRules.ReachWeight(float.PositiveInfinity));
        }

        [Test]
        public void ReachWeight_FullInMiddle_RisesThenFalls()
        {
            Assert.AreEqual(1f, AvatarRules.ReachWeight(0.4f), 1e-5f);
            Assert.That(AvatarRules.ReachWeight(0.1f), Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(AvatarRules.ReachWeight(0.9f), Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(AvatarRules.ReachWeight(0.2f), Is.GreaterThan(AvatarRules.ReachWeight(0.1f)));
            Assert.That(AvatarRules.ReachWeight(0.9f), Is.LessThan(AvatarRules.ReachWeight(0.7f)));
        }

        [Test]
        public void ClampReach_FarPointPulledToMaxDistance()
        {
            var shoulder = new Vector3(0f, 1f, 0f);
            Assert.AreEqual(new Vector3(0f, 1f, 0.8f), AvatarRules.ClampReach(shoulder, new Vector3(0f, 1f, 3f), 0.8f));
            var near = new Vector3(0.2f, 1f, 0.3f);
            Assert.AreEqual(near, AvatarRules.ClampReach(shoulder, near, 0.8f));
        }

        [Test]
        public void ReachRise_ReachesOneAtRiseShare_AndStays()
        {
            Assert.AreEqual(0f, AvatarRules.ReachRise(0f));
            Assert.That(AvatarRules.ReachRise(AvatarRules.ReachRiseShare * 0.5f), Is.GreaterThan(0f).And.LessThan(1f));
            Assert.AreEqual(1f, AvatarRules.ReachRise(AvatarRules.ReachRiseShare));
            Assert.AreEqual(1f, AvatarRules.ReachRise(float.PositiveInfinity));
            Assert.AreEqual(1f, AvatarRules.ReachWeight(AvatarRules.ReachRiseShare), 1e-5f);
        }
    }
}
