using FireDemo.Jelly;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Jelly
{
    public class JellyRulesTests
    {
        [Test]
        public void AxisShape_IsTraceFree_AndSquashesAlongAxis()
        {
            var shape = JellyRules.AxisShape(Vector3.up * 3f);
            Assert.AreEqual(0f, shape.Trace, 1e-5f);
            Assert.AreEqual(1f, shape.YY, 1e-5f);
            Assert.AreEqual(-0.5f, shape.XX, 1e-5f);
            Assert.AreEqual(-0.5f, shape.ZZ, 1e-5f);
        }

        [Test]
        public void AxisShape_ZeroDirection_IsZero()
        {
            Assert.AreEqual(0f, JellyRules.AxisShape(Vector3.zero).Norm, 1e-6f);
        }

        [Test]
        public void KickRate_BelowThreshold_IsZero()
        {
            Assert.AreEqual(0f, JellyRules.KickRate(1f, 1.5f, 0.05f, 0.35f, 180f));
        }

        [Test]
        public void KickRate_IsCappedByMaxDeform()
        {
            float rate = JellyRules.KickRate(100f, 1.5f, 0.05f, 0.35f, 100f);
            Assert.AreEqual(0.35f * 10f, rate, 1e-4f);
        }

        [Test]
        public void Kick_SquashesAlongImpact_ThenStretchesBack_ThenSettles()
        {
            Sym3 deform = default, rate = default;
            JellyRules.Kick(ref rate, Vector3.down * 5f, 2f);

            float min = 0f, max = 0f;
            for (int i = 0; i < 300; i++)
            {
                JellyRules.Step(ref deform, ref rate, 180f, 6f, 1f / 60f);
                min = Mathf.Min(min, deform.YY);
                max = Mathf.Max(max, deform.YY);
            }

            Assert.Less(min, -0.05f, "спершу сплющує вздовж удару");
            Assert.Greater(max, 0.01f, "пружина відскакує в розтягнення");
            Assert.IsTrue(JellyRules.IsAtRest(deform, rate, 0.002f), "за 5 с згасає");
        }

        [Test]
        public void Step_LargeDeltaTime_StaysStable()
        {
            Sym3 deform = default, rate = default;
            JellyRules.Kick(ref rate, Vector3.right, 3f);
            for (int i = 0; i < 50; i++) JellyRules.Step(ref deform, ref rate, 400f, 6f, 0.1f);
            Assert.Less(deform.Norm, 1f);
        }

        [Test]
        public void Clamp_LimitsNorm()
        {
            var big = JellyRules.AxisShape(Vector3.up) * 5f;
            Assert.AreEqual(0.35f, JellyRules.Clamp(big, 0.35f).Norm, 1e-4f);
            var small = JellyRules.AxisShape(Vector3.up) * 0.1f;
            Assert.AreEqual(small.Norm, JellyRules.Clamp(small, 0.35f).Norm, 1e-6f);
        }

        [Test]
        public void DeformMatrix_KeepsCenter_AndScalesAroundIt()
        {
            var e = JellyRules.AxisShape(Vector3.up) * -0.2f; // сплющили на 20 % по Y
            var center = new Vector3(3f, 2f, -1f);
            var m = JellyRules.DeformMatrix(e, center);

            Assert.AreEqual(0f, (m.MultiplyPoint3x4(center) - center).magnitude, 1e-5f);
            var top = m.MultiplyPoint3x4(center + Vector3.up);
            Assert.AreEqual(center.y + 0.8f, top.y, 1e-5f);
            var side = m.MultiplyPoint3x4(center + Vector3.right);
            Assert.AreEqual(center.x + 1.1f, side.x, 1e-5f);
        }

        [Test]
        public void IsTeleport_DetectsJumps()
        {
            Assert.IsTrue(JellyRules.IsTeleport(Vector3.forward * 5f, 0.02f, 40f));
            Assert.IsFalse(JellyRules.IsTeleport(Vector3.forward * 0.2f, 0.02f, 40f));
        }
    }

    public class ImpactDetectorTests
    {
        const float Dt = 1f / 60f;

        [Test]
        public void SuddenStop_FiresOnce_WithFullDelta()
        {
            var d = new ImpactDetector();
            d.Reset(Vector3.down * 6f);
            Assert.IsFalse(d.Step(Vector3.down * 6f, Dt, 0.08f, 1.5f, out _));
            Assert.IsFalse(d.Step(Vector3.zero, Dt, 0.08f, 1.5f, out _));
            Assert.IsTrue(d.Step(Vector3.zero, Dt, 0.08f, 1.5f, out var delta));
            Assert.AreEqual(6f, delta.y, 1e-4f);

            int more = 0;
            for (int i = 0; i < 30; i++) if (d.Step(Vector3.zero, Dt, 0.08f, 1.5f, out _)) more++;
            Assert.AreEqual(0, more);
        }

        [Test]
        public void SmearedStop_StillFires()
        {
            // Клієнт: інтерполяція розмазує зупинку на 6 кадрів.
            var d = new ImpactDetector();
            d.Reset(Vector3.forward * 8f);
            bool fired = false;
            for (int i = 0; i < 30; i++)
            {
                float speed = Mathf.Max(0f, 8f - 8f * (i + 1) / 6f);
                if (d.Step(Vector3.forward * speed, Dt, 0.08f, 1.5f, out var delta))
                {
                    fired = true;
                    Assert.Less(delta.z, -1.5f);
                    break;
                }
            }
            Assert.IsTrue(fired);
        }

        [Test]
        public void FreeFall_DoesNotFire()
        {
            var d = new ImpactDetector();
            d.Reset(Vector3.zero);
            for (int i = 1; i <= 120; i++)
                Assert.IsFalse(d.Step(Vector3.down * 9.81f * i * Dt, Dt, 0.08f, 1.5f, out _));
        }
    }
}
