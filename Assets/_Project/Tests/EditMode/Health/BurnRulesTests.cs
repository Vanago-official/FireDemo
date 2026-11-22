using FireDemo.Fire;
using FireDemo.Health;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Health
{
    public class BurnRulesTests
    {
        [Test]
        public void Extinguishes_WaterPowderFoam_NotSand()
        {
            Assert.IsTrue(BurnRules.Extinguishes(CoolingAgent.Water));
            Assert.IsTrue(BurnRules.Extinguishes(CoolingAgent.Powder));
            Assert.IsTrue(BurnRules.Extinguishes(CoolingAgent.Foam));
            Assert.IsFalse(BurnRules.Extinguishes(CoolingAgent.Sand));
        }

        [Test]
        public void SegmentDistance_CrossingSegments_IsGap()
        {
            float d = BurnRules.SegmentDistance(new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
                new Vector3(0f, 2f, -1f), new Vector3(0f, 2f, 1f));
            Assert.AreEqual(2f, d, 1e-5f);
        }

        [Test]
        public void SegmentDistance_PointToSegment_ClampsToEnd()
        {
            float d = BurnRules.SegmentDistance(Vector3.zero, Vector3.right, new Vector3(3f, 0f, 0f), new Vector3(3f, 0f, 0f));
            Assert.AreEqual(2f, d, 1e-5f);
        }

        [Test]
        public void SegmentDistance_Parallel_IsOffset()
        {
            float d = BurnRules.SegmentDistance(Vector3.zero, Vector3.forward * 2f, new Vector3(0.5f, 0f, 1f), new Vector3(0.5f, 0f, 3f));
            Assert.AreEqual(0.5f, d, 1e-5f);
        }

        [Test]
        public void HitsBody_StreamThroughChest_Hits()
        {
            bool hit = BurnRules.HitsBody(Vector3.zero, 1.8f, 0.4f, new Vector3(-3f, 1f, 0f), new Vector3(3f, 1f, 0f), 0.2f);
            Assert.IsTrue(hit);
        }

        [Test]
        public void HitsBody_StreamStopsShort_Misses()
        {
            bool hit = BurnRules.HitsBody(Vector3.zero, 1.8f, 0.4f, new Vector3(-5f, 1f, 0f), new Vector3(-2f, 1f, 0f), 0.5f);
            Assert.IsFalse(hit);
        }

        [Test]
        public void HitsBody_SplashNearFeet_Hits()
        {
            bool hit = BurnRules.HitsBody(Vector3.zero, 1.8f, 0.4f, new Vector3(0.8f, 0f, 0f), new Vector3(0.8f, 0f, 0f), 0.6f);
            Assert.IsTrue(hit);
        }

        [Test]
        public void Damage_InFire_UsesFireDamage_ElseBurnRate()
        {
            Assert.AreEqual(4f, BurnRules.Damage(true, 4f, 8f, 0.2f), 1e-5f);
            Assert.AreEqual(1.6f, BurnRules.Damage(false, 4f, 8f, 0.2f), 1e-5f);
        }

        [Test]
        public void ChanceInStep_ZeroRate_IsZero_AndGrowsWithTime()
        {
            Assert.AreEqual(0f, BurnRules.ChanceInStep(0f, 1f));
            float shortStep = BurnRules.ChanceInStep(0.25f, 0.2f);
            float longStep = BurnRules.ChanceInStep(0.25f, 1f);
            Assert.That(shortStep, Is.GreaterThan(0f).And.LessThan(longStep));
            Assert.That(longStep, Is.LessThan(1f));
        }
    }
}
