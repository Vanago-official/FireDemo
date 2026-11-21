using FireDemo.UI;
using NUnit.Framework;

namespace FireDemo.Tests.UI
{
    public class HudBarRulesTests
    {
        [Test]
        public void Damage_FillDropsAtOnce_GhostWaitsThenChases()
        {
            Assert.AreEqual(0.5f, HudBarRules.Fill(1f, 0.5f, 0f, 0.4f, 1f, 0.1f), "заливка — одразу");
            Assert.AreEqual(1f, HudBarRules.Ghost(1f, 0.5f, 0.1f, 0.4f, 1f, 0.1f), "слід — ще пауза");
            Assert.AreEqual(0.9f, HudBarRules.Ghost(1f, 0.5f, 0.5f, 0.4f, 1f, 0.1f), 1e-5f);
            Assert.AreEqual(0.5f, HudBarRules.Ghost(0.52f, 0.5f, 0.5f, 0.4f, 1f, 0.1f), "не проскакує ціль");
        }

        [Test]
        public void Heal_GhostJumpsAtOnce_FillWaitsThenGrows()
        {
            Assert.AreEqual(0.8f, HudBarRules.Ghost(0.5f, 0.8f, 0f, 0.4f, 1f, 0.1f), "аванс — одразу");
            Assert.AreEqual(0.5f, HudBarRules.Fill(0.5f, 0.8f, 0.1f, 0.4f, 1f, 0.1f), "заливка — ще пауза");
            Assert.AreEqual(0.6f, HudBarRules.Fill(0.5f, 0.8f, 0.5f, 0.4f, 1f, 0.1f), 1e-5f);
            Assert.AreEqual(0.8f, HudBarRules.Fill(0.79f, 0.8f, 0.5f, 0.4f, 1f, 0.1f), "не проскакує ціль");
        }

        [Test]
        public void RestartsDelay_OnlyAfterQuiet()
        {
            Assert.IsTrue(HudBarRules.RestartsDelay(1f, 60, 0.3f, 3), "окремий удар після тиші");
            Assert.IsFalse(HudBarRules.RestartsDelay(0.016f, 1, 0.3f, 3), "щокадровий жар");
            Assert.IsFalse(HudBarRules.RestartsDelay(0.5f, 1, 0.3f, 3), "низький FPS: зміна щокадру — не тиша");
        }

        [Test]
        public void Pulse_OnlyBelowThreshold()
        {
            Assert.AreEqual(0f, HudBarRules.Pulse(0.5f, 0.3f, 0.15f, 1f));
            Assert.AreEqual(0f, HudBarRules.Pulse(0f, 0.3f, 0.15f, 1f), "нуль — не пульсує");
            Assert.AreEqual(0f, HudBarRules.Pulse(0.1f, 0f, 0.15f, 1f), "поріг 0 — без пульсу");
            Assert.Greater(HudBarRules.Pulse(0.1f, 0.3f, 0.25f, 1f), 0f);
        }

        [Test]
        public void Pulse_StrongerWhenLower()
        {
            // На піку хвилі (t = 0.25 при 1 Гц).
            Assert.Greater(HudBarRules.Pulse(0.05f, 0.3f, 0.25f, 1f), HudBarRules.Pulse(0.25f, 0.3f, 0.25f, 1f));
        }

        [Test]
        public void Shake_DecaysToZero()
        {
            Assert.AreEqual(0f, HudBarRules.Shake(0.4f, 0.35f, 10f, 20f), "після тривалості");
            Assert.AreEqual(0f, HudBarRules.Shake(-0.1f, 0.35f, 10f, 20f));
            float early = System.Math.Abs(HudBarRules.Shake(0.0125f, 0.35f, 10f, 20f));
            float late = System.Math.Abs(HudBarRules.Shake(0.3125f, 0.35f, 10f, 20f));
            Assert.Greater(early, late);
        }
    }
}
