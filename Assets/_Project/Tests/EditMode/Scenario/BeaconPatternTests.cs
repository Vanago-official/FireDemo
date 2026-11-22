using FireDemo.Scenario;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Scenario
{
    public class BeaconPatternTests
    {
        [Test]
        public void Lamps_AlternateSides_DoubleFlash()
        {
            const float period = 1f;
            int flashesLeft = 0, both = 0;
            float prev = 0f;
            for (float t = 0f; t < period; t += 0.005f)
            {
                float left = BeaconPattern.Lamp(t, period, 0);
                float right = BeaconPattern.Lamp(t, period, 1);
                if (left > 0f && prev == 0f) flashesLeft++;
                if (left > 0f && right > 0f) both++;
                prev = left;
            }
            Assert.AreEqual(2, flashesLeft, "Два спалахи за період");
            Assert.AreEqual(0, both, "Ліва й права не горять разом");
        }

        [Test]
        public void Siren_SilentOutsideCutscene_FadesInAndOut()
        {
            var c = ScriptableObject.CreateInstance<ScenarioConfig>();
            try
            {
                var calm = new ScenarioFrame { Phase = ScenarioPhase.Calm };
                Assert.AreEqual(0f, BeaconPattern.SirenVolume(calm, c, 0f));
                var cut = new ScenarioFrame { Phase = ScenarioPhase.Cutscene };
                Assert.Less(BeaconPattern.SirenVolume(cut, c, 0.1f), c.SirenVolume * 0.2f, "Наростає здалеку");
                Assert.AreEqual(c.SirenVolume, BeaconPattern.SirenVolume(cut, c, c.SirenFadeIn + 1f), 1e-5f);
                var back = new ScenarioFrame { Phase = ScenarioPhase.Return, ReturnProgress = 1f };
                Assert.AreEqual(0f, BeaconPattern.SirenVolume(back, c, 10f), 1e-5f);
                var done = new ScenarioFrame { Phase = ScenarioPhase.Done };
                Assert.AreEqual(0f, BeaconPattern.SirenVolume(done, c, 10f));
            }
            finally
            {
                Object.DestroyImmediate(c);
            }
        }
    }
}
