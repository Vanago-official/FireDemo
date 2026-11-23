using System.Collections.Generic;
using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public sealed class FireGroupTests
    {
        readonly HashSet<int> _burning = new();
        bool IsBurning(int n) => _burning.Contains(n);

        FireGroupTracker Lit(params int[] nodes)
        {
            var t = new FireGroupTracker(nodes);
            foreach (int n in nodes) _burning.Add(n);
            t.MarkIgnited();
            return t;
        }

        [SetUp]
        public void SetUp() => _burning.Clear();

        [Test]
        public void NotIgnited_DoesNothing()
        {
            var t = new FireGroupTracker(new[] { 1, 2 });
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 100f, 5f));
            Assert.IsFalse(t.Dead);
        }

        [Test]
        public void FullyBurning_NeverRegrows()
        {
            var t = Lit(1, 2, 3);
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 100f, 5f));
        }

        [Test]
        public void PartlyExtinguished_RegrowsAfterDelay()
        {
            var t = Lit(1, 2, 3);
            _burning.Remove(2);
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 2f, 5f));
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 2f, 5f));
            Assert.AreEqual(FireGroupAction.Regrow, t.Step(IsBurning, 2f, 5f));
        }

        [Test]
        public void StillBeingCooled_DoesNotRegrow_ThenRegrowsAfterDelay()
        {
            var t = Lit(1, 2, 3);
            _burning.Remove(2);
            // Гасять далі (вузлів не меншає — вода б'є в уже загашене): відлік щоразу з нуля.
            for (int i = 0; i < 5; i++)
            {
                t.Touch();
                Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 4f, 5f));
            }
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 0.5f, 5f));
            Assert.AreEqual(FireGroupAction.Regrow, t.Step(IsBurning, 1f, 5f));
        }

        [Test]
        public void ExtinguishingMore_RestartsTimer()
        {
            var t = Lit(1, 2, 3);
            _burning.Remove(1);
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 4f, 5f));
            _burning.Remove(2);
            // Ще один вузол погас — відлік з нуля, тож 4 с не досить.
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 4f, 5f));
            Assert.AreEqual(FireGroupAction.Regrow, t.Step(IsBurning, 4f, 5f));
        }

        [Test]
        public void FullyExtinguished_DiesForever()
        {
            var t = Lit(1, 2);
            _burning.Clear();
            Assert.AreEqual(FireGroupAction.Died, t.Step(IsBurning, 0.1f, 5f));
            Assert.IsTrue(t.Dead);
            _burning.Add(1);
            Assert.AreEqual(FireGroupAction.None, t.Step(IsBurning, 100f, 5f));
            t.MarkIgnited();
            Assert.IsTrue(t.Dead, "загашена група не запалюється до Reset");
            t.Reset();
            Assert.IsFalse(t.Dead);
        }

        [Test]
        public void FloorFromName_ParsesPrefix()
        {
            Assert.AreEqual(2, FireGroupTracker.FloorFromName("F2_G0"));
            Assert.AreEqual(12, FireGroupTracker.FloorFromName("F12_A"));
            Assert.AreEqual(3, FireGroupTracker.FloorFromName("F3"));
            Assert.AreEqual(-1, FireGroupTracker.FloorFromName("Alley_Blue"));
            Assert.AreEqual(-1, FireGroupTracker.FloorFromName("Floor2"));
            Assert.IsTrue(FireGroupTracker.IsElectricName("Alley_Blue_0"));
            Assert.IsFalse(FireGroupTracker.IsElectricName("F1_G0"));
        }

        // ---------- Сітка: без поширення, вічні вузли, примусовий підпал ----------

        FireConfig _config;
        FireMaterial _wood;

        FireGrid Grid(int count)
        {
            _config = ScriptableObject.CreateInstance<FireConfig>();
            _config.SpreadHeat = 1f;
            _wood = ScriptableObject.CreateInstance<FireMaterial>();
            _wood.Fuel = 2f;
            _wood.IgnitionHeat = 1f;
            _wood.Growth = 0.5f;
            _wood.HeatOutput = 1f;
            var positions = new Vector3[count];
            var materials = new FireMaterial[count];
            var edges = new List<FireEdge>();
            for (int i = 0; i < count; i++)
            {
                positions[i] = new Vector3(i, 0f, 0f);
                materials[i] = _wood;
                if (i > 0) edges.Add(new FireEdge { A = i - 1, B = i, Weight = 1f });
            }
            return new FireGrid(_config, positions, materials, edges);
        }

        [TearDown]
        public void TearDown()
        {
            if (_config != null) Object.DestroyImmediate(_config);
            if (_wood != null) Object.DestroyImmediate(_wood);
        }

        [Test]
        public void SpreadDisabled_NeighbourNeverIgnites()
        {
            var grid = Grid(2);
            Assert.IsFalse(_config.SpreadEnabled, "за замовчуванням поширення вимкнене");
            grid.SetEternal(0, true);
            grid.Ignite(0);
            for (int i = 0; i < 100; i++) grid.Tick(0.2f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(0));
            Assert.AreEqual(FireNodeState.Intact, grid.State(1));
        }

        [Test]
        public void SpreadEnabled_NeighbourIgnites()
        {
            var grid = Grid(2);
            _config.SpreadEnabled = true;
            grid.Ignite(0);
            for (int i = 0; i < 20; i++) grid.Tick(0.2f);
            Assert.AreNotEqual(FireNodeState.Intact, grid.State(1));
        }

        [Test]
        public void EternalNode_DoesNotBurnOut()
        {
            var grid = Grid(1);
            grid.SetEternal(0, true);
            grid.Ignite(0);
            for (int i = 0; i < 200; i++) grid.Tick(0.2f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(0));
            Assert.AreEqual(grid.MaxFuel(0), grid.Fuel(0), 1e-4f);
        }

        [Test]
        public void ForceIgnite_WorksOnWetNode_AndExtinguishWets()
        {
            var grid = Grid(1);
            grid.Ignite(0);
            Assert.IsTrue(grid.Extinguish(0, 1f));
            Assert.AreEqual(FireNodeState.Intact, grid.State(0));
            Assert.Greater(grid.Wetness(0), 0f);
            Assert.IsFalse(grid.Ignite(0), "мокрий вузол звичайним підпалом не займається");
            Assert.IsTrue(grid.ForceIgnite(0, 0.6f));
            Assert.AreEqual(FireNodeState.Burning, grid.State(0));
            Assert.AreEqual(0.6f, grid.Intensity(0), 1e-4f);
        }
    }
}
