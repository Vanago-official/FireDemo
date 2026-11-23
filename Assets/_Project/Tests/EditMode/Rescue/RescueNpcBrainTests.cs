using FireDemo.Rescue;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Rescue
{
    public class RescueNpcBrainTests
    {
        RescueConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<RescueConfig>();
            _config.RefuseRadius = 4f;
            _config.RefuseCooldown = 5f;
            _config.AnnoyanceToFight = 2;
            _config.CalmDownSeconds = 8f;
            _config.PunchRange = 1.3f;
            _config.PunchInterval = 1f;
            _config.Endurance = 5f;
            _config.WakeSeconds = 25f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        const float Far = float.PositiveInfinity;

        [Test]
        public void Cower_RefusesWhenPlayerNear_WithCooldown()
        {
            var brain = new RescueNpcBrain(_config);
            Assert.IsFalse(brain.Tick(0.1f, 10f, Far, false).SayRefuse);
            Assert.IsTrue(brain.Tick(0.1f, 3f, Far, false).SayRefuse);
            Assert.IsFalse(brain.Tick(1f, 3f, Far, false).SayRefuse);
            Assert.IsTrue(brain.Tick(4.5f, 3f, Far, false).SayRefuse);
            Assert.AreEqual(NpcState.Cower, brain.State);
        }

        [Test]
        public void Persuade_TooOften_StartsFight()
        {
            var brain = new RescueNpcBrain(_config);
            Assert.IsFalse(brain.Persuade());
            Assert.AreEqual(NpcState.Cower, brain.State);
            Assert.IsTrue(brain.Persuade());
            Assert.AreEqual(NpcState.Fight, brain.State);
        }

        [Test]
        public void Provoke_StartsFight_AndPunchesInRange()
        {
            var brain = new RescueNpcBrain(_config);
            brain.Provoke();
            Assert.AreEqual(NpcState.Fight, brain.State);
            Assert.IsFalse(brain.Tick(0.1f, 1f, 1f, false).StartPunch, "перший удар — не миттєво");
            bool punched = false;
            for (int i = 0; i < 10 && !punched; i++) punched = brain.Tick(0.1f, 1f, 1f, false).StartPunch;
            Assert.IsTrue(punched);
            Assert.IsFalse(brain.Tick(0.1f, 1f, 1f, false).StartPunch, "пауза між ударами");
        }

        [Test]
        public void Fight_OutOfRangeLongEnough_CalmsDown()
        {
            var brain = new RescueNpcBrain(_config);
            brain.Provoke();
            var output = brain.Tick(7f, 10f, 10f, false);
            Assert.IsFalse(output.CalmedDown);
            output = brain.Tick(1.5f, 10f, 10f, false);
            Assert.IsTrue(output.CalmedDown);
            Assert.AreEqual(NpcState.Cower, brain.State);
            Assert.AreEqual(0, brain.Annoyance);
        }

        [Test]
        public void Strikes_KnockOut_AtEndurance()
        {
            var brain = new RescueNpcBrain(_config);
            for (int i = 0; i < 4; i++) Assert.IsFalse(brain.Strike(1f));
            Assert.AreEqual(NpcState.Fight, brain.State, "удар провокує бійку");
            Assert.IsTrue(brain.Strike(1f));
            Assert.AreEqual(NpcState.KnockedOut, brain.State);
            Assert.IsFalse(brain.Strike(1f), "лежачого більше не «вирубують»");
        }

        [Test]
        public void KnockedOut_WakesAfterDelay_NotWhileCarried()
        {
            var brain = new RescueNpcBrain(_config);
            brain.Strike(10f);
            Assert.IsFalse(brain.Tick(26f, 1f, 1f, true).WokeUp, "у руках не прокидається");
            var output = brain.Tick(0.1f, 1f, 1f, false);
            Assert.IsTrue(output.WokeUp);
            Assert.AreEqual(NpcState.Fight, brain.State);
            Assert.AreEqual(_config.Endurance, brain.Endurance, 1e-4f);
        }

        [Test]
        public void Rescued_OnlyOnce_AndIgnoresStrikes()
        {
            var brain = new RescueNpcBrain(_config);
            brain.Strike(10f);
            Assert.IsTrue(brain.MarkRescued());
            Assert.IsFalse(brain.MarkRescued());
            Assert.IsFalse(brain.Strike(1f));
            Assert.IsFalse(brain.Tick(100f, 0f, 0f, false).WokeUp);
            Assert.AreEqual(NpcState.Rescued, brain.State);
        }

        [Test]
        public void Reset_RestoresCower()
        {
            var brain = new RescueNpcBrain(_config);
            brain.Strike(10f);
            brain.MarkRescued();
            brain.Reset();
            Assert.AreEqual(NpcState.Cower, brain.State);
            Assert.AreEqual(_config.Endurance, brain.Endurance, 1e-4f);
        }
    }

    public class RescueNpcRulesTests
    {
        static readonly Vector2 Min = new(11f, -15f), Max = new(31f, 15f);

        [Test]
        public void OutsideBuilding_NeedsBothOutsideAndBelow()
        {
            float floorY = 7.2f;
            Assert.IsFalse(RescueNpcRules.IsOutsideBuilding(new Vector3(20f, 3f, 0f), Min, Max, floorY, 2f), "впав усередині (дірка)");
            Assert.IsFalse(RescueNpcRules.IsOutsideBuilding(new Vector3(10f, 7f, 0f), Min, Max, floorY, 2f), "балкон");
            Assert.IsTrue(RescueNpcRules.IsOutsideBuilding(new Vector3(9f, 4f, 0f), Min, Max, floorY, 2f));
            Assert.IsTrue(RescueNpcRules.IsOutsideBuilding(new Vector3(20f, 1f, 16f), Min, Max, floorY, 2f));
        }

        [Test]
        public void StrikeDamage_PunchAxeAndShove()
        {
            Assert.AreEqual(1f, RescueNpcRules.StrikeDamage(30f, Vector3.zero, 40f, 2.5f));
            Assert.AreEqual(2.5f, RescueNpcRules.StrikeDamage(45f, Vector3.zero, 40f, 2.5f));
            Assert.AreEqual(0f, RescueNpcRules.StrikeDamage(45f, Vector3.forward * 3f, 40f, 2.5f), "поштовх тілом не ранить");
        }

        [Test]
        public void PunchKnocks_EveryNth()
        {
            Assert.IsFalse(RescueNpcRules.PunchKnocks(1, 4));
            Assert.IsTrue(RescueNpcRules.PunchKnocks(4, 4));
            Assert.IsTrue(RescueNpcRules.PunchKnocks(8, 4));
            Assert.IsFalse(RescueNpcRules.PunchKnocks(4, 0));
        }

        [Test]
        public void ChaseVelocity_ApproachesStopsAndReturnsHome()
        {
            var home = Vector3.zero;
            var v = RescueNpcRules.ChaseVelocity(Vector3.zero, new Vector3(4f, 0f, 0f), home, 1.3f, 7f, 2f);
            Assert.AreEqual(2f, v.x, 1e-4f);
            v = RescueNpcRules.ChaseVelocity(Vector3.zero, new Vector3(1f, 0f, 0f), home, 1.3f, 7f, 2f);
            Assert.AreEqual(Vector3.zero, v);
            v = RescueNpcRules.ChaseVelocity(new Vector3(3f, 0f, 0f), new Vector3(10f, 0f, 0f), home, 1.3f, 7f, 2f);
            Assert.Less(v.x, 0f, "ціль поза повідцем — назад додому");
        }

        [Test]
        public void ParseFloor_FromAnchorName()
        {
            Assert.IsTrue(FireDemo.EditorTools.RescueBuilder.TryParseFloor("F5_2", out int f));
            Assert.AreEqual(5, f);
            Assert.IsFalse(FireDemo.EditorTools.RescueBuilder.TryParseFloor("Window", out _));
        }
    }
}
