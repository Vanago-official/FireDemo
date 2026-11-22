using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public class FireVentRulesTests
    {
        // Два поверхи по 3.6 м: клітинки біля вікна і далі в кімнаті.
        static readonly Vector3[] Cells =
        {
            new(0f, 0.1f, 0f),      // 0 — поверх 1 біля вікна
            new(2f, 0.1f, 0f),      // 1 — поверх 1, далеко
            new(0.3f, 3.7f, 0.2f),  // 2 — поверх 2 над вікном
            new(0f, 7.3f, 0f),      // 3 — поверх 3
        };

        [Test]
        public void FindCell_SameFloor_TakesNearestInRadius()
        {
            int i = FireVentRules.FindCell(Cells, Cells.Length, new Vector3(0.2f, 0.6f, 0f), 1.4f, -1.6f, 0.4f);
            Assert.AreEqual(0, i);
        }

        [Test]
        public void FindCell_FloorAbove_SkipsSameAndTwoFloorsUp()
        {
            int i = FireVentRules.FindCell(Cells, Cells.Length, Cells[0], 1.4f, 2.5f, 4.8f);
            Assert.AreEqual(2, i);
        }

        [Test]
        public void FindCell_NothingInRadius_ReturnsMinusOne()
        {
            int i = FireVentRules.FindCell(Cells, Cells.Length, new Vector3(10f, 0.6f, 0f), 1.4f, -1.6f, 0.4f);
            Assert.AreEqual(-1, i);
        }

        [Test]
        public void FindCells_ReturnsAllOnSameFloorInRadius()
        {
            var result = new System.Collections.Generic.List<int>();
            FireVentRules.FindCells(Cells, Cells.Length, new Vector3(1f, 0.6f, 0f), 1.4f, -1.6f, 0.4f, result);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, result);
        }

        [Test]
        public void StepOverheat_FullFire_BurstsAfterTime()
        {
            float timer = 0f;
            int steps = 0;
            while (!FireVentRules.StepOverheat(ref timer, true, 1f, 2f, 0.25f)) steps++;
            Assert.AreEqual(7, steps); // 8-й крок по 0.25 с = 2 с
            Assert.AreEqual(0f, timer);
        }

        [Test]
        public void StepOverheat_WeakFire_Slower()
        {
            float strong = 0f, weak = 0f;
            FireVentRules.StepOverheat(ref strong, true, 1f, 100f, 1f);
            FireVentRules.StepOverheat(ref weak, true, 0f, 100f, 1f);
            Assert.Greater(strong, weak);
            Assert.Greater(weak, 0f);
        }

        [Test]
        public void StepOverheat_FireOut_Cools()
        {
            float timer = 1.5f;
            Assert.IsFalse(FireVentRules.StepOverheat(ref timer, false, 0f, 2f, 0.5f));
            Assert.AreEqual(0.5f, timer, 1e-5f);
        }

        [Test]
        public void StepOverheat_ZeroBurstTime_NeverBursts()
        {
            float timer = 0f;
            for (int i = 0; i < 100; i++) Assert.IsFalse(FireVentRules.StepOverheat(ref timer, true, 1f, 0f, 1f));
        }
    }
}
