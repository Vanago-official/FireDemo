using FireDemo.Core;
using FireDemo.Fire;
using FireDemo.Hose;
using FireDemo.Rescue;
using FireDemo.Rope;
using FireDemo.Water;
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;

namespace FireDemo.Tests.Checkpoint
{
    public class CheckpointStateTests
    {
        sealed class EmptyWorld : IFluidWorld
        {
            public bool ProbeFloor(Vector3 from, float maxDistance, out Vector3 point, out Vector3 normal, out bool sink)
            {
                sink = false;
                point = new Vector3(from.x, 0f, from.z);
                normal = Vector3.up;
                return from.y >= -1e-4f && from.y <= maxDistance;
            }

            public bool Cast(Vector3 from, Vector3 to, float radius, out FluidHit hit)
            {
                hit = default;
                return false;
            }

            public bool CastAirborne(Vector3 from, Vector3 to, float radius, out FluidHit hit)
            {
                hit = default;
                return false;
            }
        }

        [Test]
        public void ShiftTime_KeepsElapsed_AndNotStarted()
        {
            var context = new CheckpointContext(100.0, 160.0);
            Assert.AreEqual(158.0, context.ShiftTime(98.0), 1e-9);
            Assert.AreEqual(-1.0, context.ShiftTime(-1.0));
        }

        [Test]
        public void Find_MapsOldIdToNewObject_AndDestroyedIsNull()
        {
            var context = new CheckpointContext(0, 0);
            var go = new GameObject("item", typeof(NetworkObject));
            var obj = go.GetComponent<NetworkObject>();
            context.Map(7, obj);
            Assert.AreSame(obj, context.Find(7));
            Assert.IsNull(context.Find(8));
            Assert.IsNull(context.Find<HoseTool>(7));
            Object.DestroyImmediate(go);
            Assert.IsNull(context.Find(7));
        }

        [Test]
        public void FireGrid_RestoresExtinguishedAndIgnited()
        {
            var config = ScriptableObject.CreateInstance<FireConfig>();
            var wood = ScriptableObject.CreateInstance<FireMaterial>();
            wood.Fuel = 10f;
            var grid = new FireGrid(config, new[] { Vector3.zero, Vector3.right * 50f }, new[] { wood, wood }, null);
            grid.Ignite(0);
            var saved = new[] { grid.CaptureNode(0), grid.CaptureNode(1) };

            grid.Extinguish(0, 1f);
            grid.Ignite(1);
            for (int i = 0; i < 2; i++) grid.RestoreNode(i, saved[i]);

            Assert.AreEqual(FireNodeState.Burning, grid.State(0));
            Assert.AreEqual(FireNodeState.Intact, grid.State(1));
            Assert.AreEqual(0f, grid.Wetness(0));
            Assert.AreEqual(1, grid.BurningCount);
            // Повторне відновлення не дублює вузол у списку палаючих.
            grid.RestoreNode(0, saved[0]);
            Assert.AreEqual(1, grid.BurningCount);
            Object.DestroyImmediate(config);
            Object.DestroyImmediate(wood);
        }

        [Test]
        public void FireGroupTracker_DeadGroupComesBack()
        {
            var tracker = new FireGroupTracker(new[] { 0, 1, 2 });
            tracker.MarkIgnited(2);
            var saved = tracker.Capture();
            tracker.Kill();
            tracker.Restore(saved);
            Assert.IsTrue(tracker.Active);
            Assert.IsFalse(tracker.Dead);
            Assert.AreEqual(2, tracker.BurningCount);
            // Ціль відновлення — теж зі знімка: 2 з 3 вузлів горять — не відростає.
            Assert.AreEqual(FireGroupAction.None, tracker.Step(n => n < 2, 100f, 1f));
        }

        [Test]
        public void Fluid_RestoresParticles_WithNewIds()
        {
            var config = ScriptableObject.CreateInstance<FluidConfig>();
            var sim = new FluidSimulation(config, new EmptyWorld());
            sim.Add(Vector3.zero, Vector3.zero, config.ParticleVolume * 5f, true, Vector3.up);
            var saved = sim.Capture();
            int oldId = sim.Id(0);
            float volume = sim.TotalVolume;
            var position = sim.Position(0);

            sim.Clear();
            sim.Add(Vector3.one, Vector3.zero, config.ParticleVolume * 9f, true, Vector3.up);
            sim.Restore(saved);

            Assert.AreEqual(saved.Length, sim.Count);
            Assert.AreEqual(volume, sim.TotalVolume, 1e-4f);
            Assert.AreEqual(position, sim.Position(0));
            CollectionAssert.Contains(sim.RemovedIds, oldId);
            for (int i = 0; i < sim.Count; i++) CollectionAssert.DoesNotContain(sim.RemovedIds, sim.Id(i));
            Object.DestroyImmediate(config);
        }

        [Test]
        public void Fluid_RestoreRespectsLimit()
        {
            var config = ScriptableObject.CreateInstance<FluidConfig>();
            var sim = new FluidSimulation(config, new EmptyWorld());
            sim.Add(Vector3.zero, Vector3.zero, config.ParticleVolume * 6f, true, Vector3.up);
            var saved = sim.Capture();
            sim.Limit = 3;
            sim.Restore(saved);
            Assert.AreEqual(3, sim.Count);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void NpcBrain_RescuedGoesBackToCower()
        {
            var config = ScriptableObject.CreateInstance<RescueConfig>();
            var brain = new RescueNpcBrain(config);
            var saved = brain.Capture();
            brain.Strike(1000f);
            brain.MarkRescued();
            brain.Restore(saved);
            Assert.AreEqual(NpcState.Cower, brain.State);
            Assert.AreEqual(config.Endurance, brain.Endurance);
            Object.DestroyImmediate(config);
        }

        [Test]
        public void HosePressure_Restores()
        {
            var pressure = new HosePressure();
            pressure.Restore(0.6f, true);
            Assert.AreEqual(0.6f, pressure.Value);
            Assert.IsTrue(pressure.Overpowered);
        }

        [Test]
        public void Rope_SetPointsKeepsShape_AndEmptyClears()
        {
            var rope = new RopeSimulation();
            var points = new[] { Vector3.zero, new Vector3(1f, 2f, 0f), new Vector3(3f, 0f, 1f) };
            rope.SetPoints(points);
            CollectionAssert.AreEqual(points, rope.CopyPoints());
            rope.SetPoints(new Vector3[0]);
            Assert.IsFalse(rope.IsInitialized);
        }
    }
}
