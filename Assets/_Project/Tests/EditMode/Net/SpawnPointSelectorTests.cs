using FireDemo.Net;
using NUnit.Framework;

namespace FireDemo.Tests.Net
{
    public class SpawnPointSelectorTests
    {
        [TestCase(0, 4, 0)]
        [TestCase(3, 4, 3)]
        [TestCase(4, 4, 0)]
        [TestCase(5, 2, 1)]
        [TestCase(-1, 4, 0)]
        public void Select_WrapsAround(int connected, int points, int expected)
        {
            Assert.AreEqual(expected, SpawnPointSelector.Select(connected, points));
        }

        [Test]
        public void NoPoints_ReturnsMinusOne()
        {
            Assert.AreEqual(-1, SpawnPointSelector.Select(2, 0));
        }
    }
}
