using FireDemo.Extinguish;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Extinguish
{
    public class SprayChargeTests
    {
        [Test]
        public void NewCharge_IsFull()
        {
            var charge = new SprayCharge(10f);
            Assert.AreEqual(10f, charge.Amount);
            Assert.IsTrue(charge.IsFull);
            Assert.AreEqual(1f, charge.Fraction);
        }

        [Test]
        public void Consume_ReturnsOnlyWhatIsLeft()
        {
            var charge = new SprayCharge(1f);
            Assert.AreEqual(0.7f, charge.Consume(0.7f), 1e-5f);
            Assert.AreEqual(0.3f, charge.Consume(0.7f), 1e-5f);
            Assert.IsTrue(charge.IsEmpty);
            Assert.AreEqual(0f, charge.Consume(0.5f));
        }

        [Test]
        public void Refill_ClampsToCapacity()
        {
            var charge = new SprayCharge(5f, full: false);
            Assert.IsTrue(charge.IsEmpty);
            charge.Refill(2f);
            Assert.AreEqual(2f, charge.Amount, 1e-5f);
            charge.Refill(10f);
            Assert.AreEqual(5f, charge.Amount, 1e-5f);
            Assert.IsTrue(charge.IsFull);
        }

        [Test]
        public void RollCapacity_StaysWithinSpread()
        {
            Assert.AreEqual(7.5f, SprayCharge.RollCapacity(10f, 0.25f, 0f), 1e-4f);
            Assert.AreEqual(10f, SprayCharge.RollCapacity(10f, 0.25f, 0.5f), 1e-4f);
            Assert.AreEqual(12.5f, SprayCharge.RollCapacity(10f, 0.25f, 1f), 1e-4f);
            Assert.AreEqual(10f, SprayCharge.RollCapacity(10f, 0f, 0.9f), 1e-4f);
        }

        [Test]
        public void Encode_NonEmptyNeverZero()
        {
            Assert.AreEqual(0, SprayCharge.Encode(0f));
            Assert.AreEqual(1, SprayCharge.Encode(0.0001f));
            Assert.AreEqual(255, SprayCharge.Encode(1f));
            Assert.AreEqual(1f, SprayCharge.Decode(255), 1e-5f);
        }

        [Test]
        public void PassesNear_FindsNodeBesideStream()
        {
            var a = Vector3.zero;
            var b = new Vector3(0f, 0f, 10f);
            Assert.IsTrue(SprayMath.PassesNear(a, b, new Vector3(0.5f, 0f, 4f), 1f, out float along, out var closest));
            Assert.AreEqual(4f, along, 1e-4f);
            Assert.AreEqual(new Vector3(0f, 0f, 4f), closest);
            Assert.IsFalse(SprayMath.PassesNear(a, b, new Vector3(2f, 0f, 4f), 1f, out _, out _));
            // За кінцем струменя (стіна) — не дістає.
            Assert.IsFalse(SprayMath.PassesNear(a, b, new Vector3(0f, 0f, 12f), 1f, out _, out _));
        }
    }
}
