using FireDemo.Water;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Water
{
    public sealed class FluidSimulationTests
    {
        const float Dt = 1f / 30f;

        /// <summary>
        /// Підлога y = 0; за уступом (x > LedgeX) — y = −1; стіна при x = WallX; за z > SlopeZ — схил униз.
        /// «Гравець» — площина x = BodyX, яку бачать лише краплі в польоті.
        /// </summary>
        sealed class TestWorld : IFluidWorld
        {
            public float WallX = 100f, LedgeX = 100f, SlopeZ = 100f, Slope = 0.1f;
            public float SinkX = 100f, BodyX = 100f;

            float FloorY(float x, float z)
            {
                if (x > LedgeX) return -1f;
                return z > SlopeZ ? -(z - SlopeZ) * Slope : 0f;
            }

            public bool ProbeFloor(Vector3 from, float maxDistance, out Vector3 point, out Vector3 normal, out bool sink)
            {
                sink = false;
                float y = FloorY(from.x, from.z);
                point = new Vector3(from.x, y, from.z);
                normal = from.z > SlopeZ && from.x <= LedgeX ? new Vector3(0f, 1f, Slope).normalized : Vector3.up;
                float drop = from.y - y;
                return drop >= -1e-4f && drop <= maxDistance;
            }

            public bool Cast(Vector3 from, Vector3 to, float radius, out FluidHit hit)
            {
                hit = default;
                if (to.x + radius > SinkX && from.x + radius <= SinkX)
                {
                    hit = new FluidHit { Point = to, Normal = Vector3.left, Sink = true };
                    return true;
                }
                if (to.x + radius > WallX && from.x + radius <= WallX)
                {
                    float t = (WallX - radius - from.x) / (to.x - from.x);
                    var p = from + (to - from) * t;
                    hit = new FluidHit { Point = p, Normal = Vector3.left, Distance = (p - from).magnitude };
                    return true;
                }
                float floor = FloorY(to.x, to.z);
                if (to.y < floor && from.y >= FloorY(from.x, from.z) - 0.01f)
                {
                    var p = new Vector3(to.x, floor, to.z);
                    hit = new FluidHit { Point = p, Normal = Vector3.up, Distance = (p - from).magnitude };
                    return true;
                }
                return false;
            }

            public bool CastAirborne(Vector3 from, Vector3 to, float radius, out FluidHit hit)
            {
                if (to.x + radius > BodyX && from.x + radius <= BodyX)
                {
                    float t = (BodyX - radius - from.x) / (to.x - from.x);
                    var p = from + (to - from) * t;
                    hit = new FluidHit { Point = p, Normal = Vector3.left, Distance = (p - from).magnitude, Body = true };
                    return true;
                }
                return Cast(from, to, radius, out hit);
            }
        }

        FluidConfig _config;

        [SetUp]
        public void SetUp() => _config = ScriptableObject.CreateInstance<FluidConfig>();

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_config);

        static void Run(FluidSimulation sim, float seconds)
        {
            for (float t = 0f; t < seconds; t += Dt) sim.Step(Dt);
        }

        static float MaxX(FluidSimulation sim)
        {
            float max = float.MinValue;
            for (int i = 0; i < sim.Count; i++) max = Mathf.Max(max, sim.Position(i).x);
            return max;
        }

        [Test]
        public void Queries_OnFreshAndClearedSimulation_ReturnNothing()
        {
            // Регресія: порожня хеш-таблиця з нулями зациклювала запити до першого кроку.
            var sim = new FluidSimulation(_config, new TestWorld());
            Assert.AreEqual(-1, sim.Nearest(Vector3.zero, 0.4f, 0.2f));
            Assert.AreEqual(0f, sim.DepthAt(Vector3.zero));

            sim.Add(Vector3.zero, Vector3.zero, 1f, true, Vector3.up);
            Run(sim, 0.5f);
            sim.Clear();
            Assert.AreEqual(-1, sim.Nearest(Vector3.zero, 0.4f, 0.2f));
            sim.Add(new Vector3(5f, 0f, 0f), Vector3.zero, 0.04f, true, Vector3.up);
            Assert.AreEqual(-1, sim.Nearest(Vector3.zero, 0.4f, 0.2f));
        }

        [Test]
        public void PouredWater_SpreadsIntoOneCalmPuddle()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.Add(Vector3.zero, Vector3.zero, 1f, true, Vector3.up);
            Run(sim, 8f);
            sim.RebuildIslands();

            Assert.AreEqual(1, sim.IslandCount);
            Assert.Greater(sim.DepthAt(Vector3.zero), 0.5f);
            Assert.Less(MaxX(sim), 1f, "1 л не розтікається на метри");
        }

        [Test]
        public void Volume_IsConserved()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            for (int k = 0; k < 20; k++)
            {
                sim.Add(new Vector3(k * 0.1f, 0f, 0f), Vector3.right, 0.1f, true, Vector3.up);
                sim.Step(Dt);
            }
            Run(sim, 3f);
            Assert.AreEqual(2f, sim.TotalVolume, 1e-3f);
        }

        [Test]
        public void GrowingPuddles_MergeIntoOne()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.Add(new Vector3(-0.8f, 0f, 0f), Vector3.zero, 1f, true, Vector3.up);
            sim.Add(new Vector3(0.8f, 0f, 0f), Vector3.zero, 1f, true, Vector3.up);
            Run(sim, 4f);
            sim.RebuildIslands();
            Assert.Greater(sim.IslandCount, 1, "спершу калюжі окремі");

            for (int k = 0; k < 30; k++)
            {
                sim.Add(new Vector3(-0.8f, 0f, 0f), Vector3.zero, 0.1f, true, Vector3.up);
                sim.Add(new Vector3(0.8f, 0f, 0f), Vector3.zero, 0.1f, true, Vector3.up);
                Run(sim, 0.13f);
            }
            Run(sim, 4f);
            sim.RebuildIslands();

            int island = sim.Island(sim.Nearest(new Vector3(-0.8f, 0f, 0f), 0.5f, 0.2f));
            Assert.AreEqual(island, sim.Island(sim.Nearest(new Vector3(0.8f, 0f, 0f), 0.5f, 0.2f)));
            Assert.Greater(sim.DepthAt(Vector3.zero), 0.5f, "між калюжами тепер вода");
        }

        [Test]
        public void Wall_StopsWater()
        {
            var sim = new FluidSimulation(_config, new TestWorld { WallX = 0.5f });
            sim.Add(Vector3.zero, new Vector3(2f, 0f, 0f), 1f, true, Vector3.up);
            Run(sim, 4f);
            Assert.Less(MaxX(sim), 0.5f);
        }

        [Test]
        public void Slope_WaterRunsDownhill()
        {
            var sim = new FluidSimulation(_config, new TestWorld { SlopeZ = 0.3f, Slope = 0.15f });
            sim.Add(new Vector3(0f, 0f, 0.6f), Vector3.zero, 1f, true, Vector3.up);
            float startZ = Centroid(sim).z;
            Run(sim, 4f);
            Assert.Greater(Centroid(sim).z, startZ + 0.5f);
        }

        [Test]
        public void Ledge_WaterFallsToLowerFloor()
        {
            var sim = new FluidSimulation(_config, new TestWorld { LedgeX = 0.3f });
            sim.Add(Vector3.zero, new Vector3(2f, 0f, 0f), 1f, true, Vector3.up);
            Run(sim, 4f);

            float lower = 0f;
            for (int i = 0; i < sim.Count; i++)
                if (!sim.Airborne(i) && sim.Position(i).y < -0.5f) lower += sim.Volume(i);
            Assert.Greater(lower, 0.2f);
            Assert.Greater(sim.Landings.Count, 0);
        }

        [Test]
        public void Sink_SwallowsWater()
        {
            var sim = new FluidSimulation(_config, new TestWorld { SinkX = 0.3f });
            sim.Add(Vector3.zero, new Vector3(2f, 0f, 0f), 1f, true, Vector3.up);
            int before = sim.Count;
            Run(sim, 3f);
            Assert.Less(sim.Count, before);
            Assert.AreEqual(before - sim.Count, sim.RemovedIds.Count);
        }

        [Test]
        public void OverCapacity_OldestDisappear()
        {
            _config.MaxParticles = 20;
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.Add(Vector3.zero, Vector3.zero, 2f, true, Vector3.up); // 50 порцій → лишаються 20 найновіших
            Assert.AreEqual(20, sim.Count);
            Assert.AreEqual(0.8f, sim.TotalVolume, 1e-3f);
        }

        [Test]
        public void Thrown_WaterLandsAndFlows()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.Add(new Vector3(0f, 1f, 0f), new Vector3(2f, 1f, 0f), 0.5f, false, Vector3.up);
            Run(sim, 3f);
            for (int i = 0; i < sim.Count; i++) Assert.IsFalse(sim.Airborne(i));
            Assert.Greater(Centroid(sim).x, 0.5f);
        }

        [Test]
        public void Stream_FliesAnArc_LandsAhead_KeepsVolume()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            var origin = new Vector3(0f, 1.2f, 0f);
            var velocity = new Vector3(6f, 1f, 0f);
            for (int k = 0; k < 10; k++)
            {
                sim.AddStream(origin, velocity, 0.2f, 0.1f, 0.2f);
                sim.Step(0.1f);
            }
            Run(sim, 3f);

            Assert.AreEqual(2f, sim.TotalVolume, 1e-3f);
            for (int i = 0; i < sim.Count; i++) Assert.IsFalse(sim.Airborne(i), "уся вода впала");
            // Дуга з 1.2 м при 6 м/с — падає за ~3 м від сопла, а не під ним.
            Assert.Greater(Centroid(sim).x, 2f);
        }

        [Test]
        public void Stream_SpreadsAlongArc_NotInOneClump()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.AddStream(new Vector3(0f, 1.5f, 0f), new Vector3(10f, 0f, 0f), 0.4f, 0.1f, 0f);
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < sim.Count; i++)
            {
                min = Mathf.Min(min, sim.Position(i).x);
                max = Mathf.Max(max, sim.Position(i).x);
            }
            Assert.Greater(sim.Count, 5);
            Assert.Greater(max - min, 0.5f, "краплі розкладені вздовж дуги за тік");
        }

        [Test]
        public void Stream_HitsPlayer_BouncesBackAndFallsInFront()
        {
            var sim = new FluidSimulation(_config, new TestWorld { BodyX = 2f });
            for (int k = 0; k < 5; k++)
            {
                sim.AddStream(new Vector3(0f, 1.2f, 0f), new Vector3(10f, 0f, 0f), 0.2f, 0.1f, 0f);
                sim.Step(0.1f);
            }
            Run(sim, 1.5f);
            for (int i = 0; i < sim.Count; i++) Assert.IsFalse(sim.Airborne(i), "на гравці вода не лежить");
            // Без гравця струмінь упав би за ~5 м; тут розбився об нього й упав перед ним.
            Assert.Less(Centroid(sim).x, 2f);
        }

        [Test]
        public void Foam_ThickAndViscous_SpreadsLessThanWater()
        {
            var foam = ScriptableObject.CreateInstance<FluidConfig>();
            try
            {
                foam.ParticleVolume = 0.08f;
                foam.InteractionRadius = 0.32f;
                foam.RestDensity = 3.5f;
                foam.Stiffness = 6f;
                foam.NearStiffness = 20f;
                foam.ViscosityLinear = 2f;
                foam.ViscosityQuadratic = 1f;
                foam.Friction = 7f;
                foam.SlopeStaticAccel = 3.5f;

                var water = new FluidSimulation(_config, new TestWorld());
                var foamSim = new FluidSimulation(foam, new TestWorld());
                water.Add(Vector3.zero, Vector3.zero, 2f, true, Vector3.up);
                foamSim.Add(Vector3.zero, Vector3.zero, 2f, true, Vector3.up);
                Run(water, 5f);
                Run(foamSim, 5f);
                Assert.Less(MaxX(foamSim), MaxX(water), "піна лягає купкою, вода розтікається");
            }
            finally
            {
                Object.DestroyImmediate(foam);
            }
        }

        [Test]
        public void Limit_OldestWaterDisappears_NewWaterAppears()
        {
            var sim = new FluidSimulation(_config, new TestWorld()) { Limit = 10 };
            sim.Add(Vector3.zero, Vector3.zero, 0.4f, true, Vector3.up); // 10 частинок по 0.04 л
            var far = new Vector3(5f, 0f, 0f);
            sim.Add(far, Vector3.zero, 0.2f, true, Vector3.up); // ще 5 — 5 найстаріших зникають
            Assert.AreEqual(10, sim.Count);
            Assert.AreEqual(5, sim.RemovedIds.Count);
            int near = 0;
            for (int i = 0; i < sim.Count; i++)
                if ((sim.Position(i) - far).magnitude < 2f) near++;
            Assert.AreEqual(5, near, "нова вода є повністю");
        }

        [Test]
        public void Limit_Lowered_OldestParticlesRemoved()
        {
            var sim = new FluidSimulation(_config, new TestWorld());
            sim.Add(Vector3.zero, Vector3.zero, 2f, true, Vector3.up);
            Assert.AreEqual(50, sim.Count);
            sim.Limit = 20;
            sim.Step(Dt);
            Assert.AreEqual(20, sim.Count);
            Assert.AreEqual(30, sim.RemovedIds.Count, "клієнти дізнаються, що зайві частинки зникли");
        }

        static Vector3 Centroid(FluidSimulation sim)
        {
            var sum = Vector3.zero;
            for (int i = 0; i < sim.Count; i++) sum += sim.Position(i);
            return sim.Count > 0 ? sum / sim.Count : Vector3.zero;
        }
    }
}
