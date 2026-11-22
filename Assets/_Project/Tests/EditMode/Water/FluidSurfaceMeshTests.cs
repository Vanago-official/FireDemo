using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public sealed class FluidSurfaceMeshTests
    {
        static FluidSurfaceMesh Make() => new(new FluidSurfaceMesh.Settings
        {
            Spacing = 0.05f,
            Radius = 0.22f,
            RestThickness = 2f,
            Threshold = 0.45f,
            LevelHeight = 1f,
            TrailSeconds = 2f,
            Bulge = 0.6f,
        });

        /// <summary>Калюжа з частинок на сітці з кроком 0.13 м навколо центру.</summary>
        static void Puddle(FluidSurfaceMesh mesh, Vector3 center, int halfSize)
        {
            for (int x = -halfSize; x <= halfSize; x++)
            for (int z = -halfSize; z <= halfSize; z++)
                mesh.Splat(center + new Vector3(x * 0.13f, 0f, z * 0.13f), 0.04f, false);
        }

        [Test]
        public void TouchingPuddles_HaveWaterBetween()
        {
            var mesh = Make();
            mesh.Begin();
            Puddle(mesh, new Vector3(-0.33f, 0f, 0f), 2);
            Puddle(mesh, new Vector3(0.33f, 0f, 0f), 2);
            mesh.Build(0.1f);
            Assert.Greater(mesh.ThicknessAt(Vector3.zero), 0.45f, "між краями, що торкнулись, — вода");
        }

        [Test]
        public void FarPuddles_HaveGapBetween()
        {
            var mesh = Make();
            mesh.Begin();
            Puddle(mesh, new Vector3(-1.5f, 0f, 0f), 2);
            Puddle(mesh, new Vector3(1.5f, 0f, 0f), 2);
            mesh.Build(0.1f);
            Assert.Less(mesh.ThicknessAt(Vector3.zero), 0.05f);
            Assert.Greater(mesh.ThicknessAt(new Vector3(-1.5f, 0f, 0f)), 0.45f);
        }

        [Test]
        public void DifferentFloors_DoNotMix()
        {
            var mesh = Make();
            mesh.Begin();
            Puddle(mesh, Vector3.zero, 2);
            mesh.Build(0.1f);
            Assert.Less(mesh.ThicknessAt(new Vector3(0f, 3.6f, 0f)), 0.01f);
        }

        [Test]
        public void Trail_StaysAfterWaterLeaves_ThenDries()
        {
            var mesh = Make();
            mesh.Begin();
            Puddle(mesh, Vector3.zero, 2);
            mesh.Build(0.1f);

            mesh.Begin();
            mesh.Build(0.5f);
            Assert.Greater(mesh.TrailCount, 0, "мокрий слід лишився");
            Assert.Greater(mesh.Triangles.Count, 0, "слід малюється");

            for (int k = 0; k < 10; k++)
            {
                mesh.Begin();
                mesh.Build(0.5f);
            }
            Assert.AreEqual(0, mesh.TrailCount);
            Assert.AreEqual(0, mesh.Triangles.Count);
        }

        [Test]
        public void Vertices_FollowFloorHeight()
        {
            var mesh = Make();
            mesh.Begin();
            Puddle(mesh, new Vector3(0f, 1.2f, 0f), 1);
            mesh.Build(0.1f);
            foreach (var v in mesh.Vertices) Assert.AreEqual(1.2f, v.y, 0.02f);
        }
    }
}
