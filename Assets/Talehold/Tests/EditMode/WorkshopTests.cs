using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>목공소: 목수 정원과 공사 속도 (16.5 구현 규칙 단계 8b, 16.14 단계 8).</summary>
    public class WorkshopTests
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

        static CommandResult Send(World w, Command cmd)
        {
            w.Enqueue(cmd);
            w.Tick();
            return w.Commands.History.Last().Result;
        }

        static void BuildWorkshop(World w)
        {
            w.Map.Facilities.Find("workshop").Level = 1;
            FacilityChange.Apply(w);
        }

        [Test]
        public void CarpentersNeedTheWorkshop()
        {
            var w = NewWorld();
            var people = w.Characters.Present().Where(c => c.JobId != "carpenter").OrderBy(c => c.Id.Value).ToList();
            Assert.AreEqual("err.no_workplace", Send(w, new AssignJobCommand(people[0].Id, "carpenter")).ErrorKey, "목공소가 없으면 일터가 없다 (13.4)");

            BuildWorkshop(w);
            int cap = w.Map.Facilities.Find("workshop").Def.Level(1).Jobs["carpenter"];
            for (int i = 0; i < cap; i++)
                Assert.IsTrue(Send(w, new AssignJobCommand(people[i].Id, "carpenter")).Accepted, $"목수 {i + 1}");
            Assert.AreEqual("err.job_full", Send(w, new AssignJobCommand(people[cap].Id, "carpenter")).ErrorKey, "정원을 넘으면 거절");
        }

        [Test]
        public void WorkshopSpeedsUpConstructionAndCarpentersBuild()
        {
            var w = NewWorld();
            Assert.IsTrue(Send(w, new OrderUpgradeCommand("smithy")).Accepted);
            var site = w.Map.Facilities.Pending("smithy");
            site.MaterialDelivered = site.MaterialNeeded; // 자재는 다 닿았다고 둔다 (20.4 3단계는 MaterialHaulTests)

            var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
            foreach (var c in people) { c.Activity = Activity.Idle; c.Move.Clear(); }
            people[0].JobId = "laborer";
            people[1].JobId = "carpenter";
            people[0].Activity = Activity.Working;
            people[1].Activity = Activity.Working;
            people[0].Position = ConstructionSite.SpotFor(w.Map, people[0].Id).Value; // 현장에 선 사람만 센다 (단계 9b)
            people[1].Position = ConstructionSite.SpotFor(w.Map, people[1].Id).Value;
            var construction = new FacilityConstructionSystem(_data);

            float before = site.WorkMinutes;
            construction.Tick(w);
            Assert.AreEqual(2f, site.WorkMinutes - before, 1e-4f, "인부 + 목수 = 1분에 2");

            BuildWorkshop(w);
            float speed = _data.FacilitiesOf("first_winter").First(f => f.Id == "workshop").Level(1).Effects[FacilityEffects.BuildSpeed];
            Assert.AreEqual(speed, w.Map.Facilities.EffectProduct(FacilityEffects.BuildSpeed), 1e-5f);
            before = site.WorkMinutes;
            construction.Tick(w);
            Assert.AreEqual(2f * speed, site.WorkMinutes - before, 1e-4f, "목공소가 있으면 같은 인원의 공사가 빠르다");
        }
    }
}
