using FireDemo.Player;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Player
{
    public class CameraSpringTests
    {
        PlayerMovementConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<PlayerMovementConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void Landing_DipsCamera_ThenRecovers()
        {
            var spring = new CameraSpring(_config);
            spring.Step(Vector3.zero, 0f, 10f, true, 0.05f);
            Assert.Less(spring.Offset.y, -0.01f);
            Assert.GreaterOrEqual(spring.Offset.y, -_config.CameraMaxDip - 1e-5f);
            for (int i = 0; i < 200; i++) spring.Step(Vector3.zero, 0f, 0f, true, 0.02f);
            Assert.AreEqual(0f, spring.Offset.y, 1e-3f);
        }

        [Test]
        public void StrafeRight_TiltsRight_WithinLimit()
        {
            var spring = new CameraSpring(_config);
            for (int i = 0; i < 200; i++) spring.Step(new Vector3(100f, 0f, 0f), 1f, 0f, true, 0.02f);
            Assert.Less(spring.Roll, 0f);
            Assert.AreEqual(-_config.CameraMaxTilt, spring.Roll, 0.05f);
        }

        [Test]
        public void Standing_NoBob()
        {
            var spring = new CameraSpring(_config);
            for (int i = 0; i < 50; i++) spring.Step(Vector3.zero, 0f, 0f, true, 0.02f);
            Assert.AreEqual(Vector3.zero, spring.Offset);
        }

        [Test]
        public void Running_Bobs()
        {
            var spring = new CameraSpring(_config);
            float min = 0f;
            for (int i = 0; i < 100; i++)
            {
                spring.Step(new Vector3(0f, 0f, _config.SprintSpeed), 0f, 0f, true, 0.02f);
                min = Mathf.Min(min, spring.Offset.y);
            }
            Assert.Less(min, -_config.CameraBobAmplitude * 0.5f);
        }
    }
}
