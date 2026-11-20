using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public class WaterConductionTests
    {
        static WaterConduction.Body Body(float x, float z, float radius, float y = 0f) =>
            new() { Position = new Vector3(x, y, z), Radius = radius, HeightTolerance = 0.4f };

        [Test]
        public void Chain_ElectrifiesAllTouching()
        {
            // 0 —— 1 —— 2 торкаються ланцюжком, 3 далеко.
            var bodies = new[] { Body(0f, 0f, 1f), Body(1.9f, 0f, 1f), Body(3.8f, 0f, 1f), Body(10f, 0f, 1f) };
            var live = new[] { true, false, false, false };
            WaterConduction.Propagate(bodies, live, 0.1f);
            CollectionAssert.AreEqual(new[] { true, true, true, false }, live);
        }

        [Test]
        public void Gap_StopsCurrent()
        {
            var bodies = new[] { Body(0f, 0f, 1f), Body(2.5f, 0f, 1f) };
            var live = new[] { true, false };
            WaterConduction.Propagate(bodies, live, 0.1f);
            Assert.IsFalse(live[1]);
        }

        [Test]
        public void DifferentHeight_DoesNotConnect()
        {
            // Колодязь (вода на 0.9 м) не з'єднаний з калюжею на землі поруч.
            var bodies = new[] { Body(0f, 0f, 0.5f, 0.9f), Body(0.8f, 0f, 1f) };
            var live = new[] { true, false };
            WaterConduction.Propagate(bodies, live, 0.1f);
            Assert.IsFalse(live[1]);
        }

        [Test]
        public void Propagation_GoesBothWays()
        {
            var bodies = new[] { Body(0f, 0f, 1f), Body(1.5f, 0f, 1f), Body(3f, 0f, 1f) };
            var live = new[] { false, false, true };
            WaterConduction.Propagate(bodies, live, 0f);
            CollectionAssert.AreEqual(new[] { true, true, true }, live);
        }

        [Test]
        public void Contains_ChecksRadiusMarginAndHeight()
        {
            var body = Body(0f, 0f, 1f);
            Assert.IsTrue(WaterConduction.Contains(body, new Vector3(0.9f, 0.1f, 0f), 0f));
            Assert.IsFalse(WaterConduction.Contains(body, new Vector3(1.15f, 0f, 0f), 0f));
            Assert.IsTrue(WaterConduction.Contains(body, new Vector3(1.15f, 0f, 0f), 0.2f));
            Assert.IsFalse(WaterConduction.Contains(body, new Vector3(0f, 1f, 0f), 0f));
        }
    }
}
