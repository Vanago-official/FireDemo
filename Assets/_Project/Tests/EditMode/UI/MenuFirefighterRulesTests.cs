using FireDemo.UI;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.UI
{
    public class MenuFirefighterRulesTests
    {
        MenuFirefighterConfig _c;

        [SetUp]
        public void SetUp() => _c = ScriptableObject.CreateInstance<MenuFirefighterConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_c);

        float DragMiddle => _c.RaiseStart + _c.RaiseDuration + _c.DragDuration * 0.5f;
        float ExhaleStart => _c.RaiseStart + _c.RaiseDuration + _c.DragDuration + _c.LowerDuration * 0.5f;

        [Test]
        public void CycleStart_HandDown_NoSmoke()
        {
            var p = MenuFirefighterRules.Evaluate(0.1f, _c);
            Assert.AreEqual(0f, p.HandToMouth, 1e-5f);
            Assert.AreEqual(0f, p.Drag);
            Assert.AreEqual(0f, p.Exhale);
        }

        [Test]
        public void Drag_HandAtMouth_TipHottest()
        {
            var p = MenuFirefighterRules.Evaluate(DragMiddle, _c);
            Assert.AreEqual(1f, p.HandToMouth, 1e-5f);
            Assert.AreEqual(1f, p.Drag, 1e-4f);
            Assert.AreEqual(0f, p.Exhale);
        }

        [Test]
        public void Exhale_AfterDrag_Fades()
        {
            var early = MenuFirefighterRules.Evaluate(ExhaleStart + 0.05f, _c);
            var late = MenuFirefighterRules.Evaluate(ExhaleStart + _c.ExhaleDuration * 0.9f, _c);
            Assert.Greater(early.Exhale, 0.9f);
            Assert.Greater(early.Exhale, late.Exhale);
            Assert.AreEqual(0f, MenuFirefighterRules.Evaluate(ExhaleStart + _c.ExhaleDuration + 0.01f, _c).Exhale);
        }

        [Test]
        public void Cycle_Repeats()
        {
            var a = MenuFirefighterRules.Evaluate(DragMiddle, _c);
            var b = MenuFirefighterRules.Evaluate(DragMiddle + _c.CyclePeriod * 2f, _c);
            Assert.AreEqual(a.HandToMouth, b.HandToMouth, 1e-4f);
            Assert.AreEqual(a.Drag, b.Drag, 1e-4f);
        }

        [Test]
        public void Idle_AlternatesLookAndTap()
        {
            float quarter = _c.IdleStart + _c.IdleDuration * 0.25f;
            var even = MenuFirefighterRules.Evaluate(quarter, _c);
            var odd = MenuFirefighterRules.Evaluate(quarter + _c.CyclePeriod, _c);
            Assert.AreEqual(0f, even.HeadYaw);
            Assert.AreEqual(_c.LookAngle, odd.HeadYaw, 1e-3f);
            Assert.AreEqual(0f, odd.FootTap);
        }

        [Test]
        public void OutsideIdle_NoLookNoTap()
        {
            var p = MenuFirefighterRules.Evaluate(DragMiddle + _c.CyclePeriod, _c);
            Assert.AreEqual(0f, p.HeadYaw);
            Assert.AreEqual(0f, p.FootTap);
        }
    }
}
