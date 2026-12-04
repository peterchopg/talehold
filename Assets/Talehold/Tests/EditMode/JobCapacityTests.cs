using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using Talehold.View.Jobs;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>시설 정원 (16.5 구현 규칙 단계 4, 16.14 단계 4).</summary>
    public class JobCapacityTests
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

        static void Assign(World w, CharacterId id, string job)
        {
            w.Enqueue(new AssignJobCommand(id, job));
            w.Tick();
        }

        [Test]
        public void CapacityComesFromFacilityLevel()
        {
            var f = NewWorld().Map.Facilities;
            Assert.AreEqual(1, f.JobCapacity(_data, "smith"), "대장간 Lv1 대장장이 1");
            Assert.AreEqual(4, f.JobCapacity(_data, "farmer"), "밭 Lv1 농부 4 (시설 정원과 고랑 수는 별개)");
            Assert.IsNull(f.JobCapacity(_data, "soldier"), "훈련소 Lv1에 정원이 없으면 제한 없음");
            Assert.AreEqual(1, f.Find("smithy").Level);
        }

        [Test]
        public void SecondSmithAtLevelOneSmithyIsRejected()
        {
            var w = NewWorld();
            var others = w.Characters.Present().Where(c => c.JobId != "smith").OrderBy(c => c.Id.Value).ToList();
            int smiths = FacilityLevelsCount(w, "smith");
            if (smiths == 0) { Assign(w, others[0].Id, "smith"); Assert.IsTrue(w.Commands.History.Last().Result.Accepted, "첫 대장장이는 받는다"); others.RemoveAt(0); }
            Assert.AreEqual(1, FacilityLevelsCount(w, "smith"));

            var second = others[0];
            string before = second.JobId;
            Assign(w, second.Id, "smith");
            var r = w.Commands.History.Last().Result;
            Assert.IsFalse(r.Accepted, "Lv1 대장간에 두 번째 대장장이는 거절");
            Assert.AreEqual("err.job_full", r.ErrorKey);
            Assert.IsTrue(_data.Strings.Has("err.job_full"));
            Assert.AreEqual(before, second.JobId, "직무는 그대로");

            var smith = w.Characters.Present().First(c => c.JobId == "smith");
            Assign(w, smith.Id, "farmer");
            Assign(w, second.Id, "smith");
            Assert.IsTrue(w.Commands.History.Last().Result.Accepted, "자리가 비면 받는다");
        }

        static int FacilityLevelsCount(World w, string job) => Talehold.Sim.Fortress.FacilityLevels.JobCount(w, job);

        [Test]
        public void TwoReservationsForOneSeat_PreviewMatchesTheAppliedOccupancy()
        {
            var w = NewWorld();
            foreach (var incumbent in w.Characters.Present().Where(c => c.JobId == "smith").ToList())
                Assign(w, incumbent.Id, "none");
            var residents = w.Characters.Present().Take(2).ToList();
            foreach (var resident in residents)
            {
                Assert.IsNull(JobBoardModel.AssignmentBlock(w, _data, resident.Id, "smith"));
                w.Enqueue(new AssignJobCommand(resident.Id, "smith"));
            }
            w.Tick();
            Assert.IsTrue(w.Commands.History[w.Commands.History.Count - 2].Result.Accepted);
            Assert.AreEqual("err.job_full", w.Commands.History.Last().Result.ErrorKey);
            Assert.AreEqual("smith", residents[0].JobId);
            Assert.AreEqual("err.job_full", JobBoardModel.AssignmentBlock(w, _data, residents[1].Id, "smith"));
        }

        [Test]
        public void BoardShowsCountOverCapacity()
        {
            var w = NewWorld();
            var rows = JobBoardModel.Rows(w, _data);
            var smith = rows.First(r => r.Job.Id == "smith");
            Assert.AreEqual(1, smith.Capacity);
            Assert.IsNull(rows.First(r => r.Job.Id == "soldier").Capacity);
            Assert.AreEqual("0/1명", _data.Strings.Get("jobs.count_cap", "0", "1"));
        }

        [Test]
        public void BasicBotNeverOverfillsFacilities()
        {
            var w = NewWorld();
            int farmersAtStart = Talehold.Sim.Fortress.FacilityLevels.JobCount(w, "farmer");
            var bot = new BasicBot(_data);
            for (int i = 0; i < 24 * 3; i++) { bot.BeforeTick(w); w.Tick(); }
            int cap = w.Map.Facilities.JobCapacity(_data, "farmer").Value;
            Assert.LessOrEqual(Talehold.Sim.Fortress.FacilityLevels.JobCount(w, "farmer"), System.Math.Max(cap, farmersAtStart), "봇은 밭 정원 위로 농부를 늘리지 않는다");
            Assert.IsFalse(w.Commands.History.Any(h => h.Result.ErrorKey == "err.job_full"), "봇은 정원 거절을 받지 않는다");
        }
    }
}
