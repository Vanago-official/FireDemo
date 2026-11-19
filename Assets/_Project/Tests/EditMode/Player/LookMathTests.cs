using FireDemo.Player;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Player
{
    public class LookMathTests
    {
        [Test]
        public void Pitch_IsClamped()
        {
            var (_, pitchDown) = LookMath.Apply(0f, 0f, new Vector2(0f, -10000f), 1f, 85f);
            var (_, pitchUp) = LookMath.Apply(0f, 0f, new Vector2(0f, 10000f), 1f, 85f);
            Assert.AreEqual(85f, pitchDown, 1e-4f);
            Assert.AreEqual(-85f, pitchUp, 1e-4f);
        }

        [Test]
        public void Yaw_WrapsTo0_360()
        {
            var (yaw, _) = LookMath.Apply(350f, 0f, new Vector2(20f, 0f), 1f, 85f);
            Assert.AreEqual(10f, yaw, 1e-4f);
        }

        [Test]
        public void Sensitivity_ScalesDelta()
        {
            var (yaw, pitch) = LookMath.Apply(0f, 0f, new Vector2(10f, 10f), 0.5f, 85f);
            Assert.AreEqual(5f, yaw, 1e-4f);
            Assert.AreEqual(-5f, pitch, 1e-4f);
        }
    }
}
