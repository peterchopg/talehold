using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    public class CausalityTests
    {
        static GameData _data;
        static LogBalance B => _data.Balance.Log;
        const int Day = SimClock.MinutesPerDay;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld() => new World(1UL, 0, RunPhase.Life, B);

        static LogEntry Fact(World w, int importance, IEnumerable<CauseCandidate> causes = null, LogType type = LogType.StateChange) =>
            w.Log.Record(w.Clock.Tick, type, "Test", importance, null, causes);

        static void Advance(World w, long minutes)
        {
            for (long i = 0; i < minutes; i++) w.Clock.Advance();
        }

        // ---------- 1단계: 임시·영구 (12.5) ----------

        [Test]
        public void Log_VolatileExpiresAfterSevenDaysPermanentStays()
        {
            var w = NewWorld();
            var small = Fact(w, 1);
            var big = Fact(w, 3);
            var cmd = Fact(w, 1, type: LogType.Command);
            Assert.AreEqual(Tier.Volatile, small.Tier);
            Assert.AreEqual(Tier.Permanent, big.Tier, "중요도 3 이상은 영구");
            Assert.AreEqual(Tier.Permanent, cmd.Tier, "명령은 영구");

            Advance(w, 7 * Day - 1);
            w.Log.Prune(w.Clock.Tick);
            Assert.IsNotNull(w.Log.Get(small.Id), "7일 안은 남는다");
            Advance(w, 2);
            w.Log.Prune(w.Clock.Tick);
            Assert.IsNull(w.Log.Get(small.Id), "7일이 지나면 사라진다");
            Assert.IsNotNull(w.Log.Get(big.Id));
        }

        [Test]
        public void Log_DailyPruneRunsAtMidnight()
        {
            var w = NewWorld();
            var small = Fact(w, 1);
            for (int i = 0; i < 8 * Day; i++) w.Tick();
            Assert.IsNull(w.Log.Get(small.Id));
        }

        [Test]
        public void Log_PermanentCitingVolatilePromotesIt()
        {
            var w = NewWorld();
            var chat = Fact(w, 1);
            var friend = Fact(w, 3, new[] { new CauseCandidate(chat.Id, CauseKind.Condition, 1f) });
            Assert.AreEqual(Tier.Permanent, chat.Tier, "인용된 임시 사실은 영구로 승격");
            Advance(w, 30 * Day);
            w.Log.Prune(w.Clock.Tick);
            Assert.IsNotNull(w.Log.Get(chat.Id));
            CollectionAssert.AreEqual(w.Log.Permanent.Select(e => e.Id.Value).OrderBy(v => v), w.Log.Permanent.Select(e => e.Id.Value), "영구 목록은 ID 순");
            Assert.AreEqual(chat.Id, friend.Causes[0].Entry);
        }

        [Test]
        public void Log_RecordRaisesFactRecordedAtTickEnd()
        {
            var w = NewWorld();
            var seen = new List<LogEntry>();
            w.Events.Subscribe(batch => seen.AddRange(batch.OfType<FactRecorded>().Select(f => f.Entry)));
            var e = Fact(w, 3);
            Assert.IsEmpty(seen, "틱 11단계에서 한꺼번에");
            w.Tick();
            Assert.AreEqual(e, seen.Single());
        }

        // ---------- 원인 선택 (12.8) ----------

        [Test]
        public void Causes_FollowSelectionRules()
        {
            var w = NewWorld();
            var a = Fact(w, 3);
            var b = Fact(w, 3);
            var c = Fact(w, 3);
            var d = Fact(w, 3);
            var tiny = Fact(w, 3);
            var result = Fact(w, 3, new[]
            {
                new CauseCandidate(a.Id, CauseKind.Motive, 0.2f),
                new CauseCandidate(b.Id, CauseKind.Motive, 0.2f),
                new CauseCandidate(c.Id, CauseKind.Motive, 0.1f),
                new CauseCandidate(c.Id, CauseKind.Condition, 0.15f), // 같은 사실은 합산 → 0.25
                new CauseCandidate(d.Id, CauseKind.Motive, 0.3f),
                new CauseCandidate(tiny.Id, CauseKind.Motive, 0.14f), // 0.15 미만은 버림
                new CauseCandidate(new EntryId(9999), CauseKind.Motive, 0.9f), // 미래 사실은 원인이 아님
            });
            CollectionAssert.AreEqual(new[] { d.Id, c.Id, b.Id, a.Id }, result.Causes.Select(x => x.Entry), "비중 순, 동률이면 최근 Id 먼저");
            Assert.AreEqual(0.25f, result.Causes[1].Share, 1e-5);
        }

        [Test]
        public void Causes_PlayerCommandIsAlwaysShown()
        {
            var w = NewWorld();
            var order = Fact(w, 3, type: LogType.Command);
            var others = Enumerable.Range(0, 4).Select(_ => Fact(w, 3)).ToList();
            var causes = others.Select(o => new CauseCandidate(o.Id, CauseKind.Motive, 0.22f)).ToList();
            causes.Add(new CauseCandidate(order.Id, CauseKind.Command, 0.12f));
            var result = Fact(w, 3, causes);

            Assert.LessOrEqual(result.Causes.Count, B.MaxCausesStored);
            Assert.IsTrue(result.Causes.Take(B.CausesShown).Any(x => x.Entry == order.Id), "비중 0.12인 명령도 표시 3개 안 (12.13 단계 6)");
            Assert.IsTrue(result.Flags.HasFlag(LogFlags.PlayerDecision));
        }

        // ---------- 2단계: 장부 (12.6) ----------

        [Test]
        public void TrackedValue_RequiresCauseId()
        {
            var t = new TrackedValue(0, 100, 8, B);
            Assert.Throws<ArgumentException>(() => t.Change(default, 5f, 0), "사실 ID 없이 바꿀 수 없다");
            Assert.Throws<ArgumentException>(() => t.ChangeWithoutCause(5f, SourceType.Trait), "원인 없는 변화는 Need·None만");
            t.ChangeWithoutCause(5f, SourceType.Need);
            Assert.AreEqual(5f, t.Value);
            Assert.IsEmpty(t.Ledger.Items, "원인 없는 변화는 장부에 적지 않는다");
            t.Change(new EntryId(3), 200f, 0);
            Assert.AreEqual(100f, t.Value);
            Assert.AreEqual(95f, t.Ledger.Items.Single().Delta, 1e-5, "범위로 잘린 실제 변화를 적는다");
        }

        [Test]
        public void Ledger_SmallChangesAccumulatePerFact()
        {
            var ledger = new ContributionLedger(8, B);
            for (int i = 0; i < 4; i++) ledger.Add(new EntryId(1), 0.1f, i);
            Assert.IsEmpty(ledger.Items, "0.5 미만은 아직 적지 않는다");
            ledger.Add(new EntryId(1), 0.1f, 5);
            Assert.AreEqual(0.5f, ledger.Items.Single().Delta, 1e-5, "모아서 기준을 넘으면 적는다");
            ledger.Add(new EntryId(1), 0.01f, 6);
            Assert.AreEqual(0.51f, ledger.Items.Single().Delta, 1e-5, "이미 있는 사실은 작아도 합산");
        }

        [Test]
        public void Ledger_TopContributorsDeterministicWithRecency()
        {
            var ledger = new ContributionLedger(12, B);
            long now = 20 * Day;
            ledger.Add(new EntryId(5), 10f, now);
            ledger.Add(new EntryId(3), 10f, now);
            ledger.Add(new EntryId(8), 20f, now - 10 * Day); // 반감기 10일 → 가중치 10
            ledger.Add(new EntryId(9), -7f, now);

            var top = ledger.TopContributors(3, 1, now);
            CollectionAssert.AreEqual(new[] { 3, 5, 8 }, top.Select(x => x.entry.Value), "가중치 동률이면 EntryId 오름차순");
            Assert.AreEqual(1f / 3f, top[0].share, 1e-4);
            Assert.AreEqual(9, ledger.TopContributors(3, -1, now).Single().entry.Value, "방향별로 따로");
        }

        [Test]
        public void Ledger_EvictsWeakestWhenFull()
        {
            var ledger = new ContributionLedger(3, B);
            ledger.Add(new EntryId(1), 5f, 0);
            ledger.Add(new EntryId(2), 1f, 0);
            ledger.Add(new EntryId(3), 5f, 0);
            ledger.Add(new EntryId(4), 5f, 0);
            CollectionAssert.AreEquivalent(new[] { 1, 3, 4 }, ledger.Items.Select(c => c.Entry.Value));
        }

        // ---------- 경로 A: 명령 사실 ----------

        sealed class TestOrderCommand : Command { }

        [Test]
        public void Commands_AcceptedOnesBecomeFacts()
        {
            var w = NewWorld();
            w.Commands.Register<TestOrderCommand>((world, cmd) =>
            {
                var first = world.CommandFact(cmd);
                Assert.AreEqual(first, world.CommandFact(cmd), "같은 Command는 사실 하나");
                return CommandResult.Ok();
            });
            var order = new TestOrderCommand();
            w.Enqueue(order);
            w.Enqueue(new AcknowledgeCommand()); // Life에서는 거절
            w.Tick();

            var facts = w.Log.Permanent.Where(e => e.Type == LogType.Command).ToList();
            Assert.AreEqual(1, facts.Count);
            Assert.AreEqual("TestOrder", facts[0].SubType);
            Assert.AreEqual(order.Fact, facts[0].Id);
            Assert.IsEmpty(facts[0].Causes, "명령은 인과 사슬의 뿌리");
        }

        [Test]
        public void Commands_AcknowledgeAndDebugAreNotFacts()
        {
            var world = NewRun.Create(_data, 3UL, "first_winter", RunPhase.Prologue);
            world.Enqueue(new AcknowledgeCommand());
            world.Tick();
            Assert.AreEqual(RunPhase.Life, world.Run.Phase);
            var c = world.Characters.All[0];
            world.Enqueue(new DebugMoveCommand(c.Id, world.Map.Spawn));
            world.Tick();

            Assert.IsFalse(world.Log.Permanent.Any(e => e.Type == LogType.Command));
            Assert.IsTrue(world.Run.DebugUsed, "디버그 사용은 런 플래그로 (08 8.10)");
            Assert.IsTrue(world.Log.Permanent.Any(e => e.Type == LogType.Phase && e.SubType == "Life"), "단계 전환 사실");
        }

        // ---------- 스트레스 출처와 경로 D ----------

        static (World w, Character c) StressWorld()
        {
            var w = NewWorld();
            var c = new Character(w.Ids.NextCharacter(), "t", "T", "human", "adult", B);
            for (int i = 0; i < StatBlock.Count; i++) c.Stats[(StatId)i] = 10;
            w.Characters.Add(c);
            w.Pipeline.Register(TickStage.Decay, new CharacterStateSystem(_data));
            w.Pipeline.Register(TickStage.Thresholds, new ThresholdSystem(_data));
            return (w, c);
        }

        [Test]
        public void Stress_IsCreditedToMoodFactorSources()
        {
            var (w, c) = StressWorld();
            var death = w.Log.Record(w.Clock.Tick, LogType.Death, "Died", 4, null);
            c.MoodFactors.Add(_data.MoodFactors.First(f => f.Id == "friend_died"), w.Clock.Tick, 1f, 7, death.Id);
            c.Needs[0] = 25f; // 배고픔 요인(출처 없음)도 함께
            for (int i = 0; i < 6 * 60; i++) w.Tick();

            Assert.Greater(c.Stress, 0f);
            var top = c.StressTrack.Ledger.TopContributors(3, 1, w.Clock.Tick);
            Assert.AreEqual(death.Id, top.Single().entry, "출처 있는 기분 요인만 장부에 오른다");
            Assert.Less(c.StressTrack.Ledger.Items.Single().Delta, c.Stress, "배고픔 몫은 원인 없는 변화");
        }

        [Test]
        public void Threshold_StressCrossingRecordsFactOnceWithLedgerCauses()
        {
            var (w, c) = StressWorld();
            var insult = w.Log.Record(w.Clock.Tick, LogType.Interaction, "Insult", 2, null);
            c.StressTrack.SetInitial(60f);
            w.Tick(); // 첫 틱: 현재 단계로 맞춘다

            c.StressTrack.Change(insult.Id, 12f, w.Clock.Tick); // 72
            w.Tick();
            var facts = w.Log.Permanent.Where(e => e.SubType == "Stress70").ToList();
            Assert.AreEqual(1, facts.Count);
            Assert.AreEqual(CauseKind.Condition, facts[0].Causes.Single().Kind);
            Assert.AreEqual(insult.Id, facts[0].Causes.Single().Entry);
            Assert.AreEqual(Tier.Permanent, w.Log.Get(insult.Id).Tier, "원인이 된 임시 상호작용은 승격");

            // 68~72를 오가도 다시 기록하지 않는다(나오려면 65 아래).
            c.StressTrack.Change(insult.Id, -4f, w.Clock.Tick);
            w.Tick();
            c.StressTrack.Change(insult.Id, 4f, w.Clock.Tick);
            w.Tick();
            Assert.AreEqual(1, w.Log.Permanent.Count(e => e.SubType == "Stress70"));

            c.StressTrack.Change(insult.Id, -10f, w.Clock.Tick); // 62: 나옴
            w.Tick();
            c.StressTrack.Change(insult.Id, 20f, w.Clock.Tick); // 82: 다시 들어감
            w.Tick();
            Assert.AreEqual(2, w.Log.Permanent.Count(e => e.SubType == "Stress70"));
        }

        [Test]
        public void Threshold_LoyaltyDropCitesTheCommandThatCausedIt()
        {
            var (w, c) = StressWorld();
            c.LoyaltyTrack.SetInitial(40f);
            w.Tick();
            var policy = w.Log.Record(w.Clock.Tick, LogType.Command, "SetPolicy", 3, null);
            c.LoyaltyTrack.Change(policy.Id, -15f, w.Clock.Tick); // 25
            w.Tick();

            var fact = w.Log.Permanent.Single(e => e.SubType == "LoyaltyBelow30");
            Assert.AreEqual(policy.Id, fact.Causes.Single().Entry);
            Assert.AreEqual(c.Id, fact.Actors.Single());
            Assert.IsFalse(w.Log.Permanent.Any(e => e.SubType == "LoyaltyBelow20"));
        }

        [Test]
        public void Threshold_StartingStateIsNotACrossing()
        {
            var (w, c) = StressWorld();
            c.LoyaltyTrack.SetInitial(15f);
            for (int i = 0; i < 5; i++) w.Tick();
            Assert.IsFalse(w.Log.Permanent.Any(e => e.Type == LogType.Threshold), "런 시작 때 이미 낮은 충성은 통과가 아니다");
        }
    }
}
