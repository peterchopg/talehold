using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>시설에서 함께 일하는 효과: 인원 계수·시설 계수 (16.8 구현 규칙 단계 6, 16.14 단계 6).</summary>
    public class WorkingTogetherTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>요리사 두 명을 고정하고 나머지는 쉬게 한다 (기분·적응 효과를 없앤다).</summary>
        static (World w, Character a, Character b) TwoCooks()
        {
            var w = NewRun.Create(_data, 41UL, "first_winter", RunPhase.Life);
            var people = w.Characters.Present().OrderBy(c => c.Id.Value).ToList();
            foreach (var c in people) { c.Activity = Activity.Idle; c.Move.Clear(); }
            var a = people[0];
            var b = people[1];
            foreach (var c in new[] { a, b }) { c.JobId = "cook"; c.JobChangedTick = -1; c.Mood = 0; }
            return (w, a, b);
        }

        [Test]
        public void CrewFactorRaisesEachWorkersOutput()
        {
            var (w, a, b) = TwoCooks();
            var production = new ProductionSystem(_data);
            var cook = _data.Job("cook");

            a.Activity = Activity.Working;
            production.Tick(w);
            float alone = production.RatePerHour(w, a, cook);
            Assert.AreEqual(1f, production.CrewFactor(w, a), 1e-5f, "혼자면 1");

            b.Activity = Activity.Working;
            production.Tick(w);
            float together = production.RatePerHour(w, a, cook);
            float collab = _data.Balance.Facilities.Collab;
            Assert.AreEqual(1f + collab * 0.5f, production.CrewFactor(w, a), 1e-5f, "둘이면 1 + collab/2 (1.15)");
            Assert.AreEqual(alone * (1f + collab * 0.5f), together, 1e-4f, "요리사 2명이면 1인 산출이 더 높다");

            b.Move.Clear();
            b.JobId = "farmer";
            production.Tick(w);
            Assert.AreEqual(1f, production.CrewFactor(w, a), 1e-5f, "다른 직무는 세지 않는다");
        }

        [Test]
        public void HigherFacilityLevelRaisesOutput()
        {
            var (w, a, _) = TwoCooks();
            var production = new ProductionSystem(_data);
            var cook = _data.Job("cook");
            a.Activity = Activity.Working;
            production.Tick(w);

            Assert.AreEqual(1f, ProductionSystem.FacilityFactor(w, cook), 1e-5f, "Lv1 식당 1.0");
            float lv1 = production.RatePerHour(w, a, cook);

            w.Map.Facilities.Find("canteen").Level = 2;
            float expected = _data.FacilitiesOf("first_winter").First(f => f.Id == "canteen").Level(2).Effects[FacilityEffects.Facility];
            Assert.AreEqual(expected, ProductionSystem.FacilityFactor(w, cook), 1e-5f);
            Assert.Greater(production.RatePerHour(w, a, cook), lv1, "Lv2 식당이 Lv1보다 산출이 높다");
            Assert.AreEqual(1f, ProductionSystem.FacilityFactor(w, _data.Job("gatherer")), 1e-5f, "시설이 아닌 작업장은 1");
        }
    }
}
