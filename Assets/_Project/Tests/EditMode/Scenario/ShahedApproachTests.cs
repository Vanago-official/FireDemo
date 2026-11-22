using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class ShahedApproachTests
    {
        // Вибух на 10 с, підліт 7 с (з 3 с), реакція 2 с, кадри 6 + 5 с, повернення 1 с.
        static ScenarioTimeline Make() => new(10f, 2f, new[] { 6f, 5f }, 1f, 1, 1, 7f);

        static ShahedFlight Flight() => new(new Vector3(10f, 16f, -8f), Vector3.left,
            new Vector2(280f, 30f), new Vector2(110f, 32f), new Vector2(45f, 29f), 1.5f, 1.25f);

        [Test]
        public void Approach_StartsBeforeExplosion_AndReachesOne()
        {
            var t = Make();
            Assert.AreEqual(3f, t.ApproachStart, 1e-5);

            var before = t.Evaluate(2.0, false);
            Assert.IsFalse(before.Approaching);
            Assert.AreEqual(0f, before.Approach, 1e-5);

            var mid = t.Evaluate(6.5, false);
            Assert.AreEqual(ScenarioPhase.Calm, mid.Phase);
            Assert.IsTrue(mid.Approaching);
            Assert.IsFalse(mid.ControlsLocked);
            Assert.AreEqual(0.5f, mid.Approach, 1e-4);

            var after = t.Evaluate(10.5, false);
            Assert.IsFalse(after.Approaching);
            Assert.AreEqual(1f, after.Approach, 1e-5);
        }

        [Test]
        public void Approach_LongerThanDelay_StartsAtRoundStart()
        {
            var t = new ScenarioTimeline(3f, 1f, new[] { 1f }, 1f, 0, 0, 10f);
            Assert.AreEqual(0f, t.ApproachStart, 1e-5);
            Assert.IsTrue(t.Evaluate(0.0, false).Approaching);
        }

        [Test]
        public void Skipped_IsNotApproaching()
        {
            var f = Make().Evaluate(5.0, true);
            Assert.AreEqual(ScenarioPhase.Done, f.Phase);
            Assert.IsFalse(f.Approaching);
        }

        [Test]
        public void Flight_StartsFarOutside_EndsInsideWindow()
        {
            var flight = Flight();
            var start = flight.Evaluate(0f);
            var end = flight.Evaluate(1f);
            Assert.AreEqual(10f - 280f, start.x, 1e-3);
            Assert.AreEqual(46f, start.y, 1e-3);
            Assert.AreEqual(11.5f, end.x, 1e-3, "Кінець — за точкою вибуху, усередині будинку");
            Assert.AreEqual(16f, end.y, 1e-3);
            Assert.AreEqual(-8f, end.z, 1e-3);
        }

        [Test]
        public void Flight_MovesTowardTarget_AndAccelerates()
        {
            var flight = Flight();
            float previousX = float.MinValue, previousStep = 0f;
            var previous = flight.Evaluate(0f);
            for (int i = 1; i <= 20; i++)
            {
                var p = flight.Evaluate(i / 20f);
                Assert.Greater(p.x, previousX, "Летить до будинку (+x)");
                float step = Vector3.Distance(previous, p);
                Assert.GreaterOrEqual(step, previousStep - 1e-2f, "Швидкість не падає");
                previousX = p.x;
                previousStep = step;
                previous = p;
            }
            Assert.Greater(flight.Direction(1f).x, 0.3f);
            Assert.Less(flight.Direction(1f).y, 0f, "Наприкінці — пікірування");
        }

        [Test]
        public void Replay_ShowsDroneThenBlast()
        {
            var config = ScriptableObject.CreateInstance<ScenarioConfig>();
            config.ReplayShot = 0;
            config.ReplayLead = 0.3f;
            config.ReplayFlightSpan = 0.1f;
            config.ShotDurations = new[] { 6f, 5f };
            config.ReplaySpeed = 0.5f;
            var f = new ScenarioFrame { Phase = ScenarioPhase.Cutscene, Shot = 0, ShotProgress = 0f, SinceExplosion = 2f };

            Assert.AreEqual(0.9f, ScenarioBeats.DroneProgress(f, config), 1e-4);
            Assert.Less(ScenarioBeats.BlastAge(f, config, out bool replay), 0f);
            Assert.IsTrue(replay);

            f.ShotProgress = 0.5f;
            Assert.Less(ScenarioBeats.DroneProgress(f, config), 0f);
            Assert.AreEqual(0.2f * 6f * 0.5f, ScenarioBeats.BlastAge(f, config, out _), 1e-4);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Envelopes_FadeToZero()
        {
            Assert.AreEqual(0f, ScenarioBeats.FlashEnvelope(-1f, 4f));
            Assert.Greater(ScenarioBeats.FlashEnvelope(0.1f, 4f), 0.9f);
            Assert.AreEqual(0f, ScenarioBeats.FlashEnvelope(4f, 4f));
            Assert.Greater(ScenarioBeats.TintEnvelope(1f, 5f), ScenarioBeats.TintEnvelope(3f, 5f));
            Assert.AreEqual(0f, ScenarioBeats.TintEnvelope(5f, 5f));
        }
    }
}
