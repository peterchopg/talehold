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

        static World NewWorld() => NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);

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
        public void TreesInNewFootprintsRejectBuildAndExpansionBeforeCharging()
        {
            var w = NewWorld();
            var trees = w.Map.Def.Trees.Select(p => p.Tile).ToHashSet();
            int silver = w.Economy.Treasury.Balance;
            int material = w.Economy.Stockpile.Material;
            foreach (var id in new[] { "workshop", "tavern" })
            {
                var current = w.Map.Facilities.Find(id);
                var footprint = ConstructionSite.PlacementTiles(current.Def, current.Level, current.Level + 1);
                Assert.IsTrue(footprint.Any(trees.Contains));
                Command order = current.Level == 0 ? (Command)new OrderBuildCommand(id) : new OrderUpgradeCommand(id);
                Assert.AreEqual(ConstructionSite.PlacementError, Send(w, order).ErrorKey);
                Assert.IsNull(w.Map.Facilities.Pending(id));
            }
            Assert.AreEqual(silver, w.Economy.Treasury.Balance);
            Assert.AreEqual(material, w.Economy.Stockpile.Material);
            CollectionAssert.AreEquivalent(trees, w.Map.Def.Trees.Select(p => p.Tile));
        }
    }
}
