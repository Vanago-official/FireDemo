using System;
using FireDemo.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Level
{
    public class WallLayoutTests
    {
        const float H = 2.8f;

        static void AssertRect(Rect r, float xMin, float xMax, float yMin, float yMax)
        {
            Assert.AreEqual(xMin, r.xMin, 1e-4f, "xMin");
            Assert.AreEqual(xMax, r.xMax, 1e-4f, "xMax");
            Assert.AreEqual(yMin, r.yMin, 1e-4f, "yMin");
            Assert.AreEqual(yMax, r.yMax, 1e-4f, "yMax");
        }

        [Test]
        public void NoOpenings_OnePiece()
        {
            var pieces = WallLayout.Split(5f, H, Array.Empty<WallOpening>());
            Assert.AreEqual(1, pieces.Count);
            AssertRect(pieces[0], 0f, 5f, 0f, H);
        }

        [Test]
        public void Door_GivesSidesAndLintel()
        {
            var pieces = WallLayout.Split(5f, H, new[] { new WallOpening(2f, 1f, 0f, 2.1f) });
            Assert.AreEqual(3, pieces.Count);
            AssertRect(pieces[0], 0f, 2f, 0f, H);
            AssertRect(pieces[1], 2f, 3f, 2.1f, H);
            AssertRect(pieces[2], 3f, 5f, 0f, H);
        }

        [Test]
        public void Window_GivesSillAndLintel()
        {
            var pieces = WallLayout.Split(5f, H, new[] { new WallOpening(2f, 1.2f, 0.9f, 2.1f) });
            Assert.AreEqual(4, pieces.Count);
            AssertRect(pieces[1], 2f, 3.2f, 0f, 0.9f);
            AssertRect(pieces[2], 2f, 3.2f, 2.1f, H);
        }

        [Test]
        public void FullHeightOpeningAtStart_GivesOnlyRest()
        {
            var pieces = WallLayout.Split(5f, H, new[] { new WallOpening(0f, 1f, 0f, H) });
            Assert.AreEqual(1, pieces.Count);
            AssertRect(pieces[0], 1f, 5f, 0f, H);
        }

        [Test]
        public void UnsortedOpenings_AreSorted()
        {
            var pieces = WallLayout.Split(10f, H, new[]
            {
                new WallOpening(6f, 1f, 0f, H),
                new WallOpening(2f, 1f, 0f, H),
            });
            Assert.AreEqual(3, pieces.Count);
            AssertRect(pieces[1], 3f, 6f, 0f, H);
        }

        [Test]
        public void OverlappingOpenings_Throw()
        {
            Assert.Throws<ArgumentException>(() => WallLayout.Split(10f, H, new[]
            {
                new WallOpening(2f, 2f, 0f, 2f),
                new WallOpening(3f, 1f, 0f, 2f),
            }));
        }

        [Test]
        public void OpeningOutsideWall_Throws()
        {
            Assert.Throws<ArgumentException>(() =>
                WallLayout.Split(5f, H, new[] { new WallOpening(4.5f, 1f, 0f, 2f) }));
        }

        [Test]
        public void OpeningTallerThanWall_Throws()
        {
            Assert.Throws<ArgumentException>(() =>
                WallLayout.Split(5f, H, new[] { new WallOpening(1f, 1f, 0f, 3f) }));
        }
    }
}
