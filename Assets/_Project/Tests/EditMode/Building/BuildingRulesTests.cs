using FireDemo.Building;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Building
{
    public class BuildingRulesTests
    {
        [Test]
        public void InBox_CornersInAnyOrder()
        {
            var a = new Vector3(2f, 0f, 2f);
            var b = new Vector3(-2f, 3f, -2f);
            Assert.IsTrue(BuildingRules.InBox(a, b, Vector3.one));
            Assert.IsFalse(BuildingRules.InBox(a, b, new Vector3(0f, 4f, 0f)));
            Assert.IsTrue(BuildingRules.InBox(a, b, new Vector3(2.2f, 1f, 0f), margin: 0.3f));
        }

        [Test]
        public void IsCoop_MissionWins_ElsePlayerCount()
        {
            Assert.IsFalse(BuildingRules.IsCoop(false, 3));
            Assert.IsTrue(BuildingRules.IsCoop(true, 1));
            Assert.IsTrue(BuildingRules.IsCoop(null, 2));
            Assert.IsFalse(BuildingRules.IsCoop(null, 1));
        }

        [Test]
        public void RubbleHittable_SoloAlways_CoopOnlyWithBeamHeld()
        {
            Assert.IsTrue(BuildingRules.RubbleHittable(false, false));
            Assert.IsFalse(BuildingRules.RubbleHittable(true, false));
            Assert.IsTrue(BuildingRules.RubbleHittable(true, true));
        }

        [Test]
        public void NextPlankSlot_InOrder_ThenNone()
        {
            Assert.AreEqual(0, BuildingRules.NextPlankSlot(0, 3));
            Assert.AreEqual(2, BuildingRules.NextPlankSlot(2, 3));
            Assert.AreEqual(-1, BuildingRules.NextPlankSlot(3, 3));
        }

        [Test]
        public void PlankPrompt_DependsOnHands()
        {
            StringAssert.Contains("Покласти", BuildingRules.PlankPrompt(1, 3, true));
            StringAssert.Contains("Потрібна", BuildingRules.PlankPrompt(1, 3, false));
            Assert.AreEqual(string.Empty, BuildingRules.PlankPrompt(3, 3, true));
        }

        [Test]
        public void FallProgress_StartsAtCeiling_EndsOnFloor()
        {
            Assert.AreEqual(0f, BuildingRules.FallProgress(-1f, 1f));
            Assert.AreEqual(0f, BuildingRules.FallProgress(0f, 1f));
            Assert.AreEqual(1f, BuildingRules.FallProgress(2f, 1f));
            float mid = BuildingRules.FallProgress(0.4f, 1f);
            Assert.That(mid, Is.GreaterThan(0f).And.LessThan(1f));
            // Під час відскоку — трохи вище за підлогу, але не вище стелі.
            Assert.That(BuildingRules.FallProgress(0.9f, 1f), Is.InRange(0.94f, 1f));
        }

        [Test]
        public void MustDropOnBeam_OnlyEmptyHandsAndInventory()
        {
            Assert.IsFalse(BuildingRules.MustDropOnBeam(false, 0));
            Assert.IsTrue(BuildingRules.MustDropOnBeam(true, 0));
            Assert.IsTrue(BuildingRules.MustDropOnBeam(false, 1));
        }

        [Test]
        public void InOpenHole_BelowFloorInsideSlot()
        {
            const float top = 10.885f, tol = 0.2f, depth = 1.2f;
            var inside = new Vector3(0.1f, 0f, -0.3f);
            Assert.IsTrue(BuildingRules.InOpenHole(inside, 10.54f, top, tol, depth), "на уламках у ямі");
            Assert.IsTrue(BuildingRules.InOpenHole(inside, 10.35f, top, tol, depth), "на просілій балці");
            Assert.IsFalse(BuildingRules.InOpenHole(inside, 10.8f, top, tol, depth), "балка коопу на рівні підлоги");
            Assert.IsFalse(BuildingRules.InOpenHole(inside, 9f, top, tol, depth), "уже падає на поверх нижче");
            Assert.IsFalse(BuildingRules.InOpenHole(new Vector3(0.6f, 0f, 0f), 10.5f, top, tol, depth), "поза слотом");
        }

        [Test]
        public void FitSpan_CoversIntactBoardsOnly()
        {
            Assert.IsTrue(BuildingRules.FitSpan(new[] { 0.6f, 1.0f }, 0.14f, 0.05f, -0.9f, 0.9f, out float min, out float max));
            Assert.AreEqual(0.41f, min, 1e-4f);
            Assert.AreEqual(0.9f, max, 1e-4f, "обрізано до початкової заглушки");
            Assert.IsFalse(BuildingRules.FitSpan(new float[0], 0.14f, 0.05f, -0.9f, 0.9f, out _, out _));
        }
    }
}
