using FireDemo.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Interaction
{
    public class InteractionRulesTests
    {
        // ---------- E ----------

        [Test]
        public void E_OnDoor_Interacts_EvenWithFullHands()
        {
            Assert.AreEqual(UseAction.Interact, InteractionRules.ResolveUse(TargetKind.Interactable, false));
            Assert.AreEqual(UseAction.Interact, InteractionRules.ResolveUse(TargetKind.Interactable, true));
        }

        [Test]
        public void E_OnItem_PicksUp_OnlyWithEmptyHands()
        {
            var item = TargetKind.Pickup | TargetKind.Carryable;
            Assert.AreEqual(UseAction.PickUp, InteractionRules.ResolveUse(item, false));
            Assert.AreEqual(UseAction.HandsFull, InteractionRules.ResolveUse(item, true));
        }

        [Test]
        public void E_OnCrateOrNothing_DoesNothing()
        {
            Assert.AreEqual(UseAction.None, InteractionRules.ResolveUse(TargetKind.Carryable, false));
            Assert.AreEqual(UseAction.None, InteractionRules.ResolveUse(TargetKind.None, false));
        }

        // ---------- ЛКМ ----------

        [Test]
        public void LMB_WithTool_UsesTool_EvenOnCrate()
        {
            Assert.AreEqual(PrimaryAction.UseTool, InteractionRules.ResolvePrimary(TargetKind.Carryable, true, true));
        }

        [Test]
        public void LMB_WithNonToolItem_DoesNothing()
        {
            Assert.AreEqual(PrimaryAction.None, InteractionRules.ResolvePrimary(TargetKind.Carryable, true, false));
        }

        [Test]
        public void LMB_EmptyHands_CarriesCrateOrItem()
        {
            Assert.AreEqual(PrimaryAction.Carry, InteractionRules.ResolvePrimary(TargetKind.Carryable, false, false));
            Assert.AreEqual(PrimaryAction.Carry,
                InteractionRules.ResolvePrimary(TargetKind.Pickup | TargetKind.Carryable, false, false));
        }

        [Test]
        public void LMB_EmptyHands_OnDoor_DoesNothing()
        {
            Assert.AreEqual(PrimaryAction.None, InteractionRules.ResolvePrimary(TargetKind.Interactable, false, false));
        }

        // ---------- Фізика ----------

        [Test]
        public void Reach_IsInclusive()
        {
            Assert.IsTrue(InteractionRules.IsInReach(Vector3.zero, new Vector3(0f, 0f, 2.5f), 2.5f));
            Assert.IsFalse(InteractionRules.IsInReach(Vector3.zero, new Vector3(0f, 0f, 2.51f), 2.5f));
        }

        [Test]
        public void MassFactor_HeavierIsSlower_ButClamped()
        {
            Assert.AreEqual(1f, InteractionRules.MassFactor(1f, 2f), 1e-5f);
            Assert.AreEqual(0.5f, InteractionRules.MassFactor(4f, 2f), 1e-5f);
            Assert.AreEqual(0.2f, InteractionRules.MassFactor(1000f, 2f), 1e-5f);
        }

        [Test]
        public void ThrowSpeed_ScalesWithCharge()
        {
            Assert.AreEqual(6f, InteractionRules.ThrowSpeed(0f, 6f, 16f, 1f, 2f), 1e-4f);
            Assert.AreEqual(16f, InteractionRules.ThrowSpeed(1f, 6f, 16f, 1f, 2f), 1e-4f);
            Assert.AreEqual(8f, InteractionRules.ThrowSpeed(1f, 6f, 16f, 4f, 2f), 1e-4f);
        }

        [Test]
        public void CarryVelocity_IsClampedByMass()
        {
            var light = InteractionRules.CarryVelocity(Vector3.zero, Vector3.forward * 10f, 8f, 6f, 1f, 4f);
            var heavy = InteractionRules.CarryVelocity(Vector3.zero, Vector3.forward * 10f, 8f, 6f, 20f, 4f);
            Assert.AreEqual(6f, light.magnitude, 1e-4f);
            Assert.AreEqual(1.2f, heavy.magnitude, 1e-4f);
        }

        [Test]
        public void CarryVelocity_SlowsNearTarget()
        {
            var v = InteractionRules.CarryVelocity(Vector3.zero, Vector3.forward * 0.1f, 8f, 6f, 1f, 4f);
            Assert.AreEqual(0.8f, v.magnitude, 1e-4f);
        }
    }

    public class ThrowChargeTests
    {
        [Test]
        public void ShortPress_IsDrop()
        {
            var c = new ThrowCharge(0.2f, 1f);
            c.Press(10);
            var r = c.Release(10.1);
            Assert.IsFalse(r.IsThrow);
            Assert.IsFalse(c.IsHolding);
        }

        [Test]
        public void LongPress_IsThrow_WithCharge()
        {
            var c = new ThrowCharge(0.2f, 1f);
            c.Press(0);
            Assert.AreEqual(0f, c.Charge(0.1), 1e-5f);
            Assert.AreEqual(0.5f, c.Charge(0.7), 1e-5f);
            var r = c.Release(0.7);
            Assert.IsTrue(r.IsThrow);
            Assert.AreEqual(0.5f, r.Charge, 1e-5f);
        }

        [Test]
        public void Charge_IsCappedAtOne()
        {
            var c = new ThrowCharge(0.2f, 1f);
            c.Press(0);
            Assert.AreEqual(1f, c.Charge(5), 1e-5f);
        }

        [Test]
        public void ReleaseWithoutPress_IsNothing()
        {
            var c = new ThrowCharge(0.2f, 1f);
            var r = c.Release(1);
            Assert.IsFalse(r.IsThrow);
            Assert.AreEqual(0f, r.Charge);
        }

        [Test]
        public void Cancel_StopsCharging()
        {
            var c = new ThrowCharge(0.2f, 1f);
            c.Press(0);
            c.Cancel();
            Assert.AreEqual(0f, c.Charge(0.8), 1e-5f);
        }
    }

    public class OpenableMotionTests
    {
        [Test]
        public void TargetAngle_DependsOnState()
        {
            Assert.AreEqual(95f, OpenableMotion.TargetAngle(true, 95f));
            Assert.AreEqual(0f, OpenableMotion.TargetAngle(false, 95f));
        }

        [Test]
        public void Step_IsLimitedBySpeed_AndStopsAtTarget()
        {
            Assert.AreEqual(24f, OpenableMotion.Step(0f, 95f, 240f, 0.1f), 1e-4f);
            Assert.AreEqual(95f, OpenableMotion.Step(90f, 95f, 240f, 0.1f), 1e-4f);
            Assert.AreEqual(-24f, OpenableMotion.Step(0f, -95f, 240f, 0.1f), 1e-4f);
        }
    }
}

namespace FireDemo.Tests.Interaction
{
    public class PushAwayTests
    {
        [NUnit.Framework.Test]
        public void Door_OpensAwayFromUser()
        {
            // Гравець з боку +Z → додатний кут (стулка йде в −Z), і навпаки.
            NUnit.Framework.Assert.AreEqual(1, FireDemo.Interaction.OpenableMotion.PushAwayDirection(0.8f));
            NUnit.Framework.Assert.AreEqual(-1, FireDemo.Interaction.OpenableMotion.PushAwayDirection(-0.8f));
        }
    }
}
