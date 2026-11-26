using System.Collections.Generic;
using FireDemo.Core;
using NUnit.Framework;

namespace FireDemo.Tests.Core
{
    public class GraphicsOptionsTests
    {
        sealed class MemoryStore : ISettingsStore
        {
            public readonly Dictionary<string, float> Values = new();
            public bool HasKey(string key) => Values.ContainsKey(key);
            public float GetFloat(string key) => Values[key];
            public void SetFloat(string key, float value) => Values[key] = value;
            public void Flush() { }
        }

        [TestCase(GraphicsPreset.Performance)]
        [TestCase(GraphicsPreset.Balanced)]
        [TestCase(GraphicsPreset.Beautiful)]
        public void ApplyPreset_IsRecognized(GraphicsPreset preset)
        {
            var g = new GraphicsOptions();
            g.ApplyPreset(preset);
            Assert.AreEqual(preset, g.Preset);
        }

        [Test]
        public void ManualChange_MakesCustom_AndVSyncOrFpsDoNot()
        {
            var g = new GraphicsOptions();
            g.ApplyPreset(GraphicsPreset.Balanced);
            g.VSync = !g.VSync;
            g.FpsLimit = FpsLimit.Unlimited;
            Assert.AreEqual(GraphicsPreset.Balanced, g.Preset);
            g.Ssao = true;
            Assert.AreEqual(GraphicsPreset.Custom, g.Preset);
        }

        [Test]
        public void Values_AreClampedAndRounded()
        {
            var g = new GraphicsOptions { RenderScale = 0.1f, ParticleDensity = 7f, ViewDistance = 123f };
            Assert.AreEqual(GraphicsOptions.MinRenderScale, g.RenderScale, 1e-6f);
            Assert.AreEqual(GraphicsOptions.MaxParticleDensity, g.ParticleDensity, 1e-6f);
            Assert.AreEqual(120f, g.ViewDistance, 1e-6f);
            g.RenderScale = 0.83f;
            Assert.AreEqual(0.85f, g.RenderScale, 1e-5f);
        }

        [Test]
        public void SaveThenLoad_RoundTrips()
        {
            var store = new MemoryStore();
            var a = new GraphicsOptions();
            a.ApplyPreset(GraphicsPreset.Performance);
            a.Antialiasing = AntialiasingSetting.Smaa;
            a.FpsLimit = FpsLimit.Fps120;
            a.VSync = false;
            a.Save(store);

            var b = new GraphicsOptions();
            b.Load(store);
            Assert.IsTrue(a.SameAs(b));
            Assert.AreEqual(FpsLimit.Fps120, b.FpsLimit);
            Assert.IsFalse(b.VSync);
            Assert.AreEqual(GraphicsPreset.Custom, b.Preset);
        }

        [Test]
        public void Load_EmptyStore_IsBalanced()
        {
            var g = new GraphicsOptions();
            g.Load(new MemoryStore());
            Assert.AreEqual(GraphicsPreset.Balanced, g.Preset);
            Assert.AreEqual(FpsLimit.Fps60, g.FpsLimit);
        }

        [Test]
        public void Load_LegacyShadowsOff_MigratesToOff()
        {
            var store = new MemoryStore();
            store.Values["settings.shadows"] = 0f;
            var g = new GraphicsOptions();
            g.Load(store);
            Assert.AreEqual(ShadowSetting.Off, g.Shadows);
        }

        [Test]
        public void Load_BrokenEnum_FallsBack()
        {
            var store = new MemoryStore();
            store.Values["settings.gfx.aa"] = 42f;
            store.Values["settings.gfx.renderScale"] = float.NaN;
            var g = new GraphicsOptions();
            g.Load(store);
            Assert.AreEqual(AntialiasingSetting.Fxaa, g.Antialiasing);
            Assert.AreEqual(1f, g.RenderScale, 1e-6f);
        }

        [Test]
        public void Change_ClampsNumbers_TogglesBools()
        {
            var g = new GraphicsOptions();
            g.ApplyPreset(GraphicsPreset.Balanced);
            g.Change(GraphicsOption.RenderScale, 1);
            Assert.AreEqual(1f, g.RenderScale, 1e-6f);
            g.Change(GraphicsOption.RenderScale, -2);
            Assert.AreEqual(0.9f, g.RenderScale, 1e-5f);
            g.Change(GraphicsOption.ViewDistance, 5);
            Assert.AreEqual(GraphicsOptions.MaxViewDistance, g.ViewDistance, 1e-6f);
            bool bloom = g.Bloom;
            g.Change(GraphicsOption.Bloom, -1);
            Assert.AreEqual(!bloom, g.Bloom);
        }

        [Test]
        public void Step_WrapsAround()
        {
            Assert.AreEqual(ShadowSetting.Off, GraphicsOptions.Step(ShadowSetting.High, 1));
            Assert.AreEqual(ShadowSetting.High, GraphicsOptions.Step(ShadowSetting.Off, -1));
        }
    }
}
