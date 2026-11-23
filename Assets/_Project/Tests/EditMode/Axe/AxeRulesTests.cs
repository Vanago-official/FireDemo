using FireDemo.Axe;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Axe
{
    public class AxeRulesTests
    {
        const float Max = 100f, Leave = 0.3f, Kill = 0.4f;

        [Test]
        public void FullHealth_LeavesThirty()
        {
            Assert.AreEqual(70f, AxeRules.Damage(100f, Max, Leave, Kill), 1e-4f);
        }

        [Test]
        public void TwoHits_FromFull_Kill()
        {
            float health = 100f;
            health -= AxeRules.Damage(health, Max, Leave, Kill);
            health -= AxeRules.Damage(health, Max, Leave, Kill);
            Assert.AreEqual(0f, health, 1e-4f);
        }

        [Test]
        public void AfterOtherDamage_AboveThreshold_StillLeavesThirty()
        {
            Assert.AreEqual(40f, AxeRules.Damage(70f, Max, Leave, Kill), 1e-4f);
            Assert.AreEqual(15f, AxeRules.Damage(45f, Max, Leave, Kill), 1e-4f);
        }

        [Test]
        public void AtOrBelowForty_Kills()
        {
            Assert.AreEqual(40f, AxeRules.Damage(40f, Max, Leave, Kill), 1e-4f);
            Assert.AreEqual(35f, AxeRules.Damage(35f, Max, Leave, Kill), 1e-4f);
        }

        [Test]
        public void AlreadyDown_NoDamage()
        {
            Assert.AreEqual(0f, AxeRules.Damage(0f, Max, Leave, Kill));
        }

        [Test]
        public void IsBroken_CountsHits()
        {
            Assert.IsFalse(AxeRules.IsBroken(1, 2));
            Assert.IsTrue(AxeRules.IsBroken(2, 2));
            Assert.IsTrue(AxeRules.IsBroken(1, 0));
        }

        [Test]
        public void SwingAngle_StartsAndEndsAtRest_SwingsForward()
        {
            Assert.AreEqual(0f, AxeRules.SwingAngle(0f));
            Assert.AreEqual(0f, AxeRules.SwingAngle(1f));
            Assert.Less(AxeRules.SwingAngle(0.3f), 0f);
            Assert.Greater(AxeRules.SwingAngle(AxeRules.StrikeMoment - 0.001f), 60f);
        }

        [Test]
        public void SwingPose_IsContinuous()
        {
            var previous = AxeRules.SwingPose(0.0001f);
            for (int i = 1; i < 1000; i++)
            {
                var pose = AxeRules.SwingPose(i / 1000f);
                Assert.Less((pose.Euler - previous.Euler).magnitude, 15f, $"стрибок кута на t={i / 1000f}");
                Assert.Less((pose.Offset - previous.Offset).magnitude, 0.05f, $"стрибок зсуву на t={i / 1000f}");
                previous = pose;
            }
            Assert.Less(previous.Euler.magnitude, 1f, "у кінці змаху — у спокої");
        }

        [Test]
        public void RecoilPose_FadesToZero()
        {
            Assert.AreEqual(Vector3.zero, AxeRules.RecoilPose(0.3f, 0.3f).Euler);
            Assert.Less(AxeRules.RecoilPose(0f, 0.3f).Euler.x, -10f, "відскок назад");
            Assert.AreEqual(Vector3.zero, AxeRules.RecoilPose(-0.1f, 0.3f).Euler);
        }
    }
}
