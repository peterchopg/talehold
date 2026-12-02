using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>공사 현장: 공사 칸 막기, 현장으로 걸어가기, 현장에서만 작업량 (16.6 구현 규칙 단계 9b).</summary>
    public class ConstructionSiteTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

        /// <summary>
        /// 나무가 확장을 막고 베면 자재가 나오는 규칙(16.6)을 시험할 맵: 성 안 나무 밀도를 예전 값(0.06)으로 만든다.
        /// 실제 맵은 장터 광장을 위해 0.02로 줄였다(13.6 단계 16b) — 규칙은 그대로라 밀도만 바꿔 시험한다.
        /// </summary>
        static World TreeWorld()
        {
            var props = _data.Balance.PlaceholderArt.Props;
            float old = props.TreeInside;
            props.TreeInside = 0.06f;
            try { return NewWorld(); }
            finally { props.TreeInside = old; }
        }

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        [Test]
        public void OrderBlocksOnlyNewWallTilesUntilBuilt()
        {
            var w = NewWorld();
            Assert.IsEmpty(w.Map.ConstructionTiles);
            var smithy = _data.FacilitiesOf("first_winter").First(f => f.Id == "smithy");
            var lv1 = smithy.Level(1).Building;
            var lv2 = smithy.Level(2).Building;

            Assert.IsTrue(Send(w, new OrderUpgradeCommand("smithy")).Accepted);
            var blocked = w.Map.ConstructionTiles.ToList();
            Assert.IsNotEmpty(blocked, "새로 늘어날 벽 칸을 막는다");
            foreach (var t in blocked)
            {
                Assert.IsFalse(lv1.Contains(t), $"{t}: 지금 건물 안은 막지 않는다 (공사 중에도 이전 레벨로 쓴다)");
                Assert.IsTrue(lv2.IsWall(t), $"{t}: 목표 건물의 벽");
                Assert.IsFalse(w.Map.Grid.IsWalkable(t), $"{t}: 걸을 수 없다");
            }

            var site = w.Map.Facilities.Pending("smithy");
            site.MaterialDelivered = site.MaterialNeeded; // 자재는 다 닿았다고 둔다 (20.4 3단계는 MaterialHaulTests)
            site.WorkMinutes = site.RequiredMinutes;
            var laborer = w.Characters.Present().OrderBy(c => c.Id.Value).First();
            laborer.JobId = "laborer";
            laborer.Activity = Activity.Working;
            laborer.Position = ConstructionSite.SpotFor(w.Map, laborer.Id).Value;
            new FacilityConstructionSystem(_data).Tick(w);
            Assert.AreEqual(2, w.Map.Facilities.Find("smithy").Level);
            Assert.IsEmpty(w.Map.ConstructionTiles, "완공하면 공사 칸이 없다");
        }

        [Test]
        public void BuildersWorkAtTheSiteWhileConstructionIsQueued()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.JobId = "laborer";
            var work = _data.Actions.Find(a => a.Id == "L1_Work");
            Assert.AreEqual("keep", LifeActionSystem.PlaceOf(w, work.Exec, c, _data), "공사가 없으면 원래 일터");

            Assert.IsTrue(Send(w, new OrderBuildCommand("shrine")).Accepted);
            Assert.AreEqual(ConstructionSite.Place, LifeActionSystem.PlaceOf(w, work.Exec, c, _data), "공사가 있으면 현장");
            var site = w.Map.Facilities.Pending("shrine");
            var spot = ConstructionSite.SpotFor(w.Map, c.Id);
            Assert.IsTrue(spot.HasValue && ConstructionSite.AtSite(site, spot.Value) && w.Map.Grid.IsWalkable(spot.Value), "현장 칸은 부지 안의 걸을 칸");

            LifeActionSystem.Start(w, c, work, _data);
            Assert.AreEqual(spot.Value, c.Move.Moving ? c.Move.Destination : c.Position, "현장 칸으로 걸어간다");
        }

        [Test]
        public void WorkAwayFromTheSiteDoesNotCount()
        {
            var w = NewWorld();
            Assert.IsTrue(Send(w, new OrderBuildCommand("shrine")).Accepted);
            var site = w.Map.Facilities.Pending("shrine");
            site.MaterialDelivered = site.MaterialNeeded; // 자재는 다 닿았다고 둔다 (20.4 3단계는 MaterialHaulTests)
            foreach (var x in w.Characters.Present()) { x.Activity = Activity.Idle; x.Move.Clear(); }
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.JobId = "laborer";
            c.Activity = Activity.Working;
            c.Position = Tile.From(w.Map.Def.Workplaces["keep"][0]);
            var construction = new FacilityConstructionSystem(_data);

            float before = site.WorkMinutes;
            construction.Tick(w);
            Assert.AreEqual(before, site.WorkMinutes, "성에서 일해도 공사는 늘지 않는다");

            c.Position = ConstructionSite.SpotFor(w.Map, c.Id).Value;
            construction.Tick(w);
            Assert.Greater(site.WorkMinutes, before, "현장에서 일하면 쌓인다");
        }

        [Test]
        public void TreesInNewFootprintsAreClearedByTheOrder()
        {
            // 16.6 자리 고르기 (2026-12-01 단계 2): 짓는 자리의 나무·바위는 막지 않고, 주문을 받을 때 베어 자재로 넣는다.
            var w = TreeWorld();
            w.Economy.Stockpile.Material += 200; // 두 주문 모두 받을 수 있게
            foreach (var id in new[] { "workshop", "tavern" })
            {
                var current = w.Map.Facilities.Find(id);
                var target = current.Def.Level(current.Level + 1);
                var rect = target.Building != null && target.Building.Valid ? target.Building.Rect : current.Def.Plot;
                var site = ConstructionSite.Tiles(new[] { rect[0] - 1, rect[1] - 1, rect[2] + 2, rect[3] + 2 }).ToList(); // 둘레 한 칸까지 벤다
                var trees = w.Map.Def.Trees.Select(p => p.Tile).Where(site.Contains).ToList();
                Assert.IsNotEmpty(trees, id);
                int material = w.Economy.Stockpile.Material;
                int before = w.Log.Permanent.Concat(w.Log.Volatile).Count(e => e.SubType == "SceneryCleared");
                Command order = current.Level == 0 ? (Command)new OrderBuildCommand(id) : new OrderUpgradeCommand(id);
                Assert.IsTrue(Send(w, order).Accepted, id);
                Assert.IsNotNull(w.Map.Facilities.Pending(id));
                Assert.IsFalse(w.Map.Def.Trees.Any(p => site.Contains(p.Tile)), $"{id}: 짓는 자리에 나무가 남지 않는다");
                int cleared = w.Log.Permanent.Concat(w.Log.Volatile).Count(e => e.SubType == "SceneryCleared") - before;
                Assert.AreEqual(trees.Count, cleared, $"{id}: 벤 나무마다 사실");
                Assert.AreEqual(material - target.Cost.Material + trees.Count * _data.Economy.TreeClearMaterial, w.Economy.Stockpile.Material, id);
            }
        }

        [Test]
        public void ClearingSceneryReopensTilesAndPaysExactlyOncePerResource()
        {
            // 나무 규칙을 시험할 밀도(0.06)로 — 저장 재생도 같은 데이터로 돌아야 해서 테스트 내내 바꿔 둔다 (13.6 단계 16b)
            var props = _data.Balance.PlaceholderArt.Props;
            float old = props.TreeInside;
            props.TreeInside = 0.06f;
            try
            {
                var w = NewWorld();
                var map = w.Map;
                var rock = map.Def.Rocks.First();
                var tree = new Tile(47, 27);
                int material = w.Economy.Stockpile.Material;
                Assert.AreEqual(MapScenery.TreeKind, map.ResourceAt(tree));
                Assert.AreEqual(MapScenery.RockKind, map.ResourceAt(rock));
                Assert.AreNotEqual(ConstructionSite.PlacementError, FacilityOrders.Check(w, "tavern", false), "나무는 강화를 막지 않는다 (공사가 벤다, 16.6)");
                foreach (var tile in new[] { tree, rock })
                {
                    Assert.IsFalse(map.Grid.IsWalkable(tile));
                    Assert.IsTrue(map.IsSolid(tile));
                    Assert.IsTrue(Send(w, new ClearSceneryCommand(tile)).Accepted);
                    Assert.IsNull(map.ResourceAt(tile));
                    Assert.IsTrue(map.Grid.IsWalkable(tile));
                    Assert.IsFalse(map.IsSolid(tile));
                    Assert.AreEqual("err.no_scenery", Send(w, new ClearSceneryCommand(tile)).ErrorKey);
                }
                int expected = material + _data.Economy.TreeClearMaterial + _data.Economy.RockClearMaterial;
                Assert.AreEqual(expected, w.Economy.Stockpile.Material);
                Assert.IsNull(FacilityOrders.Check(w, "tavern", false));
                var save = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
                var restored = Talehold.Sim.Save.SaveBuilder.Load(_data, save);
                Assert.AreEqual(expected, restored.Economy.Stockpile.Material);
                Assert.IsNull(restored.Map.ResourceAt(tree));
                Assert.IsNull(restored.Map.ResourceAt(rock));
                FacilityChange.Apply(w, _data);
                Assert.IsTrue(map.Grid.IsWalkable(tree) && map.Grid.IsWalkable(rock));
            }
            finally { props.TreeInside = old; }
        }

        [Test]
        public void TrainingYardMovesItsGroundAndFenceCollisionAndRestoresOnLoad()
        {
            var w = NewWorld();
            var map = w.Map;
            var entry = map.Facilities.Find("training_ground");
            var oldPlot = map.Def.OutdoorFacilityPlots[entry.Def.Id];
            var oldLayout = MapScenery.Analyze(map.Def, _data.Balance.PlaceholderArt);
            var oldEdges = oldLayout.Props.Where(p => p.Kind == "fence" &&
                oldLayout.Yards.TryGetValue(p.Tile, out var ground) && ground == "sand" &&
                map.Grid.HasWall(p.Tile, p.Dir)).ToArray();
            Assert.IsNotEmpty(oldEdges);

            bool OldFootprint(Tile tile) => entry.Def.InPlot(tile.X, tile.Y);
            var anchor = FindAnchor(map, t => FacilityOrders.CheckMove(w, entry.Def.Id, t) == null &&
                !ConstructionSite.PlacementTiles(entry, entry.Level, t).Any(OldFootprint));
            Assert.IsTrue(Send(w, new OrderMoveFacilityCommand(entry.Def.Id, anchor)).Accepted);
            Assert.IsFalse(map.Def.OutdoorFacilityPlots.ContainsKey(entry.Def.Id));
            Assert.IsFalse(oldEdges.Any(p => map.Grid.HasWall(p.Tile, p.Dir)));

            var saved = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
            var restored = Talehold.Sim.Save.SaveBuilder.Load(_data, saved);
            Assert.IsFalse(restored.Map.Def.OutdoorFacilityPlots.ContainsKey(entry.Def.Id));
            Assert.IsFalse(oldEdges.Any(p => restored.Map.Grid.HasWall(p.Tile, p.Dir)));

            Complete(w, map.Facilities.Pending(entry.Def.Id));
            var moved = MapScenery.Analyze(map.Def, _data.Balance.PlaceholderArt);
            CollectionAssert.AreEqual(new[] { anchor.X, anchor.Y, oldPlot[2], oldPlot[3] }, map.Def.OutdoorFacilityPlots[entry.Def.Id]);
            Assert.IsTrue(moved.Props.Any(p => p.Kind == "fence" && moved.Yards.TryGetValue(p.Tile, out var ground) &&
                ground == "sand" && map.Grid.HasWall(p.Tile, p.Dir)));
            Assert.IsFalse(oldEdges.Any(p => map.Grid.HasWall(p.Tile, p.Dir)));
        }

        [Test]
        public void RelocationClosesBothSitesAndMovesTheBuildingAtCompletion()
        {
            var w = NewWorld();
            var map = w.Map;
            var entry = map.Facilities.Find("canteen");
            var original = map.Def.Buildings.Single(b => b.Place == entry.Def.Id);
            var source = new Tile(original.Rect[0], original.Rect[1]);
            Assert.AreEqual("err.same_location", FacilityOrders.CheckMove(w, entry.Def.Id, source));
            Assert.AreEqual("err.facility_fixed", FacilityOrders.CheckMove(w, "keep", source));
            Assert.AreEqual(ConstructionSite.PlacementError, FacilityOrders.CheckMove(w, entry.Def.Id, new Tile(6, 8)));
            var anchor = FindAnchor(map, t => FacilityOrders.CheckMove(w, entry.Def.Id, t) == null &&
                !original.Contains(t) && !ConstructionSite.PlacementTiles(entry, entry.Level, t).Any(original.Contains));
            var delta = ConstructionSite.OffsetFor(original, anchor);
            var oldWorkplace = Tile.From(map.Def.Workplaces[entry.Def.Id][0]);
            var oldFurniture = map.Def.Furniture.Where(f => f.Place == entry.Def.Id).Select(f => Tile.From(f.Pos)).ToArray();

            Assert.IsTrue(Send(w, new OrderMoveFacilityCommand(entry.Def.Id, anchor)).Accepted);
            var site = map.Facilities.Pending(entry.Def.Id);
            Assert.IsTrue(site.IsMove);
            Assert.Greater(site.RequiredMinutes, 0);
            Assert.IsFalse(map.Grid.IsWalkable(source));
            Assert.IsFalse(map.Grid.IsWalkable(anchor));
            Assert.IsFalse(map.Def.Buildings.Any(b => b.Place == entry.Def.Id));
            Assert.IsFalse(map.Def.Workplaces.ContainsKey(entry.Def.Id));
            Assert.IsFalse(map.Facilities.IsOperating(entry.Def.Id));
            var marks = Talehold.View.World3D.SiteMarks.From(w, _data.Balance.World3d.Pixel2d.Construction);
            CollectionAssert.Contains(marks.Scaffold, source);
            CollectionAssert.Contains(marks.Scaffold, anchor);
            Assert.IsTrue(ConstructionSite.Spots(map, site).Any(t => System.Math.Abs(t.X - source.X) <= 1 &&
                System.Math.Abs(t.Y - source.Y) <= 1));

            var save = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
            var restored = Talehold.Sim.Save.SaveBuilder.Load(_data, save);
            Assert.AreEqual(site.PlacementOffset, restored.Map.Facilities.Pending(entry.Def.Id).PlacementOffset);
            Complete(w, site);
            var moved = map.Def.Buildings.Single(b => b.Place == entry.Def.Id);
            Assert.AreEqual(1, entry.Level);
            CollectionAssert.AreEqual(new[] { anchor.X, anchor.Y, original.Rect[2], original.Rect[3] }, moved.Rect);
            Assert.AreEqual(new Tile(oldWorkplace.X + delta.X, oldWorkplace.Y + delta.Y), Tile.From(map.Def.Workplaces[entry.Def.Id][0]));
            CollectionAssert.AreEqual(oldFurniture.Select(t => new Tile(t.X + delta.X, t.Y + delta.Y)),
                map.Def.Furniture.Where(f => f.Place == entry.Def.Id).Select(f => Tile.From(f.Pos)));
            Assert.IsTrue(map.Grid.IsWalkable(source));
            Assert.IsTrue(map.Facilities.IsOperating(entry.Def.Id));
            Assert.AreEqual(8, map.Seats.All.Count(s => s.Serves(entry.Def.Id, "Eating")));
            CollectionAssert.AreEquivalent(ConstructionSite.PlacementTiles(entry.Def, 1, 2)
                .Select(t => new Tile(t.X + delta.X, t.Y + delta.Y)), ConstructionSite.PlacementTiles(entry, 2));
        }

        [Test]
        public void NewBuildingUsesTheRequestedAnchorAndReservesItAgainstOtherOrders()
        {
            var w = NewWorld();
            var map = w.Map;
            var workshop = map.Facilities.Find("workshop");
            var original = workshop.Def.Level(1).Building.Rect;
            var tree = map.Def.Trees.Select(t => t.Tile).First(t => t.X == 35 && t.Y == 11);
            Assert.IsNull(FacilityOrders.Check(w, workshop.Def.Id, true, tree), "나무는 짓는 자리를 막지 않는다(공사가 벤다, 16.6)");
            var anchor = FindAnchor(map, t => t != new Tile(original[0], original[1]) &&
                FacilityOrders.Check(w, workshop.Def.Id, true, t) == null &&
                FacilityOrders.Check(w, "shrine", true, t) == null);
            Assert.IsTrue(Send(w, new OrderBuildCommand(workshop.Def.Id, anchor)).Accepted);
            Assert.AreEqual(ConstructionSite.PlacementError, FacilityOrders.Check(w, "shrine", true, anchor));
            var site = map.Facilities.Pending(workshop.Def.Id);
            Assert.IsFalse(site.IsMove);
            Assert.IsFalse(map.Grid.IsWalkable(anchor));
            Complete(w, site);
            CollectionAssert.AreEqual(new[] { anchor.X, anchor.Y, original[2], original[3] },
                map.Def.Buildings.Single(b => b.Place == workshop.Def.Id).Rect);
        }

        static Tile FindAnchor(FortressMap map, System.Func<Tile, bool> allowed) =>
            Enumerable.Range(0, map.Grid.Width * map.Grid.Height).Select(map.Grid.At).First(allowed);

        static void Complete(World w, FacilityLevels.Construction site)
        {
            site.MaterialDelivered = site.MaterialNeeded; // 자재는 다 닿았다고 둔다 (20.4 3단계는 MaterialHaulTests)
            site.WorkMinutes = site.RequiredMinutes;
            var builder = w.Characters.Present().First();
            builder.JobId = "laborer";
            builder.Activity = Activity.Working;
            builder.Position = ConstructionSite.SpotFor(w.Map, builder.Id).Value;
            new FacilityConstructionSystem(_data).Tick(w);
        }
    }
}
