using System.Collections.Generic;
using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public class FireCouplingTests
    {
        static readonly FireCouplingSettings Settings = new()
        {
            CellReach = 0.25f,
            CellBelow = 1f,
            CellWeight = 0.5f,
            ObjectReach = 0.4f,
            ObjectWeight = 1f,
        };

        // Клітинки 1 м у ряд на підлозі (y = 0.1) і ще одна на поверсі вище.
        static FireCoupling Floor(out Vector3[] cells)
        {
            cells = new[]
            {
                new Vector3(0f, 0.1f, 0f), new Vector3(1f, 0.1f, 0f), new Vector3(2f, 0.1f, 0f), new Vector3(3f, 0.1f, 0f),
                new Vector3(1f, 3.7f, 0f),
            };
            return new FireCoupling(cells, cells.Length, 1f);
        }

        [Test]
        public void CellsUnder_ObjectOnFloor_TakesFootprintOnly()
        {
            var coupling = Floor(out _);
            // Диван x 0.8..2.2, низ на підлозі.
            var sofa = new Bounds(new Vector3(1.5f, 0.45f, 0f), new Vector3(1.4f, 0.9f, 0.8f));
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, coupling.CellsUnder(sofa, Settings));
        }

        [Test]
        public void CellsUnder_ObjectOnTable_StillSeesFloor_NotFloorAbove()
        {
            var coupling = Floor(out _);
            var lamp = new Bounds(new Vector3(1f, 1f, 0f), new Vector3(0.2f, 0.4f, 0.2f)); // низ на 0.8 м
            CollectionAssert.AreEquivalent(new[] { 1 }, coupling.CellsUnder(lamp, Settings));
        }

        [Test]
        public void CellsUnder_SmallObjectBetweenNodes_TakesNearest()
        {
            var coupling = Floor(out _);
            var box = new Bounds(new Vector3(2.4f, 0.1f, 0f), new Vector3(0.1f, 0.2f, 0.1f));
            CollectionAssert.AreEquivalent(new[] { 2 }, coupling.CellsUnder(box, Settings));
        }

        [Test]
        public void ObjectLink_FallsOffWithGap()
        {
            var a = new Bounds(Vector3.zero, Vector3.one);
            float touching = FireCoupling.ObjectLinkWeight(a, new Bounds(new Vector3(1f, 0f, 0f), Vector3.one), Settings);
            float near = FireCoupling.ObjectLinkWeight(a, new Bounds(new Vector3(1.3f, 0f, 0f), Vector3.one), Settings);
            float far = FireCoupling.ObjectLinkWeight(a, new Bounds(new Vector3(2f, 0f, 0f), Vector3.one), Settings);
            Assert.AreEqual(1f, touching, 1e-4f);
            Assert.That(near, Is.GreaterThan(0f).And.LessThan(touching));
            Assert.AreEqual(0f, far);
        }

        [Test]
        public void AddLinks_ConnectsObjectsToCellsAndEachOther()
        {
            var coupling = Floor(out _);
            var bodies = new List<FireBodyShape>
            {
                new() { Node = 10, Bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(0.5f, 1f, 0.5f)) },
                new() { Node = 11, Bounds = new Bounds(new Vector3(0.6f, 0.5f, 0f), new Vector3(0.5f, 1f, 0.5f)) },
                new() { Node = 12, Bounds = new Bounds(new Vector3(3f, 0.5f, 0f), new Vector3(0.5f, 1f, 0.5f)) },
            };
            var edges = new List<FireEdge>();
            coupling.AddLinks(bodies, Settings, edges);
            Assert.IsTrue(edges.Exists(e => e.A == 0 && e.B == 10));
            Assert.IsTrue(edges.Exists(e => e.A == 3 && e.B == 12));
            Assert.IsTrue(edges.Exists(e => e.A == 10 && e.B == 11), "Сусіди гріють одне одного");
            Assert.IsFalse(edges.Exists(e => e.A == 10 && e.B == 12), "Далекі — ні");
        }
    }
}
