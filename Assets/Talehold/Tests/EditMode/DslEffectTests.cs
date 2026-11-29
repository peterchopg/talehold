using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Dsl;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Events.Dsl;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class DslEffectTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static readonly string[] Roles = { "learner", "mentor" };
        static List<string> Check(string src) => new DslEffectCheck(_data, Roles).Check(DslParser.ParseEffect(src));

        // ---------- 파싱 ----------

        [Test]
        public void ParsesAssignmentsCallsAndDurations()
        {
            var e = DslParser.ParseEffect("learner.mood += 15 (5d)");
            Assert.AreEqual(DslEffectOp.Add, e.Op);
            Assert.AreEqual("learner.mood", ((DslPath)e.Target).Text);
            Assert.AreEqual(15.0, ((DslLiteral)e.Value).Number);
            Assert.AreEqual(120f, e.DurationHours);
            Assert.AreEqual(12f, DslParser.ParseEffect("learner.mood -= 5 (12h)").DurationHours);
            Assert.AreEqual(DslEffectOp.Sub, DslParser.ParseEffect("learner.mood -= 5 (12h)").Op);
            Assert.AreEqual(DslEffectOp.Set, DslParser.ParseEffect("learner.job = 'smith'").Op);
            var rel = DslParser.ParseEffect("relation(learner, mentor).trust += 6");
            Assert.AreEqual("trust", ((DslCall)rel.Target).Member);
            var call = DslParser.ParseEffect("addMemory(learner, 'WishGranted', mentor)");
            Assert.AreEqual(DslEffectOp.Call, call.Op);
            Assert.AreEqual(3, call.Call.Args.Count);
            Assert.AreEqual(-3.0, ((DslLiteral)DslParser.ParseEffect("learner.stress += -3").Value).Number);
        }

        [TestCase("learner.mood 15")]
        [TestCase("learner.mood += 5 (5w)")]
        [TestCase("relation(learner, mentor) += 5")]
        [TestCase("learner.loyalty += 5 extra")]
        [TestCase("learner.loyalty")]
        [TestCase("")]
        public void BadEffectsDoNotParse(string src)
        {
            Assert.Throws<DslParseException>(() => DslParser.ParseEffect(src));
        }

        [Test]
        public void ConditionsStillRejectSingleEquals()
        {
            Assert.Throws<DslParseException>(() => DslParser.Parse("self.job = 'smith'"));
            Assert.IsNotNull(DslParser.Parse("self.job == 'smith'"));
        }

        // ---------- 어휘 검사 ----------

        [Test]
        public void SpecExampleEffectsPassTheCheck()
        {
            foreach (var src in new[]
            {
                "learner.skill.craft.interest = 'interest'", "learner.job = 'smith'", "learner.mood += 15 (5d)",
                "learner.loyalty += 5", "addMemory(learner, 'WishGranted')", "learner.mood -= 5 (3d)", "addMemory(learner, 'WishDenied', mentor)",
                "learner.stress -= 10", "learner.need.social += 20", "relation(learner, mentor).affinity += 10",
                "fortress.treasury -= 30", "fortress.food += 12", "addTrait(learner, 'overcomer')", "removeTrait(learner, 'coward')",
            })
                CollectionAssert.IsEmpty(Check(src), src);
        }

        [TestCase("stranger.loyalty += 5", "배역")]
        [TestCase("learner.mood += 5", "기간")]
        [TestCase("learner.mood = 5 (1d)", "+=")]
        [TestCase("learner.stress += 5 (1d)", "기간은")]
        [TestCase("learner.job = 'pirate'", "직무")]
        [TestCase("learner.job += 1", "=로만")]
        [TestCase("learner.skill.craft.interest = 'obsessed'", "관심도")]
        [TestCase("learner.skill.dancing.interest = 'interest'", "기술")]
        [TestCase("learner.need.thirst += 5", "욕구")]
        [TestCase("relation(learner, mentor).affinity = 5", "+=")]
        [TestCase("relation(learner, ghost).affinity += 5", "배역")]
        [TestCase("fortress.treasury = 100", "+=")]
        [TestCase("learner.loyalty += 'many'", "숫자")]
        [TestCase("learner.loyalty += learner.stress", "리터럴")]
        [TestCase("learner.wallet += 5", "바꿀 수 없는")]
        [TestCase("addMemory(learner, 'Dreamed')", "기억")]
        [TestCase("addTrait(learner, 'wizard')", "특성")]
        [TestCase("startStorylet('x')", "효과 함수")]
        public void CheckCatchesProblems(string src, string expect)
        {
            var problems = Check(src);
            Assert.IsNotEmpty(problems, src);
            StringAssert.Contains(expect, string.Join(" / ", problems), src);
        }

        // ---------- 실행 ----------

        static (World w, EffectScope scope, Character learner, Character mentor) Scope()
        {
            var w = NewRun.Create(_data, 71UL, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            var fact = w.Log.Record(w.Clock.Tick, LogType.Storylet, "test_story", 3, new[] { cs[0].Id, cs[1].Id });
            var roles = new Dictionary<string, Character> { ["learner"] = cs[0], ["mentor"] = cs[1] };
            return (w, new EffectScope(w, _data, roles, fact.Id, "test_story"), cs[0], cs[1]);
        }

        static void Apply(EffectScope s, string src) => DslEffects.Apply(DslParser.ParseEffect(src), s);

        [Test]
        public void ScopeNeedsCause()
        {
            var w = NewRun.Create(_data, 71UL, "first_winter", RunPhase.Life);
            Assert.Throws<System.ArgumentException>(() => new EffectScope(w, _data, new Dictionary<string, Character>(), default, "x"));
        }

        [Test]
        public void TrackedValuesUseLedgerWithCause()
        {
            var (w, s, learner, mentor) = Scope();
            float loyalty = learner.Loyalty, stress = learner.Stress;
            Apply(s, "learner.loyalty += 5");
            Apply(s, "learner.stress = 40");
            Assert.AreEqual(System.Math.Min(100f, loyalty + 5f), learner.Loyalty, 1e-3);
            Assert.AreEqual(40f, learner.Stress, 1e-3, "=는 지금 값과의 차이");
            Assert.IsTrue(learner.LoyaltyTrack.Ledger.Items.Any(x => x.Entry == s.Cause));
            float aff = w.Relations.Get(learner.Id, mentor.Id).Affinity.Value;
            Apply(s, "relation(learner, mentor).affinity -= 7");
            Assert.AreEqual(aff - 7f, w.Relations.Get(learner.Id, mentor.Id).Affinity.Value, 1e-3);
            Assert.IsTrue(w.Relations.Get(learner.Id, mentor.Id).Affinity.Ledger.Items.Any(x => x.Entry == s.Cause));
        }

        [Test]
        public void MoodBecomesTimedFactorFromSource()
        {
            var (w, s, learner, _) = Scope();
            Apply(s, "learner.mood += 15 (5d)");
            var f = learner.MoodFactors.Items.Single(x => x.DefId == "event.test_story");
            Assert.AreEqual(15, f.Value);
            Assert.AreEqual(w.Clock.Tick + 5 * SimClock.MinutesPerDay, f.ExpiresAt);
            Assert.AreEqual(s.Cause, f.Source);
            Apply(s, "learner.mood -= 20 (1d)");
            Assert.AreEqual(1, learner.MoodFactors.Items.Count(x => x.DefId == "event.test_story"), "같은 출처는 겹치지 않는다 (3.9)");
        }

        [Test]
        public void JobInterestNeedsAndFortress()
        {
            var (w, s, learner, _) = Scope();
            string job = _data.Jobs.First(j => j.Id != learner.JobId && j.Workplace != null).Id;
            Apply(s, $"learner.job = '{job}'");
            Assert.AreEqual(job, learner.JobId);
            Assert.AreEqual(w.Clock.Tick, learner.JobChangedTick);

            Apply(s, "learner.skill.craft.interest = 'passion'");
            Assert.AreEqual(InterestLevel.Passion, learner.Skill("craft").Interest);

            // 기술 자리 job = 지금 직무 기술 (05 5.7, 2026-11-30): 직무 ID로 분기하지 않는다
            string jobSkill = _data.Job(learner.JobId).Skill;
            Apply(s, "learner.skill.job.interest = 'interest'");
            Assert.AreEqual(InterestLevel.Interest, learner.Skill(jobSkill).Interest);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(System.IO.File.ReadAllText(System.IO.Path.Combine(UnityEngine.Application.streamingAssetsPath, "Data", "storylets", "w6.json")), @"\.job == '(?!none)"),
                "스토리렛이 직무 ID로 분기하지 않는다 (CLAUDE.md 규칙 12)");

            Apply(s, "learner.need.social = 150");
            Assert.AreEqual(Character.NeedMax, learner.Need(NeedIds.Social), "0~100으로 자른다");

            var eco = w.Economy;
            int treasury = eco.Treasury.Balance;
            Apply(s, "fortress.treasury += 40");
            Apply(s, "fortress.treasury -= 15");
            Assert.AreEqual(treasury + 25, eco.Treasury.Balance);
            Assert.AreEqual(25f, eco.Treasury.Ledger.Items.Single(x => x.Entry == s.Cause).Delta, 1e-3, "금고 장부: 같은 원인은 한 항목으로 합친다 (12.6)");
            eco.Stockpile.Food = 5;
            Apply(s, "fortress.food -= 20");
            Assert.AreEqual(0, eco.Stockpile.Food, "0 아래로 내려가지 않는다");
        }

        [Test]
        public void MemoriesAndTraits()
        {
            var (w, s, learner, mentor) = Scope();
            Apply(s, "addMemory(learner, 'WishGranted', mentor)");
            var m = learner.Memories.Items.Single(x => x.Type == "WishGranted");
            Assert.AreEqual(mentor.Id, m.Subject);
            Assert.AreEqual(s.Cause, m.CauseEntry);

            Apply(s, "addTrait(learner, 'overcomer')");
            Apply(s, "addTrait(learner, 'overcomer')");
            Assert.AreEqual(1, learner.Traits.Count(t => t == "overcomer"), "같은 특성은 한 번만");
            Apply(s, "removeTrait(learner, 'overcomer')");
            Assert.IsFalse(learner.HasTrait("overcomer"));
        }

        [Test]
        public void EffectsApplyInOrder()
        {
            var (_, s, learner, _) = Scope();
            var list = new[] { "learner.stress = 10", "learner.stress += 5", "learner.stress -= 2" }.Select(DslParser.ParseEffect).ToList();
            DslEffects.ApplyAll(list, s);
            Assert.AreEqual(13f, learner.Stress, 1e-3, "위에서부터 순서대로");
        }
    }
}
