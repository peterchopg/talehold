using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Save;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    public class OldGrowthTests
    {
        const string Campaign = "first_winter";
        const ulong RepresentativeSeed = 41UL;

        GameData _data;
        static string DataDirectory => Path.Combine(Application.streamingAssetsPath, "Data");

        [OneTimeSetUp]
        public void LoadData() => _data = ReadData();

        static GameData ReadData(string directory = null)
        {
            var result = DataLoader.LoadAll(directory ?? DataDirectory);
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors));
            result.Data.Economy.OutdoorGathering.FruitTreeEvery = 0;
            result.Data.Economy.OutdoorGathering.FruitMarketTarget = 0;
            return result.Data;
        }

        static World Create(GameData data, ulong seed = RepresentativeSeed) =>
            NewRun.Create(data, seed, Campaign, RunPhase.Life, Campaign,
                new RunOptions { GenerateOldGrowth = true });

        static string Layout(World world)
        {
            var layout = world.Map.Def.OldGrowth;
            Assert.IsNotNull(layout);
            return string.Join("|", new[]
            {
                layout.Version.ToString(), layout.Variant, string.Join("x", layout.Size),
                layout.WorkClearRadius.ToString(), layout.TrailClearRadius.ToString(),
                string.Join(",", layout.BuiltFacilities),
                string.Join(";", layout.Areas.Select(a => $"{a.Id}:{Tile.From(a.Access)}:{Coordinates(a.Trees)}")),
                Coordinates(layout.Herbs), Coordinates(layout.Walls), Coordinates(layout.Trails), Coordinates(layout.Ridge),
                Coordinates(world.Map.Def.GatePassage), world.Map.Def.BaseGrid.Encode(),
            });
        }

        static string Coordinates(IEnumerable<int[]> points) =>
            string.Join(",", points.Select(Tile.From));

        static World RoundTrip(GameData data, World world) => SaveBuilder.Load(data,
            SaveSerializer.FromJson(SaveSerializer.ToJson(SaveBuilder.Build(world, data))));

        [Test]
        public void PreviewRerollStartAndReloadShareTheSeededLayout()
        {
            var setup = new RunSetupModel(_data, Campaign, RepresentativeSeed, false) { GenerateOldGrowth = true };
            var before = setup.Build(RunPhase.Prologue);
            var terrain = setup.PreviewTerrain(before);
            Assert.IsNotNull(terrain);
            Assert.AreEqual(2, terrain.Routes.Count);
            Assert.IsTrue(terrain.Routes.All(r => r.Passable && r.RoundTripTiles > 0));

            Assert.IsTrue(setup.Reroll(3));
            var preview = setup.Build(RunPhase.Prologue);
            var start = NewRun.Create(_data, setup.RunSeed, setup.Map, RunPhase.Life, Campaign, setup.Options());
            var reloaded = RoundTrip(_data, start);

            Assert.AreEqual(Layout(before), Layout(preview));
            Assert.AreEqual(Layout(preview), Layout(start));
            Assert.AreEqual(Layout(start), Layout(reloaded));
            Assert.AreEqual(StateHasher.HashText(start), StateHasher.HashText(reloaded));
            var resumedTerrain = setup.PreviewTerrain(reloaded);
            Assert.AreEqual(terrain.Store, resumedTerrain.Store);
            for (int i = 0; i < terrain.Routes.Count; i++)
            {
                var expected = terrain.Routes[i];
                var actual = resumedTerrain.Routes.Single(r => r.Id == expected.Id);
                Assert.AreEqual(expected.Access, actual.Access);
                CollectionAssert.AreEqual(expected.Outbound, actual.Outbound);
                CollectionAssert.AreEqual(expected.Return, actual.Return);
            }

            var distinct = new[] { 7UL, 18UL, 41UL, 4242UL }.Select(seed => Layout(Create(_data, seed))).Distinct();
            Assert.Greater(distinct.Count(), 1);
        }

        [Test]
        public void ReloadUsesConfirmedCoordinatesWhenGeneratorCandidatesAreUnavailable()
        {
            var data = ReadData();
            var world = Create(data);
            var json = SaveSerializer.ToJson(SaveBuilder.Build(world, data));
            data.OldGrowth.Variants.Clear();

            var loaded = SaveBuilder.Load(data, SaveSerializer.FromJson(json));
            Assert.AreEqual(Layout(world), Layout(loaded));
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(loaded));
        }

        [Test]
        public void SaveWithoutTerrainKeepsTheFixedMapAndResidentPositions()
        {
            var legacyDirectory = Path.Combine(Path.GetTempPath(), "talehold-fixed-terrain-" + Path.GetRandomFileName());
            Directory.CreateDirectory(legacyDirectory);
            GameData legacyData;
            try
            {
                foreach (var file in Directory.GetFiles(DataDirectory, "*.json", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(file) == OldGrowthDef.FileName) continue;
                    var target = Path.Combine(legacyDirectory, file.Substring(DataDirectory.Length + 1));
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(file, target);
                }
                legacyData = ReadData(legacyDirectory);
            }
            finally
            {
                Directory.Delete(legacyDirectory, recursive: true);
            }

            Assert.IsNull(legacyData.OldGrowth);
            Assert.AreEqual(legacyData.ContentHashHex, _data.ContentHashHex);
            var fixedWorld = NewRun.Create(legacyData, RepresentativeSeed, Campaign, RunPhase.Life, Campaign);
            fixedWorld.Tick();
            var save = SaveBuilder.Build(fixedWorld, legacyData);
            Assert.IsNull(save.OldGrowth);
            var json = SaveSerializer.ToJson(save);
            StringAssert.DoesNotContain("\"oldGrowth\"", json);
            var reloaded = SaveBuilder.Load(_data, SaveSerializer.FromJson(json));

            Assert.IsNull(reloaded.Map.Def.OldGrowth);
            Assert.AreEqual(StateHasher.HashText(fixedWorld), StateHasher.HashText(reloaded));
            var oldMap = legacyData.Map(Campaign);
            Assert.AreEqual(Tile.From(oldMap.Spawn), reloaded.Map.Spawn);
            CollectionAssert.AreEqual(oldMap.GatePassage.Select(Tile.From), reloaded.Map.Def.GatePassage.Select(Tile.From));
            Assert.AreEqual(oldMap.BaseGrid.Encode(), reloaded.Map.Def.BaseGrid.Encode());
            CollectionAssert.AreEqual(fixedWorld.Characters.All.Select(c => c.Position), reloaded.Characters.All.Select(c => c.Position));
        }

        [TestCase(18UL)]
        [TestCase(RepresentativeSeed)]
        [TestCase(4242UL)]
        public void OpenGateConnectsBothWorkAreasAndClosedGateDisconnectsThem(ulong seed)
        {
            var world = Create(_data, seed);
            var map = world.Map;
            var layout = map.Def.OldGrowth;
            Assert.IsNotNull(layout);
            Assert.IsNotEmpty(layout.Walls);
            CollectionAssert.AreEquivalent(new[] { "near", "deep" }, layout.Areas.Select(a => a.Id));
            var gate = map.Def.GatePassage.Select(Tile.From).ToArray();
            var store = HaulSystem.StoreOf(world).Value.tile;
            var shut = new Pathfinder(map.Grid.WithObstacles(gate));
            Assert.IsTrue(map.IsInside(store));
            Assert.IsTrue(map.Grid.IsWalkable(store));
            var roundTripSteps = new Dictionary<string, int>();
            foreach (var area in layout.Areas)
            {
                var access = Tile.From(area.Access);
                Assert.IsTrue(OutdoorGathering.IsExterior(map, access), area.Id);
                Assert.IsNotEmpty(area.Trees, area.Id);
                Assert.IsNull(shut.FindPath(store, access), area.Id);
                Assert.IsNull(shut.FindPath(access, store), area.Id);
                var outbound = map.Pathfinder.FindPath(store, access);
                var inbound = map.Pathfinder.FindPath(access, store);
                AssertRoute(outbound, gate, access, area.Id);
                AssertRoute(inbound, gate, store, area.Id);
                roundTripSteps.Add(area.Id, outbound.Count + inbound.Count);
            }
            Assert.Greater(roundTripSteps["deep"], roundTripSteps["near"]);
            var near = layout.Areas.Single(a => a.Id == "near");
            Assert.IsTrue(layout.Herbs.Select(Tile.From).Intersect(near.Trees.Select(Tile.From)).Any());
        }

        static void AssertRoute(IReadOnlyList<Tile> path, Tile[] gate, Tile target, string area)
        {
            Assert.IsNotNull(path, area);
            Assert.AreEqual(target, path.Last(), area);
            Assert.IsTrue(path.Any(gate.Contains), area);
        }

        [TestCase("near")]
        [TestCase("deep")]
        public void MeasuresDeliveredStockAcrossOneSimulatedDay(string area)
        {
            var world = Create(_data);
            var store = HaulSystem.StoreOf(world).Value.tile;
            var access = Tile.From(world.Map.Def.OldGrowth.Areas.Single(a => a.Id == area).Access);
            var paths = world.Map.Pathfinder;
            var accessRoundTrip = paths.FindPath(store, access).Count + paths.FindPath(access, store).Count;
            int stock = world.Economy.Stockpile.Material;
            int initialAmount = world.Outdoor.RemainingInArea(world, area);
            int capacity = world.Haul.Capacity(world, ItemIds.Material);
            long start = world.Clock.Tick;
            world.Enqueue(new OrderOutdoorGatherCommand(area));
            for (int i = 0; i < SimClock.MinutesPerDay; i++)
            {
                world.Tick();
                if (i == 0) Assert.IsTrue(world.Outdoor.Worker.HasValue, area);
                Assert.AreEqual(stock, world.Economy.Stockpile.Material);
                Assert.AreEqual(world.Outdoor.Trips.Sum(t => t.Amount), world.Economy.Market.Stock(ItemIds.Material));
            }

            var trips = world.Outdoor.Trips.ToArray();
            Assert.AreEqual(SimClock.MinutesPerDay, world.Clock.Tick - start);
            Assert.IsNotEmpty(trips);
            Assert.IsTrue(trips.All(t => t.AreaId == area && t.Amount > 0 && t.Amount <= capacity &&
                t.OutboundTiles > 0 && t.InboundTiles > 0 && t.Minutes > 0));
            Assert.IsTrue(trips.All(t => t.DeliveredAt >= start && t.DeliveredAt <= world.Clock.Tick));
            int remaining = world.Outdoor.RemainingInArea(world, area);
            Assert.AreEqual(initialAmount, remaining + trips.Sum(t => t.Amount) + world.Outdoor.Load);

            TestContext.WriteLine(FormattableString.Invariant(
                $"seed={RepresentativeSeed} area={area} window_ticks={world.Clock.Tick - start} access_round_trip_tiles={accessRoundTrip} deliveries={trips.Length} material={trips.Sum(t => t.Amount)} remaining={remaining}"));
            foreach (var trip in trips)
                TestContext.WriteLine(FormattableString.Invariant(
                    $"  outbound_tiles={trip.OutboundTiles} inbound_tiles={trip.InboundTiles} round_trip_ticks={trip.Minutes} material={trip.Amount} delivered_at={trip.DeliveredAt}"));
        }

        [Test]
        public void CapacityLeavesOneUnitForNextTripAndOnlyWarehouseArrivalCreditsIt()
        {
            var data = ReadData();
            int capacity = data.Balance.Haul.MaterialCarry;
            data.Economy.TreeClearMaterial = capacity + 1;
            var world = Create(data);
            foreach (var other in world.Characters.Present().Where(c => c.JobId == "gatherer").Skip(1))
                world.Enqueue(new AssignJobCommand(other.Id, "none"));
            var tree = Tile.From(world.Outdoor.Areas.Single(a => a.Id == "near").Trees.First());
            int startingMaterial = world.Economy.Stockpile.Material;
            world.Enqueue(new OrderOutdoorGatherCommand(tree));
            TickUntil(world, () => world.Outdoor.Returning);
            Assert.AreEqual(capacity, world.Outdoor.Load);
            Assert.AreEqual(startingMaterial, world.Economy.Stockpile.Material);

            var reloaded = RoundTrip(data, world);
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(reloaded));
            Assert.AreEqual(capacity, reloaded.Outdoor.Load);
            var dropoff = HaulSystem.StoreOf(reloaded).Value.tile;
            var deliveries = new List<LogEntry>();
            reloaded.Log.Recorded += fact =>
            {
                if (fact.SubType != "OutdoorGatherConsigned") return;
                deliveries.Add(fact);
                Assert.AreEqual(dropoff, reloaded.Characters.Get(fact.Actors.Single()).Position);
                var pickedUp = deliveries.Count == 1 ? "OutdoorGatherHarvested" : "OutdoorGatherCollected";
                Assert.IsTrue(fact.Causes.Any(c => reloaded.Log.Get(c.Entry)?.SubType == pickedUp));
            };

            TickUntil(reloaded, () => reloaded.Outdoor.Trips.Count == 1);
            Assert.AreEqual(capacity, reloaded.Economy.Market.Stock(ItemIds.Material));
            TickUntil(reloaded, () => reloaded.Outdoor.Returning);
            Assert.AreEqual(1, reloaded.Outdoor.Load);
            Assert.AreEqual(capacity, reloaded.Economy.Market.Stock(ItemIds.Material));
            TickUntil(reloaded, () => reloaded.Outdoor.Trips.Count == 2);
            Assert.AreEqual(capacity + 1, reloaded.Economy.Market.Stock(ItemIds.Material));
            Assert.AreEqual(startingMaterial, reloaded.Economy.Stockpile.Material);
            CollectionAssert.AreEqual(new[] { capacity, 1 }, reloaded.Outdoor.Trips.Select(t => t.Amount));
            Assert.AreEqual(2, deliveries.Count);
        }

        [Test]
        public void CuttingThroughTheHerbPatchRemovesItsHarvestAndReplaysThatChange()
        {
            var world = Create(_data);
            var layout = world.Map.Def.OldGrowth;
            var near = layout.Areas.Single(a => a.Id == "near");
            var shared = near.Trees.Select(Tile.From).Intersect(layout.Herbs.Select(Tile.From)).First();
            int before = world.Outdoor.HerbsAtRisk(world, near.Id);
            Assert.IsTrue(OutdoorGathering.HerbAvailable(world, shared));
            Assert.Greater(before, 0);

            world.Enqueue(new OrderOutdoorGatherCommand(shared));
            TickUntil(world, () => world.Outdoor.Returning);
            Assert.IsFalse(OutdoorGathering.HerbAvailable(world, shared));
            Assert.AreEqual(before - 1, world.Outdoor.HerbsAtRisk(world, near.Id));
            var loss = world.Log.Permanent.Concat(world.Log.Volatile).Single(e => e.SubType == "OutdoorGatherHerbsLost");
            Assert.IsTrue(loss.Causes.Any(c => world.Log.Get(c.Entry)?.SubType == "OutdoorGatherHarvested"));

            var reloaded = RoundTrip(_data, world);
            Assert.IsFalse(OutdoorGathering.HerbAvailable(reloaded, shared));
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(reloaded));
        }

        static void TickUntil(World world, Func<bool> condition)
        {
            for (int i = 0; i < SimClock.MinutesPerDay && !condition(); i++) world.Tick();
            Assert.IsTrue(condition(), $"condition not reached at {world.Clock}");
        }
    }
}
