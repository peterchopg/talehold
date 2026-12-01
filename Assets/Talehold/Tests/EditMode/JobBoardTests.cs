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
    /// <summary>화이트박스 직무 보드 모델 (07 7.5 구현 규칙).</summary>
    public class JobBoardTests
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

        [Test]
        public void RowsFollowJobsOrderWithNoneLastAndWageTotals()
        {
            var w = NewWorld();
            var rows = JobBoardModel.Rows(w, _data);
            Assert.AreEqual(_data.Jobs.Count, rows.Count);
            Assert.AreEqual(JobKinds.None, rows.Last().Job.Kind, "무직은 맨 끝");
            CollectionAssert.AreEqual(_data.Jobs.Where(j => j.Kind != JobKinds.None).Select(j => j.Id).ToArray(),
                rows.Take(rows.Count - 1).Select(r => r.Job.Id).ToArray(), "jobs.json 순서");
            Assert.AreEqual(w.Characters.Present().Count(), rows.Sum(r => r.Members.Count), "모든 주민이 한 줄에만");
            foreach (var r in rows)
            {
                foreach (var c in r.Members) Assert.AreEqual(r.Job.Id, c.JobId ?? JobKinds.None);
                CollectionAssert.IsOrdered(r.Members.Select(c => c.Id.Value).ToList());
                Assert.AreEqual(r.Job.Kind == JobKinds.Employed ? r.Job.Wage * r.Members.Count : 0, r.DailyWages);
            }
            foreach (var kind in JobKinds.All) Assert.IsTrue(_data.Strings.Has("jobs.kind." + kind), kind);
        }

        [Test]
        public void SignatureChangesOnlyWithBoardContent()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            var none = System.Array.Empty<(CharacterId, string)>();
            string Sig(CharacterId? sel, (CharacterId, string)[] pending, string status = "s", bool can = true) =>
                JobBoardModel.Signature(JobBoardModel.Rows(w, _data), sel, pending, status, can);

            string baseSig = Sig(null, none);
            Assert.AreEqual(baseSig, Sig(null, none), "같은 상태면 같은 열쇠 (판을 다시 짓지 않는다)");
            Assert.AreNotEqual(baseSig, Sig(c.Id, none), "고르면 바뀐다");
            Assert.AreNotEqual(baseSig, Sig(null, new[] { (c.Id, "soldier") }), "예약하면 바뀐다");
            Assert.AreNotEqual(baseSig, Sig(null, none, "err"), "안내 줄이 바뀌면 바뀐다");
            Assert.AreNotEqual(baseSig, Sig(null, none, "s", false), "배치 불가면 바뀐다");

            string target = c.JobId == "soldier" ? "farmer" : "soldier";
            w.Enqueue(new AssignJobCommand(c.Id, target));
            w.Tick();
            Assert.AreNotEqual(baseSig, Sig(null, none), "직무 인원이 바뀌면 바뀐다");
        }

        [Test]
        public void RowHeightShrinksToFitButNotBelowMinimum()
        {
            Assert.AreEqual(60f, JobBoardModel.RowHeight(10, 800f, 60f, 36f), "넉넉하면 기본 높이");
            Assert.AreEqual(50f, JobBoardModel.RowHeight(10, 500f, 60f, 36f), 1e-4f, "넘치면 줄인다");
            Assert.AreEqual(36f, JobBoardModel.RowHeight(20, 300f, 60f, 36f), "최소 아래로는 줄이지 않는다");
            Assert.AreEqual(60f, JobBoardModel.RowHeight(0, 300f, 60f, 36f));
        }

        [Test]
        public void HintShowsSkillAndWageChange()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            w.Enqueue(new AssignJobCommand(c.Id, "farmer"));
            w.Tick();
            Assert.AreEqual("farmer", c.JobId);
            Assert.IsNull(JobBoardModel.Hint(_data, c, _data.Job("farmer")), "이미 그 직무");

            var soldier = _data.Job("soldier");
            string hint = JobBoardModel.Hint(_data, c, soldier);
            StringAssert.Contains(_data.Skills.Find(s => s.Id == soldier.Skill).Name, hint, "직무 기술");
            StringAssert.Contains("+" + soldier.Wage, hint, "생업 → 고용: 하루 급여 +12");

            w.Enqueue(new AssignJobCommand(c.Id, "soldier"));
            w.Tick();
            StringAssert.Contains("−" + soldier.Wage, JobBoardModel.Hint(_data, c, _data.Job("farmer")), "고용 → 생업: 급여 −");
        }

        [Test]
        public void AssignCommandMovesResidentBetweenRows()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).Last();
            string target = _data.Jobs.First(j => j.Kind == JobKinds.Livelihood && j.Id != c.JobId).Id;
            w.Enqueue(new AssignJobCommand(c.Id, target));
            Assert.IsFalse(JobBoardModel.Rows(w, _data).First(r => r.Job.Id == target).Members.Contains(c), "처리 전에는 그대로 (예약)");
            w.Tick();
            Assert.IsTrue(JobBoardModel.Rows(w, _data).First(r => r.Job.Id == target).Members.Contains(c));
            Assert.AreEqual(1, JobBoardModel.Rows(w, _data).Count(r => r.Members.Contains(c)));

            w.Enqueue(new AssignJobCommand(c.Id, target));
            w.Tick();
            var rejected = w.Commands.History.Last();
            Assert.IsFalse(rejected.Result.Accepted);
            Assert.IsTrue(_data.Strings.Has(rejected.Result.ErrorKey), "거절 사유 문구 " + rejected.Result.ErrorKey);
        }
    }
}
