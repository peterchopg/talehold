using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>스토리렛 장부는 World의 상태이고 상태 해시에 든다 (05 5.7, 08 8.5, 2026-12-05).</summary>
    public class StoryletLedgerTests
    {
        /// <summary>시스템 없이 만든 빈 세계. 같은 시드면 덤프가 같다.</summary>
        static World Bare() => new World(7UL);

        static string Hash(World w) => StateHasher.HashText(w);

        [Test]
        public void StateHash_EmptyLedger_NoStoryletLines()
        {
            var w = Bare();
            Assert.IsEmpty(LedgerLines(w), "장부가 비어 있으면 덤프에 장부 줄을 쓰지 않는다(덤프가 예전 그대로)");
        }

        [Test]
        public void StateHash_FiredChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            b.StoryletLedger.MarkFired("welcome", 360);
            Assert.AreNotEqual(Hash(a), Hash(b), "발생 기록");
            var c = Bare();
            c.StoryletLedger.MarkFired("welcome", 361);
            Assert.AreNotEqual(Hash(b), Hash(c), "마지막 발생 시각");
        }

        [Test]
        public void StateHash_RoleCooldownChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            b.StoryletLedger.SetRoleCooldown("gossip", 3, 600);
            Assert.AreNotEqual(Hash(a), Hash(b), "배역 쿨다운");
            var c = Bare();
            c.StoryletLedger.SetRoleCooldown("gossip", 4, 600);
            Assert.AreNotEqual(Hash(b), Hash(c), "쿨다운을 받은 사람");
        }

        [Test]
        public void StateHash_PendingFactChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            var fa = a.Log.Record(0, LogType.Interaction, "Argument", 2, null);
            var fb = b.Log.Record(0, LogType.Interaction, "Argument", 2, null);
            Assert.AreEqual(Hash(a), Hash(b));
            b.StoryletLedger.EnqueueFact(fb, 0);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 중인 계기 사실");
            a.StoryletLedger.EnqueueFact(fa, 1);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 사실의 깊이");
        }

        [Test]
        public void StateHash_PendingSceneChanges_HashChanges()
        {
            var a = Bare();
            var b = Bare();
            var def = new StoryletDef { Id = "thanks_gift" };
            var ca = new Character(a.Ids.NextCharacter(), "t", "T", "human", "adult");
            var cb = new Character(b.Ids.NextCharacter(), "t", "T", "human", "adult");
            var fa = a.Log.Record(0, LogType.Storylet, def.Id, 3, new[] { ca.Id });
            var fb = b.Log.Record(0, LogType.Storylet, def.Id, 3, new[] { cb.Id });
            Assert.AreEqual(Hash(a), Hash(b));
            b.StoryletLedger.Scenes.Add(def, new Dictionary<string, Character> { ["giver"] = cb }, fb.Id, 120);
            Assert.AreNotEqual(Hash(a), Hash(b), "대기 중인 장면");
            a.StoryletLedger.Scenes.Add(def, new Dictionary<string, Character> { ["giver"] = ca }, fa.Id, 121);
            Assert.AreNotEqual(Hash(a), Hash(b), "장면의 기한");
        }

        [Test]
        public void StateHash_SameContentDifferentOrder_SameHash()
        {
            var a = Bare();
            a.StoryletLedger.MarkFired("b_story", 100);
            a.StoryletLedger.MarkFired("a_story", 200);
            a.StoryletLedger.SetRoleCooldown("b_story", 5, 100);
            a.StoryletLedger.SetRoleCooldown("a_story", 9, 200);
            a.StoryletLedger.SetRoleCooldown("a_story", 2, 300);

            var b = Bare();
            b.StoryletLedger.SetRoleCooldown("a_story", 2, 300);
            b.StoryletLedger.SetRoleCooldown("a_story", 9, 200);
            b.StoryletLedger.SetRoleCooldown("b_story", 5, 100);
            b.StoryletLedger.MarkFired("a_story", 200);
            b.StoryletLedger.MarkFired("b_story", 100);

            Assert.AreEqual(Hash(a), Hash(b), "집합과 사전은 정렬해서 넣는다");
            Assert.AreEqual(StateHasher.Dump(a), StateHasher.Dump(b));
        }

        // ---------- 스토리렛이 실제로 나는 작은 세계 (인라인 정의) ----------

        /// <summary>정시마다 반드시 판정한다(시간당 확률 1). 나머지 수치는 정의 클래스의 기본값.</summary>
        const string BalanceJson = "{ \"storylets\": { \"hourlyChance\": 1 } }";

        /// <summary>
        /// 배역 하나(거르개 없음)에 배역 쿨다운 반나절인 시간마다 사건 하나. 조건·효과는 없다.
        /// 세 사람이 돌아가며 맡으므로 발생 기록·마지막 발생·배역 쿨다운이 모두 찍힌다.
        /// </summary>
        const string StoryletsJson = @"[
            { ""id"": ""ledger_chat"", ""trigger"": { ""type"": ""hourly"" },
              ""roles"": [ { ""name"": ""speaker"" } ],
              ""cooldownDays"": 0.5, ""cooldownScope"": ""perRole:speaker"" }
        ]";

        static GameData InlineData() => new GameData
        {
            Balance = JsonData.Parse<BalanceDef>(BalanceJson),
            Storylets = JsonData.Parse<List<StoryletDef>>(StoryletsJson),
        };

        /// <summary>시스템은 스토리렛 엔진만, 주민 셋. 하루를 돌린다.</summary>
        static World StoryletRun(ulong seed)
        {
            var data = InlineData();
            var w = new World(seed);
            for (int i = 0; i < 3; i++) w.Characters.Add(new Character(w.Ids.NextCharacter(), "t", "T" + i, "human", "adult"));
            new Talehold.Sim.Events.StoryletSystem(data).Register(w);
            for (int i = 0; i < SimClock.MinutesPerDay; i++) w.Tick();
            return w;
        }

        static List<string> LedgerLines(World w) =>
            StateHasher.Dump(w).Split('\n').Where(l => l.StartsWith("storylet ", System.StringComparison.Ordinal)).ToList();

        [Test]
        public void StateHash_SameSeedTwiceWithStorylets_SameDump()
        {
            var a = StoryletRun(11UL);
            var b = StoryletRun(11UL);

            Assert.IsTrue(a.StoryletLedger.HasFired("ledger_chat"), "전제: 스토리렛이 실제로 발생했다");
            var lines = LedgerLines(a);
            CollectionAssert.Contains(lines, "storylet fired ledger_chat", "발생 기록이 덤프에 찍힌다");
            Assert.IsTrue(a.StoryletLedger.TryGetLastFired("ledger_chat", out long last));
            CollectionAssert.Contains(lines, "storylet last ledger_chat " + last, "마지막 발생 시각이 덤프에 찍힌다");
            var cooldowns = lines.Where(l => l.StartsWith("storylet cooldown ledger_chat ", System.StringComparison.Ordinal)).ToList();
            Assert.IsNotEmpty(cooldowns, "배역 쿨다운이 덤프에 찍힌다");
            foreach (var c in a.Characters.All)
                if (a.StoryletLedger.TryGetRoleCooldown("ledger_chat", c.Id.Value, out long cd))
                    CollectionAssert.Contains(cooldowns, $"storylet cooldown ledger_chat {c.Id.Value} {cd}", "쿨다운 줄 = 장부의 값");

            Assert.AreEqual(StateHasher.Dump(a), StateHasher.Dump(b), "같은 조건 두 번 → 장부가 든 덤프가 같다");
            Assert.AreEqual(Hash(a), Hash(b));
        }
    }
}
