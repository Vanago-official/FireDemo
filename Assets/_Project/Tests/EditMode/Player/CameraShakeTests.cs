using FireDemo.Player;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Player
{
    public class CameraShakeTests
    {
        PlayerMovementConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<PlayerMovementConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void Add_DecaysToZero()
        {
            var shake = new CameraShake(_config);
            shake.Add(1f, 10f);
            shake.Step(0.02f);
            Assert.Greater(shake.Trauma, 0.9f);
            for (int i = 0; i < 100; i++) shake.Step(0.02f);
            Assert.AreEqual(0f, shake.Trauma);
            Assert.AreEqual(Vector3.zero, shake.Angles);
        }

        [Test]
        public void Hold_KeepsTrauma_ForDuration()
        {
            var shake = new CameraShake(_config);
            shake.Hold(0.8f, 30f, 1f);
            for (int i = 0; i < 40; i++) shake.Step(0.02f);
            Assert.AreEqual(0.8f, shake.Trauma, 1e-4f);
            for (int i = 0; i < 20; i++) shake.Step(0.02f);
            Assert.AreEqual(0f, shake.Trauma, 1e-4f);
        }

        [Test]
        public void Angles_WithinLimit()
        {
            var shake = new CameraShake(_config);
            shake.Hold(1f, 30f, 5f);
            for (int i = 0; i < 100; i++)
            {
                shake.Step(0.02f);
                Assert.LessOrEqual(Mathf.Abs(shake.Angles.x), _config.ShakeMaxAngle + 1e-4f);
            }
        }
    }
}
