using FireDemo.Mission;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.EditMode.Mission
{
    public sealed class StrikeCameraRulesTests
    {
        static readonly Vector2 Street = new(-9f, 6f);
        static readonly Vector3 Target = new(11.1f, 12.6f, 0f);
        static readonly Vector3 From = Target + new Vector3(-25f, 80f, 15f);
        const float Impact = 2.25f, Flight = 0.7f;

        [Test]
        public void Eye_OnStreet_OppositeSideToMissile()
        {
            var eye = StrikeCameraRules.Eye(Target, From, Street);
            Assert.That(eye.x, Is.InRange(Street.x, Street.y));
            Assert.Less(eye.z, Target.z, "ракета з +z — камера з −z, щоб ракета перетинала кадр");
            var roof = StrikeCameraRules.Eye(new Vector3(20.3f, 18.8f, 0f), From, Street);
            Assert.That(roof.x, Is.InRange(Street.x, Street.y), "дах — центр будинку, камера все одно на вулиці");
        }

        [Test]
        public void Look_IsContinuous_ThroughMissileAppearanceAndImpact()
        {
            var prev = StrikeCameraRules.Evaluate(Target, From, 0f, Impact, Flight, Street);
            for (int i = 1; i <= 600; i++)
            {
                float t = i * 0.01f;
                var pose = StrikeCameraRules.Evaluate(Target, From, t, Impact, Flight, Street);
                Assert.Less(Vector3.Distance(prev.Look, pose.Look), 1.5f, $"погляд стрибнув на t={t}");
                Assert.Less(Vector3.Distance(prev.Eye, pose.Eye), 0.5f, $"камера стрибнула на t={t}");
                prev = pose;
            }
        }

        [Test]
        public void Impact_WidensFov_AndKicksBack()
        {
            var before = StrikeCameraRules.Evaluate(Target, From, Impact - 0.01f, Impact, Flight, Street);
            var after = StrikeCameraRules.Evaluate(Target, From, Impact + 0.4f, Impact, Flight, Street);
            Assert.Greater(after.Fov, before.Fov + 10f);
            Assert.Greater(Vector3.Distance(after.Eye, Target), Vector3.Distance(before.Eye, Target));
        }

        [Test]
        public void CameraTime_ForwardThenRewindsToZero()
        {
            Assert.AreEqual(1f, StrikeCameraRules.CameraTime(1.0, 3f, 2.5f, 3f), 1e-5f);
            Assert.AreEqual(5.5f, StrikeCameraRules.CameraTime(5.5, 3f, 2.5f, 3f), 1e-5f);
            Assert.AreEqual(0f, StrikeCameraRules.CameraTime(8.5, 3f, 2.5f, 3f), 1e-5f, "кінець перемотки — початок шляху");
            Assert.Less(StrikeCameraRules.CameraTime(7.0, 3f, 2.5f, 3f), 5.5f);
        }
    }
}
