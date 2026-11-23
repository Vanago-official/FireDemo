using FireDemo.UI;
using NUnit.Framework;

namespace FireDemo.Tests.UI
{
    public class SlideshowRulesTests
    {
        [Test]
        public void Empty_NoSlides()
        {
            var f = SlideshowRules.Evaluate(3.0, 0, 4f, 1f);
            Assert.AreEqual(-1, f.Current);
        }

        [Test]
        public void Hold_ThenFade_ThenNext()
        {
            var f = SlideshowRules.Evaluate(2.0, 3, 4f, 1f);
            Assert.AreEqual(0, f.Current);
            Assert.AreEqual(1, f.Next);
            Assert.AreEqual(0f, f.Blend);

            f = SlideshowRules.Evaluate(4.5, 3, 4f, 1f);
            Assert.AreEqual(0.5f, f.Blend, 1e-4f);

            f = SlideshowRules.Evaluate(5.2, 3, 4f, 1f);
            Assert.AreEqual(1, f.Current);
            Assert.AreEqual(2, f.Next);
            Assert.AreEqual(0f, f.Blend);
        }

        [Test]
        public void WrapsAround()
        {
            var f = SlideshowRules.Evaluate(14.5, 3, 4f, 1f);
            Assert.AreEqual(2, f.Current);
            Assert.AreEqual(0, f.Next);
        }

        [Test]
        public void Motion_ContinuesAcrossHandoff()
        {
            // Наступний слайд наприкінці переходу має той самий прогрес, що й на початку свого кроку як поточний.
            var end = SlideshowRules.Evaluate(4.999, 3, 4f, 1f);
            var start = SlideshowRules.Evaluate(5.0, 3, 4f, 1f);
            Assert.AreEqual(end.NextMotion, start.CurrentMotion, 1e-3f);
        }
    }
}
