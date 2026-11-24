using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.Sim.Social;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class LineTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        /// <summary>시험용 대사 표만 바꾼 데이터 (검증기를 거쳐 조건을 파싱).</summary>
        static GameData WithLines(params LineSetDef[] sets)
        {
            var data = new GameData
            {
                Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                Races = _data.Races, Interactions = _data.Interactions, LineSets = sets.ToList(),
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            var lineErrors = errors.Where(e => e.ToString().StartsWith("lines")).ToList();
            Assert.IsEmpty(lineErrors, string.Join("\n", lineErrors));
            return data;
        }

        static LineSetDef Set(string id, string key, string[] conditions, params string[] lines) =>
            new LineSetDef { Id = id, Key = key, Conditions = conditions.ToList(), Lines = lines.ToList() };

        static (World w, Character a, Character b) Pair(string raceA = "human", string raceB = "human")
        {
            var w = new World(1UL, 8 * SimClock.MinutesPerHour, RunPhase.Life, _data.Balance.Log);
            var a = new Character(w.Ids.NextCharacter(), "t", "A", raceA, "adult", _data.Balance.Log);
            var b = new Character(w.Ids.NextCharacter(), "t", "B", raceB, "adult", _data.Balance.Log);
            w.Characters.Add(a);
            w.Characters.Add(b);
            new RelationSystem(_data).CreateFirstImpressions(w);
            foreach (var r in w.Relations.All) r.Affinity.SetInitial(0f);
            return (w, a, b);
        }

        [Test]
        public void MostSpecificMatchingSetWins()
        {
            var data = WithLines(
                Set("generic", "insult", new string[0], "g0", "g1"),
                Set("elf_orc", "insult", new[] { "speaker.race == 'elf'", "target.race == 'orc'" }, "eo0"),
                Set("elf", "insult", new[] { "speaker.race == 'elf'" }, "e0"));
            var sel = new LineSelector(data);

            var (w, elf, orc) = Pair("elf", "orc");
            Assert.AreEqual("elf_orc.0", sel.Pick(w, elf, orc, "insult"), "조건 2개 항목이 먼저");
            Assert.AreEqual("elf.0", sel.Pick(w, elf, orc, "insult"), "쓴 줄은 빼고, 조건 수가 그다음인 항목으로");
            StringAssert.StartsWith("generic.", sel.Pick(w, elf, orc, "insult"));

            var (w2, human, human2) = Pair();
            StringAssert.StartsWith("generic.", sel.Pick(w2, human, human2, "insult"), "조건이 안 맞으면 일반 항목");
        }

        [Test]
        public void NoRepeatWithinWindowThenIconOnly()
        {
            var sel = new LineSelector(WithLines(Set("only", "chat", new string[0], "x", "y")));
            var (w, a, b) = Pair();
            var first = sel.Pick(w, a, b, "chat");
            var second = sel.Pick(w, a, b, "chat");
            Assert.AreNotEqual(first, second, "1일 안에 같은 줄 금지");
            Assert.IsNull(sel.Pick(w, a, b, "chat"), "후보가 없으면 아이콘만");
            Assert.IsNotNull(sel.Pick(w, b, a, "chat"), "다른 화자는 따로 센다");
            Assert.IsNull(sel.Pick(w, a, b, "brawl"), "항목이 없는 key");

            long window = (long)(_data.Balance.Lines.RepeatWindowHours * SimClock.MinutesPerHour);
            for (long i = 0; i < window; i++) w.Clock.Advance();
            Assert.IsNotNull(sel.Pick(w, a, b, "chat"), "창이 지나면 다시 쓸 수 있다");
        }

        [Test]
        public void ConditionsSeeTraitsAndRelations()
        {
            var data = WithLines(
                Set("base", "chat", new string[0], "b"),
                Set("friend", "chat", new[] { "relation(speaker, target).affinity >= 40" }, "f"),
                Set("sharp", "chat", new[] { "has(speaker, 'sharp_tongue')" }, "s"));
            var sel = new LineSelector(data);
            var (w, a, b) = Pair();
            Assert.AreEqual("base.0", sel.Pick(w, a, b, "chat"));
            var fact = w.Log.Record(0, LogType.Interaction, "seed", 1, null);
            w.Relations.Get(a.Id, b.Id).AddAffinity(fact.Id, 50f, 0);
            Assert.AreEqual("friend.0", sel.Pick(w, a, b, "chat"), "화자→대상 호감");
            b.Traits.Add("sharp_tongue");
            Assert.AreEqual("sharp.0", sel.Pick(w, b, a, "chat"), "화자의 특성 (b→a 호감은 0)");
        }

        [Test]
        public void InteractionFactCarriesLineFromRealTable()
        {
            var (w, a, b) = Pair();
            var sys = new InteractionSystem(_data);
            var ok = sys.ApplyOutcome(w, a, b, _data.Interaction("chat"), success: true);
            var fail = sys.ApplyOutcome(w, a, b, _data.Interaction("chat"), success: false);
            StringAssert.StartsWith("chat_", ok.LineId);
            Assert.IsNotNull(_data.LineText(ok.LineId), "줄 ID로 문장을 찾는다");
            StringAssert.StartsWith("chat_fail.", fail.LineId, "실패는 ID.fail 항목");
        }

        [Test]
        public void Apology_UsesTheActualOffenseAndTheSpeakersTone()
        {
            var (world, speaker, target) = Pair();
            speaker.Traits.Add("kind");
            var sys = new InteractionSystem(_data);
            var offense = sys.ApplyOutcome(world, speaker, target, _data.Interaction("insult"), true);
            var apology = sys.ApplyOutcome(world, speaker, target, _data.Interaction("apologize"), true, offense.Id);
            StringAssert.StartsWith("apologize_topic_kind.", apology.LineId);
            StringAssert.StartsWith("심한 말을 한 건", _data.LineText(apology.LineId, apology.LineTopicTextKey));

            speaker.Traits.Clear();
            speaker.Traits.Add("proud");
            var argument = sys.ApplyOutcome(world, speaker, target, _data.Interaction("argue"), false);
            var second = sys.ApplyOutcome(world, speaker, target, _data.Interaction("apologize"), true, argument.Id);
            StringAssert.StartsWith("apologize_topic_proud.", second.LineId);
            StringAssert.StartsWith("큰소리 낸 건", _data.LineText(second.LineId, second.LineTopicTextKey));
        }

        [Test]
        public void RepeatedTopicLineFallsBackToAnUnusedGenericLine()
        {
            var topic = Set("topic", "apologize", new string[0], "{화제} 미안해.");
            topic.RequiresTopic = true;
            var select = new LineSelector(WithLines(
                topic, Set("base", "apologize", new string[0], "사과할게.")));
            var (world, speaker, target) = Pair();
            Assert.AreEqual("topic.0", select.Pick(world, speaker, target, "apologize", hasTopic: true));
            Assert.AreEqual("base.0", select.Pick(world, speaker, target, "apologize", hasTopic: true));
            Assert.IsNull(select.Pick(world, speaker, target, "apologize", hasTopic: true));
        }

        [Test]
        public void Apology_FallsBackWithoutASharedOffenseAndKeepsTheRespondent()
        {
            var (world, speaker, target) = Pair();
            var other = new Character(world.Ids.NextCharacter(), "t", "C", "human", "adult", _data.Balance.Log);
            world.Characters.Add(other);
            var sys = new InteractionSystem(_data);
            var unrelated = sys.ApplyOutcome(world, speaker, other, _data.Interaction("insult"), true);
            var apology = sys.ApplyOutcome(world, speaker, target, _data.Interaction("apologize"), true, unrelated.Id);
            Assert.IsNull(apology.LineTopicTextKey);
            StringAssert.StartsWith("apologize_basic.", apology.LineId);
            var offense = sys.ApplyOutcome(world, speaker, target, _data.Interaction("insult"), true);
            var refused = sys.ApplyOutcome(world, speaker, target, _data.Interaction("apologize"), false, offense.Id);
            StringAssert.StartsWith("apologize_fail.", refused.LineId);
            Assert.AreEqual(world.Clock.Tick, world.Lines.LastUsed(target.Id, refused.LineId));
            Assert.AreEqual(long.MinValue, world.Lines.LastUsed(speaker.Id, refused.LineId));
        }

        [Test]
        public void Run_LinesAreDeterministicAndPruned()
        {
            var world = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
            var facts = new List<LogEntry>();
            world.Events.Subscribe(batch => facts.AddRange(batch.OfType<FactRecorded>().Select(f => f.Entry)));
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) world.Tick();
            var said = facts.Where(f => f.Type == LogType.Interaction && f.LineId != null).ToList();
            Assert.Greater(said.Count, 0, "상호작용에 대사가 붙는다");

            long window = (long)(_data.Balance.Lines.RepeatWindowHours * SimClock.MinutesPerHour);
            long lastPrune = (world.Clock.Tick / SimClock.MinutesPerDay) * SimClock.MinutesPerDay;
            Assert.IsTrue(world.Lines.All.All(kv => kv.Value >= lastPrune - window), "00:00에 창 밖 기록을 지운다");

            var again = NewRun.Create(_data, 5UL, "first_winter", RunPhase.Life);
            for (int i = 0; i < 3 * SimClock.MinutesPerDay; i++) again.Tick();
            Assert.AreEqual(StateHasher.HashText(world), StateHasher.HashText(again));
        }

        [Test]
        public void Validator_CatchesBadLines()
        {
            var data = new GameData
            {
                Balance = _data.Balance, Traits = _data.Traits, MoodFactors = _data.MoodFactors, Skills = _data.Skills,
                Races = _data.Races, Interactions = _data.Interactions,
                LineSets = new List<LineSetDef>
                {
                    Set("a.b", "chat", new string[0], "x"),
                    Set("dup", "dance", new string[0]),
                    Set("dup", "chat", new[] { "speaker.race == 'goblin'" }, "x"),
                    Set("bad", "chat", new[] { "has(speaker, 'flying')", "speaker.height > 3", "(((" }, "x"),
                },
            };
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            string all = string.Join("\n", errors);
            StringAssert.Contains("'.'", all);
            StringAssert.Contains("dance", all);
            StringAssert.Contains("중복", all);
            StringAssert.Contains("goblin", all);
            StringAssert.Contains("flying", all);
            StringAssert.Contains("height", all);
            StringAssert.Contains("문장이 하나 이상", all);
            Assert.IsNull(data.LineSets[3].ParsedConditions, "틀린 항목은 쓰지 않는다");
        }
    }
}
