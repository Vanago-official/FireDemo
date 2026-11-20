using FireDemo.Impact;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Impact
{
    public class PunchRulesTests
    {
        [Test]
        public void Combo_GrowsWithinWindow_ResetsAfter()
        {
            Assert.AreEqual(1, PunchRules.NextCombo(0, float.MaxValue, 2f));
            Assert.AreEqual(2, PunchRules.NextCombo(1, 0.6f, 2f));
            Assert.AreEqual(3, PunchRules.NextCombo(2, 1.9f, 2f));
            Assert.AreEqual(1, PunchRules.NextCombo(2, 2.5f, 2f));
        }

        [Test]
        public void ComboKnocks_OnThirdHit()
        {
            Assert.IsFalse(PunchRules.ComboKnocks(2, 3));
            Assert.IsTrue(PunchRules.ComboKnocks(3, 3));
            Assert.IsFalse(PunchRules.ComboKnocks(10, 0));
        }

        [Test]
        public void Breaks_OnlyWeakBreakables()
        {
            Assert.IsTrue(PunchRules.Breaks(30f, 8f));   // скло
            Assert.IsFalse(PunchRules.Breaks(30f, 60f)); // дошки
            Assert.IsFalse(PunchRules.Breaks(30f, 0f));  // предметами не ламається
        }

        [Test]
        public void StrikeDirection_DownwardAim_PushesForwardWithLift()
        {
            var d = ImpactRules.StrikeDirection(new Vector3(0.6f, -0.8f, 0f), 0.2f);
            Assert.AreEqual(1f, d.magnitude, 1e-4f);
            Assert.AreEqual(0.2f, d.y, 1e-4f);
            Assert.Greater(d.x, 0.9f);
        }

        [Test]
        public void StrikeDirection_LevelOrUpwardAim_Unchanged()
        {
            var up = new Vector3(0f, 0.5f, 1f).normalized;
            Assert.AreEqual(0f, (ImpactRules.StrikeDirection(up, 0.2f) - up).magnitude, 1e-5f);
        }

        [Test]
        public void StrikeDirection_StraightDown_StaysDown()
        {
            Assert.AreEqual(Vector3.down, ImpactRules.StrikeDirection(Vector3.down * 2f, 0.2f));
        }

        [Test]
        public void FistExtension_OutThenBack()
        {
            Assert.AreEqual(0f, PunchRules.FistExtension(0f));
            Assert.AreEqual(1f, PunchRules.FistExtension(0.25f), 1e-4f);
            Assert.Greater(PunchRules.FistExtension(0.5f), 0f);
            Assert.AreEqual(0f, PunchRules.FistExtension(1f));
        }
    }
}
