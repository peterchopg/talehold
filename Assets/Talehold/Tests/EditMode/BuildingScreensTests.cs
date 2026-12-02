using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using Talehold.View.Front;
using Talehold.View.Jobs;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>23.10 단계 10 남은 화면: 직무 보드 일터 없음, 드래프트 카드, 건물 없는 시설 옮기기.</summary>
    public class BuildingScreensTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        [Test]
        public void JobBoard_MarksJobsWhoseWorkplaceIsNotBuilt()
        {
            var fresh = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var rows = JobBoardModel.Rows(fresh, _data);
            Assert.AreEqual("farm", rows.First(r => r.Job.Id == "farmer").MissingWorkplace);
            Assert.AreEqual("training_ground", rows.First(r => r.Job.Id == "soldier").MissingWorkplace);
            Assert.IsNull(rows.First(r => r.Job.Id == "cook").MissingWorkplace, "식당은 처음부터 있다");
            Assert.IsNull(rows.First(r => r.Job.Id == "gatherer").MissingWorkplace, "성 밖 채집지는 시설이 아니다");

            var classic = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            Assert.IsNull(JobBoardModel.Rows(classic, _data).First(r => r.Job.Id == "farmer").MissingWorkplace);
        }

        [Test]
        public void DraftCard_ShowsReplacedJobsAndFacilitiesThePersonOpens()
        {
            int replaced = 0, opened = 0;
            foreach (ulong seed in new ulong[] { 1, 2, 3, 41 })
            {
                var w = NewRun.Create(_data, seed, "first_winter");
                foreach (var c in w.Characters.All)
                {
                    string original = RunSetupModel.OriginalJobIfReplaced(_data, c);
                    if (original != null)
                    {
                        replaced++;
                        Assert.IsFalse(w.Map.Facilities.HasWorkplace(_data, original), $"{c.Name}: 원래 직무 {original}의 일터가 없을 때만");
                        Assert.IsTrue(_data.Job(c.JobId).Basic);
                    }
                    var opens = RunSetupModel.Unlocks(_data, w, c.Id);
                    opened += opens.Count;
                    foreach (var name in opens)
                        Assert.IsTrue(w.Map.Facilities.All.Any(e => e.Unlocked && FacilityOrders.PlaceName(_data, e.Def.Id) == name), name);
                }
            }
            Assert.Greater(replaced, 0, "누군가는 일터가 없어 기본 일로 시작한다");
            Assert.Greater(opened, 0, "누군가는 시설을 연다");
        }

        [Test]
        public void OutdoorFacility_CanBeMoved()
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life, options: new RunOptions { TestWorkTicks = 1 });
            var farm = w.Map.Facilities.Find("farm");
            Assert.IsTrue(ConstructionSite.CanRelocate(w.Map, farm), "밭도 옮길 수 있다");
            var anchor = Enumerable.Range(0, w.Map.Grid.Width * w.Map.Grid.Height).Select(w.Map.Grid.At)
                .First(a => FacilityOrders.CheckMove(w, "farm", a) == null);
            var before = farm.Offset;
            Assert.IsTrue(Send(w, new OrderMoveFacilityCommand("farm", anchor)).Accepted);
            if (!w.Characters.Present().Any(c => c.JobId == "laborer"))
                Send(w, new AssignJobCommand(w.Characters.Present().OrderBy(c => c.Id.Value).First(c => c.JobId != "farmer").Id, "laborer"));
            long limit = w.Clock.Tick + 3L * SimClock.MinutesPerDay;
            while (w.Clock.Tick < limit && w.Map.Facilities.Queue.Count > 0) w.Tick();
            Assert.AreEqual(0, w.Map.Facilities.Queue.Count);
            Assert.AreNotEqual(before, farm.Offset);
            var plot = farm.Def.Plot;
            Assert.AreEqual(new Tile(anchor.X - plot[0], anchor.Y - plot[1]), farm.Offset);
            Assert.IsTrue(w.Map.Def.Furniture.Where(f => f.Place == "farm" && f.Type == "crop").All(f =>
                f.Pos[0] - farm.Offset.X >= plot[0] && f.Pos[1] - farm.Offset.Y >= plot[1]), "밭고랑이 함께 옮겨졌다");
            Assert.AreEqual(1, farm.Level);
        }

        [Test]
        public void StockpileButtonCheck_FollowsTheMarket()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            int market = w.Economy.Market.Stock(ItemIds.Material);
            if (market == 0) Assert.AreEqual("err.no_stock", StockpileOrders.Check(w, ItemIds.Material, 1));
            w.Economy.Market.Deposit(w, w.Characters.All[0].Id, ItemIds.Material, 5);
            Assert.IsNull(StockpileOrders.Check(w, ItemIds.Material, 5));
        }
    }
}
