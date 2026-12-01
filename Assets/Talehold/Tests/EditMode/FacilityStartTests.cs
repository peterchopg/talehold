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
    /// <summary>시설 시작 상태·잠김·고정·일터 없는 직무 (23.10 단계 2, 16.4·16.5·13.4).</summary>
    public class FacilityStartTests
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

        static void RunUntilBuilt(World w, int days)
        {
            long limit = w.Clock.Tick + (long)days * SimClock.MinutesPerDay;
            while (w.Clock.Tick < limit && w.Map.Facilities.Queue.Count > 0) w.Tick();
        }

        [Test]
        public void StartLevels_FollowStartField()
        {
            var w = NewWorld();
            foreach (var e in w.Map.Facilities.All)
            {
                Assert.AreEqual(e.Def.Start == FacilityStarts.Built ? 1 : 0, e.Level, e.Def.Id);
                if (e.Def.Start != FacilityStarts.Locked) Assert.IsTrue(e.Unlocked, e.Def.Id); // 잠긴 시설은 열림 판정(23.5)이 본다
            }
            Assert.AreEqual(1, w.Map.Facilities.Find("keep").Level);
            Assert.AreEqual(1, w.Map.Facilities.Find("market").Level);
            Assert.AreEqual(0, w.Map.Facilities.Find("farm").Level, "밭은 지어야 한다 (23.4)");
            Assert.IsTrue(w.Map.Facilities.Find("keep").Def.Fixed);
            Assert.IsTrue(w.Map.Facilities.Find("market").Def.Fixed);
        }

        [Test]
        public void StartJobs_FallBackToBasicWork_WhenWorkplaceMissing()
        {
            var w = NewWorld();
            foreach (var c in w.Characters.All)
            {
                Assert.IsTrue(w.Map.Facilities.HasWorkplace(_data, c.JobId), $"{c.Name}: {c.JobId}의 일터가 없다");
                Assert.AreNotEqual("farmer", c.JobId, "밭이 없으니 농부로 시작하지 않는다");
            }
            Assert.IsTrue(w.Characters.All.Any(c => _data.Job(c.JobId)?.Basic == true), "누군가는 기본 일로 시작한다");
        }

        [Test]
        public void AssignJob_WithoutWorkplace_IsRejected_UntilBuilt()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life, options: new RunOptions { TestWorkTicks = 1 });
            var who = w.Characters.Present().OrderBy(c => c.Id.Value).First(c => c.JobId != "laborer");
            Assert.AreEqual("err.no_workplace", Send(w, new AssignJobCommand(who.Id, "farmer")).ErrorKey);

            var laborer = w.Characters.Present().OrderBy(c => c.Id.Value).First(c => c.Id != who.Id && c.JobId != "laborer");
            if (!w.Characters.Present().Any(c => c.JobId == "laborer")) Assert.IsTrue(Send(w, new AssignJobCommand(laborer.Id, "laborer")).Accepted);
            Assert.IsTrue(Send(w, new OrderBuildCommand("farm")).Accepted);
            RunUntilBuilt(w, 3);
            Assert.AreEqual(1, w.Map.Facilities.Find("farm").Level);
            Assert.IsTrue(Send(w, new AssignJobCommand(who.Id, "farmer")).Accepted);
        }

        [Test]
        public void LaterBuiltStorehouse_DoorIsReachable_EvenWithTreesThatGrewThere()
        {
            // 23.10 단계 8 헤드리스에서 찾음: 나중에 지은 창고 문 앞에 빈 땅이던 때 자란 나무가 서서 자재를 나르지 못했다.
            // 짓기 주문은 건물 둘레 한 칸까지 나무·바위를 벤다 (16.6).
            var props = _data.Balance.PlaceholderArt.Props;
            float old = props.TreeInside;
            props.TreeInside = 0.3f; // 나무를 빽빽하게
            try
            {
                var w = NewRun.Create(_data, 1UL, "first_winter", RunPhase.Life, options: new RunOptions { TestWorkTicks = 1 });
                Assert.IsTrue(Send(w, new OrderBuildCommand("storehouse")).Accepted);
                if (!w.Characters.Present().Any(c => c.JobId == "laborer"))
                    Send(w, new AssignJobCommand(w.Characters.Present().OrderBy(c => c.Id.Value).First().Id, "laborer"));
                RunUntilBuilt(w, 3);
                Assert.AreEqual(1, w.Map.Facilities.Find("storehouse").Level);
                var store = Talehold.Sim.Economy.HaulSystem.StoreOf(w).Value.tile;
                Assert.IsNotNull(w.Map.Pathfinder.FindPath(w.Map.NearestWalkable(w.Map.Spawn).Value, store), "창고 칸까지 걸어갈 수 있다");
            }
            finally { props.TreeInside = old; }
        }

        [Test]
        public void BuildingAnOpenFacility_ChargesItsLv1Cost()
        {
            var w = NewWorld();
            long silver = w.Economy.Treasury.Balance;
            int material = w.Economy.Stockpile.Material;
            var cost = w.Map.Facilities.Find("farm").Def.Level(1).Cost;
            Assert.Greater(cost.Silver, 0);
            Assert.IsTrue(Send(w, new OrderBuildCommand("farm")).Accepted);
            Assert.AreEqual(silver - cost.Silver, w.Economy.Treasury.Balance);
            int cleared = w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == "SceneryCleared").Sum(e => int.Parse(e.TextArgs[0]));
            Assert.AreEqual(material - cost.Material + cleared, w.Economy.Stockpile.Material, "짓는 자리에서 벤 나무는 자재가 된다 (16.6)");
        }

        [Test]
        public void LockedFacility_IsRejected()
        {
            var w = NewWorld();
            var smithy = w.Map.Facilities.Find("smithy");
            smithy.Unlocked = false;
            Assert.AreEqual("err.facility_locked", FacilityOrders.Check(w, "smithy", true));
            Assert.AreEqual("err.facility_locked", Send(w, new OrderBuildCommand("smithy")).ErrorKey);
            smithy.Unlocked = true;
            Assert.IsNull(FacilityOrders.Check(w, "smithy", true));
        }

        [Test]
        public void FixedFacilities_CannotMove()
        {
            var w = NewWorld();
            var market = w.Map.Facilities.Find("market");
            Assert.AreEqual("err.facility_fixed", FacilityOrders.CheckMove(w, "market", new Tile(10, 44)));
            Assert.AreEqual("err.facility_fixed", FacilityOrders.CheckMove(w, "keep", new Tile(10, 44)));
            Assert.AreEqual(1, market.Level);
        }
    }
}
