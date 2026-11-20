using FireDemo.Axe;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Axe
{
    public class FragmentSlicerTests
    {
        readonly Vector3[] _centers = new Vector3[8];

        [Test]
        public void Door_SlicedAlongHeight()
        {
            var piece = FragmentSlicer.Slice(new Vector3(0.9f, 2f, 0.05f), 5, 0.08f, _centers);
            Assert.AreEqual(0.9f, piece.x, 1e-4f);
            Assert.AreEqual(0.4f, piece.y, 1e-4f);
            Assert.AreEqual(0.05f, piece.z, 1e-4f);
            Assert.AreEqual(-0.4f, _centers[0].y, 1e-4f);
            Assert.AreEqual(0.4f, _centers[4].y, 1e-4f);
            Assert.AreEqual(0f, _centers[2].y, 1e-4f);
            Assert.AreEqual(0f, _centers[0].x, 1e-4f);
        }

        [Test]
        public void Cube_GivesThinPlanks()
        {
            var piece = FragmentSlicer.Slice(Vector3.one * 0.8f, 4, 0.08f, _centers);
            Assert.AreEqual(0.08f, Mathf.Min(piece.x, Mathf.Min(piece.y, piece.z)), 1e-4f);
            Assert.AreEqual(0.8f, Mathf.Max(piece.x, Mathf.Max(piece.y, piece.z)), 1e-4f);
        }

        [Test]
        public void CountClampedToBuffer()
        {
            var small = new Vector3[2];
            var piece = FragmentSlicer.Slice(new Vector3(2f, 0.2f, 0.04f), 10, 0.08f, small);
            Assert.AreEqual(1f, piece.x, 1e-4f);
        }

        [Test]
        public void Mass_Clamped()
        {
            Assert.AreEqual(0.4f, FragmentSlicer.Mass(new Vector3(0.1f, 0.1f, 0.01f), 500f, 0.4f, 8f), 1e-4f);
            Assert.AreEqual(9f, FragmentSlicer.Mass(new Vector3(0.9f, 0.4f, 0.05f), 500f, 0.4f, 20f), 1e-3f);
            Assert.AreEqual(8f, FragmentSlicer.Mass(Vector3.one, 500f, 0.4f, 8f), 1e-4f);
        }
    }
}
