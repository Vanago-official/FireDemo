using FireDemo.Hose;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Hose
{
    public class HosePressureTests
    {
        const float Fill = 5f, Decay = 2.5f, Release = 0.6f;

        [Test]
        public void Flowing_FillsToOverpowered()
        {
            var p = new HosePressure();
            for (int i = 0; i < 49; i++) Assert.IsFalse(p.Step(true, false, 0.1f, Fill, Decay, Release));
            Assert.IsTrue(p.Step(true, false, 0.2f, Fill, Decay, Release));
            Assert.AreEqual(1f, p.Value, 1e-5f);
        }

        [Test]
        public void Helped_DoesNotGrow()
        {
            var p = new HosePressure();
            p.Step(true, false, 2.5f, Fill, Decay, Release);
            float before = p.Value;
            p.Step(true, true, 0.5f, Fill, Decay, Release);
            Assert.Less(p.Value, before);
        }

        [Test]
        public void NotFlowing_Decays_ToZero()
        {
            var p = new HosePressure();
            p.Step(true, false, 2f, Fill, Decay, Release);
            p.Step(false, false, 10f, Fill, Decay, Release);
            Assert.AreEqual(0f, p.Value);
        }

        [Test]
        public void Overpowered_HoldsUntilReleaseLevel()
        {
            var p = new HosePressure();
            p.Step(true, false, Fill, Fill, Decay, Release);
            Assert.IsTrue(p.Overpowered);
            // Спад до 0.8 — ще не відпускає.
            Assert.IsTrue(p.Step(true, true, 0.5f, Fill, Decay, Release));
            // Нижче 0.6 — відпускає.
            Assert.IsFalse(p.Step(true, true, 0.6f, Fill, Decay, Release));
        }

        [Test]
        public void Encode_RoundTrips()
        {
            Assert.AreEqual(0f, HosePressure.Decode(HosePressure.Encode(0f)));
            Assert.AreEqual(1f, HosePressure.Decode(HosePressure.Encode(1f)));
            Assert.AreEqual(0.5f, HosePressure.Decode(HosePressure.Encode(0.5f)), 0.005f);
        }
    }

    public class HoseLeashTests
    {
        static readonly Vector3 Anchor = Vector3.zero;

        [Test]
        public void InsideLength_DeltaUnchanged()
        {
            var delta = new Vector3(1f, -0.1f, 0f);
            Assert.AreEqual(delta, HoseLeash.ConstrainDelta(Anchor, 15f, new Vector3(5f, 0f, 0f), delta));
        }

        [Test]
        public void CrossingLength_ClampedToCircle()
        {
            var position = new Vector3(14.5f, 1f, 0f);
            var result = HoseLeash.ConstrainDelta(Anchor, 15f, position, new Vector3(1f, -0.2f, 0f));
            Assert.AreEqual(15f, (position + result).x, 1e-4f);
            Assert.AreEqual(-0.2f, result.y, 1e-5f);
        }

        [Test]
        public void BeyondLength_CanWalkBack_NotFurther()
        {
            var position = new Vector3(17f, 0f, 0f);
            var back = new Vector3(-0.5f, 0f, 0f);
            Assert.AreEqual(back, HoseLeash.ConstrainDelta(Anchor, 15f, position, back));
            var away = HoseLeash.ConstrainDelta(Anchor, 15f, position, new Vector3(0.5f, 0f, 0f));
            Assert.AreEqual(17f, (position + away).x, 1e-4f);
        }

        [Test]
        public void Velocity_OutwardRemovedOnlyBeyondLength()
        {
            var v = new Vector3(3f, 1f, 2f);
            Assert.AreEqual(v, HoseLeash.ConstrainVelocity(Anchor, 15f, new Vector3(10f, 0f, 0f), v));
            var clamped = HoseLeash.ConstrainVelocity(Anchor, 15f, new Vector3(16f, 0f, 0f), v);
            Assert.AreEqual(new Vector3(0f, 1f, 2f), clamped);
            var inward = new Vector3(-3f, 0f, 0f);
            Assert.AreEqual(inward, HoseLeash.ConstrainVelocity(Anchor, 15f, new Vector3(16f, 0f, 0f), inward));
        }

        [Test]
        public void FillPath_EndsExact_MiddleNotBelowGround()
        {
            var points = new Vector3[12];
            var a = new Vector3(0f, 0.8f, 0f);
            var b = new Vector3(5f, 1.2f, 0f);
            HoseLeash.FillPath(a, b, 15f, 0.05f, points);
            Assert.AreEqual(a, points[0]);
            Assert.AreEqual(b, points[11]);
            for (int i = 1; i < 11; i++) Assert.GreaterOrEqual(points[i].y, 0.05f - 1e-5f);
            Assert.AreEqual(0.05f, points[5].y, 1e-5f);
        }
    }
}

namespace FireDemo.Tests.Hose
{
    public class HydrantBurstTests
    {
        [Test]
        public void Roll_ZeroChance_Never()
        {
            Assert.IsFalse(HydrantBurst.Roll(0f, 1f, 0f));
        }

        [Test]
        public void Roll_ProbabilityMatchesPerSecondChance()
        {
            // 50%/с: за 1 с поріг 0.5, за 2 с — 0.75.
            Assert.IsTrue(HydrantBurst.Roll(0.5f, 1f, 0.49f));
            Assert.IsFalse(HydrantBurst.Roll(0.5f, 1f, 0.51f));
            Assert.IsTrue(HydrantBurst.Roll(0.5f, 2f, 0.74f));
            Assert.IsFalse(HydrantBurst.Roll(0.5f, 2f, 0.76f));
        }

        [Test]
        public void InColumn_RadiusAndHeight()
        {
            var b = Vector3.zero;
            Assert.IsTrue(HydrantBurst.InColumn(b, 0.8f, 6f, new Vector3(0.5f, 3f, 0.5f)));
            Assert.IsFalse(HydrantBurst.InColumn(b, 0.8f, 6f, new Vector3(1f, 1f, 0f)));
            Assert.IsFalse(HydrantBurst.InColumn(b, 0.8f, 6f, new Vector3(0f, 7f, 0f)));
        }

        [Test]
        public void InJet_OnlyAlongSegment()
        {
            var o = new Vector3(0f, 0.5f, 0f);
            Assert.IsTrue(HydrantBurst.InJet(o, Vector3.forward, 2f, 0.9f, new Vector3(0.3f, 0.6f, 1.5f)));
            Assert.IsFalse(HydrantBurst.InJet(o, Vector3.forward, 2f, 0.9f, new Vector3(0f, 0.6f, 3.5f)));
            Assert.IsFalse(HydrantBurst.InJet(o, Vector3.forward, 2f, 0.9f, new Vector3(2f, 0.6f, 1f)));
        }

        [Test]
        public void AwayImpulse_PointsAwayAndUp()
        {
            var impulse = HydrantBurst.AwayImpulse(Vector3.zero, new Vector3(3f, 0f, 0f), 0.8f, 9f);
            Assert.AreEqual(9f, impulse.magnitude, 1e-4f);
            Assert.Greater(impulse.x, 0f);
            Assert.Greater(impulse.y, 0f);
            Assert.AreEqual(0f, impulse.z, 1e-5f);
        }
    }
}
