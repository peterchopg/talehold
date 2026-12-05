using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Data.Text;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;

namespace Talehold.Tests
{
    public class StringsTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [TestCase("가론", "이/가", "이")]
        [TestCase("리엘", "이/가", "이")]
        [TestCase("브루", "이/가", "가")]
        [TestCase("가론", "을/를", "을")]
        [TestCase("브루", "을/를", "를")]
        [TestCase("가론", "은/는", "은")]
        [TestCase("브루", "은/는", "는")]
        [TestCase("가론", "와/과", "과")]
        [TestCase("브루", "와/과", "와")]
        [TestCase("리엘", "으로/로", "로")]
        [TestCase("가론", "으로/로", "으로")]
        [TestCase("브루", "으로/로", "로")]
        [TestCase("가론", "아/야", "아")]
        [TestCase("브루", "이에요/예요", "예요")]
        [TestCase("3", "이/가", "이")]
        [TestCase("2", "이/가", "가")]
        [TestCase("7", "으로/로", "로")]
        [TestCase("Bob", "이/가", "이(가)")]
        public void Josa_PicksByFinalConsonant(string word, string pair, string expected)
        {
            Assert.AreEqual(expected, Josa.Pick(word, pair));
        }

        [Test]
        public void Format_IndexesAndJosa()
        {
            Assert.AreEqual("가론과 브루가 잡담을 나눴다.", Strings.Format("{0:와/과} {1:이/가} 잡담을 나눴다.", new[] { "가론", "브루" }));
            Assert.AreEqual("은화 12닢, 없는 자리: ", Strings.Format("은화 {0}닢, 없는 자리: {3}", new[] { "12" }));
            Assert.AreEqual("{이름} 그대로", Strings.Format("{이름} 그대로", new string[0]), "자리표시자가 아니면 그대로");
        }

        [Test]
        public void MissingKeyShowsKey()
        {
            Assert.AreEqual("‹nope.key›", _data.Strings.Get("nope.key"));
        }

        [Test]
        public void Check_FindsBadPlaceholders()
        {
            Assert.IsEmpty(Strings.Check("{0:은/는} {1}"));
            Assert.IsNotEmpty(Strings.Check("{0:은/가}"), "없는 조사 쌍");
            Assert.IsNotEmpty(Strings.Check("{x}"));
            Assert.IsNotEmpty(Strings.Check("열린 {0"));
        }

        [Test]
        public void Validator_RequiresKeysFromDataIds()
        {
            var table = _data.Languages[GameData.DefaultLanguage].Keys.ToDictionary(k => k, k => _data.Strings.Raw(k));
            table.Remove("log.interaction.chat.fail");
            table.Remove("log.relation.friend");
            table["log.bad"] = "{0:은/가}";
            var data = new GameData
            {
                Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                Races = _data.Races, Interactions = _data.Interactions, Actions = _data.Actions,
                Languages = new Dictionary<string, Strings> { [GameData.DefaultLanguage] = new Strings(table) },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors.Where(e => e.ToString().StartsWith("strings")));
            StringAssert.Contains("log.interaction.chat.fail", all);
            StringAssert.Contains("log.relation.friend", all);
            StringAssert.Contains("log.bad", all);
            CollectionAssert.Contains(Validator.RequiredStringKeys(_data).ToList(), "log.threshold.Stress70");
        }

        [Test]
        public void Validator_LifeFactorWithoutWhyKey_ReportsError()
        {
            // 이유 문장의 필수 키 (12.10, 12.13 단계 9): 생활 행동 서술과 생활 요인의 이유 연결형
            var required = Validator.WhyRequiredKeys(_data).ToList();
            foreach (var key in new[] { "why.act.L3_Eat.go", "why.act.L3_Eat.do", "why.input.self.need.hunger.pro", "why.ai.order.pro", "why.grievance.misfit.pro", "why.trait.lazy.pro" })
                CollectionAssert.Contains(required, key, key);
            Assert.IsFalse(required.Any(k => k.StartsWith("why.act.B")), "전투 행동 키는 필수가 아니다 (11 Q92)");
            Assert.IsFalse(required.Any(k => k.StartsWith("why.act.S")), "장면 행동 키는 필수가 아니다");
            Assert.IsFalse(required.Any(k => k.EndsWith(".con") || k.EndsWith(".also")), "양보·덧붙임 문구는 선택이다");

            var table = _data.Languages[GameData.DefaultLanguage].Keys.ToDictionary(k => k, k => _data.Strings.Raw(k));
            table.Remove("why.act.L3_Eat.do");
            table.Remove("why.input.self.need.hunger.pro");
            table.Remove("why.input.self.fatigue.con"); // 선택 키는 빠져도 오류가 아니다
            var data = new GameData
            {
                Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                Races = _data.Races, Interactions = _data.Interactions, Actions = _data.Actions, Motives = _data.Motives,
                Languages = new Dictionary<string, Strings> { [GameData.DefaultLanguage] = new Strings(table) },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            var why = errors.Select(e => e.ToString()).Where(e => e.StartsWith("strings") && e.Contains("'why.")).ToList();
            Assert.AreEqual(2, why.Count, string.Join("\n", why));
            StringAssert.Contains("why.act.L3_Eat.do", why[0] + why[1]);
            StringAssert.Contains("why.input.self.need.hunger.pro", why[0] + why[1]);
        }

        [Test]
        public void Run_EveryRecordedFactHasText()
        {
            var world = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Life);
            var missing = new SortedSet<string>();
            int seen = 0;
            world.Events.Subscribe(batch =>
            {
                foreach (var e in batch.OfType<FactRecorded>().Select(f => f.Entry))
                {
                    if (e.TextKey == null) continue;
                    seen++;
                    if (!_data.Strings.Has(e.TextKey)) missing.Add(e.TextKey);
                }
            });
            world.Enqueue(new Talehold.Sim.Economy.AssignJobCommand(world.Characters.All.First().Id, _data.Jobs.First(j => j.Workplace != null).Id));
            for (int i = 0; i < 20 * SimClock.MinutesPerDay; i++) world.Tick();
            Assert.Greater(seen, 50);
            Assert.IsEmpty(missing, "문구가 없는 키: " + string.Join(", ", missing));

            foreach (var err in new[] { "err.no_character", "err.same_job", "err.job_full", "err.unknown_facility", "err.facility_built", "err.facility_missing", "err.max_level", "err.demand_only", "err.under_construction", "err.requires", "err.no_silver", "err.no_material", "err.unknown_command", "err.unknown_job", "err.unreachable", "err.wrong_phase", "err.no_command_points" })
                Assert.IsTrue(_data.Strings.Has(err), err);
        }
    }
}
