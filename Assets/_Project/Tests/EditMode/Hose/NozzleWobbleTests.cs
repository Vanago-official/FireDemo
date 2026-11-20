using FireDemo.Hose;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Hose
{
    public class NozzleWobbleTests
    {
        HoseConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<HoseConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void NoPressure_StaysOnAim()
        {
            var w = new NozzleWobble(_config, 1f);
            for (int i = 0; i < 200; i++) w.Step(0f, 0.02f);
            Assert.AreEqual(Vector2.zero, w.Angle);
        }

        [Test]
        public void FullPressure_Swings_WithinLimit_AndRises()
        {
            var w = new NozzleWobble(_config, 1f);
            float maxAngle = 0f, sumPitch = 0f;
            for (int i = 0; i < 500; i++)
            {
                w.Step(1f, 0.02f);
                maxAngle = Mathf.Max(maxAngle, w.Angle.magnitude);
                sumPitch += w.Angle.y;
            }
            Assert.Greater(maxAngle, 5f);
            Assert.LessOrEqual(maxAngle, _config.NozzleMaxAngle + 1e-3f);
            // Задирає вгору: у середньому pitch від'ємний.
            Assert.Less(sumPitch / 500f, 0f);
        }

        [Test]
        public void Released_ReturnsToAim()
        {
            var w = new NozzleWobble(_config, 2f);
            for (int i = 0; i < 200; i++) w.Step(1f, 0.02f);
            for (int i = 0; i < 300; i++) w.Step(0f, 0.02f);
            Assert.Less(w.Angle.magnitude, 0.5f);
        }
    }
}
