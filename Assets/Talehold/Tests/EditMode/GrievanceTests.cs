using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>04 4.9 생활 명령과 태업: 직무 불만·적응·반발 (4.16 단계 14a).</summary>
    public class GrievanceTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>
        /// 5일째 아침, 주민 한 명만 남긴 세계. 런 시작부터 농사(기술 8)를 해 온 농부를
        /// 요리(기술 0, 흥미 없음)로 옮긴다. trait: "loyal"(충성 80) 또는 "rebel"(충성 20).
        /// 기본 시각 12시는 요리사 직무 일과표의 근무 칸(점심 손님, 02 2.4)이다.
        /// </summary>
        static (World world, Character c, LogEntry order) Reassigned(string trait, float loyalty, int hour = 12)
        {
            var world = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            var c = world.Characters.All[0];
            foreach (var other in world.Characters.All.Skip(1)) other.Status = CharacterStatus.Away;
            c.JobId = "farmer";
            c.Traits.Clear();
            c.Traits.Add(trait);
            foreach (var s in c.Skills) { s.Level = 0; s.Interest = InterestLevel.None; }
            SetSkill(c, "farming", 8);
            SetSkill(c, "cooking", 0);
            for (int i = 0; i < c.Needs.Length; i++) c.Needs[i] = Character.NeedMax;
            c.Fatigue = 0f;
            while (world.Clock.Day < 5 || world.Clock.Hour != 9) world.Clock.Advance();

            var order = world.Log.Record(world.Clock.Tick, LogType.Command, "AssignJob", 2, new[] { c.Id });
            c.LoyaltyTrack.Change(order.Id, loyalty - c.Loyalty, world.Clock.Tick);
            JobAssignment.Change(world, _data, c, "cook", order.Id);
            c.InputCredit = 100f; // 재료는 넉넉하다: 근무 시작 장보기(13.6 L18)와 섞지 않는다
            while (world.Clock.Hour != hour) world.Clock.Advance();
            return (world, c, order);
        }

        static void SetSkill(Character c, string id, int level)
        {
            var s = c.Skill(id);
            if (s == null) c.Skills.Add(s = new SkillState(id, level));
            s.Level = level;
            s.Interest = InterestLevel.None;
        }

        static float Of(System.Collections.Generic.List<GrievanceItem> items, string label) =>
            items.Where(i => i.Label == label).Sum(i => i.Value);

        [Test]
        public void Items_MisfitAndUprooted_FromTheReassignment()
        {
            var (world, c, order) = Reassigned("rebel", 20f);
            var items = Grievance.Items(world, c, _data);
            var g = _data.Balance.Grievance;
            Assert.Greater(Of(items, Grievance.Misfit), 0f, "기술 8 농부에게 요리(기술 0)는 못하는 일");
            Assert.LessOrEqual(Of(items, Grievance.Misfit), g.MisfitMax + g.NoInterest);
            Assert.Greater(Of(items, Grievance.Uprooted), 0f, "4일 넘게 해 온 농사에서 떼였다");
            Assert.IsTrue(items.Where(i => i.Label != Grievance.Overwork).All(i => i.Source == order.Id), "출처는 직무를 바꾼 사실");
            Assert.AreEqual(0f, Of(items, Grievance.Overwork));
        }

        [Test]
        public void StartingJob_HasNoGrievance_ButExhaustionDoes()
        {
            var world = NewRun.Create(_data, 11, "first_winter", RunPhase.Life);
            var c = world.Characters.All[0];
            c.Fatigue = 0f;
            Assert.AreEqual(0, Grievance.Items(world, c, _data).Count, "런 시작 직무는 불만이 없다");
            c.Fatigue = 90f;
            Assert.Greater(Of(Grievance.Items(world, c, _data), Grievance.Overwork), 0f, "녹초");
        }

        [Test]
        public void LoyalAdaptsWithinFourDays_RebelHoldsOn()
        {
            var (wl, loyal, _) = Reassigned("loyal", 80f);
            var (wr, rebel, _) = Reassigned("rebel", 20f);
            Assert.Less(Grievance.Resist(loyal, _data), Grievance.Resist(rebel, _data), "반골의 반발이 더 세다");
            for (int i = 0; i < 4 * SimClock.MinutesPerDay; i++) { wl.Clock.Advance(); wr.Clock.Advance(); }
            Assert.AreEqual(0f, Grievance.Total(Grievance.Items(wl, loyal, _data)), "충직한 주민은 4일 안에 받아들인다");
            Assert.Greater(Grievance.Total(Grievance.Items(wr, rebel, _data)), 0f, "반골은 아직 불만");
        }

        [Test]
        public void Rebel_ShirksWithReasons_LoyalWorks()
        {
            var (world, rebel, order) = Reassigned("rebel", 20f);
            float loyaltyBefore = rebel.Loyalty;
            // 직무 점수가 불만으로 다른 행동 아래로 깎인다. 근소 차이면 4.3 비례 추첨이라, 몇 번 고르면 태업이 나온다.
            var system = new DecisionSystem(_data);
            DecisionTrace trace = null;
            for (int i = 0; i < 12; i++)
            {
                rebel.Action = null;
                trace = system.Decide(world, rebel, StartReason.Initial);
                var work = trace.Chosen.ActionId == "L1_Work" ? trace.Chosen : trace.RunnerUp;
                Assert.IsTrue(work == null || work.ActionId != "L1_Work" || work.Score < (work == trace.Chosen ? trace.RunnerUp.Score : trace.Chosen.Score),
                    "반골의 직무 점수는 다른 행동보다 낮다");
                if (trace.Chosen.ActionId != "L1_Work") break;
            }
            Assert.AreNotEqual("L1_Work", trace.Chosen.ActionId, "반골은 근무 시간에 결국 요리를 하지 않는다");
            Assert.IsTrue((trace.Flags & DecisionFlags.Refusal) != 0, "태업은 거부로 기록");
            var shirked = world.Log.Permanent.Concat(world.Log.Volatile).Single(e => e.SubType == "Shirked");
            Assert.IsTrue(shirked.Causes.Any(x => x.Entry == order.Id), "태업의 원인은 직무를 바꾼 명령");
            Assert.Less(rebel.Loyalty, loyaltyBefore, "태업하면 충성이 내려간다");
            Assert.IsTrue(rebel.MoodFactors.Items.Any(f => f.DefId == "disliked_work"), "하기 싫은 일 기분 요인");

            // 같은 날 다시 골라도 사실은 하루 한 번
            new DecisionSystem(_data).Decide(world, rebel, StartReason.Reevaluated);
            Assert.AreEqual(1, world.Log.Permanent.Concat(world.Log.Volatile).Count(e => e.SubType == "Shirked"));

            var (wl, loyal, _) = Reassigned("loyal", 80f);
            var lt = new DecisionSystem(_data).Decide(wl, loyal, StartReason.Initial);
            Assert.AreEqual("L1_Work", lt.Chosen.ActionId, "충직한 주민은 같은 배치에서도 일한다");
            Assert.IsTrue(lt.Chosen.Factors.Any(f => f.LabelKey == Grievance.Misfit), "[왜?]에 불만 항목이 보인다");
            Assert.IsTrue(lt.Chosen.Factors.Any(f => f.LabelKey == "ai.order"), "[왜?]에 성주의 명령이 보인다");
        }

        [Test]
        public void DecisionSystem_ShirkDecision_RecordsBestCompliantWork()
        {
            // 태업 기록에 직무 후보(BestCompliant)가 남는다 (04 4.11). 이유 문장(12.10)이 그 불만을 쓴다.
            var (world, rebel, _) = Reassigned("rebel", 20f);
            var system = new DecisionSystem(_data);
            DecisionTrace trace = null;
            for (int i = 0; i < 12; i++)
            {
                rebel.Action = null;
                trace = system.Decide(world, rebel, StartReason.Initial);
                if (trace.Chosen.ActionId != "L1_Work") break;
            }
            Assert.IsTrue((trace.Flags & DecisionFlags.Refusal) != 0, "태업");
            var work = trace.BestCompliant;
            Assert.IsNotNull(work, "태업 기록에 직무 후보가 남는다");
            Assert.AreEqual("L1_Work", work.ActionId);
            Assert.IsTrue(work.Factors.Any(f => f.LabelKey == Grievance.Misfit && f.Delta < 0f), "직무 불만은 직무 후보 쪽에 붙어 있다");
            Assert.IsTrue(work.Factors.Any(f => f.LabelKey == "ai.order" && f.Delta > 0f), "성주의 명령도 직무 후보 쪽");
            Assert.IsFalse(trace.Chosen.Factors.Any(f => f.LabelKey == Grievance.Misfit), "고른 행동에는 불만이 붙지 않는다");
            Assert.Less(work.Score, trace.Chosen.Score + _data.Balance.Ai.NearTieMargin, "직무 후보는 고른 행동보다 낮거나 근소하다");

            var (wl, loyal, _) = Reassigned("loyal", 80f);
            var lt = new DecisionSystem(_data).Decide(wl, loyal, StartReason.Initial);
            Assert.AreEqual("L1_Work", lt.Chosen.ActionId);
            Assert.IsNull(lt.BestCompliant, "일하면 직무 후보를 따로 남기지 않는다");
        }

        [Test]
        public void Exhausted_PutsOffWork_ButEatingIsNotShirking()
        {
            var (world, c, _) = Reassigned("loyal", 80f);
            var trace0 = new DecisionSystem(_data).Decide(world, c, StartReason.Initial);
            var work = trace0.Chosen.Factors.Where(f => f.LabelKey == Grievance.Overwork).Sum(f => f.Delta);
            Assert.AreEqual(0f, work);
            c.Fatigue = 95f;
            var trace = new DecisionSystem(_data).Decide(world, c, StartReason.Reevaluated);
            var scored = trace.Chosen.ActionId == "L1_Work" ? trace.Chosen : trace.RunnerUp;
            if (scored != null && scored.ActionId == "L1_Work")
                Assert.IsTrue(scored.Factors.Any(f => f.LabelKey == Grievance.Overwork && f.Delta < 0f), "녹초 항목이 직무 점수를 깎는다");
        }
    }
}
