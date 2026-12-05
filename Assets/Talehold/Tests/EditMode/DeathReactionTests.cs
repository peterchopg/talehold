using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>
    /// 죽음의 세 갈래에 대한 반응 (05 5.7 "죽음의 세 갈래", 5.11 단계 18, 2026-12-05):
    /// 스토리렛 trigger.facts, 검증기, 애도·장례·슬픔·걱정→슬픔.
    /// 스토리렛·동기는 인라인 JSON 정의로 바꿔 끼워 본다. 실제 데이터가 셋을 다 읽는지는 DataLoaderTests 하나가 본다.
    /// </summary>
    public class DeathReactionTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static IEnumerable<LogEntry> Facts(World w, string subType) =>
            w.Log.Permanent.Concat(w.Log.Volatile).Where(e => e.SubType == subType).OrderBy(e => e.Id.Value);

        // ---------- 인라인 정의 ----------

        /// <summary>애도: 실제 mourning과 같은 꼴(세 죽음 모두).</summary>
        const string MourningJson = @"[{
            ""id"": ""t_mourning"", ""category"": ""personal"",
            ""trigger"": { ""type"": ""onFact"", ""facts"": [ ""Death"", ""DiedOfWounds"", ""ScoutMissing"" ] },
            ""roles"": [ { ""name"": ""mourner"", ""filter"": ""memory(self, 'FriendDied', fact.actor)"" } ],
            ""effects"": [ ""mourner.stress += 5"" ], ""log"": { ""importance"": 3 } }]";

        /// <summary>장례: 실제 funeral과 같은 꼴(정찰 실종은 뺀다). 말하는 사람은 충성 60 이상으로 시험에서 정한다.</summary>
        const string FuneralJson = @"[{
            ""id"": ""t_funeral"", ""category"": ""social"",
            ""trigger"": { ""type"": ""onFact"", ""facts"": [ ""Death"", ""DiedOfWounds"" ] },
            ""roles"": [
              { ""name"": ""speaker"", ""filter"": ""self.loyalty >= 60"", ""priority"": ""self.loyalty"" },
              { ""name"": ""mourner"", ""filter"": ""memory(self, 'FriendDied', fact.actor)"" } ],
            ""effects"": [ ""addMemory(mourner, 'Comforted', speaker)"", ""mourner.stress -= 5"" ], ""log"": { ""importance"": 3 } }]";

        /// <summary>슬픔·걱정: 실제 grief·worry와 같은 꼴(세 죽음마다 한 줄). 걱정 계기는 빈사 하나만.</summary>
        const string MotivesJson = @"[
          { ""id"": ""worry"", ""subject"": ""resident"", ""name"": ""걱정"", ""reasonKey"": ""motive.worry.reason"", ""decayPerDay"": 6,
            ""sources"": [ { ""fact"": ""InjuryDying"", ""who"": ""friendsOfActor"", ""subjectOf"": ""actor"", ""intensity"": 70 } ],
            ""resolve"": { ""subjectHealthy"": true, ""subjectStressBelow"": 40 },
            ""escalate"": [ { ""fact"": ""Death"", ""becomes"": ""grief"" }, { ""fact"": ""DiedOfWounds"", ""becomes"": ""grief"" }, { ""fact"": ""ScoutMissing"", ""becomes"": ""grief"" } ] },
          { ""id"": ""grief"", ""subject"": ""resident"", ""name"": ""슬픔"", ""reasonKey"": ""motive.grief.reason"", ""decayPerDay"": 4,
            ""sources"": [
              { ""fact"": ""Death"", ""who"": ""friendsOfActor"", ""subjectOf"": ""actor"", ""intensity"": 60 },
              { ""fact"": ""DiedOfWounds"", ""who"": ""friendsOfActor"", ""subjectOf"": ""actor"", ""intensity"": 60 },
              { ""fact"": ""ScoutMissing"", ""who"": ""friendsOfActor"", ""subjectOf"": ""actor"", ""intensity"": 60 } ] }
        ]";

        /// <summary>인라인 스토리렛을 검증기로 읽어(식 파싱) 그 스토리렛만 있는 데이터로 body를 돌린다.</summary>
        static void WithStorylets(string json, System.Action body)
        {
            var defs = JsonData.Parse<List<StoryletDef>>(json);
            var probe = new GameData
            {
                Balance = _data.Balance, Skills = _data.Skills, Traits = _data.Traits, Memories = _data.Memories, Jobs = _data.Jobs,
                Motives = _data.Motives, Storylets = defs,
            };
            var errors = new List<DataError>();
            Validator.Validate(probe, errors);
            var mine = errors.Select(e => e.ToString()).Where(e => e.Contains("스토리렛")).ToList();
            CollectionAssert.IsEmpty(mine, "인라인 스토리렛이 검증을 통과한다");
            var saved = _data.Storylets;
            _data.Storylets = defs;
            try { body(); }
            finally { _data.Storylets = saved; }
        }

        /// <summary>실제 동기 목록에서 grief·worry만 인라인 정의로 바꿔 body를 돌린다.</summary>
        static void WithMotives(System.Action body)
        {
            var inline = JsonData.Parse<List<MotiveDef>>(MotivesJson).ToDictionary(m => m.Id);
            var saved = _data.Motives;
            _data.Motives = saved.Select(m => inline.TryGetValue(m.Id, out var x) ? x : m).ToList();
            try { body(); }
            finally { _data.Motives = saved; }
        }

        /// <summary>주민 셋(나머지는 자리를 비움). 관계 라벨을 모두 지우고 a → dead만 친구로 둔다.</summary>
        static (World w, Character dead, Character friend, Character other) Village(ulong seed = 91UL)
        {
            var w = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var cs = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            foreach (var c in cs.Skip(3)) c.Status = CharacterStatus.Away;
            foreach (var r in w.Relations.All) r.Label = null;
            w.Relations.Get(cs[1].Id, cs[0].Id).Label = "friend";
            foreach (var c in cs) c.LoyaltyTrack.SetInitial(0f);
            return (w, cs[0], cs[1], cs[2]);
        }

        // ---------- 스토리렛 trigger.facts ----------

        const string AnyJson = @"[{
            ""id"": ""t_any"", ""category"": ""personal"",
            ""trigger"": { ""type"": ""onFact"", ""facts"": [ ""TestA"", ""TestB"" ] },
            ""roles"": [ { ""name"": ""who"", ""filter"": ""self == fact.actor"" } ], ""log"": { ""importance"": 1 } }]";

        [Test]
        public void Storylet_TriggerFacts_FiresOnAnyListed()
        {
            WithStorylets(AnyJson, () =>
            {
                var (w, a, _, _) = Village();
                var first = w.Log.Record(w.Clock.Tick, LogType.Outcome, "TestA", 1, new[] { a.Id });
                w.Tick();
                var second = w.Log.Record(w.Clock.Tick, LogType.Outcome, "TestB", 1, new[] { a.Id });
                w.Tick();
                w.Log.Record(w.Clock.Tick, LogType.Outcome, "TestC", 1, new[] { a.Id });
                w.Tick();
                var fired = Facts(w, "t_any").ToList();
                Assert.AreEqual(2, fired.Count, "목록의 두 사실에 한 번씩, 목록 밖 사실에는 반응하지 않는다");
                Assert.IsTrue(fired[0].Causes.Any(c => c.Entry == first.Id && c.Kind == CauseKind.Trigger));
                Assert.IsTrue(fired[1].Causes.Any(c => c.Entry == second.Id && c.Kind == CauseKind.Trigger));
            });
        }

        [Test]
        public void Storylet_TriggerFacts_FiresOncePerFact()
        {
            // fact와 facts에 겹쳐 적힌 이름은 검증기가 막는다. 그래도 엔진은 사실 하나에 한 스토리렛을 한 번만 깨운다
            WithStorylets(AnyJson, () =>
            {
                var trigger = _data.Storylets[0].Trigger;
                trigger.Fact = "TestA"; // 검증 뒤에 겹치게 만든다 (fact = TestA, facts = TestA·TestB)
                var (w, a, _, _) = Village();
                w.Log.Record(w.Clock.Tick, LogType.Outcome, "TestA", 1, new[] { a.Id });
                w.Tick();
                Assert.AreEqual(1, Facts(w, "t_any").Count(), "사실 하나는 한 스토리렛을 한 번만 깨운다");
            });
        }

        [Test]
        public void Storylet_TriggerFactOnly_StillWorks()
        {
            const string json = @"[{
                ""id"": ""t_one"", ""category"": ""personal"",
                ""trigger"": { ""type"": ""onFact"", ""fact"": ""TestA"" },
                ""roles"": [ { ""name"": ""who"", ""filter"": ""self == fact.actor"" } ], ""log"": { ""importance"": 1 } }]";
            WithStorylets(json, () =>
            {
                var (w, a, _, _) = Village();
                CollectionAssert.AreEqual(new[] { "TestA" }, _data.Storylets[0].Trigger.AllFacts.ToList());
                w.Log.Record(w.Clock.Tick, LogType.Outcome, "TestA", 1, new[] { a.Id });
                w.Tick();
                Assert.AreEqual(1, Facts(w, "t_one").Count(), "fact만 쓴 데이터는 그대로 돈다");
            });
        }

        // ---------- 검증기 ----------

        static string StoryletErrors(StoryletTriggerDef trigger)
        {
            var data = new GameData
            {
                Balance = _data.Balance, Skills = _data.Skills, Traits = _data.Traits, Memories = _data.Memories, Jobs = _data.Jobs,
                Storylets = { new StoryletDef { Id = "v", Trigger = trigger } },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return string.Join("\n", errors.Select(e => e.ToString()).Where(e => e.Contains("스토리렛 v")));
        }

        [Test]
        public void Validator_OnFactWithoutFactOrFacts_Error()
        {
            StringAssert.Contains("trigger.fact나 trigger.facts", StoryletErrors(new StoryletTriggerDef { Type = StoryletTriggers.OnFact }));
            Assert.AreEqual("", StoryletErrors(new StoryletTriggerDef { Type = StoryletTriggers.OnFact, Facts = { "Death" } }), "facts만 있어도 된다");
        }

        [Test]
        public void Validator_TriggerFactsDuplicate_Error()
        {
            StringAssert.Contains("'Death'가 두 번", StoryletErrors(new StoryletTriggerDef { Type = StoryletTriggers.OnFact, Fact = "Death", Facts = { "Death" } }));
            StringAssert.Contains("'Death'가 두 번", StoryletErrors(new StoryletTriggerDef { Type = StoryletTriggers.OnFact, Facts = { "Death", "Death" } }));
            StringAssert.Contains("빈 이름", StoryletErrors(new StoryletTriggerDef { Type = StoryletTriggers.OnFact, Facts = { "Death", "" } }));
        }

        // ---------- 애도·장례 ----------

        [Test]
        public void Mourning_DiedOfWounds_FriendMourns()
        {
            WithStorylets(MourningJson, () =>
            {
                var (w, dead, friend, _) = Village();
                Aftermath.Kill(w, _data, dead, "DiedOfWounds");
                var death = Facts(w, "DiedOfWounds").Single();
                w.Tick();
                var mourning = Facts(w, "t_mourning").Single();
                CollectionAssert.AreEqual(new[] { friend.Id }, mourning.Actors, "고인의 친구가 애도한다");
                Assert.IsTrue(mourning.Causes.Any(c => c.Entry == death.Id && c.Kind == CauseKind.Trigger), "원인 = 그 죽음 사실");
            });
        }

        [Test]
        public void Mourning_ScoutMissing_FriendMourns()
        {
            WithStorylets(MourningJson, () =>
            {
                var (w, dead, friend, _) = Village();
                Aftermath.Kill(w, _data, dead, "ScoutMissing");
                var missing = Facts(w, "ScoutMissing").Single();
                w.Tick();
                var mourning = Facts(w, "t_mourning").Single();
                CollectionAssert.AreEqual(new[] { friend.Id }, mourning.Actors);
                Assert.IsTrue(mourning.Causes.Any(c => c.Entry == missing.Id && c.Kind == CauseKind.Trigger));
            });
        }

        [Test]
        public void Funeral_DiedOfWounds_Held()
        {
            WithStorylets(FuneralJson, () =>
            {
                var (w, dead, friend, other) = Village();
                other.LoyaltyTrack.SetInitial(80f);
                Aftermath.Kill(w, _data, dead, "DiedOfWounds");
                var death = Facts(w, "DiedOfWounds").Single();
                w.Tick();
                var funeral = Facts(w, "t_funeral").Single();
                CollectionAssert.AreEqual(new[] { other.Id, friend.Id }, funeral.Actors, "말하는 사람 → 애도하는 사람");
                Assert.IsTrue(funeral.Causes.Any(c => c.Entry == death.Id && c.Kind == CauseKind.Trigger));
            });
        }

        [Test]
        public void Funeral_ScoutMissing_NotHeld()
        {
            WithStorylets(FuneralJson, () =>
            {
                var (w, dead, friend, other) = Village();
                other.LoyaltyTrack.SetInitial(80f);
                Aftermath.Kill(w, _data, dead, "ScoutMissing");
                w.Tick();
                Assert.IsTrue(friend.Memories.Items.Any(m => m.Type == "FriendDied"), "친구를 잃은 기억은 남는다");
                Assert.IsEmpty(Facts(w, "t_funeral"), "돌아오지 않은 사람은 묻을 수 없다");
            });
        }

        [Test]
        public void Funeral_SameSeedTwice_SameActorsAndFacts()
        {
            WithStorylets(FuneralJson, () =>
            {
                List<string> Run()
                {
                    var (w, dead, _, other) = Village(93UL);
                    other.LoyaltyTrack.SetInitial(80f);
                    Aftermath.Kill(w, _data, dead, "DiedOfWounds");
                    w.Tick();
                    return w.Log.Permanent.Concat(w.Log.Volatile).OrderBy(e => e.Id.Value)
                        .Select(e => $"{e.Id.Value}:{e.SubType}:{string.Join(",", e.Actors.Select(a => a.Value))}:{string.Join(",", e.Causes.Select(c => c.Entry.Value))}")
                        .ToList();
                }
                var first = Run();
                Assert.IsTrue(first.Any(s => s.Contains(":t_funeral:")), "장례가 열린다");
                CollectionAssert.AreEqual(first, Run(), "같은 시드 두 번이 같은 배역·같은 사실·같은 원인");
            });
        }

        // ---------- "죽음 뒤 며칠" (feast_proposal·bonfire의 꼴, 실제 n과 셋이 같은 n인지는 DataLoaderTests가 본다) ----------

        [Test]
        public void DaysSince_EachDeathKind_BlocksUntilNDays()
        {
            const int n = 2;
            const string expr = "daysSince('Death') >= 2 && daysSince('DiedOfWounds') >= 2 && daysSince('ScoutMissing') >= 2";
            var parsed = Talehold.Data.Dsl.DslParser.Parse(expr);
            foreach (var kind in new[] { "Death", "DiedOfWounds", "ScoutMissing" })
            {
                var (w, dead, _, _) = Village();
                var ctx = new Talehold.Sim.Events.StoryletContext(w, _data, new Dictionary<string, Character>());
                bool Open() => Talehold.Sim.Events.Dsl.DslEvaluator.Test(parsed, ctx, null);
                Assert.IsTrue(Open(), $"{kind}: 죽음이 없으면 열려 있다");
                Aftermath.Kill(w, _data, dead, kind);
                Assert.IsFalse(Open(), $"{kind}: 죽은 그날은 막힌다");
                for (long i = 0; i < (long)n * SimClock.MinutesPerDay - 1; i++) w.Clock.Advance();
                Assert.IsFalse(Open(), $"{kind}: {n}일에서 1분 모자라면 아직 막힌다");
                w.Clock.Advance();
                Assert.IsTrue(Open(), $"{kind}: {n}일이 지나면 다시 열린다");
            }
        }

        // ---------- 슬픔·걱정 ----------

        [Test]
        public void Grief_DiedOfWounds_FormsForFriends()
        {
            WithMotives(() =>
            {
                var (w, dead, friend, other) = Village();
                Aftermath.Kill(w, _data, dead, "DiedOfWounds");
                var death = Facts(w, "DiedOfWounds").Single();
                var grief = friend.Motives.Find("grief", dead.Id);
                Assert.IsNotNull(grief, "상처로 죽은 사람의 친구가 슬퍼한다");
                Assert.AreEqual(60f, grief.Intensity, 0.01f, "Death와 같은 강도");
                Assert.AreEqual(death.Id, grief.CauseEntry, "원인 = 그 죽음 사실");
                Assert.IsNull(other.Motives.Find("grief", dead.Id), "친구가 아니면 슬픔이 없다");
            });
        }

        [Test]
        public void Grief_OneDeath_FormsOnce()
        {
            WithMotives(() =>
            {
                foreach (var kind in new[] { "Death", "DiedOfWounds", "ScoutMissing" })
                {
                    var (w, dead, friend, _) = Village();
                    Aftermath.Kill(w, _data, dead, kind);
                    Assert.AreEqual(60f, friend.Motives.Find("grief", dead.Id)?.Intensity ?? 0f, 0.01f, $"{kind}: 한 줄만 맞는다");
                    Assert.AreEqual(1, Facts(w, MotiveSystem.FormedKind).Count(e => e.TextKey == "log.motive.formed.grief"
                        && e.Actors.Count == 2 && e.Actors[0] == friend.Id && e.Actors[1] == dead.Id), $"{kind}: 슬픔 생김 사실은 하나");
                }
            });
        }

        [Test]
        public void Worry_SubjectDiesOfWounds_BecomesGrief()
        {
            WithMotives(() =>
            {
                var (w, dead, friend, _) = Village();
                w.Log.Record(w.Clock.Tick, LogType.StateChange, "InjuryDying", 3, new[] { dead.Id });
                Assert.AreEqual(70f, friend.Motives.Find("worry", dead.Id)?.Intensity ?? 0f, 0.01f, "빈사 친구를 걱정한다");
                Aftermath.Kill(w, _data, dead, "DiedOfWounds");
                Assert.IsNull(friend.Motives.Find("worry", dead.Id), "걱정이 사라지고");
                Assert.AreEqual(70f, friend.Motives.Find("grief", dead.Id)?.Intensity ?? 0f, 0.01f, "슬픔이 걱정의 강도를 잇는다");
            });
        }
    }
}
