using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using UnityEngine;

namespace Talehold.Tests
{
    public sealed class RegionalTerrainTests
    {
        const string Campaign = "first_winter";
        const ulong Seed = 41UL;
        GameData _data;

        [OneTimeSetUp]
        public void Setup() => _data = ReadData();

        static GameData ReadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors));
            return result.Data;
        }

        static World Create(GameData data, string terrain, ulong seed = Seed, RunPhase phase = RunPhase.Life,
            params int[] rerolls) => NewRun.Create(data, seed, Campaign, phase, Campaign,
            new RunOptions { TerrainId = terrain, Rerolls = rerolls });

        [TestCase("coast", "landing", "water")]
        [TestCase("cave", "gallery", "rock")]
        [TestCase("ford", "far_bank", "water")]
        public void SeedPreviewReloadAndMapRoutesAgree(string id, string primary, string barrier)
        {
            var data = ReadData();
            var preview = Create(data, id, Seed, RunPhase.Prologue);
            var rerolled = Create(data, id, Seed, RunPhase.Life, 0);
            var world = Create(data, id);
            var map = world.Map;
            var terrain = map.Def.Terrain;
            Assert.AreEqual(id, terrain.Id);
            Assert.AreEqual(primary, terrain.Sites[0].Id);
            Assert.AreEqual(preview.Map.Def.Terrain.Variant, terrain.Variant);
            Assert.AreEqual(preview.Map.Def.Terrain.Walkable, terrain.Walkable);
            Assert.AreEqual(preview.Map.Def.Terrain.Walkable, rerolled.Map.Def.Terrain.Walkable);
            Assert.AreEqual(preview.Map.Def.Terrain.Variant, rerolled.Map.Def.Terrain.Variant);

            var scenery = MapScenery.Analyze(map.Def, data.Balance.PlaceholderArt);
            var obstacles = terrain.Cells(barrier).ToArray();
            Assert.IsNotEmpty(obstacles);
            Assert.IsTrue(obstacles.All(t => !map.Def.BaseGrid.IsWalkable(t) && !scenery.Walls.Contains(t)));
            CollectionAssert.IsSubsetOf(terrain.Walls.Select(Tile.From), scenery.Walls);
            Assert.AreNotEqual(data.Map(Campaign).BaseGrid.Encode(), map.Def.BaseGrid.Encode());
            var southEntry = map.Def.Approaches["south"].Select(Tile.From).First(map.Grid.IsWalkable);
            Assert.AreEqual(map.Grid.Height - 1, southEntry.Y);

            var store = HaulSystem.StoreOf(world).Value.tile;
            var gate = map.Def.GatePassage.Select(Tile.From).ToArray();
            var shut = new Pathfinder(map.Grid.WithObstacles(gate));
            foreach (var site in terrain.Sites)
            {
                var access = Tile.From(site.Access);
                Assert.IsFalse(map.IsInside(access), site.Id);
                Assert.IsNull(shut.FindPath(store, access), site.Id);
                Assert.IsTrue(map.Pathfinder.FindPath(store, access).Any(gate.Contains), site.Id);
                Assert.IsTrue(map.Pathfinder.FindPath(access, store).Any(gate.Contains), site.Id);
                if (site.ResourceKind == MapScenery.RockKind || site.ResourceKind == MapScenery.TreeKind)
                    Assert.IsTrue(site.Resources.Select(Tile.From).All(t => map.ResourceAt(t) == site.ResourceKind), site.Id);
            }

            var json = SaveSerializer.ToJson(SaveBuilder.Build(world, data));
            data.Terrains.Regions.Single(r => r.Id == id).Variants.Clear();
            var restored = SaveBuilder.Load(data, SaveSerializer.FromJson(json));
            Assert.AreEqual(terrain.Variant, restored.Map.Def.Terrain.Variant);
            Assert.AreEqual(terrain.Walkable, restored.Map.Def.Terrain.Walkable);
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(restored));
        }

        [Test]
        public void AutoSelectionAndCandidatesVaryWithoutRerollingTheStartingRoster()
        {
            var first = RegionalTerrain.Choose(_data, Seed, Campaign, Campaign);
            Assert.AreEqual(first, RegionalTerrain.Choose(_data, Seed, Campaign, Campaign));
            var choices = RegionalTerrain.Available(_data, Campaign, Campaign);
            var seeds = Enumerable.Range(1, 16).Select(i => (ulong)i).ToArray();
            CollectionAssert.AreEquivalent(choices, seeds.Select(s => RegionalTerrain.Choose(_data, s, Campaign, Campaign)).Distinct());

            var fixedWorld = Create(_data, null);
            foreach (var id in choices)
            {
                var world = Create(_data, id);
                Assert.AreEqual(fixedWorld.Rng[RngStream.Generation].Snapshot, world.Rng[RngStream.Generation].Snapshot, id);
                if (id == RegionalTerrain.OldGrowthId) continue;
                var variants = seeds.Take(7).Select(s => Create(_data, id, s).Map.Def.Terrain.Variant).Distinct();
                Assert.Greater(variants.Count(), 1, id);
            }
            Assert.IsNull(fixedWorld.Map.Def.Terrain);
            Assert.IsNull(SaveBuilder.Build(fixedWorld, _data).Terrain);
        }

        [TestCase(1UL)]
        [TestCase(41UL)]
        [TestCase(4242UL)]
        public void ClosingEveryShallowCellUsesTheHighGroundForBothDirections(ulong seed)
        {
            var world = Create(_data, "ford", seed);
            var map = world.Map;
            var layout = map.Def.Terrain;
            var store = HaulSystem.StoreOf(world).Value.tile;
            var farBank = Tile.From(layout.Sites[0].Access);
            var low = layout.Cells("shallows").ToArray();
            var high = layout.Cells("high_ground").ToArray();
            Assert.IsTrue(map.Pathfinder.FindPath(store, farBank).Any(low.Contains));
            var wet = new Pathfinder(map.Grid.WithObstacles(low));
            var outbound = wet.FindPath(store, farBank);
            var inbound = wet.FindPath(farBank, store);
            Assert.IsTrue(outbound.Any(high.Contains));
            Assert.IsTrue(inbound.Any(high.Contains));
            var southEntry = map.Def.Approaches["south"].Select(Tile.From).First(map.Grid.IsWalkable);
            Assert.IsTrue(wet.FindPath(southEntry, store).Any(high.Contains));
            Assert.Greater(outbound.Count, map.Pathfinder.FindPath(store, farBank).Count);
            Assert.IsTrue(high.All(t => layout.HeightAt(t) > 0f));
        }

        [Test]
        public void InvalidCandidatesFallBackToTheValidatedLayout()
        {
            var data = ReadData();
            var coast = data.Terrains.Regions.Single(r => r.Id == "coast");
            foreach (var variant in coast.Variants.Where(v => v.Id != coast.Fallback))
                variant.Layers[0].Rectangles.Add(new[] { coast.Size[0], 0, 1, 1 });
            Assert.AreEqual(coast.Fallback, Create(data, coast.Id).Map.Def.Terrain.Variant);
        }

        [Test]
        public void FixedAndForestSavesFromBeforeRegionalTerrainStillReplay()
        {
            string directory = Path.Combine(Application.streamingAssetsPath, "Data");
            string legacyDirectory = Path.Combine(Path.GetTempPath(), "talehold-regions-" + Path.GetRandomFileName());
            Directory.CreateDirectory(legacyDirectory);
            DataLoadResult legacy;
            try
            {
                foreach (var path in Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(path) == RegionalTerrainsDef.FileName) continue;
                    string target = Path.Combine(legacyDirectory, Path.GetRelativePath(directory, path));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(path, target);
                }
                legacy = DataLoader.LoadAll(legacyDirectory);
            }
            finally { Directory.Delete(legacyDirectory, recursive: true); }

            Assert.IsTrue(legacy.IsValid, string.Join("\n", legacy.Errors));
            Assert.IsNull(legacy.Data.Terrains);
            Assert.AreEqual(legacy.Data.ContentHashHex, _data.ContentHashHex);
            foreach (string id in new[] { null, RegionalTerrain.OldGrowthId })
            {
                var before = Create(legacy.Data, id);
                before.Tick();
                var save = SaveBuilder.Build(before, legacy.Data);
                Assert.IsNull(save.Terrain);
                var restored = SaveBuilder.Load(_data, SaveSerializer.FromJson(SaveSerializer.ToJson(save)));
                Assert.IsNull(restored.Map.Def.Terrain);
                Assert.AreEqual(before.Map.Def.OldGrowth?.Variant, restored.Map.Def.OldGrowth?.Variant);
                Assert.AreEqual(StateHasher.HashText(before), StateHasher.HashText(restored));
            }
        }
    }
}
