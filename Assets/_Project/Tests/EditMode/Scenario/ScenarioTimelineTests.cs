using FireDemo.Scenario;
using NUnit.Framework;

namespace FireDemo.Tests.Scenario
{
    public class ScenarioTimelineTests
    {
        // Вибух на 3 с, реакція 2 с, кадри 4 + 5 + 3 с (приїзд — кадр 1, огородження — кадр 2), повернення 1 с.
        static ScenarioTimeline Make() => new(3f, 2f, new[] { 4f, 5f, 3f }, 1f, 1, 2);

        [Test]
        public void Times_AreSummedFromParts()
        {
            var t = Make();
            Assert.AreEqual(3f, t.ExplosionTime, 1e-5);
            Assert.AreEqual(5f, t.CutsceneStart, 1e-5);
            Assert.AreEqual(17f, t.CutsceneEnd, 1e-5);
            Assert.AreEqual(18f, t.End, 1e-5);
        }

        [Test]
        public void NegativeOrNaN_IsIdle_WithNothingShown()
        {
            var t = Make();
            foreach (double e in new[] { -1.0, double.NaN })
            {
                var f = t.Evaluate(e, false);
                Assert.AreEqual(ScenarioPhase.Idle, f.Phase);
                Assert.IsFalse(f.Exploded);
                Assert.IsFalse(f.ControlsLocked);
                Assert.AreEqual(0f, f.VehicleProgress);
                Assert.AreEqual(0f, f.BarrierProgress);
            }
        }

        [Test]
        public void BeforeExplosion_PlayersControl()
        {
            var f = Make().Evaluate(1.0, false);
            Assert.AreEqual(ScenarioPhase.Calm, f.Phase);
            Assert.IsFalse(f.ControlsLocked);
            Assert.IsFalse(f.Exploded);
        }

        [Test]
        public void Reaction_LocksControls_ButNotCamera()
        {
            var f = Make().Evaluate(4.0, false);
            Assert.AreEqual(ScenarioPhase.Reaction, f.Phase);
            Assert.IsTrue(f.Exploded);
            Assert.AreEqual(1f, f.SinceExplosion, 1e-5);
            Assert.IsTrue(f.ControlsLocked);
            Assert.IsFalse(f.OwnsCamera);
        }

        [Test]
        public void Cutscene_PicksShotAndProgress()
        {
            var t = Make();
            var first = t.Evaluate(6.0, false);
            Assert.AreEqual(ScenarioPhase.Cutscene, first.Phase);
            Assert.AreEqual(0, first.Shot);
            Assert.AreEqual(0.25f, first.ShotProgress, 1e-5);
            Assert.IsTrue(first.OwnsCamera);

            var second = t.Evaluate(11.5, false);
            Assert.AreEqual(1, second.Shot);
            Assert.AreEqual(0.5f, second.ShotProgress, 1e-5);
        }

        [Test]
        public void Vehicles_ArriveInTheirShot_BarriersInTheirs()
        {
            var t = Make();
            var beforeArrival = t.Evaluate(7.0, false);
            Assert.AreEqual(0f, beforeArrival.VehicleProgress);

            var midArrival = t.Evaluate(11.5, false);
            Assert.AreEqual(0.5f, midArrival.VehicleProgress, 1e-5);
            Assert.AreEqual(0f, midArrival.BarrierProgress);

            var barriers = t.Evaluate(15.5, false);
            Assert.AreEqual(1f, barriers.VehicleProgress);
            Assert.AreEqual(0.5f, barriers.BarrierProgress, 1e-5);
        }

        [Test]
        public void Return_KeepsCamera_ThenDoneReleasesIt()
        {
            var t = Make();
            var back = t.Evaluate(17.5, false);
            Assert.AreEqual(ScenarioPhase.Return, back.Phase);
            Assert.AreEqual(0.5f, back.ReturnProgress, 1e-5);
            Assert.IsTrue(back.OwnsCamera);

            var done = t.Evaluate(18.0, false);
            Assert.AreEqual(ScenarioPhase.Done, done.Phase);
            Assert.IsFalse(done.ControlsLocked);
            Assert.IsFalse(done.OwnsCamera);
            Assert.AreEqual(1f, done.VehicleProgress);
            Assert.AreEqual(1f, done.BarrierProgress);
        }

        [Test]
        public void Skip_JumpsToDone_EvenBeforeExplosion()
        {
            var f = Make().Evaluate(1.0, true);
            Assert.AreEqual(ScenarioPhase.Done, f.Phase);
            Assert.IsTrue(f.Exploded);
            Assert.GreaterOrEqual(f.SinceExplosion, ScenarioTimeline.SkippedSinceExplosion);
            Assert.AreEqual(1f, f.VehicleProgress);
        }

        [Test]
        public void Lagged_StartsLater_AndStillFinishes()
        {
            Assert.AreEqual(0f, ScenarioTimeline.Lagged(0.2f, 0.25f));
            Assert.AreEqual(0.5f, ScenarioTimeline.Lagged(0.625f, 0.25f), 1e-5);
            Assert.AreEqual(1f, ScenarioTimeline.Lagged(1f, 0.25f), 1e-5);
        }

        [Test]
        public void Easing_KeepsEnds()
        {
            Assert.AreEqual(0f, ScenarioTimeline.EaseInOut(0f));
            Assert.AreEqual(1f, ScenarioTimeline.EaseInOut(1f));
            Assert.AreEqual(0f, ScenarioTimeline.EaseOut(0f));
            Assert.AreEqual(1f, ScenarioTimeline.EaseOut(1f));
            Assert.Greater(ScenarioTimeline.EaseOut(0.5f), 0.5f);
        }
    }
}
