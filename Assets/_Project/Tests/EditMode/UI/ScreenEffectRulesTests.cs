using FireDemo.UI;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.UI
{
    public class ScreenEffectRulesTests
    {
        ScreenEffectsConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<ScreenEffectsConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void Calm_GivesBaseVignette_NoFlash()
        {
            var frame = ScreenEffectRules.Evaluate(_config, 0f, 1f, 0f, 0f);
            Assert.AreEqual(_config.BaseVignette, frame.Vignette, 1e-4f);
            Assert.AreEqual(0f, frame.Exposure, 1e-4f);
            Assert.AreEqual(Color.white, frame.Tint);
        }

        [Test]
        public void NearFire_VignetteGrows()
        {
            float far = ScreenEffectRules.Evaluate(_config, 0.3f, 1f, 0f, 0f).Vignette;
            float close = ScreenEffectRules.Evaluate(_config, 0.9f, 1f, 0f, 0f).Vignette;
            float inFire = ScreenEffectRules.Evaluate(_config, 1f, 1f, 0f, 0f).Vignette;
            Assert.Greater(far, _config.BaseVignette);
            Assert.Greater(close, far);
            Assert.AreEqual(_config.HeatVignette, inFire, 1e-4f);
        }

        [Test]
        public void LowHealth_ZeroAboveThreshold_OneAtZero()
        {
            Assert.AreEqual(0f, ScreenEffectRules.LowHealth(0.5f, 0.4f));
            Assert.AreEqual(0f, ScreenEffectRules.LowHealth(0.4f, 0.4f));
            Assert.AreEqual(0.5f, ScreenEffectRules.LowHealth(0.2f, 0.4f), 1e-4f);
            Assert.AreEqual(1f, ScreenEffectRules.LowHealth(0f, 0.4f));
        }

        [Test]
        public void LowHealth_RedVignette_PulsesWithHeartbeat()
        {
            float beat = ScreenEffectRules.Evaluate(_config, 0f, 0.1f, 0.08f, 0f).Vignette;
            float rest = ScreenEffectRules.Evaluate(_config, 0f, 0.1f, 0.7f, 0f).Vignette;
            Assert.Greater(beat, rest);
            var color = ScreenEffectRules.Evaluate(_config, 0f, 0.1f, 0.7f, 0f).VignetteColor;
            Assert.Greater(color.r, color.g);
            Assert.Greater(color.r, color.b);
        }

        [Test]
        public void PulseRate_FasterWhenWeaker()
        {
            Assert.Greater(ScreenEffectRules.PulseRate(1f, 70f, 140f), ScreenEffectRules.PulseRate(0f, 70f, 140f));
            Assert.AreEqual(70f / 60f, ScreenEffectRules.PulseRate(0f, 70f, 140f), 1e-4f);
        }

        [Test]
        public void Heartbeat_InRange_AndPeriodic()
        {
            for (float p = 0f; p < 3f; p += 0.01f)
            {
                float h = ScreenEffectRules.Heartbeat(p);
                Assert.That(h, Is.InRange(0f, 1f));
                Assert.AreEqual(h, ScreenEffectRules.Heartbeat(p + 1f), 1e-3f);
            }
        }

        [Test]
        public void Burning_OrangeVignette_WarmTint_Flickers()
        {
            var calm = ScreenEffectRules.Evaluate(_config, 0f, 1f, 0f, 0f, 1f, 0f);
            Assert.AreEqual(_config.BurnVignette, calm.Vignette, 1e-4f);
            Assert.Greater(calm.VignetteColor.r, calm.VignetteColor.b);
            Assert.Less(calm.Tint.b, 1f);
            float up = ScreenEffectRules.Evaluate(_config, 0f, 1f, 0f, 0f, 1f, 1f).Vignette;
            float down = ScreenEffectRules.Evaluate(_config, 0f, 1f, 0f, 0f, 1f, -1f).Vignette;
            Assert.Greater(up, down);
        }

        [Test]
        public void Burning_Zero_SameAsWithout()
        {
            var a = ScreenEffectRules.Evaluate(_config, 0.5f, 0.8f, 0.3f, 0f);
            var b = ScreenEffectRules.Evaluate(_config, 0.5f, 0.8f, 0.3f, 0f, 0f, 1f);
            Assert.AreEqual(a.Vignette, b.Vignette, 1e-5f);
            Assert.AreEqual(a.Tint, b.Tint);
        }

        [Test]
        public void Burning_WithLowHealth_StaysRed()
        {
            var frame = ScreenEffectRules.Evaluate(_config, 1f, 0.1f, 0.7f, 0f, 1f, 0f);
            Assert.Greater(frame.VignetteColor.r, frame.VignetteColor.g * 3f);
        }

        [Test]
        public void Shock_FlashesAndTintsBlue()
        {
            var frame = ScreenEffectRules.Evaluate(_config, 0f, 1f, 0f, 1f);
            Assert.AreEqual(_config.ShockFlashExposure, frame.Exposure, 1e-4f);
            Assert.GreaterOrEqual(frame.Vignette, _config.ShockVignette - 1e-4f);
            Assert.Greater(frame.VignetteColor.b, frame.VignetteColor.r);
        }
    }
}
