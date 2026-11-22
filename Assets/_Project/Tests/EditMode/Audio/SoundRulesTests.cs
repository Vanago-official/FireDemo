using FireDemo.Audio;
using NUnit.Framework;

namespace FireDemo.Tests.Audio
{
    public class SoundRulesTests
    {
        [Test]
        public void PickVariant_EmptyAndSingle()
        {
            Assert.AreEqual(-1, SoundRules.PickVariant(0, -1, 0.5f));
            Assert.AreEqual(0, SoundRules.PickVariant(1, 0, 0.9f));
        }

        [Test]
        public void PickVariant_NeverRepeatsPrevious()
        {
            for (int previous = 0; previous < 4; previous++)
            {
                for (float r = 0f; r < 1f; r += 0.05f)
                {
                    int pick = SoundRules.PickVariant(4, previous, r);
                    Assert.AreNotEqual(previous, pick);
                    Assert.That(pick, Is.InRange(0, 3));
                }
            }
        }

        [Test]
        public void PickVariant_CoversAllOthers()
        {
            var seen = new bool[3];
            for (float r = 0f; r < 1f; r += 0.1f) seen[SoundRules.PickVariant(3, 1, r)] = true;
            Assert.IsTrue(seen[0]);
            Assert.IsFalse(seen[1]);
            Assert.IsTrue(seen[2]);
        }

        [Test]
        public void PickVariant_RandomOneDoesNotOverflow()
        {
            Assert.AreEqual(2, SoundRules.PickVariant(3, -1, 1f));
        }

        [Test]
        public void Rolloff_FullAtZero_SilentAtMax_Monotonic()
        {
            Assert.AreEqual(1f, SoundRules.Rolloff(0f));
            Assert.AreEqual(0f, SoundRules.Rolloff(1f));
            float previous = 1f;
            for (float x = 0.05f; x < 1f; x += 0.05f)
            {
                float v = SoundRules.Rolloff(x);
                Assert.Less(v, previous);
                previous = v;
            }
        }

        [Test]
        public void Audibility_2DIgnoresDistance()
        {
            Assert.AreEqual(0.5f, SoundRules.Audibility(0.5f, 1000f, 10f, 0f), 1e-5f);
            Assert.AreEqual(0f, SoundRules.Audibility(0.5f, 20f, 10f, 1f), 1e-5f);
        }

        [Test]
        public void Cooldown()
        {
            Assert.IsTrue(SoundRules.CooldownPassed(0f, float.NegativeInfinity, 1f));
            Assert.IsFalse(SoundRules.CooldownPassed(1.5f, 1f, 1f));
            Assert.IsTrue(SoundRules.CooldownPassed(2f, 1f, 1f));
        }

        [Test]
        public void ChooseVoice_PrefersFree()
        {
            var busy = new[] { true, false, true };
            Assert.AreEqual(1, SoundRules.ChooseVoice(busy, new[] { 0, 0, 0 }, new[] { 1f, 1f, 1f }, 255, 0f));
        }

        [Test]
        public void ChooseVoice_StealsLeastImportantThenQuietest()
        {
            var busy = new[] { true, true, true };
            var priority = new[] { 10, 200, 200 };
            var audibility = new[] { 0.1f, 0.5f, 0.2f };
            Assert.AreEqual(2, SoundRules.ChooseVoice(busy, priority, audibility, 128, 0.01f));
            Assert.AreEqual(2, SoundRules.ChooseVoice(busy, priority, audibility, 200, 0.3f));
        }

        [Test]
        public void ChooseVoice_SkipsWhenNewIsLessImportantOrQuieter()
        {
            var busy = new[] { true, true };
            var priority = new[] { 50, 50 };
            var audibility = new[] { 0.4f, 0.6f };
            Assert.AreEqual(-1, SoundRules.ChooseVoice(busy, priority, audibility, 100, 1f));
            Assert.AreEqual(-1, SoundRules.ChooseVoice(busy, priority, audibility, 50, 0.3f));
        }

        [Test]
        public void Approach_ConvergesAndSnaps()
        {
            float v = 0f;
            for (int i = 0; i < 200; i++) v = SoundRules.Approach(v, 1f, 5f, 0.02f);
            Assert.AreEqual(1f, v);
            Assert.AreEqual(0.5f, SoundRules.Approach(0.5f, 0.5f, 5f, 0.02f));
        }
    }
}
