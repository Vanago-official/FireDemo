using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public sealed class WetSpotsTests
    {
        WaterVfxConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<WaterVfxConfig>();
            _config.MaxSpots = 3;
            _config.MergeDistance = 0.1f;
            _config.SpotMinSize = 0.1f;
            _config.SpotMaxSize = 0.3f;
            _config.SpotGrowPerHit = 0.05f;
            _config.SpotHoldSeconds = 1f;
            _config.SpotDrySeconds = 2f;
            _config.DripSpeed = 0.5f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void HitNearby_SameSurface_GrowsExistingSpot()
        {
            var spots = new WetSpots(_config);
            int a = spots.Hit(Vector3.zero, Vector3.forward, out bool first);
            int b = spots.Hit(new Vector3(0.15f, 0f, 0f), Vector3.forward, out bool second);

            Assert.IsTrue(first);
            Assert.IsFalse(second);
            Assert.AreEqual(a, b);
            Assert.AreEqual(0.15f, spots[a].Size, 1e-4f);
        }

        [Test]
        public void HitNearby_OtherSurface_MakesNewSpot()
        {
            var spots = new WetSpots(_config);
            int a = spots.Hit(Vector3.zero, Vector3.forward, out _);
            int b = spots.Hit(Vector3.zero, Vector3.right, out bool created);

            Assert.IsTrue(created);
            Assert.AreNotEqual(a, b);
        }

        [Test]
        public void Size_IsCapped()
        {
            var spots = new WetSpots(_config);
            int i = 0;
            for (int k = 0; k < 20; k++) i = spots.Hit(Vector3.zero, Vector3.up, out _);
            Assert.AreEqual(_config.SpotMaxSize, spots[i].Size, 1e-4f);
        }

        [Test]
        public void Spot_StaysWetDuringHold_ThenDries()
        {
            var spots = new WetSpots(_config);
            int i = spots.Hit(Vector3.zero, Vector3.up, out _);

            spots.Tick(0.9f);
            Assert.AreEqual(1f, spots[i].Wetness, 1e-4f);

            for (int k = 0; k < 40; k++) spots.Tick(0.1f);
            Assert.IsFalse(spots[i].Active);
        }

        [Test]
        public void Drip_GrowsWhileWet()
        {
            var spots = new WetSpots(_config);
            int i = spots.Hit(Vector3.zero, Vector3.forward, out _);
            spots.Tick(1f);
            Assert.AreEqual(0.5f, spots[i].Drip, 1e-4f);
        }

        [Test]
        public void Full_ReplacesDriestSpot()
        {
            var spots = new WetSpots(_config);
            int a = spots.Hit(new Vector3(0f, 0f, 0f), Vector3.up, out _);
            spots.Tick(1.5f); // a почала висихати
            spots.Hit(new Vector3(5f, 0f, 0f), Vector3.up, out _);
            spots.Hit(new Vector3(10f, 0f, 0f), Vector3.up, out _);

            int d = spots.Hit(new Vector3(15f, 0f, 0f), Vector3.up, out bool created);

            Assert.IsTrue(created);
            Assert.AreEqual(a, d);
            Assert.AreEqual(1f, spots[d].Wetness, 1e-4f);
        }

        [Test]
        public void Move_KeepsSpotAndUpdatesMerge()
        {
            var spots = new WetSpots(_config);
            int i = spots.Hit(Vector3.zero, Vector3.up, out _);
            spots.Move(i, new Vector3(3f, 0f, 0f), Vector3.up);

            int j = spots.Hit(new Vector3(3.05f, 0f, 0f), Vector3.up, out bool created);

            Assert.IsFalse(created);
            Assert.AreEqual(i, j);
        }
    }
}
