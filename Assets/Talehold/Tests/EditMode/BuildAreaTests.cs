using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>짓는 땅·다 키운 모양·길 이어짐·옮기기 비용 (16.6 자리 고르기, 23.10 단계 4).</summary>
    public class BuildAreaTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World Classic() => ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life,
            options: new RunOptions { TestWorkTicks = 1 });

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        static void RunUntilBuilt(World w, int days = 3)
        {
            if (!w.Characters.Present().Any(c => c.JobId == "laborer"))
                Send(w, new AssignJobCommand(w.Characters.Present().OrderBy(c => c.Id.Value).First().Id, "laborer"));
            long limit = w.Clock.Tick + (long)days * SimClock.MinutesPerDay;
            while (w.Clock.Tick < limit && w.Map.Facilities.Queue.Count > 0) w.Tick();
        }

        static System.Collections.Generic.IEnumerable<Tile> Anchors(World w) =>
            Enumerable.Range(0, w.Map.Grid.Width * w.Map.Grid.Height).Select(w.Map.Grid.At);

        [Test]
        public void BattleSkeletonKeepAndWalls_AreOutsideTheBuildArea()
        {
            var w = Classic();
            var gate = FacilityOrders.Check(w, "workshop", true, new Tile(30, 56)); // 지금 칸 검사(막힘)가 먼저 잡을 수도 있다
            Assert.IsTrue(gate == ConstructionSite.OutsideBuildAreaError || gate == ConstructionSite.PlacementError, "성문 통로: " + gate);
            // 지금 모양은 통과해도 다 키운 모양이 전투 뼈대에 닿는 자리는 짓는 땅 밖이다
            var slots = w.Map.Def.Zones.SelectMany(z => z.Slots).Select(Tile.From).ToHashSet();
            var shrine = w.Map.Facilities.Find("shrine");
            var hit = Anchors(w).FirstOrDefault(a => !ConstructionSite.Obstructed(w.Map, shrine, 1, a)
                && ConstructionSite.FinalFootprint(shrine.Def, ConstructionSite.OffsetFor(ConstructionSite.ShapeRect(shrine.Def, 1), a)).Any(slots.Contains));
            if (hit != default) Assert.AreEqual(ConstructionSite.OutsideBuildAreaError, FacilityOrders.Check(w, "shrine", true, hit));
            var wall = FacilityOrders.Check(w, "workshop", true, new Tile(1, 1));
            Assert.IsTrue(wall == ConstructionSite.OutsideBuildAreaError || wall == ConstructionSite.PlacementError, "성벽 밖: " + wall);
            var keep = w.Map.Facilities.Find("keep").Def.Level(1).Building.Rect;
            var onKeep = FacilityOrders.Check(w, "workshop", true, new Tile(keep[0] + 1, keep[1] + 1));
            Assert.IsTrue(onKeep == ConstructionSite.OutsideBuildAreaError || onKeep == ConstructionSite.PlacementError, onKeep);
        }

        [Test]
        public void FinalShapesOfBuiltFacilities_AreReserved()
        {
            var w = Classic();
            var smithy = w.Map.Facilities.Find("smithy");
            var lv1 = smithy.Def.Level(1).Building.Rect;
            var lv3 = ConstructionSite.FinalFootprint(smithy.Def, smithy.Offset).ToHashSet();
            var workshop = w.Map.Facilities.Find("workshop");
            // 대장간 Lv1 건물은 피하지만 다 키운(Lv3) 모양과 겹치는 기준 칸
            var anchor = Anchors(w).FirstOrDefault(a =>
            {
                var off = ConstructionSite.OffsetFor(ConstructionSite.ShapeRect(workshop.Def, 1), a);
                var fp = ConstructionSite.FinalFootprint(workshop.Def, off).ToList();
                return fp.Any(lv3.Contains) && !fp.Any(t => t.X >= lv1[0] && t.Y >= lv1[1] && t.X < lv1[0] + lv1[2] && t.Y < lv1[1] + lv1[3])
                    && !ConstructionSite.Obstructed(w.Map, workshop, 1, a)
                    && fp.All(t => w.Map.IsInside(t));
            });
            Assert.AreNotEqual(default(Tile), anchor, "그런 칸이 맵에 있다");
            Assert.AreEqual(ConstructionSite.PlacementError, FacilityOrders.Check(w, "workshop", true, anchor), "대장간이 커질 자리");
        }

        [Test]
        public void PlacementThatCutsPaths_IsRejected_AndAcceptedPlacesKeepNewDoorsReachable()
        {
            var w = Classic();
            int cuts = 0, ok = 0;
            foreach (var a in Anchors(w))
            {
                string r = FacilityOrders.Check(w, "workshop", true, a);
                if (r == ConstructionSite.CutsPathError) cuts++;
                else if (r == null) ok++;
            }
            Assert.Greater(ok, 0, "지을 수 있는 자리가 있다");
            Assert.Greater(cuts, 0, "길을 끊는 자리는 거절된다");

            var pick = Anchors(w).First(a => FacilityOrders.Check(w, "workshop", true, a) == null);
            Assert.IsTrue(Send(w, new OrderBuildCommand("workshop", pick)).Accepted);
            RunUntilBuilt(w);
            Assert.AreEqual(1, w.Map.Facilities.Find("workshop").Level);
            var door = w.Map.Def.Buildings.First(b => b.Place == "workshop").Doors.Select(Tile.From).First();
            var path = w.Map.Pathfinder.FindPath(w.Map.NearestWalkable(w.Map.Spawn).Value, door);
            Assert.IsNotNull(path, "새 목공소 문까지 걸어갈 수 있다");
        }

        [Test]
        public void OutdoorFacility_CanBeBuiltAtAChosenAnchor_AndItsWorkplaceFollows()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life, options: new RunOptions { TestWorkTicks = 1 });
            var farm = w.Map.Facilities.Find("farm");
            var plot = farm.Def.Plot;
            var anchor = Anchors(w).First(a => a != new Tile(plot[0], plot[1]) && FacilityOrders.Check(w, "farm", true, a) == null);
            var offset = ConstructionSite.OffsetFor(plot, anchor);
            var spot = Tile.From(_data.Map("first_winter").Workplaces["farm"][0]);
            Assert.IsTrue(Send(w, new OrderBuildCommand("farm", anchor)).Accepted);
            // 건물 없는 시설이 고른 자리에서 공사 중일 때도 다른 시설 검사가 깨지지 않는다 (2026-12-02 화면 점검에서 찾은 NRE)
            Assert.DoesNotThrow(() => FacilityOrders.Check(w, "training_ground", true));
            Assert.DoesNotThrow(() => Talehold.View.Fortress.FacilityBoardModel.Rows(w));
            RunUntilBuilt(w);
            Assert.AreEqual(1, farm.Level);
            Assert.AreEqual(offset, farm.Offset);
            Assert.AreEqual(new Tile(spot.X + offset.X, spot.Y + offset.Y), Tile.From(w.Map.Def.Workplaces["farm"][0]), "일터 지점이 함께 옮겨진다");
            Assert.IsTrue(w.Map.Def.Furniture.Where(f => f.Place == "farm" && f.Type == "crop").All(f =>
                farm.Def.Level(1).Furniture.Any(p => p.Type == "crop" && p.Pos[0] + offset.X == f.Pos[0] && p.Pos[1] + offset.Y == f.Pos[1])));
        }

        [Test]
        public void Moving_ChargesHalfTheLevelOneCost()
        {
            var w = Classic();
            var smithy = w.Map.Facilities.Find("smithy");
            var anchor = Anchors(w).First(a => FacilityOrders.CheckMove(w, "smithy", a) == null);
            long silver = w.Economy.Treasury.Balance;
            var (s, m) = FacilityOrders.MoveCost(smithy.Def);
            Assert.AreEqual(smithy.Def.Level(1).Cost.Silver / 2, s);
            Assert.IsTrue(Send(w, new OrderMoveFacilityCommand("smithy", anchor)).Accepted);
            Assert.AreEqual(silver - s, w.Economy.Treasury.Balance);
        }
    }
}
