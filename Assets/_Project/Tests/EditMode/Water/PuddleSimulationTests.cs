using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public class PuddleSimulationTests
    {
        PuddleConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<PuddleConfig>();
            _config.MaxPuddles = 3;
            _config.RadiusPerSqrtVolume = 0.5f;
            _config.MinRadius = 0.25f;
            _config.MaxRadius = 3f;
            _config.SpreadSpeed = 1f;
            _config.MergeMargin = 0.3f;
            _config.HeightTolerance = 0.4f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        [Test]
        public void AddWater_CreatesPuddle_ThatSpreads()
        {
            var sim = new PuddleSimulation(_config);
            Assert.AreEqual(0, sim.AddWater(Vector3.zero, 4f));
            Assert.AreEqual(0.25f, sim[0].Radius, 1e-5);
            for (int i = 0; i < 10; i++) sim.Tick(0.2f);
            Assert.AreEqual(1f, sim[0].Radius, 1e-4, "√4 × 0.5 = 1 м");
        }

        [Test]
        public void WaterNearby_MergesIntoPuddle()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(Vector3.zero, 1f);
            Assert.AreEqual(0, sim.AddWater(new Vector3(0.4f, 0f, 0f), 3f));
            Assert.AreEqual(1, sim.Count);
            Assert.AreEqual(4f, sim[0].Volume, 1e-5);
        }

        [Test]
        public void WaterFarAway_OrOnAnotherFloor_MakesNewPuddle()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(Vector3.zero, 1f);
            sim.AddWater(new Vector3(5f, 0f, 0f), 1f);
            sim.AddWater(new Vector3(0f, 2f, 0f), 1f);
            Assert.AreEqual(3, sim.Count);
        }

        [Test]
        public void AtLimit_WaterGoesToNearestPuddle()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(new Vector3(0f, 0f, 0f), 1f);
            sim.AddWater(new Vector3(5f, 0f, 0f), 1f);
            sim.AddWater(new Vector3(10f, 0f, 0f), 1f);
            Assert.AreEqual(1, sim.AddWater(new Vector3(6f, 0f, 0f), 2f));
            Assert.AreEqual(3, sim.Count);
            Assert.AreEqual(3f, sim[1].Volume, 1e-5);
        }

        [Test]
        public void Radius_IsCapped()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(Vector3.zero, 1000f);
            for (int i = 0; i < 50; i++) sim.Tick(0.2f);
            Assert.AreEqual(3f, sim[0].Radius, 1e-4);
        }

        [Test]
        public void PuddleAt_ChecksRadiusAndHeight()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(Vector3.zero, 4f);
            for (int i = 0; i < 10; i++) sim.Tick(0.2f);
            Assert.AreEqual(0, sim.PuddleAt(new Vector3(0.9f, 0.1f, 0f)));
            Assert.AreEqual(-1, sim.PuddleAt(new Vector3(1.2f, 0f, 0f)));
            Assert.AreEqual(0, sim.PuddleAt(new Vector3(1.2f, 0f, 0f), 0.3f));
            Assert.AreEqual(-1, sim.PuddleAt(new Vector3(0f, 1.2f, 0f)), "Фен у руках над калюжею — не в калюжі");
        }

        [Test]
        public void Electrified_AndClear()
        {
            var sim = new PuddleSimulation(_config);
            sim.AddWater(Vector3.zero, 1f);
            sim.SetElectrified(0, true);
            Assert.IsTrue(sim[0].Electrified);
            sim.Clear();
            Assert.AreEqual(0, sim.Count);
        }
    }
}
