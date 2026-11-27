using System.Collections.Generic;
using FireDemo.Core;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.EditMode.Core
{
    public sealed class CinematicMathTests
    {
        [Test]
        public void Ease_EndsFixed_AllKinds()
        {
            foreach (CinematicEase e in System.Enum.GetValues(typeof(CinematicEase)))
            {
                Assert.AreEqual(0f, CinematicMath.Ease(e, 0f), 1e-5f, e.ToString());
                Assert.AreEqual(1f, CinematicMath.Ease(e, 1f), 1e-5f, e.ToString());
            }
            Assert.Less(CinematicMath.Ease(CinematicEase.In, 0.5f), 0.5f, "розгін — спершу повільно");
            Assert.Greater(CinematicMath.Ease(CinematicEase.Out, 0.5f), 0.5f, "гальмування — спершу швидко");
        }

        [Test]
        public void Path_PassesThroughAllPoints()
        {
            var points = new List<Vector3> { Vector3.zero, new(10f, 0f, 0f), new(10f, 0f, 10f) };
            Assert.That(Vector3.Distance(CinematicMath.Path(points, 0f), points[0]), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(CinematicMath.Path(points, 0.5f), points[1]), Is.LessThan(1e-3f), "рівні відрізки — середина в точці Via");
            Assert.That(Vector3.Distance(CinematicMath.Path(points, 1f), points[2]), Is.LessThan(1e-4f));
        }

        [Test]
        public void Path_TwoPoints_IsStraightLine()
        {
            var points = new List<Vector3> { Vector3.zero, new(4f, 2f, 0f) };
            Assert.That(Vector3.Distance(CinematicMath.Path(points, 0.25f), new Vector3(1f, 0.5f, 0f)), Is.LessThan(1e-5f));
        }

        [Test]
        public void Path_IsContinuous_NoJumps()
        {
            var points = new List<Vector3> { new(0f, 20f, -40f), new(-2f, 14f, -25f), new(1f, 6f, -10f), new(3f, 2f, 0f) };
            var prev = CinematicMath.Path(points, 0f);
            for (int i = 1; i <= 200; i++)
            {
                var p = CinematicMath.Path(points, i / 200f);
                Assert.Less(Vector3.Distance(prev, p), 1f, $"крок {i}");
                prev = p;
            }
        }

        [Test]
        public void Handheld_ZeroAmplitude_IsStill_AndBounded()
        {
            Assert.AreEqual(Vector3.zero, CinematicMath.Handheld(3.3f, 0f));
            for (float t = 0f; t < 10f; t += 0.37f)
            {
                var h = CinematicMath.Handheld(t, 1.5f);
                Assert.LessOrEqual(Mathf.Abs(h.x), 1.5f + 1e-4f);
                Assert.LessOrEqual(Mathf.Abs(h.y), 1.5f + 1e-4f);
            }
        }

        [Test]
        public void Decay_OneAtStart_ZeroAfter()
        {
            Assert.AreEqual(1f, CinematicMath.Decay(0f, 2f), 1e-5f);
            Assert.AreEqual(0f, CinematicMath.Decay(2f, 2f), 1e-5f);
            Assert.AreEqual(0f, CinematicMath.Decay(-0.1f, 2f), 1e-5f);
        }
    }
}
