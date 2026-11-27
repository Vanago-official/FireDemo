using System.Collections.Generic;
using FireDemo.Core;
using NUnit.Framework;

namespace FireDemo.Tests.Core
{
    public class GameSettingsTests
    {
        sealed class MemoryStore : ISettingsStore
        {
            public readonly Dictionary<string, float> Values = new();
            public int Flushes;
            public bool HasKey(string key) => Values.ContainsKey(key);
            public float GetFloat(string key) => Values[key];
            public void SetFloat(string key, float value) => Values[key] = value;
            public void Flush() => Flushes++;
        }

        [Test]
        public void Defaults_WhenStoreEmpty()
        {
            var s = new GameSettings();
            s.Load(new MemoryStore());
            Assert.AreEqual(GameSettings.DefaultSensitivity, s.Sensitivity);
            Assert.AreEqual(GameSettings.DefaultFov, s.Fov);
            Assert.AreEqual(GameSettings.DefaultVolume, s.Volume);
            Assert.IsTrue(s.Fullscreen);
            Assert.IsFalse(s.ShowDeaths, "лічильник смертей за замовчуванням вимкнено");
            Assert.AreEqual(GraphicsPreset.Balanced, s.Graphics.Preset);
            Assert.IsTrue(s.Graphics.VSync);
        }

        [Test]
        public void SaveThenLoad_RoundTrips()
        {
            var store = new MemoryStore();
            var a = new GameSettings { Sensitivity = 1.7f, Fov = 85f, Volume = 0.3f, Fullscreen = false, ShowDeaths = true };
            a.Graphics.Shadows = ShadowSetting.Off;
            a.Graphics.VSync = false;
            a.Save(store);
            Assert.AreEqual(1, store.Flushes);

            var b = new GameSettings();
            b.Load(store);
            Assert.AreEqual(1.7f, b.Sensitivity, 1e-6f);
            Assert.AreEqual(85f, b.Fov, 1e-6f);
            Assert.AreEqual(0.3f, b.Volume, 1e-6f);
            Assert.IsFalse(b.Fullscreen);
            Assert.IsTrue(b.ShowDeaths);
            Assert.AreEqual(ShadowSetting.Off, b.Graphics.Shadows);
            Assert.IsFalse(b.Graphics.VSync);
        }

        [Test]
        public void Values_AreClamped()
        {
            var s = new GameSettings { Sensitivity = 100f, Fov = 10f, Volume = -1f };
            Assert.AreEqual(GameSettings.MaxSensitivity, s.Sensitivity);
            Assert.AreEqual(GameSettings.MinFov, s.Fov);
            Assert.AreEqual(0f, s.Volume);
        }

        [Test]
        public void Load_BrokenValues_FallBackOrClamp()
        {
            var store = new MemoryStore();
            store.Values["settings.sensitivity"] = float.NaN;
            store.Values["settings.fov"] = 500f;
            var s = new GameSettings();
            s.Load(store);
            Assert.AreEqual(GameSettings.DefaultSensitivity, s.Sensitivity);
            Assert.AreEqual(GameSettings.MaxFov, s.Fov);
        }

        [Test]
        public void WaterLimit_DefaultClampedAndRoundTrips()
        {
            var s = new GameSettings();
            Assert.AreEqual(GameSettings.DefaultWater, s.WaterLimit);
            s.WaterLimit = 5000f;
            Assert.AreEqual(GameSettings.MaxWater, s.WaterLimit);
            s.WaterLimit = 1f;
            Assert.AreEqual(GameSettings.MinWater, s.WaterLimit);

            var store = new MemoryStore();
            new GameSettings { WaterLimit = 80f }.Save(store);
            var loaded = new GameSettings();
            loaded.Load(store);
            Assert.AreEqual(80f, loaded.WaterLimit);
        }
    }
}
