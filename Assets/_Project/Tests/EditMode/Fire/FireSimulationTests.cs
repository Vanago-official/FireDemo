using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public class FireSimulationTests
    {
        FireConfig _config;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<FireConfig>();
            _config.BaseFuel = 10f;
            _config.StartIntensity = 0.5f;
            _config.IntensityGrowth = 0.1f;
            _config.SpreadRadius = 2f;
            _config.SpreadHeat = 1f;
            _config.HeatDecay = 0.05f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        static Vector3[] Line(params float[] xs)
        {
            var p = new Vector3[xs.Length];
            for (int i = 0; i < xs.Length; i++) p[i] = new Vector3(xs[i], 0f, 0f);
            return p;
        }

        static void Run(FireSimulation sim, float seconds, float dt = 0.2f)
        {
            for (float t = 0f; t < seconds; t += dt) sim.Tick(dt);
        }

        [Test]
        public void StartsIntact_AndCold()
        {
            var sim = new FireSimulation(_config, Line(0f, 1f));
            Assert.AreEqual(FireNodeState.Intact, sim.State(0));
            Assert.AreEqual(0, sim.BurningCount);
        }

        [Test]
        public void Ignite_OnlyIntactNode()
        {
            var sim = new FireSimulation(_config, Line(0f));
            Assert.IsTrue(sim.Ignite(0));
            Assert.IsFalse(sim.Ignite(0));
            Assert.AreEqual(FireNodeState.Burning, sim.State(0));
            Assert.AreEqual(0.5f, sim.Intensity(0), 1e-5);
        }

        [Test]
        public void Fire_SpreadsToNeighbour()
        {
            var sim = new FireSimulation(_config, Line(0f, 1f));
            sim.Ignite(0);
            Run(sim, 5f);
            Assert.AreEqual(FireNodeState.Burning, sim.State(1));
        }

        [Test]
        public void Fire_DoesNotReach_OutOfRadius()
        {
            var sim = new FireSimulation(_config, Line(0f, 5f));
            sim.Ignite(0);
            Run(sim, 8f);
            Assert.AreEqual(FireNodeState.Intact, sim.State(1));
        }

        [Test]
        public void BlockedPair_DoesNotSpread()
        {
            var sim = new FireSimulation(_config, Line(0f, 1f), isBlocked: (a, b) => true);
            sim.Ignite(0);
            Run(sim, 8f);
            Assert.AreEqual(FireNodeState.Intact, sim.State(1));
        }

        [Test]
        public void Fire_BurnsOut_WhenFuelEnds()
        {
            var sim = new FireSimulation(_config, Line(0f));
            sim.Ignite(0);
            Run(sim, 30f);
            Assert.AreEqual(FireNodeState.BurntOut, sim.State(0));
            Assert.IsFalse(sim.Ignite(0));
        }

        [Test]
        public void FuelScale_MakesNodeBurnLonger()
        {
            var sim = new FireSimulation(_config, Line(0f, 10f), new[] { 1f, 3f });
            sim.Ignite(0);
            sim.Ignite(1);
            Run(sim, 15f);
            Assert.AreEqual(FireNodeState.BurntOut, sim.State(0));
            Assert.AreEqual(FireNodeState.Burning, sim.State(1));
        }

        [Test]
        public void ZeroFuelNode_StartsBurntOut()
        {
            var sim = new FireSimulation(_config, Line(0f), new[] { 0f });
            Assert.AreEqual(FireNodeState.BurntOut, sim.State(0));
        }

        [Test]
        public void Cooling_ExtinguishesFire_ButKeepsFuel()
        {
            var sim = new FireSimulation(_config, Line(0f));
            sim.Ignite(0);
            float fuel = sim.Fuel(0);
            var result = sim.ApplyCooling(Vector3.zero, 0.5f, 1f);
            Assert.AreEqual(1, result.NodesHit);
            Assert.AreEqual(1, result.Extinguished);
            Assert.AreEqual(FireNodeState.Intact, sim.State(0));
            Assert.AreEqual(fuel, sim.Fuel(0), 1e-5);
            Assert.IsTrue(sim.Ignite(0), "Погашений вузол може спалахнути знову");
        }

        [Test]
        public void WeakCooling_OnlyReducesIntensity()
        {
            var sim = new FireSimulation(_config, Line(0f));
            sim.Ignite(0);
            var result = sim.ApplyCooling(Vector3.zero, 0.5f, 0.1f);
            Assert.AreEqual(0, result.Extinguished);
            Assert.AreEqual(0.4f, sim.Intensity(0), 1e-5);
        }

        [Test]
        public void Cooling_OutsideRadius_DoesNothing()
        {
            var sim = new FireSimulation(_config, Line(0f));
            sim.Ignite(0);
            var result = sim.ApplyCooling(new Vector3(3f, 0f, 0f), 1f, 10f);
            Assert.AreEqual(0, result.NodesHit);
            Assert.AreEqual(FireNodeState.Burning, sim.State(0));
        }

        [Test]
        public void Cooling_ReportsElectricalFire()
        {
            var sim = new FireSimulation(_config, Line(0f, 0.5f));
            sim.SetElectrical(1, true);
            sim.Ignite(0);
            Assert.IsFalse(sim.ApplyCooling(Vector3.zero, 1f, 0.01f).TouchedElectricalFire, "Електричний вузол не горить");
            sim.Ignite(1);
            Assert.IsTrue(sim.ApplyCooling(Vector3.zero, 1f, 0.01f).TouchedElectricalFire);
        }

        [Test]
        public void Cooling_IntactNode_PreventsIgnition()
        {
            var sim = new FireSimulation(_config, Line(0f, 1f));
            sim.Ignite(0);
            for (int i = 0; i < 40; i++)
            {
                sim.Tick(0.2f);
                sim.ApplyCooling(new Vector3(1f, 0f, 0f), 0.3f, 1f);
            }
            Assert.AreEqual(FireNodeState.Intact, sim.State(1));
        }

        [Test]
        public void Reset_RestoresEverything()
        {
            var sim = new FireSimulation(_config, Line(0f, 1f));
            sim.Ignite(0);
            Run(sim, 30f);
            sim.Reset();
            Assert.AreEqual(FireNodeState.Intact, sim.State(0));
            Assert.AreEqual(FireNodeState.Intact, sim.State(1));
            Assert.AreEqual(10f, sim.Fuel(0), 1e-5);
        }

        [Test]
        public void NearestNode_RespectsMaxDistance()
        {
            var sim = new FireSimulation(_config, Line(0f, 4f));
            Assert.AreEqual(1, sim.NearestNode(new Vector3(3f, 0f, 0f), 2f));
            Assert.AreEqual(-1, sim.NearestNode(new Vector3(2f, 0f, 0f), 1f));
        }

        [Test]
        public void Encode_KeepsElectricalFlag()
        {
            var state = FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Burning, 1f, true), out float intensity, out bool electrical);
            Assert.AreEqual(FireNodeState.Burning, state);
            Assert.IsTrue(electrical);
            Assert.AreEqual(1f, intensity, 1e-5);
            FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Burning, 0.5f, false), out _, out bool plain);
            Assert.IsFalse(plain);
            FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Intact, 0f, true), out _, out bool intact);
            Assert.IsFalse(intact, "Цілий вузол не «електричний вогонь»");
        }

        [Test]
        public void Encode_RoundTrips()
        {
            Assert.AreEqual(FireNodeState.Intact, FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Intact, 0f), out _));
            Assert.AreEqual(FireNodeState.BurntOut, FireSimulation.Decode(FireSimulation.Encode(FireNodeState.BurntOut, 0f), out _));
            var state = FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Burning, 1f), out float full);
            Assert.AreEqual(FireNodeState.Burning, state);
            Assert.AreEqual(1f, full, 1e-5);
            FireSimulation.Decode(FireSimulation.Encode(FireNodeState.Burning, 0f), out float low);
            Assert.Greater(low, 0f, "Вогонь, що горить, не показується з нульовою силою");
        }
    }
}
