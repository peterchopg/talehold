using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>기본 일 잡역 (13.4, 23.10 단계 6): 누구나·정원 없음, 급여, 나르기가 직무, 하기 싫은 일 없음.</summary>
    public class HandymanTests
    {
        const string Handyman = "handyman";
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
        public void Data_HandymanIsABasicEmployedHaulingJob()
        {
            var j = _data.Job(Handyman);
            Assert.IsNotNull(j);
            Assert.IsTrue(j.Basic && j.Hauls);
            Assert.AreEqual(JobKinds.Employed, j.Kind);
            Assert.Greater(j.Wage, 0);
        }

        [Test]
        public void AnyoneCanBeHandyman_WithoutCapacity_AndGetsPaid()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var people = w.Characters.Present().OrderBy(c => c.Id.Value).Where(c => c.JobId != Handyman).Take(5).ToList();
            foreach (var c in people) Assert.IsTrue(Send(w, new AssignJobCommand(c.Id, Handyman)).Accepted, c.Name);
            Assert.IsNull(w.Map.Facilities.JobCapacity(_data, Handyman), "정원이 없다");

            int pay = _data.Economy.PayHour * SimClock.MinutesPerHour;
            while (w.Clock.MinuteOfDay != pay - 1) w.Tick();
            long before = w.Economy.Treasury.Balance;
            w.Tick(); w.Tick();
            Assert.LessOrEqual(w.Economy.Treasury.Balance, before - people.Count * _data.Job(Handyman).Wage, "잡역 급여가 금고에서 나갔다");
        }

        [Test]
        public void Handyman_HaulsAsWork_AndNeverStandsAtAWorkplace()
        {
            var w = ClassicRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var who = w.Characters.Present().OrderBy(c => c.Id.Value).First(c => c.JobId != "farmer");
            Assert.IsTrue(Send(w, new AssignJobCommand(who.Id, Handyman)).Accepted);
            var owner = w.Characters.Present().First(c => c.Id != who.Id);
            bool hauled = false, stood = false;
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++)
            {
                if (w.Clock.MinuteOfDay == 7 * SimClock.MinutesPerHour) w.Haul.Add(w, "farm", owner.Id, 30, default); // 아침마다 밭 더미에 수확물
                w.Tick();
                var id = who.Action?.Def.Id;
                if (id == "L16_Haul") hauled = true;
                if (id == "L1_Work") stood = true;
            }
            Assert.IsTrue(hauled, "잡역은 짐을 나른다");
            Assert.IsFalse(stood, "작업장에 서 있는 L1 직무는 고르지 않는다");
        }

        [Test]
        public void BasicJobs_HaveNoMisfitGrievance()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            foreach (var s in c.Skills) s.Level = 0;
            c.Skill("healing").Level = 8; // 다른 일(치유)을 아주 잘한다
            foreach (var basic in _data.Jobs.Where(j => j.Basic))
            {
                if (c.JobId != basic.Id) Assert.IsTrue(Send(w, new AssignJobCommand(c.Id, basic.Id)).Accepted, basic.Id);
                Assert.IsFalse(Grievance.Items(w, c, _data).Any(i => i.Label == Grievance.Misfit), basic.Id + ": 못하는 일이 아니다");
            }
        }
    }
}
