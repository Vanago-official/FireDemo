using System.Collections.Generic;
using FireDemo.Fire;
using NUnit.Framework;
using UnityEngine;

namespace FireDemo.Tests.Fire
{
    public class FireGridTests
    {
        FireConfig _config;
        FireMaterial _wood;
        FireMaterial _tile;

        [SetUp]
        public void SetUp()
        {
            _config = ScriptableObject.CreateInstance<FireConfig>();
            // Ці тести — про поширення (у грі воно вимкнене, див. FireGroupTests).
            _config.SpreadEnabled = true;
            _config.StartIntensity = 0.5f;
            _config.BurnoutFraction = 0.25f;
            _config.SpreadHeat = 1f;
            _config.UpwardMultiplier = 3f;
            _config.HeatDecay = 0.05f;
            _config.ReigniteHeat = 0.5f;
            _config.WetPerCoolingWater = 1f;
            _config.MaxWetness = 1f;
            _config.DryRate = 0.1f;
            _config.Evaporation = 0.5f;

            _wood = ScriptableObject.CreateInstance<FireMaterial>();
            _wood.Fuel = 10f;
            _wood.IgnitionHeat = 1f;
            _wood.Growth = 0.2f;
            _wood.HeatOutput = 1f;

            _tile = ScriptableObject.CreateInstance<FireMaterial>();
            _tile.Fuel = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_config);
            Object.DestroyImmediate(_wood);
            Object.DestroyImmediate(_tile);
        }

        // Ланцюжок вузлів уздовж X з кроком 1 м, кожен зв'язаний із наступним.
        FireGrid Chain(int count, System.Func<int, bool> isBlocked = null, bool dynamicEdges = false, FireMaterial[] materials = null)
        {
            var positions = new Vector3[count];
            var mats = materials ?? new FireMaterial[count];
            var edges = new List<FireEdge>();
            for (int i = 0; i < count; i++)
            {
                positions[i] = new Vector3(i, 0f, 0f);
                if (materials == null) mats[i] = _wood;
                if (i > 0) edges.Add(new FireEdge { A = i - 1, B = i, Weight = 1f, Dynamic = dynamicEdges });
            }
            return new FireGrid(_config, positions, mats, edges, isBlocked);
        }

        static void Run(FireGrid grid, float seconds, float dt = 0.2f)
        {
            for (float t = 0f; t < seconds; t += dt) grid.Tick(dt);
        }

        [Test]
        public void StartsIntact_AndCold()
        {
            var grid = Chain(3);
            Assert.AreEqual(0, grid.BurningCount);
            Assert.AreEqual(FireNodeState.Intact, grid.State(0));
            Assert.AreEqual(0f, grid.Heat(0));
        }

        [Test]
        public void Ignite_StartsBurning_AndGrows()
        {
            var grid = Chain(1);
            Assert.IsTrue(grid.Ignite(0));
            Assert.AreEqual(FireNodeState.Burning, grid.State(0));
            Run(grid, 1f);
            Assert.Greater(grid.Intensity(0), 0.5f);
        }

        [Test]
        public void HeatSpreads_ToNeighbour()
        {
            var grid = Chain(2);
            grid.Ignite(0);
            Run(grid, 4f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(1));
        }

        [Test]
        public void NonFlammable_NeverIgnites_AndStopsSpread()
        {
            var grid = Chain(3, materials: new[] { _wood, _tile, _wood });
            Assert.IsFalse(grid.Ignite(1));
            grid.Ignite(0);
            Run(grid, 8f);
            Assert.AreEqual(FireNodeState.Intact, grid.State(1));
            Assert.AreEqual(FireNodeState.Intact, grid.State(2));
        }

        [Test]
        public void BlockedDynamicEdge_StopsSpread()
        {
            bool blocked = true;
            var grid = Chain(2, _ => blocked, dynamicEdges: true);
            grid.Ignite(0);
            Run(grid, 4f);
            Assert.AreEqual(FireNodeState.Intact, grid.State(1), "Зачинені двері");

            blocked = false;
            Run(grid, 4f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(1), "Двері відчинили");
        }

        [Test]
        public void HeatRises_FasterThanSideways()
        {
            // 0 горить; 1 — збоку, 2 — вище на 3 м, обидва на однаковій вазі зв'язку.
            var positions = new[] { Vector3.zero, new Vector3(1f, 0f, 0f), new Vector3(0f, 3f, 0f) };
            var edges = new List<FireEdge>
            {
                new() { A = 0, B = 1, Weight = 1f },
                new() { A = 0, B = 2, Weight = 1f },
            };
            var grid = new FireGrid(_config, positions, new[] { _wood, _wood, _wood }, edges);
            grid.Ignite(0);
            grid.Tick(0.2f);
            Assert.Greater(grid.Heat(2), grid.Heat(1) * 2f);
        }

        [Test]
        public void BurnsOut_AndCannotReignite()
        {
            var grid = Chain(1);
            grid.Ignite(0);
            Run(grid, 60f);
            Assert.AreEqual(FireNodeState.BurntOut, grid.State(0));
            Assert.IsFalse(grid.Ignite(0));
        }

        [Test]
        public void Intensity_FadesNearBurnout()
        {
            var grid = Chain(1);
            grid.Ignite(0);
            Run(grid, 5f);
            float peak = grid.Intensity(0);
            while (grid.Fuel(0) > _wood.Fuel * 0.1f) grid.Tick(0.2f);
            Assert.Less(grid.Intensity(0), peak);
        }

        [Test]
        public void Cooling_Extinguishes_KeepsFuel_LeavesEmbers()
        {
            var grid = Chain(1);
            grid.Ignite(0);
            float fuel = grid.Fuel(0);
            var result = grid.ApplyCooling(Vector3.zero, 0.5f, 1f);
            Assert.AreEqual(1, result.Extinguished);
            Assert.AreEqual(FireNodeState.Intact, grid.State(0));
            Assert.AreEqual(fuel, grid.Fuel(0));
            Assert.AreEqual(0.5f, grid.Heat(0), 1e-4f, "Жар лишається");
        }

        [Test]
        public void WeakCooling_OnlyWeakens()
        {
            var grid = Chain(1);
            grid.Ignite(0);
            var result = grid.ApplyCooling(Vector3.zero, 0.5f, 0.1f);
            Assert.AreEqual(0, result.Extinguished);
            Assert.AreEqual(0.4f, grid.Intensity(0), 1e-4f);
        }

        [Test]
        public void WetNode_ResistsIgnition_UntilDry()
        {
            var grid = Chain(2);
            grid.ApplyCooling(new Vector3(1f, 0f, 0f), 0.3f, 1f);
            Assert.Greater(grid.Wetness(1), 0f);
            Assert.IsFalse(grid.Ignite(1), "Мокре не займається");

            grid.Ignite(0);
            Run(grid, 1.5f);
            Assert.AreEqual(FireNodeState.Intact, grid.State(1), "Спершу випаровується вода");
            Run(grid, 10f);
            Assert.AreNotEqual(FireNodeState.Intact, grid.State(1), "Висохло й зайнялося");
        }

        [Test]
        public void Cooling_ReportsElectricalFire()
        {
            var grid = Chain(1);
            grid.SetElectrical(0, true);
            Assert.IsFalse(grid.ApplyCooling(Vector3.zero, 1f, 0.01f).TouchedElectricalFire, "Ще не горить");
            grid.Tick(0.5f); // висохнути після охолодження
            Assert.IsTrue(grid.Ignite(0));
            Assert.IsTrue(grid.ApplyCooling(Vector3.zero, 1f, 0.01f).TouchedElectricalFire);
        }

        [Test]
        public void NearestNode_IgnitableOnly_SkipsBurning()
        {
            var grid = Chain(3);
            grid.Ignite(0);
            Assert.AreEqual(0, grid.NearestNode(new Vector3(0.1f, 0f, 0f), 2f));
            Assert.AreEqual(1, grid.NearestNode(new Vector3(0.1f, 0f, 0f), 2f, ignitableOnly: true));
        }

        [Test]
        public void Reset_RestoresEverything()
        {
            var grid = Chain(2);
            grid.Ignite(0);
            Run(grid, 5f);
            grid.Reset();
            Assert.AreEqual(0, grid.BurningCount);
            Assert.AreEqual(_wood.Fuel, grid.Fuel(0));
            Assert.AreEqual(0f, grid.Heat(1));
        }

        [Test]
        public void SetNode_GivesSlotMaterialAndScaledFuel()
        {
            var grid = Chain(2, materials: new FireMaterial[] { _wood, null });
            Assert.IsFalse(grid.IsFlammable(1));
            grid.SetNode(1, _wood, 2f, new Vector3(1f, 0f, 0f), 0.5f);
            Assert.IsTrue(grid.IsFlammable(1));
            Assert.AreEqual(_wood.Fuel * 2f, grid.Fuel(1));
        }

        [Test]
        public void TransientEdge_CarriesHeat_UntilReplaced()
        {
            // Два вузли без сталих зв'язків: предмет на палаючій клітинці.
            var positions = new[] { Vector3.zero, new Vector3(0f, 0.5f, 0f) };
            var grid = new FireGrid(_config, positions, new[] { _wood, _wood }, new List<FireEdge>());
            grid.Ignite(0);
            Run(grid, 2f);
            Assert.AreEqual(0f, grid.Heat(1), "Без зв'язку тепло не йде");

            grid.SetTransientEdges(new List<FireEdge> { new() { A = 1, B = 0, Weight = 1f } });
            Run(grid, 3f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(1), "Зв'язок у будь-якому напрямку");
        }

        [Test]
        public void MovedBurningNode_IgnitesNewPlace()
        {
            // 0 — палаючий предмет, 1 і 2 — клітинки; предмет перенесли від 1 до 2.
            var positions = new[] { Vector3.zero, new Vector3(-5f, 0f, 0f), new Vector3(5f, 0f, 0f) };
            var grid = new FireGrid(_config, positions, new[] { _wood, _wood, _wood }, new List<FireEdge>());
            grid.Ignite(0);
            grid.SetPosition(0, new Vector3(5f, 0.5f, 0f));
            grid.SetTransientEdges(new List<FireEdge> { new() { A = 0, B = 2, Weight = 1f } });
            Run(grid, 4f);
            Assert.AreEqual(FireNodeState.Burning, grid.State(2));
            Assert.AreEqual(FireNodeState.Intact, grid.State(1));
        }

        [Test]
        public void Cooling_ReachesBigObject_ByItsRadius()
        {
            var grid = Chain(1);
            grid.SetShape(0, 1f, 1.5f);
            grid.Ignite(0);
            var result = grid.ApplyCooling(new Vector3(1.8f, 0f, 0f), 0.5f, 1f);
            Assert.AreEqual(1, result.Extinguished);
        }

        [Test]
        public void EncodeWord_CarriesChar()
        {
            var grid = Chain(1);
            grid.Ignite(0);
            Run(grid, 6f);
            var view = FireGrid.DecodeView(grid.EncodeWord(0));
            Assert.AreEqual(FireNodeState.Burning, view.State);
            Assert.AreEqual(grid.Char01(0), view.Char, 1f / FireGrid.CharLevels);
            Assert.Greater(view.Char, 0.2f);

            Run(grid, 60f);
            Assert.AreEqual(1f, FireGrid.DecodeView(grid.EncodeWord(0)).Char, 1e-4f, "Згоріле — повністю обвуглене");
        }

        [TestCase(FireNodeState.Intact, 0f, false, 0f, false)]
        [TestCase(FireNodeState.Intact, 0f, false, 0.6f, true)]
        [TestCase(FireNodeState.BurntOut, 0f, false, 0f, true)]
        [TestCase(FireNodeState.Burning, 1f, false, 0f, false)]
        [TestCase(FireNodeState.Burning, 0.4f, true, 0f, false)]
        public void Encode_RoundTrips(FireNodeState state, float intensity, bool electrical, float heat, bool wet)
        {
            var view = FireGrid.DecodeView(FireGrid.Encode(state, intensity, electrical, heat, wet));
            Assert.AreEqual(state, view.State);
            Assert.AreEqual(electrical, view.Electrical);
            if (state == FireNodeState.Burning) Assert.AreEqual(intensity, view.Intensity, 1f / FireGrid.IntensityLevels);
            else Assert.AreEqual(wet, view.Wet);
            if (state == FireNodeState.Intact) Assert.AreEqual(heat, view.Heat, 1f / (FireGrid.HeatLevels - 1));
        }
    }
}
