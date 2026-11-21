using FireDemo.Core;
using NUnit.Framework;

namespace FireDemo.Tests.Core
{
    public class GameStateMachineTests
    {
        [Test]
        public void StartsInLobby_WithInfiniteTime()
        {
            var m = new GameStateMachine(60, 5);
            Assert.AreEqual(GameState.Lobby, m.State);
            Assert.IsTrue(double.IsPositiveInfinity(m.Remaining(0)));
            Assert.IsFalse(m.Tick(1e9));
        }

        [Test]
        public void StartRound_GoesToPlaying_WithTimer()
        {
            var m = new GameStateMachine(60, 5);
            Assert.IsTrue(m.TryStartRound(10));
            Assert.AreEqual(GameState.Playing, m.State);
            Assert.AreEqual(50, m.Remaining(20), 1e-9);
        }

        [Test]
        public void StartRound_OnlyFromLobby()
        {
            var m = new GameStateMachine(60, 5);
            m.TryStartRound(0);
            Assert.IsFalse(m.TryStartRound(1));
        }

        [Test]
        public void TimerExpiry_GivesTimeUpResults()
        {
            var m = new GameStateMachine(60, 5);
            m.TryStartRound(0);
            Assert.IsFalse(m.Tick(59.9));
            Assert.IsTrue(m.Tick(60));
            Assert.AreEqual(GameState.Results, m.State);
            Assert.AreEqual(RoundOutcome.TimeUp, m.Outcome);
            Assert.AreEqual(5, m.Remaining(60), 1e-9);
        }

        [Test]
        public void EndRound_ByFeature_SetsOutcome()
        {
            var m = new GameStateMachine(60, 5);
            m.TryStartRound(0);
            Assert.IsTrue(m.TryEndRound(RoundOutcome.Victory, 30));
            Assert.AreEqual(RoundOutcome.Victory, m.Outcome);
            Assert.IsFalse(m.TryEndRound(RoundOutcome.Defeat, 31));
        }

        [Test]
        public void EndRound_WithNone_IsRejected()
        {
            var m = new GameStateMachine(60, 5);
            m.TryStartRound(0);
            Assert.IsFalse(m.TryEndRound(RoundOutcome.None, 1));
        }

        [Test]
        public void ResultsExpiry_ReturnsToLobby()
        {
            var m = new GameStateMachine(60, 5);
            m.TryStartRound(0);
            m.Tick(60);
            Assert.IsTrue(m.Tick(65));
            Assert.AreEqual(GameState.Lobby, m.State);
            Assert.AreEqual(RoundOutcome.None, m.Outcome);
            Assert.IsTrue(m.TryStartRound(70));
        }

        [Test]
        public void ExtendRound_MovesEnd_OnlyWhilePlaying()
        {
            var m = new GameStateMachine(60, 5);
            Assert.IsFalse(m.TryExtendRound(10));
            m.TryStartRound(0);
            Assert.IsTrue(m.TryExtendRound(20));
            Assert.AreEqual(80, m.Remaining(0), 1e-9);
            Assert.IsTrue(m.TryExtendRound(-5));
            Assert.AreEqual(75, m.Remaining(0), 1e-9);
        }

        [Test]
        public void Remaining_NeverNegative()
        {
            Assert.AreEqual(0, GameStateMachine.RemainingUntil(5, 10));
        }
    }
}
