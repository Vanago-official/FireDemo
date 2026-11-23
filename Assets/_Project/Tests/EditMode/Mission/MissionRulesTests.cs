using FireDemo.Core;
using FireDemo.Mission;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.EditMode.Mission
{
    public sealed class MissionRulesTests
    {
        static readonly Rect Footprint = Rect.MinMaxRect(9.4f, -15.5f, 31.5f, 15.5f);
        const float H = 3.6f, Margin = 2.2f;
        const int Roof = 6;

        static int Floor(float x, float y, float z) => MissionRules.FloorAt(new Vector3(x, y, z), Footprint, H, Roof, Margin);

        [Test]
        public void FloorAt_OutsideFootprint_IsStreet()
        {
            Assert.AreEqual(0, Floor(-9f, 0f, 0f));
            Assert.AreEqual(0, Floor(35f, 0f, 0f));
        }

        [Test]
        public void FloorAt_OnSlab_IsThatFloor()
        {
            for (int floor = 1; floor <= 5; floor++)
                Assert.AreEqual(floor, Floor(20f, (floor - 1) * H, 0f), $"floor {floor}");
            Assert.AreEqual(Roof, Floor(20f, 18f, 0f));
        }

        [Test]
        public void FloorAt_Stairs_CountsLowerFloorOnlyWhenMostlyDown()
        {
            // Між 4-м (10.8) і 5-м (14.4): на 1 м нижче 5-го — ще 5-й, на 3 м нижче — уже 4-й.
            Assert.AreEqual(5, Floor(28f, 13.4f, 13f));
            Assert.AreEqual(4, Floor(28f, 11.4f, 13f));
        }

        [Test]
        public void FloorAt_JumpOnFloor_StaysOnFloor()
        {
            Assert.AreEqual(2, Floor(20f, H + 1f, 0f));
        }

        [Test]
        public void FloorAt_ClampedToRoof()
        {
            Assert.AreEqual(Roof, Floor(20f, 40f, 0f));
            Assert.AreEqual(1, Floor(20f, -1f, 0f));
        }

        [Test]
        public void Segments_GoFromRoofToStreet()
        {
            Assert.AreEqual(6, MissionRules.SegmentCount(Roof));
            Assert.AreEqual(6, MissionRules.FromFloor(0, Roof));
            Assert.AreEqual(5, MissionRules.TargetFloor(0, Roof));
            Assert.AreEqual(1, MissionRules.FromFloor(5, Roof));
            Assert.AreEqual(0, MissionRules.TargetFloor(5, Roof));
        }

        [Test]
        public void SegmentTime_UsesLastForMissingAndDefaultForEmpty()
        {
            var times = new[] { 40f, 35f };
            Assert.AreEqual(40f, MissionRules.SegmentTime(times, 0));
            Assert.AreEqual(35f, MissionRules.SegmentTime(times, 4));
            Assert.AreEqual(30f, MissionRules.SegmentTime(null, 0));
            Assert.AreEqual(30f, MissionRules.SegmentTime(new float[0], 2));
        }

        [Test]
        public void Evaluate_ReachedBeatsDeadline()
        {
            Assert.AreEqual(SegmentResult.Reached, MissionRules.Evaluate(4, 4, 100, 100));
            Assert.AreEqual(SegmentResult.Reached, MissionRules.Evaluate(3, 4, 200, 100));
        }

        [Test]
        public void Evaluate_PendingThenFailed()
        {
            Assert.AreEqual(SegmentResult.Pending, MissionRules.Evaluate(5, 4, 99.9, 100));
            Assert.AreEqual(SegmentResult.Failed, MissionRules.Evaluate(5, 4, 100, 100));
        }

        [Test]
        public void GameOverPhases_InOrder()
        {
            Assert.AreEqual(GameOverPhase.None, MissionRules.GameOverPhaseAt(-1, 3, 2, 3, out _));
            Assert.AreEqual(GameOverPhase.Strike, MissionRules.GameOverPhaseAt(1.5, 3, 2, 3, out float p));
            Assert.AreEqual(0.5f, p, 1e-4f);
            Assert.AreEqual(GameOverPhase.Screen, MissionRules.GameOverPhaseAt(3.5, 3, 2, 3, out _));
            Assert.AreEqual(GameOverPhase.Rewind, MissionRules.GameOverPhaseAt(5.1, 3, 2, 3, out _));
            Assert.AreEqual(GameOverPhase.Done, MissionRules.GameOverPhaseAt(8, 3, 2, 3, out p));
            Assert.AreEqual(1f, p);
        }

        [Test]
        public void ShotAt_WalksThroughShotsAndEnds()
        {
            var d = new[] { 2f, 3f };
            Assert.IsTrue(MissionRules.ShotAt(d, 1, out int shot, out float k));
            Assert.AreEqual(0, shot);
            Assert.AreEqual(0.5f, k, 1e-4f);
            Assert.IsTrue(MissionRules.ShotAt(d, 3.5, out shot, out k));
            Assert.AreEqual(1, shot);
            Assert.AreEqual(0.5f, k, 1e-4f);
            Assert.IsFalse(MissionRules.ShotAt(d, 5.01, out shot, out _));
            Assert.AreEqual(-1, shot);
            Assert.IsFalse(MissionRules.ShotAt(d, -0.1, out _, out _));
        }

        [Test]
        public void FormatTimer_RoundsUpAndHidesInfinity()
        {
            Assert.AreEqual("00:25", MissionRules.FormatTimer(24.2));
            Assert.AreEqual("01:05", MissionRules.FormatTimer(65));
            Assert.AreEqual("00:00", MissionRules.FormatTimer(-3));
            Assert.AreEqual(string.Empty, MissionRules.FormatTimer(double.PositiveInfinity));
        }

        [Test]
        public void Objective_FollowsProgress()
        {
            StringAssert.Contains("перший", MissionRules.Objective(MissionStage.Floors, 1, Roof, false, false, -1, false));
            StringAssert.Contains("щиток", MissionRules.Objective(MissionStage.Floors, 2, Roof, false, true, -1, false));
            StringAssert.Contains("кота", MissionRules.Objective(MissionStage.Floors, Roof, Roof, true, true, -1, false));
            StringAssert.Contains("3-й", MissionRules.Objective(MissionStage.Escape, Roof, Roof, true, true, 3, false));
            StringAssert.Contains("швидкої", MissionRules.Objective(MissionStage.Escape, Roof, Roof, true, true, 0, true));
            Assert.AreEqual(string.Empty, MissionRules.Objective(MissionStage.Intro, 0, Roof, false, false, -1, false));
        }

        [Test]
        public void Lines_CoverAllMissionLines()
        {
            foreach (MissionLine line in System.Enum.GetValues(typeof(MissionLine)))
                Assert.IsFalse(string.IsNullOrEmpty(MissionRules.Line(line).Text), line.ToString());
        }
    }
}
