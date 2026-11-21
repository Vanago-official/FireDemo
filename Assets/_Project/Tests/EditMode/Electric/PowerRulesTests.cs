using FireDemo.Electric;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Electric
{
    public class PowerRulesTests
    {
        static readonly float[] Floors = { 0f, 3.6f, 7.2f };

        [Test]
        public void FloorAt_PicksHighestFloorBelowPoint()
        {
            Assert.AreEqual(0, PowerRules.FloorAt(Floors, 0.5f));
            Assert.AreEqual(1, PowerRules.FloorAt(Floors, 3.62f));
            Assert.AreEqual(2, PowerRules.FloorAt(Floors, 10f));
            Assert.AreEqual(-1, PowerRules.FloorAt(Floors, -2f));
        }

        [Test]
        public void FloorAt_ToleratesObjectSlightlyBelowSlab()
        {
            Assert.AreEqual(1, PowerRules.FloorAt(Floors, 3.45f));
        }

        [Test]
        public void IsPlugged_FalseWhenDraggedAway()
        {
            var home = new Vector3(1f, 3.6f, 2f);
            Assert.IsTrue(PowerRules.IsPlugged(home, home + new Vector3(0.5f, 0.1f, 0.5f), 1.5f));
            Assert.IsFalse(PowerRules.IsPlugged(home, home + new Vector3(2f, 0f, 0f), 1.5f));
            Assert.IsFalse(PowerRules.IsPlugged(home, home + Vector3.down * 3.6f, 1.5f));
        }

        [Test]
        public void DistanceXZ_IgnoresHeight()
        {
            float d = PowerRules.DistanceXZ(new Vector3(1f, 0f, 1f), new Vector3(0f, 3f, 0f), new Vector3(4f, 3f, 0f), out float t);
            Assert.AreEqual(1f, d, 1e-4f);
            Assert.AreEqual(0.25f, t, 1e-4f);
        }

        [Test]
        public void SpreadPoint_GoesTowardLongerRemainder()
        {
            var a = Vector3.zero;
            var b = new Vector3(10f, 0f, 0f);
            Assert.AreEqual(5f, PowerRules.SpreadPoint(a, b, 0.2f, 3f).x, 1e-4f);
            Assert.AreEqual(5f, PowerRules.SpreadPoint(a, b, 0.8f, 3f).x, 1e-4f);
        }
    }
}
