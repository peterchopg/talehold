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
        public void Validator_WhyCodeLabels_MatchLabelsSimProduces()
        {
            // 검증기의 코드 라벨 목록(Talehold.Data는 Sim 상수를 볼 수 없어 문자열로 둔다)이 Sim이 실제로 만드는 라벨과 어긋나지 않는지 본다.
            // 늘 음수인 거리 요인과, 점수 요인이 아닌 원인 라벨(season·previous)은 필수가 아니다.
            var notFactor = new HashSet<string> { "farm.cause.distance", "haul.cause.distance", "farm.cause.season", "farm.cause.previous" };
            var produced = new SortedSet<string>(System.StringComparer.Ordinal)
            {
                Talehold.Sim.AI.Grievance.Misfit, Talehold.Sim.AI.Grievance.Uprooted, Talehold.Sim.AI.Grievance.Overwork, "ai.order", "ai.momentum",
            };
            var literal = new System.Text.RegularExpressions.Regex("\"((?:farm|haul)\\.cause\\.[A-Za-z]+)\"");
            foreach (var file in Directory.GetFiles(Path.Combine(Application.dataPath, "Talehold", "Sim"), "*.cs", SearchOption.AllDirectories))
                foreach (System.Text.RegularExpressions.Match m in literal.Matches(File.ReadAllText(file)))
                    if (!notFactor.Contains(m.Groups[1].Value)) produced.Add(m.Groups[1].Value);
            CollectionAssert.AreEquivalent(produced, Validator.WhyCodeLabels,
                "Sim이 만드는 생활 요인 라벨과 Validator.WhyCodeLabels를 맞춘다: " + string.Join(" ", produced));
        }

        [Test]
        public void WhyStrings_FactorsWithOneActionMeaning_StayWithThatAction()
        {
            // why.json의 이 세 요인 문구는 한 행동의 뜻으로 쓰였다("치료 솜씨가 좋아서", "수치를 씻고 싶어서", "미운 상대라").
            // 다른 행동이나 다른 인자가 이 요인을 쓰기 시작하면, 일반 키를 넓은 말로 바꾸고 why.{요인}@{행동}.* 키를 더한다 (12.10 키 규칙).
            var expected = new[] { "input.self.motive|L14_Practice|shame", "input.self.skill|L10_Treat|healing", "input.target.affinity|X3_Outburst|" };
            var watched = new HashSet<string> { "self.motive", "self.skill", "target.affinity" };
            var actual = _data.Actions
                .SelectMany(a => (a.Considerations ?? new List<ConsiderationDef>()).Where(c => watched.Contains(c.Input)).Select(c => "input." + c.Input + "|" + a.Id + "|" + c.Arg))
                .OrderBy(x => x, System.StringComparer.Ordinal).ToList();
            CollectionAssert.AreEqual(expected, actual, "이 요인을 쓰는 행동이 바뀌었다. why.json의 문구를 행동별로 가른다");
        }

        [Test]
        public void WhyStrings_SituationKeys_PresentAndMatchSim()
        {
            // 12.10 상황 표: 코드가 만드는 why.situation.* 키가 모두 있고(검증기 필수 키), 결정 밖의 일 갈래 이름과 어긋나지 않는다
            var required = Validator.WhyRequiredKeys(_data).ToList();
            foreach (var key in Validator.WhySituationKeys)
            {
                CollectionAssert.Contains(required, key, "검증기 필수 키");
                Assert.IsTrue(_data.Strings.Has(key), key);
                StringAssert.DoesNotContain("‹", _data.Strings.Get(key, "브론", "잔을 든다"), key);
            }
            var outside = System.Enum.GetNames(typeof(Talehold.Sim.AI.OutsideWork)).Where(n => n != nameof(Talehold.Sim.AI.OutsideWork.None)).Select(n => "why.situation." + n);
            CollectionAssert.IsSubsetOf(outside.ToList(), Validator.WhySituationKeys.ToList(), "OutsideWork 갈래마다 문구 키");
            Assert.AreEqual("브론의 말을 듣고 있다.", _data.Strings.Get("why.situation.Listening", "브론"));
            Assert.AreEqual("이안과 이야기를 나누고 있다.", _data.Strings.Get("why.situation.Talking", "이안"), "조사 (07 7.12)");
            Assert.AreEqual("까닭은 아직 알 수 없다.", _data.Strings.Get("why.frame.unknown"));
            // 장면 행동 서술(필수는 아니다)도 빠진 키 없이 이어진다
            foreach (var a in _data.Actions.Where(x => x.Category == ActionCategories.Scene))
                StringAssert.DoesNotContain("‹", _data.Strings.Get("why.situation.scene.bare", "", _data.Strings.Get("why.act." + a.Id + ".do", "브론", "광장")), a.Id);
        }

        [Test]
        public void WhySentence_WanderRunnerUp_NoTornClause()
        {
            // 12.10 망설임: 어슬렁거리기는 기본 행동이라 .want를 두지 않는다. 2위로 와도 망설임 문장이 붙지 않는다.
            Assert.IsFalse(_data.Strings.Has("why.act.L11_Wander.want"));
            var hunger = new Talehold.Sim.AI.ScoreFactor(Talehold.Sim.AI.FactorKind.Consideration, "input.self.need.hunger", 12f, "hunger");
            var chosen = new Talehold.Sim.AI.ActionScore("L3_Eat", null, 50f, new[] { hunger });
            var trace = new Talehold.Sim.AI.DecisionTrace(10, new CharacterId(1), chosen, new Talehold.Sim.AI.ActionScore("L11_Wander", null, 49f, new Talehold.Sim.AI.ScoreFactor[0]));
            var ctx = new Talehold.View.Info.WhyContext { Trace = trace, ActionId = "L3_Eat", ActionStartTick = 5, PlaceName = "식당" };
            var r = Talehold.View.Info.WhySentence.Build(ctx, _data.Strings, Talehold.View.Info.WhyNumbers.From(_data));
            Assert.IsNull(r.Also, r.Text);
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

        /// <summary>성주의 하루 띠와 손님 고르기판의 문구 (07 7.17, strings/ko/lord_view.json). 빠지면 화면에 ‹키›가 뜬다.</summary>
        [Test]
        public void LordViewStrings_RequiredKeys_Present()
        {
            var keys = new List<string>
            {
                "hud.lord.attention", "hud.lord.attention.tip", "hud.lord.occasions", "hud.lord.none",
                "hud.lord.when.today", "hud.lord.when.tomorrow", "hud.lord.when.day", "hud.lord.status.Pending",
                "hud.lord.entry", "hud.lord.entry.tip", "hud.lord.table", "hud.lord.table.tip", "hud.lord.table.not_now",
                "hud.lord.table.booked.today", "hud.lord.table.booked.tomorrow", "hud.lord.table.next",
                "lord.pick.title", "lord.pick.close", "lord.pick.guide", "lord.pick.full", "lord.pick.dropped", "lord.pick.rejected",
                "lord.pick.facts", "lord.pick.expect", "lord.pick.label.who", "lord.pick.label.when", "lord.pick.label.cost",
                "lord.pick.label.pairs", "lord.pick.who.none", "lord.pick.cost.sep", "lord.pick.unknown",
                "lord.pick.cost.attention", "lord.pick.cost.food", "lord.pick.cost.food.buy",
                "lord.pick.pair.same", "lord.pick.pair.diff", "lord.pick.pair.strangers",
                "lord.pick.expect.quarrel", "lord.pick.expect.away", "lord.pick.expect.open", "lord.pick.submit",
                "relation.label.none", Talehold.Sim.Lord.OccasionWhy.DailyLimit,
                // 부름 판과 [부르기] (07 7.17 부름 판)
                "hud.lord.entry.now", "hud.lord.entry.now.tip", "hud.lord.summon", "hud.lord.summon.tip", "hud.lord.summon.next",
                "lord.aud.title", "lord.aud.guide", "lord.aud.guide.cite", "lord.aud.rejected", "lord.aud.gone",
                "lord.aud.cites", "lord.aud.cites.none", "lord.aud.cites.more", "lord.aud.option.hint", "lord.aud.option.hint.silver",
                "lord.aud.label.who", "lord.aud.label.basis", "lord.aud.label.cost", "lord.aud.label.when",
                "lord.aud.who", "lord.aud.basis", "lord.aud.basis.none", "lord.aud.basis.missing", "lord.aud.cost", "lord.aud.cost.silver",
                "lord.aud.when.now", "lord.aud.when.back", "lord.aud.expect.repeat", "lord.aud.expect.open", "lord.aud.submit",
                "lord.aud.err.no_cite", "info.time", "info.forgotten",
            };
            // 부름 종류의 갈래 이름·상태 낱말·결과 문구 (24.13 문자열)
            var summon = _data.Occasions.Find(o => o.Id == _data.Balance.Hud.Lord.Summon);
            Assert.IsNotNull(summon, "hud.lord.summon은 있는 자리 종류");
            foreach (var o in summon.Options) keys.Add(summon.LabelKey + "." + o.Id);
            foreach (var st in new[] { "Booked", "Gathering", "Held", "Done" }) keys.Add("hud.lord.status." + summon.Id + "." + st);
            keys.AddRange(new[] { "log.command.HoldOccasion." + summon.Id, "log.occasion." + summon.Id + ".held", "log.occasion.Concern",
                "mood.event.occasion." + summon.Id, "why.situation.occasion." + summon.Id, "why.situation.occasion." + summon.Id + ".go", _data.Actions.Find(a => a.Id == summon.Gather.Action)?.LabelKey });
            foreach (var o in summon.Options) keys.Add("mood.event.occasion." + summon.Id + "." + o.Id);
            foreach (var st in System.Enum.GetValues(typeof(Talehold.Sim.Lord.OccasionStatus)).Cast<Talehold.Sim.Lord.OccasionStatus>())
                if (st != Talehold.Sim.Lord.OccasionStatus.Cancelled) keys.Add("hud.lord.status." + st); // 접힌 자리는 띠에 없다
            keys.AddRange(Talehold.Sim.Lord.OccasionWhy.All);
            keys.AddRange(_data.Balance.Relations.Labels.Select(l => "relation.label." + l.Id));
            var missing = keys.Where(k => !_data.Strings.Has(k)).ToList();
            Assert.IsEmpty(missing, "빠진 키: " + string.Join(", ", missing));
            foreach (var k in keys)
                CollectionAssert.IsEmpty(Strings.Check(_data.Strings.Raw(k)), k);
            Assert.IsNotNull(_data.Occasions.Find(o => o.Id == _data.Balance.Hud.Lord.Occasion), "hud.lord.occasion은 있는 자리 종류");
        }
    }
}
