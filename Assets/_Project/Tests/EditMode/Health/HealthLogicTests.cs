using FireDemo.Health;
using NUnit.Framework;

namespace FireDemo.Tests.Health
{
    public class ConditionMachineTests
    {
        [Test]
        public void StartsNormal_WithFullHealth()
        {
            var m = new ConditionMachine(100f, 2f);
            Assert.AreEqual(PlayerCondition.Normal, m.Condition);
            Assert.AreEqual(100f, m.Health);
            Assert.IsTrue(m.CanAct);
        }

        [Test]
        public void Damage_ToZero_DownsPlayer()
        {
            var m = new ConditionMachine(100f, 2f);
            Assert.IsFalse(m.Damage(60f));
            Assert.IsTrue(m.Damage(60f));
            Assert.AreEqual(0f, m.Health);
            Assert.AreEqual(PlayerCondition.Downed, m.Condition);
            Assert.IsFalse(m.CanAct);
            Assert.IsFalse(m.Damage(10f), "Збитого вдруге не «вбиває»");
        }

        [Test]
        public void Knock_ThenStun_ThenNormal()
        {
            var m = new ConditionMachine(100f, 2f);
            Assert.IsTrue(m.Knock(1.5f));
            Assert.AreEqual(PlayerCondition.Knocked, m.Condition);
            Assert.IsFalse(m.CanAct);
            m.Tick(1f);
            Assert.AreEqual(PlayerCondition.Knocked, m.Condition);
            Assert.IsTrue(m.Tick(1f));
            Assert.AreEqual(PlayerCondition.Stunned, m.Condition);
            Assert.IsTrue(m.CanAct);
            Assert.IsTrue(m.Tick(2.1f));
            Assert.AreEqual(PlayerCondition.Normal, m.Condition);
        }

        [Test]
        public void Knock_WhileKnocked_ExtendsTimer()
        {
            var m = new ConditionMachine(100f, 0f);
            m.Knock(1f);
            m.Tick(0.8f);
            m.Knock(1f);
            m.Tick(0.5f);
            Assert.AreEqual(PlayerCondition.Knocked, m.Condition);
            m.Tick(0.6f);
            Assert.AreEqual(PlayerCondition.Normal, m.Condition, "Без оглушення — одразу Normal");
        }

        [Test]
        public void Knock_DoesNotAffectDowned()
        {
            var m = new ConditionMachine(10f, 2f);
            m.Damage(10f);
            Assert.IsFalse(m.Knock(1f));
            Assert.AreEqual(PlayerCondition.Downed, m.Condition);
            Assert.IsFalse(m.Tick(100f));
            Assert.AreEqual(PlayerCondition.Downed, m.Condition, "Збитий лежить, доки не віднесуть");
        }

        [Test]
        public void Damage_WhileKnocked_CanDown()
        {
            var m = new ConditionMachine(10f, 2f);
            m.Knock(3f);
            Assert.IsTrue(m.Damage(10f));
            Assert.AreEqual(PlayerCondition.Downed, m.Condition);
        }

        [Test]
        public void Carry_OnlyDowned_AndPutDownReturnsToDowned()
        {
            var m = new ConditionMachine(10f, 2f);
            Assert.IsFalse(m.PickUp(), "Живого не несуть");
            m.Damage(10f);
            Assert.IsTrue(m.PickUp());
            Assert.AreEqual(PlayerCondition.Carried, m.Condition);
            Assert.IsTrue(m.IsDown);
            Assert.IsTrue(m.PutDown());
            Assert.AreEqual(PlayerCondition.Downed, m.Condition);
        }

        [Test]
        public void Revive_RestoresHealthAndNormal()
        {
            var m = new ConditionMachine(50f, 2f);
            m.Damage(50f);
            m.PickUp();
            m.Revive();
            Assert.AreEqual(PlayerCondition.Normal, m.Condition);
            Assert.AreEqual(50f, m.Health);
        }
    }

    public class SuitHeatTests
    {
        const float Drain = 0.2f, Recover = 0.1f, Dps = 20f;

        static float Run(SuitHeat suit, float exposure, float seconds, float dt = 0.1f)
        {
            float damage = 0f;
            for (float t = 0f; t < seconds - 1e-4f; t += dt) damage += suit.Step(exposure, dt, Drain, Recover, Dps);
            return damage;
        }

        [Test]
        public void InFire_ProtectionLastsFiveSeconds_ThenDamage()
        {
            var suit = new SuitHeat();
            Assert.AreEqual(0f, Run(suit, 1f, 4.9f));
            Assert.Greater(suit.Protection, 0f);
            Run(suit, 1f, 0.2f);
            Assert.AreEqual(0f, suit.Protection, 1e-5);
            Assert.AreEqual(20f, Run(suit, 1f, 1f), 1e-3);
        }

        [Test]
        public void NearFire_DrainsOnlyToFloor_NoDamage()
        {
            var suit = new SuitHeat();
            float damage = Run(suit, 0.6f, 20f);
            Assert.AreEqual(0.4f, suit.Protection, 1e-4);
            Assert.AreEqual(0f, damage);
        }

        [Test]
        public void AwayFromFire_SuitCoolsDown()
        {
            var suit = new SuitHeat();
            Run(suit, 1f, 6f);
            Run(suit, 0f, 5f);
            Assert.AreEqual(0.5f, suit.Protection, 1e-3);
            Run(suit, 0f, 10f);
            Assert.AreEqual(1f, suit.Protection, 1e-5);
        }

        [Test]
        public void MovingCloser_LowersFloor_MovingAway_Recovers()
        {
            var suit = new SuitHeat();
            Run(suit, 0.3f, 10f);
            Assert.AreEqual(0.7f, suit.Protection, 1e-4);
            Run(suit, 0.1f, 10f);
            Assert.AreEqual(0.9f, suit.Protection, 1e-4);
        }

        [Test]
        public void Exposure_FallsOffWithDistance()
        {
            Assert.AreEqual(1f, SuitHeat.Exposure(0.5f, 0.1f, 1f, 11f), "У вогні — завжди 1, навіть слабкому");
            Assert.AreEqual(0.5f, SuitHeat.Exposure(6f, 1f, 1f, 11f), 1e-5);
            Assert.AreEqual(0.25f, SuitHeat.Exposure(6f, 0.5f, 1f, 11f), 1e-5);
            Assert.AreEqual(0f, SuitHeat.Exposure(20f, 1f, 1f, 11f));
            Assert.Greater(SuitHeat.Exposure(10.5f, 1f, 1f, 11f), 0f, "Далеко — але трохи гріє");
        }
    }
}
