using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>사당: 기도 행동과 스트레스 수요 지표 (16.5 구현 규칙 단계 8a, 16.14 단계 8).</summary>
    public class ShrineTests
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
        static ActionDef Pray => _data.Actions.Find(a => a.Id == "L12_Pray");

        static void BuildShrine(World w, int level = 1)
        {
            w.Map.Facilities.Find("shrine").Level = level;
            FacilityChange.Apply(w);
        }

        static bool GatesPass(World w, Character c, ActionDef a)
        {
            var ctx = new LifeGateContext(w, c, _data);
            return a.Gate.All(g => DslEvaluator.Test(DslParser.Parse(g), ctx));
        }

        [Test]
        public void CannotPrayUntilShrineIsBuilt()
        {
            var w = NewWorld();
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.StressTrack.SetInitial(50f);
            Assert.AreEqual(0, w.Map.Facilities.Find("shrine").Level, "optional 시설은 처음에 없다");
            Assert.IsFalse(GatesPass(w, c, Pray), "짓기 전에는 사당이 닫혀 있다");

            BuildShrine(w);
            Assert.IsTrue(GatesPass(w, c, Pray), "지은 뒤에는 기도할 수 있다");
            Assert.IsTrue(w.Map.Seats.Covers("shrine", Pray.Exec.Activity), "제단 앞 자리가 생긴다");

            c.StressTrack.SetInitial(10f);
            Assert.IsFalse(GatesPass(w, c, Pray), "스트레스가 낮으면 기도하지 않는다");
        }

        [Test]
        public void PrayingRelievesStressWithCause()
        {
            var w = NewWorld();
            BuildShrine(w);
            var c = w.Characters.Present().OrderBy(x => x.Id.Value).First();
            c.StressTrack.SetInitial(50f);

            var state = LifeActionSystem.Start(w, c, Pray, _data);
            Assert.IsNotNull(w.Map.Seats.Of(c.Id), "제단 앞 자리를 쥔다");
            c.Move.Clear();
            state.PerformStartTick = w.Clock.Tick - Pray.Exec.DurationMinutes; // 도착해서 60분 머물렀다
            new LifeActionSystem(_data).Tick(w);

            Assert.IsTrue(state.Completed);
            Assert.AreEqual(50f - Pray.Exec.StressRelief, c.Stress, 1e-4f, "기도를 마치면 스트레스가 준다");
            var fact = w.Log.Permanent.Concat(w.Log.Volatile).Last(e => e.SubType == "StressRelieved");
            CollectionAssert.Contains(fact.Actors.ToList(), c.Id);
            Assert.IsTrue(c.StressTrack.Ledger.Items.Any(x => x.Entry == fact.Id && x.Delta < 0f), "줄어든 스트레스의 원인 = 기도 사실");
        }

        [Test]
        public void ManyStressedResidentsGrowTheShrine()
        {
            var w = NewWorld();
            BuildShrine(w);
            var shrine = w.Map.Facilities.Find("shrine");
            var demand = new FacilityDemandSystem(_data);
            int need = (int)shrine.Def.Demand.Grow[0];
            var people = w.Characters.Present().OrderBy(x => x.Id.Value).ToList();
            foreach (var c in people) c.StressTrack.SetInitial(0f);

            for (int i = 0; i < need - 1; i++) people[i].StressTrack.SetInitial(_data.Balance.Facilities.StressedAt);
            for (int day = 0; day < shrine.Def.Demand.GrowDays; day++) demand.Run(w);
            Assert.AreEqual(1, shrine.Level, "기준보다 적으면 그대로");

            people[need - 1].StressTrack.SetInitial(_data.Balance.Facilities.StressedAt + 5f);
            for (int day = 0; day < shrine.Def.Demand.GrowDays; day++) demand.Run(w);
            Assert.AreEqual(2, shrine.Level, "스트레스 높은 주민이 많은 날이 이어지면 사당이 커진다");
            Assert.AreEqual(2, w.Map.Def.Furniture.Count(f => f.Place == "shrine" && f.Type == "altar"), "Lv2 제단 2");
        }

        [Test]
        public void LordCanOrderTheShrine()
        {
            var w = NewWorld();
            w.Enqueue(new OrderBuildCommand("shrine"));
            w.Tick();
            Assert.IsNotNull(w.Map.Facilities.Pending("shrine"), "사당은 both: 성주가 Lv1을 지을 수 있다");
        }

        [Test]
        public void ValidatorRejectsNegativeStressRelief()
        {
            var bad = new ActionDef
            {
                Id = "L99_Bad", Category = "life", Base = 10, LabelKey = "action.pray",
                Exec = new ExecDef { Kind = ExecKinds.Stay, Place = "shrine", Activity = "Resting", StressRelief = 5f },
            };
            var data = new GameData { Balance = _data.Balance, Skills = _data.Skills, Actions = new System.Collections.Generic.List<ActionDef> { bad } };
            var errors = new System.Collections.Generic.List<DataError>();
            Validator.Validate(data, errors);
            Assert.IsTrue(errors.Any(e => e.ToString().Contains("stressRelief")), string.Join("\n", errors));
        }
    }
}
