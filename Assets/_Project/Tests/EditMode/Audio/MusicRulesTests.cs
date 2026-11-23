using FireDemo.Audio;
using FireDemo.Core;
using NUnit.Framework;

namespace FireDemo.Tests.Audio
{
    public class MusicRulesTests
    {
        [Test]
        public void AutoTrack_LeavingSession_MenuAmbient()
        {
            Assert.AreEqual(MusicTrack.MenuAmbient, MusicRules.AutoTrack(true, false, GameState.Playing, null));
        }

        [Test]
        public void AutoTrack_EnteringSession_Silence()
        {
            Assert.AreEqual(MusicTrack.None, MusicRules.AutoTrack(false, true, null, null));
        }

        [Test]
        public void AutoTrack_InsideRound_LeavesScenarioInControl()
        {
            Assert.IsNull(MusicRules.AutoTrack(true, true, GameState.Lobby, GameState.Playing));
            Assert.IsNull(MusicRules.AutoTrack(true, true, GameState.Playing, GameState.Playing));
            Assert.IsNull(MusicRules.AutoTrack(false, false, null, null));
        }

        [Test]
        public void AutoTrack_BackToLobby_Silence()
        {
            Assert.AreEqual(MusicTrack.None, MusicRules.AutoTrack(true, true, GameState.Results, GameState.Lobby));
        }

        [Test]
        public void Crossfade_ReachesTargetsAndClamps()
        {
            var (inc, outg) = MusicRules.Crossfade(0f, 1f, 0.5f, 1f);
            Assert.AreEqual(0.5f, inc, 1e-5f);
            Assert.AreEqual(0.5f, outg, 1e-5f);
            (inc, outg) = MusicRules.Crossfade(inc, outg, 5f, 1f);
            Assert.AreEqual(1f, inc);
            Assert.AreEqual(0f, outg);
            (inc, outg) = MusicRules.Crossfade(0f, 1f, 0.01f, 0f);
            Assert.AreEqual(1f, inc);
            Assert.AreEqual(0f, outg);
        }
    }
}
