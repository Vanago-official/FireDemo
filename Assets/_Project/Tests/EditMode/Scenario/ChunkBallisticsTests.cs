using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class ChunkBallisticsTests
    {
        ScenarioConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<ScenarioConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void Launch_IsDeterministic_AndGoesOutward()
        {
            ChunkBallistics.Launch(3, new Vector3(0f, 0.5f, 1f), Vector3.left, _config, out var v1, out var w1);
            ChunkBallistics.Launch(3, new Vector3(0f, 0.5f, 1f), Vector3.left, _config, out var v2, out var w2);
            Assert.AreEqual(v1, v2, "Однаково на всіх машинах");
            Assert.AreEqual(w1, w2);
            Assert.Less(v1.x, -_config.ChunkOutwardSpeed.x + 1e-3f, "Назовні (−x)");
            Assert.Greater(v1.z, 0f, "Розліт убік від центру вибуху");

            ChunkBallistics.Launch(4, new Vector3(0f, 0.5f, 1f), Vector3.left, _config, out var other, out _);
            Assert.AreNotEqual(v1, other, "Різні шматки — різні швидкості");
        }

        [Test]
        public void Position_FollowsParabola_ThenRestsOnGround()
        {
            var start = new Vector3(11f, 16f, -8f);
            var v = new Vector3(-6f, 2f, 1f);
            var p = ChunkBallistics.Position(start, v, 0f, 0.3f, 0.5f, out bool resting, out _);
            Assert.IsFalse(resting);
            Assert.AreEqual(start.x + v.x * 0.5f, p.x, 1e-4f);
            Assert.AreEqual(start.y + v.y * 0.5f - 0.5f * ChunkBallistics.Gravity * 0.25f, p.y, 1e-4f);

            var end = ChunkBallistics.Position(start, v, 0f, 0.3f, 30f, out resting, out float flight);
            Assert.IsTrue(resting);
            Assert.AreEqual(0f, end.y, 1e-4f);
            Assert.Less(end.x, start.x - 6f, "Відлетів від стіни");
            Assert.Less(flight, 30f, "Лежачи не крутиться");
        }

        [Test]
        public void Position_NeverBelowGround()
        {
            var start = new Vector3(0f, 10f, 0f);
            var v = new Vector3(3f, 5f, 0f);
            for (float t = 0f; t < 6f; t += 0.05f)
                Assert.GreaterOrEqual(ChunkBallistics.Position(start, v, 0.2f, 0.5f, t, out _, out _).y, 0.2f - 1e-4f);
        }
    }
}
