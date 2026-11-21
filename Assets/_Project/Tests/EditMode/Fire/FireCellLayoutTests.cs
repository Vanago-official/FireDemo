using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public class FireCellLayoutTests
    {
        static FireAreaBox Box(float cx, float cz, float sx, float sz, int material, float y = 0f) =>
            new() { Center = new Vector3(cx, y, cz), Size = new Vector2(sx, sz), Material = material, SolidCheckHeight = 2f };

        [Test]
        public void Area_IsSplitIntoCells()
        {
            // 0..4 м з кроком 1 — по 5 точок ґратки на вісь.
            var cells = FireCellLayout.Generate(new[] { Box(2f, 2f, 4f, 4f, 0) }, 1f);
            Assert.AreEqual(25, cells.Count);
            Assert.AreEqual(FireCellLayout.CellLift, cells[0].Position.y, 1e-4f);
        }

        [Test]
        public void OverlappingAreas_DoNotDuplicate_LaterOverridesMaterial()
        {
            var cells = FireCellLayout.Generate(new[] { Box(2f, 2f, 4f, 4f, 0), Box(2f, 2f, 2f, 2f, 1) }, 1f);
            Assert.AreEqual(25, cells.Count);
            int overridden = 0;
            foreach (var c in cells) if (c.Material == 1) overridden++;
            Assert.AreEqual(9, overridden);
        }

        [Test]
        public void ExcludeArea_RemovesCells()
        {
            var cells = FireCellLayout.Generate(new[] { Box(2f, 2f, 4f, 4f, 0), Box(2f, 2f, 2f, 2f, -1) }, 1f);
            Assert.AreEqual(16, cells.Count);
        }

        [Test]
        public void SolidColumns_AreSkipped()
        {
            var cells = FireCellLayout.Generate(new[] { Box(2f, 2f, 4f, 4f, 0) }, 1f, (p, h) => Mathf.Approximately(p.x, 2f));
            Assert.AreEqual(20, cells.Count);
        }

        [Test]
        public void Order_IsDeterministic()
        {
            var areas = new[] { Box(2f, 2f, 4f, 4f, 0, 3f), Box(1f, 1f, 2f, 2f, 0) };
            var a = FireCellLayout.Generate(areas, 1f);
            var b = FireCellLayout.Generate(areas, 1f);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i].Position, b[i].Position);
        }

        [Test]
        public void Links_EightNeighbours_AndVertical()
        {
            // 2×2 на двох поверхах (3 м).
            var cells = FireCellLayout.Generate(new[] { Box(0.5f, 0.5f, 1f, 1f, 0), Box(0.5f, 0.5f, 1f, 1f, 0, 3f) }, 1f);
            Assert.AreEqual(8, cells.Count);
            var links = FireCellLayout.Links(cells, 1f, 0.5f, 1f, 4f);
            // На поверсі: 4 сторони + 2 діагоналі = 6; два поверхи — 12; вертикальних — 4.
            Assert.AreEqual(16, links.Count);
            int diagonal = 0;
            foreach (var l in links) if (Mathf.Approximately(l.Weight, 0.5f)) diagonal++;
            Assert.AreEqual(4, diagonal);
        }

        [Test]
        public void Links_TooHighRise_NotVertical()
        {
            var cells = FireCellLayout.Generate(new[] { Box(0f, 0f, 0f, 0f, 0), Box(0f, 0f, 0f, 0f, 0, 10f) }, 1f);
            Assert.AreEqual(2, cells.Count);
            Assert.AreEqual(0, FireCellLayout.Links(cells, 1f, 0.5f, 1f, 4f).Count);
        }
    }
}
